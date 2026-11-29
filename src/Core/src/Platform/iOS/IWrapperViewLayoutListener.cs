using UIKit;

namespace Microsoft.Maui.Platform;

internal interface IWrapperViewLayoutListener
{
	void OnWrappedViewLayout(WrapperView wrapper, UIView child);
}
