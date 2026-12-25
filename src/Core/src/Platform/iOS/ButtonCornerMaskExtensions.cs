using System;
using System.Runtime.CompilerServices;
using CoreAnimation;
using CoreGraphics;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using UIKit;

namespace Microsoft.Maui.Platform;

/// <summary>
/// Draws buttons whose corners have different radii.
/// </summary>
/// <remarks>
/// <see cref="CALayer.CornerRadius"/> only takes a single radius, so when the corners differ the
/// button's layer is clipped by a shape mask, and its border is drawn by a shape sublayer that follows
/// the same path. Uniform radii never use this, so they keep the native layer border exactly as before.
/// </remarks>
internal static class ButtonCornerMaskExtensions
{
	const string MaskLayerName = "MauiButtonCornerMask";
	const string StrokeLayerName = "MauiButtonCornerStroke";

	// Keeps the border above the button's title and image layers.
	const float StrokeLayerZPosition = 10000;

	// Keyed on the view, which its handler keeps alive: the managed wrapper of a plain CALayer
	// can be collected and recreated, which would lose track of a mask still attached natively.
	static readonly ConditionalWeakTable<UIView, CornerMaskState> s_states = new();

	/// <summary>Whether the button currently draws its shape and stroke through a corner mask.</summary>
	internal static bool HasCornerMask(this UIView view) =>
		s_states.TryGetValue(view, out _);

	/// <summary>
	/// The width of the border the button currently draws: the mask's stroke while a corner mask is
	/// active (the layer border is cleared then), otherwise the layer border.
	/// </summary>
	internal static nfloat GetEffectiveBorderWidth(this UIView view) =>
		s_states.TryGetValue(view, out var state) ? state.VisibleStrokeThickness : view.Layer.BorderWidth;

	/// <summary>
	/// Applies differing corner radii through a mask, or removes a mask that is no longer needed.
	/// </summary>
	/// <param name="view">The native button.</param>
	/// <param name="stroke">The button's stroke and corner radius.</param>
	/// <param name="defaultRadius">The radius for corners that are unset (negative).</param>
	/// <param name="nativeBorder">
	/// The native border to draw for an unset stroke color or thickness. When omitted, the layer border
	/// in place when the mask is created stands in for it.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the mask now draws the button's shape and stroke, so the native
	/// layer's corner radius and border must be left alone; <see langword="false"/> when the radii are
	/// uniform, or all ask for the platform default, and the caller applies them to the layer as usual.
	/// </returns>
	internal static bool UpdateCornerMask(this UIView view, IButtonStroke stroke, nfloat defaultRadius = default, NativeBorder? nativeBorder = null)
	{
		var radius = stroke.CornerRadius;

		// Every corner unset keeps the native shape, so no mask replaces it.
		if (radius.IsUniformOrPlatformDefault())
		{
			RemoveCornerMask(view);
			return false;
		}

		var state = s_states.GetValue(view, static host => new CornerMaskState(host));
		state.Radius = radius;
		state.DefaultRadius = defaultRadius;
		state.NativeBorder = nativeBorder;
		state.UpdateStroke(stroke);
		state.UpdatePaths();
		return true;
	}

	/// <summary>Updates the mask's stroke, if there is one.</summary>
	/// <returns><see langword="true"/> when a mask draws the stroke, so the native layer border must be left alone.</returns>
	internal static bool UpdateCornerMaskStroke(this UIView view, IButtonStroke stroke)
	{
		if (!s_states.TryGetValue(view, out var state))
			return false;

		state.UpdateStroke(stroke);
		state.UpdatePaths();
		return true;
	}

	static void RemoveCornerMask(UIView view)
	{
		if (!s_states.TryGetValue(view, out var state))
			return;

		s_states.Remove(view);
		state.Detach();
	}

	/// <summary>A border the button draws when its stroke color or thickness is unset.</summary>
	internal readonly record struct NativeBorder(nfloat Width, CGColor? Color);

	sealed class CornerMaskState
	{
		readonly WeakReference<UIView> _host;
		readonly CAShapeLayer _mask = new() { Name = MaskLayerName };
		readonly CAShapeLayer _stroke = new() { Name = StrokeLayerName, FillColor = null, ZPosition = StrokeLayerZPosition };
		readonly KeyValueObservation _boundsObservation;

