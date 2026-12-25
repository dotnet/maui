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
			CancellationToken cancellationToken = default)
		{
			image.UpdateIsLoading(false);

			var context = destinationContext.Context;
			if (context == null)
				return null;

			var destinationImageView = destinationContext as ImageView;

			if (destinationImageView is null && setImage is null)
				return null;

			var imageSource = image.Source;
			if (imageSource == null)
				return null;

			var events = image as IImageSourcePartEvents;

			events?.LoadingStarted();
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
						// The drawable service can finish after the handler cancels the load.
						applied = !cancellationToken.IsCancellationRequested;
						if (!applied)
						{
							result?.Dispose();
							result = null;
						}
						else if (setImage is not null && result is IImageSourceServiceResult<Drawable> drawableResult)
						{
							setImage.Invoke(drawableResult.Value);
						}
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

				events?.LoadingCompleted(applied);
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
