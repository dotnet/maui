#nullable disable
using System;
using System.Collections.Generic;
using System.Text;
using CoreGraphics;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Layouts;
using UIKit;

namespace Microsoft.Maui.Controls
{
	public partial class Button : ICrossPlatformLayout
	{
		// _originalImage and _originalImageSize are used to ensure we don't resize the image larger than the original image size
		// and to ensure if a new image is loaded, we use that image's size for resizing.
		CGImage _originalCGImage = null;
		CGSize _originalImageSize = CGSize.Empty;

		/// <summary>
		/// Measure the desired size of the button based on the image and title size taking into account
		/// the padding, spacing, margins, borders, and image placement.
		/// This method will also try to resize the image if it is too large for the button.
		/// </summary>
		/// <param name="widthConstraint"></param>
		/// <param name="heightConstraint"></param>
		/// <returns>Returns a <see cref="Size"/> representing the width and height of the button.</returns>
		/// <remarks>This method is used to pseudo-override the SizeThatFits() on the UIButton since we cannot override the UIButton class.</remarks>
		Size ICrossPlatformLayout.CrossPlatformMeasure(double widthConstraint, double heightConstraint)
		{
			var button = this;

			var platformButton = Handler?.PlatformView as UIButton;

			if (button is null || platformButton is null)
			{
				return Size.Zero;
			}

			var layout = button.ContentLayout;
			var spacing = (nfloat)layout.Spacing;
			var borderWidth = button.BorderWidth < 0 ? 0 : button.BorderWidth;

			// if the image is too large then we just position at the edge of the button
			// depending on the position the user has picked
			// This makes the behavior consistent with android
			var contentMode = UIViewContentMode.Center;

			var padding = button.Padding;
			if (padding.IsNaN)
				padding = ButtonHandler.DefaultPadding;

			var image = platformButton.CurrentImage;

			// We can use the ContentEdgeInsets to provide space for the border.
			// If the image is on the left or right, we can also incorporate the padding and spacing in the ContentEdgeInsets so that the title does not try to use that extra space.
			var contentEdgeInsets = new Thickness(borderWidth);
			if (image is not null && !string.IsNullOrEmpty(platformButton.CurrentTitle)
				&& (layout.Position == ButtonContentLayout.ImagePosition.Left || layout.Position == ButtonContentLayout.ImagePosition.Right))
			{
				contentEdgeInsets.Left += (nfloat)padding.Left + layout.Spacing / 2;
				contentEdgeInsets.Right += (nfloat)padding.Right + layout.Spacing / 2;
				contentEdgeInsets.Top += (nfloat)padding.Top;
				contentEdgeInsets.Bottom += (nfloat)padding.Bottom;
			}
			else if (image is not null && !string.IsNullOrEmpty(platformButton.CurrentTitle)
				&& (layout.Position == ButtonContentLayout.ImagePosition.Top || layout.Position == ButtonContentLayout.ImagePosition.Bottom))
			{
				// in this scenario, we won't add the Left and Right padding to the ContentEdgeInsets because the button will use that space before moving the image and title
				contentEdgeInsets.Top += (nfloat)padding.Top + layout.Spacing / 2;
				contentEdgeInsets.Bottom += (nfloat)padding.Bottom + layout.Spacing / 2;
			}
			else if (image is null || string.IsNullOrEmpty(platformButton.CurrentTitle))
			{
				contentEdgeInsets.Left += (nfloat)padding.Left;
				contentEdgeInsets.Right += (nfloat)padding.Right;
				contentEdgeInsets.Top += (nfloat)padding.Top;
				contentEdgeInsets.Bottom += (nfloat)padding.Bottom;
			}
			platformButton.UpdateContentEdgeInsets(button, contentEdgeInsets);

			if (image is not null)
			{
				// Resize the image if necessary and then update the image variable
				if (ResizeImageIfNecessary(platformButton, button, image, padding, spacing, borderWidth, widthConstraint, heightConstraint))
				{
					image = platformButton.CurrentImage;
				}
			}

			else
			{
				_originalCGImage = null;
				_originalImageSize = CGSize.Empty;
			}

			platformButton.ImageView.ContentMode = contentMode;

			// This is used to match the behavior between platforms.
			// If the image is too big then we just hide the label because
			// the image is pushing the title out of the visible view.
			// We can't use insets because then the title shows up outside the
			// bounds of the UIButton. We could set the UIButton to clip bounds
			// but that feels like it might cause confusing side effects
			if (contentMode == UIViewContentMode.Center)
				platformButton.TitleLabel.Layer.Hidden = false;
			else
				platformButton.TitleLabel.Layer.Hidden = true;

			var titleRect = ComputeTitleRect(platformButton, button, image, widthConstraint, heightConstraint, borderWidth, padding, true);

			var titleRectWidth = titleRect.Width;
			var titleRectHeight = titleRect.Height;

			var buttonContentWidth =
				+(nfloat)Math.Max(titleRectWidth, platformButton.CurrentImage?.Size.Width ?? 0)
				+ (nfloat)padding.Left
				+ (nfloat)padding.Right
				+ (nfloat)borderWidth * 2;

			var buttonContentHeight =
				+(nfloat)Math.Max(titleRectHeight, platformButton.CurrentImage?.Size.Height ?? 0)
				+ (nfloat)padding.Top
				+ (nfloat)padding.Bottom
				+ (nfloat)borderWidth * 2;

			// if we have both an image and title, add the smaller of the two to the calculation as well
			if (image is not null && !string.IsNullOrEmpty(platformButton.CurrentTitle))
			{
				if (layout.Position == ButtonContentLayout.ImagePosition.Top || layout.Position == ButtonContentLayout.ImagePosition.Bottom)
				{
					buttonContentHeight += spacing;
					buttonContentHeight += (nfloat)Math.Min(titleRectHeight, platformButton.CurrentImage?.Size.Height ?? 0);
				}

				else
				{
					buttonContentWidth += spacing;
					buttonContentWidth += (nfloat)Math.Min(titleRectWidth, platformButton.CurrentImage?.Size.Width ?? 0);
				}
			}

			var returnSize = new Size(Math.Min(buttonContentWidth, widthConstraint),
							Math.Min(buttonContentHeight, heightConstraint));

			// Rounding the values up to the nearest whole number to match UIView.SizeThatFits
			return new Size((int)Math.Ceiling(returnSize.Width), (int)Math.Ceiling(returnSize.Height));
		}

