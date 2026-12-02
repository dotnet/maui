using System;
using System.IO;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Provider;
using AndroidX.Activity.Result;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Media;
using Microsoft.Maui.Storage;
using Xunit;
using Path = System.IO.Path;

namespace Microsoft.Maui.Essentials.DeviceTests.Shared
{
	[Category("MediaPicker")]
	[Collection(Microsoft.Maui.Essentials.DeviceTests.EssentialsStaticStateCollection.Name)]
	public class Android_MediaPicker_Tests
	{
		[Theory]
		[InlineData(30, true, false)]
		[InlineData(31, true, true)]
		[InlineData(32, true, true)]
		[InlineData(33, true, false)]
		[InlineData(34, true, false)]
		[InlineData(30, false, true)]
		[InlineData(31, false, true)]
		[InlineData(32, false, true)]
		[InlineData(33, false, true)]
		[InlineData(34, false, true)]
		public void VideoCapture_Selects_And_Grants_App_Output_When_Required(int sdkInt, bool useCameraOwnedOutput, bool expectsAppOutput)
		{
			var (path, outputUri) = WithCameraOwnedVideoOutput(
				useCameraOwnedOutput, () => MediaPickerImplementation.CreateVideoCaptureOutput(sdkInt));
			using var ownedUri = path is null ? null : outputUri;
			try
			{
				using var contract = new CaptureVideoResultContract();
				using var captureIntent = contract.CreateIntent(Application.Context, outputUri);

				Assert.Equal(MediaStore.ActionVideoCapture, captureIntent.Action);
				Assert.Equal(expectsAppOutput, captureIntent.HasExtra(MediaStore.ExtraOutput));
				if (!expectsAppOutput)
				{
					Assert.Null(path);
					Assert.Equal(Android.Net.Uri.Empty, outputUri);
					return;
				}

				Assert.EndsWith(FileExtensions.Mp4, path);
				Assert.Equal("content", outputUri.Scheme);
				Assert.Equal(Path.GetFileName(path), outputUri.LastPathSegment);
				Assert.True(captureIntent.Flags.HasFlag(ActivityFlags.GrantReadUriPermission));
				Assert.True(captureIntent.Flags.HasFlag(ActivityFlags.GrantWriteUriPermission));
			}
			finally
			{
				if (path is not null)
				{
					File.Delete(path);
					Directory.Delete(Path.GetDirectoryName(path));
				}
			}
		}

		internal static T WithCameraOwnedVideoOutput<T>(bool enabled, Func<T> action)
		{
			var switchName = MediaPickerImplementation.UseCameraOwnedVideoOutputSwitch;
			AppContext.TryGetSwitch(switchName, out var originalValue);
			try
			{
				AppContext.SetSwitch(switchName, enabled);
				return action();
			}
			finally
			{
				AppContext.SetSwitch(switchName, originalValue);
			}
		}

		[Fact]
		public void VideoCapture_Preserves_Camera_Result()
		{
			using var contract = new CaptureVideoResultContract();
			using var videoUri = Android.Net.Uri.Parse("content://media/external/video/media/42");
			using var resultIntent = new Intent().SetData(videoUri);
			using var result = Assert.IsType<ActivityResult>(contract.ParseResult((int)Result.Ok, resultIntent));
			Assert.Equal((int)Result.Ok, result.ResultCode);
			Assert.Equal(videoUri, result.Data.Data);
		}

		[Fact]
		public Task ProcessImage_Rotation_DoesNotModifySource_And_WritesSingleCacheFile()
			=> AssertProcessedToCacheWithoutTouchingSource(
				new MediaPickerOptions { RotateImage = true });

		[Fact]
		public Task ProcessImage_Compression_DoesNotModifySource_And_WritesSingleCacheFile()
			=> AssertProcessedToCacheWithoutTouchingSource(
				new MediaPickerOptions { CompressionQuality = 50 });

		[Fact]
		public Task ProcessImage_RotationAndCompression_DoesNotModifySource_And_WritesSingleCacheFile()
			=> AssertProcessedToCacheWithoutTouchingSource(
				new MediaPickerOptions { RotateImage = true, CompressionQuality = 50 });

		[Fact]
		public async Task ProcessImage_NoProcessingNeeded_ReturnsOriginalPath_Unchanged()
		{
			var baseName = "mp_noop_" + Guid.NewGuid().ToString("N");
			var sourcePath = CreateJpegOutsideCache(baseName + ".jpg");
			var originalBytes = File.ReadAllBytes(sourcePath);

			try
			{
				// No rotation, full quality, no resize -> there is nothing to process.
				var options = new MediaPickerOptions { RotateImage = false, CompressionQuality = 100 };

				var outputPath = await MediaPickerImplementation.ProcessImage(sourcePath, options);

				// The original path is returned as-is and the file is untouched.
				Assert.Equal(sourcePath, outputPath);
				Assert.True(File.Exists(sourcePath));
				Assert.Equal(originalBytes, File.ReadAllBytes(sourcePath));

				// No cache copy is created when there is nothing to do.
				Assert.Empty(FindCacheFiles(baseName));
			}
			finally
			{
				SafeDelete(sourcePath);
				DeleteCacheFiles(baseName);
			}
		}

