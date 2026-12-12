using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Storage;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	[Collection(nameof(FileSystemCollection))]
	public class UriImageSourceTests : BaseTestFixture
	{
		readonly bool _useStreamingCache = AppContext.TryGetSwitch(UriImageSource.UseStreamingCacheSwitch, out var enabled) && enabled;

		public UriImageSourceTests() => AppContext.SetSwitch(UriImageSource.UseStreamingCacheSwitch, true);

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				AppContext.SetSwitch(UriImageSource.UseStreamingCacheSwitch, _useStreamingCache);
			base.Dispose(disposing);
		}

		[Fact]
		public async Task StandaloneStreamIsSeekableByDefault()
		{
			AppContext.SetSwitch(UriImageSource.UseStreamingCacheSwitch, false);
			using var server = new LoopbackHttpServer([1, 2, 3]);
			IStreamImageSource source = new UriImageSource { Uri = server.Uri, CachingEnabled = false };

			using var stream = await source.GetStreamAsync();
			Assert.True(stream.CanSeek);
			Assert.Equal(3, stream.Length);
			Assert.Equal(1, stream.ReadByte());
			stream.Position = 0;
			Assert.Equal([1, 2, 3], await ReadAllBytesAsync(stream));
		}

		[Fact]
		public async Task ConfiguredLoaderSharesItsCacheWithStreamSource()
		{
			using var cache = new TemporaryDirectory();
			var handler = new TestHttpHandler(() => new ByteArrayContent([1, 2, 3]));
			var builder = MauiApp.CreateBuilder();
			builder.ConfigureImageLoading(options =>
			{
				options.CacheDirectory = cache.Path;
				options.HttpMessageHandlerFactory = () => handler;
			});
			using var app = builder.Build();
			var oldApp = IPlatformApplication.Current;
			IPlatformApplication.Current = new TestPlatformApplication(app.Services);
			var uri = new Uri("https://example.com/image.png");
			IStreamImageSource source = new UriImageSource { Uri = uri };

			try
			{
				using var first = await source.GetStreamAsync();
				var loader = app.Services.GetRequiredService<UriImageLoader>();
				Assert.Equal([1, 2, 3], await ReadAllBytesAsync(first));
				Assert.Equal([1, 2, 3], await loader.LoadAsync(uri, true, TimeSpan.FromDays(1)));
				Assert.Equal(1, handler.Requests);

				await app.Services.GetRequiredService<IImageCache>().RemoveAsync(uri);
				using var refreshed = await source.GetStreamAsync();
				Assert.Equal([1, 2, 3], await ReadAllBytesAsync(refreshed));
				Assert.Equal(2, handler.Requests);
			}
			finally
			{
				IPlatformApplication.Current = oldApp;
			}
		}

		[Fact]
		public async Task StreamingResponseBodyHasDeadlineWithoutCallerCancellation()
		{
			using var server = new LoopbackHttpServer([1, 2], chunkDelay: TimeSpan.FromSeconds(30), chunkSize: 1);
			using var client = new HttpClient();
			using var stream = await StreamWrapper.GetStreamAsync(server.Uri, default, client, bodyTimeout: TimeSpan.FromMilliseconds(250));

			var error = await Assert.ThrowsAsync<TimeoutException>(() => ReadAllBytesAsync(stream).WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.Equal("Downloading the image response body timed out.", error.Message);
		}

		[Fact]
		public async Task StreamingResponseCanOutlastIdleDeadlineWhileMakingProgress()
		{
			byte[] bytes = [1, 2, 3, 4, 5, 6];
			using var server = new LoopbackHttpServer(bytes, chunkDelay: TimeSpan.FromMilliseconds(175), chunkSize: 1);
			using var client = new HttpClient();
			using var stream = await StreamWrapper.GetStreamAsync(
				server.Uri, default, client, bodyTimeout: TimeSpan.FromMilliseconds(650));

			Assert.Equal(bytes, await ReadAllBytesAsync(stream).WaitAsync(TimeSpan.FromSeconds(5)));
		}

		[Fact]
		public async Task StreamingResponsesHoldSharedDownloadSlotsUntilBodyCompletes()
		{
			var uri = new Uri("https://example.com/image.png");
			var streams = new Stream[ImageLoadingOptions.DefaultMaxConcurrentDownloads];
			using var client = new HttpClient(new TestHttpHandler(() => new ByteArrayContent([1, 2, 3])));
			var nextHandler = new TestHttpHandler(() => new ByteArrayContent([9]));
			using var nextClient = new HttpClient(nextHandler);
			using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
			try
			{
				for (var i = 0; i < streams.Length; i++)
				{
					streams[i] = await StreamWrapper.GetStreamAsync(uri, cancellation.Token, client);
				}

				var waiting = StreamWrapper.GetStreamAsync(uri, cancellation.Token, nextClient);
				Assert.Equal(0, nextHandler.Requests);
				Assert.False(waiting.IsCompleted);
				Assert.Equal([1, 2, 3], await ReadAllBytesAsync(streams[0]));
				using var next = await waiting;
				Assert.Equal(1, nextHandler.Requests);
				Assert.Equal([9], await ReadAllBytesAsync(next));
			}
			finally
			{
				foreach (var stream in streams)
					stream?.Dispose();
			}
		}

		[Fact]
		public async Task DefaultUriLoaderWaitsForStreamingDownloadSlot()
		{
			using var server = new LoopbackHttpServer([9]);
			using var client = new HttpClient(new TestHttpHandler(() => new ByteArrayContent([1, 2, 3])));
			using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
			var streams = new Stream[ImageLoadingOptions.DefaultMaxConcurrentDownloads];

			try
			{
				for (var i = 0; i < streams.Length; i++)
					streams[i] = await StreamWrapper.GetStreamAsync(server.Uri, cancellation.Token, client);

				var waiting = UriImageLoader.Shared.LoadAsync(server.Uri, false, TimeSpan.Zero, cancellation.Token);
				var observation = Task.Delay(TimeSpan.FromSeconds(1), cancellation.Token);
				Assert.Same(observation, await Task.WhenAny(server.RequestReceived, waiting, observation));

				Assert.Equal([1, 2, 3], await ReadAllBytesAsync(streams[0]));
				Assert.Equal([9], await waiting);
				Assert.Equal(1, server.RequestCount);
			}
			finally
			{
				cancellation.Cancel();
				foreach (var stream in streams)
					stream?.Dispose();
			}
		}

		[Fact]
		public async Task StandaloneStreamingRequestsReuseConnectionWithoutSharingCookies()
		{
			using var server = new LoopbackHttpServer([1, 2, 3], keepAlive: true, responseHeaders: "Set-Cookie: image=1\r\n");
			using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
			IStreamImageSource first = new UriImageSource { Uri = server.Uri, CachingEnabled = false };
			IStreamImageSource second = new UriImageSource { Uri = new Uri(server.Uri, "/other-image"), CachingEnabled = false };

			using (var stream = await first.GetStreamAsync(cancellation.Token))
				Assert.Equal([1, 2, 3], await ReadAllBytesAsync(stream));
			using (var stream = await second.GetStreamAsync(cancellation.Token))
				Assert.Equal([1, 2, 3], await ReadAllBytesAsync(stream));

			Assert.Equal(2, server.RequestCount);
			Assert.Equal(1, server.ConnectionCount);
			Assert.False(server.ReceivedCookie);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task StreamingResponseEnforcesDownloadLimit(bool hasContentLength, bool exceedsLimit)
		{
			var previous = AppContext.GetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey);
			AppContext.SetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey, 2);
			var uri = new Uri("https://example.com/image.png");
			byte[] content = exceedsLimit ? [1, 2, 3] : [1, 2];
			var handler = new TestHttpHandler(() => hasContentLength
				? new ByteArrayContent(content)
				: new StreamContent(new ChunkedMemoryStream(content) { IsSeekable = false }));
			using var client = new HttpClient(handler);

			try
			{
				if (exceedsLimit && hasContentLength)
				{
					await Assert.ThrowsAsync<InvalidDataException>(() => StreamWrapper.GetStreamAsync(uri, default, client));
				}
				else
				{
					using var stream = await StreamWrapper.GetStreamAsync(uri, default, client);
					if (exceedsLimit)
						await Assert.ThrowsAsync<InvalidDataException>(() => ReadAllBytesAsync(stream));
					else
						Assert.Equal(content, await ReadAllBytesAsync(stream));
				}
			}
			finally
			{
				AppContext.SetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey, previous);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task StreamingCacheValidatesMislabelledImagesBeforePublication(bool validImage)
		{
			using var cache = new TemporaryDirectory();
			byte[] content = validImage ? [0x89, 0x50, 0x4E, 0x47, 1, 2] : [1, 2, 3];
			using var server = new LoopbackHttpServer(content, responseHeaders: "Content-Type: text/html\r\n");
			FileSystem.SetCurrent(new TestFileSystem(cache.Path));
			try
			{
				IStreamImageSource source = new UriImageSource { Uri = server.Uri };
				using var stream = await source.GetStreamAsync();
				if (validImage)
					Assert.Equal(content, await ReadAllBytesAsync(stream));
				else
					Assert.Null(stream);
				Assert.Equal(validImage, File.Exists(UriImageSourceCache.GetCachePath(server.Uri, cache.Path)));
			}
			finally
			{
				FileSystem.SetCurrent(null);
			}
		}

		[Fact]
		public async Task StreamingCachePreservesBodyAfterMislabelledImageSignature()
		{
			using var cache = new TemporaryDirectory();
			var uri = new Uri("https://example.com/image.png");
			byte[] content = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8, 9];
			var handler = new TestHttpHandler(() =>
			{
				var response = new StreamContent(new ChunkedMemoryStream(content) { IsSeekable = false });
				response.Headers.ContentType = new("text/html");
				return response;
			});
			using var client = new HttpClient(handler);

			using (var stream = await StreamWrapper.GetStreamAsync(uri, default, client))
			using (var body = new MemoryStream())
			{
				var buffer = new byte[5];
				int count;
				while ((count = await stream.ReadAsync(buffer, 0, buffer.Length)) > 0)
					body.Write(buffer, 0, count);
				Assert.Equal(content, body.ToArray());
			}

			using var first = await UriImageSourceCache.GetStreamAsync(
				uri, TimeSpan.FromDays(1), token => StreamWrapper.GetStreamAsync(uri, token, client),
				cache.Path, default);
			Assert.Equal(content, await ReadAllBytesAsync(first));
			using var cached = await UriImageSourceCache.GetStreamAsync(
				uri, TimeSpan.FromDays(1), _ => throw new InvalidOperationException("Unexpected download."),
				cache.Path, default);
			Assert.Equal(content, await ReadAllBytesAsync(cached));
			Assert.Equal(2, handler.Requests);
		}

		[Theory]
		[InlineData(true, 1)]
		[InlineData(false, 2)]
		public async Task CachingEnabledControlsHttpRequests(bool cachingEnabled, int expectedRequests)
		{
			using var cache = new TemporaryDirectory();
			using var server = new LoopbackHttpServer([1, 2, 3]);
			FileSystem.SetCurrent(new TestFileSystem(cache.Path));

			try
			{
				IStreamImageSource firstSource = new UriImageSource
				{
					Uri = server.Uri,
					CachingEnabled = cachingEnabled,
				};
				IStreamImageSource secondSource = new UriImageSource
				{
					Uri = server.Uri,
					CachingEnabled = cachingEnabled,
				};

				using var first = await firstSource.GetStreamAsync();
				using var second = await secondSource.GetStreamAsync();

				Assert.Equal([1, 2, 3], await ReadAllBytesAsync(first));
				Assert.Equal([1, 2, 3], await ReadAllBytesAsync(second));
				Assert.Equal(expectedRequests, server.RequestCount);
				Assert.Equal(cachingEnabled, File.Exists(UriImageSourceCache.GetCachePath(server.Uri, cache.Path)));
			}
			finally
			{
				FileSystem.SetCurrent(null);
			}
		}

		[Fact]
		public async Task ExpiredCacheTriggersHttpRequest()
		{
			using var cache = new TemporaryDirectory();
			using var server = new LoopbackHttpServer([1, 2, 3]);
			FileSystem.SetCurrent(new TestFileSystem(cache.Path));

			try
			{
				IStreamImageSource firstSource = new UriImageSource
				{
					Uri = server.Uri,
					CacheValidity = TimeSpan.FromMinutes(1),
				};

				using var first = await firstSource.GetStreamAsync();
				File.SetLastWriteTimeUtc(
					UriImageSourceCache.GetCachePath(server.Uri, cache.Path),
					DateTime.UtcNow.Subtract(TimeSpan.FromMinutes(2)));

				IStreamImageSource secondSource = new UriImageSource
				{
					Uri = server.Uri,
					CacheValidity = TimeSpan.FromMinutes(1),
				};
				using var second = await secondSource.GetStreamAsync();

				Assert.Equal([1, 2, 3], await ReadAllBytesAsync(first));
				Assert.Equal([1, 2, 3], await ReadAllBytesAsync(second));
				Assert.Equal(2, server.RequestCount);
			}
			finally
			{
				FileSystem.SetCurrent(null);
			}
		}

		[Fact]
		public async Task HttpCancellationIsPropagatedAndNotCached()
		{
			using var cache = new TemporaryDirectory();
			using var server = new LoopbackHttpServer([1, 2, 3], TimeSpan.FromSeconds(30));
			FileSystem.SetCurrent(new TestFileSystem(cache.Path));

			try
			{
				IStreamImageSource source = new UriImageSource
				{
					Uri = server.Uri,
				};
				using var cancellationTokenSource = new CancellationTokenSource();

				var loadTask = source.GetStreamAsync(cancellationTokenSource.Token);
				await server.RequestReceived.WaitAsync(TimeSpan.FromSeconds(5));
				cancellationTokenSource.Cancel();

				await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loadTask);
				Assert.False(File.Exists(UriImageSourceCache.GetCachePath(server.Uri, cache.Path)));
			}

			finally
			{
				FileSystem.SetCurrent(null);
			}
		}

		[Fact]
		public async Task SlowStreamingResponseIsFullyCached()
		{
			using var cache = new TemporaryDirectory();
			var content = new byte[16 * 1024];
			Random.Shared.NextBytes(content);
			using var server = new LoopbackHttpServer(
				content,
				chunkDelay: TimeSpan.FromMilliseconds(5),
				chunkSize: 1024);
			FileSystem.SetCurrent(new TestFileSystem(cache.Path));

			try
			{
				IStreamImageSource source = new UriImageSource { Uri = server.Uri };

				using var stream = await source.GetStreamAsync();

				Assert.Equal(content, await ReadAllBytesAsync(stream));
				Assert.True(File.Exists(UriImageSourceCache.GetCachePath(server.Uri, cache.Path)));
			}
			finally
			{
				FileSystem.SetCurrent(null);
			}
		}

		[Fact]
		public async Task CancellationAfterHeadersAbortsUncachedResponseBody()
		{
			using var cache = new TemporaryDirectory();
			using var server = new LoopbackHttpServer(
				[1, 2],
				chunkDelay: TimeSpan.FromSeconds(30),
				chunkSize: 1);
			FileSystem.SetCurrent(new TestFileSystem(cache.Path));

			try
			{
				IStreamImageSource source = new UriImageSource
				{
					Uri = server.Uri,
					CachingEnabled = false,
				};
				using var cancellationTokenSource = new CancellationTokenSource();
				using var stream = await source.GetStreamAsync(cancellationTokenSource.Token);

				var readTask = ReadAllBytesAsync(stream);
				await Task.Delay(100);
				cancellationTokenSource.Cancel();

				await Assert.ThrowsAnyAsync<OperationCanceledException>(() => readTask);
			}
			finally
			{
				FileSystem.SetCurrent(null);
			}
		}

		[Fact]
		public async Task SecondCallLoadsFromCache()
		{
			using var cache = new TemporaryDirectory();
			var uri = new Uri("https://example.com/image.png");
			var networkCalls = 0;

			Task<Stream> Download(CancellationToken cancellationToken)
			{
				networkCalls++;
				return Task.FromResult<Stream>(new MemoryStream([1, 2, 3]));
			}

			using var first = await UriImageSourceCache.GetStreamAsync(uri, TimeSpan.FromDays(1), Download, cache.Path, default);
			using var second = await UriImageSourceCache.GetStreamAsync(uri, TimeSpan.FromDays(1), Download, cache.Path, default);

			Assert.Equal([1, 2, 3], await ReadAllBytesAsync(first));
			Assert.Equal([1, 2, 3], await ReadAllBytesAsync(second));
			Assert.Equal(1, networkCalls);
			Assert.True(File.Exists(UriImageSourceCache.GetCachePath(uri, cache.Path)));
		}

		[Fact]
		public async Task ExpiredEntryIsDownloadedAgain()
		{
			using var cache = new TemporaryDirectory();
			var uri = new Uri("https://example.com/image.png");
			var networkCalls = 0;

			Task<Stream> Download(CancellationToken cancellationToken)
			{
				networkCalls++;
				return Task.FromResult<Stream>(new MemoryStream([(byte)networkCalls]));
			}

			using var first = await UriImageSourceCache.GetStreamAsync(uri, TimeSpan.FromMinutes(1), Download, cache.Path, default);
			File.SetLastWriteTimeUtc(UriImageSourceCache.GetCachePath(uri, cache.Path), DateTime.UtcNow.Subtract(TimeSpan.FromMinutes(2)));
			using var second = await UriImageSourceCache.GetStreamAsync(uri, TimeSpan.FromMinutes(1), Download, cache.Path, default);

			Assert.Equal([1], await ReadAllBytesAsync(first));
			Assert.Equal([2], await ReadAllBytesAsync(second));
			Assert.Equal(2, networkCalls);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task BelowBudgetCachePublicationDoesNotWaitForTrimming(bool refresh)
		{
			using var cache = new TemporaryDirectory();
			var uri = new Uri("https://example.com/image.png");
			var validity = TimeSpan.FromDays(1);
			if (refresh)
			{
				var path = UriImageSourceCache.GetCachePath(uri, cache.Path);
				var otherPath = UriImageSourceCache.GetCachePath(new Uri(uri, "/other"), cache.Path);
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				await File.WriteAllBytesAsync(path, [4, 5, 6, 7]);
				File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-2));
				using var other = File.Create(otherPath);
				other.SetLength(UriImageSourceCache.MaxCacheSize - 4);
			}

			using var init = await UriImageSourceCache.GetStreamAsync(
				new Uri(uri, "/initialize"), validity, _ => Task.FromResult<Stream>(null), cache.Path, default);

			await WithTrimLockHeld(async () =>
			{
				using var stream = await UriImageSourceCache.GetStreamAsync(
					uri, validity, _ => Task.FromResult<Stream>(new MemoryStream([1, 2, 3])), cache.Path, default);
				Assert.IsType<FileStream>(stream);
				Assert.Equal([1, 2, 3], await ReadAllBytesAsync(stream));
			});
		}

		[Fact]
		public async Task ConcurrentPublicationAndRefreshKeepCacheWithinSizeLimit()
		{
			using var cache = new TemporaryDirectory();
			var firstUri = new Uri("https://example.com/first.png");
			var secondUri = new Uri(firstUri, "/second.png");
			var olderUri = new Uri(firstUri, "/older.png");
			var newestUri = new Uri(firstUri, "/newest.png");
			var oldestPath = UriImageSourceCache.GetCachePath(olderUri, cache.Path);
			var newestPath = UriImageSourceCache.GetCachePath(newestUri, cache.Path);
			var firstPath = UriImageSourceCache.GetCachePath(firstUri, cache.Path);
			Directory.CreateDirectory(Path.GetDirectoryName(oldestPath));
			await File.WriteAllBytesAsync(oldestPath, [1, 2, 3]);
			await File.WriteAllBytesAsync(firstPath, [1]);
			File.SetLastWriteTimeUtc(firstPath, DateTime.UtcNow.AddDays(-2));
			using (var file = File.Create(newestPath))
				file.SetLength(UriImageSourceCache.MaxCacheSize - 7);
			File.SetLastAccessTimeUtc(oldestPath, DateTime.UtcNow.AddDays(-2));
			File.SetLastAccessTimeUtc(newestPath, DateTime.UtcNow.AddDays(-1));

			var downloading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var requests = 0;
			async Task<Stream> Download(CancellationToken _)
			{
				if (Interlocked.Increment(ref requests) == 2)
					downloading.SetResult();
				await downloading.Task.WaitAsync(TimeSpan.FromSeconds(5));
				return new MemoryStream([4, 5, 6]);
			}

			var validity = TimeSpan.FromDays(1);
			var first = UriImageSourceCache.GetStreamAsync(firstUri, validity, Download, cache.Path, default);
			var second = UriImageSourceCache.GetStreamAsync(secondUri, validity, Download, cache.Path, default);
			using var firstStream = await first;
			using var secondStream = await second;

			Assert.Equal([4, 5, 6], await ReadAllBytesAsync(firstStream));
			Assert.Equal([4, 5, 6], await ReadAllBytesAsync(secondStream));
			Assert.False(File.Exists(oldestPath));
			Assert.True(File.Exists(newestPath));
			Assert.True(File.Exists(firstPath));
			Assert.True(File.Exists(UriImageSourceCache.GetCachePath(secondUri, cache.Path)));
			Assert.Equal(UriImageSourceCache.MaxCacheSize - 1,
				Directory.EnumerateFiles(Path.GetDirectoryName(oldestPath)).Sum(path => new FileInfo(path).Length));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task FreshCacheHitDoesNotWaitForTrimming(bool initialized)
		{
			using var cache = new TemporaryDirectory();
			var uri = new Uri("https://example.com/image.png");
			var validity = TimeSpan.FromDays(1);
			var cachePath = UriImageSourceCache.GetCachePath(uri, cache.Path);
			Directory.CreateDirectory(Path.GetDirectoryName(cachePath));
			await File.WriteAllBytesAsync(cachePath, [1, 2, 3]);
			if (initialized)
			{
				using var first = await UriImageSourceCache.GetStreamAsync(
					new Uri(uri, "/initialize"), validity, _ => Task.FromResult<Stream>(null), cache.Path, default);
			}

			await WithTrimLockHeld(async () =>
			{
				using var stream = await UriImageSourceCache.GetStreamAsync(
					uri, validity, _ => throw new InvalidOperationException("Unexpected download."), cache.Path, default);
				Assert.Equal([1, 2, 3], await ReadAllBytesAsync(stream));
			});
			// Join any startup cleanup before the temporary directory is removed.
			using var miss = await UriImageSourceCache.GetStreamAsync(
				new Uri(uri, "/miss"), validity, _ => Task.FromResult<Stream>(null), cache.Path, default);
		}

		static async Task WithTrimLockHeld(Func<Task> read)
		{
			var trimLock = typeof(UriImageSourceCache).GetField("s_trimSync", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
			var acquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			using var release = new ManualResetEventSlim();
			var maintenance = Task.Run(() =>
			{
				lock (trimLock)
				{
					acquired.SetResult();
					release.Wait();
				}
			});
			await acquired.Task;

			var result = Task.Run(read);
			try
			{
				await result.WaitAsync(TimeSpan.FromSeconds(5));
			}
			finally
			{
				release.Set();
				await maintenance;
				await result;
			}
		}

		[Theory]
		[InlineData("503 Service Unavailable", true)]
		[InlineData("404 Not Found", false)]
		public async Task StandaloneStreamKeepsExpiredImageOnlyForTransientRefreshFailures(string failureStatus, bool keepsCacheEntry)
		{
			using var cache = new TemporaryDirectory();
			using var server = new LoopbackHttpServer([1, 2, 3], failureStatusAfterFirstRequest: failureStatus);
			FileSystem.SetCurrent(new TestFileSystem(cache.Path));
			try
			{
				IStreamImageSource source = new UriImageSource { Uri = server.Uri, CacheValidity = TimeSpan.FromMinutes(1) };
				using var first = await source.GetStreamAsync();
				var path = UriImageSourceCache.GetCachePath(server.Uri, cache.Path);
				var stale = DateTime.UtcNow.Subtract(TimeSpan.FromMinutes(2));
				File.SetLastWriteTimeUtc(path, stale);
				using var second = await source.GetStreamAsync();
				Assert.Equal(2, server.RequestCount);
				Assert.Equal(keepsCacheEntry, File.Exists(path));
				if (keepsCacheEntry)
				{
					Assert.Equal([1, 2, 3], await ReadAllBytesAsync(second));
					Assert.Equal(stale, File.GetLastWriteTimeUtc(path), TimeSpan.FromSeconds(1));
				}
				else
				{
					Assert.Null(second);
				}
			}
			finally
			{
				FileSystem.SetCurrent(null);
			}
		}

		[Fact]
		public async Task StandaloneStreamKeepsExpiredImageWhenRefreshBodyIsTruncated()
		{
			using var cache = new TemporaryDirectory();
			using var server = new LoopbackHttpServer([1, 2, 3], truncateAfterFirstRequest: true);
			FileSystem.SetCurrent(new TestFileSystem(cache.Path));
			try
			{
				IStreamImageSource source = new UriImageSource { Uri = server.Uri, CacheValidity = TimeSpan.FromMinutes(1) };
				using var first = await source.GetStreamAsync();
				var path = UriImageSourceCache.GetCachePath(server.Uri, cache.Path);
				File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-2));
				var stale = File.GetLastWriteTimeUtc(path);

				using var refreshed = await source.GetStreamAsync();

				Assert.Equal(2, server.RequestCount);
				Assert.Equal([1, 2, 3], await ReadAllBytesAsync(refreshed));
				Assert.Equal(stale, File.GetLastWriteTimeUtc(path));
				Assert.Single(Directory.EnumerateFiles(Path.GetDirectoryName(path)));
			}
			finally
			{
				FileSystem.SetCurrent(null);
			}
		}

		[Theory]
		[InlineData(true, true)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(false, false)]
		public async Task StreamingCacheDoesNotPublishEmptyImage(bool hasExpiredEntry, bool hasContentLength)
		{
			using var cache = new TemporaryDirectory();
			var uri = new Uri("https://example.com/image.png");
			byte[] original = [1, 2, 3];
			var handler = new TestHttpHandler(() =>
			{
				HttpContent content = hasContentLength
					? new ByteArrayContent([])
					: new StreamContent(new ChunkedMemoryStream([]) { IsSeekable = false });
				content.Headers.ContentType = new("image/png");
				return content;
			});
			using var client = new HttpClient(handler);
			var path = UriImageSourceCache.GetCachePath(uri, cache.Path);
			var validity = TimeSpan.FromMinutes(1);
			Task<Stream> RefreshAsync() => UriImageSourceCache.GetStreamAsync(
				uri, validity, token => StreamWrapper.GetStreamAsync(uri, token, client), cache.Path, default);

			if (hasExpiredEntry)
			{
				using var first = await UriImageSourceCache.GetStreamAsync(
					uri, validity, _ => Task.FromResult<Stream>(new MemoryStream(original)), cache.Path, default);
				File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-2));
				var stale = File.GetLastWriteTimeUtc(path);

				using var refreshed = await RefreshAsync();
				Assert.Equal(original, await ReadAllBytesAsync(refreshed));
				Assert.Equal(stale, File.GetLastWriteTimeUtc(path));
				Assert.Single(Directory.EnumerateFiles(Path.GetDirectoryName(path)));
			}
			else
			{
				await Assert.ThrowsAsync<IOException>(RefreshAsync);
				Assert.Empty(Directory.EnumerateFiles(Path.GetDirectoryName(path)));
			}

			Assert.Equal(1, handler.Requests);
		}

		[Fact]
		public async Task ZeroValidityAlwaysDownloads()
		{
			using var cache = new TemporaryDirectory();
			var uri = new Uri("https://example.com/image.png");
			var networkCalls = 0;

			Task<Stream> Download(CancellationToken cancellationToken)
			{
				networkCalls++;
				return Task.FromResult<Stream>(new MemoryStream([1, 2, 3]));
			}

			using var first = await UriImageSourceCache.GetStreamAsync(uri, TimeSpan.Zero, Download, cache.Path, default);
			using var second = await UriImageSourceCache.GetStreamAsync(uri, TimeSpan.Zero, Download, cache.Path, default);

			Assert.Equal(2, networkCalls);
			Assert.False(File.Exists(UriImageSourceCache.GetCachePath(uri, cache.Path)));
		}

		[Fact]
		public async Task CacheMissReturnsFileStreamWithoutBufferingImageInMemory()
		{
			using var cache = new TemporaryDirectory();

			using var stream = await UriImageSourceCache.GetStreamAsync(
				new Uri("https://example.com/image.png"),
				TimeSpan.FromDays(1),
				_ => Task.FromResult<Stream>(new MemoryStream([1, 2, 3])),
				cache.Path,
				default);

			Assert.IsType<FileStream>(stream);
			Assert.Equal([1, 2, 3], await ReadAllBytesAsync(stream));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task OversizedImageIsReturnedButNotCached(bool asyncRead)
		{
			using var cache = new TemporaryDirectory();
			var uri = new Uri("https://example.com/large.png");
			var networkCalls = 0;

			Task<Stream> Download(CancellationToken cancellationToken)
			{
				networkCalls++;
				return Task.FromResult<Stream>(new ChunkedMemoryStream([1, 2, 3, 4, 5, 6]));
			}

			using var stream = await UriImageSourceCache.GetStreamAsync(
				uri,
				TimeSpan.FromDays(1),
				Download,
				cache.Path,
				default,
				maxCacheEntrySize: 3);

			Assert.Equal(0, stream.Read([], 0, 0));
			using var contents = new MemoryStream();
			if (asyncRead)
				await stream.CopyToAsync(contents);
			else
				stream.CopyTo(contents);
			Assert.Equal([1, 2, 3, 4, 5, 6], contents.ToArray());
			Assert.Equal(1, networkCalls);
			Assert.False(File.Exists(UriImageSourceCache.GetCachePath(uri, cache.Path)));
			var prefix = Assert.Single(Directory.GetFiles(cache.Path, "*.tmp", SearchOption.AllDirectories));
			Assert.Equal(2, new FileInfo(prefix).Length);

			stream.Dispose();
			Assert.Empty(Directory.GetFiles(cache.Path, "*.tmp", SearchOption.AllDirectories));
		}

		[Theory]
		[InlineData("Cache-Control: no-store\r\n", false)]
		[InlineData("Cache-Control: no-cache\r\n", false)]
		[InlineData("Cache-Control: max-age=0\r\n", false)]
		[InlineData("Cache-Control: max-age=1\r\nAge: 2\r\n", false)]
		[InlineData("Pragma: no-cache\r\n", false)]
		[InlineData("Expires: Thu, 01 Jan 1970 00:00:00 GMT\r\n", false)]
		[InlineData("Cache-Control: private, max-age=60\r\nExpires: Thu, 01 Jan 1970 00:00:00 GMT\r\n", true)]
		[InlineData("Cache-Control: s-maxage=0\r\n", true)]
		public async Task StreamingCacheHonorsImmediateReuseRestrictions(string headers, bool canReuse)
		{
			using var cache = new TemporaryDirectory();
			using var server = new LoopbackHttpServer([1, 2, 3], responseHeaders: headers);
			FileSystem.SetCurrent(new TestFileSystem(cache.Path));

			try
			{
				IStreamImageSource source = new UriImageSource { Uri = server.Uri };

				using var first = await source.GetStreamAsync();
				using var second = await source.GetStreamAsync();

				Assert.Equal([1, 2, 3], await ReadAllBytesAsync(first));
				Assert.Equal([1, 2, 3], await ReadAllBytesAsync(second));
				Assert.Equal(canReuse ? 1 : 2, server.RequestCount);
				Assert.Equal(canReuse, File.Exists(UriImageSourceCache.GetCachePath(server.Uri, cache.Path)));
			}
			finally
			{
				FileSystem.SetCurrent(null);
			}
		}

		[Fact]
		public async Task OpenCachedStreamDoesNotPreventRefresh()
		{
			using var cache = new TemporaryDirectory();
			var uri = new Uri("https://example.com/image.png");
			var networkCalls = 0;

			Task<Stream> Download(CancellationToken cancellationToken) =>
				Task.FromResult<Stream>(new MemoryStream([(byte)++networkCalls]));

			using var first = await UriImageSourceCache.GetStreamAsync(uri, TimeSpan.FromMinutes(1), Download, cache.Path, default);
			File.SetLastWriteTimeUtc(UriImageSourceCache.GetCachePath(uri, cache.Path), DateTime.UtcNow.Subtract(TimeSpan.FromMinutes(2)));
			using var second = await UriImageSourceCache.GetStreamAsync(uri, TimeSpan.FromMinutes(1), Download, cache.Path, default);

			Assert.Equal([1], await ReadAllBytesAsync(first));
			Assert.Equal([2], await ReadAllBytesAsync(second));
			Assert.Equal(2, networkCalls);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TrimCacheRemovesOldestUnprotectedFileAndStaleTemporaryFiles(bool protectOldest)
		{
			using var cache = new TemporaryDirectory();
			var directory = System.IO.Path.GetDirectoryName(
				UriImageSourceCache.GetCachePath(new Uri("https://example.com/image.png"), cache.Path));
			Directory.CreateDirectory(directory);
			var oldest = System.IO.Path.Combine(directory, "oldest");
			var newest = System.IO.Path.Combine(directory, "newest");
			var temporary = System.IO.Path.Combine(directory, ".abandoned.tmp");
			File.WriteAllBytes(oldest, [1, 2, 3]);
			File.WriteAllBytes(newest, [4, 5, 6]);
			File.WriteAllBytes(temporary, [7]);
			File.SetLastAccessTimeUtc(oldest, DateTime.UtcNow.Subtract(TimeSpan.FromDays(2)));
			File.SetLastAccessTimeUtc(newest, DateTime.UtcNow.Subtract(TimeSpan.FromDays(1)));
			File.SetLastWriteTimeUtc(temporary, DateTime.UtcNow);

			UriImageSourceCache.TrimCache(
				cache.Path,
				3,
				protectOldest ? oldest : null,
				removeAllTemporaryFiles: true);

			Assert.Equal(protectOldest, File.Exists(oldest));
			Assert.Equal(!protectOldest, File.Exists(newest));
			Assert.False(File.Exists(temporary));
		}

		[Fact]
		public async Task FailedRetrieveIsNotCached()
		{
			using var cache = new TemporaryDirectory();
			var uri = new Uri("https://example.com/missing.png");
			var networkCalls = 0;

			Task<Stream> Download(CancellationToken cancellationToken)
			{
				networkCalls++;
				return Task.FromResult<Stream>(null);
			}

			Assert.Null(await UriImageSourceCache.GetStreamAsync(uri, TimeSpan.FromDays(1), Download, cache.Path, default));
			Assert.Null(await UriImageSourceCache.GetStreamAsync(uri, TimeSpan.FromDays(1), Download, cache.Path, default));
			Assert.Equal(2, networkCalls);
			Assert.False(File.Exists(UriImageSourceCache.GetCachePath(uri, cache.Path)));
		}

		[Fact]
		public async Task ConcurrentCallsToSameUriAreCoalesced()
		{
			using var cache = new TemporaryDirectory();
			var uri = new Uri("https://example.com/image.png");
			var releaseDownload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var downloadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var networkCalls = 0;

			async Task<Stream> Download(CancellationToken cancellationToken)
			{
				Interlocked.Increment(ref networkCalls);
				downloadStarted.SetResult();
				await releaseDownload.Task.WaitAsync(cancellationToken);
				return new MemoryStream([1, 2, 3]);
			}

			var firstTask = UriImageSourceCache.GetStreamAsync(uri, TimeSpan.FromDays(1), Download, cache.Path, default);
			await downloadStarted.Task;
			var secondTask = UriImageSourceCache.GetStreamAsync(uri, TimeSpan.FromDays(1), Download, cache.Path, default);
			releaseDownload.SetResult();

			using var first = await firstTask;
			using var second = await secondTask;

			Assert.Equal([1, 2, 3], await ReadAllBytesAsync(first));
			Assert.Equal([1, 2, 3], await ReadAllBytesAsync(second));
			Assert.Equal(1, networkCalls);
		}

		[Fact]
		public async Task CancellationWhileWaitingForCacheIsObserved()
		{
			using var cache = new TemporaryDirectory();
			var uri = new Uri("https://example.com/image.png");
			var releaseDownload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var downloadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

			async Task<Stream> Download(CancellationToken cancellationToken)
			{
				downloadStarted.SetResult();
				await releaseDownload.Task.WaitAsync(cancellationToken);
				return new MemoryStream([1, 2, 3]);
			}

			var firstTask = UriImageSourceCache.GetStreamAsync(uri, TimeSpan.FromDays(1), Download, cache.Path, default);
			await downloadStarted.Task;

			using var cancellationTokenSource = new CancellationTokenSource();
			var secondTask = UriImageSourceCache.GetStreamAsync(uri, TimeSpan.FromDays(1), Download, cache.Path, cancellationTokenSource.Token);
			cancellationTokenSource.Cancel();

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => secondTask);

			releaseDownload.SetResult();
			using var first = await firstTask;
		}

		[Fact]
		public async Task CancellationDoesNotCreateCacheEntry()
		{
			using var cache = new TemporaryDirectory();
			var uri = new Uri("https://example.com/image.png");
			using var cancellationTokenSource = new CancellationTokenSource();

			Task<Stream> Download(CancellationToken cancellationToken)
			{
				cancellationTokenSource.Cancel();
				return Task.FromResult<Stream>(new MemoryStream([1, 2, 3]));
			}

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
				UriImageSourceCache.GetStreamAsync(uri, TimeSpan.FromDays(1), Download, cache.Path, cancellationTokenSource.Token));

			Assert.False(File.Exists(UriImageSourceCache.GetCachePath(uri, cache.Path)));
			Assert.Empty(Directory.GetFiles(cache.Path, "*.tmp", SearchOption.AllDirectories));
		}

		[Fact]
		public async Task CacheWriteFailureStillReturnsDownloadedImage()
		{
			using var cache = new TemporaryDirectory();
			var invalidCacheDirectory = System.IO.Path.Combine(cache.Path, "file");
			File.WriteAllText(invalidCacheDirectory, "not a directory");
			var errors = 0;

			using var stream = await UriImageSourceCache.GetStreamAsync(
				new Uri("https://example.com/image.png"),
				TimeSpan.FromDays(1),
				cancellationToken => Task.FromResult<Stream>(new MemoryStream([1, 2, 3])),
				invalidCacheDirectory,
				default,
				ex => errors++);

			Assert.Equal([1, 2, 3], await ReadAllBytesAsync(stream));
			Assert.Equal(1, errors);
		}

		[Theory]
		[InlineData(1, false, false)]
		[InlineData(2, true, false)]
		[InlineData(2, true, true)]
		public async Task PartialCacheWriteFailureReplaysFirstDownload(int failingWrite, bool asyncRead, bool failOnClose)
		{
			using var cache = new TemporaryDirectory();
			var uri = new Uri("https://example.com/single-use.png");
			byte[] content = [1, 2, 3, 4, 5, 6];
			var requests = 0;
			var errors = 0;
			using (var stream = await UriImageSourceCache.GetStreamAsync(
				uri, TimeSpan.FromDays(1), _ =>
				{
					Assert.Equal(1, ++requests);
					return Task.FromResult<Stream>(new ChunkedMemoryStream(content) { IsSeekable = false });
				}, cache.Path, default, ex =>
				{
					Assert.IsType<IOException>(ex);
					errors++;
				},
				createTemporaryFile: path => new PartialWriteFailureStream(path, failingWrite, failOnClose)))
			{
				using var result = new MemoryStream();
				if (asyncRead)
					await stream.CopyToAsync(result);
				else
					stream.CopyTo(result);
				Assert.Equal(content, result.ToArray());
			}

			Assert.Equal(1, requests);
			Assert.Equal(failOnClose ? 2 : 1, errors);
			Assert.False(File.Exists(UriImageSourceCache.GetCachePath(uri, cache.Path)));
			Assert.Empty(Directory.GetFiles(cache.Path, "*.tmp", SearchOption.AllDirectories));
		}

		[Theory]
		[InlineData(0, 0)]
		[InlineData(1, 1)]
		public async Task DownloadSucceedsWithoutCacheDirectory(int validityDays, int expectedErrors)
		{
			var errors = 0;
			FileSystem.SetCurrent(new UnavailableCacheFileSystem());
			try
			{
				using var stream = await UriImageSourceCache.GetStreamAsync(
					new Uri("https://example.com/image.png"),
					TimeSpan.FromDays(validityDays),
					_ => Task.FromResult<Stream>(new MemoryStream([1, 2, 3])),
					_ => errors++,
					default);

				Assert.Equal([1, 2, 3], await ReadAllBytesAsync(stream));
				Assert.Equal(expectedErrors, errors);
			}
			finally
			{
				FileSystem.SetCurrent(null);
			}
		}

		[Fact]
		public async Task CachePublishFailureReturnsFirstDownload()
		{
			using var cache = new TemporaryDirectory();
			var uri = new Uri("https://example.com/image.png");
			var cachePath = UriImageSourceCache.GetCachePath(uri, cache.Path);
			Directory.CreateDirectory(cachePath);
			var networkCalls = 0;

			var stream = await UriImageSourceCache.GetStreamAsync(
				uri,
				TimeSpan.FromDays(1),
				cancellationToken =>
				{
					networkCalls++;
					return Task.FromResult<Stream>(new MemoryStream([1, 2, 3]));
				},
				cache.Path,
				default);

			Assert.Equal([1, 2, 3], await ReadAllBytesAsync(stream));
			Assert.Equal(1, networkCalls);
			Assert.Single(Directory.GetFiles(
				System.IO.Path.GetDirectoryName(cachePath),
				"*.tmp",
				SearchOption.TopDirectoryOnly));

			stream.Dispose();
			Assert.Empty(Directory.GetFiles(
				System.IO.Path.GetDirectoryName(cachePath),
				"*.tmp",
				SearchOption.TopDirectoryOnly));
		}

		[Fact]
		public async Task CachePublishFailureKeepsTemporaryBytesReserved()
		{
			using var cache = new TemporaryDirectory();
			var firstUri = new Uri("https://example.com/first.png");
			var secondUri = new Uri("https://example.com/second.png");
			var firstPath = UriImageSourceCache.GetCachePath(firstUri, cache.Path);
			var secondPath = UriImageSourceCache.GetCachePath(secondUri, cache.Path);
			Directory.CreateDirectory(firstPath);
			var data = new byte[16 * 1024 * 1024];
			Task<Stream> Download(CancellationToken _) => Task.FromResult<Stream>(new MemoryStream(data));

			using var first = await UriImageSourceCache.GetStreamAsync(firstUri, TimeSpan.FromDays(1), Download, cache.Path, default);
			Assert.True(first.CanSeek);
			using (var second = await UriImageSourceCache.GetStreamAsync(secondUri, TimeSpan.FromDays(1), Download, cache.Path, default))
			{
				Assert.False(second.CanSeek);
				Assert.False(File.Exists(secondPath));
				Assert.InRange(Directory.GetFiles(cache.Path, "*.tmp", SearchOption.AllDirectories).Sum(path => new FileInfo(path).Length),
					data.Length, UriImageSourceCache.MaxTemporaryCacheSize);
			}

			first.Dispose();
			using var restored = await UriImageSourceCache.GetStreamAsync(secondUri, TimeSpan.FromDays(1), Download, cache.Path, default);
			Assert.True(restored.CanSeek);
			Assert.True(File.Exists(secondPath));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task AbandonedTemporaryStreamReleasesCacheSpace(bool publishFailure)
		{
			using var cache = new TemporaryDirectory();
			var uri = new Uri("https://example.com/first.png");
			var nextUri = new Uri(uri, "/next.png");
			byte[] data = new byte[16 * 1024 * 1024];
			var path = AbandonTemporaryStream(cache.Path, uri, data, publishFailure);

			GC.Collect();
			GC.WaitForPendingFinalizers();

			var validity = TimeSpan.FromDays(1);
			using var stream = await UriImageSourceCache.GetStreamAsync(
				nextUri, validity, _ => Task.FromResult<Stream>(new MemoryStream(data)), cache.Path, default);

			Assert.IsType<FileStream>(stream);
			Assert.True(File.Exists(UriImageSourceCache.GetCachePath(nextUri, cache.Path)));
			Assert.False(File.Exists(path));
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static string AbandonTemporaryStream(string cacheDirectory, Uri uri, byte[] data, bool publishFailure)
		{
			var path = UriImageSourceCache.GetCachePath(uri, cacheDirectory);
			if (publishFailure)
				Directory.CreateDirectory(path);
			var stream = UriImageSourceCache.GetStreamAsync(
				uri, TimeSpan.FromDays(1), _ => Task.FromResult<Stream>(new MemoryStream(data)), cacheDirectory, default,
				maxCacheEntrySize: publishFailure ? data.Length : data.Length - 1).GetAwaiter().GetResult();
			Assert.Equal(publishFailure, stream.CanSeek);
			var temporaryPath = Assert.Single(Directory.EnumerateFiles(Path.GetDirectoryName(path), "*.tmp"));
			Assert.True(new FileInfo(temporaryPath).Length > UriImageSourceCache.MaxTemporaryCacheSize - data.Length);
			GC.KeepAlive(stream);
			return temporaryPath;
		}

		sealed class ChunkedMemoryStream(byte[] data) : MemoryStream(data)
		{
			public bool IsSeekable { get; init; } = true;
			public override bool CanSeek => IsSeekable;

			public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
				base.ReadAsync(buffer, offset, Math.Min(count, 2), cancellationToken);
		}

		sealed class PartialWriteFailureStream(string path, int failingWrite, bool failOnClose)
			: FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 1, useAsync: true)
		{
			int _writes;

			public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
			{
				if (++_writes == failingWrite)
				{
					await base.WriteAsync(buffer, offset, count - 1, cancellationToken);
					throw new IOException("The temporary file write failed after appending part of a chunk.");
				}

				await base.WriteAsync(buffer, offset, count, cancellationToken);
			}

			protected override void Dispose(bool disposing)
			{
				base.Dispose(disposing);
				if (disposing && failOnClose)
					throw new IOException("The temporary file failed to close cleanly.");
			}
		}

		sealed class TestHttpHandler(Func<HttpContent> content) : HttpMessageHandler
		{
			public int Requests { get; private set; }

			protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			{
				Requests++;
				return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content() });
			}
		}

		sealed class TestPlatformApplication(IServiceProvider services) : IPlatformApplication
		{
			public IServiceProvider Services => services;
			public IApplication Application => throw new NotSupportedException();
		}

		[Fact]
		public async Task CancelCancelsTheLoadsOfTheImageSource()
		{
			var source = new UriImageSource { Uri = new Uri("https://example.com/image.png") };
			var other = new UriImageSource { Uri = new Uri("https://example.com/image.png") };
			var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
			Task<int> Load(CancellationToken token) => release.Task.WaitAsync(token);

			var load = ((ILoaderUriImageSource)source).RunLoadAsync(Load, CancellationToken.None);
			var otherLoad = ((ILoaderUriImageSource)other).RunLoadAsync(Load, CancellationToken.None);

			Assert.True(await source.Cancel());
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load);

			// Other image sources, and later loads of this one, are not affected.
			var laterLoad = ((ILoaderUriImageSource)source).RunLoadAsync(Load, CancellationToken.None);
			release.SetResult(1);
			Assert.Equal(1, await otherLoad);
			Assert.Equal(1, await laterLoad);
			Assert.False(await source.Cancel());
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CancelReturnsTrueOnlyForLoadsWhoseResultIsNotUsed(bool fails)
		{
			for (var i = 0; i < 500; i++)
			{
				var source = new UriImageSource { Uri = new Uri("https://example.com/image.png") };
				var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
				var load = ((ILoaderUriImageSource)source).RunLoadAsync(token => release.Task.WaitAsync(token), CancellationToken.None);

				// The load finishes (or fails) while it is cancelled.
				if (fails)
					release.SetException(new InvalidOperationException());
				else
					release.SetResult(1);
				var cancelled = await source.Cancel();

				if (cancelled)
					await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load);
				else if (fails)
					await Assert.ThrowsAsync<InvalidOperationException>(() => load);
				else
					Assert.Equal(1, await load);
			}
		}

		[Fact]
		public async Task LoadsOfTheSameImageSourceDoNotCancelEachOther()
		{
			var source = new UriImageSource { Uri = new Uri("https://example.com/image.png") };
			var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
			Task<int> Load(CancellationToken token) => release.Task.WaitAsync(token);

			var first = ((ILoaderUriImageSource)source).RunLoadAsync(Load, CancellationToken.None);
			var second = ((ILoaderUriImageSource)source).RunLoadAsync(Load, CancellationToken.None);
			release.SetResult(1);

			Assert.Equal(1, await first);
			Assert.Equal(1, await second);
		}

		[Fact]
		public void NullUriDoesNotCrash()
		{
			var loader = new UriImageSource();
			loader.Uri = null;
		}

		[Fact]
		public void MaxResponseContentBufferSizeDefaultsTo50MiB()
		{
			var originalValue = AppContext.GetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey);

			try
			{
				AppContext.SetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey, null);

				Assert.Equal(50 * 1024 * 1024, UriImageSource.GetMaxResponseContentBufferSize());
			}
			finally
			{
				AppContext.SetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey, originalValue);
			}
		}

		[Fact]
		public void MaxResponseContentBufferSizeCanBeConfigured()
		{
			var originalValue = AppContext.GetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey);

			try
			{
				foreach (var configuredValue in new object[] { 1024, 2048L, "4096" })
				{
					AppContext.SetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey, configuredValue);

					Assert.Equal(Convert.ToInt32(configuredValue), UriImageSource.GetMaxResponseContentBufferSize());
				}
			}
			finally
			{
				AppContext.SetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey, originalValue);
			}
		}

		[Theory]
		[InlineData(0)]
		[InlineData(-1)]
		[InlineData(2147483648L)]
		[InlineData("invalid")]
		public void MaxResponseContentBufferSizeRejectsInvalidValues(object configuredValue)
		{
			var originalValue = AppContext.GetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey);

			try
			{
				AppContext.SetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey, configuredValue);

				Assert.Throws<InvalidOperationException>(() => UriImageSource.GetMaxResponseContentBufferSize());
			}
			finally
			{
				AppContext.SetData(UriImageSource.MaxResponseContentBufferSizeAppContextKey, originalValue);
			}
		}

		[Fact]
		public void SameUriHasSameCachePath()
		{
			var url = $"https://example.com/image.png?version={new string('a', 300)}";

			Assert.Equal(
				UriImageSourceCache.GetCachePath(new Uri(url), "cache"),
				UriImageSourceCache.GetCachePath(new Uri(url), "cache"));
			Assert.Equal(UriImageDiskCache.GetFileName(new Uri(url)), UriImageDiskCache.GetFileName(new Uri(url)));
		}

		[Fact]
		public void DifferentUrisHaveDifferentCachePaths()
		{
			var url = $"https://example.com/image.png?version={new string('a', 300)}";

			Assert.NotEqual(
				UriImageSourceCache.GetCachePath(new Uri(url + "1"), "cache"),
				UriImageSourceCache.GetCachePath(new Uri(url + "2"), "cache"));
			Assert.NotEqual(UriImageDiskCache.GetFileName(new Uri(url + "1")), UriImageDiskCache.GetFileName(new Uri(url + "2")));
		}

		static async Task<byte[]> ReadAllBytesAsync(Stream stream)
		{
			using var destination = new MemoryStream();
			await stream.CopyToAsync(destination);
			return destination.ToArray();
		}

		sealed class UnavailableCacheFileSystem : IFileSystem
		{
			public string CacheDirectory => throw new UnauthorizedAccessException();
			public string AppDataDirectory => throw new NotSupportedException();
			public Task<Stream> OpenAppPackageFileAsync(string filename) => throw new NotSupportedException();
			public Task<bool> AppPackageFileExistsAsync(string filename) => throw new NotSupportedException();
		}

		sealed class TemporaryDirectory : IDisposable
		{
			public TemporaryDirectory()
			{
				Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"maui-uri-image-cache-{Guid.NewGuid():N}");
				Directory.CreateDirectory(Path);
			}

			public string Path { get; }

			public void Dispose() => Directory.Delete(Path, true);
		}
	}

	[CollectionDefinition(nameof(FileSystemCollection), DisableParallelization = true)]
	public sealed class FileSystemCollection
	{
	}

	sealed class TestFileSystem : IFileSystem
	{
		public TestFileSystem(string cacheDirectory)
		{
			CacheDirectory = cacheDirectory;
		}

		public string CacheDirectory { get; }

		public string AppDataDirectory => throw new NotSupportedException();

		public Task<Stream> OpenAppPackageFileAsync(string filename) => throw new NotSupportedException();

		public Task<bool> AppPackageFileExistsAsync(string filename) => throw new NotSupportedException();
	}

	sealed class LoopbackHttpServer : IDisposable
	{
		readonly byte[] _content;
		readonly TimeSpan _responseDelay;
		readonly CancellationTokenSource _cancellationTokenSource = new();
		readonly TcpListener _listener = new(IPAddress.Loopback, 0);
		readonly TaskCompletionSource _requestReceived = new(TaskCreationOptions.RunContinuationsAsynchronously);
		readonly Task _serverTask;
		int _requestCount;
		int _connectionCount;
		int _receivedCookie;

		readonly string _responseHeaders;
		readonly TimeSpan _chunkDelay;
		readonly int _chunkSize;
		readonly string _failureStatusAfterFirstRequest;
		readonly bool _truncateAfterFirstRequest;
		readonly bool _keepAlive;

		public LoopbackHttpServer(
			byte[] content,
			TimeSpan responseDelay = default,
			string responseHeaders = "",
			TimeSpan chunkDelay = default,
			int chunkSize = int.MaxValue,
			string failureStatusAfterFirstRequest = null,
			bool truncateAfterFirstRequest = false,
			bool keepAlive = false)
		{
			_content = content;
			_responseDelay = responseDelay;
			_responseHeaders = responseHeaders;
			_chunkDelay = chunkDelay;
			_chunkSize = chunkSize;
			_failureStatusAfterFirstRequest = failureStatusAfterFirstRequest;
			_truncateAfterFirstRequest = truncateAfterFirstRequest;
			_keepAlive = keepAlive;
			_listener.Start();
			Uri = new Uri($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/image");
			_serverTask = RunAsync(_cancellationTokenSource.Token);
		}

		public Uri Uri { get; }

		public int RequestCount => Volatile.Read(ref _requestCount);
		public int ConnectionCount => Volatile.Read(ref _connectionCount);
		public bool ReceivedCookie => Volatile.Read(ref _receivedCookie) != 0;

		public Task RequestReceived => _requestReceived.Task;

		async Task RunAsync(CancellationToken cancellationToken)
		{
			try
			{
				while (!cancellationToken.IsCancellationRequested)
				{
					using var client = await _listener.AcceptTcpClientAsync(cancellationToken);
					Interlocked.Increment(ref _connectionCount);
					var stream = client.GetStream();
					using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
					while (await HandleRequestAsync(stream, reader, cancellationToken) && _keepAlive)
					{
					}
				}
			}
			catch (OperationCanceledException)
			{
			}
			catch (ObjectDisposedException)
			{
			}
		}

		async Task<bool> HandleRequestAsync(NetworkStream stream, StreamReader reader, CancellationToken cancellationToken)
		{
			if (await reader.ReadLineAsync(cancellationToken) is null)
				return false;

			while (await reader.ReadLineAsync(cancellationToken) is { Length: > 0 } header)
			{
				if (header.StartsWith("Cookie:", StringComparison.OrdinalIgnoreCase))
					Volatile.Write(ref _receivedCookie, 1);
			}

			var request = Interlocked.Increment(ref _requestCount);
			_requestReceived.TrySetResult();
			await Task.Delay(_responseDelay, cancellationToken);

			if (_failureStatusAfterFirstRequest is not null && request > 1)
			{
				await stream.WriteAsync(Encoding.ASCII.GetBytes(
					$"HTTP/1.1 {_failureStatusAfterFirstRequest}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"), cancellationToken);
				return false;
			}

			var headers = Encoding.ASCII.GetBytes(
				$"HTTP/1.1 200 OK\r\nContent-Length: {_content.Length}\r\n{_responseHeaders}Connection: {(_keepAlive ? "keep-alive" : "close")}\r\n\r\n");
			await stream.WriteAsync(headers, cancellationToken);

			var bytesToSend = _truncateAfterFirstRequest && request > 1 ? _content.Length - 1 : _content.Length;
			for (var offset = 0; offset < bytesToSend; offset += _chunkSize)
			{
				var count = Math.Min(_chunkSize, bytesToSend - offset);
				await stream.WriteAsync(_content.AsMemory(offset, count), cancellationToken);
				if (offset + count < bytesToSend)
					await Task.Delay(_chunkDelay, cancellationToken);
			}
			return bytesToSend == _content.Length;
		}

		public void Dispose()
		{
			_cancellationTokenSource.Cancel();
			_listener.Stop();

			try
			{
				_serverTask.GetAwaiter().GetResult();
			}
			catch (SocketException)
			{
			}

			_cancellationTokenSource.Dispose();
		}
	}
}
