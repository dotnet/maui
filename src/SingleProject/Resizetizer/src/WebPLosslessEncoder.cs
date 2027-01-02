using System;
using System.Collections.Generic;
using System.IO;

namespace Microsoft.Maui.Resizetizer
{
	/// <summary>
	/// A small, dependency-free encoder for the lossless WebP (VP8L) bitstream described in RFC 9649.
	/// </summary>
	/// <remarks>
	/// SkiaSharp only exposes libwebp's fastest lossless mode, which produces files larger than the
	/// equivalent PNG. This encoder uses the subtract-green and predictor transforms, a color cache and a
	/// cost-based LZ77 parse, which is enough to make typical rasterized vector images noticeably smaller
	/// than PNG. The output is always lossless, including the RGB values of fully transparent pixels.
	/// </remarks>
	internal static class WebPLosslessEncoder
	{
		const int NumLengthCodes = 24;
		const int NumDistanceCodes = 40;
		const int NumShortDistanceCodes = 120;
		const int MaxCopyLength = 4096;
		// The largest representable distance value is 2^20, including the short-code offset.
		const int MaxCopyDistance = (1 << 20) - NumShortDistanceCodes;
		const int MaxCacheBits = 10;
		const int PredictorBits = 3;
		const int MaxChainLength = 64;
		const int MaxParseIterations = 4;
		const int MaxDimension = 16384;

		static readonly int[] CodeLengthOrder = { 17, 18, 0, 1, 2, 3, 4, 5, 16, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 };

		// The 120 short distance codes, in order, as (dx, dy) offsets (RFC 9649, section 3.6.5.3).
		static readonly sbyte[] DistanceDx = { 0, 1, 1, -1, 0, 2, 1, -1, 2, -2, 2, -2, 0, 3, 1, -1, 3, -3, 2, -2, 3, -3, 0, 4, 1, -1, 4, -4, 3, -3, 2, -2, 4, -4, 0, 3, -3, 4, -4, 5, 1, -1, 5, -5, 2, -2, 5, -5, 4, -4, 3, -3, 5, -5, 0, 6, 1, -1, 6, -6, 2, -2, 6, -6, 4, -4, 5, -5, 3, -3, 6, -6, 0, 7, 1, -1, 5, -5, 7, -7, 4, -4, 6, -6, 2, -2, 7, -7, 3, -3, 7, -7, 5, -5, 6, -6, 8, 4, -4, 7, -7, 8, 8, 6, -6, 8, 5, -5, 7, -7, 8, 6, -6, 7, -7, 8, 7, -7, 8, 8 };
		static readonly sbyte[] DistanceDy = { 1, 0, 1, 1, 2, 0, 2, 2, 1, 1, 2, 2, 3, 0, 3, 3, 1, 1, 3, 3, 2, 2, 4, 0, 4, 4, 1, 1, 3, 3, 4, 4, 2, 2, 5, 4, 4, 3, 3, 0, 5, 5, 1, 1, 5, 5, 2, 2, 4, 4, 5, 5, 3, 3, 6, 0, 6, 6, 1, 1, 6, 6, 2, 2, 5, 5, 4, 4, 6, 6, 3, 3, 7, 0, 7, 7, 5, 5, 1, 1, 6, 6, 4, 4, 7, 7, 2, 2, 7, 7, 3, 3, 6, 6, 5, 5, 0, 7, 7, 4, 4, 1, 2, 6, 6, 3, 7, 7, 5, 5, 4, 7, 7, 6, 6, 5, 7, 7, 6, 7 };

		/// <summary>Encodes unpremultiplied 0xAARRGGBB pixels, in row-major order, as a lossless WebP file.</summary>
		public static byte[] Encode(uint[] argb, int width, int height)
		{
			if (argb is null)
				throw new ArgumentNullException(nameof(argb));
			if (width < 1 || width > MaxDimension)
				throw new ArgumentOutOfRangeException(nameof(width));
			if (height < 1 || height > MaxDimension)
				throw new ArgumentOutOfRangeException(nameof(height));
			if (argb.Length != width * height)
				throw new ArgumentException("The pixel count does not match the image size.", nameof(argb));

			var hasAlpha = false;
			foreach (var pixel in argb)
			{
				if ((pixel >> 24) != 0xff)
				{
					hasAlpha = true;
					break;
				}
			}

			var bw = new BitWriter();
			bw.Write(0x2f, 8);
			bw.Write((uint)(width - 1), 14);
			bw.Write((uint)(height - 1), 14);
			bw.Write(hasAlpha ? 1u : 0u, 1);
			bw.Write(0, 3);

			var pixels = SubtractGreen(bw, argb);
			pixels = ApplyPredictor(bw, pixels, width, height);
			bw.Write(0, 1);
			EncodeImage(bw, pixels, width, true);

			var data = bw.ToArray();
			var pad = data.Length & 1;
			using var ms = new MemoryStream(20 + data.Length + pad);
			WriteFourCC(ms, "RIFF");
			WriteUInt32(ms, (uint)(4 + 8 + data.Length + pad));
			WriteFourCC(ms, "WEBP");
			WriteFourCC(ms, "VP8L");
			WriteUInt32(ms, (uint)data.Length);
			ms.Write(data, 0, data.Length);
			if (pad != 0)
				ms.WriteByte(0);
			return ms.ToArray();
		}