		/// <summary>
		/// Arrange the button and layout the image and title.
		/// </summary>
		/// <param name="bounds"></param>
		/// <returns>Returns a <see cref="Size"/> representing the width and height of the button.</returns>
		Size ICrossPlatformLayout.CrossPlatformArrange(Rect bounds)
		{
			bounds = this.ComputeFrame(bounds);

			// During animated transitions, UIKit may trigger LayoutSubviews after the handler
			// has been disconnected. Guard against accessing a null PlatformView.
			if (Handler?.PlatformView is UIButton platformButton)
			{
				LayoutButton(platformButton, this, bounds);
			}

			return new Size(bounds.Width, bounds.Height);
		}

		bool _configuredImageLayoutRequested;
		bool _mappingPaddingDuringArrange;
		((NSDirectionalEdgeInsets Insets, bool Horizontal, bool Vertical)? Requested, NSDirectionalEdgeInsets Applied)? _arrangedConfiguredPadding;

		bool ShouldMapConfiguredImageLayout(UIButton platformButton) =>
			platformButton.Configuration is not null &&
			platformButton.CurrentImage is not null &&
			!string.IsNullOrEmpty(platformButton.CurrentTitle) &&
			HasExplicitTextAlignment &&
			IsSetExplicitly(ContentLayoutProperty);

		bool HasExplicitTextAlignment =>
			IsSetExplicitly(HorizontalTextAlignmentProperty) || IsSetExplicitly(VerticalTextAlignmentProperty);

