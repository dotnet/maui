#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WImageSource = Microsoft.UI.Xaml.Media.ImageSource;

namespace Microsoft.Maui
{
	public partial class UriImageSourceService
	{
		public override Task<IImageSourceServiceResult<WImageSource>?> GetImageSourceAsync(IImageSource imageSource, float scale = 1, CancellationToken cancellationToken = default) =>
			GetImageSourceAsync((IUriImageSource)imageSource, scale, cancellationToken);

		public async Task<IImageSourceServiceResult<WImageSource>?> GetImageSourceAsync(IUriImageSource imageSource, float scale = 1, CancellationToken cancellationToken = default)
		{
			if (imageSource.IsEmpty)
				return null;

			if (!UriImageLoader.CanLoad(imageSource))
				throw new InvalidOperationException("Unable to load URI as a stream.");

			// Read on the calling thread: the image source may be a bindable object.
			var uri = imageSource.Uri;

			try
			{
				var cachingEnabled = imageSource.CachingEnabled;
				var cacheValidity = imageSource.CacheValidity;
				var fetch = UriImageLoader.GetCustomFetch(imageSource);
				var bytes = await UriImageLoader.RunLoadAsync(
					imageSource,
					token => Loader.LoadAsync(uri, cachingEnabled, cacheValidity, fetch, token),
					cancellationToken);

				// A newer load may have started meanwhile: do not decode an image that is not shown.
				cancellationToken.ThrowIfCancellationRequested();

				var image = new BitmapImage();

				try
				{
					using var stream = new MemoryStream(bytes, writable: false);
					using var ras = stream.AsRandomAccessStream();
					await image.SetSourceAsync(ras);
				}
				catch (Exception) when (!cancellationToken.IsCancellationRequested)
				{
					// The data could not be decoded: do not keep it in the cache.
					Loader.Invalidate(uri, bytes);
					throw;
				}

				var result = new ImageSourceServiceResult(image);

				return result;
			}
			catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
			{
				Logger?.LogWarning(ex, "Unable to load image URI '{Uri}'.", uri);
				throw;
			}
		}
	}
}