		static void WriteFourCC(Stream s, string fourCC)
		{
			foreach (var c in fourCC)
				s.WriteByte((byte)c);
		}

		static void WriteUInt32(Stream s, uint v)
		{
			s.WriteByte((byte)v);
			s.WriteByte((byte)(v >> 8));
			s.WriteByte((byte)(v >> 16));
			s.WriteByte((byte)(v >> 24));
		}

		static uint[] SubtractGreen(BitWriter bw, uint[] argb)
		{
			bw.Write(1, 1);
			bw.Write(2, 2);
			var result = new uint[argb.Length];
			for (var i = 0; i < argb.Length; i++)
			{
				var p = argb[i];
				var g = (p >> 8) & 0xff;
				var r = (((p >> 16) & 0xff) - g) & 0xff;
				var b = ((p & 0xff) - g) & 0xff;
				result[i] = (p & 0xff00ff00u) | (r << 16) | b;
			}
			return result;
		}

		static uint Add(uint a, uint b) =>
			(((a & 0xff00ff00u) + (b & 0xff00ff00u)) & 0xff00ff00u) | (((a & 0x00ff00ffu) + (b & 0x00ff00ffu)) & 0x00ff00ffu);

		static uint Sub(uint a, uint b) =>
			(((a | 0x00ff00ffu) - (b & 0xff00ff00u)) & 0xff00ff00u) | (((a | 0xff00ff00u) - (b & 0x00ff00ffu)) & 0x00ff00ffu);

		static uint Average2(uint a, uint b) =>
			(((a ^ b) & 0xfefefefeu) >> 1) + (a & b);

		static int Clamp(int v) =>
			v < 0 ? 0 : v > 255 ? 255 : v;

		static uint Select(uint left, uint top, uint topLeft)
		{
			int predictLeft = 0, predictTop = 0;
			for (var shift = 0; shift < 32; shift += 8)
			{
				int l = (int)(left >> shift) & 0xff, t = (int)(top >> shift) & 0xff, tl = (int)(topLeft >> shift) & 0xff;
				predictLeft += Math.Abs(t - tl);
				predictTop += Math.Abs(l - tl);
			}
			return predictLeft < predictTop ? left : top;
		}

		static uint ClampAddSubtractFull(uint a, uint b, uint c)
		{
			uint r = 0;
			for (var shift = 0; shift < 32; shift += 8)
				r |= (uint)Clamp((int)((a >> shift) & 0xff) + (int)((b >> shift) & 0xff) - (int)((c >> shift) & 0xff)) << shift;
			return r;
		}

		static uint ClampAddSubtractHalf(uint a, uint b)
		{
			uint r = 0;
			for (var shift = 0; shift < 32; shift += 8)
			{
				int x = (int)((a >> shift) & 0xff), y = (int)((b >> shift) & 0xff);
				r |= (uint)Clamp(x + (x - y) / 2) << shift;
			}
			return r;
		}

		static uint Predict(int mode, uint[] p, int i, int w)
		{
			uint left = p[i - 1], top = p[i - w], topLeft = p[i - w - 1], topRight = p[i - w + 1];
			switch (mode)
			{
				case 0:
					return 0xff000000u;
				case 1:
					return left;
				case 2:
					return top;
				case 3:
					return topRight;
				case 4:
					return topLeft;
				case 5:
					return Average2(Average2(left, topRight), top);
				case 6:
					return Average2(left, topLeft);
				case 7:
					return Average2(left, top);
				case 8:
					return Average2(topLeft, top);
				case 9:
					return Average2(top, topRight);
				case 10:
					return Average2(Average2(left, topLeft), Average2(top, topRight));
				case 11:
					return Select(left, top, topLeft);
				case 12:
					return ClampAddSubtractFull(left, top, topLeft);
				default:
					return ClampAddSubtractHalf(Average2(left, top), topLeft);
			}
		}

