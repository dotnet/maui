using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Build.Framework;
using SkiaSharp;

namespace Microsoft.Maui.Resizetizer
{
	internal abstract class SkiaSharpTools
	{
		internal const int ERROR_ACCESS_DENIED = -2147024891;
		internal const int ERROR_SHARING_VIOLATION = -2147024864;

		static SkiaSharpTools()
		{
			// DO NOT DELETE!
			// Because we are doing dangerous things - like using a net462 assembly in a netstandard2.0 assembly
			// we need to make sure the correct dependencies are loaded. We use net462 because this has special
			// native library loading logic for the .NET Framework (Visual Studio). 
			var span = (Span<SKPoint>)new SKPoint[1];
			span[0] = new SKPoint();
		}

		public static SkiaSharpTools Create(bool isVector, string filename, SKSize? baseSize, SKColor? backgroundColor, SKColor? tintColor, ResizeQuality quality, ILogger logger)
			=> isVector
				? new SkiaSharpSvgTools(filename, baseSize, backgroundColor, tintColor, quality, logger) as SkiaSharpTools
				: new SkiaSharpRasterTools(filename, baseSize, backgroundColor, tintColor, quality, logger);

		public static SkiaSharpTools CreateImaginary(SKColor? backgroundColor, ILogger logger)
			=> new SkiaSharpImaginaryTools(backgroundColor, logger);

		public SkiaSharpTools(ResizeImageInfo info, ILogger logger)
			: this(info.Filename, info.BaseSize, info.Color, info.TintColor, info.Quality, logger)
		{
		}

