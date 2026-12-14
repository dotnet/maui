using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml.Media.Imaging;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class StreamImageSourceServiceTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task GetImageAsyncDecodesSeekableAndNonSeekableStreams(bool seekable) => MainThread.InvokeOnMainThreadAsync(async () =>
		{
			using var png = (MemoryStream)CreateBitmapStream(2, 3, Colors.Red);
			using Stream stream = seekable ? new MemoryStream(png.ToArray()) : new NonSeekableStream(png.ToArray());
			using var result = await new StreamImageSourceService().GetImageSourceAsync(new StreamImageSourceStub(stream));

			var bitmap = Assert.IsType<BitmapImage>(result.Value);
			Assert.Equal(2, bitmap.PixelWidth);
			Assert.Equal(3, bitmap.PixelHeight);
		});

		sealed class NonSeekableStream(byte[] bytes) : MemoryStream(bytes, writable: false)
		{
			public override bool CanSeek => false;
			public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
			public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();
		}
	}
}
