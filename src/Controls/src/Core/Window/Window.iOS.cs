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

		internal void RemoveModalPageForRootChange(Page modalPage)
		{
			_visualChildren.Remove(modalPage);
			RemoveLogicalChild(modalPage);
		}
	}
}