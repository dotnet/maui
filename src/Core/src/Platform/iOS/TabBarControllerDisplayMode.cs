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
		UITabBarControllerMode _legacyMode;
		bool _showSidebar;
		bool _sidebarWasVisible;
		bool _hidden;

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
				// The legacy workaround also sets the controller mode on Mac Catalyst.
				_legacyMode = controller.Mode;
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

			bool managesHorizontalSizeClass = OperatingSystem.IsMacCatalystVersionAtLeast(18) ||
				UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Pad;

			if (mode is null)
			{
				if (!UsingAdaptiveTabs)
					return;

				UsingAdaptiveTabs = false;
				controller.Sidebar.Hidden = true;
				controller.Mode = _legacyMode;
				if (managesHorizontalSizeClass)
					SetHorizontalSizeClassOverride(controller, _defaultHorizontalSizeClassOverride);
			}
			else
			{
				if (UsingAdaptiveTabs && controller.Mode == mode.Value && _showSidebar == showSidebar)
					return;

				if (!UsingAdaptiveTabs && managesHorizontalSizeClass)
				{
					_defaultHorizontalSizeClassOverride = GetHorizontalSizeClassOverride(controller);
					SetHorizontalSizeClassOverride(controller, _originalHorizontalSizeClassOverride);
				}

				UsingAdaptiveTabs = true;
				controller.Mode = mode.Value;
				_showSidebar = showSidebar;
				_sidebarWasVisible = showSidebar;
				controller.Sidebar.Hidden = !showSidebar || _hidden;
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

			if (!visible && !_hidden)
				_sidebarWasVisible = !controller.Sidebar.Hidden;

			if (controller.TabBarHidden != !visible)
				controller.TabBarHidden = !visible;
			if (!visible && !controller.Sidebar.Hidden)
				controller.Sidebar.Hidden = true;
			else if (visible && _hidden)
				controller.Sidebar.Hidden = !(_showSidebar || _sidebarWasVisible);

			_hidden = !visible;
		}
	}
}
