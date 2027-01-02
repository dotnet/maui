using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Text;
using Android.Util;

namespace Microsoft.Maui.Platform
{
	internal class ImageGetter : Java.Lang.Object, Html.IImageGetter
	{
		const string Tag = "MauiImageGetter";
		const int ImageLoadTimeoutSeconds = 30;
		const int MaxImageDimension = 4096;
		const long MaxImagePixels = 8_000_000;

		internal const int MaxCacheEntries = 50;
		internal const int MaxImageBytes = 10 * 1024 * 1024;
		internal const long MaxCachedImageBytes = 32 * 1024 * 1024;

		static readonly ConcurrentDictionary<string, Lazy<Task<ImageData?>>> s_inFlight =
			new(StringComparer.Ordinal);
		static readonly Dictionary<string, LinkedListNode<CacheEntry>> s_cache =
			new(StringComparer.Ordinal);
		static readonly LinkedList<CacheEntry> s_cacheLru = new();
		static readonly object s_cacheLock = new();
		static readonly HttpClient s_httpClient = new()
		{
			Timeout = TimeSpan.FromSeconds(ImageLoadTimeoutSeconds)
		};
		static long s_cachedImageBytes;

		readonly Dictionary<string, BitmapDrawable> _drawables = new(StringComparer.Ordinal);
		readonly HashSet<string> _pending = new(StringComparer.Ordinal);
		readonly object _instanceLock = new();
		readonly Resources _resources;
		readonly Action? _onImageLoaded;
		readonly Action? _beforeRequestPublication;
		readonly Action<Exception>? _onUnexpectedError;
		readonly Func<Uri, CancellationToken, Task<HttpResponseMessage>> _getResponseAsync;
		readonly TimeSpan _loadTimeout;
		readonly SynchronizationContext? _syncContext;
		ColorDrawable? _placeholder;

		public ImageGetter(Resources resources, Action? onImageLoaded = null)
			: this(
				resources,
				onImageLoaded,
				static (uri, cancellationToken) => s_httpClient.GetAsync(
					uri,
					HttpCompletionOption.ResponseHeadersRead,
					cancellationToken))
		{
		}

		internal ImageGetter(
			Resources resources,
			Action? onImageLoaded,
			Func<Uri, CancellationToken, Task<HttpResponseMessage>> getResponseAsync,
			TimeSpan? loadTimeout = null,
			Action<Exception>? onUnexpectedError = null,
			Action? beforeRequestPublication = null)
		{
			_resources = resources ?? throw new ArgumentNullException(nameof(resources));
			_onImageLoaded = onImageLoaded;
			_getResponseAsync = getResponseAsync ?? throw new ArgumentNullException(nameof(getResponseAsync));
			_loadTimeout = loadTimeout ?? TimeSpan.FromSeconds(ImageLoadTimeoutSeconds);
			if (_loadTimeout <= TimeSpan.Zero)
				throw new ArgumentOutOfRangeException(nameof(loadTimeout));

			_onUnexpectedError = onUnexpectedError;
			_beforeRequestPublication = beforeRequestPublication;
			_syncContext = SynchronizationContext.Current;
		}

