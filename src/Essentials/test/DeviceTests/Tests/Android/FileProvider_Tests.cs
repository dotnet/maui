using System;
using System.IO;
using System.Linq;
using Microsoft.Maui.Storage;
using Xunit;
using AndroidEnvironment = Android.OS.Environment;

namespace Microsoft.Maui.Essentials.DeviceTests.Shared
{
	using Platform = Microsoft.Maui.ApplicationModel.Platform;

	[Category("Android FileProvider")]
	[Collection(EssentialsStaticStateCollection.Name)]
	public class Android_FileProvider_Tests
	{
		[Fact]
		[Trait(Traits.InteractionType, Traits.InteractionTypes.Human)]
		public void Share_Simple_Text_File_Test()
		{
			// Save a local cache data directory file
			var file = CreateFile(FileSystem.AppDataDirectory, "share-test.txt");

			// Make sure it is where we expect it to be
			Assert.False(FileProvider.IsFileInPublicLocation(file));

			// Actually get a safe shareable file uri
			var shareableUri = FileSystemUtils.GetShareableFileUri(new ReadOnlyFile(file));

			// Launch an intent to let tye user pick where to open this content
			var intent = new global::Android.Content.Intent(global::Android.Content.Intent.ActionSend);
			intent.SetType("text/plain");
			intent.PutExtra(global::Android.Content.Intent.ExtraStream, shareableUri);
			intent.PutExtra(global::Android.Content.Intent.ExtraTitle, "Title Here");
			intent.SetFlags(global::Android.Content.ActivityFlags.GrantReadUriPermission);

			var intentChooser = global::Android.Content.Intent.CreateChooser(intent, "Pick something");

			Platform.CurrentActivity.StartActivity(intentChooser);
		}

		[Theory]
		[InlineData(FileProviderLocation.Internal)]
		[InlineData(FileProviderLocation.PreferExternal)]
		[InlineData(FileProviderLocation.External)]
		[Trait(Traits.FileProvider, Traits.FeatureSupport.Supported)]
		public void Get_Shareable_Uri_Always_Uses_Internal_Cache(FileProviderLocation location)
		{
			// Save a local cache data directory file
			var file = CreateFile(FileSystem.AppDataDirectory);

			// Make sure it is where we expect it to be
			Assert.False(FileProvider.IsFileInPublicLocation(file));

			// Actually get a safe shareable file uri
			var shareableUri = GetShareableUri(file, location);

			// Make sure the uri is what we expected
			Assert.NotNull(shareableUri);
			Assert.Equal("content", shareableUri.Scheme);
			Assert.Equal("com.microsoft.maui.essentials.devicetests.fileProvider", shareableUri.Authority);
			Assert.Equal(4, shareableUri.PathSegments.Count);
			Assert.Equal("internal_cache", shareableUri.PathSegments[0]);
			Assert.Equal("2203693cc04e0be7f4f024d5f9499e13", shareableUri.PathSegments[1]);
			Assert.True(Guid.TryParseExact(shareableUri.PathSegments[2], "N", out var guid));
			Assert.Equal(Path.GetFileName(file), shareableUri.PathSegments[3]);

			// Make sure the underlying file exists
			var realPath = Path.Combine(shareableUri.PathSegments.ToArray())
				.Replace("internal_cache", Platform.AppContext.CacheDir.AbsolutePath, StringComparison.Ordinal);
			Assert.True(File.Exists(realPath));
		}

		[Fact]
		[Trait(Traits.FileProvider, Traits.FeatureSupport.Supported)]
		public void Default_Location_Copies_Private_File_To_Internal_Cache()
		{
			Assert.Equal(FileProviderLocation.Internal, FileProvider.TemporaryLocation);

			var file = CreateFile(FileSystem.AppDataDirectory);
			Assert.False(FileProvider.IsFileInPublicLocation(file));

			var shareableUri = FileSystemUtils.GetShareableFileUri(new ReadOnlyFile(file));

			Assert.Equal("content", shareableUri.Scheme);
			Assert.Equal("internal_cache", shareableUri.PathSegments[0]);

			var realPath = Path.Combine(shareableUri.PathSegments.ToArray())
				.Replace("internal_cache", Platform.AppContext.CacheDir.AbsolutePath, StringComparison.Ordinal);
			Assert.True(File.Exists(realPath));
		}

		[Theory]
		[InlineData(null)]
		[InlineData(FileProviderLocation.Internal)]
		[InlineData(FileProviderLocation.External)]
		[InlineData(FileProviderLocation.PreferExternal)]
		[Trait(Traits.FileProvider, Traits.FeatureSupport.Supported)]
		public void EnsurePhysicalPath_Always_Caches_Content_In_Internal_Cache(FileProviderLocation? location)
		{
			var previousLocation = FileProvider.TemporaryLocation;

			try
			{
				if (location is { } configuredLocation)
					FileProvider.TemporaryLocation = configuredLocation;

				AssertPickerContentCopiedToInternalCache();
			}
			finally
			{
				FileProvider.TemporaryLocation = previousLocation;
			}
		}

