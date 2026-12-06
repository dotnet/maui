using System;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Microsoft.Maui.Handlers
{
	internal sealed partial class ButtonMenu
	{
		Button? _button;
		FlyoutBase? _originalFlyout;

		partial void Connect()
		{
			var context = _handler.MauiContext ?? throw new InvalidOperationException("A button menu requires a MauiContext.");
			var button = (Button)_handler.PlatformView!;
			var flyout = (MenuFlyout)_menu.ToHandler(context).PlatformView!;
			_button = button;
			_originalFlyout = button.Flyout;
			button.Flyout = flyout;
		}

		partial void Disconnect()
		{
			if (_button is not { } button)
				return;

			_button = null;
			button.Flyout?.Hide();
			button.Flyout = _originalFlyout;
			_originalFlyout = null;

			// The native context flyout can share the same handler and item subscriptions.
			if (_menu.Handler is { } menuHandler &&
				(_handler.PlatformView is null || !ReferenceEquals(menuHandler.PlatformView, button.ContextFlyout)))
			{
				menuHandler.DisconnectHandler();
			}
		}
	}
}
