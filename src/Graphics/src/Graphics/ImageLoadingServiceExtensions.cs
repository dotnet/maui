using System.IO;

namespace Microsoft.Maui.Graphics
{
	/// <summary>
	/// Provides extension methods for the <see cref="IImageLoadingService"/> interface.
	/// </summary>
	public static class ImageLoadingServiceExtensions
	{
		/// <summary>
		/// Creates an image from a byte array, using the image header to determine the format.
		/// </summary>
		/// <param name="target">The image loading service.</param>
		/// <param name="bytes">The byte array containing the image data.</param>
		/// <returns>An <see cref="IImage"/> created from the byte array.</returns>
		/// <exception cref="System.ArgumentNullException">Thrown when <paramref name="bytes"/> is null.</exception>
		/// <exception cref="System.ArgumentException">Thrown when the image data is invalid or cannot be decoded.</exception>
		public static IImage FromBytes(this IImageLoadingService target, byte[] bytes)
		{
			using (var stream = new MemoryStream(bytes))
			{
				var format = bytes switch
				{
					[0xFF, 0xD8, 0xFF, ..] => ImageFormat.Jpeg,
					[0x47, 0x49, 0x46, 0x38, 0x37 or 0x39, 0x61, ..] => ImageFormat.Gif,
					[0x49, 0x49, 0x2A, 0x00, ..] or [0x4D, 0x4D, 0x00, 0x2A, ..] => ImageFormat.Tiff,
					[0x42, 0x4D, ..] => ImageFormat.Bmp,
					_ => ImageFormat.Png
				};

				return target.FromStream(stream, format);
			}
		}
	}
}
