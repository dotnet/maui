using System;
using System.Runtime.InteropServices;
using SkiaSharp;
using Xunit;

namespace Microsoft.Maui.Resizetizer.Tests
{
	public class WebPLosslessEncoderTests
	{
		[Theory]
		[InlineData(1, 1)]
		[InlineData(1, 7)]
		[InlineData(9, 1)]
		[InlineData(17, 13)]
		[InlineData(64, 64)]
		[InlineData(301, 77)]
		public void EncodedImageDecodesToIdenticalPixels(int width, int height)
		{
			var random = new Random(width * 1000 + height);
			var pixels = new uint[width * height];
			for (var i = 0; i < pixels.Length; i++)
			{
				var x = i % width;
				var y = i / width;
				pixels[i] = (i % 5) switch
				{
					// Smooth gradients, flat runs, repeated patterns, noise and fully transparent pixels with color.
					0 => 0xff000000u | (uint)(x * 255 / width) << 16 | (uint)(y * 255 / height) << 8,
					1 => 0x80336699u,
					2 => pixels[Math.Max(0, i - 3)],
					3 => (uint)random.Next() ^ ((uint)random.Next() << 16),
					_ => 0x00ff8040u | (uint)(x & 0xff),
				};
			}

			var webp = WebPLosslessEncoder.Encode(pixels, width, height);

			Assert.Equal(pixels, Decode(webp, width, height));
		}

		[Fact]
		public void OpaqueImageHasNoAlphaFlag()
		{
			var pixels = new uint[16 * 16];
			for (var i = 0; i < pixels.Length; i++)
				pixels[i] = 0xff000000u | (uint)(i * 997);

			var webp = WebPLosslessEncoder.Encode(pixels, 16, 16);

			Assert.Equal(pixels, Decode(webp, 16, 16));
			using var codec = SKCodec.Create(new SKMemoryStream(webp));
			Assert.Equal(SKAlphaType.Opaque, codec.Info.AlphaType);
		}

		static uint[] Decode(byte[] webp, int width, int height)
		{
			using var codec = SKCodec.Create(new SKMemoryStream(webp));
			Assert.NotNull(codec);
			Assert.Equal(SKEncodedImageFormat.Webp, codec.EncodedFormat);
			Assert.Equal(new SKSizeI(width, height), codec.Info.Size);

			var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
			var pixels = new uint[width * height];
			var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
			try
			{
				Assert.Equal(SKCodecResult.Success, codec.GetPixels(info, handle.AddrOfPinnedObject()));
			}
			finally
			{
				handle.Free();
			}
			return pixels;
		}
	}
}
