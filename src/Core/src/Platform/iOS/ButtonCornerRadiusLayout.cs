using System;
using CoreGraphics;

namespace Microsoft.Maui.Platform;

internal struct ButtonCornerRadiusLayout
{
	internal const string DisableResizeMappingSwitch = "Microsoft.Maui.DisableAppleButtonCornerRadiusResizeMapping";

	internal static bool IsResizeMappingEnabled =>
		!(AppContext.TryGetSwitch(DisableResizeMappingSwitch, out var disabled) && disabled);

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
