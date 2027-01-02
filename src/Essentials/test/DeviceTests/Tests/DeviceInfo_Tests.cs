using System;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices;
using Xunit;

namespace Microsoft.Maui.Essentials.DeviceTests
{
	[Category("DeviceInfo")]
	public class DeviceInfo_Tests
	{
#if WINDOWS
		[Fact]
		public void DesktopAndServerHaveAKnownIdiom()
		{
			var family = global::Windows.System.Profile.AnalyticsInfo.VersionInfo.DeviceFamily;
			if (family == "Windows.Desktop" || family == "Windows.Universal" || family == "Windows.Server")
				Assert.True(DeviceInfo.Idiom == DeviceIdiom.Desktop || DeviceInfo.Idiom == DeviceIdiom.Tablet,
					$"Unexpected idiom {DeviceInfo.Idiom} for {family}.");
		}
#endif

		[Fact]
		public void Versions_Are_Correct()
		{
#if WINDOWS_UWP || WINDOWS
			Assert.Equal(10, DeviceInfo.Version.Major);
			Assert.Equal(0, DeviceInfo.Version.Minor);
			Assert.StartsWith("10.0", DeviceInfo.VersionString, StringComparison.Ordinal);
#else
			Assert.True(DeviceInfo.Version.Major > 0);
#endif
		}

#if __ANDROID__
		[Fact]
		public Task Idiom_Follows_Configuration_Changes_Before_They_Are_Dispatched() => Utils.OnMainThread(() =>
		{
			// Configuration callbacks can run before the idiom would otherwise be invalidated, so reading it in
			// an earlier callback must still reflect the new configuration. Updating the resources directly
			// changes the configuration without dispatching any callbacks.
			var resources = global::Android.App.Application.Context.Resources!;
			var info = new DeviceInfoImplementation();
			var idiom = info.Idiom;
			if (idiom != DeviceIdiom.Phone && idiom != DeviceIdiom.Tablet)
				return;

			var original = new global::Android.Content.Res.Configuration(resources.Configuration);
			try
			{
				var changed = new global::Android.Content.Res.Configuration(original)
				{
					SmallestScreenWidthDp = idiom == DeviceIdiom.Phone ? 720 : 360,
				};
#pragma warning disable CS0618, CA1422 // Type or member is obsolete
				resources.UpdateConfiguration(changed, resources.DisplayMetrics);
#pragma warning restore CS0618, CA1422

				Assert.Equal(idiom == DeviceIdiom.Phone ? DeviceIdiom.Tablet : DeviceIdiom.Phone, info.Idiom);
			}
			finally
			{
#pragma warning disable CS0618, CA1422 // Type or member is obsolete
				resources.UpdateConfiguration(original, resources.DisplayMetrics);
#pragma warning restore CS0618, CA1422
			}

			Assert.Equal(idiom, info.Idiom);
		});
#endif

		// 		[Fact]
		// 		public void DeviceModel_Is_Correct()
		// 		{
		// #if WINDOWS_UWP || WINDOWS
		// 			// Nothing right now.
		// #elif __IOS__
		// 			if (DeviceInfo.DeviceType == DeviceType.Virtual)
		// 			{
		// 				Assert.Equal("x86_64", DeviceInfo.Model);
		// 			}
		// #elif __ANDROID__

		// 			if (DeviceInfo.DeviceType == DeviceType.Virtual)
		// 			{
		// 				var isEmulator =
		// 					DeviceInfo.Model.Contains("sdk_gphone_x86", StringComparison.Ordinal) ||
		// 					DeviceInfo.Model.Contains("sdk_gphone64_x86_64", StringComparison.Ordinal) ||
		// 					DeviceInfo.Model.Contains("google_sdk", StringComparison.Ordinal) ||
		// 					DeviceInfo.Model.Contains("Emulator", StringComparison.Ordinal) ||
		// 					DeviceInfo.Model.Contains("Android SDK built for x86", StringComparison.Ordinal);

		// 				Assert.True(isEmulator, DeviceInfo.Model);
		// 			}
		// #else
		// 			throw new PlatformNotSupportedException();
		// #endif
		// 		}

		[Fact]
		public void Platform_Is_Correct()
		{
#if WINDOWS_UWP || WINDOWS
			Assert.Equal(DevicePlatform.WinUI, DeviceInfo.Platform);
#elif MACCATALYST
			Assert.Equal(DevicePlatform.MacCatalyst, DeviceInfo.Platform);
#elif __IOS__
			Assert.Equal(DevicePlatform.iOS, DeviceInfo.Platform);
#elif __ANDROID__
			Assert.Equal(DevicePlatform.Android, DeviceInfo.Platform);
#else
			throw new PlatformNotSupportedException();
#endif
		}
	}
}
