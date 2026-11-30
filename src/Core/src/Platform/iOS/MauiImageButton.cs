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
	readonly KeyValueObservation _boundsObservation;
	KeyValueObservation? _backgroundRadiusObservation;
	KeyValueObservation? _backgroundBoundsObservation;
	[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The button already owns its background sublayer; removal clears this reference.")]
	CALayer? _backgroundLayer;

	internal MauiImageButton() : base(UIButtonType.System)
	{
		_radiusObservation = KeyValueObservation.ObserveCornerRadius(Layer, OnRadiusChanged);
		// The System button factory returns a native UIKit button, so managed
		// LayoutSubviews overrides cannot be used to observe its geometry.
		_boundsObservation = KeyValueObservation.ObserveBounds(Layer, UpdateCornerRadii);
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
		_backgroundBoundsObservation?.Dispose();
		SetBackgroundRemovalCallback(_backgroundLayer, null);
		_backgroundLayer = layer;
		_ownsBackgroundRadius = layer is not null;
		_backgroundRadiusObservation = layer is null ? null : KeyValueObservation.ObserveCornerRadius(layer, OnBackgroundRadiusChanged);
		// The layer auto-sizes separately; observe its final bounds rather than
		// relying on the order of the button layer's bounds observers.
		_backgroundBoundsObservation = layer is null ? null : KeyValueObservation.ObserveBounds(layer, UpdateBackgroundCornerRadius);
		if (layer is not null)
		{
			// A retained background layer must not keep its owning button alive.
			var owner = new WeakReference<MauiImageButton>(this);
			SetBackgroundRemovalCallback(layer, () =>
			{
				if (owner.TryGetTarget(out var button))
					button.SetBackgroundLayer(null);
			});
		}
		UpdateBackgroundCornerRadius();
	}

	static void SetBackgroundRemovalCallback(CALayer? layer, Action? callback)
	{
		if (layer is StaticCAGradientLayer gradient)
			gradient.Detached = callback;
		else if (layer is StaticCALayer image)
			image.Detached = callback;
	}

	void UpdateCornerRadii()
	{
		if (_requestedRadius >= 0 && _ownsRadius)
			UpdateButtonCornerRadius(Layer);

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

		// Stock gradients rely on the button for clipping. If a custom mapper enables
		// clipping on the gradient itself, leave its radius alone even if it wasn't reassigned.
		if (background is StaticCAGradientLayer && background.MasksToBounds)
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
			_boundsObservation.Dispose();
			_radiusObservation.Dispose();
			SetBackgroundLayer(null);
		}

		base.Dispose(disposing);
	}
}
