using System;
using System.Collections.Generic;

namespace Microsoft.Maui.Handlers
{
	internal sealed partial class ButtonMenu : IDisposable
	{
		readonly IViewHandler _handler;
		readonly IMenuFlyout _menu;

		ButtonMenu(IViewHandler handler, IMenuFlyout menu)
		{
			_handler = handler;
			_menu = menu;
		}

		internal static void Map(IViewHandler handler, IButton button, ref ButtonMenu? controller)
		{
			var previous = controller;
			if (previous is not null && ReferenceEquals(previous._menu, button.Menu))
				return;

			controller = null;
			previous?.Dispose();

			// Disposal or handler attachment can synchronously remap the owning button.
			if (controller is not null || handler.PlatformView is null ||
				!ReferenceEquals(handler.VirtualView, button) || button.Menu is not { } menu)
				return;

			var next = new ButtonMenu(handler, menu);
			controller = next;
			next.Connect();
		}

		static bool ContainsEnabledItem(IList<IMenuElement> items, IMenuElement target)
		{
			for (int i = 0; i < items.Count; i++)
			{
				var item = items[i];
				if (item.IsEnabled && (ReferenceEquals(item, target) ||
					item is IMenuFlyoutSubItem submenu && ContainsEnabledItem(submenu, target)))
					return true;
			}
			return false;
		}

		partial void Connect();
		partial void Disconnect();

		public void Dispose() => Disconnect();
	}
}
