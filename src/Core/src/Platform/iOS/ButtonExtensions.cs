using System;
using System.Runtime.CompilerServices;
using Foundation;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Platform
{
	public static class ButtonExtensions
	{
		public const double AlmostZero = 0.00001;

		static readonly ConditionalWeakTable<UIButton, StrongBox<ButtonCornerMaskExtensions.NativeBorder>> s_nativeBorders = new();

		// Capture before the first mapped stroke or mask overwrites the layer, not when switching to a mask later.
		static ButtonCornerMaskExtensions.NativeBorder GetOrCaptureNativeBorder(this UIButton button) =>
			s_nativeBorders.GetValue(button, static view => new(new(view.Layer.BorderWidth, view.Layer.BorderColor))).Value;

		internal static void UpdateCornerMask(this UIButton button, IButtonStroke stroke) =>
			button.UpdateCornerMask(stroke, default, button.GetOrCaptureNativeBorder());

		public static void UpdateStrokeColor(this UIButton platformButton, IButtonStroke buttonStroke)
		{
			// Differing corner radii draw the stroke through a mask layer instead of the layer border.
			if (platformButton.UpdateCornerMaskStroke(buttonStroke))
				return;

			if (buttonStroke.StrokeColor is not null)
			{
				platformButton.GetOrCaptureNativeBorder();
				platformButton.Layer.BorderColor = buttonStroke.StrokeColor.ToCGColor();
			}
		}

		public static void UpdateStrokeThickness(this UIButton platformButton, IButtonStroke buttonStroke)
		{
			if (platformButton.UpdateCornerMaskStroke(buttonStroke))
				return;

			if (buttonStroke.StrokeThickness >= 0)
			{
				platformButton.GetOrCaptureNativeBorder();
				platformButton.Layer.BorderWidth = (float)buttonStroke.StrokeThickness;
			}
		}

		public static void UpdateCornerRadius(this UIButton platformButton, IButtonStroke buttonStroke)
		{
			if (platformButton.UpdateUniformCornerRadius(buttonStroke))
				platformButton.Layer.CornerRadius = (nfloat)buttonStroke.CornerRadius.TopLeft;
		}

		/// <summary>
		/// Updates the corner radius and reports whether the button switched between a single layer radius
		/// and a corner mask, which changes how a framework gradient background must be shaped.
		/// </summary>
		internal static bool UpdateCornerRadiusAndDetectMaskChange(this UIButton platformButton, IButtonStroke buttonStroke)
		{
			var hadMask = platformButton.HasCornerMask();
			platformButton.UpdateCornerRadius(buttonStroke);
			return hadMask != platformButton.HasCornerMask();
		}

		/// <summary>
		/// Draws differing corner radii through a mask, or removes a mask that is no longer needed and
		/// reapplies the stroke to the layer border.
		/// </summary>
		/// <returns>
		/// <see langword="true"/> when the corners are uniform and set, so the caller should apply
		/// <see cref="CornerRadius.TopLeft"/> to the layer as the single radius.
		/// </returns>
		internal static bool UpdateUniformCornerRadius(this UIButton platformButton, IButtonStroke buttonStroke)
		{
			var hadMask = platformButton.HasCornerMask();
			if (!buttonStroke.CornerRadius.IsUniformOrPlatformDefault())
			{
				platformButton.UpdateCornerMask(buttonStroke);
				return false;
			}

			if (hadMask)
			{
				platformButton.RemoveCornerMask();
				// Removing the mask restored the native defaults; reapply any explicit stroke.
				platformButton.UpdateStrokeColor(buttonStroke);
				platformButton.UpdateStrokeThickness(buttonStroke);
			}

			return buttonStroke.CornerRadius.TopLeft >= 0;
		}

		public static void UpdateText(this UIButton platformButton, IText button) =>
			platformButton.SetTitle(button.Text, UIControlState.Normal);

		public static void UpdateTextColor(this UIButton platformButton, ITextStyle button)
		{
			if (button.TextColor is null)
			{
				// Only clear explicit overrides when attached to a window.
				// Skipping during initial render prevents clearing Appearance-proxy colors.
				if (platformButton.Window is UIWindow window)
				{
					platformButton.SetTitleColor(null, UIControlState.Normal);
					platformButton.SetTitleColor(null, UIControlState.Highlighted);
					platformButton.SetTitleColor(null, UIControlState.Disabled);
					platformButton.TintColor = window.TintColor;
				}

				UpdateAttributedTitleColor(platformButton, null);
				return;
			}

			var color = button.TextColor.ToPlatform();

			platformButton.SetTitleColor(color, UIControlState.Normal);
			platformButton.SetTitleColor(color, UIControlState.Highlighted);
			platformButton.SetTitleColor(color, UIControlState.Disabled);
			platformButton.TintColor = color;

			UpdateAttributedTitleColor(platformButton, color);
		}

		static void UpdateAttributedTitleColor(UIButton platformButton, UIKit.UIColor? color)
		{
			var attributedTitle = platformButton.GetAttributedTitle(UIControlState.Normal);
			if (attributedTitle is null || attributedTitle.Length == 0)
				return;

			var mutable = new NSMutableAttributedString(attributedTitle);

			if (color is null)
			{
				mutable.RemoveAttribute(UIStringAttributeKey.ForegroundColor, new NSRange(0, mutable.Length));
			}
			else
			{
				mutable.AddAttribute(UIStringAttributeKey.ForegroundColor, color, new NSRange(0, mutable.Length));
			}

			platformButton.SetAttributedTitle(mutable, UIControlState.Normal);
		}

		static void UpdateAttributedTitleFont(UIButton platformButton, UIFont font)
		{
			var attributedTitle = platformButton.GetAttributedTitle(UIControlState.Normal);
			if (attributedTitle is null || attributedTitle.Length == 0)
				return;

			var mutable = new NSMutableAttributedString(attributedTitle);
			mutable.AddAttribute(UIStringAttributeKey.Font, font, new NSRange(0, mutable.Length));

			platformButton.SetAttributedTitle(mutable, UIControlState.Normal);
		}

		public static void UpdateBackground(this UIButton platformButton, Graphics.Paint? paint)
			=> UpdateBackground(platformButton, paint, null);

		internal static void UpdateBackground(this UIButton platformButton, Graphics.Paint? paint, IButtonStroke? stroke)
		{
			// Remove previous background gradient layer if any.
			// Safe to call unconditionally even when Window is null (initial-render path): at that
			// point MAUI has not yet inserted a named gradient layer, so this is a no-op.
			// Running it before the Window/paint guard ensures any previously-applied gradient is
			// cleaned up regardless of the new paint value.
			platformButton.RemoveBackgroundLayer();

			if (paint.IsNullOrEmpty())
			{
				// Only reset to UIColor.Clear when the button is already attached to a window.
				// During initial property mapping (ConnectHandler), Window is null because the view
				// hasn't been added to the hierarchy yet — skipping here preserves native BackgroundColor
				// set by custom UIButton subclasses. Once live on screen, null means a VisualState
				// transition back to Normal, so we do reset. Mirrors the same guard in UpdateTextColor.
				if (platformButton.Window is not null)
				{
					platformButton.BackgroundColor = UIColor.Clear;
				}
				return;
			}

			// Delegate to the standard view background update
			ViewExtensions.UpdateBackground(platformButton, paint, stroke);
		}

		public static void UpdateCharacterSpacing(this UIButton platformButton, ITextStyle textStyle)
		{
			var attributedText = platformButton?.TitleLabel.AttributedText?.WithCharacterSpacing(textStyle.CharacterSpacing);
			if (textStyle.TextColor != null)
				attributedText = attributedText?.WithTextColor(textStyle.TextColor);

			platformButton?.SetAttributedTitle(attributedText, UIControlState.Normal);
		}

		public static void UpdateFont(this UIButton platformButton, ITextStyle textStyle, IFontManager fontManager)
		{
			platformButton.TitleLabel.UpdateFont(textStyle, fontManager, UIFont.ButtonFontSize);

			// UIButton renders the attributed title (set by CharacterSpacing) instead of TitleLabel.Font
			UpdateAttributedTitleFont(platformButton, platformButton.TitleLabel.Font);
		}

		public static void UpdatePadding(this UIButton platformButton, IButton button, Thickness? defaultPadding = null) =>
			UpdatePadding(platformButton, button.Padding, defaultPadding);

		public static void UpdatePadding(this UIButton platformButton, Thickness padding, Thickness? defaultPadding = null)
		{
			if (padding.IsNaN)
				padding = defaultPadding ?? Thickness.Zero;

			// While a corner mask draws the border, the layer border is cleared but the stroke still needs room.
			int additionalPadding = (int)platformButton.GetEffectiveBorderWidth();
			padding = new Thickness(padding.Left + additionalPadding, padding.Top + additionalPadding, padding.Right + additionalPadding, padding.Bottom + additionalPadding);

			// top and bottom insets reset to a "default" if they are exactly 0
			// however, internally they are floor-ed, so there is no actual fractions
			var top = padding.Top;
			if (top == 0.0)
				top = AlmostZero;
			var bottom = padding.Bottom;
			if (bottom == 0.0)
				bottom = AlmostZero;

			// The downside of using the ContentEdgeInsets is that in non-UIButtonConfiguration instances, it will truncate the title for buttons with images on top or bottom more than necessary.
#pragma warning disable CA1416 // TODO: 'UIButton.ContentEdgeInsets' is unsupported on: 'ios' 15.0 and later.
#pragma warning disable CA1422 // Validate platform compatibility
			platformButton.ContentEdgeInsets = new UIEdgeInsets(
				(float)top,
				(float)padding.Left,
				(float)bottom,
				(float)padding.Right);
#pragma warning restore CA1422 // Validate platform compatibility
#pragma warning restore CA1416
		}

		internal static void UpdateContentEdgeInsets(this UIButton platformButton, IButton button, Thickness? defaultPadding = null) =>
			UpdateContentEdgeInsets(platformButton, button.Padding, defaultPadding);

		internal static void UpdateContentEdgeInsets(this UIButton platformButton, Thickness padding, Thickness? defaultPadding = null)
		{
			// top and bottom insets reset to a "default" if they are exactly 0
			// however, internally they are floor-ed, so there is no actual fractions
			var top = padding.Top;
			if (top == 0.0)
				top = AlmostZero;
			var bottom = padding.Bottom;
			if (bottom == 0.0)
				bottom = AlmostZero;

#pragma warning disable CA1416 // TODO: 'UIButton.ContentEdgeInsets' is unsupported on: 'ios' 15.0 and later.
#pragma warning disable CA1422 // Validate platform compatibility
			platformButton.ContentEdgeInsets = new UIEdgeInsets(
				(float)top,
				(float)padding.Left,
				(float)bottom,
				(float)padding.Right);
#pragma warning restore CA1422 // Validate platform compatibility
#pragma warning restore CA1416
		}
	}
}