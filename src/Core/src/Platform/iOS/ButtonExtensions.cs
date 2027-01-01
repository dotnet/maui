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

		public static void UpdateText(this UIButton platformButton, IText button)
		{
			platformButton.SetTitle(button.Text, UIControlState.Normal);
			platformButton.ApplyPendingConfigurationUpdate();
		}

		/// <summary>
		/// Applies pending title changes to the <see cref="UIButtonConfiguration"/> immediately.
		/// </summary>
		/// <remarks>
		/// Buttons with a configuration defer title updates until the next layout pass, so the button would otherwise be measured with stale content.
		/// </remarks>
		internal static void ApplyPendingConfigurationUpdate(this UIButton platformButton)
		{
			if (platformButton.Configuration is not null)
				platformButton.UpdateConfiguration();
		}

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
			var text = platformButton?.TitleLabel.AttributedText;
			if (platformButton?.Configuration is not null)
			{
				// The configured button may not have laid out its label for the current title yet.
				var title = platformButton.CurrentTitle;
				text = platformButton.CurrentAttributedTitle;
				if (text?.Value != title)
				{
					text = string.IsNullOrEmpty(title) ? null :
						new NSAttributedString(title, new UIStringAttributes { Font = platformButton.TitleLabel.Font });
				}
			}

			var attributedText = text?.WithCharacterSpacing(textStyle.CharacterSpacing);
			if (textStyle.TextColor != null)
				attributedText = attributedText?.WithTextColor(textStyle.TextColor);

			platformButton?.SetAttributedTitle(attributedText, UIControlState.Normal);
			platformButton?.ApplyPendingConfigurationUpdate();
		}

		public static void UpdateFont(this UIButton platformButton, ITextStyle textStyle, IFontManager fontManager)
		{
			platformButton.TitleLabel.UpdateFont(textStyle, fontManager, UIFont.ButtonFontSize);
			var font = platformButton.TitleLabel.Font;

			// Buttons with a UIButtonConfiguration ignore TitleLabel.Font, the font must be applied through the configuration.
			platformButton.UpdateConfigurationFont(font);

			// UIButton renders the attributed title (set by CharacterSpacing) instead of TitleLabel.Font
			UpdateAttributedTitleFont(platformButton, font);

			platformButton.ApplyPendingConfigurationUpdate();
		}

		internal static void UpdateConfigurationFont(this UIButton platformButton, UIFont font)
		{
			if (platformButton.Configuration is not { } config)
				return;

			config.TitleTextAttributesTransformer = (attributes) =>
			{
				var updatedAttributes = new UIStringAttributes((NSMutableDictionary)attributes.MutableCopy()) { Font = font };
				return updatedAttributes.Dictionary;
			};

			platformButton.Configuration = config;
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

			if (platformButton.Configuration is not null)
				platformButton.UpdateContentLayout(padding);
			else
				platformButton.UpdateContentEdgeInsets(padding);
		}

		internal static void UpdateContentEdgeInsets(this UIButton platformButton, Thickness padding)
		{
#pragma warning disable CA1416, CA1422
			platformButton.ContentEdgeInsets = new UIEdgeInsets(
				(float)(padding.Top == 0 ? AlmostZero : padding.Top),
				(float)padding.Left,
				(float)(padding.Bottom == 0 ? AlmostZero : padding.Bottom),
				(float)padding.Right);
#pragma warning restore CA1416, CA1422
		}

		internal static UIButtonConfiguration CreateDefaultConfiguration()
		{
			var config = UIButtonConfiguration.PlainButtonConfiguration;
#if MACCATALYST
			// Mac optimized interfaces render buttons with the bordered style.
			if (UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Mac)
				config = UIButtonConfiguration.BorderedButtonConfiguration;
#endif

			// Configuration titles wrap by default, keep the single line title of the legacy UIButton.
			if (OperatingSystem.IsIOSVersionAtLeast(16) || OperatingSystem.IsMacCatalystVersionAtLeast(16))
				config.TitleLineBreakMode = UILineBreakMode.MiddleTruncation;

			return config;
		}

		/// <summary>
		/// Updates the content insets and the image placement of the button using <see cref="UIButtonConfiguration"/>.
		/// </summary>
		/// <param name="platformButton">The platform button.</param>
		/// <param name="insets">The absolute (left/top/right/bottom) insets around the button content.</param>
		/// <param name="imagePlacement">The edge of the title that the image is placed against.</param>
		/// <param name="imagePadding">The space between the image and the title.</param>
		internal static void UpdateContentLayout(this UIButton platformButton, Thickness insets, NSDirectionalRectEdge? imagePlacement = null, double? imagePadding = null)
		{
			var layoutDirection = platformButton.EffectiveUserInterfaceLayoutDirection;
			var isRightToLeft = layoutDirection == UIUserInterfaceLayoutDirection.RightToLeft;
			if (platformButton is MauiImageButton imageButton)
				imageButton.InsetsLayoutDirection = layoutDirection;

			var contentInsets = new NSDirectionalEdgeInsets(
				(nfloat)insets.Top,
				(nfloat)(isRightToLeft ? insets.Right : insets.Left),
				(nfloat)insets.Bottom,
				(nfloat)(isRightToLeft ? insets.Left : insets.Right));

			var config = platformButton.Configuration;
			if (config is null ||
				(config.ContentInsets.Equals(contentInsets) &&
				(!imagePlacement.HasValue || config.ImagePlacement == imagePlacement.Value) &&
				(!imagePadding.HasValue || config.ImagePadding == (nfloat)imagePadding.Value)))
			{
				// Assigning the configuration triggers a new layout pass, so avoid redundant updates.
				return;
			}

			config.ContentInsets = contentInsets;
			if (imagePlacement.HasValue)
				config.ImagePlacement = imagePlacement.Value;
			if (imagePadding.HasValue)
				config.ImagePadding = (nfloat)imagePadding.Value;
			platformButton.Configuration = config;
		}
	}
}