		static readonly double[] NLogNTable = CreateNLogNTable();

		static double[] CreateNLogNTable()
		{
			var table = new double[1 << 16];
			for (var i = 1; i < table.Length; i++)
				table[i] = i * Math.Log(i, 2);
			return table;
		}

		static double NLogN(int n) =>
			n < NLogNTable.Length ? NLogNTable[n] : n * Math.Log(n, 2);

		// The approximate number of bits needed to code the tile's symbols, given the symbols already coded.
		static double IncrementalEntropy(int[] accumulated, int[] tile, int offset)
		{
			int tileTotal = 0, accumulatedTotal = 0;
			double sum = 0;
			for (var i = offset; i < offset + 256; i++)
			{
				var a = accumulated[i];
				accumulatedTotal += a;
				var t = tile[i];
				if (t == 0)
					continue;
				tileTotal += t;
				sum += NLogN(a + t) - NLogN(a);
			}
			return tileTotal == 0 ? 0 : NLogN(accumulatedTotal + tileTotal) - NLogN(accumulatedTotal) - sum;
		}

		static uint[] ApplyPredictor(BitWriter bw, uint[] p, int w, int h)
		{
			const int TileSize = 1 << PredictorBits;
			var tilesX = (w + TileSize - 1) >> PredictorBits;
			var tilesY = (h + TileSize - 1) >> PredictorBits;
			var modes = new uint[tilesX * tilesY];
			var residuals = new uint[p.Length];

			// The first pixel and the first row and column use fixed predictors.
			residuals[0] = Sub(p[0], 0xff000000u);
			for (var x = 1; x < w; x++)
				residuals[x] = Sub(p[x], p[x - 1]);
			for (var y = 1; y < h; y++)
				residuals[y * w] = Sub(p[y * w], p[(y - 1) * w]);

			var accumulated = new int[4 * 256];
			var tile = new int[4 * 256];
			for (var ty = 0; ty < tilesY; ty++)
			{
				for (var tx = 0; tx < tilesX; tx++)
				{
					int x0 = Math.Max(1, tx * TileSize), y0 = Math.Max(1, ty * TileSize);
					int x1 = Math.Min(w, (tx + 1) * TileSize), y1 = Math.Min(h, (ty + 1) * TileSize);
					var bestMode = 0;
					var bestCost = double.MaxValue;
					for (var mode = 0; mode < 14; mode++)
					{
						Array.Clear(tile, 0, tile.Length);
						for (var y = y0; y < y1; y++)
						{
							for (var x = x0; x < x1; x++)
							{
								var i = y * w + x;
								var r = Sub(p[i], Predict(mode, p, i, w));
								tile[(r >> 24)]++;
								tile[256 + ((r >> 16) & 0xff)]++;
								tile[512 + ((r >> 8) & 0xff)]++;
								tile[768 + (r & 0xff)]++;
							}
						}
						var cost = 0.0;
						for (var c = 0; c < 4; c++)
							cost += IncrementalEntropy(accumulated, tile, c * 256);
						if (cost < bestCost)
						{
							bestCost = cost;
							bestMode = mode;
						}
					}

					modes[ty * tilesX + tx] = 0xff000000u | ((uint)bestMode << 8);
					for (var y = y0; y < y1; y++)
					{
						for (var x = x0; x < x1; x++)
						{
							var i = y * w + x;
							var r = Sub(p[i], Predict(bestMode, p, i, w));
							residuals[i] = r;
							accumulated[(r >> 24)]++;
							accumulated[256 + ((r >> 16) & 0xff)]++;
							accumulated[512 + ((r >> 8) & 0xff)]++;
							accumulated[768 + (r & 0xff)]++;
						}
					}
				}
			}

			bw.Write(1, 1);
			bw.Write(0, 2);
			bw.Write(PredictorBits - 2, 3);
			EncodeImage(bw, modes, tilesX, false);
			return residuals;
		}

		struct Token
		{
			public const int Literal = 0;
			public const int Copy = 1;
			public const int Cached = 2;

			public int Kind;
			public uint Argb;
			public int Length;      // copy length, or the cache index of a cached literal
			public int Distance;    // copy distance code
		}

		sealed class MatchCandidates
		{
			public int[] LeftLength, TopLength, ChainLength, ChainDistance;
			public Dictionary<int, int> DistanceCodes;
		}

