#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Android.Content;
using Android.Graphics.Drawables;
using Android.Runtime;
using Android.Widget;
using Microsoft.Extensions.Logging;

namespace Microsoft.Maui
{
	public partial class StreamImageSourceService : IViewSizedImageSourceService
	{
		public override async Task<IImageSourceServiceResult?> LoadDrawableAsync(IImageSource imageSource, ImageView imageView, CancellationToken cancellationToken = default)
		{
			var streamImageSource = (IStreamImageSource)imageSource;

			if (!streamImageSource.IsEmpty)
			{
				try
				{
					byte[]? bytes = null;
					using (var stream = await streamImageSource.GetStreamAsync(cancellationToken))
					{
						if (stream is not null)
						{
							bytes = await Task.Run(() => GetStreamBytesAsync(stream, cancellationToken), cancellationToken);
						}
					}

					cancellationToken.ThrowIfCancellationRequested();

					var callback = new ImageLoaderCallback();

					PlatformInterop.LoadImageFromBytes(imageView, bytes, callback);

					return await callback.Result;
				}
				catch (Exception ex)
				{
					Logger?.LogWarning(ex, "Unable to load image stream.");
					throw;
				}
			}

			return null;
		}

		public override Task<IImageSourceServiceResult<Drawable>?> GetDrawableAsync(IImageSource imageSource, Context context, CancellationToken cancellationToken = default) =>
			GetDrawableAsync((IStreamImageSource)imageSource, context, sized: false, 0, 0, cancellationToken);

		Task<IImageSourceServiceResult<Drawable>?> IViewSizedImageSourceService.GetDrawableAsync(IImageSource imageSource, Context context, int width, int height, CancellationToken cancellationToken) =>
			// A derived service may load images differently: use its implementation (at the image's own size).
			GetType() == typeof(StreamImageSourceService)
				? GetDrawableAsync((IStreamImageSource)imageSource, context, sized: true, width, height, cancellationToken)
				: GetDrawableAsync(imageSource, context, cancellationToken);

		// Streams loaded into the view are decoded at their own size.
		bool IViewSizedImageSourceService.LoadsIntoViewAtViewSize => false;

		async Task<IImageSourceServiceResult<Drawable>?> GetDrawableAsync(IStreamImageSource streamImageSource, Context context, bool sized, int width, int height, CancellationToken cancellationToken)
		{
			if (!streamImageSource.IsEmpty)
			{
				try
				{
					byte[]? bytes = null;
					using (var stream = await streamImageSource.GetStreamAsync(cancellationToken).ConfigureAwait(false))
					{
						if (stream is not null)
						{
							bytes = await Task.Run(() => GetStreamBytesAsync(stream, cancellationToken), cancellationToken).ConfigureAwait(false);
						}
					}

					cancellationToken.ThrowIfCancellationRequested();

					var drawableCallback = new ImageLoaderResultCallback();

					if (sized && bytes is not null)
						PlatformInterop.LoadImageFromBytes(context, bytes, width, height, drawableCallback);
					else
						PlatformInterop.LoadImageFromBytes(context, bytes, drawableCallback);

					return await drawableCallback.Result.ConfigureAwait(false);
				}
				catch (Exception ex)
				{
					Logger?.LogWarning(ex, "Unable to load image stream.");
					throw;
				}
			}

			return null;
		}

		static async Task<byte[]> GetStreamBytesAsync(Stream stream, CancellationToken cancellationToken)
		{
			if (stream.CanSeek)
			{
				var remainingLength = stream.Length - stream.Position;
				if (remainingLength < 0 || remainingLength > int.MaxValue)
				{
					throw new IOException("The image stream is too large to buffer.");
				}

				var bytes = new byte[(int)remainingLength];
				var offset = 0;

				while (offset < bytes.Length)
				{
					var count = await stream.ReadAsync(bytes.AsMemory(offset), cancellationToken).ConfigureAwait(false);
					if (count == 0)
					{
						Array.Resize(ref bytes, offset);
						break;
					}

					offset += count;
				}

				return bytes;
			}

			using var memoryStream = new MemoryStream();
			await stream.CopyToAsync(memoryStream, cancellationToken).ConfigureAwait(false);
			return memoryStream.ToArray();
		}
	}
}