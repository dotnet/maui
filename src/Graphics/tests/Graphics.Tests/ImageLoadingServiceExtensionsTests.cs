using System;
using System.IO;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class ImageLoadingServiceExtensionsTests
{
	[Theory]
	[InlineData("FFD8FFE0", ImageFormat.Jpeg)]
	[InlineData("474946383761", ImageFormat.Gif)]
	[InlineData("474946383961", ImageFormat.Gif)]
	[InlineData("49492A00", ImageFormat.Tiff)]
	[InlineData("4D4D002A", ImageFormat.Tiff)]
	[InlineData("424D", ImageFormat.Bmp)]
	[InlineData("89504E470D0A1A0A", ImageFormat.Png)]
	[InlineData("FFD8", ImageFormat.Png)]
	[InlineData("", ImageFormat.Png)]
	public void FromBytesPassesImageFormatToLoader(string header, ImageFormat expected)
	{
		var loader = new RecordingImageLoadingService();

		loader.FromBytes(Convert.FromHexString(header));

		Assert.Equal(expected, loader.Format);
	}

	sealed class RecordingImageLoadingService : IImageLoadingService
	{
		public ImageFormat? Format { get; private set; }

		public IImage FromStream(Stream stream, ImageFormat format)
		{
			Assert.Equal(0, stream.Position);
			Format = format;
			return null;
		}
	}
}
