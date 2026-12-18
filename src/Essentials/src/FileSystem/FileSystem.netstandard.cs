using System.IO;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;

namespace Microsoft.Maui.Storage
{
	partial class FileSystemImplementation : IFileSystem
	{
		string PlatformCacheDirectory
			=> throw ExceptionUtils.NotSupportedOrImplementedException;

		string PlatformAppDataDirectory
			=> throw ExceptionUtils.NotSupportedOrImplementedException;

		Task<Stream> PlatformOpenAppPackageFileAsync(string filename)
			=> throw ExceptionUtils.NotSupportedOrImplementedException;

		Task<bool> PlatformAppPackageFileExistsAsync(string filename)
			=> throw ExceptionUtils.NotSupportedOrImplementedException;
	}

	public partial class FileBase
	{
		internal void Init(FileBase file) =>
			throw ExceptionUtils.NotSupportedOrImplementedException;

#if NETSTANDARD
		static string PlatformGetContentType(string extension) =>
			throw ExceptionUtils.NotSupportedOrImplementedException;

		internal virtual Task<Stream> PlatformOpenReadAsync()
			=> throw ExceptionUtils.NotSupportedOrImplementedException;

		void PlatformInit(FileBase file)
			=> throw ExceptionUtils.NotSupportedOrImplementedException;
#else
		static string PlatformGetContentType(string extension) =>
			extension.ToLowerInvariant() switch
			{
				FileExtensions.Jpg or FileExtensions.Jpeg => FileMimeTypes.ImageJpg,
				FileExtensions.Png => FileMimeTypes.ImagePng,
				FileExtensions.Gif => "image/gif",
				FileExtensions.Bmp => "image/bmp",
				".webp" => "image/webp",
				FileExtensions.Mp4 => "video/mp4",
				FileExtensions.Mov => "video/quicktime",
				FileExtensions.Pdf => FileMimeTypes.Pdf,
				".txt" => FileMimeTypes.TextPlain,
				".mp3" => "audio/mpeg",
				".wav" => "audio/wav",
				".json" => "application/json",
				".zip" => "application/zip",
				_ => DefaultContentType,
			};

		internal virtual Task<Stream> PlatformOpenReadAsync()
			=> Task.FromResult<Stream>(File.OpenRead(FullPath));

		// The shared constructor copies the metadata, and there is no native file state to copy.
		void PlatformInit(FileBase file)
		{
		}
#endif
	}
}