		/// <summary>
		/// Calculate and layout the image and title insets of the UIButton.
		/// </summary>
		/// <param name="platformButton"></param>
		/// <param name="button"></param>
		/// <param name="size"></param>
		/// <remarks>TitleEdgeInsets and ImageEdgeInsets are deprecated in iOS 15. The layout process will change with UIButton.Configuration API in the future.</remarks>
		void LayoutButton(UIButton platformButton, Button button, Rect size)
		{
			if (platformButton is null)
			{
				return;
			}

			var layout = button.ContentLayout;
			var spacing = (nfloat)layout.Spacing;
			var borderWidth = button.BorderWidth < 0 ? 0 : button.BorderWidth;

			var imageInsets = new UIEdgeInsets();
			var titleInsets = new UIEdgeInsets();
			nfloat? justifiedTitleWidth = null;
			nfloat? leadingTitleWidth = null;

			var image = platformButton.CurrentImage;
			if (HasTextAlignment(HorizontalTextAlignmentProperty))
				button.Handler?.UpdateValue(nameof(HorizontalTextAlignment));
			if (HasTextAlignment(VerticalTextAlignmentProperty))
				button.Handler?.UpdateValue(nameof(VerticalTextAlignment));

			bool hasTitle = !string.IsNullOrEmpty(platformButton.CurrentTitle);
			bool imageGroup = image is not null && hasTitle;
			if (button.Handler is ButtonHandler)
			{
				bool requested = ShouldMapConfiguredImageLayout(platformButton);
				if (_configuredImageLayoutRequested != requested)
				{
					// Image availability and UIButton.Configuration can change outside the ContentLayout mapper.
					_configuredImageLayoutRequested = requested;
					button.Handler.UpdateValue(nameof(ContentLayout));
				}
			}

			if (platformButton.Configuration is not null)
			{
				(button.Handler as ButtonHandler)?.RestoreLegacyAlignmentInsets(platformButton);
				if (button.Handler is ButtonHandler handler && !_mappingPaddingDuringArrange)
				{
					var requested = GetConfiguredContentInsets(platformButton);
					if (requested is null && !handler.HasConfiguredContentInsetsOverride)
					{
						_arrangedConfiguredPadding = null;
						return;
					}

					var current = platformButton.Configuration.ContentInsets;
					// Compare against the final insets, which the app's Padding mapper can customize.
					if (_arrangedConfiguredPadding is not { } last ||
						!Nullable.Equals(last.Requested, requested) || !last.Applied.Equals(current))
					{
						_mappingPaddingDuringArrange = true;
						try
						{
							button.Handler.UpdateValue(nameof(Padding));
							_arrangedConfiguredPadding = platformButton.Configuration is { } config
								? (requested, config.ContentInsets) : null;
						}
						finally
						{
							_mappingPaddingDuringArrange = false;
						}
					}
				}
				return;
			}

			_arrangedConfiguredPadding = null;
			if (button.Handler is ButtonHandler legacyHandler)
			{
				legacyHandler.UpdateConfiguredContentInsets(platformButton, null);
			}
			bool alignImageGroup = imageGroup && HasExplicitTextAlignment;
			bool stacked = layout.Position is ButtonContentLayout.ImagePosition.Top or ButtonContentLayout.ImagePosition.Bottom;
			bool alignStack = alignImageGroup && stacked;
			if (imageGroup)
			{
				var padding = button.Padding;
				if (padding.IsNaN)
				{
					padding = ButtonHandler.DefaultPadding;
				}
				var titleRect = ComputeTitleRect(platformButton, button, image, size.Width, size.Height, borderWidth, padding, false);

				var titleWidth = titleRect.Width;
				// A mapper can override either of the native settings for managed Justify.
				if (button.HorizontalTextAlignment == TextAlignment.Justify &&
					platformButton.HorizontalAlignment == UIControlContentHorizontalAlignment.Fill)
				{
					var titleAlignment = platformButton.TitleLabel?.TextAlignment;
					if (titleAlignment == UITextAlignment.Justified)
					{
						var imageSpace = stacked ? 0 : (double)image.Size.Width + layout.Spacing;
						titleWidth = (nfloat)Math.Max(0, size.Width - padding.HorizontalThickness - borderWidth * 2 - imageSpace);
						justifiedTitleWidth = titleWidth;
					}
					else if (!stacked && titleAlignment is UITextAlignment.Left or UITextAlignment.Right)
					{
						leadingTitleWidth = titleWidth;
					}
				}
				var titleHeight = titleRect.Height;
				var imageWidth = image.Size.Width;
				var imageHeight = image.Size.Height;
				var sharedSpacing = spacing / 2;
				var direction = ((IVisualElementController)button).EffectiveFlowDirection.IsRightToLeft() ? -1 : 1;

				// These are just used to shift the image and title to center
				// Which makes the later math easier to follow				
				if (layout.Position == ButtonContentLayout.ImagePosition.Left || layout.Position == ButtonContentLayout.ImagePosition.Right)
				{
					imageInsets.Left += direction * (titleWidth / 2);
					imageInsets.Right -= direction * (titleWidth / 2);
					titleInsets.Left -= direction * (imageWidth / 2);
					titleInsets.Right += direction * (imageWidth / 2);
				}

				if (layout.Position == ButtonContentLayout.ImagePosition.Top)
				{
					imageInsets.Top -= (titleHeight / 2) + sharedSpacing;
					imageInsets.Bottom += (titleHeight / 2) + sharedSpacing;
					imageInsets.Left += (float)(((size.Width - imageWidth) / 2) - borderWidth);
					imageInsets.Right += (float)(((size.Width - imageWidth) / 2) - borderWidth);

					titleInsets.Top += (imageHeight / 2) + sharedSpacing;
					titleInsets.Bottom -= (imageHeight / 2) + sharedSpacing;
					titleInsets.Left -= (nfloat)(imageWidth - padding.Left);
					titleInsets.Right += (nfloat)padding.Right;
				}
				else if (layout.Position == ButtonContentLayout.ImagePosition.Bottom)
				{
					imageInsets.Top += (titleHeight / 2) + sharedSpacing;
					imageInsets.Bottom -= (titleHeight / 2) + sharedSpacing;
					imageInsets.Left += (float)(((size.Width - imageWidth) / 2) - borderWidth);
					imageInsets.Right += (float)(((size.Width - imageWidth) / 2) - borderWidth);

					titleInsets.Top -= (imageHeight / 2) + sharedSpacing;
					titleInsets.Bottom += (imageHeight / 2) + sharedSpacing;

					titleInsets.Left -= (nfloat)(imageWidth - padding.Left);
					titleInsets.Right += (nfloat)padding.Right;

				}
				else if (layout.Position == ButtonContentLayout.ImagePosition.Left)
				{
					imageInsets.Left -= direction * ((titleWidth / 2) + sharedSpacing);
					imageInsets.Right += direction * ((titleWidth / 2) + sharedSpacing);

					titleInsets.Left += direction * ((imageWidth / 2) + sharedSpacing);
					titleInsets.Right -= direction * ((imageWidth / 2) + sharedSpacing);

				}
				else if (layout.Position == ButtonContentLayout.ImagePosition.Right)
				{
					imageInsets.Left += direction * ((titleWidth / 2) + sharedSpacing);
					imageInsets.Right -= direction * ((titleWidth / 2) + sharedSpacing);

					titleInsets.Left -= direction * ((imageWidth / 2) + sharedSpacing);
					titleInsets.Right += direction * ((imageWidth / 2) + sharedSpacing);
				}
			}

#pragma warning disable CA1416, CA1422
			var alignmentHandler = button.Handler as ButtonHandler;
			var unalignedImageInsets = imageInsets;
			var unalignedTitleInsets = titleInsets;
			if (alignStack)
			{
				// Keep the legacy insets for restoration, but measure the aligned stack without them.
				imageInsets = default;
				titleInsets = default;
			}

			if (platformButton.ImageEdgeInsets != imageInsets ||
				platformButton.TitleEdgeInsets != titleInsets)
			{
				platformButton.ImageEdgeInsets = imageInsets;
				platformButton.TitleEdgeInsets = titleInsets;
			}

			if (justifiedTitleWidth is { } textWidth)
			{
				var contentRect = platformButton.ContentRectForBounds(new CGRect(0, 0, size.Width, size.Height));
				var nativeTitleRect = platformButton.TitleRectForContentRect(contentRect);
				titleInsets.Right += nativeTitleRect.Width - textWidth;
				platformButton.TitleEdgeInsets = titleInsets;
				if (!alignStack)
					unalignedTitleInsets = titleInsets;
			}

			if (alignImageGroup)
			{
				if (alignStack)
					AlignStackedImageAndTitle(platformButton, size, ref imageInsets, ref titleInsets);
				else
					AlignImageAndTitle(platformButton, button, size, leadingTitleWidth, ref imageInsets, ref titleInsets);
				alignmentHandler?.RecordLegacyAlignmentInsets(unalignedImageInsets, unalignedTitleInsets, imageInsets, titleInsets);
				platformButton.ImageEdgeInsets = imageInsets;
				platformButton.TitleEdgeInsets = titleInsets;
			}
			else
			{
				alignmentHandler?.ForgetLegacyAlignmentInsets();
			}
#pragma warning restore CA1416, CA1422
		}

