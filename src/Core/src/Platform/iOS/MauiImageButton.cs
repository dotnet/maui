using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using CoreAnimation;
using UIKit;

namespace Microsoft.Maui.Platform;

internal sealed class MauiImageButton : UIButton
{
	internal const string KeepMappedGradientRadiusSwitch = "Microsoft.Maui.ImageButton.KeepMappedGradientRadius";
	readonly bool _keepMappedGradientRadius = AppContext.TryGetSwitch(KeepMappedGradientRadiusSwitch, out var enabled) && enabled;
	int _requestedRadius = -1;
	bool _ownsRadius = true;
	bool _writingButtonRadius;
	bool _expectingButtonRadiusNotification;
	NFloat _buttonRadiusBeingWritten;
	uint _buttonRadiusWriteVersion;
	bool _reclampButtonAfterWrite;
	bool _ownsBackgroundRadius;
	int _backgroundRequestedRadius = -1;
	(int Request, NFloat Radius)? _initialBackgroundRadius;
	NFloat? _independentBackgroundRadius;
	bool _writingBackgroundRadius;
	bool _expectingBackgroundRadiusNotification;
	NFloat _backgroundRadiusBeingWritten;
	bool _reclampBackgroundAfterWrite;
	int _cornerRadiusMappingDepth;
	bool _clampAfterMapping;
	bool _finalizeBackgroundAfterMapping;
	bool _suspendedClamp;
	int _backgroundMappingDepth;
	[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The outer layer is retained only during synchronous mapper dispatch.")]
	CALayer? _suspendedBackgroundLayer;
	readonly KeyValueObservation _radiusObservation;
	KeyValueObservation? _boundsObservation;
	KeyValueObservation? _backgroundRadiusObservation;
	KeyValueObservation? _backgroundBoundsObservation;
	[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The button already owns its background sublayer; removal clears this reference.")]
	CALayer? _backgroundLayer;

	internal MauiImageButton() : base(UIButtonType.System)
	{
		_radiusObservation = KeyValueObservation.ObserveCornerRadius(Layer, OnRadiusChanging, beforeChange: true);
	}

	// The System button factory returns a native UIKit button; a managed LayoutSubviews
	// override cannot observe its geometry.
	void EnsureBoundsObservation()
	{
		if (_boundsObservation is null && Handle != IntPtr.Zero)
			_boundsObservation = KeyValueObservation.ObserveBounds(Layer, UpdateCornerRadii);
	}

	void EnsureBackgroundBoundsObservation(CALayer background)
	{
		if (_backgroundBoundsObservation is not null)
			return;

		// The layer auto-sizes separately; observe its final bounds rather than
		// relying on the order of the button layer's bounds observers.
		_backgroundBoundsObservation = KeyValueObservation.ObserveBounds(background, UpdateBackgroundCornerRadius);
		EnsureBoundsObservation();
	}

	internal void SetCornerRadius(int radius)
	{
		// A bare public mapper call is a native assignment, not a managed mapping.
		if (_cornerRadiusMappingDepth == 0)
		{
			if (radius >= 0)
			{
				_ownsRadius = false;
				Layer.CornerRadius = radius;
			}

			return;
		}

		_requestedRadius = radius;
		if (!_keepMappedGradientRadius)
			_backgroundRequestedRadius = radius;
		_ownsRadius = true;
		if (radius >= 0 && Handle != IntPtr.Zero)
		{
			EnsureBoundsObservation();
			_clampAfterMapping = true;
			// A managed mapping historically assigned the radius even when unchanged,
			// so native observers have an opportunity to apply their own radius.
			WriteButtonCornerRadius(Layer, radius, fromMapping: true);
		}
		else
		{
			// No clamp is pending, but the initial background radius must still be
			// finalized after the callbacks in this mapping scope have run.
			_finalizeBackgroundAfterMapping = true;
			UpdateCornerRadii();
		}
	}

	internal void BeginCornerRadiusMapping() => _cornerRadiusMappingDepth++;

	internal void EndCornerRadiusMapping()
	{
		if (--_cornerRadiusMappingDepth != 0 || !(_clampAfterMapping || _finalizeBackgroundAfterMapping))
			return;

		_finalizeBackgroundAfterMapping = false;
		// A conditional Background callback can leave the initial radius untouched,
		// so there is no native write to observe. Preserve it only at initial mapping,
		// including a default (negative) request that leaves the radius unclamped.
		if (!_ownsRadius && _initialBackgroundRadius is { } initial && initial.Request == _requestedRadius)
			_independentBackgroundRadius ??= initial.Radius;
		_initialBackgroundRadius = null;

		if (_clampAfterMapping)
		{
			_clampAfterMapping = false;
			var suspended = _suspendedClamp;
			_suspendedClamp = false;
			try
			{
				UpdateCornerRadii();
			}
			finally
			{
				_suspendedClamp = suspended;
			}
		}
	}

	internal (int RadiusDepth, bool PendingClamp, bool PendingFinalize, bool SuspendedClamp, int BackgroundDepth, CALayer? SuspendedBackgroundLayer) SuspendRadiusMappings()
	{
		var state = (_cornerRadiusMappingDepth, _clampAfterMapping, _finalizeBackgroundAfterMapping, _suspendedClamp, _backgroundMappingDepth, _suspendedBackgroundLayer);
		_suspendedClamp |= _clampAfterMapping;
		_cornerRadiusMappingDepth = 0;
		_clampAfterMapping = false;
		_finalizeBackgroundAfterMapping = false;
		// Nested dispatch can finalize a replacement, but must not clamp the outer callback's layer.
		if (_backgroundMappingDepth != 0)
			_suspendedBackgroundLayer = _backgroundLayer;
		_backgroundMappingDepth = 0;
		return state;
	}

	internal void RestoreRadiusMappings((int RadiusDepth, bool PendingClamp, bool PendingFinalize, bool SuspendedClamp, int BackgroundDepth, CALayer? SuspendedBackgroundLayer) state)
	{
		_cornerRadiusMappingDepth = state.RadiusDepth;
		_clampAfterMapping = state.PendingClamp;
		_finalizeBackgroundAfterMapping = state.PendingFinalize;
		_suspendedClamp = state.SuspendedClamp;
		_backgroundMappingDepth = state.BackgroundDepth;
		_suspendedBackgroundLayer = state.SuspendedBackgroundLayer;
	}

	internal void BeginBackgroundMapping() => _backgroundMappingDepth++;

	internal void EndBackgroundMapping()
	{
		if (--_backgroundMappingDepth == 0 && Handle != IntPtr.Zero
			&& _backgroundRequestedRadius == _requestedRadius)
			UpdateBackgroundCornerRadius(finishingBackgroundMapping: true);
	}

	internal void TrackMappedBackgroundLayer(CALayer layer, int requestedRadius)
	{
		// A standalone helper call has no mapper scope in which to finalize the radius
		// after the caller applies its native customizations.
		if (_backgroundMappingDepth != 0)
			SetBackgroundLayer(layer, requestedRadius);
	}

	internal void SetBackgroundLayer(CALayer? layer, int requestedRadius = -1)
	{
		_backgroundRadiusObservation?.Dispose();
		_backgroundBoundsObservation?.Dispose();
		_backgroundBoundsObservation = null;
		SetBackgroundRemovalCallback(_backgroundLayer, null);
		_backgroundLayer = layer;
		_writingBackgroundRadius = false;
		_expectingBackgroundRadiusNotification = false;
		_reclampBackgroundAfterWrite = false;
		_ownsBackgroundRadius = layer is not null;
		_backgroundRequestedRadius = requestedRadius;
		_initialBackgroundRadius = layer is null ? null : (requestedRadius, layer.CornerRadius);
		// If the app already owns the button radius, keep the gradient's own radius from Background mapping.
		_independentBackgroundRadius = _ownsRadius ? null : layer?.CornerRadius;
		_backgroundRadiusObservation = layer is null ? null : KeyValueObservation.ObserveCornerRadius(layer, OnBackgroundRadiusChanging, beforeChange: true);
		if (layer is not null)
		{
			if (requestedRadius >= 0)
				EnsureBackgroundBoundsObservation(layer);

			// A retained background layer must not keep its owning button alive.
			var owner = new WeakReference<MauiImageButton>(this);
			SetBackgroundRemovalCallback(layer, () =>
			{
				if (owner.TryGetTarget(out var button))
					button.SetBackgroundLayer(null);
			});
		}
		// If Background precedes CornerRadius (including handler reuse), leave the
		// incoming stroke value visible to callbacks, not the previous view's request.
		if (requestedRadius == _requestedRadius)
			UpdateBackgroundCornerRadius();
	}

	static void SetBackgroundRemovalCallback(CALayer? layer, Action? callback)
	{
		if (layer is StaticCAGradientLayer gradient)
			gradient.Detached = callback;
	}

	void UpdateCornerRadii()
	{
		if (Handle == IntPtr.Zero)
			return;

		UpdateButtonCornerRadius();
		UpdateBackgroundCornerRadius();
	}

	void UpdateButtonCornerRadius()
	{
		if (Handle == IntPtr.Zero || _clampAfterMapping || _suspendedClamp || _requestedRadius < 0 || !_ownsRadius)
			return;

		var layer = Layer;
		// A prior notification can resize the layer before the setter stores its
		// new radius. Recompute from the final bounds after the write completes.
		if (_writingButtonRadius && layer.CornerRadius != _buttonRadiusBeingWritten)
		{
			_reclampButtonAfterWrite = true;
			return;
		}

		WriteButtonCornerRadius(layer, layer.MasksToBounds ? GetClampedRadius(layer, _requestedRadius) : (NFloat)_requestedRadius);
	}

	void WriteButtonCornerRadius(CALayer layer, NFloat radius, bool fromMapping = false)
	{
		if (layer.CornerRadius == radius && (!fromMapping || _writingButtonRadius))
			return;

		var wasWriting = _writingButtonRadius;
		var wasExpectingNotification = _expectingButtonRadiusNotification;
		if (!wasWriting)
			_reclampButtonAfterWrite = false;
		_writingButtonRadius = true;
		_expectingButtonRadiusNotification = true;
		_buttonRadiusBeingWritten = radius;
		var version = ++_buttonRadiusWriteVersion;
		try
		{
			layer.CornerRadius = radius;
			if (layer.Handle != IntPtr.Zero)
			{
				var committed = layer.CornerRadius;
				if (committed != _buttonRadiusBeingWritten && committed != radius)
					_ownsRadius = false;
				// A prior callback can map a newer request before this setter stores
				// its own value. Reconcile only after the outer setter returns.
				else if (version != _buttonRadiusWriteVersion && committed != _buttonRadiusBeingWritten)
					_reclampButtonAfterWrite = true;
			}
		}
		finally
		{
			_writingButtonRadius = wasWriting;
			_expectingButtonRadiusNotification = wasExpectingNotification;
		}

		if (!wasWriting && _reclampButtonAfterWrite)
		{
			_reclampButtonAfterWrite = false;
			UpdateButtonCornerRadius();
		}
	}

	void UpdateBackgroundCornerRadius() => UpdateBackgroundCornerRadius(finishingBackgroundMapping: false);

	void UpdateBackgroundCornerRadius(bool finishingBackgroundMapping)
	{
		if (_backgroundLayer is not { } background)
			return;

		if (background.Handle == IntPtr.Zero || background.SuperLayer != Layer)
		{
			SetBackgroundLayer(null);
			return;
		}

		// Expose the stock radius until Background callbacks have had the chance to write their own.
		if (_backgroundRequestedRadius < 0 || !_ownsBackgroundRadius || _clampAfterMapping
			|| _backgroundMappingDepth != 0 || ReferenceEquals(_suspendedBackgroundLayer, background))
			return;

		// Clipping can be turned off later without another radius mapping.
		EnsureBackgroundBoundsObservation(background);

		// During nested Background finalization, replay geometry with the same
		// permission once the setter returns instead of clamping the outer scope.
		var clampSuspended = _suspendedClamp && !finishingBackgroundMapping;
		if (_writingBackgroundRadius && (clampSuspended || background.CornerRadius != _backgroundRadiusBeingWritten))
		{
			_reclampBackgroundAfterWrite = true;
			return;
		}

		// Stock backgrounds rely on the button for clipping. Enabling clipping on
		// the background opts out of radius updates even without a CornerRadius write.
		if (clampSuspended || background.MasksToBounds)
			return;

		var radius = GetClampedRadius(background, !_ownsRadius && _independentBackgroundRadius is { } independentRadius
			? independentRadius : (NFloat)_backgroundRequestedRadius);
		if (background.CornerRadius == radius)
			return;

		var wasWriting = _writingBackgroundRadius;
		var wasExpectingNotification = _expectingBackgroundRadiusNotification;
		if (!wasWriting)
			_reclampBackgroundAfterWrite = false;
		_writingBackgroundRadius = true;
		_expectingBackgroundRadiusNotification = true;
		_backgroundRadiusBeingWritten = radius;
		try
		{
			background.CornerRadius = radius;
			if (ReferenceEquals(_backgroundLayer, background) &&
				background.Handle != IntPtr.Zero && background.CornerRadius != _backgroundRadiusBeingWritten)
				_ownsBackgroundRadius = false;
		}
		finally
		{
			if (ReferenceEquals(_backgroundLayer, background))
			{
				_writingBackgroundRadius = wasWriting;
				_expectingBackgroundRadiusNotification = wasExpectingNotification;
			}
		}

		if (!wasWriting && ReferenceEquals(_backgroundLayer, background) && _reclampBackgroundAfterWrite)
		{
			_reclampBackgroundAfterWrite = false;
			UpdateBackgroundCornerRadius(finishingBackgroundMapping);
		}
	}

	static NFloat GetClampedRadius(CALayer layer, NFloat requestedRadius)
	{
		var bounds = layer.Bounds;
		// An oversized radius can make a clipped button or background disappear on Apple platforms.
		return bounds.Width > 0 && bounds.Height > 0
			? (NFloat)Math.Min((double)requestedRadius, Math.Min(bounds.Width, bounds.Height) / 2)
			: requestedRadius;
	}

	// Consume the framework notification before after-change observers run. A
	// subsequent assignment is native-owned even if it writes the same value.
	void OnRadiusChanging()
	{
		if (_expectingButtonRadiusNotification)
			_expectingButtonRadiusNotification = false;
		else
			_ownsRadius = false;
	}

	void OnBackgroundRadiusChanging()
	{
		if (_expectingBackgroundRadiusNotification)
			_expectingBackgroundRadiusNotification = false;
		else
			_ownsBackgroundRadius = false;
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_boundsObservation?.Dispose();
			_boundsObservation = null;
			_radiusObservation.Dispose();
			SetBackgroundLayer(null);
		}

		base.Dispose(disposing);
	}
}
