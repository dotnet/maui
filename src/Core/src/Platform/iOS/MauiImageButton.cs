using System;
using System.Diagnostics.CodeAnalysis;
using CoreAnimation;
using UIKit;

namespace Microsoft.Maui.Platform;

internal sealed class MauiImageButton : UIButton
{
	int _requestedRadius = -1;
	float _lastRadius = -1;
	float _lastBackgroundRadius = -1;
	[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The button already owns its background sublayer; removal clears this reference.")]
	CALayer? _backgroundLayer;

	internal MauiImageButton() : base(UIButtonType.System)
	{
	}

	internal void SetCornerRadius(int radius)
	{
		_requestedRadius = radius;
		_lastRadius = _lastBackgroundRadius = -1;
		UpdateCornerRadii();
	}

	internal void SetBackgroundLayer(CALayer? layer)
	{
		_backgroundLayer = layer;
		_lastBackgroundRadius = -1;
		UpdateCornerRadii();
	}

	public override void LayoutSubviews()
	{
		base.LayoutSubviews();
		UpdateCornerRadii();
	}

	void UpdateCornerRadii()
	{
		if (_requestedRadius < 0)
			return;

		var layer = Layer;
		ApplyCornerRadius(layer, ref _lastRadius);
		if (_backgroundLayer is { } background)
		{
			if (background.SuperLayer == layer)
				ApplyCornerRadius(background, ref _lastBackgroundRadius);
			else
				_backgroundLayer = null;
		}
	}

	void ApplyCornerRadius(CALayer layer, ref float lastRadius)
	{
		var bounds = layer.Bounds;
		// An oversized radius can make a clipped button or background disappear on Apple platforms.
		var radius = bounds.Width > 0 && bounds.Height > 0
			? (float)Math.Min(_requestedRadius, Math.Min(bounds.Width, bounds.Height) / 2)
			: _requestedRadius;

		// If a custom mapping changed the native radius, leave it in control until the next MAUI property update.
		if (radius != lastRadius && (lastRadius < 0 || (double)layer.CornerRadius == lastRadius))
		{
			layer.CornerRadius = radius;
			lastRadius = radius;
		}
	}
}