		void AlignStackedImageAndTitle(UIButton platformButton, Rect size, ref UIEdgeInsets imageInsets, ref UIEdgeInsets titleInsets)
		{
			// UIKit aligns its side-by-side image and title independently. Lay them out as a stack
			// before aligning the group so different native heights cannot change its spacing.
#pragma warning disable CA1422
			var contentRect = platformButton.ContentRectForBounds(new CGRect(0, 0, size.Width, size.Height));
			var imageRect = platformButton.ImageRectForContentRect(contentRect);
			var titleRect = platformButton.TitleRectForContentRect(contentRect);
#pragma warning restore CA1422
			var layout = ContentLayout;
			var padding = Padding.IsNaN ? ButtonHandler.DefaultPadding : Padding;
			var border = Math.Max(0, BorderWidth);
			var width = Math.Max(imageRect.Width, titleRect.Width);
			var height = imageRect.Height + layout.Spacing + titleRect.Height;
			var horizontalSpace = Math.Max(0, size.Width - padding.HorizontalThickness - border * 2 - width);
			var verticalSpace = Math.Max(0, size.Height - padding.VerticalThickness - border * 2 - height);
			var rtl = platformButton.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft;
			var left = padding.Left + border + horizontalSpace * (platformButton.HorizontalAlignment switch
			{
				UIControlContentHorizontalAlignment.Left or UIControlContentHorizontalAlignment.Fill => 0,
				UIControlContentHorizontalAlignment.Right => 1,
				UIControlContentHorizontalAlignment.Leading => rtl ? 1 : 0,
				UIControlContentHorizontalAlignment.Trailing => rtl ? 0 : 1,
				_ => 0.5
			});
			var top = padding.Top + border + verticalSpace * (platformButton.VerticalAlignment switch
			{
				UIControlContentVerticalAlignment.Top => 0,
				UIControlContentVerticalAlignment.Bottom => 1,
				_ => 0.5
			});
			var imageOnTop = layout.Position == ButtonContentLayout.ImagePosition.Top;
			Offset(ref imageInsets, imageRect, left + (width - imageRect.Width) / 2, imageOnTop ? top : top + titleRect.Height + layout.Spacing);
			Offset(ref titleInsets, titleRect, left + (width - titleRect.Width) / 2, imageOnTop ? top + imageRect.Height + layout.Spacing : top);

			static void Offset(ref UIEdgeInsets insets, CGRect rect, double x, double y)
			{
				var dx = (nfloat)(x - rect.X);
				var dy = (nfloat)(y - rect.Y);
				insets.Top += dy;
				insets.Left += dx;
				insets.Bottom -= dy;
				insets.Right -= dx;
			}
		}

