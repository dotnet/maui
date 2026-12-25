using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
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

		[Fact]
		public Task GetImageSourceAsyncCancelsWhileBufferingNonSeekableStream() =>
			InvokeOnMainThreadAsync(async () =>
			{
				using var cancellation = new CancellationTokenSource();
				using var png = Assert.IsType<MemoryStream>(CreateBitmapStream(16, 24, Colors.Red));
				using var stream = new CancelDuringCopyStream(png.ToArray(), cancellation);
				var source = new StreamImageSourceStub(stream);
				var service = new StreamImageSourceService();

				await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
				{
					using var result = await service.GetImageSourceAsync(source, cancellationToken: cancellation.Token);
				});
			});

		sealed class CancelDuringCopyStream(byte[] png, CancellationTokenSource cancellation) : MemoryStream(png, writable: false)
		{
			readonly byte[] _png = png;

			public override bool CanSeek => false;
			public override long Length => throw new NotSupportedException();
			public override long Position
			{
				get => throw new NotSupportedException();
				set => throw new NotSupportedException();
			}

			public override async Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
			{
				Assert.Equal(cancellation.Token, cancellationToken);
				await destination.WriteAsync(_png.AsMemory(0, 1), cancellationToken);
				cancellation.Cancel();

				// Simulate a source that finishes copying despite cancellation.
				await destination.WriteAsync(_png.AsMemory(1));
			}

			public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
		}
	}
}
