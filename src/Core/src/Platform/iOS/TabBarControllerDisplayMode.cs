using System;
using System.Runtime.Versioning;
using UIKit;

namespace Microsoft.Maui.Platform
{
	// Keeps the legacy compact-trait workaround reversible without changing the
	// view-controller collection (and therefore the existing selection delegates).
	internal sealed class TabBarControllerDisplayMode
	{
		bool _initialized;
		UIUserInterfaceSizeClass? _originalHorizontalSizeClassOverride;
		UIUserInterfaceSizeClass? _defaultHorizontalSizeClassOverride;
		UITabBarControllerMode _defaultMode;
		bool _defaultSidebarHidden;
		bool _showSidebar;
		bool _sidebarWasVisible;
		bool _hidden;
		bool? _pendingSidebarHidden;

		internal bool UsingAdaptiveTabs { get; private set; }

		internal void Initialize(UITabBarController controller)
		{
			if (_initialized)
				return;

			_initialized = true;
			if (OperatingSystem.IsIOSVersionAtLeast(18) || OperatingSystem.IsMacCatalystVersionAtLeast(18))
			{
				_originalHorizontalSizeClassOverride = GetHorizontalSizeClassOverride(controller);
				controller.DisableiOS18ToolbarTabs();
			}
		}

		[SupportedOSPlatform("ios18.0")]
		[SupportedOSPlatform("maccatalyst18.0")]
		internal void Update(UITabBarController controller, UITabBarControllerMode? mode, bool showSidebar)
		{
			// Earlier versions keep the same legacy tabs for every requested mode.
			if (!OperatingSystem.IsIOSVersionAtLeast(18) && !OperatingSystem.IsMacCatalystVersionAtLeast(18))
				return;

			_ = controller.View;
			Initialize(controller);
			AdaptiveTabTrace.Write($"UPDATE mode={mode} show={showSidebar} using={UsingAdaptiveTabs} current={controller.Mode} sidebar={controller.Sidebar.Hidden}");

			bool managesHorizontalSizeClass = OperatingSystem.IsMacCatalystVersionAtLeast(18) ||
				UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Pad;

			if (mode is null)
			{
				if (!UsingAdaptiveTabs)
					return;

				UsingAdaptiveTabs = false;
				_pendingSidebarHidden = null;
				controller.Mode = _defaultMode;
				if (managesHorizontalSizeClass)
					SetHorizontalSizeClassOverride(controller, _defaultHorizontalSizeClassOverride);
				_showSidebar = false;
				_sidebarWasVisible = !_defaultSidebarHidden;
				controller.Sidebar.Hidden = _hidden || _defaultSidebarHidden;
			}
			else
			{
				if (UsingAdaptiveTabs && controller.Mode == mode.Value && _showSidebar == showSidebar)
					return;

				if (!UsingAdaptiveTabs)
				{
					_defaultMode = controller.Mode;
					_defaultSidebarHidden = _hidden ? !_sidebarWasVisible : controller.Sidebar.Hidden;
					if (managesHorizontalSizeClass)
					{
						_defaultHorizontalSizeClassOverride = GetHorizontalSizeClassOverride(controller);
						SetHorizontalSizeClassOverride(controller, _originalHorizontalSizeClassOverride);
					}
				}

				UsingAdaptiveTabs = true;
				bool modeChanged = controller.Mode != mode.Value;
				controller.Mode = mode.Value;
				_showSidebar = showSidebar;
				_sidebarWasVisible = showSidebar;
				_pendingSidebarHidden = null;
				controller.Sidebar.Hidden = !showSidebar || _hidden;

				// UIKit ignores tab bar visibility changes until it lays out a new mode, so the
				// visibility update that follows a mode change would otherwise be lost.
				if (modeChanged && controller.View?.Window is not null)
				{
					controller.View.SetNeedsLayout();
					controller.View.LayoutIfNeeded();
					return;
				}
			}

			controller.View?.SetNeedsLayout();
		}

