using System;
using System.Threading;
using System.Threading.Tasks;
using UIKit;

namespace Microsoft.Maui.Platform
{
	internal interface IStockFileImageSourcePart
	{
		bool CanLoadWithoutNotifications { get; }
	}

	internal static class ImageSourcePartExtensions
	{
		[ThreadStatic]
		static int s_sourceLoadVersion;

		internal static int SourceLoadVersion => s_sourceLoadVersion;

		public static async Task<IImageSourceServiceResult<UIImage>?> UpdateSourceAsync(
			this IImageSourcePart image,
			UIView destinationContext,
			IImageSourceServiceProvider services,
			Action<UIImage?> setImage,
			float imageScale = 1.0f,
			CancellationToken cancellationToken = default,
			bool isStockImageButton = false)
		{
			bool useContentHierarchy = RuntimeFeature.IsAccessibilityContentHierarchyEnabled;
			// Only skip the mutation guard for a stock file load with no loading observers
			// and no service activation. Either can run app code during layout conversion.
			var stockService = useContentHierarchy
				&& (isStockImageButton || destinationContext is MauiImageView { IsStockImageWithoutWindowActions: true })
				&& image is IStockFileImageSourcePart { CanLoadWithoutNotifications: true }
				&& image.Source is IFileImageSource file
				&& services is Hosting.ImageSourceServiceProvider provider
					? provider.GetCachedStockFileService(file.GetType()) : null;
			if (useContentHierarchy && stockService is null)
				s_sourceLoadVersion++;
			image.UpdateIsLoading(false);

			var imageSource = image.Source;
			if (imageSource == null)
				return null;

			var events = image as IImageSourcePartEvents;

			events?.LoadingStarted();
			image.UpdateIsLoading(true);

			bool loaded = false;
			try
			{
				var service = stockService ?? services.GetRequiredImageSourceService(imageSource);

				var result = await service.GetImageAsync(imageSource, imageScale, cancellationToken);
				var uiImage = result?.Value;

				var applied = !cancellationToken.IsCancellationRequested && imageSource == image.Source;

				// only set the image if we are still on the same one
				if (applied)
				{
					setImage.Invoke(uiImage);
					if (destinationContext is UIImageView imageView)
						imageView.UpdateIsAnimationPlaying(image);
				}

				events?.LoadingCompleted(applied);

				loaded = result is not null;
				return result;
			}
			catch (OperationCanceledException)
			{
				// no-op
				events?.LoadingCompleted(false);
			}
			catch (Exception) when (cancellationToken.IsCancellationRequested)
			{
				// The load was cancelled (for example, the handler was disconnected), but the
				// image source service reported it as a failure; treat it as a cancellation
				events?.LoadingCompleted(false);
			}
			catch (Exception ex)
			{
				setImage?.Invoke(null);
				events?.LoadingFailed(ex);
			}
			finally
			{
				// A failed file lookup can invoke application logging providers.
				if (stockService is not null && !loaded)
					s_sourceLoadVersion++;

				// only mark as finished if we are still working on the same image
				if (imageSource == image.Source)
				{
					image.UpdateIsLoading(false);
				}
			}

			return null;
		}
	}
}