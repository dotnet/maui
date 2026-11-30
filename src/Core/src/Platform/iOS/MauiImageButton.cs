using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using CoreAnimation;
using UIKit;

namespace Microsoft.Maui.Platform;

internal sealed class MauiImageButton : UIButton
{
	int _requestedRadius = -1;
	bool _ownsRadius = true;
	bool _writingButtonRadius;
	bool _ownsBackgroundRadius;
	bool _writingBackgroundRadius;
	readonly KeyValueObservation _radiusObservation;
	KeyValueObservation? _backgroundRadiusObservation;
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
		_backgroundRadiusObservation?.Dispose();
		_backgroundLayer = layer;
		_ownsBackgroundRadius = layer is not null;
		_backgroundRadiusObservation = layer is null ? null : KeyValueObservation.ObserveCornerRadius(layer, OnBackgroundRadiusChanged);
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
		if (_requestedRadius >= 0 && _ownsRadius)
			UpdateButtonCornerRadius(Layer);

		// Still release a detached background when the requested radius is the native default.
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

		if (background.Handle == IntPtr.Zero || background.SuperLayer != Layer)
		{
			SetBackgroundLayer(null);
			return;
		}

		if (_requestedRadius < 0 || !_ownsBackgroundRadius)
			return;

		var radius = GetClampedRadius(background);
		if (background.CornerRadius == radius)
			return;

		var wasWriting = _writingBackgroundRadius;
		_writingBackgroundRadius = true;
		try
		{
			background.CornerRadius = radius;
		}
		finally
		{
			_writingBackgroundRadius = wasWriting;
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

	void OnBackgroundRadiusChanged()
	{
		if (!_writingBackgroundRadius)
			_ownsBackgroundRadius = false;
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_radiusObservation.Dispose();
			_backgroundRadiusObservation?.Dispose();
		}

		base.Dispose(disposing);
	}
}