		static void AssertPickerContentCopiedToInternalCache()
		{
			var bytes = new byte[] { 0x00, 0x23, 0x80, 0xff };
			var sourcePath = Path.Combine(FileSystem.CacheDirectory, $"{Guid.NewGuid():N}.bin");
			string cachedPath = null;
			try
			{
				File.WriteAllBytes(sourcePath, bytes);
				using var source = new Java.IO.File(sourcePath);
				using var uri = FileProvider.GetUriForFile(source);
				Assert.Equal("content", uri.Scheme);

				// FileProvider exposes a stream and display name but does not publish a _data path,
				// so the picker helper has to copy the content.
				cachedPath = FileSystemUtils.EnsurePhysicalPath(uri);
				var root = Platform.AppContext.CacheDir;
				Assert.NotNull(root);
				Assert.NotEqual(source.CanonicalPath, cachedPath);
				Assert.StartsWith(Path.Combine(root.CanonicalPath, FileSystemUtils.EssentialsFolderHash) + Path.DirectorySeparatorChar,
					cachedPath, StringComparison.Ordinal);
				Assert.Equal(bytes, File.ReadAllBytes(cachedPath));
			}
			finally
			{
				if (FileSystemUtils.IsMauiOwnedTemporaryFile(cachedPath))
					File.Delete(cachedPath);

				File.Delete(sourcePath);
			}
		}

		[Theory]
		[InlineData(FileProviderLocation.External)]
		[InlineData(FileProviderLocation.Internal)]
		[InlineData(FileProviderLocation.PreferExternal)]
		[Trait(Traits.FileProvider, Traits.FeatureSupport.Supported)]
		public void Get_Existing_Internal_Cache_Shareable_Uri(FileProviderLocation location)
		{
			// Save a local cache directory file
			var file = CreateFile(Platform.AppContext.CacheDir.AbsolutePath);

			// Make sure it is where we expect it to be
			Assert.True(FileProvider.IsFileInPublicLocation(file));

			// Actually get a safe shareable file uri
			var shareableUri = GetShareableUri(file, location);

			// Make sure the uri is what we expected
			Assert.NotNull(shareableUri);
			Assert.Equal("content", shareableUri.Scheme);
			Assert.Equal("com.microsoft.maui.essentials.devicetests.fileProvider", shareableUri.Authority);
			Assert.Equal(new[] { "internal_cache", Path.GetFileName(file) }, shareableUri.PathSegments);
		}

		[Theory]
		[InlineData(FileProviderLocation.External)]
		[InlineData(FileProviderLocation.Internal)]
		[InlineData(FileProviderLocation.PreferExternal)]
		[Trait(Traits.FileProvider, Traits.FeatureSupport.Supported)]
		public void Get_Existing_External_Cache_Shareable_Uri(FileProviderLocation location)
		{
			// Save an external cache directory file
			var file = CreateFile(Platform.AppContext.ExternalCacheDir.AbsolutePath);

			// Make sure it is where we expect it to be
			Assert.True(FileProvider.IsFileInPublicLocation(file));

			// Actually get a safe shareable file uri
			var shareableUri = GetShareableUri(file, location);

			// Make sure the uri is what we expected
			Assert.NotNull(shareableUri);
			Assert.Equal("content", shareableUri.Scheme);
			Assert.Equal("com.microsoft.maui.essentials.devicetests.fileProvider", shareableUri.Authority);
			Assert.Equal(new[] { "external_cache", Path.GetFileName(file) }, shareableUri.PathSegments);
		}

		[Theory]
		[InlineData(FileProviderLocation.External)]
		[InlineData(FileProviderLocation.Internal)]
		[InlineData(FileProviderLocation.PreferExternal)]
		[Trait(Traits.FileProvider, Traits.FeatureSupport.Supported)]
		public void Get_Existing_External_Shareable_Uri(FileProviderLocation location)
		{
			// Save an external directory file
			var root = Platform.AppContext.GetExternalFilesDir(null).AbsolutePath;
			var file = CreateFile(root);

			// Make sure it is where we expect it to be
			Assert.True(FileProvider.IsFileInPublicLocation(file));

			// Actually get a safe shareable file uri
			var shareableUri = GetShareableUri(file, location);

			// Make sure the uri is what we expected
			Assert.NotNull(shareableUri);
			Assert.Equal("content", shareableUri.Scheme);
			Assert.Equal("com.microsoft.maui.essentials.devicetests.fileProvider", shareableUri.Authority);

			if (OperatingSystem.IsAndroidVersionAtLeast(29))
			{
#pragma warning disable CS0618 // Type or member is obsolete
				var externalRoot = AndroidEnvironment.ExternalStorageDirectory.AbsolutePath;
#pragma warning restore CS0618 // Type or member is obsolete

				// replace the real root with the providers "root"
				var segements = Path.Combine(root.Replace(externalRoot, "external_files", StringComparison.Ordinal), Path.GetFileName(file));

				Assert.Equal(segements.Split(Path.DirectorySeparatorChar), shareableUri.PathSegments);
			}
		}

		static string CreateFile(string root, string name = "the-file.txt")
		{
			var file = Path.Combine(root, name);

			if (File.Exists(file))
				File.Delete(file);

			File.WriteAllText(file, "The file contents.");

			return file;
		}

		static global::Android.Net.Uri GetShareableUri(string file, FileProviderLocation location)
		{
			var previousLocation = FileProvider.TemporaryLocation;
			try
			{
				// use the specific location
				FileProvider.TemporaryLocation = location;

				// get the uri
				return FileSystemUtils.GetShareableFileUri(new ReadOnlyFile(file));
			}
			finally
			{
				// reset the location
				FileProvider.TemporaryLocation = FileProviderLocation.Internal;
			}
		}
	}
}