		void AlignImageAndTitle(UIButton platformButton, Button button, Rect size, nfloat? leadingTitleWidth, ref UIEdgeInsets imageInsets, ref UIEdgeInsets titleInsets)
		{
			// Only used by the legacy (non-UIButtonConfiguration) edge-inset layout path above.
#pragma warning disable CA1422
			var contentRect = platformButton.ContentRectForBounds(new CGRect(0, 0, size.Width, size.Height));
			var imageRect = platformButton.ImageRectForContentRect(contentRect);
			var titleRect = platformButton.TitleRectForContentRect(contentRect);
#pragma warning restore CA1422
			var left = Math.Min((double)imageRect.Left, (double)titleRect.Left);
			var top = Math.Min((double)imageRect.Top, (double)titleRect.Top);
			var width = Math.Max((double)imageRect.Right, (double)titleRect.Right) - left;
			var height = Math.Max((double)imageRect.Bottom, (double)titleRect.Bottom) - top;
			var padding = button.Padding.IsNaN ? ButtonHandler.DefaultPadding : button.Padding;
			var border = Math.Max(0, button.BorderWidth);
			double offsetX = 0;
			double offsetY = 0;

			if (leadingTitleWidth is { } textWidth)
			{
				// Fill stretches the native label even when a mapper aligns its text to one side.
				// Place the image next to the text instead of next to the stretched label.
				var rtl = ((IVisualElementController)button).EffectiveFlowDirection.IsRightToLeft();
				var imageOnLeft = (button.ContentLayout.Position == ButtonContentLayout.ImagePosition.Left) != rtl;
				var start = padding.Left + border;
				// UIKit's Fill also widens the image view, which centers the image inside that frame.
				var imageSize = platformButton.CurrentImage.Size;
				var imageWidth = platformButton.ImageView.ContentMode switch
				{
					UIViewContentMode.Center => Math.Min(imageRect.Width, imageSize.Width),
					UIViewContentMode.ScaleAspectFit when imageSize.Height > 0 => Math.Min(imageRect.Width, imageRect.Height * imageSize.Width / imageSize.Height),
					_ => imageRect.Width
				};
				var drawnImageX = imageRect.Left + (imageRect.Width - imageWidth) / 2;
				var imageX = imageOnLeft ? start : start + textWidth + button.ContentLayout.Spacing;
				var textX = imageOnLeft ? start + imageWidth + button.ContentLayout.Spacing : start;
				var drawnTextX = platformButton.TitleLabel.TextAlignment == UITextAlignment.Right
					? titleRect.Right - textWidth : titleRect.Left;
				var imageOffset = (nfloat)(imageX - drawnImageX);
				var titleOffset = (nfloat)(textX - drawnTextX);
				imageInsets.Left += imageOffset;
				imageInsets.Right -= imageOffset;
				titleInsets.Left += titleOffset;
				titleInsets.Right -= titleOffset;
			}
			else if (button.IsSetExplicitly(HorizontalTextAlignmentProperty))
			{
				var available = Math.Max(0, size.Width - padding.HorizontalThickness - border * 2 - width);
				var rtl = ((IVisualElementController)button).EffectiveFlowDirection.IsRightToLeft();
				var alignment = platformButton.HorizontalAlignment switch
				{
					UIControlContentHorizontalAlignment.Leading => TextAlignment.Start,
					UIControlContentHorizontalAlignment.Trailing => TextAlignment.End,
					UIControlContentHorizontalAlignment.Left => rtl ? TextAlignment.End : TextAlignment.Start,
					UIControlContentHorizontalAlignment.Right => rtl ? TextAlignment.Start : TextAlignment.End,
					UIControlContentHorizontalAlignment.Fill => TextAlignment.Justify,
					_ => TextAlignment.Center
				};
				if (rtl)
				{
					alignment = alignment == TextAlignment.Start ? TextAlignment.End : alignment == TextAlignment.End ? TextAlignment.Start : alignment;
				}

				offsetX = padding.Left + border - left + (alignment is TextAlignment.Start or TextAlignment.Justify ? 0 : alignment == TextAlignment.End ? available : available / 2);
			}

			if (button.IsSetExplicitly(VerticalTextAlignmentProperty))
			{
				var available = Math.Max(0, size.Height - padding.VerticalThickness - border * 2 - height);
				var alignment = platformButton.VerticalAlignment switch
				{
					UIControlContentVerticalAlignment.Top => TextAlignment.Start,
					UIControlContentVerticalAlignment.Bottom => TextAlignment.End,
					_ => TextAlignment.Center
				};
				offsetY = padding.Top + border - top + (alignment == TextAlignment.Start ? 0 : alignment == TextAlignment.End ? available : available / 2);
			}

			imageInsets.Left += (nfloat)offsetX;
			imageInsets.Right -= (nfloat)offsetX;
			imageInsets.Top += (nfloat)offsetY;
			imageInsets.Bottom -= (nfloat)offsetY;
			titleInsets.Left += (nfloat)offsetX;
			titleInsets.Right -= (nfloat)offsetX;
			titleInsets.Top += (nfloat)offsetY;
			titleInsets.Bottom -= (nfloat)offsetY;
		}