		[Fact]
		public async Task ProcessImage_MauiOwnedCacheInput_IsReplaced_NotOrphaned()
		{
			var baseName = "mp_owned_" + Guid.NewGuid().ToString("N");

			// Create a MAUI-owned temporary cache file, exactly like a camera capture
			// (CapturePhotoAsync) or a content:// URI that EnsurePhysicalPath copied into cache.
			var ownedFile = FileSystemUtils.GetTemporaryFile(Application.Context.CacheDir, baseName + ".jpg");
			var inputPath = ownedFile.AbsolutePath;
			WriteJpeg(inputPath);

			string outputPath = null;
			try
			{
				var options = new MediaPickerOptions { CompressionQuality = 50 };

				outputPath = await MediaPickerImplementation.ProcessImage(inputPath, options);

				// A new terminal cache file is produced under the app cache dir.
				Assert.NotEqual(inputPath, outputPath);
				Assert.True(File.Exists(outputPath));
				Assert.StartsWith(FileSystem.CacheDirectory, outputPath, StringComparison.Ordinal);

				// The MAUI-owned input is deleted - not left orphaned alongside the output.
				Assert.False(File.Exists(inputPath));

				// Exactly one terminal cache file remains for this image (the output).
				var cacheCopies = FindCacheFiles(baseName);
				Assert.Single(cacheCopies);
				Assert.Equal(Path.GetFullPath(outputPath), Path.GetFullPath(cacheCopies[0]));

				// The original base filename is preserved (#33258).
				Assert.Equal(baseName, Path.GetFileNameWithoutExtension(outputPath));
			}
			finally
			{
				SafeDelete(inputPath);
				SafeDelete(outputPath);
				DeleteCacheFiles(baseName);
			}
		}

		static async Task AssertProcessedToCacheWithoutTouchingSource(MediaPickerOptions options)
		{
			var baseName = "mp_src_" + Guid.NewGuid().ToString("N");
			var sourcePath = CreateJpegOutsideCache(baseName + ".jpg");
			var originalBytes = File.ReadAllBytes(sourcePath);

			try
			{
				var outputPath = await MediaPickerImplementation.ProcessImage(sourcePath, options);

				// The picked source is left untouched - no in-place overwrite, no data loss.
				Assert.True(File.Exists(sourcePath));
				Assert.Equal(originalBytes, File.ReadAllBytes(sourcePath));

				// The processed image is a brand new file under the app cache dir.
				Assert.NotEqual(sourcePath, outputPath);
				Assert.True(File.Exists(outputPath));
				Assert.StartsWith(FileSystem.CacheDirectory, outputPath, StringComparison.Ordinal);

				// The original base filename is preserved (#33258); only the extension may change.
				Assert.Equal(baseName, Path.GetFileNameWithoutExtension(outputPath));

				// Exactly one terminal cache file is written - no orphaned intermediate,
				// even when both rotation and compression are applied.
				var cacheCopies = FindCacheFiles(baseName);
				Assert.Single(cacheCopies);
				Assert.Equal(Path.GetFullPath(outputPath), Path.GetFullPath(cacheCopies[0]));
			}
			finally
			{
				SafeDelete(sourcePath);
				DeleteCacheFiles(baseName);
			}
		}

		static string CreateJpegOutsideCache(string fileName)
		{
			// AppDataDirectory (/data/user/0/<pkg>/files) is separate from the cache dir and
			// stands in for a picked file that MAUI does not own.
			var dir = Path.Combine(FileSystem.AppDataDirectory, "mediapicker-source-tests");
			Directory.CreateDirectory(dir);

			var filePath = Path.Combine(dir, fileName);
			WriteJpeg(filePath);
			return filePath;
		}

		static void WriteJpeg(string filePath)
		{
			using var bitmap = Bitmap.CreateBitmap(64, 64, Bitmap.Config.Argb8888);
			using var stream = File.Create(filePath);
			bitmap.Compress(Bitmap.CompressFormat.Jpeg, 100, stream);
		}

		static string[] FindCacheFiles(string baseName)
		{
			var mauiCacheDirectory = Path.Combine(FileSystem.CacheDirectory, FileSystemUtils.EssentialsFolderHash);
			if (!Directory.Exists(mauiCacheDirectory))
				return Array.Empty<string>();

			return Directory.GetFiles(mauiCacheDirectory, baseName + ".*", SearchOption.AllDirectories);
		}

		static void DeleteCacheFiles(string baseName)
		{
			foreach (var file in FindCacheFiles(baseName))
				SafeDelete(file);
		}

		static void SafeDelete(string path)
		{
			try
			{
				if (!string.IsNullOrEmpty(path) && File.Exists(path))
					File.Delete(path);
			}
			catch
			{
				// best-effort cleanup
			}
		}
	}
}
