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
		Directory.CreateDirectory(DestinationDirectory);
		var source = Path.Combine(DestinationDirectory, "source" + extension);
		using (var bitmap = new SKBitmap(32, 16))
		{
			bitmap.Erase(SKColors.SeaGreen);
			using var stream = File.Create(source);
			Assert.True(bitmap.Encode(stream, expected, 100));
		}

		var info = new ResizeImageInfo { Filename = source, Resize = true };
		var resizer = new Resizer(info, Path.Combine(DestinationDirectory, "output"), new TestLogger());
		var result = resizer.Resize(new DpiPath("", 0.5m), inputsFile: null);

		Assert.Equal(extension, Path.GetExtension(result.Filename));
		using var codec = SKCodec.Create(result.Filename);
		Assert.NotNull(codec);
		Assert.Equal(expected, codec.EncodedFormat);
		Assert.Equal(16, codec.Info.Width);
		Assert.Equal(8, codec.Info.Height);
	}
}