		static void EncodeImage(BitWriter bw, uint[] p, int w, bool isMainImage)
		{
			var candidates = FindMatches(p, w);
			var initial = GreedyParse(p, w, candidates);

			var best = initial;
			var bestBits = long.MaxValue;
			var cacheBits = 0;
			for (var bits = 0; bits <= (isMainImage ? MaxCacheBits : 0); bits++)
			{
				var tokens = ApplyColorCache(initial, p, bits);
				var size = MeasureTokens(tokens, bits, isMainImage);
				if (size < bestBits)
				{
					bestBits = size;
					best = tokens;
					cacheBits = bits;
				}
			}

			// Iteratively re-parse using the statistics of the previous parse.
			for (var iteration = 0; iteration < MaxParseIterations; iteration++)
			{
				var tokens = CostBasedParse(p, w, best, cacheBits, candidates);
				var size = MeasureTokens(tokens, cacheBits, isMainImage);
				if (size >= bestBits)
					break;
				bestBits = size;
				best = tokens;
			}

			WriteTokens(bw, best, cacheBits, isMainImage);
		}

		static long MeasureTokens(List<Token> tokens, int cacheBits, bool isMainImage)
		{
			var scratch = new BitWriter();
			WriteTokens(scratch, tokens, cacheBits, isMainImage);
			return scratch.BitLength;
		}

		static void PrefixEncode(int value, out int code, out int extraBits, out int extraValue)
		{
			var d = value - 1;
			if (d < 4)
			{
				code = d;
				extraBits = 0;
				extraValue = 0;
				return;
			}
			var highestBit = 31;
			while ((d >> highestBit) == 0)
				highestBit--;
			extraBits = highestBit - 1;
			code = 2 * highestBit + ((d >> (highestBit - 1)) & 1);
			extraValue = d & ((1 << extraBits) - 1);
		}

		static int DistanceCode(MatchCandidates candidates, int distance) =>
			candidates.DistanceCodes.TryGetValue(distance, out var code) ? code : distance + NumShortDistanceCodes;

		static MatchCandidates FindMatches(uint[] p, int w)
		{
			var n = p.Length;
			var c = new MatchCandidates
			{
				LeftLength = new int[n + 1],
				TopLength = new int[n + 1],
				ChainLength = new int[n],
				ChainDistance = new int[n],
				DistanceCodes = new Dictionary<int, int>(),
			};

			for (var k = 0; k < DistanceDx.Length; k++)
			{
				var d = DistanceDx[k] + DistanceDy[k] * w;
				if (d < 1)
					d = 1;
				if (!c.DistanceCodes.ContainsKey(d))
					c.DistanceCodes[d] = k + 1;
			}

			for (var i = n - 1; i >= 0; i--)
			{
				c.LeftLength[i] = i >= 1 && p[i] == p[i - 1] ? Math.Min(MaxCopyLength, 1 + c.LeftLength[i + 1]) : 0;
				c.TopLength[i] = i >= w && p[i] == p[i - w] ? Math.Min(MaxCopyLength, 1 + c.TopLength[i + 1]) : 0;
			}

			const int HashBits = 18;
			var head = new int[1 << HashBits];
			for (var i = 0; i < head.Length; i++)
				head[i] = -1;
			var previous = new int[n];

			for (var i = 0; i < n; i++)
			{
				if (i > 0 && c.ChainLength[i - 1] > 32)
				{
					// Inside a long match, the shifted match is good enough and avoids quadratic searches.
					c.ChainLength[i] = c.ChainLength[i - 1] - 1;
					c.ChainDistance[i] = c.ChainDistance[i - 1];
				}
				else if (i + 1 < n)
				{
					var max = Math.Min(MaxCopyLength, n - i);
					int bestLength = 0, bestDistance = 0;
					var j = head[Hash(p, i, HashBits)];
					for (var chain = 0; j >= 0 && i - j <= MaxCopyDistance && chain < MaxChainLength; chain++)
					{
						if (bestLength == 0 || p[j + bestLength] == p[i + bestLength])
						{
							var length = 0;
							while (length < max && p[i + length] == p[j + length])
								length++;
							if (length > bestLength)
							{
								bestLength = length;
								bestDistance = i - j;
								if (length == max)
									break;
							}
						}
						j = previous[j];
					}
					c.ChainLength[i] = bestLength;
					c.ChainDistance[i] = bestDistance;
				}

				if (i + 1 < n)
				{
					var hash = Hash(p, i, HashBits);
					previous[i] = head[hash];
					head[hash] = i;
				}
			}

			return c;
		}

