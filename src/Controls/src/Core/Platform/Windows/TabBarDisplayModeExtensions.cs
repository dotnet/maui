using Microsoft.Maui.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml.Controls;

namespace Microsoft.Maui.Controls.Platform
{
	internal static class TabBarDisplayModeExtensions
	{
		internal static NavigationViewPaneDisplayMode GetTabPaneDisplayMode(TabBarDisplayMode mode, double width, bool visible = true) =>
			!visible ? NavigationViewPaneDisplayMode.LeftMinimal :
			mode == TabBarDisplayMode.Sidebar || (mode == TabBarDisplayMode.Automatic && width >= 840)
				? NavigationViewPaneDisplayMode.Left
		static readonly string[] s_sidebarForegroundKeys =
		[
			"NavigationViewItemForeground", "NavigationViewItemForegroundPointerOver", "NavigationViewItemForegroundPressed",
			"NavigationViewItemForegroundSelected", "NavigationViewItemForegroundSelectedPointerOver", "NavigationViewItemForegroundSelectedPressed",
			"NavigationViewItemForegroundDisabled", "NavigationViewSelectionIndicatorForeground"
		];

				: NavigationViewPaneDisplayMode.Top;

		internal static void UpdateTabBarDisplayMode(this MauiNavigationView navigationView,
			TabBarDisplayMode mode, bool visible = true, bool clearSidebarAppearance = true)
		{
			var displayMode = GetTabPaneDisplayMode(mode, navigationView.ActualWidth, visible);

			if (clearSidebarAppearance && navigationView.PaneDisplayMode == NavigationViewPaneDisplayMode.Left &&
				displayMode != NavigationViewPaneDisplayMode.Left)
				navigationView.UpdateTabSidebarAppearance(null, null, null, null);

			// Change the pin before the mode; the root view can otherwise restore its old mode.
			navigationView.PinPaneDisplayModeTo = displayMode;
			if (mode != TabBarDisplayMode.Default)
			{
				navigationView.IsPaneToggleButtonVisible = false;
				if (navigationView.IsPaneOpen != (displayMode == NavigationViewPaneDisplayMode.Left))
					navigationView.IsPaneOpen = displayMode == NavigationViewPaneDisplayMode.Left;
			}
		}

		internal static void UpdateTabSidebarAppearance(this MauiNavigationView navigationView,
			Paint? background, Paint? selectedText, Paint? unselectedText, Paint? indicator, Paint? disabledText = null)
		{
			navigationView.UpdateTabSidebarBackground(background);
			navigationView.UpdateTabSidebarForeground(selectedText, unselectedText, indicator, disabledText);
		}

		internal static void UpdateTabSidebarBackground(this MauiNavigationView navigationView, Paint? background)
		{
			if (navigationView.PaneDisplayMode == NavigationViewPaneDisplayMode.Left)
				navigationView.UpdatePaneBackground(background);
		}

		internal static void UpdateTabSidebarForeground(this MauiNavigationView navigationView,
			Paint? selectedText, Paint? unselectedText, Paint? indicator, Paint? disabledText = null,
			bool updateSelected = true, bool updateUnselected = true, bool updateIndicator = true)
		{
			if (navigationView.PaneDisplayMode != NavigationViewPaneDisplayMode.Left ||
				navigationView.PaneContentGrid is not { } pane)
				return;

			if (updateUnselected)
			{
				for (int i = 0; i < 3; i++)
					SetBrush(s_sidebarForegroundKeys[i], unselectedText);
				SetBrush(s_sidebarForegroundKeys[6], disabledText ?? unselectedText);
			}
			if (updateSelected)
			{
				for (int i = 3; i < 6; i++)
					SetBrush(s_sidebarForegroundKeys[i], selectedText);
			}
			if (updateIndicator)
				SetBrush(s_sidebarForegroundKeys[7], indicator);
			pane.RefreshThemeResources();

			void SetBrush(string key, Paint? paint)
			{
				if (paint is null)
					pane.Resources.Remove(key);
				else
					pane.Resources[key] = paint.ToPlatform();
			}
		}
	}
}
