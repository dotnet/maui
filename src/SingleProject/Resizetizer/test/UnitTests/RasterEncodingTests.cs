using System.IO;
using SkiaSharp;
using Xunit;

namespace Microsoft.Maui.Resizetizer.Tests;

public class RasterEncodingTests(ITestOutputHelper output) : BaseTest(output)
{
	[Theory]
	[InlineData(".jpg", SKEncodedImageFormat.Jpeg)]
	[InlineData(".jpeg", SKEncodedImageFormat.Jpeg)]
	[InlineData(".JPG", SKEncodedImageFormat.Jpeg)]
	[InlineData(".JPEG", SKEncodedImageFormat.Jpeg)]
	[InlineData(".png", SKEncodedImageFormat.Png)]
	[InlineData(".PNG", SKEncodedImageFormat.Png)]
	public void ResizedRasterUsesItsFileEncoding(string extension, SKEncodedImageFormat expected)
	{
		var info = new ResizeImageInfo { Filename = CreateSource(extension, expected), Resize = true };
		var resizer = new Resizer(info, Path.Combine(DestinationDirectory, "output"), new TestLogger());
		var result = resizer.Resize(new DpiPath("", 0.5m), inputsFile: null);

		Assert.Equal(extension, Path.GetExtension(result.Filename));
		using var codec = SKCodec.Create(result.Filename);
		Assert.NotNull(codec);
		Assert.Equal(expected, codec.EncodedFormat);
		Assert.Equal(16, codec.Info.Width);
		Assert.Equal(8, codec.Info.Height);
	}

	[Theory]
	[InlineData(true, false, false, 128, SKEncodedImageFormat.Png)]
	[InlineData(false, false, true, 0, SKEncodedImageFormat.Png)]
	[InlineData(true, true, false, 255, SKEncodedImageFormat.Jpeg)]
	public void ResizedJpegPreservesRenderedTransparency(bool tint, bool opaqueBackground, bool padded, byte expectedAlpha, SKEncodedImageFormat expected)
	{
		var info = new ResizeImageInfo
		{
			Filename = CreateSource(".jpg", SKEncodedImageFormat.Jpeg),
			Resize = true,
			TintColor = tint ? SKColors.Red.WithAlpha(128) : null,
			Color = opaqueBackground ? SKColors.White : null,
		};
		var resizer = new Resizer(info, Path.Combine(DestinationDirectory, "output"), new TestLogger());
		var result = resizer.Resize(new DpiPath("", 0.5m, size: padded ? new SKSize(32, 32) : null), inputsFile: null);

		using var codec = SKCodec.Create(result.Filename);
		Assert.NotNull(codec);
		Assert.Equal(expected, codec.EncodedFormat);
		using var bitmap = SKBitmap.Decode(codec);
		Assert.Equal(expectedAlpha, bitmap.GetPixel(bitmap.Width / 2, 0).Alpha);
	}

	string CreateSource(string extension, SKEncodedImageFormat format)
	{
		Directory.CreateDirectory(DestinationDirectory);
		var source = Path.Combine(DestinationDirectory, "source" + extension);
		using var bitmap = new SKBitmap(32, 16);
		bitmap.Erase(SKColors.SeaGreen);
		using var stream = File.Create(source);
		Assert.True(bitmap.Encode(stream, format, 100));
		return source;
	}
}
