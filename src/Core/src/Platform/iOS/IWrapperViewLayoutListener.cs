using UIKit;

namespace Microsoft.Maui.Platform;

internal interface IWrapperViewLayoutListener
{
	void OnWrappedViewSizeChanged(WrapperView wrapper, UIView child);
}
