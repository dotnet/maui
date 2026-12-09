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
			TabBarDisplayMode mode, bool visible = true)
		{
			var displayMode = GetTabPaneDisplayMode(mode, navigationView.ActualWidth, visible);

			// Change the pin before the mode; the root view can otherwise restore its old mode.
			navigationView.PinPaneDisplayModeTo = displayMode;
			if (mode != TabBarDisplayMode.Default)
			{
				navigationView.IsPaneToggleButtonVisible = false;
				if (navigationView.IsPaneOpen != (displayMode == NavigationViewPaneDisplayMode.Left))
					navigationView.IsPaneOpen = displayMode == NavigationViewPaneDisplayMode.Left;
			}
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
			readonly BackgroundSnapshot _background;
			readonly Dictionary<string, object?> _resources = new();
			object? _appliedBackground;
			bool _hasAppliedBackground;
			object?[]? _appliedResources;

			internal SidebarAppearanceSnapshot(WGrid pane)
			{
				_pane = pane;
				_background = new(pane, WGrid.BackgroundProperty);
				foreach (var entry in pane.Resources)
				{
					if (entry.Key is string key && System.Array.IndexOf(s_sidebarForegroundKeys, key) >= 0)
						_resources.Add(key, entry.Value);
				}
			}

			internal bool IsFor(WGrid pane) => ReferenceEquals(_pane, pane);

			internal void RecordAppliedBackground()
			{
				_appliedBackground = _pane.ReadLocalValue(WGrid.BackgroundProperty);
				_hasAppliedBackground = true;
			}

			internal void RecordAppliedForeground()
			{
				var applied = _appliedResources ??= new object?[s_sidebarForegroundKeys.Length];
				for (int i = 0; i < applied.Length; i++)
					applied[i] = GetResource(s_sidebarForegroundKeys[i]);
			}

			object? GetResource(string key) => _pane.Resources.TryGetValue(key, out var value) ? value : DependencyProperty.UnsetValue;

			internal void Restore()
			{
				if (!_hasAppliedBackground || ReferenceEquals(_appliedBackground, _pane.ReadLocalValue(WGrid.BackgroundProperty)))
					_background.Restore();

				for (int i = 0; i < s_sidebarForegroundKeys.Length; i++)
				{
					string key = s_sidebarForegroundKeys[i];
					if (_appliedResources is { } applied && !ReferenceEquals(applied[i], GetResource(key)))
						continue;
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