		// The layer border the mask stands in for, restored when the corners become uniform again.
		readonly nfloat _nativeBorderWidth;
		readonly CGColor? _nativeBorderColor;
		readonly nfloat _nativeCornerRadius;

		nfloat _strokeThickness;

		public CornerRadius Radius { get; set; }

		public nfloat DefaultRadius { get; set; }

		public NativeBorder? NativeBorder { get; set; }

		public nfloat VisibleStrokeThickness => _stroke.Hidden ? 0 : _strokeThickness;

		public CornerMaskState(UIView view)
		{
			_host = new WeakReference<UIView>(view);
			var host = view.Layer;
			_nativeBorderWidth = host.BorderWidth;
			_nativeBorderColor = host.BorderColor;
			_nativeCornerRadius = host.CornerRadius;

			// The native border would be clipped at the masked corners, so the stroke layer draws it instead.
			host.BorderWidth = 0;
			host.CornerRadius = 0;
			host.Mask = _mask;
			host.AddSublayer(_stroke);

			_boundsObservation = KeyValueObservation.ObserveBounds(host, UpdatePaths);
		}

		public void UpdateStroke(IButtonStroke stroke)
		{
			var nativeWidth = NativeBorder?.Width ?? _nativeBorderWidth;
			var nativeColor = NativeBorder is { } nativeBorder ? nativeBorder.Color : _nativeBorderColor;
			_strokeThickness = stroke.StrokeThickness >= 0 ? (nfloat)stroke.StrokeThickness : nativeWidth;
			_stroke.StrokeColor = stroke.StrokeColor?.ToCGColor() ?? nativeColor;
			_stroke.LineWidth = _strokeThickness;
			_stroke.Hidden = _strokeThickness <= 0 || _stroke.StrokeColor is null;
		}

		public void UpdatePaths()
		{
			if (!_host.TryGetTarget(out var view) || view.Handle == IntPtr.Zero)
				return;

			var bounds = view.Layer.Bounds;
			var radius = Radius.WithPlatformDefault(DefaultRadius);

			// These layers are not backed by a view, so changing them would otherwise animate.
			CATransaction.Begin();
			CATransaction.DisableActions = true;
			try
			{
				_mask.Frame = bounds;
				_stroke.Frame = bounds;

				var shape = new RectF(0, 0, (float)bounds.Width, (float)bounds.Height);
				_mask.Path = CreatePath(shape, radius, 0);

				// Like a layer border, the stroke sits inside the bounds and follows the outer corners.
				var thickness = (float)_strokeThickness;
				var inset = thickness / 2;
				var strokeShape = new RectF(inset, inset, Math.Max(0, shape.Width - thickness), Math.Max(0, shape.Height - thickness));
				_stroke.Path = CreatePath(strokeShape, radius, inset);
			}
			finally
			{
				CATransaction.Commit();
			}
		}

		public void Detach()
		{
			_boundsObservation.Dispose();
			_stroke.RemoveFromSuperLayer();

			if (!_host.TryGetTarget(out var view) || view.Handle == IntPtr.Zero)
				return;

			var host = view.Layer;
			if (host.Mask?.Handle == _mask.Handle)
				host.Mask = null;

			host.BorderWidth = _nativeBorderWidth;
			host.BorderColor = _nativeBorderColor;
			host.CornerRadius = _nativeCornerRadius;
		}

		static CGPath CreatePath(RectF bounds, CornerRadius radius, float inset)
		{
			// An oversized radius would fold the shape over itself.
			var maxRadius = Math.Max(0, Math.Min(bounds.Width, bounds.Height) / 2);

			var path = new PathF();
			path.AppendRoundedRectangle(
				bounds,
				GetCornerRadius(radius.TopLeft, inset, maxRadius),
				GetCornerRadius(radius.TopRight, inset, maxRadius),
				GetCornerRadius(radius.BottomLeft, inset, maxRadius),
				GetCornerRadius(radius.BottomRight, inset, maxRadius));

			return path.AsCGPath();
		}

		static float GetCornerRadius(double radius, float inset, float maxRadius) =>
			Math.Clamp((float)radius - inset, 0, maxRadius);
	}
}
