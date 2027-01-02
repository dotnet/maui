#nullable disable
using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	/// <summary>An <see cref="ImageSource"/> that loads an image from a URI, with caching support.</summary>
	/// <remarks>
	/// Images are downloaded with a shared <see cref="System.Net.Http.HttpClient"/> and cached in memory and on disk for <see cref="CacheValidity"/>.
	/// Expired images are revalidated with the server and are still shown when the server cannot be reached.
	/// Configure downloading and caching with <c>MauiAppBuilder.ConfigureImageLoading</c>, and clear the cache with <see cref="IImageCache"/>.
	/// Without an app-configured loader, the <c>Microsoft.Maui.Controls.UriImageSource.UseStreamingCache</c>
	/// AppContext switch opts stream consumers into a separate disk cache. Requests that bypass this cache can
	/// return a non-seekable stream before all image bytes arrive.
	/// </remarks>
	public sealed partial class UriImageSource : ImageSource, IStreamImageSource, ILoaderUriImageSource
	{
		internal const int DefaultMaxResponseContentBufferSize = UriImageLoader.DefaultMaxDownloadSize;
		internal const string MaxResponseContentBufferSizeAppContextKey = UriImageLoader.MaxDownloadSizeAppContextKey;
		internal const string UseStreamingCacheSwitch = "Microsoft.Maui.Controls.UriImageSource.UseStreamingCache";

		/// <summary>Bindable property for <see cref="Uri"/>.</summary>
		[BindableProperty<Uri>]
		public static readonly BindableProperty UriProperty = BindableProperty<Uri>.CreateCompatible(
			nameof(Uri), typeof(UriImageSource), default(Uri),
			propertyChanged: (bindable, oldvalue, newvalue) => ((UriImageSource)bindable).OnUriChanged(),
			validateValue: (bindable, value) => value == null || value.IsAbsoluteUri);

		/// <summary>Bindable property for <see cref="CacheValidity"/>.</summary>
		[BindableProperty<TimeSpan>]
		public static readonly BindableProperty CacheValidityProperty = BindableProperty<TimeSpan>.CreateCompatible(
			nameof(CacheValidity), typeof(UriImageSource), TimeSpan.FromDays(1));

		/// <summary>Bindable property for <see cref="CachingEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty CachingEnabledProperty = BindableProperty<bool>.CreateCompatible(
			nameof(CachingEnabled), typeof(UriImageSource), true);

		/// <summary>Gets a value indicating whether this image source is empty.</summary>
		public override bool IsEmpty => Uri == null;

		/// <summary>Gets or sets how long the cached image remains valid. This is a bindable property.</summary>
		public TimeSpan CacheValidity
		{
			get => GetValue((BindableProperty<TimeSpan>)CacheValidityProperty);
			set => SetValue((BindableProperty<TimeSpan>)CacheValidityProperty, value);
		}

		/// <summary>Gets or sets whether caching is enabled. This is a bindable property.</summary>
		public bool CachingEnabled
		{
			get => GetValue((BindableProperty<bool>)CachingEnabledProperty);
			set => SetValue((BindableProperty<bool>)CachingEnabledProperty, value);
		}

		/// <summary>Gets or sets the URI of the image to load. This is a bindable property.</summary>
		[System.ComponentModel.TypeConverter(typeof(UriTypeConverter))]
		public Uri Uri
		{
			get => GetValue((BindableProperty<Uri>)UriProperty);
			set => SetValue((BindableProperty<Uri>)UriProperty, value);
		}

		async Task<Stream> IStreamImageSource.GetStreamAsync(CancellationToken userToken)
		{
			if (IsEmpty)
				return null;

			var load = await OnLoadingStarted();
			using var registration = userToken.Register(load.Cancel);
			Stream stream;
			bool cancelled = false;

			try
			{
				stream = await GetStreamAsync(Uri, load.Token, userToken);
			}
			catch (OperationCanceledException)
			{
				cancelled = true;
				throw;
			}
			catch (Exception ex)
			{
				MauiLogger<UriImageSource>.Log(LogLevel.Warning, ex, $"Error getting stream for {Uri}");
				throw;
			}
			finally
			{
				await OnLoadingCompleted(load, cancelled);
			}

			return stream;
		}

		/// <summary>Returns a string representation of this <see cref="UriImageSource"/>.</summary>
		public override string ToString()
		{
			return $"Uri: {Uri}";
		}

		async Task<Stream> GetStreamAsync(
			Uri uri,
			CancellationToken cancellationToken,
			CancellationToken responseCancellationToken)
		{
			cancellationToken.ThrowIfCancellationRequested();

			var loader = IPlatformApplication.Current?.Services?.GetService<UriImageLoader>();
			if (loader is not null ||
				!AppContext.TryGetSwitch(UseStreamingCacheSwitch, out var useStreamingCache) || !useStreamingCache)
			{
				try
				{
					var data = await (loader ?? UriImageLoader.Shared)
						.LoadAsync(uri, CachingEnabled, CacheValidity, cancellationToken).ConfigureAwait(false);
					return new MemoryStream(data, writable: false);
				}
				catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
				{
					MauiLogger<UriImageSource>.Log(LogLevel.Warning, ex, $"Error getting stream for {uri}");
					return null;
				}
			}

			Task<Stream> DownloadAsync(CancellationToken token) =>
				StreamWrapper.GetStreamAsync(uri, token, StreamingHttpClient.Instance, responseCancellationToken);

			try
			{
				return CachingEnabled
					? await UriImageSourceCache.GetStreamAsync(
						uri,
						CacheValidity,
						DownloadAsync,
						ex => MauiLogger<UriImageSource>.Log(LogLevel.Warning, ex, $"Unable to cache image URI '{uri}'."),
						cancellationToken).ConfigureAwait(false)
					: await DownloadAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
			{
				MauiLogger<UriImageSource>.Log(LogLevel.Warning, ex, $"Error getting stream for {uri}");
				return null;
			}
		}

		static class StreamingHttpClient
		{
			// A shared connection pool must not share cookies between image sources.
			internal static readonly HttpClient Instance = new(new HttpClientHandler { UseCookies = false })
			{
				Timeout = ImageLoadingOptions.DefaultRequestTimeout,
			};
		}

		// The loads of this image source that are in progress, which Cancel cancels.
		readonly object _loadsLock = new();
		PendingLoads _pendingLoads;

		sealed class PendingLoads
		{
			public readonly CancellationTokenSource Cancellation = new();
			public int Count;
		}

		async Task<T> ILoaderUriImageSource.RunLoadAsync<T>(Func<CancellationToken, Task<T>> load, CancellationToken cancellationToken)
		{
			PendingLoads pending;
			lock (_loadsLock)
			{
				pending = _pendingLoads ??= new PendingLoads();
				pending.Count++;
			}

			T result = default;
			System.Runtime.ExceptionServices.ExceptionDispatchInfo failure = null;
			var cancelled = false;
			try
			{
				using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, pending.Cancellation.Token);
				// Resumes on the caller's context, like awaiting the load directly.
				result = await load(linked.Token);
			}
			catch (Exception ex)
			{
				failure = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex);
			}
			finally
			{
				lock (_loadsLock)
				{
					// Decided together with leaving the pending loads, so that Cancel() returns true only for loads it stopped
					// (including one that finished, but whose result was not used yet).
					cancelled = pending.Cancellation.IsCancellationRequested;

					if (--pending.Count == 0)
					{
						if (_pendingLoads == pending)
							_pendingLoads = null;
						pending.Cancellation.Dispose();
					}
				}
			}

			// A load that Cancel() stopped is cancelled, even if it finished or failed meanwhile.
			if (cancelled)
				throw new OperationCanceledException();
			failure?.Throw();
			cancellationToken.ThrowIfCancellationRequested();
			return result;
		}

		/// <summary>Cancels the loads of this image source that are in progress, if any.</summary>
		/// <returns>A task that returns <see langword="true"/> if a load was cancelled.</returns>
		/// <remarks>Other image sources that load the same URI are not affected.</remarks>
		public override Task<bool> Cancel()
		{
			PendingLoads pending;
			lock (_loadsLock)
			{
				pending = _pendingLoads;
				_pendingLoads = null;

				// Cancelled while holding the lock, so that the last of these loads cannot dispose it meanwhile.
				pending?.Cancellation.Cancel();
			}

			if (pending is null)
				return base.Cancel();

			base.Cancel();
			return Task.FromResult(true);
		}

		internal static int GetMaxResponseContentBufferSize() =>
			UriImageLoader.GetDefaultMaxDownloadSize();

		void OnUriChanged()
		{
			CancelLoading();

			OnSourceChanged();
		}
	}
}
