using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class UriImageSourceServiceTests
	{
		[Theory]
		[InlineData(typeof(FileImageSourceStub))]
		[InlineData(typeof(FontImageSourceStub))]
		[InlineData(typeof(StreamImageSourceStub))]
		public async Task ThrowsForIncorrectTypes([DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type type)
		{
			var service = new UriImageSourceService();

			var imageSource = (ImageSourceStub)Activator.CreateInstance(type);

			await Assert.ThrowsAsync<InvalidCastException>(() => service.GetImageAsync(imageSource));
		}

		[Theory]
		[InlineData("https://test.com/file", "{hash}")]
		[InlineData("https://test.com/file#test", "{hash}")]
		[InlineData("https://test.com/file#test=123", "{hash}")]
		[InlineData("https://test.com/file?test", "{hash}")]
		[InlineData("https://test.com/file?test=123", "{hash}")]
		[InlineData("https://test.com/file.png", "{hash}.png")]
		[InlineData("https://test.com/file.jpg", "{hash}.jpg")]
		[InlineData("https://test.com/file.gif", "{hash}.gif")]
		[InlineData("https://test.com/file.jpg?ids", "{hash}.jpg")]
		[InlineData("https://test.com/file.jpg?id=123", "{hash}.jpg")]
		[InlineData("https://test.com/file.gif#id=123", "{hash}.gif")]
		[InlineData("https://test.com/file.gif#ids", "{hash}.gif")]
		public void CachedFilenameIsCorrectAndValid(string uri, string expected)
		{
			using var algorithm = new Crc64HashAlgorithm();
			var hashed = algorithm.ComputeHashString(uri);
			expected = expected.Replace("{hash}", hashed, StringComparison.OrdinalIgnoreCase);

			var service = new UriImageSourceService();

			var filename = service.GetCachedFileName(new UriImageSourceStub { Uri = new Uri(uri) });

			Assert.Equal(expected, filename);
		}

		[Fact]
		public Task CachedImageHonorsCacheValidity() => MainThread.InvokeOnMainThreadAsync(async () =>
		{
			var path = Path.Combine(Path.GetTempPath(), $"maui-image-test-{Guid.NewGuid():N}");
			using var loader = new UriImageLoader(new ImageLoadingOptions { CacheDirectory = path, MemoryCacheSizeLimit = 0 });
			var now = DateTimeOffset.UtcNow;
			loader.UtcNow = () => now;
			var service = new UriImageSourceService(logger: null, loader);
			using var original = CreateBitmapStream(2, 3, Colors.Red);
			using var refreshed = CreateBitmapStream(4, 5, Colors.Blue);
			var source = new CachedImageSource(((MemoryStream)original).ToArray(), ((MemoryStream)refreshed).ToArray())
			{
				CacheValidity = TimeSpan.FromMinutes(1),
			};

			try
			{
				using var first = await service.GetImageAsync(source);
				using var fresh = await service.GetImageAsync(source);
				Assert.Equal(1, source.Requests);
				Assert.Equal(2, (int)first.Value.CGImage.Width);
				Assert.Equal(2, (int)fresh.Value.CGImage.Width);
				now += TimeSpan.FromMinutes(2);
				using var expired = await service.GetImageAsync(source);
				Assert.Equal(2, source.Requests);
				Assert.Equal(4, (int)expired.Value.CGImage.Width);
			}
			finally
			{
				await loader.ClearAsync();
				if (Directory.Exists(path))
					Directory.Delete(path, recursive: true);
			}
		});

		sealed class CachedImageSource(byte[] original, byte[] refreshed)
			: UriImageSourceStub("https://example.com/image.png"), IStreamImageSource
		{
			public int Requests { get; private set; }

			public Task<Stream> GetStreamAsync(CancellationToken cancellationToken = default) =>
				Task.FromResult<Stream>(new MemoryStream(++Requests == 1 ? original : refreshed, writable: false));
		}
	}
}