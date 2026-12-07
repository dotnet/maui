#nullable enable
using System;
using UIKit;

namespace Microsoft.Maui.Controls.Platform.Compatibility
{
	/// <summary>
	/// Moves keyboard focus into the Shell flyout when it opens and back to the detail when it closes,
	/// so keyboard users (Mac Catalyst keyboard navigation, iPad Full Keyboard Access) land on the flyout items.
	/// </summary>
	static class ShellFlyoutFocus
	{
		/// <returns><see langword="false"/> when the flyout is not attached to a window yet and the update should be retried.</returns>
		internal static bool Update(IShellFlyoutContentRenderer? flyout, UIViewController? detail, bool isOpen)
		{
			if (!(OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15)))
				return true;

			if (flyout?.ViewController?.ViewIfLoaded is not UIView flyoutView || flyoutView.Window is null)
				return false;

			var focusSystem = UIFocusSystem.Create(flyoutView);
			if (focusSystem is null)
				return true;

			if (isOpen)
			{
				IUIFocusEnvironment target = flyout is ShellFlyoutContentRenderer contentRenderer &&
					contentRenderer.FlyoutContentView is UIView contentView && contentView.Window is not null
						? contentView
						: flyoutView;

				focusSystem.RequestFocusUpdate(target);
			}
			else if (detail?.ViewIfLoaded is UIView detailView &&
				focusSystem.FocusedItem is IUIFocusEnvironment focusedItem &&
				UIFocusSystem.Contains(flyoutView, focusedItem))
			{
				focusSystem.RequestFocusUpdate(detailView);
			}

			return true;
		}
	}
}