		[SupportedOSPlatform("ios18.0")]
		[SupportedOSPlatform("maccatalyst18.0")]
		static UIUserInterfaceSizeClass? GetHorizontalSizeClassOverride(UITabBarController controller)
		{
			var overrides = controller.TraitOverrides;
			return overrides.ContainsTrait<UITraitHorizontalSizeClass>() ? overrides.HorizontalSizeClass : null;
		}

		[SupportedOSPlatform("ios18.0")]
		[SupportedOSPlatform("maccatalyst18.0")]
		static void SetHorizontalSizeClassOverride(UITabBarController controller, UIUserInterfaceSizeClass? sizeClass)
		{
			var overrides = controller.TraitOverrides;
			if (sizeClass is { } value)
				overrides.HorizontalSizeClass = value;
			else
				overrides.RemoveTrait<UITraitHorizontalSizeClass>();
		}

		internal void UpdateVisibility(UITabBarController controller, bool visible)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(18) && !OperatingSystem.IsMacCatalystVersionAtLeast(18))
				return;

			AdaptiveTabTrace.Write($"VIS({visible}) enter hidden={_hidden} wasVisible={_sidebarWasVisible} show={_showSidebar} sidebar={controller.Sidebar.Hidden} tabBarHidden={controller.TabBarHidden} mode={controller.Mode}");
			if (!visible && !_hidden)
				_sidebarWasVisible = !controller.Sidebar.Hidden;
			_pendingSidebarHidden = null;

			bool tabBarVisibilityChanged = controller.TabBarHidden != !visible;
			if (tabBarVisibilityChanged)
				controller.TabBarHidden = !visible;
			if (!visible && !controller.Sidebar.Hidden)
				controller.Sidebar.Hidden = true;
			else if (visible && _hidden)
			{
				// UIKit drops a sidebar change made while the tab bar it just showed is still being laid out.
				if (tabBarVisibilityChanged && controller.View?.Window is not null)
				{
					controller.View.SetNeedsLayout();
					controller.View.LayoutIfNeeded();
				}
				bool sidebarHidden = !(_showSidebar || _sidebarWasVisible);
				AdaptiveTabTrace.Write($"VIS after layout sidebar={controller.Sidebar.Hidden} set={sidebarHidden}");
				controller.Sidebar.Hidden = sidebarHidden;
				AdaptiveTabTrace.Write($"VIS readback={controller.Sidebar.Hidden}");
				// If UIKit still ignored it, apply it again after the next layout pass.
				if (controller.Sidebar.Hidden != sidebarHidden)
				{
					_pendingSidebarHidden = sidebarHidden;
					controller.View?.SetNeedsLayout();
				}
			}

			_hidden = !visible;
			AdaptiveTabTrace.Write($"VIS exit sidebar={controller.Sidebar.Hidden} pending={_pendingSidebarHidden}");
		}

		/// <summary>
		/// Applies a sidebar visibility that UIKit ignored while showing the tab bar. Call after the tab bar
		/// controller lays out its subviews.
		/// </summary>
		internal void ApplyPendingSidebarVisibility(UITabBarController controller)
		{
			if (_pendingSidebarHidden is not { } hidden ||
				(!OperatingSystem.IsIOSVersionAtLeast(18) && !OperatingSystem.IsMacCatalystVersionAtLeast(18)))
				return;

			if (!UsingAdaptiveTabs || _hidden || controller.Sidebar.Hidden == hidden)
			{
				_pendingSidebarHidden = null;
				return;
			}

			controller.Sidebar.Hidden = hidden;
			AdaptiveTabTrace.Write($"PENDING applied {hidden} readback={controller.Sidebar.Hidden}");
			if (controller.Sidebar.Hidden == hidden)
				_pendingSidebarHidden = null;
		}

		[SupportedOSPlatform("ios18.0")]
		[SupportedOSPlatform("maccatalyst18.0")]
		internal void RestoreDefaultSidebarVisibility(UITabBarController controller)
		{
			// A return to Default while hidden defers restoring the native sidebar until tabs are shown.
			if (!UsingAdaptiveTabs && _hidden)
			{
				_hidden = false;
				controller.Sidebar.Hidden = _defaultSidebarHidden;
			}
		}
	}
}
