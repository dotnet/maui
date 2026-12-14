using System;
#if WINDOWS
using System.Runtime.ExceptionServices;
#endif
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices;
using Xunit;

namespace Microsoft.Maui.Essentials.DeviceTests
{
	[Category("AppInfo")]
	public class AppInfo_Tests
	{
		[Fact]
		public void AppName_Is_Correct()
		{
			Assert.Equal("Essentials Tests", AppInfo.Name);
		}

		[Fact]
		public void AppPackageName_Is_Correct()
		{
#if WINDOWS_UWP || WINDOWS || __IOS__ || __ANDROID__
			Assert.Equal("com.microsoft.maui.essentials.devicetests", AppInfo.PackageName);
#else
			throw new PlatformNotSupportedException();
#endif
		}

#if WINDOWS
		[Fact]
		public void PackagingModel_FirstRead_IsCorrectAndDoesNotThrowFirstChanceExceptions()
		{
#if UNPACKAGED
			const AppPackagingModel expected = AppPackagingModel.Unpackaged;
#else
			const AppPackagingModel expected = AppPackagingModel.Packaged;
#endif
			var threadId = Environment.CurrentManagedThreadId;
			Exception exception = null;
			AppPackagingModel actual;
			AppDomain.CurrentDomain.FirstChanceException += OnFirstChanceException;
			try
			{
				// App startup has usually evaluated the cached check already, so discard it
				// and observe the first evaluation through the public API.
				AppInfoUtils.ResetIsPackagedAppCache();
				actual = AppInfo.PackagingModel;
			}
			finally
			{
				AppDomain.CurrentDomain.FirstChanceException -= OnFirstChanceException;
			}

			Assert.Null(exception);
			Assert.Equal(expected, actual);

			void OnFirstChanceException(object sender, FirstChanceExceptionEventArgs args)
			{
				if (Environment.CurrentManagedThreadId == threadId)
					exception ??= args.Exception;
			}
		}
#endif

		[Fact]
		public Task App_Theme_Is_Correct() => Utils.OnMainThread(() =>
		{
#if __IOS__
			if (DeviceInfo.Version.Major >= 13)
				Assert.NotEqual(AppTheme.Unspecified, AppInfo.RequestedTheme);
			else
				Assert.Equal(AppTheme.Unspecified, AppInfo.RequestedTheme);
#elif WINDOWS_UWP || WINDOWS || __ANDROID__
			Assert.NotEqual(AppTheme.Unspecified, AppInfo.RequestedTheme);
#else
			Assert.Equal(AppTheme.Unspecified, AppInfo.RequestedTheme);
#endif
		});

		[Fact]
		public void App_Build_Is_Correct()
		{
			Assert.Equal("1", AppInfo.BuildString);
		}

		[Fact]
		public Task App_RequestedLayoutDirection_Is_Correct() => Utils.OnMainThread(() =>
		{
			Assert.Equal(LayoutDirection.LeftToRight, AppInfo.RequestedLayoutDirection);
		});

		[Fact]
		public void App_Versions_Are_Correct()
		{
#if WINDOWS_UWP || WINDOWS
			Assert.Equal("1.0.0.1", AppInfo.VersionString);
			Assert.Equal(new Version(1, 0, 0, 1), AppInfo.Version);
#else
			Assert.Equal("1.0", AppInfo.VersionString);
			Assert.Equal(new Version(1, 0), AppInfo.Version);
#endif
		}
	}
}
