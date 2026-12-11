#nullable enable
using System;
using UIKit;

namespace Microsoft.Maui.Controls.Platform.Compatibility
{
	/// <summary>
	/// Moves keyboard focus onto the default Shell flyout items when the flyout opens and back to the detail
	/// when it closes, so keyboard users (Mac Catalyst keyboard navigation, iPad Full Keyboard Access) can reach
	/// the items. Custom <see cref="Shell.FlyoutContent"/> keeps UIKit's own focus choice.
	/// </summary>
	static class ShellFlyoutFocus
	{
		/// <summary>Raised with the requested focus environment whenever a focus update is requested. Used by device tests.</summary>
		internal static Action<IUIFocusEnvironment>? FocusUpdateRequested;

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
				// Only the default items list is redirected: its rows are the targets that were unreachable while
				// UIKit preferred an interactive header/footer control (issue #36972). Custom FlyoutContent is left
				// to UIKit's default focus resolution.
				if (flyout is ShellFlyoutContentRenderer contentRenderer &&
					contentRenderer.DefaultItemsTableView is UITableView tableView)
				{
					// The default table is installed during the content renderer's first layout; retry until then.
					if (tableView.Window is null)
						return false;

					Request(focusSystem, tableView);
				}
			}
			else if (detail?.ViewIfLoaded is UIView detailView &&
				focusSystem.FocusedItem is IUIFocusEnvironment focusedItem &&
				UIFocusSystem.Contains(flyoutView, focusedItem))
			{
				Request(focusSystem, detailView);
			}

			return true;
		}

		static void Request(UIFocusSystem focusSystem, IUIFocusEnvironment target)
		{
			focusSystem.RequestFocusUpdate(target);
			FocusUpdateRequested?.Invoke(target);
		}
	}
}
