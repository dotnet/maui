using System;
using System.IO;
using Microsoft.Maui.Graphics.Skia;
using SkiaSharp;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class SkiaResizeLifetimeTests
{
	[Theory]
	[InlineData(ResizeMode.Fit, false)]
	[InlineData(ResizeMode.Fit, true)]
	[InlineData(ResizeMode.Bleed, false)]
	[InlineData(ResizeMode.Bleed, true)]
	[InlineData(ResizeMode.Stretch, false)]
	[InlineData(ResizeMode.Stretch, true)]
	public void ResizedImageOwnsUsablePixelsAfterReturn(ResizeMode mode, bool disposeOriginal)
	{
		var bitmap = new SKBitmap(40, 20);
		bitmap.Erase(SKColors.Red);
		using var original = new SkiaImage(bitmap);
		using var resized = Assert.IsType<SkiaImage>(original.Resize(20, 20, mode, disposeOriginal));

		Assert.NotEqual(IntPtr.Zero, resized.PlatformRepresentation.Handle);
		Assert.Equal(20, resized.Width);
		Assert.Equal(20, resized.Height);
		Assert.Equal(disposeOriginal, bitmap.Handle == IntPtr.Zero);
		Assert.Equal(SKColors.Red, resized.PlatformRepresentation.GetPixel(10, 10));
		using var stream = new MemoryStream();
		resized.Save(stream, ImageFormat.Png);
		stream.Position = 0;
		using var decoded = SKBitmap.Decode(stream);
		Assert.Equal(20, decoded.Width);
		Assert.Equal(20, decoded.Height);
		Assert.Equal(SKColors.Red, decoded.GetPixel(10, 10));
	}
}
