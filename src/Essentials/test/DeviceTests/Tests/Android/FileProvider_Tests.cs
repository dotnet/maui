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
		[InlineData(true, FileProviderLocation.Internal)]
		[InlineData(true, FileProviderLocation.PreferExternal)]
		[InlineData(false, FileProviderLocation.Internal)]
		[InlineData(false, FileProviderLocation.PreferExternal)]
		[Trait(Traits.FileProvider, Traits.FeatureSupport.Supported)]
		public void Get_Shareable_Uri(bool failAccess, FileProviderLocation location)
		{
			// Always fail to simulate unmounted media
			FileProvider.AlwaysFailExternalMediaAccess = failAccess;

			try
			{
				// Save a local cache data directory file
				var file = CreateFile(FileSystem.AppDataDirectory);

				// Make sure it is where we expect it to be
				Assert.False(FileProvider.IsFileInPublicLocation(file));

				// Actually get a safe shareable file uri
				var shareableUri = GetShareableUri(file, location);

				// Determine where the file should be found
				var isInternal = failAccess || location == FileProviderLocation.Internal;
				var expectedCache = isInternal ? "internal_cache" : "external_cache";
				var expectedCacheDir = isInternal
					? Platform.AppContext.CacheDir.AbsolutePath
					: Platform.AppContext.ExternalCacheDir.AbsolutePath;

				// Make sure the uri is what we expected
				Assert.NotNull(shareableUri);
				Assert.Equal("content", shareableUri.Scheme);
				Assert.Equal("com.microsoft.maui.essentials.devicetests.fileProvider", shareableUri.Authority);
				Assert.Equal(4, shareableUri.PathSegments.Count);
				Assert.Equal(expectedCache, shareableUri.PathSegments[0]);
				Assert.Equal("2203693cc04e0be7f4f024d5f9499e13", shareableUri.PathSegments[1]);
				Assert.True(Guid.TryParseExact(shareableUri.PathSegments[2], "N", out var guid));
				Assert.Equal(Path.GetFileName(file), shareableUri.PathSegments[3]);

				// Make sure the underlying file exists
				var realPath = Path.Combine(shareableUri.PathSegments.ToArray())
					.Replace(expectedCache, expectedCacheDir, StringComparison.Ordinal);
				Assert.True(File.Exists(realPath));
			}
			finally
			{
				FileProvider.AlwaysFailExternalMediaAccess = false;
			}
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
		[InlineData(null, false, false)]
		[InlineData(FileProviderLocation.Internal, false, false)]
		[InlineData(FileProviderLocation.Internal, true, false)]
		[InlineData(FileProviderLocation.External, false, true)]
		[InlineData(FileProviderLocation.PreferExternal, false, true)]
		[InlineData(FileProviderLocation.PreferExternal, true, false)]
		[InlineData(FileProviderLocation.External, true, null)]
		[Trait(Traits.FileProvider, Traits.FeatureSupport.Supported)]
		public void EnsurePhysicalPath_Caches_Content_Using_TemporaryLocation(
			FileProviderLocation? location, bool failAccess, bool? expectExternal)
		{
			var previousLocation = FileProvider.TemporaryLocation;
			var previousFailAccess = FileProvider.AlwaysFailExternalMediaAccess;

			try
			{
				if (location is { } configuredLocation)
					FileProvider.TemporaryLocation = configuredLocation;

				FileProvider.AlwaysFailExternalMediaAccess = failAccess;
				AssertPickerContentCopy(expectExternal);
			}
			finally
			{
				FileProvider.TemporaryLocation = previousLocation;
				FileProvider.AlwaysFailExternalMediaAccess = previousFailAccess;
			}
		}

		static void AssertPickerContentCopy(bool? expectExternal)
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

				// FileProvider exposes a stream and display name but does not publish a _data path.
				if (expectExternal is null)
				{
					Assert.Throws<InvalidOperationException>(() => cachedPath = FileSystemUtils.EnsurePhysicalPath(uri));
					return;
				}

				cachedPath = FileSystemUtils.EnsurePhysicalPath(uri);
				var root = expectExternal.Value ? Platform.AppContext.ExternalCacheDir : Platform.AppContext.CacheDir;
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

		[Fact]
		[Trait(Traits.FileProvider, Traits.FeatureSupport.Supported)]
		public void No_Media_Fails_Get_External_Cache_Shareable_Uri()
		{
			// Always fail to simulate unmounted media
			FileProvider.AlwaysFailExternalMediaAccess = true;

			try
			{
				// Save a local cache data directory file
				var file = CreateFile(FileSystem.AppDataDirectory);

				// Make sure it is where we expect it to be
				Assert.False(FileProvider.IsFileInPublicLocation(file));

				// try get a uri, but fail as there is no external storage
				Assert.Throws<InvalidOperationException>(() => GetShareableUri(file, FileProviderLocation.External));
			}
			finally
			{
				FileProvider.AlwaysFailExternalMediaAccess = false;
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		[Trait(Traits.FileProvider, Traits.FeatureSupport.Supported)]
		public void Internal_Picker_Cache_Override_Does_Not_Change_External_Only_Sharing(bool failAccess)
		{
			const string switchName = "Microsoft.Maui.Essentials.Android.UseInternalPickerCache";
			AppContext.TryGetSwitch(switchName, out var previousSwitch);
			var previousLocation = FileProvider.TemporaryLocation;
			var previousFailAccess = FileProvider.AlwaysFailExternalMediaAccess;
			var privateFile = Path.Combine(FileSystem.AppDataDirectory, $"{Guid.NewGuid():N}.txt");
			string sharedPath = null;

			try
			{
				AppContext.SetSwitch(switchName, true);
				FileProvider.TemporaryLocation = FileProviderLocation.External;
				FileProvider.AlwaysFailExternalMediaAccess = failAccess;

				AssertPickerContentCopy(expectExternal: false);

				File.WriteAllText(privateFile, "Share fixture");
				var fileToShare = new ReadOnlyFile(privateFile);
				if (failAccess)
				{
					Assert.Throws<InvalidOperationException>(() => FileSystemUtils.GetShareableFileUri(fileToShare));
				}
				else
				{
					using var shareableUri = FileSystemUtils.GetShareableFileUri(fileToShare);
					Assert.Equal("external_cache", shareableUri.PathSegments[0]);
					sharedPath = Path.Combine(Platform.AppContext.ExternalCacheDir.CanonicalPath,
						Path.Combine(shareableUri.PathSegments.Skip(1).ToArray()));
				}
			}
			finally
			{
				FileProvider.TemporaryLocation = previousLocation;
				FileProvider.AlwaysFailExternalMediaAccess = previousFailAccess;
				AppContext.SetSwitch(switchName, previousSwitch);
				if (FileSystemUtils.IsMauiOwnedTemporaryFile(sharedPath))
					File.Delete(sharedPath);
				File.Delete(privateFile);
			}
		}

		[Fact]
		[Trait(Traits.FileProvider, Traits.FeatureSupport.Supported)]
		public void Get_External_Cache_Shareable_Uri()
		{
			// Save a local cache data directory file
			var file = CreateFile(FileSystem.AppDataDirectory);

			// Make sure it is where we expect it to be
			Assert.False(FileProvider.IsFileInPublicLocation(file));

			// Actually get a safe shareable file uri
			var shareableUri = GetShareableUri(file, FileProviderLocation.External);

			// Make sure the uri is what we expected
			Assert.NotNull(shareableUri);
			Assert.Equal("content", shareableUri.Scheme);
			Assert.Equal("com.microsoft.maui.essentials.devicetests.fileProvider", shareableUri.Authority);
			Assert.Equal(4, shareableUri.PathSegments.Count);
			Assert.Equal("external_cache", shareableUri.PathSegments[0]);
			Assert.Equal("2203693cc04e0be7f4f024d5f9499e13", shareableUri.PathSegments[1]);
			Assert.True(Guid.TryParseExact(shareableUri.PathSegments[2], "N", out var guid));
			Assert.Equal(Path.GetFileName(file), shareableUri.PathSegments[3]);

			// Make sure the underlying file exists
			var realPath = Path.Combine(shareableUri.PathSegments.ToArray())
				.Replace("external_cache", Platform.AppContext.ExternalCacheDir.AbsolutePath, StringComparison.Ordinal);
			Assert.True(File.Exists(realPath));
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
