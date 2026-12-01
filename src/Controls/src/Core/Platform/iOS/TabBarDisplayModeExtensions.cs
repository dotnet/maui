using UIKit;

namespace Microsoft.Maui.Controls.Platform
{
	internal static class TabBarDisplayModeExtensions
	{
		internal static bool UsesLegacyMoreNavigation(this UITabBarController controller, ShellItem? item) =>
			item is null || Shell.GetEffectiveTabBarDisplayMode(item) == TabBarDisplayMode.Default
			|| (!System.OperatingSystem.IsIOSVersionAtLeast(18) && !System.OperatingSystem.IsMacCatalystVersionAtLeast(18))
			|| controller.TraitCollection.HorizontalSizeClass != UIUserInterfaceSizeClass.Regular;

		internal static void UpdateTabBarDisplayMode(this UITabBarController controller, TabBarDisplayMode mode,
			Microsoft.Maui.Platform.TabBarControllerDisplayMode state)
		{
			if (!System.OperatingSystem.IsIOSVersionAtLeast(18) && !System.OperatingSystem.IsMacCatalystVersionAtLeast(18))
				return;

			state.Update(controller, mode switch
			{
				TabBarDisplayMode.Default => null,
				TabBarDisplayMode.TabBar => UITabBarControllerMode.TabBar,
				_ => UITabBarControllerMode.TabSidebar
			}, mode == TabBarDisplayMode.Sidebar);
		}
	}
}
