using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using CoreAnimation;
using UIKit;

namespace Microsoft.Maui.Platform;

internal sealed class MauiImageButton : UIButton
{
	int _requestedRadius = -1;
	NFloat _lastRadius = -1;
	NFloat _lastBackgroundRadius = -1;
	bool _usesDefaultCornerRadiusMapping;
	[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The button already owns its background sublayer; removal clears this reference.")]
	CALayer? _backgroundLayer;

	internal MauiImageButton() : base(UIButtonType.System)
	{
	}

	internal void SetCornerRadius(int radius, bool usesDefaultMapping)
	{
		_requestedRadius = radius;
		_usesDefaultCornerRadiusMapping = usesDefaultMapping;
		_lastRadius = -1;
		UpdateCornerRadii(isMapping: true);
	}

	internal void SetBackgroundLayer(CALayer? layer)
	{
		_backgroundLayer = layer;
		// Background can map before CornerRadius. Track its initial value before custom mappers run.
		_lastBackgroundRadius = layer?.CornerRadius ?? -1;
		UpdateCornerRadii();
	}

	public override void LayoutSubviews()
	{
		base.LayoutSubviews();
		UpdateCornerRadii();
	}

	void UpdateCornerRadii(bool isMapping = false)
	{
		if (_requestedRadius < 0)
			return;

		var layer = Layer;
		// A custom mapper can write the same radius as MAUI, so the value alone cannot indicate ownership.
		if (isMapping || _usesDefaultCornerRadiusMapping)
			ApplyCornerRadius(layer, ref _lastRadius);
		if (_backgroundLayer is { } background)
		{
			if (background.SuperLayer == layer)
				ApplyCornerRadius(background, ref _lastBackgroundRadius);
			else
				_backgroundLayer = null;
		}
	}

	void ApplyCornerRadius(CALayer layer, ref NFloat lastRadius)
	{
		var bounds = layer.Bounds;
		// An oversized radius can make a clipped button or background disappear on Apple platforms.
		var radius = bounds.Width > 0 && bounds.Height > 0
			? (NFloat)Math.Min(_requestedRadius, Math.Min(bounds.Width, bounds.Height) / 2)
			: (NFloat)_requestedRadius;

		// If a custom mapping changed the native radius, leave it in control until the next MAUI property update.
		if (radius != lastRadius && (lastRadius < 0 || layer.CornerRadius == lastRadius))
		{
			layer.CornerRadius = radius;
			lastRadius = radius;
		}
	}
}
