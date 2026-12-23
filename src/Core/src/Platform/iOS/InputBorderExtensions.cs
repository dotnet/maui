using System;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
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
		internal static bool UpdateInputBorder(this UIView platformView, IView view)
		{
			States.TryGetValue(platformView, out var state);

			if (view is not IInputBorder border || !border.HasCustomBorder())
			{
				if (state is not null)
					platformView.RemoveInputBorder(state);

				return false;
			}

			if (state is null)
			{
				state = new InputBorderState();

				if (platformView is UITextField textField)
				{
					state.OriginalBorderStyle = textField.BorderStyle;
					textField.BorderStyle = UITextBorderStyle.None;
				}

				States.AddOrUpdate(platformView, state);
			}

			// Other code paths (e.g. image backgrounds) may have removed the background layer.
			if (state.Layer is null || state.Layer.SuperLayer != platformView.Layer)
			{
				state.Layer = new MauiCALayer
				{
					Name = ViewExtensions.BackgroundLayerName
				};

				platformView.InsertBackgroundLayer(state.Layer, 0);
			}

			var defaultCornerRadius = state.OriginalBorderStyle == UITextBorderStyle.RoundedRect
				? RoundedRectCornerRadius
				: 0d;

			var thickness = border.GetEffectiveStrokeThickness();
			var stroke = border.GetStroke() ?? new SolidPaint(UIColor.OpaqueSeparator.ToColor() ?? Colors.LightGray);

			// MauiCALayer only keeps a weak reference to its shape, so the state keeps it alive.
			state.Shape = new InputBorderShape(border.GetEffectiveCornerRadius(defaultCornerRadius));

			platformView.BackgroundColor = UIColor.Clear;

			state.Layer.SetBackground(view.Background.IsNullOrEmpty() ? new SolidPaint(Colors.Transparent) : view.Background);
			state.Layer.SetBorderBrush(stroke);
			state.Layer.SetBorderWidth(thickness);
			state.Layer.SetBorderShape(state.Shape);
			state.Layer.SetNeedsDisplay();

			if (platformView is IInputBorderTextField borderTextField)
			{
				// Keep the text where the rounded-rect style had it, and clear of the stroke.
				var nativeInset = state.OriginalBorderStyle == UITextBorderStyle.RoundedRect ? RoundedRectHorizontalTextInset : 0d;
				var horizontal = (nfloat)(nativeInset + thickness);
				borderTextField.UpdateInputBorder(state.Shape, new UIEdgeInsets(0, horizontal, 0, horizontal));
			}

			return true;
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
