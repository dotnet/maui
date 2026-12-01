using System;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Microsoft.Maui.Handlers
{
	internal sealed partial class ButtonMenu
	{
		FlyoutBase? _originalFlyout;

		partial void Connect()
		{
			var context = _handler.MauiContext ?? throw new InvalidOperationException("A button menu requires a MauiContext.");
			var button = (Button)_handler.PlatformView!;
			var flyout = (MenuFlyout)_menu.ToHandler(context).PlatformView!;
			_originalFlyout = button.Flyout;
			button.Flyout = flyout;
		}

		partial void Disconnect()
		{
			var button = (Button)_handler.PlatformView!;
			button.Flyout?.Hide();
			button.Flyout = _originalFlyout;
			_menu.Handler?.DisconnectHandler();
		}
	}
}