		public Drawable? GetDrawable(string? source)
		{
			if (string.IsNullOrWhiteSpace(source))
				return null;

			lock (_instanceLock)
			{
				if (_drawables.TryGetValue(source, out var drawable))
					return drawable;

				if (_pending.Contains(source))
					return GetPlaceholder();
			}

			if (!Uri.TryCreate(source, UriKind.Absolute, out var uri) ||
				(uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
			{
				Log.Warn(Tag, $"Skipping image with unsupported URI scheme: {source}");
				lock (_instanceLock)
					return GetPlaceholder();
			}

			lock (_instanceLock)
			{
				if (_drawables.TryGetValue(source, out var drawable))
					return drawable;

				if (_pending.Contains(source))
					return GetPlaceholder();

				if (TryGetCachedImage(source, out var image))
					return CreateDrawable(source, image);

				_pending.Add(source);
			}

			_beforeRequestPublication?.Invoke();

			var candidate = new Lazy<Task<ImageData?>>(
				() => ObserveDownload(
					LoadImageAsync(source, uri),
					source,
					_onUnexpectedError),
				LazyThreadSafetyMode.ExecutionAndPublication);
			var request = s_inFlight.GetOrAdd(source, candidate);
			ObserveCompletion(CompleteLoadAsync(source, request), source, _onUnexpectedError);

			lock (_instanceLock)
				return GetPlaceholder();
		}

		async Task<ImageData?> LoadImageAsync(string source, Uri uri)
		{
			if (TryGetCachedImage(source, out var cached))
				return cached;

			using var timeout = new CancellationTokenSource(_loadTimeout);

			try
			{
				using var response = await _getResponseAsync(uri, timeout.Token).ConfigureAwait(false);

				response.EnsureSuccessStatusCode();

				var contentLength = response.Content.Headers.ContentLength;
				if (contentLength > MaxImageBytes)
				{
					Log.Warn(Tag, $"Image exceeds {MaxImageBytes} byte limit ({contentLength} bytes): {source}");
					return null;
				}

				var imageBytes = await ReadImageBytesAsync(response.Content, source, timeout.Token).ConfigureAwait(false);
				if (imageBytes is null)
					return null;

				timeout.Token.ThrowIfCancellationRequested();
				var image = await DecodeImageAsync(imageBytes, source, timeout.Token).ConfigureAwait(false);
				if (image is null)
					return null;

				CacheImage(source, image);
				return image;
			}
			catch (HttpRequestException ex)
			{
				Log.Warn(Tag, $"Failed to download image '{source}': {ex.Message}");
			}
			catch (IOException ex)
			{
				Log.Warn(Tag, $"IO error loading image '{source}': {ex.Message}");
			}
			catch (OperationCanceledException)
			{
				Log.Debug(Tag, $"Image download timed out or was cancelled: {source}");
			}

			return null;
		}

		async Task CompleteLoadAsync(string source, Lazy<Task<ImageData?>> request)
		{
			try
			{
				var image = await request.Value.ConfigureAwait(false);
				if (image is null)
					return;

				lock (_instanceLock)
				{
					if (!_drawables.TryGetValue(source, out _))
						CreateDrawable(source, image);
				}

				if (_onImageLoaded is not null)
				{
					if (_syncContext is not null)
						_syncContext.Post(_ => _onImageLoaded.Invoke(), null);
					else
						_onImageLoaded.Invoke();
				}
			}
			finally
			{
				lock (_instanceLock)
					_pending.Remove(source);

				((ICollection<KeyValuePair<string, Lazy<Task<ImageData?>>>>)s_inFlight)
					.Remove(new KeyValuePair<string, Lazy<Task<ImageData?>>>(source, request));
			}
		}

		static async Task<byte[]?> ReadImageBytesAsync(
			HttpContent content,
			string source,
			CancellationToken cancellationToken)
		{
			var contentLength = content.Headers.ContentLength;
			var initialCapacity = contentLength is >= 0 and <= int.MaxValue
				? (int)contentLength.Value
				: 0;

			using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
			using var imageBuffer = new MemoryStream(initialCapacity);
			var copyBuffer = ArrayPool<byte>.Shared.Rent(81920);

			try
			{
				while (true)
				{
					var remaining = MaxImageBytes - (int)imageBuffer.Length;
					var bytesToRead = Math.Min(copyBuffer.Length, remaining + 1);
					var bytesRead = await stream
						.ReadAsync(copyBuffer.AsMemory(0, bytesToRead), cancellationToken)
						.ConfigureAwait(false);

					if (bytesRead == 0)
						return imageBuffer.ToArray();

					if (bytesRead > remaining)
					{
						Log.Warn(Tag, $"Image exceeds {MaxImageBytes} byte limit while downloading: {source}");
						return null;
					}

					imageBuffer.Write(copyBuffer, 0, bytesRead);
				}
			}
			finally
			{
				ArrayPool<byte>.Shared.Return(copyBuffer);
			}
		}

		static async Task<ImageData?> DecodeImageAsync(
			byte[] imageBytes,
			string source,
			CancellationToken cancellationToken)
		{
			var options = new BitmapFactory.Options
			{
				InJustDecodeBounds = true
			};

			using (var boundsStream = new MemoryStream(imageBytes, writable: false))
			{
				_ = await BitmapFactory
					.DecodeStreamAsync(boundsStream, null, options)
					.ConfigureAwait(false);
			}

			if (options.OutWidth <= 0 || options.OutHeight <= 0)
			{
				Log.Warn(Tag, $"Unable to decode image data: {source}");
				return null;
			}

			var originalWidth = options.OutWidth;
			var originalHeight = options.OutHeight;
			options.InJustDecodeBounds = false;
			options.InSampleSize = GetSampleSize(originalWidth, originalHeight);
			cancellationToken.ThrowIfCancellationRequested();

			using var imageStream = new MemoryStream(imageBytes, writable: false);
			var bitmap = await BitmapFactory
				.DecodeStreamAsync(imageStream, null, options)
				.ConfigureAwait(false);

			if (bitmap is null)
			{
				Log.Warn(Tag, $"Unable to decode image data: {source}");
				return null;
			}

			if (cancellationToken.IsCancellationRequested)
			{
				bitmap.Recycle();
				bitmap.Dispose();
				cancellationToken.ThrowIfCancellationRequested();
			}

			var decodedPixels = (long)bitmap.Width * bitmap.Height;
			if (bitmap.Width > MaxImageDimension ||
				bitmap.Height > MaxImageDimension ||
				decodedPixels > MaxImagePixels)
			{
				Log.Warn(Tag, $"Decoded image exceeds platform limits ({bitmap.Width}x{bitmap.Height}): {source}");
				bitmap.Recycle();
				bitmap.Dispose();
				return null;
			}

			return new ImageData(bitmap, originalWidth, originalHeight);
		}

		static int GetSampleSize(int width, int height)
		{
			var sampleSize = 1;

			while (sampleSize < int.MaxValue / 2)
			{
				var sampledWidth = (width + (long)sampleSize - 1) / sampleSize;
				var sampledHeight = (height + (long)sampleSize - 1) / sampleSize;

				if (sampledWidth <= MaxImageDimension &&
					sampledHeight <= MaxImageDimension &&
					sampledWidth * sampledHeight <= MaxImagePixels)
				{
					break;
				}

				sampleSize *= 2;
			}

			return sampleSize;
		}

		BitmapDrawable CreateDrawable(string source, ImageData image)
		{
			var drawable = new BitmapDrawable(_resources, image.Bitmap);
			drawable.SetBounds(0, 0, image.Width, image.Height);
			_drawables[source] = drawable;
			return drawable;
		}

		ColorDrawable GetPlaceholder()
		{
			return _placeholder ??= new ColorDrawable(Color.Transparent);
		}

		static bool TryGetCachedImage(string source, out ImageData image)
		{
			lock (s_cacheLock)
			{
				if (s_cache.TryGetValue(source, out var node))
				{
					s_cacheLru.Remove(node);
					s_cacheLru.AddFirst(node);
					image = node.Value.Image;
					return true;
				}
			}

			image = null!;
			return false;
		}

		static void CacheImage(string source, ImageData image)
		{
			if (image.ByteCount <= 0 || image.ByteCount > MaxCachedImageBytes)
			{
				Log.Debug(Tag, $"Not caching image because its decoded size is {image.ByteCount} bytes: {source}");
				return;
			}

			lock (s_cacheLock)
			{
				if (s_cache.Remove(source, out var existing))
				{
					s_cacheLru.Remove(existing);
					s_cachedImageBytes -= existing.Value.Image.ByteCount;
				}

				var node = s_cacheLru.AddFirst(new CacheEntry(source, image));
				s_cache.Add(source, node);
				s_cachedImageBytes += image.ByteCount;

				while (s_cache.Count > MaxCacheEntries ||
					s_cachedImageBytes > MaxCachedImageBytes)
				{
					var evicted = s_cacheLru.Last!;
					s_cacheLru.RemoveLast();
					s_cache.Remove(evicted.Value.Source);
					s_cachedImageBytes -= evicted.Value.Image.ByteCount;

					// A TextView may still own a drawable backed by this bitmap. Releasing the
					// cache reference lets it collect naturally without invalidating that view.
				}
			}
		}

		static Task<ImageData?> ObserveDownload(
			Task<ImageData?> task,
			string source,
			Action<Exception>? onUnexpectedError)
		{
			return task.ContinueWith(
				completed =>
				{
					if (completed.IsFaulted)
					{
						ReportUnexpectedError(
							completed.Exception!.GetBaseException(),
							source,
							onUnexpectedError);
						return null;
					}

					return completed.IsCanceled ? null : completed.Result;
				},
				CancellationToken.None,
				TaskContinuationOptions.ExecuteSynchronously,
				TaskScheduler.Default);
		}

		static void ObserveCompletion(
			Task task,
			string source,
			Action<Exception>? onUnexpectedError)
		{
			_ = task.ContinueWith(
				completed =>
				{
					if (completed.IsFaulted)
					{
						ReportUnexpectedError(
							completed.Exception!.GetBaseException(),
							source,
							onUnexpectedError);
					}
				},
				CancellationToken.None,
				TaskContinuationOptions.ExecuteSynchronously,
				TaskScheduler.Default);
		}

		static void ReportUnexpectedError(
			Exception exception,
			string source,
			Action<Exception>? onUnexpectedError)
		{
			if (onUnexpectedError is not null)
				onUnexpectedError(exception);
			else
				Log.Error(Tag, $"Unexpected error loading image '{source}': {exception}");
		}

		internal static (int EntryCount, long ByteCount, int InFlightCount) GetCacheState()
		{
			lock (s_cacheLock)
				return (s_cache.Count, s_cachedImageBytes, s_inFlight.Count);
		}

		internal static void ClearCache()
		{
			lock (s_cacheLock)
			{
				s_cache.Clear();
				s_cacheLru.Clear();
				s_cachedImageBytes = 0;
			}
		}

		sealed class CacheEntry
		{
			public CacheEntry(string source, ImageData image)
			{
				Source = source;
				Image = image;
			}

			public string Source { get; }
			public ImageData Image { get; }
		}

		sealed class ImageData
		{
			public ImageData(Bitmap bitmap, int width, int height)
			{
				Bitmap = bitmap;
				Width = width;
				Height = height;
				ByteCount = bitmap.ByteCount;
			}

			public Bitmap Bitmap { get; }
			public int Width { get; }
			public int Height { get; }
			public long ByteCount { get; }
		}
	}
}
