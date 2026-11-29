using CoreGraphics;

namespace Microsoft.Maui.Platform;

internal struct ButtonCornerRadiusLayout
{
	CGSize _lastSize;

	internal ButtonCornerRadiusLayout(CGSize size)
	{
		_lastSize = size;
	}

	internal bool SizeChanged(CGSize size)
	{
		var previousSize = _lastSize;
		_lastSize = size;
		return size != previousSize;
	}
}
