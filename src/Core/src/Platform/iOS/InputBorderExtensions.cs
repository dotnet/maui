using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using UIKit;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// Draws the <see cref="IInputBorder"/> border of Entry, Editor, Picker, DatePicker and TimePicker
	/// with a <see cref="MauiCALayer"/>, in place of the UITextField rounded-rect border.
	/// </summary>
	/// <remarks>
	/// The layer draws a per-corner rounded path, so it supports radii that <c>CALayer.CornerRadius</c> cannot,
	/// and it draws the background clipped to the same path. It sizes itself to the view's layer,
	/// so the path follows bounds changes.
	/// </remarks>
	internal static class InputBorderExtensions
	{
		// UITextField's RoundedRect border uses an approximately 5pt corner radius.
		const double RoundedRectCornerRadius = 5d;

		// UITextField's RoundedRect border style insets the text by about 7pt horizontally; with
		// BorderStyle.None the text touches the edges, so the custom border keeps that inset.
		const double RoundedRectHorizontalTextInset = 7d;

		// The least space between a stroke and the text above or below it.
		const double MinimumVerticalTextSpacing = 2d;

		static readonly ConditionalWeakTable<UIView, InputBorderState> States = new();

		/// <summary>
		/// Returns <see langword="true"/> when the view currently shows a MAUI drawn input border.
		/// </summary>
		internal static bool HasInputBorder(this UIView platformView) =>
			States.TryGetValue(platformView, out _);

		/// <summary>
		/// Applies (or removes) the custom border and the view's background.
		/// </summary>
		/// <returns>
		/// <see langword="true"/> when a custom border is active and the background has been applied with it;
		/// <see langword="false"/> when no border member is set, in which case the caller applies the background
		/// the usual way. Any MAUI border layer has been removed and the native border style restored by then.
		/// </returns>
		internal static bool UpdateInputBorder(this UIView platformView, IView view, UIColor? defaultBackground = null)
		{
			States.TryGetValue(platformView, out var state);

			if (view is not IInputBorder border || !border.HasCustomBorder())
			{
				if (state is not null)
				{
					platformView.RemoveInputBorder(state);
					view.InvalidateMeasure();
				}

				return false;
			}

			if (state is null)
			{
				state = new InputBorderState();

				if (platformView is UITextField textField)
				{
					state.OriginalBorderStyle = textField.BorderStyle;

					// The native border styles pad the field's height, which BorderStyle.None drops; keep that
					// padding so the field doesn't shrink (and clip its text) when the border is replaced.
					var unbounded = new CGSize(nfloat.MaxValue, nfloat.MaxValue);
					var nativeHeight = textField.SizeThatFits(unbounded).Height;
					textField.BorderStyle = UITextBorderStyle.None;
					var plainHeight = textField.SizeThatFits(unbounded).Height;

					state.NativeVerticalPadding = Math.Max(0d, (double)(nativeHeight - plainHeight) / 2d);
				}

				States.AddOrUpdate(platformView, state);
			}

			// Other code paths (e.g. image backgrounds) may have removed the background layer.
			if (state.Layer is null || state.Layer.SuperLayer != platformView.Layer)
			{
				state.Layer = new MauiCALayer
				{
					Name = ViewExtensions.BackgroundLayerName,
					NeedsDisplayOnBoundsChange = true
				};

				platformView.InsertBackgroundLayer(state.Layer, 0);
			}

			var defaultCornerRadius = state.OriginalBorderStyle == UITextBorderStyle.RoundedRect
				? RoundedRectCornerRadius
				: 0d;

			var thickness = border.GetEffectiveStrokeThickness();
			var stroke = border.GetDrawableStroke() ?? new SolidPaint(UIColor.OpaqueSeparator.ToColor() ?? Colors.LightGray);

			// MauiCALayer only keeps a weak reference to its shape, so the state keeps it alive.
			state.Shape = new InputBorderShape(border.GetEffectiveCornerRadius(defaultCornerRadius));

			platformView.BackgroundColor = UIColor.Clear;

			var background = view.Background;
			if (background.IsNullOrEmpty())
				state.Layer.SetSolidBackgroundColor(defaultBackground ?? UIColor.Clear);
			else
				state.Layer.SetBackground(OrderBackgroundGradientStops(background));
			state.Layer.SetBorderBrush(stroke);
			state.Layer.SetBorderWidth(thickness);
			state.Layer.SetBorderShape(state.Shape);
			state.Layer.SetNeedsDisplay();

			if (platformView is IInputBorderTextField borderTextField)
			{
				// Keep the text where the rounded-rect style had it, and clear of the stroke.
				var nativeInset = state.OriginalBorderStyle == UITextBorderStyle.RoundedRect ? RoundedRectHorizontalTextInset : 0d;
				var horizontal = (nfloat)(nativeInset + thickness);

				// Keep the native height, and leave room above and below the text for a thicker stroke.
				var vertical = (nfloat)(thickness > 0
					? Math.Max(state.NativeVerticalPadding, thickness + MinimumVerticalTextSpacing)
					: state.NativeVerticalPadding);

				var insets = new UIEdgeInsets(vertical, horizontal, vertical, horizontal);

				if (!insets.Equals(state.TextInsets))
				{
					state.TextInsets = insets;
					borderTextField.UpdateInputBorder(state.Shape, insets);
					view.InvalidateMeasure();
				}
				else
				{
					borderTextField.UpdateInputBorder(state.Shape, insets);
				}
			}

			return true;
		}

		static Paint OrderBackgroundGradientStops(Paint background)
		{
			if (background is not GradientPaint { GradientStops: { Length: > 1 } stops })
				return background;

			for (int i = 1; i < stops.Length; i++)
			{
				if (stops[i - 1].Offset.CompareTo(stops[i].Offset) <= 0)
					continue;

				var ordered = stops.OrderBy(static stop => stop.Offset).ToArray();
				return background switch
				{
					LinearGradientPaint linear => new LinearGradientPaint(ordered, linear.StartPoint, linear.EndPoint),
					RadialGradientPaint radial => new RadialGradientPaint(ordered, radial.Center, radial.Radius),
					_ => background
				};
			}

			return background;
		}

		static void RemoveInputBorder(this UIView platformView, InputBorderState state)
		{
			state.Layer?.RemoveFromSuperLayer();
			state.Layer?.Dispose();
			state.Layer = null;
			state.Shape = null;

			if (platformView is UITextField textField && state.OriginalBorderStyle is UITextBorderStyle borderStyle)
				textField.BorderStyle = borderStyle;

			(platformView as IInputBorderTextField)?.UpdateInputBorder(null, UIEdgeInsets.Zero);

			platformView.BackgroundColor = null;

			States.Remove(platformView);
		}

		/// <summary>
		/// Loads an image background for a control that can show an <see cref="IInputBorder"/>.
		/// </summary>
		/// <remarks>
		/// The image is applied as the view's background layer, which would replace the border layer, so a load that
		/// completes after a custom border has been turned on is dropped: the border draws the background by then.
		/// </remarks>
		internal static Task UpdateInputBackgroundImageSourceAsync(this UIView platformView, IImageSource? imageSource, IImageSourceServiceProvider? provider) =>
			platformView.UpdateBackgroundImageSourceAsync(imageSource, provider, null, () => !platformView.HasInputBorder());

		/// <summary>
		/// Insets a text rect for the custom border's text insets.
		/// </summary>
		internal static CGRect InsetForInputBorder(this CGRect bounds, UIEdgeInsets insets) =>
			insets.Equals(UIEdgeInsets.Zero) ? bounds : insets.InsetRect(bounds);

		/// <summary>
		/// Creates the keyboard focus halo that follows the custom border's shape.
		/// </summary>
		[SupportedOSPlatform("ios15.0")]
		[SupportedOSPlatform("maccatalyst15.0")]
		internal static UIFocusHaloEffect CreateInputBorderFocusHalo(this InputBorderShape shape, CGRect bounds)
		{
			var path = shape.PathForBounds(bounds.ToRectangle());
			return UIFocusHaloEffect.Create(UIBezierPath.FromPath(path.AsCGPath()));
		}

		sealed class InputBorderState
		{
			public MauiCALayer? Layer { get; set; }

			public InputBorderShape? Shape { get; set; }

			public UITextBorderStyle? OriginalBorderStyle { get; set; }

			// Half the height the native border style added to the field.
			public double NativeVerticalPadding { get; set; }

			public UIEdgeInsets TextInsets { get; set; }
		}
	}

	/// <summary>
	/// Implemented by the UITextField subclasses that keep their text clear of a custom <see cref="IInputBorder"/>.
	/// </summary>
	internal interface IInputBorderTextField
	{
		/// <summary>Sets the custom border shape (or <see langword="null"/> when there is none) and the text insets.</summary>
		void UpdateInputBorder(InputBorderShape? shape, UIEdgeInsets textInsets);
	}
}
