using System;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Microsoft.Maui.Handlers
{
	internal sealed partial class ButtonMenu
	{
		Button? _button;
		FlyoutBase? _originalFlyout;
		bool _disconnected;

		internal static IButton? GetPrimaryOwner(IElement element)
		{
			while (element is IMenuElement && element.Parent is { } parent)
				element = parent;

			return element is IMenuFlyout menu && menu.Parent is IButton owner &&
				ReferenceEquals(owner.Menu, menu) ? owner : null;
		}

		partial void Connect()
		{
			var context = _handler.MauiContext ?? throw new InvalidOperationException("A button menu requires a MauiContext.");
			var button = (Button)_handler.PlatformView!;
			var flyout = (MenuFlyout)_menu.ToHandler(context).PlatformView!;
			if (_disconnected || !ReferenceEquals(_handler.PlatformView, button) ||
				_handler.VirtualView is not IButton owner || !ReferenceEquals(owner.Menu, _menu))
			{
				DisconnectUnusedFlyout();
				return;
			}

			_button = button;
			_originalFlyout = button.Flyout;
			button.Flyout = flyout;
		}

		partial void Disconnect()
		{
			_disconnected = true;
			if (_button is not { } button)
				return;

			var flyout = button.Flyout;
			var originalFlyout = _originalFlyout;
			_button = null;
			_originalFlyout = null;
			button.Flyout = originalFlyout;
			flyout?.Hide();

			DisconnectUnusedFlyout();
		}

		void DisconnectUnusedFlyout()
		{
			// The native context flyout can share the same handler and item subscriptions.
			if (_menu.Handler is { } menuHandler &&
				(_handler.PlatformView is not Button button ||
					(!ReferenceEquals(menuHandler.PlatformView, button.ContextFlyout) &&
					 !ReferenceEquals(menuHandler.PlatformView, button.Flyout))))
			{
				menuHandler.DisconnectHandler();
			}
		}
	}
}