		/// <summary>
		/// Estimate the size of the rect containing the title text.
		/// </summary>
		/// <param name="platformButton"></param>
		/// <param name="button"></param>
		/// <param name="image"></param>
		/// <param name="widthConstraint"></param>
		/// <param name="heightConstraint"></param>
		/// <param name="borderWidth"></param>
		/// <param name="padding"></param>
		/// <param name="isMeasuring"></param>
		/// <returns>Returns a <see cref="CGRect"/> that contains the title text.</returns>
		CGRect ComputeTitleRect(UIButton platformButton, Button button, UIImage image, double widthConstraint, double heightConstraint, double borderWidth, Thickness padding, bool isMeasuring)
		{
			if (string.IsNullOrEmpty(platformButton.CurrentTitle))
			{
				return CGRect.Empty;
			}

			var titleWidthConstraint = widthConstraint - ((nfloat)borderWidth * 2);
			var titleHeightConstraint = heightConstraint - ((nfloat)borderWidth * 2);

			if (image is not null && !string.IsNullOrEmpty(platformButton.CurrentTitle) && titleWidthConstraint != double.PositiveInfinity
			&& (button.ContentLayout.Position == ButtonContentLayout.ImagePosition.Left || button.ContentLayout.Position == ButtonContentLayout.ImagePosition.Right))
			{
				// In non-UIButtonConfiguration setups, the title will always be truncated by the image's width
				// even when the image is on top or bottom.
				titleWidthConstraint -= image.Size.Width;
			}

			if (image is not null && button.ContentLayout.Position == ButtonContentLayout.ImagePosition.Left || button.ContentLayout.Position == ButtonContentLayout.ImagePosition.Right)
			{
				titleWidthConstraint -= (nfloat)(button.ContentLayout.Spacing + padding.Left + padding.Right);
			}

			else if (image is null)
			{
				titleWidthConstraint -= (nfloat)(padding.Left + padding.Right);
			}

			var titleRect = platformButton.GetTitleBoundingRect(titleWidthConstraint, titleHeightConstraint);

			var currentTitleText = platformButton.CurrentTitle;

			// We will only do this for buttons with image on left and right because the left and right padding are handled differently
			// when the image is on the top or bottom
			if (currentTitleText.Length > 0 && button.ContentLayout.Position == ButtonContentLayout.ImagePosition.Left || button.ContentLayout.Position == ButtonContentLayout.ImagePosition.Right)
			{
				// Measure the width of the first character in the string using the same font as the TitleLabel. If a character cannot fit in the titleRect, let's use a zero size.
				var minimumCharacterWidth = new Foundation.NSString(currentTitleText.Substring(0, 1)).GetSizeUsingAttributes(new UIStringAttributes { Font = platformButton.TitleLabel.Font });
				if (double.IsNaN(titleRect.Width) || double.IsNaN(titleRect.Height) || titleRect.Width < minimumCharacterWidth.Width)
				{
					titleRect = Rect.Zero;
				}
			}

			return titleRect;
		}

