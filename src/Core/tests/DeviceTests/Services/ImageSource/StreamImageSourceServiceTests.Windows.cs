using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml.Media.Imaging;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class StreamImageSourceServiceTests
	{
		[Fact]
		public Task GetImageSourceAsyncDecodesNonSeekableStream() =>
			InvokeOnMainThreadAsync(async () =>
			{
				using var png = CreateBitmapStream(16, 24, Colors.Red);
				using var compressed = new MemoryStream();
				using (var gzip = new GZipStream(compressed, CompressionMode.Compress, leaveOpen: true))
				{
					await png.CopyToAsync(gzip);
				}

				compressed.Position = 0;
				var source = new StreamImageSourceStub(() => new GZipStream(compressed, CompressionMode.Decompress, leaveOpen: true));
				var service = new StreamImageSourceService();

				using var result = await service.GetImageSourceAsync(source);
				var image = Assert.IsType<BitmapImage>(result?.Value);
				Assert.Equal(16, image.PixelWidth);
				Assert.Equal(24, image.PixelHeight);
			});
	}
}
