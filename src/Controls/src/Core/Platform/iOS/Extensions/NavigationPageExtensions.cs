#nullable disable
using System;
using CoreGraphics;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using UIKit;

namespace Microsoft.Maui.Controls.Platform
{
	public static class NavigationPageExtensions
	{
		public static void UpdatePrefersLargeTitles(this UINavigationController platformView, NavigationPage navigationPage)
		{
			if (platformView.NavigationBar is null)
			{
				return;
			}

			if (OperatingSystem.IsIOSVersionAtLeast(11) || OperatingSystem.IsMacCatalystVersionAtLeast(11))
			{
				platformView.NavigationBar.PrefersLargeTitles = navigationPage.OnThisPlatform().PrefersLargeTitles();
			}
		}

		internal static void SetTransparentNavigationBar(this UINavigationBar navigationBar)
		{
			navigationBar.SetBackgroundImage(new UIImage(), UIBarMetrics.Default);
			navigationBar.ShadowImage = new UIImage();
			navigationBar.BackgroundColor = UIColor.Clear;
			navigationBar.BarTintColor = UIColor.Clear;
		}

		internal static void RefreshLargeTitleBarAfterCoveredResize(this UINavigationController controller, CGSize? coveredSize)
		{
			// UIKit can keep the landscape bar metrics when rotation happens under a full-screen cover.
			if (coveredSize is { } size && controller.ViewIfLoaded is { } view && size != view.Bounds.Size &&
				OperatingSystem.IsIOSVersionAtLeast(26) && !OperatingSystem.IsMacCatalyst() &&
				controller.NavigationBar is { Hidden: false, PrefersLargeTitles: true } navigationBar)
				navigationBar.SizeToFit();
		}
	}
}