		static uint Hash(uint[] p, int i, int bits) =>
			(uint)(((ulong)p[i] * 0x9E3779B97F4A7C15UL + (ulong)p[i + 1] * 0xC2B2AE3D27D4EB4FUL) >> (64 - bits));

		static List<Token> GreedyParse(uint[] p, int w, MatchCandidates c)
		{
			var tokens = new List<Token>();
			var pos = 0;
			while (pos < p.Length)
			{
				int length = c.LeftLength[pos], distance = 1;
				if (pos >= w && c.TopLength[pos] > length)
				{
					length = c.TopLength[pos];
					distance = w;
				}
				if (c.ChainLength[pos] > length)
				{
					length = c.ChainLength[pos];
					distance = c.ChainDistance[pos];
				}

				if (length >= 2)
				{
					tokens.Add(new Token { Kind = Token.Copy, Length = length, Distance = DistanceCode(c, distance) });
					pos += length;
				}
				else
				{
					tokens.Add(new Token { Kind = Token.Literal, Argb = p[pos] });
					pos++;
				}
			}
			return tokens;
		}

		static int CacheIndex(uint argb, int cacheBits) =>
			(int)((0x1e35a7bdu * argb) >> (32 - cacheBits));

		static List<Token> ApplyColorCache(List<Token> tokens, uint[] p, int cacheBits)
		{
			if (cacheBits == 0)
				return tokens;

			var cache = new uint[1 << cacheBits];
			var result = new List<Token>(tokens.Count);
			var pos = 0;
			foreach (var t in tokens)
			{
				if (t.Kind == Token.Copy)
				{
					for (var i = 0; i < t.Length; i++)
					{
						var a = p[pos + i];
						cache[CacheIndex(a, cacheBits)] = a;
					}
					pos += t.Length;
					result.Add(t);
					continue;
				}

				var argb = p[pos];
				var key = CacheIndex(argb, cacheBits);
				if (cache[key] == argb)
				{
					result.Add(new Token { Kind = Token.Cached, Length = key });
				}
				else
				{
					result.Add(new Token { Kind = Token.Literal, Argb = argb });
					cache[key] = argb;
				}
				pos++;
			}
			return result;
		}

		sealed class Histograms
		{
			public readonly int[] Green, Red, Blue, Alpha, Distance;

			public Histograms(List<Token> tokens, int cacheBits)
			{
				Green = new int[256 + NumLengthCodes + (cacheBits > 0 ? 1 << cacheBits : 0)];
				Red = new int[256];
				Blue = new int[256];
				Alpha = new int[256];
				Distance = new int[NumDistanceCodes];

				foreach (var t in tokens)
				{
					switch (t.Kind)
					{
						case Token.Literal:
							Green[(t.Argb >> 8) & 0xff]++;
							Red[(t.Argb >> 16) & 0xff]++;
							Blue[t.Argb & 0xff]++;
							Alpha[t.Argb >> 24]++;
							break;
						case Token.Cached:
							Green[256 + NumLengthCodes + t.Length]++;
							break;
						default:
							PrefixEncode(t.Length, out var lengthCode, out _, out _);
							Green[256 + lengthCode]++;
							PrefixEncode(t.Distance, out var distanceCode, out _, out _);
							Distance[distanceCode]++;
							break;
					}
				}
			}
		}

		static double[] SymbolCosts(int[] histogram)
		{
			long total = 0;
			foreach (var f in histogram)
				total += f;
			var logTotal = total > 0 ? Math.Log(total, 2) : 0;
			var costs = new double[histogram.Length];
			for (var i = 0; i < histogram.Length; i++)
				costs[i] = histogram[i] > 0 ? logTotal - Math.Log(histogram[i], 2) : logTotal + 4;
			return costs;
		}

