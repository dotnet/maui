using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using CoreAnimation;
using UIKit;

namespace Microsoft.Maui.Platform;

internal sealed class MauiImageButton : UIButton
{
	int _requestedRadius = -1;
	NFloat _lastBackgroundRadius = -1;
	bool _ownsRadius = true;
	bool _writingButtonRadius;
	readonly KeyValueObservation _radiusObservation;
	[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The button already owns its background sublayer; removal clears this reference.")]
	CALayer? _backgroundLayer;

	internal MauiImageButton() : base(UIButtonType.System)
	{
		_radiusObservation = KeyValueObservation.ObserveCornerRadius(Layer, OnRadiusChanged);
	}

	internal void SetCornerRadius(int radius)
	{
		_requestedRadius = radius;
		_ownsRadius = true;
		UpdateCornerRadii();
	}

	internal void SetBackgroundLayer(CALayer? layer)
	{
		_backgroundLayer = layer;
		// Background can map before CornerRadius. Track its initial value before custom mappers run.
		_lastBackgroundRadius = layer?.CornerRadius ?? -1;
		UpdateBackgroundCornerRadius();
	}

	public override void LayoutSubviews()
	{
		// UIKit's own geometry/layout writes are not application customization of CornerRadius.
		var wasWriting = _writingButtonRadius;
		_writingButtonRadius = true;
		try
		{
			base.LayoutSubviews();
		}
		finally
		{
			_writingButtonRadius = wasWriting;
		}

		UpdateCornerRadii();
	}

	void UpdateCornerRadii()
	{
		if (_requestedRadius < 0)
			return;

		var layer = Layer;
		if (_ownsRadius)
			UpdateButtonCornerRadius(layer);

		UpdateBackgroundCornerRadius();
	}

	void UpdateButtonCornerRadius(CALayer layer)
	{
		var radius = GetClampedRadius(layer);
		if (layer.CornerRadius == radius)
			return;

		var wasWriting = _writingButtonRadius;
		_writingButtonRadius = true;
		try
		{
			layer.CornerRadius = radius;
		}
		finally
		{
			_writingButtonRadius = wasWriting;
		}
	}

	void UpdateBackgroundCornerRadius()
	{
		if (_backgroundLayer is not { } background)
			return;

		if (background.SuperLayer != Layer)
		{
			_backgroundLayer = null;
			return;
		}

		if (_requestedRadius < 0)
			return;

		var radius = GetClampedRadius(background);
		if (radius != _lastBackgroundRadius && (_lastBackgroundRadius < 0 || background.CornerRadius == _lastBackgroundRadius))
		{
			background.CornerRadius = radius;
			_lastBackgroundRadius = radius;
		}
	}

	NFloat GetClampedRadius(CALayer layer)
	{
		var bounds = layer.Bounds;
		// An oversized radius can make a clipped button or background disappear on Apple platforms.
		return bounds.Width > 0 && bounds.Height > 0
			? (NFloat)Math.Min(_requestedRadius, Math.Min(bounds.Width, bounds.Height) / 2)
			: (NFloat)_requestedRadius;
	}

	void OnRadiusChanged()
	{
		if (!_writingButtonRadius)
			_ownsRadius = false;
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
			_radiusObservation.Dispose();

		base.Dispose(disposing);
	}
}
