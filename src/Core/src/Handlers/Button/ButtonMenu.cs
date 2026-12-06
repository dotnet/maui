using System;

namespace Microsoft.Maui.Handlers
{
	internal sealed partial class ButtonMenu : IDisposable
	{
		readonly IViewHandler _handler;
		readonly IMenuFlyout _menu;

		public ButtonMenu(IViewHandler handler, IMenuFlyout menu)
		{
			_handler = handler;
			_menu = menu;
			Connect();
		}

		partial void Connect();
		partial void Disconnect();

		public void Dispose() => Disconnect();
	}
}
