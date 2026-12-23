using System;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices;
#if __IOS__
using Foundation;
using UIKit;
#endif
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
		public Task PackagingModel_FirstRead_IsCorrectAndDoesNotThrowFirstChanceExceptions() => Utils.OnMainThread(() =>
		{
#if UNPACKAGED
			const AppPackagingModel expected = AppPackagingModel.Unpackaged;
#else
			const AppPackagingModel expected = AppPackagingModel.Packaged;
#endif
			var app = Assert.IsType<WinUI.App>(UI.Xaml.Application.Current);
			var (actual, exception) = app.StartupPackaging;

			Assert.Null(exception);
			Assert.Equal(expected, actual);
		});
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

#if __IOS__
		[Fact]
		public Task App_Theme_Uses_Current_Window_Scene_Screen() => Utils.OnMainThread(() =>
		{
			// On devices such as iPhone Duo, the window's scene can be on a screen
			// whose traits differ from UIScreen.MainScreen.
			var mainStyle = UIScreen.MainScreen.TraitCollection.UserInterfaceStyle;
			var sceneStyle = mainStyle == UIUserInterfaceStyle.Dark ? UIUserInterfaceStyle.Light : UIUserInterfaceStyle.Dark;
			var expected = sceneStyle == UIUserInterfaceStyle.Dark ? AppTheme.Dark : AppTheme.Light;

			var screen = new TestScreen(UITraitCollection.FromUserInterfaceStyle(sceneStyle));
			var window = new TestWindow(new TestWindowScene(screen));
			var originalManager = WindowStateManager.Default;
			try
			{
				WindowStateManager.SetDefault(new TestWindowStateManager(window));

				Assert.Equal(expected, AppInfo.RequestedTheme);
			}
			finally
			{
				WindowStateManager.SetDefault(originalManager);
			}
		});

		sealed class TestWindowStateManager : IWindowStateManager
		{
			readonly UIWindow window;

			public TestWindowStateManager(UIWindow window) => this.window = window;

			public void Init(Func<UIViewController> getCurrentUIViewController) { }

			public UIViewController GetCurrentUIViewController() => null;

			public UIWindow GetCurrentUIWindow() => window;
		}

		// These test doubles are never passed to UIKit, so they don't need native instances.
		sealed class TestWindow : UIWindow
		{
			readonly UIWindowScene scene;

			public TestWindow(UIWindowScene scene) : base(NSObjectFlag.Empty) => this.scene = scene;

			public override UIWindowScene WindowScene
			{
				get => scene;
				set { }
			}
		}

		sealed class TestWindowScene : UIWindowScene
		{
			readonly UIScreen screen;

			public TestWindowScene(UIScreen screen) : base(NSObjectFlag.Empty) => this.screen = screen;

			public override UIScreen Screen => screen;
		}

		sealed class TestScreen : UIScreen
		{
			readonly UITraitCollection traits;

			public TestScreen(UITraitCollection traits) : base(NSObjectFlag.Empty) => this.traits = traits;

			public override UITraitCollection TraitCollection => traits;
		}
#endif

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