		// A shortest-path parse over pixel positions, where edges are literals, cache hits and copies, and
		// edge weights are the bit costs implied by the previous parse. Every pixel is inserted into the
		// color cache regardless of how it is coded, so cache hits are independent of the chosen path.
		static List<Token> CostBasedParse(uint[] p, int w, List<Token> previousTokens, int cacheBits, MatchCandidates c)
		{
			var n = p.Length;
			var h = new Histograms(previousTokens, cacheBits);
			var green = SymbolCosts(h.Green);
			var red = SymbolCosts(h.Red);
			var blue = SymbolCosts(h.Blue);
			var alpha = SymbolCosts(h.Alpha);
			var distance = SymbolCosts(h.Distance);

			var lengthCost = new double[MaxCopyLength + 1];
			for (var l = 1; l <= MaxCopyLength; l++)
			{
				PrefixEncode(l, out var code, out var extraBits, out _);
				lengthCost[l] = green[256 + code] + extraBits;
			}

			var cost = new double[n + 1];
			var from = new int[n + 1];
			var copyDistance = new int[n + 1];
			for (var i = 1; i <= n; i++)
				cost[i] = double.MaxValue;

			var cache = cacheBits > 0 ? new uint[1 << cacheBits] : null;
			var cacheHit = new int[n];

			for (var i = 0; i < n; i++)
			{
				var a = p[i];
				cacheHit[i] = -1;
				if (cache != null)
				{
					var key = CacheIndex(a, cacheBits);
					if (cache[key] == a)
						cacheHit[i] = key;
					cache[key] = a;
				}

				var literalCost = cacheHit[i] >= 0
					? green[256 + NumLengthCodes + cacheHit[i]]
					: green[(a >> 8) & 0xff] + red[(a >> 16) & 0xff] + blue[a & 0xff] + alpha[a >> 24];

				var current = cost[i];
				if (current + literalCost < cost[i + 1])
				{
					cost[i + 1] = current + literalCost;
					from[i + 1] = i;
					copyDistance[i + 1] = 0;
				}

				Relax(i, 1, c.LeftLength[i]);
				if (i >= w)
					Relax(i, w, c.TopLength[i]);
				if (c.ChainDistance[i] != 1 && c.ChainDistance[i] != w)
					Relax(i, c.ChainDistance[i], c.ChainLength[i]);
			}

			void Relax(int i, int dist, int maxLength)
			{
				if (maxLength <= 0)
					return;
				PrefixEncode(DistanceCode(c, dist), out var code, out var extraBits, out _);
				var baseCost = cost[i] + distance[code] + extraBits;

				// Consider every short length, but only the full length of long matches.
				var limit = Math.Min(maxLength, 64);
				for (var l = 1; l <= limit; l++)
					Update(i, l, dist, baseCost + lengthCost[l]);
				if (maxLength > limit)
					Update(i, maxLength, dist, baseCost + lengthCost[maxLength]);
			}

			void Update(int i, int length, int dist, double value)
			{
				if (value < cost[i + length])
				{
					cost[i + length] = value;
					from[i + length] = i;
					copyDistance[i + length] = dist;
				}
			}

			var reversed = new List<Token>();
			for (var pos = n; pos > 0;)
			{
				var start = from[pos];
				if (copyDistance[pos] == 0)
				{
					reversed.Add(cacheHit[start] >= 0
						? new Token { Kind = Token.Cached, Length = cacheHit[start] }
						: new Token { Kind = Token.Literal, Argb = p[start] });
				}
				else
				{
					reversed.Add(new Token { Kind = Token.Copy, Length = pos - start, Distance = DistanceCode(c, copyDistance[pos]) });
				}
				pos = start;
			}
			reversed.Reverse();
			return reversed;
		}

		static void WriteTokens(BitWriter bw, List<Token> tokens, int cacheBits, bool isMainImage)
		{
			if (cacheBits > 0)
			{
				bw.Write(1, 1);
				bw.Write((uint)cacheBits, 4);
			}
			else
			{
				bw.Write(0, 1);
			}

			// No meta prefix codes: a single prefix code group is used for the whole image.
			if (isMainImage)
				bw.Write(0, 1);

			var h = new Histograms(tokens, cacheBits);
			var green = WriteHuffmanCode(bw, h.Green);
			var red = WriteHuffmanCode(bw, h.Red);
			var blue = WriteHuffmanCode(bw, h.Blue);
			var alpha = WriteHuffmanCode(bw, h.Alpha);
			var distance = WriteHuffmanCode(bw, h.Distance);

			foreach (var t in tokens)
			{
				switch (t.Kind)
				{
					case Token.Literal:
						green.Write(bw, (int)(t.Argb >> 8) & 0xff);
						red.Write(bw, (int)(t.Argb >> 16) & 0xff);
						blue.Write(bw, (int)t.Argb & 0xff);
						alpha.Write(bw, (int)(t.Argb >> 24));
						break;
					case Token.Cached:
						green.Write(bw, 256 + NumLengthCodes + t.Length);
						break;
					default:
						PrefixEncode(t.Length, out var lengthCode, out var lengthExtraBits, out var lengthExtra);
						green.Write(bw, 256 + lengthCode);
						bw.Write((uint)lengthExtra, lengthExtraBits);
						PrefixEncode(t.Distance, out var distanceCode, out var distanceExtraBits, out var distanceExtra);
						distance.Write(bw, distanceCode);
						bw.Write((uint)distanceExtra, distanceExtraBits);
						break;
				}
			}
		}