		public SkiaSharpTools(string filename, SKSize? baseSize, SKColor? backgroundColor, SKColor? tintColor, ResizeQuality quality, ILogger logger)
		{
			Logger = logger;
			Filename = filename;
			BaseSize = baseSize;
			BackgroundColor = backgroundColor;
			Paint = new SKPaint
			{
				IsAntialias = true,
			};

			if (tintColor is SKColor tint)
			{
				Logger?.Log($"Detected a tint color of {tint}");
				Paint.ColorFilter = SKColorFilter.CreateBlendMode(tint, SKBlendMode.SrcIn);
			}

			Quality = Enum.IsDefined(typeof(ResizeQuality), quality) ? quality : ResizeQuality.Auto;

			// Map ResizeQuality to SKSamplingOptions which controls actual resampling.
			// Auto preserves the original bilinear+mipmaps behavior for backward compatibility.
			SamplingOptions = Quality switch
			{
				ResizeQuality.Best => new SKSamplingOptions(SKCubicResampler.Mitchell),
				ResizeQuality.Fastest => new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None),
				// Auto and default preserve the original hardcoded behavior
				_ => new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear),
			};
		}

		public string Filename { get; }

		public SKSize? BaseSize { get; }

		public SKColor? BackgroundColor { get; }

		public ILogger Logger { get; }

		public SKPaint Paint { get; }

		public ResizeQuality Quality { get; }

		public SKSamplingOptions SamplingOptions { get; }

		public FileRetryPolicy RetryPolicy { get; set; } = FileRetryPolicy.Default;

		public void Resize(DpiPath dpi, string destination, double additionalScale = 1.0, bool dpiSizeIsAbsolute = false, bool losslessWebP = false)
		{
			var sw = new Stopwatch();
			sw.Start();

			var originalSize = GetOriginalSize();
			var absoluteSize = dpiSizeIsAbsolute ? dpi.Size : null;
			var (scaledSize, scale) = GetScaledSize(originalSize, dpi, absoluteSize);
			var (canvasSize, _) = GetCanvasSize(dpi, null, this);

			using (var tempBitmap = new SKBitmap(canvasSize.Width, canvasSize.Height))
			{
				Draw(tempBitmap, additionalScale, originalSize, scale, scaledSize);
				if (losslessWebP)
				{
					var webp = EncodeLosslessWebP(tempBitmap);
					Save(destination, stream => stream.Write(webp, 0, webp.Length));
				}
				else
				{
					Save(destination, stream => tempBitmap.Encode(stream, SKEncodedImageFormat.Png, 100));
				}
			}

			sw.Stop();
			Logger?.Log($"Save Image took {sw.ElapsedMilliseconds}ms ({destination})");
		}

		public static (SKSizeI Scaled, SKSize Unscaled) GetCanvasSize(DpiPath dpi, SKSize? baseSize = null, SkiaSharpTools baseTools = null)
		{
			// if an explicit size was given by the type of image, use that
			if (dpi.Size is SKSize size)
			{
				var scale = (float)dpi.Scale;
				var scaled = new SKSizeI(
					(int)(size.Width * scale),
					(int)(size.Height * scale));
				return (scaled, size);
			}

			// if an explicit size was given in the csproj, use that
			if (baseSize is SKSize bs)
			{
				var scale = (float)dpi.Scale;
				var scaled = new SKSizeI(
					(int)(bs.Width * scale),
					(int)(bs.Height * scale));
				return (scaled, bs);
			}

			// try determine the best size based on the loaded image
			if (baseTools is not null)
			{
				var baseOriginalSize = baseTools.GetOriginalSize();
				var (baseScaledSize, _) = baseTools.GetScaledSize(baseOriginalSize, dpi.Scale);
				return (baseScaledSize, baseOriginalSize);
			}

			throw new InvalidOperationException("The canvas size cannot be calculated if there is no size to start from (DPI size, BaseSize or image size).");
		}

		void Draw(SKBitmap tempBitmap, double additionalScale, SKSize originalSize, float scale, SKSizeI scaledSize)
		{
			using var canvas = new SKCanvas(tempBitmap);

			var canvasSize = tempBitmap.Info.Size;

			// clear
			canvas.Clear(BackgroundColor ?? SKColors.Transparent);

			// center the drawing
			canvas.Translate(
				(canvasSize.Width - scaledSize.Width) / 2,
				(canvasSize.Height - scaledSize.Height) / 2);

			// apply initial scale to size the image to fit the canvas
			canvas.Scale(scale, scale);

			// apply additional user scaling
			if (additionalScale != 1.0)
			{
				var userFgScale = (float)additionalScale;

				// add the user scale to the main scale
				scale *= userFgScale;

				// work out the center as if the canvas was exactly the same size as the foreground
				var fgCenterX = originalSize.Width / 2;
				var fgCenterY = originalSize.Height / 2;

				// scale to the user scale, centering
				canvas.Scale(userFgScale, userFgScale, fgCenterX, fgCenterY);
			}

			// draw
			DrawUnscaled(canvas, scale);
		}

		// The managed encoder needs tens of bytes of working memory per pixel, so very large images use
		// SkiaSharp's faster (but less effective) lossless WebP encoder instead.
		internal const int MaxManagedWebPPixels = 2048 * 2048;

		internal static byte[] EncodeLosslessWebP(SKBitmap bitmap)
		{
			using var source = bitmap.PeekPixels();
			var info = new SKImageInfo(bitmap.Width, bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
			var pixels = new uint[info.Width * info.Height];
			var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
			try
			{
				if (!source.ReadPixels(info, handle.AddrOfPinnedObject(), info.RowBytes, 0, 0))
					throw new InvalidOperationException("Unable to read the image pixels.");

				if ((long)info.Width * info.Height > MaxManagedWebPPixels)
				{
					using var pixmap = new SKPixmap(info, handle.AddrOfPinnedObject());
					using var data = pixmap.Encode(new SKWebpEncoderOptions(SKWebpEncoderCompression.Lossless, 100));
					return data.ToArray();
				}
			}
			finally
			{
				handle.Free();
			}

			// On little-endian platforms, BGRA bytes read as 0xAARRGGBB values.
			if (!BitConverter.IsLittleEndian)
			{
				for (var i = 0; i < pixels.Length; i++)
				{
					var p = pixels[i];
					pixels[i] = (p >> 24) | ((p >> 8) & 0xff00) | ((p << 8) & 0xff0000) | (p << 24);
				}
			}

			return WebPLosslessEncoder.Encode(pixels, info.Width, info.Height);
		}

		void Save(string destination, Action<Stream> write)
		{
			var extension = Path.GetExtension(destination);
			var isJpeg = extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
				extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase);
			var format = isJpeg && IsFullyOpaque(tempBitmap)
				? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png;
			int attempt = 0;
			AbsolutePath file = new(destination);
			int attempts = RetryPolicy.Attempts;
			int delay = RetryPolicy.DelayMilliseconds;
			while (attempt <= attempts)
			{
				try
				{
					using var stream = File.Create(file);
					write(stream);
					return;
				}
				catch (Exception ex)
				{
					switch (ex)
					{
						case UnauthorizedAccessException:
						case IOException:
							var code = Marshal.GetHRForException(ex);
							if ((code != ERROR_ACCESS_DENIED && code != ERROR_SHARING_VIOLATION) || attempt >= attempts)
							{
								throw;
							}
							break;
						default:
							throw;
					}
					attempt++;
					Thread.Sleep(delay);
				}
			}
		}

		static bool IsFullyOpaque(SKBitmap bitmap)
		{
			// Resize allocates a tightly packed, native 32-bit bitmap (RGBA or BGRA), with alpha in the fourth byte.
			var pixels = bitmap.GetPixelSpan();
			for (var i = 3; i < pixels.Length; i += 4)
			{
				if (pixels[i] != byte.MaxValue)
					return false;
			}

			return true;
		}

		public abstract SKSize GetOriginalSize();

		public abstract void DrawUnscaled(SKCanvas canvas, float scale);

		public (SKSizeI, float) GetScaledSize(SKSize originalSize, DpiPath dpi, SKSize? absoluteSize = null) =>
			GetScaledSize(originalSize, dpi.Scale, absoluteSize ?? dpi.Size);

		public (SKSizeI, float) GetScaledSize(SKSize originalSize, decimal resizeRatio, SKSize? absoluteSize = null)
		{
			var sourceNominalWidth = (int)(absoluteSize?.Width ?? BaseSize?.Width ?? originalSize.Width);
			var sourceNominalHeight = (int)(absoluteSize?.Height ?? BaseSize?.Height ?? originalSize.Height);

			// Find the actual size of the image
			var sourceActualWidth = (double)originalSize.Width;
			var sourceActualHeight = (double)originalSize.Height;

			// Figure out what the ratio to convert the actual image size to the nominal size is
			var nominalRatio = Math.Min(
				sourceNominalWidth / sourceActualWidth,
				sourceNominalHeight / sourceActualHeight);

			// Multiply nominal ratio by the resize ratio to get our final ratio we actually adjust by
			var adjustRatio = nominalRatio * (double)resizeRatio;

			// Figure out our scaled width and height to make a new canvas for
			var scaledWidth = sourceActualWidth * adjustRatio;
			var scaledHeight = sourceActualHeight * adjustRatio;
			var scaledSize = new SKSizeI(
				(int)Math.Round(scaledWidth),
				(int)Math.Round(scaledHeight));

			return (scaledSize, (float)adjustRatio);
		}
	}
}