		/// <summary>
		/// See if the button's image fits within the constraints and resize it if necessary.
		/// </summary>
		/// <param name="platformButton"></param>
		/// <param name="button"></param>
		/// <param name="image"></param>
		/// <param name="padding"></param>
		/// <param name="spacing"></param>
		/// <param name="borderWidth"></param>
		/// <param name="widthConstraint"></param>
		/// <param name="heightConstraint"></param>
		/// <returns></returns>
		bool ResizeImageIfNecessary(UIButton platformButton, Button button, UIImage image, Thickness padding, double spacing, double borderWidth, double widthConstraint, double heightConstraint)
		{
			// Save the original image for later image resizing
			if (_originalImageSize == CGSize.Empty || _originalCGImage is null || image.CGImage != _originalCGImage)
			{
				_originalCGImage = image.CGImage;
				_originalImageSize = image.Size;
			}

			var currentImageWidth = image.Size.Width;
			var currentImageHeight = image.Size.Height;

			nfloat availableWidth = (nfloat)widthConstraint;
			nfloat availableHeight = (nfloat)heightConstraint;

			var additionalHorizontalSpace = (nfloat)padding.Left + (nfloat)padding.Right + ((nfloat)borderWidth * 2);
			var additionalVerticalSpace = (nfloat)padding.Top + (nfloat)padding.Bottom + ((nfloat)borderWidth * 2);

			if (!string.IsNullOrEmpty(platformButton.CurrentTitle))
			{
				if (button.ContentLayout.Position == ButtonContentLayout.ImagePosition.Left || button.ContentLayout.Position == ButtonContentLayout.ImagePosition.Right)
				{
					additionalHorizontalSpace += (nfloat)spacing;
				}
				else
				{
					additionalVerticalSpace += (nfloat)spacing;
				}
			}

			// Apply a small buffer to the image size comparison since iOS can return a size that is off by a fraction of a pixel.
			var buffer = 0.1;

			if (!double.IsNaN(widthConstraint) || !double.IsNaN(heightConstraint))
			{
				var contentWidth = (nfloat)widthConstraint - additionalHorizontalSpace;

				if (currentImageWidth - contentWidth > buffer)
				{
					availableWidth = contentWidth;
				}

				var contentHeight = (nfloat)heightConstraint - additionalVerticalSpace;
				if (currentImageHeight - contentHeight > buffer)
				{
					availableHeight = contentHeight;
				}
			}

			// make sure we have values greater than 0
			availableWidth = (nfloat)Math.Max(availableWidth, 0.1f);
			availableHeight = (nfloat)Math.Max(availableHeight, 0.1f);

			try
			{
				// if the image is too large then we will size it smaller
				if (currentImageHeight - availableHeight > buffer || currentImageWidth - availableWidth > buffer)
				{
					image = image.ResizeImageSource(availableWidth, availableHeight, _originalImageSize);
				}
				// if the image is already sized down but now has more space, we will size it up no more than the original image size
				else if (availableHeight - additionalVerticalSpace - currentImageHeight > buffer
					&& availableWidth - additionalHorizontalSpace - currentImageWidth > buffer
					&& currentImageHeight != _originalImageSize.Height
					&& currentImageWidth != _originalImageSize.Width)
				{
					image = image.ResizeImageSource((nfloat)widthConstraint - additionalHorizontalSpace, (nfloat)heightConstraint - additionalVerticalSpace, _originalImageSize, true);
				}
				else
				{
					return false;
				}

				// Preserve AlwaysTemplate if explicitly set (e.g., by a tint behavior),
				// otherwise use AlwaysOriginal to prevent unwanted default tinting
				if (image?.RenderingMode != UIImageRenderingMode.AlwaysTemplate)
					image = image?.ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);

				platformButton.SetImage(image, UIControlState.Normal);

				return true;
			}
			catch (Exception)
			{
				button.Handler.MauiContext?.CreateLogger<ButtonHandler>()?.LogWarning("Can not load Button ImageSource");
			}

