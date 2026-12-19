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
		int _pendingVisibilityUpdates;

		internal bool UsingAdaptiveTabs { get; private set; }
		internal bool HasPendingVisibilityUpdate => _pendingVisibilityUpdates != 0;

		internal int TakePendingVisibilityUpdates()
		{
			int pending = _pendingVisibilityUpdates;
			_pendingVisibilityUpdates = 0;
			return pending;
		}

		internal void DeferVisibilityUpdates(int count) => _pendingVisibilityUpdates += count;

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
		internal bool Update(UITabBarController controller, UITabBarControllerMode? mode, bool showSidebar, bool deferVisibilityUpdate)
		{
			// Earlier versions keep the same legacy tabs for every requested mode.
			if (!OperatingSystem.IsIOSVersionAtLeast(18) && !OperatingSystem.IsMacCatalystVersionAtLeast(18))
				return false;

			_ = controller.View;
			Initialize(controller);

			var previousMode = controller.Mode;
			bool managesHorizontalSizeClass = OperatingSystem.IsMacCatalystVersionAtLeast(18) ||
				UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Pad;

			if (mode is null)
			{
				if (!UsingAdaptiveTabs)
					return false;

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
				if (UsingAdaptiveTabs && previousMode == mode.Value && _showSidebar == showSidebar)
					return false;

				if (!UsingAdaptiveTabs)
				{
					_defaultMode = previousMode;
					_defaultSidebarHidden = _hidden ? !_sidebarWasVisible : controller.Sidebar.Hidden;
					if (managesHorizontalSizeClass)
					{
						_defaultHorizontalSizeClassOverride = GetHorizontalSizeClassOverride(controller);
						SetHorizontalSizeClassOverride(controller, _originalHorizontalSizeClassOverride);
					}
				}

				UsingAdaptiveTabs = true;
				controller.Mode = mode.Value;
				_showSidebar = showSidebar;
				_sidebarWasVisible = showSidebar;
				_pendingSidebarHidden = null;
				if (deferVisibilityUpdate && !_hidden)
					SetSidebarVisibility(controller, !showSidebar);
				else
					controller.Sidebar.Hidden = !showSidebar || _hidden;
			}

			// UIKit can ignore tab bar visibility changes until it lays out the new mode.
			// Catalyst's legacy correction sets the tab bar view directly and can still run synchronously.
			bool defer = deferVisibilityUpdate && controller.Mode != previousMode && controller.View?.Window is not null &&
				(mode is not null || !OperatingSystem.IsMacCatalystVersionAtLeast(18));
			if (defer)
				DeferVisibilityUpdates(1);
			controller.View?.SetNeedsLayout();
			return defer;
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

			if (!visible)
			{
				if (!_hidden)
					_sidebarWasVisible = !(_pendingSidebarHidden ?? controller.Sidebar.Hidden);
				_pendingSidebarHidden = null;
			}

			if (controller.TabBarHidden != !visible)
				controller.TabBarHidden = !visible;
			if (!visible && !controller.Sidebar.Hidden)
				controller.Sidebar.Hidden = true;
			else if (visible && _hidden)
				SetSidebarVisibility(controller, !(_showSidebar || _sidebarWasVisible));

			_hidden = !visible;
		}

		[SupportedOSPlatform("ios18.0")]
		[SupportedOSPlatform("maccatalyst18.0")]
		void SetSidebarVisibility(UITabBarController controller, bool hidden)
		{
			if (controller.Sidebar.Hidden == hidden)
				return;

			controller.Sidebar.Hidden = hidden;
			// UIKit can ignore the request while the newly visible tab bar is waiting for layout.
			if (controller.Sidebar.Hidden != hidden)
			{
				_pendingSidebarHidden = hidden;
				controller.View?.SetNeedsLayout();
			}
		}

		/// <summary>
		/// Applies a sidebar visibility request that UIKit ignored before layout.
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
