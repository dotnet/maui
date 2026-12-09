using System.Collections.Generic;
using Microsoft.Maui.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WBinding = Microsoft.UI.Xaml.Data.Binding;
using WGrid = Microsoft.UI.Xaml.Controls.Grid;

namespace Microsoft.Maui.Controls.Platform
{
	internal static class TabBarDisplayModeExtensions
	{
		static readonly string[] s_sidebarForegroundKeys =
		[
			"NavigationViewItemForeground", "NavigationViewItemForegroundPointerOver", "NavigationViewItemForegroundPressed",
			"NavigationViewItemForegroundSelected", "NavigationViewItemForegroundSelectedPointerOver", "NavigationViewItemForegroundSelectedPressed",
			"NavigationViewItemForegroundDisabled", "NavigationViewSelectionIndicatorForeground"
		];

		internal static NavigationViewPaneDisplayMode GetTabPaneDisplayMode(TabBarDisplayMode mode, double width, bool visible = true) =>
			!visible ? NavigationViewPaneDisplayMode.LeftMinimal :
			mode == TabBarDisplayMode.Sidebar || (mode == TabBarDisplayMode.Automatic && width >= 840)
				? NavigationViewPaneDisplayMode.Left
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

		internal readonly struct BackgroundSnapshot(FrameworkElement target, DependencyProperty property)
		{
			readonly object? _localBackground = target.ReadLocalValue(property);
			readonly WBinding? _backgroundBinding = target.GetBindingExpression(property)?.ParentBinding;

			internal void Restore()
			{
				if (target.GetBindingExpression(property)?.ParentBinding is { } current &&
					!ReferenceEquals(current, _backgroundBinding))
					return;

				if (_backgroundBinding is not null)
					target.SetBinding(property, _backgroundBinding);
				else if (ReferenceEquals(_localBackground, DependencyProperty.UnsetValue))
					target.ClearValue(property);
				else
					target.SetValue(property, _localBackground);
			}
		}

		internal sealed class SidebarAppearanceSnapshot
		{
			readonly WGrid _pane;
			readonly object? _localBackground;
			readonly WBinding? _backgroundBinding;
			readonly Dictionary<string, object?> _resources = new();

			internal SidebarAppearanceSnapshot(WGrid pane)
			{
				_pane = pane;
				_localBackground = pane.ReadLocalValue(WGrid.BackgroundProperty);
				_backgroundBinding = pane.GetBindingExpression(WGrid.BackgroundProperty)?.ParentBinding;
				foreach (var entry in pane.Resources)
				{
					if (entry.Key is string key && System.Array.IndexOf(s_sidebarForegroundKeys, key) >= 0)
						_resources.Add(key, entry.Value);
				}
			}

			internal bool IsFor(WGrid pane) => ReferenceEquals(_pane, pane);

			internal void Restore()
			{
				if (_backgroundBinding is not null)
					_pane.SetBinding(WGrid.BackgroundProperty, _backgroundBinding);
				else if (ReferenceEquals(_localBackground, DependencyProperty.UnsetValue))
					_pane.ClearValue(WGrid.BackgroundProperty);
				else
					_pane.SetValue(WGrid.BackgroundProperty, _localBackground);
				foreach (string key in s_sidebarForegroundKeys)
				{
					if (_resources.TryGetValue(key, out var resource))
						_pane.Resources[key] = resource;
					else
						_pane.Resources.Remove(key);
				}
				_pane.RefreshThemeResources();
			}
		}
	}
}