		// Builds length-limited Huffman code lengths by flattening the frequencies until the tree fits.
		static byte[] BuildCodeLengths(int[] frequencies, int maxLength)
		{
			var lengths = new byte[frequencies.Length];
			var symbols = new List<int>();
			for (var i = 0; i < frequencies.Length; i++)
			{
				if (frequencies[i] > 0)
					symbols.Add(i);
			}

			var used = symbols.Count;
			if (used == 0)
				return lengths;
			if (used == 1)
			{
				lengths[symbols[0]] = 1;
				return lengths;
			}

			for (long minimum = 1; ; minimum *= 2)
			{
				var weight = new long[2 * used];
				var parent = new int[2 * used];
				var order = new int[used];
				for (var k = 0; k < used; k++)
				{
					weight[k] = Math.Max(frequencies[symbols[k]], minimum);
					order[k] = k;
				}
				Array.Sort(order, (a, b) => weight[a] != weight[b] ? weight[a].CompareTo(weight[b]) : a.CompareTo(b));

				// Two-queue Huffman construction over the sorted leaves.
				int leafIndex = 0, nodeIndex = used, nodeRead = used, next = used;
				int Pop()
				{
					if (leafIndex < used && (nodeRead >= nodeIndex || weight[order[leafIndex]] <= weight[nodeRead]))
						return order[leafIndex++];
					return nodeRead++;
				}
				for (var k = 0; k < used - 1; k++)
				{
					int a = Pop(), b = Pop();
					weight[next] = weight[a] + weight[b];
					parent[a] = next;
					parent[b] = next;
					next++;
					nodeIndex = next;
				}

				var root = next - 1;
				var depth = new int[next];
				var maxDepth = 0;
				for (var k = root - 1; k >= 0; k--)
				{
					depth[k] = depth[parent[k]] + 1;
					if (k < used && depth[k] > maxDepth)
						maxDepth = depth[k];
				}

				if (maxDepth <= maxLength)
				{
					for (var k = 0; k < used; k++)
						lengths[symbols[k]] = (byte)depth[k];
					return lengths;
				}
			}
		}

		static HuffmanCode CreateCanonicalCode(byte[] lengths)
		{
			var codes = new uint[lengths.Length];
			var countPerLength = new int[16];
			var used = 0;
			foreach (var length in lengths)
			{
				if (length > 0)
				{
					countPerLength[length]++;
					used++;
				}
			}

			var nextCode = new uint[16];
			uint code = 0;
			for (var bits = 1; bits < 16; bits++)
			{
				nextCode[bits] = code;
				code = (code + (uint)countPerLength[bits]) << 1;
			}

			for (var i = 0; i < lengths.Length; i++)
			{
				int length = lengths[i];
				if (length == 0)
					continue;

				// VP8L reads prefix codes least significant bit first, so store the codes bit-reversed.
				uint value = nextCode[length]++, reversed = 0;
				for (var k = 0; k < length; k++)
				{
					reversed = (reversed << 1) | (value & 1);
					value >>= 1;
				}
				codes[i] = reversed;
			}

			return new HuffmanCode(lengths, codes, used <= 1);
		}

		static HuffmanCode WriteHuffmanCode(BitWriter bw, int[] frequencies)
		{
			var lengths = BuildCodeLengths(frequencies, 15);
			int used = 0, first = -1, second = -1;
			for (var i = 0; i < lengths.Length; i++)
			{
				if (lengths[i] == 0)
					continue;
				used++;
				if (first < 0)
					first = i;
				else
					second = i;
			}

			if (used == 0)
			{
				// A simple code with the single symbol 0, which is never used.
				bw.Write(1, 1);
				bw.Write(0, 1);
				bw.Write(0, 1);
				bw.Write(0, 1);
				return new HuffmanCode(lengths, new uint[lengths.Length], true);
			}

			if (used <= 2 && first < 256 && second < 256)
			{
				bw.Write(1, 1);
				bw.Write((uint)(used - 1), 1);
				if (first <= 1)
				{
					bw.Write(0, 1);
					bw.Write((uint)first, 1);
				}
				else
				{
					bw.Write(1, 1);
					bw.Write((uint)first, 8);
				}
				if (used == 2)
					bw.Write((uint)second, 8);
				return CreateCanonicalCode(lengths);
			}

			bw.Write(0, 1);
			WriteCodeLengths(bw, lengths);
			return CreateCanonicalCode(lengths);
		}

