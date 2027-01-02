#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[CollectionDefinition(Name, DisableParallelization = true)]
	public sealed class ImageGetterTestCollection
	{
		public const string Name = "ImageGetter";
	}

	[Collection(ImageGetterTestCollection.Name)]
	[Category(TestCategory.Label)]
	public class ImageGetterTests
	{
		readonly ITestOutputHelper _output;

		public ImageGetterTests(ITestOutputHelper output)
		{
			_output = output;
		}

		[Fact(DisplayName = "Concurrent HTML image requests are de-duplicated")]
		public async Task ConcurrentHtmlImageRequestsAreDeduplicated()
		{
			Microsoft.Maui.Platform.ImageGetter.ClearCache();
			const int callerCount = 16;
			var source = UniqueSource();
			var imageBytes = CreatePng();
			var releaseResponse = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var requestStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var ready = new CountdownEvent(callerCount);
			var start = new ManualResetEventSlim();
			var callersReturned = new CountdownEvent(callerCount);
			var allCallbacksCompleted =
				new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var requestCount = 0;
			var callbackCount = 0;

			Task<HttpResponseMessage> GetResponseAsync(Uri uri, CancellationToken cancellationToken)
			{
				Interlocked.Increment(ref requestCount);
				requestStarted.TrySetResult();
				return RespondAfterReleaseAsync(imageBytes, releaseResponse.Task, cancellationToken);
			}

			var getters = new Microsoft.Maui.Platform.ImageGetter[callerCount];
			for (var i = 0; i < callerCount; i++)
			{
				getters[i] = new Microsoft.Maui.Platform.ImageGetter(
					ApplicationResources,
					() =>
					{
						if (Interlocked.Increment(ref callbackCount) == callerCount)
							allCallbacksCompleted.TrySetResult();
					},
					GetResponseAsync);
			}

			var threads = new Thread[callerCount];
			for (var i = 0; i < callerCount; i++)
			{
				var getter = getters[i];
				threads[i] = new Thread(() =>
				{
					ready.Signal();
					start.Wait();
					_ = getter.GetDrawable(source);
					callersReturned.Signal();
				});
				threads[i].Start();
			}

			Assert.True(ready.Wait(TimeSpan.FromSeconds(5)));
			var stopwatch = Stopwatch.StartNew();
			start.Set();

			try
			{
				await requestStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
				Assert.True(callersReturned.Wait(TimeSpan.FromSeconds(5)));
				Assert.Equal(1, Volatile.Read(ref requestCount));
			}
			finally
			{
				releaseResponse.TrySetResult();
				foreach (var thread in threads)
					Assert.True(thread.Join(TimeSpan.FromSeconds(5)));
			}

			await allCallbacksCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));
			stopwatch.Stop();
			_output.WriteLine(
				$"ConcurrentGet: callers={callerCount}, requests={requestCount}, " +
				$"callbacks={callbackCount}, elapsedMs={stopwatch.Elapsed.TotalMilliseconds:F1}");
		}

		[Fact(DisplayName = "Cache publication recheck prevents a late duplicate request")]
		public async Task CachePublicationPreventsLateDuplicateRequest()
		{
			Microsoft.Maui.Platform.ImageGetter.ClearCache();
			var source = UniqueSource();
			var imageBytes = CreatePng();
			var publicationPaused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var continuePublication = new ManualResetEventSlim();
			var lateLoaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var requestCount = 0;

			Task<HttpResponseMessage> GetResponseAsync(Uri uri, CancellationToken cancellationToken)
			{
				Interlocked.Increment(ref requestCount);
				return Task.FromResult(CreateResponse(imageBytes));
			}

			var lateGetter = new Microsoft.Maui.Platform.ImageGetter(
				ApplicationResources,
				() => lateLoaded.TrySetResult(),
				GetResponseAsync,
				beforeRequestPublication: () =>
				{
					publicationPaused.TrySetResult();
					Assert.True(continuePublication.Wait(TimeSpan.FromSeconds(5)));
				});

			var lateLookup = Task.Run(() => lateGetter.GetDrawable(source));
			await publicationPaused.Task.WaitAsync(TimeSpan.FromSeconds(5));

			try
			{
				_ = await LoadDrawableAsync(ApplicationResources, source, GetResponseAsync);
			}
			finally
			{
				continuePublication.Set();
			}

			_ = await lateLookup.WaitAsync(TimeSpan.FromSeconds(5));
			await lateLoaded.Task.WaitAsync(TimeSpan.FromSeconds(5));
			Assert.Equal(1, requestCount);
		}

		[Fact(DisplayName = "Cached HTML images are LRU and retain context-local drawables")]
		public async Task CacheIsLruAndDoesNotShareDrawables()
		{
			Microsoft.Maui.Platform.ImageGetter.ClearCache();
			var imageBytes = CreatePng();
			var requestCount = 0;

			Task<HttpResponseMessage> GetResponseAsync(Uri uri, CancellationToken cancellationToken)
			{
				Interlocked.Increment(ref requestCount);
				return Task.FromResult(CreateResponse(imageBytes));
			}

			var firstSource = UniqueSource("first");
			var firstDrawable = await LoadDrawableAsync(
				ApplicationResources,
				firstSource,
				GetResponseAsync);
			var secondDrawable = await LoadDrawableAsync(
				Resources.System!,
				firstSource,
				GetResponseAsync);

			Assert.NotSame(firstDrawable, secondDrawable);

			var fillSources = new string[Microsoft.Maui.Platform.ImageGetter.MaxCacheEntries - 1];
			for (var i = 0; i < Microsoft.Maui.Platform.ImageGetter.MaxCacheEntries - 1; i++)
			{
				fillSources[i] = UniqueSource($"fill-{i}");
				_ = await LoadDrawableAsync(
					ApplicationResources,
					fillSources[i],
					GetResponseAsync);
			}

			_ = await LoadDrawableAsync(ApplicationResources, firstSource, GetResponseAsync);
			_ = await LoadDrawableAsync(
				ApplicationResources,
				UniqueSource("newest"),
				GetResponseAsync);

			Assert.Equal(Microsoft.Maui.Platform.ImageGetter.MaxCacheEntries + 1, requestCount);
			_ = await LoadDrawableAsync(ApplicationResources, firstSource, GetResponseAsync);
			Assert.Equal(Microsoft.Maui.Platform.ImageGetter.MaxCacheEntries + 1, requestCount);

			_ = await LoadDrawableAsync(ApplicationResources, fillSources[0], GetResponseAsync);
			Assert.Equal(Microsoft.Maui.Platform.ImageGetter.MaxCacheEntries + 2, requestCount);

			var state = Microsoft.Maui.Platform.ImageGetter.GetCacheState();
			Assert.InRange(state.EntryCount, 1, Microsoft.Maui.Platform.ImageGetter.MaxCacheEntries);
			Assert.InRange(state.ByteCount, 1, Microsoft.Maui.Platform.ImageGetter.MaxCachedImageBytes);
			_output.WriteLine(
				$"CacheState: entries={state.EntryCount}, bytes={state.ByteCount}, " +
				$"inFlight={state.InFlightCount}");
		}

		[Fact(DisplayName = "Evicted HTML bitmaps stay usable while a drawable retains them")]
		public async Task EvictedBitmapStaysUsableWhileDrawableIsRetained()
		{
			Microsoft.Maui.Platform.ImageGetter.ClearCache();
			var imageBytes = CreatePng();
			var requestCount = 0;

			Task<HttpResponseMessage> GetResponseAsync(Uri uri, CancellationToken cancellationToken)
			{
				Interlocked.Increment(ref requestCount);
				return Task.FromResult(CreateResponse(imageBytes));
			}

			var source = UniqueSource("retained");
			var retained = await LoadDrawableAsync(ApplicationResources, source, GetResponseAsync);
			for (var i = 0; i < Microsoft.Maui.Platform.ImageGetter.MaxCacheEntries; i++)
			{
				_ = await LoadDrawableAsync(
					ApplicationResources,
					UniqueSource($"evict-{i}"),
					GetResponseAsync);
			}

			Assert.False(retained.Bitmap!.IsRecycled);
			using var target = Bitmap.CreateBitmap(1, 1, Bitmap.Config.Argb8888!);
			using var canvas = new Canvas(target);
			retained.Draw(canvas);

			_ = await LoadDrawableAsync(ApplicationResources, source, GetResponseAsync);
			Assert.Equal(Microsoft.Maui.Platform.ImageGetter.MaxCacheEntries + 2, requestCount);
		}

		[Fact(DisplayName = "HTML image downsampling preserves original drawable bounds")]
		public async Task DownsamplingPreservesOriginalDrawableBounds()
		{
			Microsoft.Maui.Platform.ImageGetter.ClearCache();
			const int originalWidth = 5000;
			var imageBytes = CreatePng(originalWidth, 1);

			Task<HttpResponseMessage> GetResponseAsync(Uri uri, CancellationToken cancellationToken) =>
				Task.FromResult(CreateResponse(imageBytes));

			var drawable = await LoadDrawableAsync(
				ApplicationResources,
				UniqueSource("downsample"),
				GetResponseAsync);

			Assert.True(drawable.Bitmap!.Width < originalWidth);
			Assert.Equal(originalWidth, drawable.Bounds.Right);
		}

		[Fact(DisplayName = "HTML image cache obeys its decoded byte budget")]
		public async Task CacheObeysDecodedByteBudget()
		{
			Microsoft.Maui.Platform.ImageGetter.ClearCache();
			var imageBytes = CreatePng(1024, 1024);

			Task<HttpResponseMessage> GetResponseAsync(Uri uri, CancellationToken cancellationToken) =>
				Task.FromResult(CreateResponse(imageBytes));

			for (var i = 0; i < 10; i++)
			{
				await LoadDrawableAsync(
					ApplicationResources,
					UniqueSource($"large-{i}"),
					GetResponseAsync);
			}

			var state = Microsoft.Maui.Platform.ImageGetter.GetCacheState();
			Assert.InRange(state.EntryCount, 1, Microsoft.Maui.Platform.ImageGetter.MaxCacheEntries);
			Assert.InRange(state.ByteCount, 1, Microsoft.Maui.Platform.ImageGetter.MaxCachedImageBytes);
			_output.WriteLine(
				$"DecodedCacheBudget: entries={state.EntryCount}, bytes={state.ByteCount}, " +
				$"limit={Microsoft.Maui.Platform.ImageGetter.MaxCachedImageBytes}");
		}

		[Fact(DisplayName = "HTML image downloads reject oversized responses without a length header")]
		public async Task UnknownLengthDownloadIsBounded()
		{
			Microsoft.Maui.Platform.ImageGetter.ClearCache();
			var source = UniqueSource();
			var requestCount = 0;
			SyntheticReadStream? stream = null;

			Task<HttpResponseMessage> GetResponseAsync(Uri uri, CancellationToken cancellationToken)
			{
				Interlocked.Increment(ref requestCount);
				stream = new SyntheticReadStream(
					Microsoft.Maui.Platform.ImageGetter.MaxImageBytes + 1L,
					CreatePng());
				var response = new HttpResponseMessage(HttpStatusCode.OK)
				{
					Content = new StreamContent(stream)
				};
				Assert.Null(response.Content.Headers.ContentLength);
				return Task.FromResult(response);
			}

			var getter = new Microsoft.Maui.Platform.ImageGetter(
				ApplicationResources,
				null,
				GetResponseAsync);

			_ = getter.GetDrawable(source);
			Assert.NotNull(stream);
			await stream!.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(10));
			await WaitForNoInFlightRequestsAsync();

			_ = getter.GetDrawable(source);
			Assert.Equal(2, requestCount);
			await stream!.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(10));
			Assert.Equal(0, Microsoft.Maui.Platform.ImageGetter.GetCacheState().EntryCount);
		}

		[Fact(DisplayName = "HTML image download timeout cancels the response pipeline")]
		public async Task ImageDownloadTimeoutCancelsResponsePipeline()
		{
			Microsoft.Maui.Platform.ImageGetter.ClearCache();
			var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var unexpectedErrors = 0;

			async Task<HttpResponseMessage> GetResponseAsync(Uri uri, CancellationToken cancellationToken)
			{
				try
				{
					await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
					return CreateResponse(CreatePng());
				}
				catch (OperationCanceledException)
				{
					cancelled.TrySetResult();
					throw;
				}
			}

			var getter = new Microsoft.Maui.Platform.ImageGetter(
				ApplicationResources,
				null,
				GetResponseAsync,
				TimeSpan.FromMilliseconds(100),
				_ => Interlocked.Increment(ref unexpectedErrors));

			_ = getter.GetDrawable(UniqueSource());
			await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
			await WaitForNoInFlightRequestsAsync();
			Assert.Equal(0, unexpectedErrors);
		}

		[Fact(DisplayName = "HTML image timeout cancels a stalled response body")]
		public async Task ImageDownloadTimeoutCancelsStalledResponseBody()
		{
			Microsoft.Maui.Platform.ImageGetter.ClearCache();
			var stream = new BlockingReadStream();
			var unexpectedErrors = 0;

			Task<HttpResponseMessage> GetResponseAsync(Uri uri, CancellationToken cancellationToken) =>
				Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
				{
					Content = new StreamContent(stream)
				});

			var getter = new Microsoft.Maui.Platform.ImageGetter(
				ApplicationResources,
				null,
				GetResponseAsync,
				TimeSpan.FromMilliseconds(100),
				_ => Interlocked.Increment(ref unexpectedErrors));

			_ = getter.GetDrawable(UniqueSource());
			await stream.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
			await stream.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(5));
			await WaitForNoInFlightRequestsAsync();
			Assert.Equal(0, unexpectedErrors);
		}

		[Fact(DisplayName = "Unexpected HTML image task faults are observed")]
		public async Task UnexpectedImageTaskFaultIsObserved()
		{
			Microsoft.Maui.Platform.ImageGetter.ClearCache();
			var observed = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);

			var getter = new Microsoft.Maui.Platform.ImageGetter(
				ApplicationResources,
				null,
				(_, _) => Task.FromException<HttpResponseMessage>(
					new InvalidOperationException("Synthetic image transport fault")),
				onUnexpectedError: exception => observed.TrySetResult(exception));

			_ = getter.GetDrawable(UniqueSource());

			var exception = await observed.Task.WaitAsync(TimeSpan.FromSeconds(5));
			Assert.IsType<InvalidOperationException>(exception);
			Assert.Equal("Synthetic image transport fault", exception.Message);
		}

		[Fact(DisplayName = "Repeated pending HTML image lookups reuse the placeholder")]
		public async Task RepeatedPendingLookupsReusePlaceholder()
		{
			Microsoft.Maui.Platform.ImageGetter.ClearCache();
			var source = UniqueSource();
			var requestStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var releaseResponse = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var imageBytes = CreatePng();

			async Task<HttpResponseMessage> GetResponseAsync(Uri uri, CancellationToken cancellationToken)
			{
				requestStarted.TrySetResult();
				await releaseResponse.Task.WaitAsync(cancellationToken);
				return CreateResponse(imageBytes);
			}

			var getter = new Microsoft.Maui.Platform.ImageGetter(
				ApplicationResources,
				null,
				GetResponseAsync);
			var placeholder = getter.GetDrawable(source);
			await requestStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

			var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
			var stopwatch = Stopwatch.StartNew();
			var samePlaceholder = true;
			for (var i = 0; i < 10_000; i++)
				samePlaceholder &= ReferenceEquals(placeholder, getter.GetDrawable(source));
			stopwatch.Stop();
			var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

			releaseResponse.TrySetResult();
			await WaitForNoInFlightRequestsAsync();
			Assert.True(samePlaceholder);
			_output.WriteLine(
				$"PendingLookup: calls=10000, elapsedMs={stopwatch.Elapsed.TotalMilliseconds:F1}, " +
				$"allocatedBytes={allocated}");
		}

		static Resources ApplicationResources =>
			global::Android.App.Application.Context.Resources!;

		static async Task<BitmapDrawable> LoadDrawableAsync(
			Resources resources,
			string source,
			Func<Uri, CancellationToken, Task<HttpResponseMessage>> getResponseAsync)
		{
			var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var getter = new Microsoft.Maui.Platform.ImageGetter(
				resources,
				() => loaded.TrySetResult(),
				getResponseAsync);

			var drawable = getter.GetDrawable(source);
			if (drawable is not BitmapDrawable bitmapDrawable)
			{
				await loaded.Task.WaitAsync(TimeSpan.FromSeconds(5));
				bitmapDrawable = Assert.IsType<BitmapDrawable>(getter.GetDrawable(source));
			}

			return bitmapDrawable;
		}

		static string UniqueSource(string prefix = "image") =>
			$"https://image.invalid/{prefix}-{Guid.NewGuid():N}.png";

		static byte[] CreatePng(int width = 1, int height = 1)
		{
			using var bitmap = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!);
			using var stream = new MemoryStream();
			Assert.True(bitmap.Compress(Bitmap.CompressFormat.Png!, 100, stream));
			return stream.ToArray();
		}

		static HttpResponseMessage CreateResponse(byte[] imageBytes) =>
			new(HttpStatusCode.OK)
			{
				Content = new ByteArrayContent(imageBytes)
			};

		static async Task<HttpResponseMessage> RespondAfterReleaseAsync(
			byte[] imageBytes,
			Task release,
			CancellationToken cancellationToken)
		{
			await release.WaitAsync(cancellationToken);
			return CreateResponse(imageBytes);
		}

		static async Task WaitForNoInFlightRequestsAsync()
		{
			var stopwatch = Stopwatch.StartNew();
			while (Microsoft.Maui.Platform.ImageGetter.GetCacheState().InFlightCount != 0)
			{
				Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5));
				await Task.Delay(10);
			}
		}

		sealed class SyntheticReadStream : Stream
		{
			readonly byte[] _prefix;
			long _remaining;
			int _prefixOffset;

			public SyntheticReadStream(long length, byte[] prefix)
			{
				_remaining = length;
				_prefix = prefix;
				Assert.True(prefix.Length > 0 && prefix.Length <= length);
			}

			public TaskCompletionSource Disposed { get; } =
				new(TaskCreationOptions.RunContinuationsAsynchronously);

			public override bool CanRead => true;
			public override bool CanSeek => false;
			public override bool CanWrite => false;
			public override long Length => throw new NotSupportedException();
			public override long Position
			{
				get => throw new NotSupportedException();
				set => throw new NotSupportedException();
			}

			public override void Flush()
			{
			}

			public override int Read(byte[] buffer, int offset, int count)
			{
				var bytesRead = (int)Math.Min(count, _remaining);
				var prefixBytes = Math.Min(bytesRead, _prefix.Length - _prefixOffset);
				Array.Copy(_prefix, _prefixOffset, buffer, offset, prefixBytes);
				Array.Clear(buffer, offset + prefixBytes, bytesRead - prefixBytes);
				_prefixOffset += prefixBytes;
				_remaining -= bytesRead;
				return bytesRead;
			}

			public override ValueTask<int> ReadAsync(
				Memory<byte> buffer,
				CancellationToken cancellationToken = default)
			{
				cancellationToken.ThrowIfCancellationRequested();
				var bytesRead = (int)Math.Min(buffer.Length, _remaining);
				buffer.Span[..bytesRead].Clear();
				var prefixBytes = Math.Min(bytesRead, _prefix.Length - _prefixOffset);
				_prefix.AsSpan(_prefixOffset, prefixBytes).CopyTo(buffer.Span[..prefixBytes]);
				_prefixOffset += prefixBytes;
				_remaining -= bytesRead;
				return ValueTask.FromResult(bytesRead);
			}

			public override long Seek(long offset, SeekOrigin origin) =>
				throw new NotSupportedException();

			public override void SetLength(long value) =>
				throw new NotSupportedException();

			public override void Write(byte[] buffer, int offset, int count) =>
				throw new NotSupportedException();

			protected override void Dispose(bool disposing)
			{
				Disposed.TrySetResult();
				base.Dispose(disposing);
			}
		}

		sealed class BlockingReadStream : Stream
		{
			public TaskCompletionSource Cancelled { get; } =
				new(TaskCreationOptions.RunContinuationsAsynchronously);
			public TaskCompletionSource Disposed { get; } =
				new(TaskCreationOptions.RunContinuationsAsynchronously);

			public override bool CanRead => true;
			public override bool CanSeek => false;
			public override bool CanWrite => false;
			public override long Length => throw new NotSupportedException();
			public override long Position
			{
				get => throw new NotSupportedException();
				set => throw new NotSupportedException();
			}

			public override void Flush()
			{
			}

			public override int Read(byte[] buffer, int offset, int count) =>
				throw new NotSupportedException();

			public override async ValueTask<int> ReadAsync(
				Memory<byte> buffer,
				CancellationToken cancellationToken = default)
			{
				try
				{
					await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
					return 0;
				}
				catch (OperationCanceledException)
				{
					Cancelled.TrySetResult();
					throw;
				}
			}

			public override long Seek(long offset, SeekOrigin origin) =>
				throw new NotSupportedException();

			public override void SetLength(long value) =>
				throw new NotSupportedException();

			public override void Write(byte[] buffer, int offset, int count) =>
				throw new NotSupportedException();

			protected override void Dispose(bool disposing)
			{
				Disposed.TrySetResult();
				base.Dispose(disposing);
			}
		}
	}
}
