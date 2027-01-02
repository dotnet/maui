#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Windows.ApplicationModel.Resources;
using Windows.Storage;
using WImageSource = Microsoft.UI.Xaml.Media.ImageSource;

namespace Microsoft.Maui
{
	public partial class FileImageSourceService
	{
		public override Task<IImageSourceServiceResult<WImageSource>?> GetImageSourceAsync(IImageSource imageSource, float scale = 1, CancellationToken cancellationToken = default) =>
			GetImageSourceAsync((IFileImageSource)imageSource, scale, cancellationToken);

		public async Task<IImageSourceServiceResult<WImageSource>?> GetImageSourceAsync(IFileImageSource imageSource, float scale = 1, CancellationToken cancellationToken = default)
		{
			if (imageSource.IsEmpty)
				return null;

			var filename = imageSource.File;

			try
			{
				var image = await GetLocal(filename) ?? new BitmapImage(GetAppPackageUri(filename));

				if (image == null)
					throw new InvalidOperationException("Unable to load image file.");

				var result = new ImageSourceServiceResult(image);

				return result;
			}
			catch (Exception ex)
			{
				Logger?.LogWarning(ex, "Unable to load image file '{File}'.", filename);
				throw;
			}
		}

		internal static Uri GetAppPackageUri(string filename)
		{
			// Handle LogicalName with path separators (e.g., "challenges/groceries.png")
			// Extract just the filename since Windows app package has flattened resources
			var resourceName = Path.GetFileName(filename);
			return new Uri("ms-appx:///" + resourceName);
		}

		internal static Uri GetAppPackageUriForOverflow(string filename, Uri originalUri)
		{
			if (Path.GetFileName(filename.AsSpan()).Length == filename.Length)
				return originalUri;

			// Raw MauiAssets can retain their directories, unlike resizetized MauiImages.
			var appPath = AppInfoUtils.PlatformGetFullAppPackageFilePath;
			var assetPath = originalUri.GetComponents(UriComponents.Path, UriFormat.SafeUnescaped);
			var packageRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(appPath)) + Path.DirectorySeparatorChar;
			var fullAssetPath = Path.GetFullPath(Path.Combine(packageRoot, assetPath));

			// Uri normalization can turn a relative name such as "./C:/image.png" into a rooted path.
			if (!fullAssetPath.StartsWith(packageRoot, StringComparison.OrdinalIgnoreCase))
				return GetAppPackageUri(filename);

			if (File.Exists(fullAssetPath))
				return originalUri;

			var priPath = Path.Combine(appPath, "resources.pri");
			if (File.Exists(priPath) &&
				new ResourceManager(priPath).MainResourceMap.TryGetValue("Files/" + assetPath) is not null)
				return originalUri;

			return GetAppPackageUri(filename);
		}

		static async Task<BitmapImage?> GetLocal(string filename)
		{
			if (Path.IsPathRooted(filename))
			{
				try
				{
					var file = await StorageFile.GetFileFromPathAsync(filename);
					using var stream = await file.OpenReadAsync();

					var image = new BitmapImage();

					await image.SetSourceAsync(stream);

					return image;
				}
				catch
				{
				}
			}

			return null;
		}
	}
}