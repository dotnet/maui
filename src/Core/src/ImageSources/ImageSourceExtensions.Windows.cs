using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Microsoft.Maui
{
	public static partial class ImageSourceExtensions
	{
		internal static async Task<BitmapImage> DecodeBitmapImageAsync(Stream stream, CancellationToken cancellationToken)
		{
			var image = new BitmapImage();
			using var randomAccessStream = stream.AsRandomAccessStream();
			try
			{
				await image.SetSourceAsync(randomAccessStream);
			}
			catch (Exception ex) when (cancellationToken.IsCancellationRequested &&
				ex is COMException or IOException or ArgumentException or InvalidOperationException)
			{
				throw new OperationCanceledException(null, ex, cancellationToken);
			}

			return image;
		}
	}
}
