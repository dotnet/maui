#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WImageSource = Microsoft.UI.Xaml.Media.ImageSource;

namespace Microsoft.Maui
{
	public partial class StreamImageSourceService
	{
		public override Task<IImageSourceServiceResult<WImageSource>?> GetImageSourceAsync(IImageSource imageSource, float scale = 1, CancellationToken cancellationToken = default) =>
			GetImageSourceAsync((IStreamImageSource)imageSource, scale, cancellationToken);

		public async Task<IImageSourceServiceResult<WImageSource>?> GetImageSourceAsync(IStreamImageSource imageSource, float scale = 1, CancellationToken cancellationToken = default)
		{
			if (imageSource.IsEmpty)
				return null;

			try
			{
				using var stream = await imageSource.GetStreamAsync(cancellationToken);
				cancellationToken.ThrowIfCancellationRequested();

				if (stream == null)
					throw new InvalidOperationException("Unable to load image stream.");

				var seekableStream = await stream.EnsureSeekableAsync(cancellationToken);
				var image = new BitmapImage();
				try
				{
					using var ras = seekableStream.AsRandomAccessStream();
					await image.SetSourceAsync(ras);
				}
				finally
				{
					if (!ReferenceEquals(stream, seekableStream))
						seekableStream.Dispose();
				}

				var result = new ImageSourceServiceResult(image);

				return result;
			}
			catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
			{
				Logger?.LogWarning(ex, "Unable to load image stream.");
				throw;
			}
		}
	}
}