		static void WriteCodeLengths(BitWriter bw, byte[] lengths)
		{
			// Run-length tokenize the code lengths (16: repeat previous, 17/18: runs of zeros).
			var tokens = new List<int>();
			var extras = new List<int>();
			var previousNonZero = 8;
			for (var pos = 0; pos < lengths.Length;)
			{
				int value = lengths[pos], run = 1;
				while (pos + run < lengths.Length && lengths[pos + run] == value)
					run++;
				pos += run;

				if (value == 0)
				{
					while (run > 0)
					{
						if (run < 3)
						{
							tokens.Add(0);
							extras.Add(0);
							run--;
						}
						else if (run <= 10)
						{
							tokens.Add(17);
							extras.Add(run - 3);
							run = 0;
						}
						else
						{
							var count = Math.Min(run, 138);
							tokens.Add(18);
							extras.Add(count - 11);
							run -= count;
						}
					}
				}
				else
				{
					if (value != previousNonZero)
					{
						tokens.Add(value);
						extras.Add(0);
						run--;
						previousNonZero = value;
					}
					while (run >= 3)
					{
						var count = Math.Min(run, 6);
						tokens.Add(16);
						extras.Add(count - 3);
						run -= count;
					}
					while (run > 0)
					{
						tokens.Add(value);
						extras.Add(0);
						run--;
					}
				}
			}

			// Trailing zero lengths are implied when an explicit token count (max_symbol) is written.
			var trimmed = tokens.Count;
			while (trimmed > 0 && (tokens[trimmed - 1] == 0 || tokens[trimmed - 1] == 17 || tokens[trimmed - 1] == 18))
				trimmed--;
			var writeMaxSymbol = trimmed < tokens.Count && trimmed >= 2;
			var count2 = writeMaxSymbol ? trimmed : tokens.Count;

			var frequencies = new int[19];
			for (var i = 0; i < count2; i++)
				frequencies[tokens[i]]++;
			var codeLengthCode = CreateCanonicalCode(BuildCodeLengths(frequencies, 7));

			var numCodes = 19;
			while (numCodes > 4 && codeLengthCode.Lengths[CodeLengthOrder[numCodes - 1]] == 0)
				numCodes--;
			bw.Write((uint)(numCodes - 4), 4);
			for (var i = 0; i < numCodes; i++)
				bw.Write(codeLengthCode.Lengths[CodeLengthOrder[i]], 3);

			if (writeMaxSymbol)
			{
				var value = trimmed - 2;
				var k = 0;
				while (k < 7 && (value >> (2 + 2 * k)) != 0)
					k++;
				bw.Write(1, 1);
				bw.Write((uint)k, 3);
				bw.Write((uint)value, 2 + 2 * k);
			}
			else
			{
				bw.Write(0, 1);
			}

			for (var i = 0; i < count2; i++)
			{
				codeLengthCode.Write(bw, tokens[i]);
				switch (tokens[i])
				{
					case 16:
						bw.Write((uint)extras[i], 2);
						break;
					case 17:
						bw.Write((uint)extras[i], 3);
						break;
					case 18:
						bw.Write((uint)extras[i], 7);
						break;
				}
			}
		}

		sealed class HuffmanCode
		{
			readonly uint[] codes;
			readonly bool isSingleSymbol;

			public HuffmanCode(byte[] lengths, uint[] codes, bool isSingleSymbol)
			{
				Lengths = lengths;
				this.codes = codes;
				this.isSingleSymbol = isSingleSymbol;
			}

			public byte[] Lengths { get; }

			// A code with a single symbol takes no bits in the bitstream.
			public void Write(BitWriter bw, int symbol)
			{
				if (!isSingleSymbol)
					bw.Write(codes[symbol], Lengths[symbol]);
			}
		}

		sealed class BitWriter
		{
			readonly MemoryStream stream = new MemoryStream();
			ulong accumulator;
			int bitCount;

			public long BitLength => stream.Length * 8 + bitCount;

			public void Write(uint bits, int count)
			{
				if (count == 0)
					return;
				accumulator |= (ulong)bits << bitCount;
				bitCount += count;
				while (bitCount >= 8)
				{
					stream.WriteByte((byte)accumulator);
					accumulator >>= 8;
					bitCount -= 8;
				}
			}

			public byte[] ToArray()
			{
				if (bitCount > 0)
				{
					stream.WriteByte((byte)accumulator);
					accumulator = 0;
					bitCount = 0;
				}
				return stream.ToArray();
			}
		}
	}
}
