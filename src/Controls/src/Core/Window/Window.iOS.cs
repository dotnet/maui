using System;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls
{
	public partial class Window
	{
		internal UIWindow NativeWindow =>
			(Handler?.PlatformView as UIWindow) ?? throw new InvalidOperationException("Window should have a UIWindow set.");

		partial void OnPageChangingPlatform(Page? newPage)
		{
			if (newPage is not null)
				ModalNavigationManager.PrepareModalPageForRoot(newPage);
		}

		// The Shell renderers observe their pages. A page that outlives the window, such as a singleton,
		// would otherwise keep the renderers, the Shell and this window alive.
		void DisconnectShell(UIWindow? platformWindow)
		{
			if (Page is not Shell { Handler: { } handler } shell ||
				HandlerProperties.GetDisconnectPolicy(shell) == HandlerDisconnectPolicy.Manual)
			{
				return;
			}

			// UIKit must not call into the Shell's view controller after it is disposed.
			if (platformWindow?.RootViewController is { } root &&
				(handler as IPlatformViewHandler)?.ViewController is { } controller &&
				(controller == root || controller.ParentViewController == root))
			{
				platformWindow.RootViewController = null;
			}

			handler.DisconnectHandler();
		}

		internal void RemoveModalPageForRootChange(Page modalPage)
		{
			_visualChildren.Remove(modalPage);
			RemoveLogicalChild(modalPage);
		}
	}
}