using System;
using Foundation;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Platform
{
	public static class ButtonExtensions
	{
		public const double AlmostZero = 0.00001;

		public static void UpdateStrokeColor(this UIButton platformButton, IButtonStroke buttonStroke)
		{
			if (buttonStroke.StrokeColor is not null)
				platformButton.Layer.BorderColor = buttonStroke.StrokeColor.ToCGColor();
		}

		public static void UpdateStrokeThickness(this UIButton platformButton, IButtonStroke buttonStroke)
		{
			if (buttonStroke.StrokeThickness >= 0)
				platformButton.Layer.BorderWidth = (float)buttonStroke.StrokeThickness;
		}

		public static void UpdateCornerRadius(this UIButton platformButton, IButtonStroke buttonStroke)
		{
			if (buttonStroke.CornerRadius >= 0)
				platformButton.Layer.CornerRadius = buttonStroke.CornerRadius;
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
			// Buttons with a UIButtonConfiguration only populate the TitleLabel during layout, so build the text from the current title.
			var title = platformButton?.CurrentTitle;
			var attributedText = string.IsNullOrEmpty(title)
				? null
				: new NSAttributedString(title, new UIStringAttributes { Font = platformButton!.TitleLabel.Font }).WithCharacterSpacing(textStyle.CharacterSpacing);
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

			int additionalPadding = (int)platformButton.Layer.BorderWidth;
			padding = new Thickness(padding.Left + additionalPadding, padding.Top + additionalPadding, padding.Right + additionalPadding, padding.Bottom + additionalPadding);

			platformButton.UpdateContentInsets(padding);
		}

		/// <summary>
		/// Gets the button's <see cref="UIButtonConfiguration"/>, or a new plain configuration if the button does not have one yet.
		/// </summary>
		/// <remarks>
		/// <see cref="UIButton.Configuration"/> returns a copy, so changes must be assigned back to the button.
		/// </remarks>
		internal static UIButtonConfiguration GetOrCreateConfiguration(this UIButton platformButton) =>
			platformButton.Configuration ?? CreateDefaultConfiguration();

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

		internal static void UpdateContentInsets(this UIButton platformButton, Thickness insets) =>
			platformButton.UpdateContentLayout(insets, NSDirectionalRectEdge.Leading, 0);

		/// <summary>
		/// Updates the content insets and the image placement of the button using <see cref="UIButtonConfiguration"/>.
		/// </summary>
		/// <param name="platformButton">The platform button.</param>
		/// <param name="insets">The absolute (left/top/right/bottom) insets around the button content.</param>
		/// <param name="imagePlacement">The edge of the title that the image is placed against.</param>
		/// <param name="imagePadding">The space between the image and the title.</param>
		internal static void UpdateContentLayout(this UIButton platformButton, Thickness insets, NSDirectionalRectEdge imagePlacement, double imagePadding)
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

			var current = platformButton.Configuration;
			if (current is not null &&
				current.ContentInsets.Top == contentInsets.Top &&
				current.ContentInsets.Leading == contentInsets.Leading &&
				current.ContentInsets.Bottom == contentInsets.Bottom &&
				current.ContentInsets.Trailing == contentInsets.Trailing &&
				current.ImagePlacement == imagePlacement &&
				current.ImagePadding == (nfloat)imagePadding)
			{
				// Assigning the configuration triggers a new layout pass, so avoid redundant updates.
				return;
			}

			var config = current ?? CreateDefaultConfiguration();
			config.ContentInsets = contentInsets;
			config.ImagePlacement = imagePlacement;
			config.ImagePadding = (nfloat)imagePadding;
			platformButton.Configuration = config;
		}
	}
}