			return false;
		}

		public static void MapText(ButtonHandler handler, Button button) =>
			MapText((IButtonHandler)handler, button);

		public static void MapLineBreakMode(IButtonHandler handler, Button button)
		{
			handler.PlatformView?.UpdateLineBreakMode(button);
		}

		private static void MapPadding(IButtonHandler handler, Button button)
		{
			if (handler.PlatformView is not { } platformView)
				return;

			if (handler is ButtonHandler buttonHandler && platformView.Configuration is not null)
				buttonHandler.UpdateConfiguredContentInsets(platformView, button.GetConfiguredContentInsets(platformView));

			if (!button._mappingPaddingDuringArrange)
				platformView.UpdateContentLayout(button);
		}

		(NSDirectionalEdgeInsets Insets, bool Horizontal, bool Vertical)? GetConfiguredContentInsets(UIButton platformView)
		{
			if (string.IsNullOrEmpty(platformView.CurrentTitle) || !HasExplicitTextAlignment)
				return null;

			var padding = Padding.IsNaN ? ButtonHandler.DefaultPadding : Padding;
			var borderWidth = Math.Max(0, BorderWidth);
			var rtl = platformView.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft;
			var insets = new NSDirectionalEdgeInsets(
				(nfloat)(padding.Top + borderWidth), (nfloat)((rtl ? padding.Right : padding.Left) + borderWidth),
				(nfloat)(padding.Bottom + borderWidth), (nfloat)((rtl ? padding.Left : padding.Right) + borderWidth));
			return (insets, IsSetExplicitly(HorizontalTextAlignmentProperty), IsSetExplicitly(VerticalTextAlignmentProperty));
		}

		static void MapConfiguredImageLayout(IButtonHandler handler, UIButton platformButton, Button button)
		{
			if (handler is not ButtonHandler buttonHandler)
				return;

			(NSDirectionalRectEdge, nfloat)? imageLayout = null;
			button._configuredImageLayoutRequested = button.ShouldMapConfiguredImageLayout(platformButton);
			if (button._configuredImageLayoutRequested)
			{
				var layout = button.ContentLayout;
				var placement = layout.Position switch
				{
					ButtonContentLayout.ImagePosition.Left => NSDirectionalRectEdge.Leading,
					ButtonContentLayout.ImagePosition.Right => NSDirectionalRectEdge.Trailing,
					ButtonContentLayout.ImagePosition.Top => NSDirectionalRectEdge.Top,
					_ => NSDirectionalRectEdge.Bottom
				};
				imageLayout = (placement, (nfloat)layout.Spacing);
			}

			buttonHandler.UpdateConfiguredImageLayout(platformButton, imageLayout);
		}

		public static void MapText(IButtonHandler handler, Button button)
		{
			handler.PlatformView?.UpdateText(button);
			handler.UpdateValue(nameof(CharacterSpacing));
			UpdateTextAlignmentAfterTextChange(handler, button);
		}

		internal static void MapBorderWidth(IButtonHandler handler, Button button)
		{
			handler.PlatformView?.UpdateContentLayout(button);
		}

		private protected override void OnHandlerChangingCore(HandlerChangingEventArgs args)
		{
			base.OnHandlerChangingCore(args);
			_originalImageSize = CGSize.Empty;
			_originalCGImage = null;
			_configuredImageLayoutRequested = false;
			_arrangedConfiguredPadding = null;
		}
	}
}
