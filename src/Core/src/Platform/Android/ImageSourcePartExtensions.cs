using System;
using System.Threading;
using System.Threading.Tasks;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;

namespace Microsoft.Maui.Platform
{
	internal static class ImageSourcePartExtensions
	{
		public static async Task<IImageSourceServiceResult?> UpdateSourceAsync(
			this IImageSourcePart image,
			View destinationContext,
			IImageSourceServiceProvider services,
			Action<Drawable?> setImage,
			CancellationToken cancellationToken = default,
			ImageSourceServiceResultManager? sourceManager = null)
		{
			if (!OwnsLoadingState(sourceManager, cancellationToken))
				return null;

			image.UpdateIsLoading(false);

			var context = destinationContext.Context;
			if (context == null)
				return null;

			var destinationImageView = destinationContext as ImageView;

			if (destinationImageView is null && setImage is null)
				return null;

			var imageSource = image.Source;
			if (imageSource == null || !OwnsLoadingState(sourceManager, cancellationToken))
				return null;

			var events = image as IImageSourcePartEvents;

			events?.LoadingStarted();
			if (!OwnsLoadingState(sourceManager, cancellationToken))
				return null;

			image.UpdateIsLoading(true);

			try
			{
				var service = services.GetRequiredImageSourceService(imageSource);

				var applied = !cancellationToken.IsCancellationRequested && destinationContext.IsAlive() && imageSource == image.Source;

				IImageSourceServiceResult? result = null;

				if (applied)
				{
					if (destinationImageView is not null)
					{
						// An empty source can still produce a drawable through a registered service.
						if (imageSource.IsEmpty)
							PlatformGlide.ClearImageView(destinationImageView);

						result = await service.LoadDrawableAsync(imageSource, destinationImageView, cancellationToken);
					}
					else
					{
						result = await service.GetDrawableAsync(imageSource, context, cancellationToken);
						applied = !cancellationToken.IsCancellationRequested && destinationContext.IsAlive() && imageSource == image.Source;
						if (!applied)
						{
							result?.Dispose();
							result = null;
						}
						else if (setImage is not null && result is IImageSourceServiceResult<Drawable> drawableResult)
							setImage.Invoke(drawableResult.Value);
					}

					if (result is null)
					{
						applied = !cancellationToken.IsCancellationRequested && destinationContext.IsAlive() && imageSource == image.Source;

						if (applied)
						{
							if (!imageSource.IsEmpty)
							{
								throw new InvalidOperationException("Glide failed to load image");
							}

							// Empty sources return null without starting an image load.
							setImage?.Invoke(null);
						}
					}
				}

				if (OwnsLoadingState(sourceManager, cancellationToken))
					events?.LoadingCompleted(applied);
				return result;
			}
			catch (Exception ex) when (ex is OperationCanceledException || cancellationToken.IsCancellationRequested ||
				imageSource != image.Source || !destinationContext.IsAlive())
			{
				// Ignore late failures from a request that can no longer update this destination.
				if (OwnsLoadingState(sourceManager, cancellationToken))
					events?.LoadingCompleted(false);
			}
			catch (Exception ex)
			{
				setImage?.Invoke(null);
				events?.LoadingFailed(ex);
			}
			finally
			{
				if (imageSource == image.Source && OwnsLoadingState(sourceManager, cancellationToken))
				{
					image.UpdateIsLoading(false);
				}
			}

			return null;
		}

		static bool OwnsLoadingState(ImageSourceServiceResultManager? sourceManager, CancellationToken token) =>
			sourceManager is null || (!token.IsCancellationRequested && sourceManager.Token == token);
	}
}
