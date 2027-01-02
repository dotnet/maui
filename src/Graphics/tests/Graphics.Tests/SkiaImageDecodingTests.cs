using System;
using System.IO;
using System.Text;
using Microsoft.Maui.Graphics.Skia;
using SkiaSharp;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class SkiaImageDecodingTests
{
	[Theory]
	[InlineData(false, "")]
	[InlineData(true, "")]
	[InlineData(false, "this is not image data")]
	[InlineData(true, "this is not image data")]
	public void InvalidImageDataThrowsArgumentException(bool useService, string data)
	{
		using var stream = new MemoryStream(Encoding.UTF8.GetBytes(data));
		Assert.Throws<ArgumentException>(() => Load(stream, useService));
	}

	[Theory]
	[InlineData(false, SKEncodedImageFormat.Png)]
	[InlineData(true, SKEncodedImageFormat.Png)]
	[InlineData(false, SKEncodedImageFormat.Jpeg)]
	[InlineData(true, SKEncodedImageFormat.Jpeg)]
	public void ValidImageDataRemainsUsable(bool useService, SKEncodedImageFormat format)
	{
		using var bitmap = new SKBitmap(8, 6);
		bitmap.Erase(SKColors.Red);
		using var encoded = bitmap.Encode(format, 100);
		using var stream = new MemoryStream(encoded.ToArray());
		using var image = Assert.IsType<SkiaImage>(Load(stream, useService));

		Assert.Equal(8, image.Width);
		Assert.Equal(6, image.Height);
		var pixel = image.PlatformRepresentation.GetPixel(4, 3);
		Assert.InRange(pixel.Red, (byte)250, (byte)255);
		Assert.InRange(pixel.Green, (byte)0, (byte)5);
		Assert.InRange(pixel.Blue, (byte)0, (byte)5);
	}

	static IImage Load(Stream stream, bool useService) => useService
		? new SkiaImageLoadingService().FromStream(stream)
		: SkiaImage.FromStream(stream);
}
