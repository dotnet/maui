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
		CGImage _originalCGImage = null;
		CGSize _originalImageSize = CGSize.Empty;
		bool _clipsEmptyBounds;

		// Keep measure-time resizing for buttons outside the minimum-size font icon fix.
		bool FitsFontImageDuringArrange =>
			ImageSource is FontImageSource && (MinimumWidthRequest > 0 || MinimumHeightRequest > 0);

		/// <summary>
		/// Measure the desired size of the button based on the image and title size taking into account
		/// the padding, spacing, margins, borders, and image placement.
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

			var image = GetLayoutImage(platformButton);
			var hasTitle = !string.IsNullOrEmpty(platformButton.CurrentTitle);

			UpdateContentLayout(platformButton, layout, padding, borderWidth, image is not null && hasTitle);

			CGSize? imageSize;
			if (FitsFontImageDuringArrange)
			{
				imageSize = GetFittedImageSize(image, padding, layout, borderWidth, hasTitle, widthConstraint, heightConstraint);
			}
			else
			{
				if (image is null)
				{
					_originalCGImage = null;
					_originalImageSize = CGSize.Empty;
				}
				else if (ResizeImageDuringMeasure(platformButton, image, padding, layout, borderWidth, hasTitle, widthConstraint, heightConstraint))
				{
					image = GetLayoutImage(platformButton);
				}

				imageSize = image?.Size;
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

			var titleRect = ComputeTitleRect(platformButton, button, imageSize, widthConstraint, heightConstraint, borderWidth, padding);

			var titleRectWidth = titleRect.Width;
			var titleRectHeight = titleRect.Height;
			var imageWidth = imageSize?.Width ?? 0;
			var imageHeight = imageSize?.Height ?? 0;

			var buttonContentWidth =
				+(nfloat)Math.Max(titleRectWidth, imageWidth)
				+ (nfloat)padding.Left
				+ (nfloat)padding.Right
				+ (nfloat)borderWidth * 2;

			var buttonContentHeight =
				+(nfloat)Math.Max(titleRectHeight, imageHeight)
				+ (nfloat)padding.Top
				+ (nfloat)padding.Bottom
				+ (nfloat)borderWidth * 2;

			// if we have both an image and title, add the smaller of the two to the calculation as well
			if (imageSize is not null && hasTitle)
			{
				if (layout.Position == ButtonContentLayout.ImagePosition.Top || layout.Position == ButtonContentLayout.ImagePosition.Bottom)
				{
					buttonContentHeight += spacing;
					buttonContentHeight += (nfloat)Math.Min(titleRectHeight, imageHeight);
				}

				else
				{
					buttonContentWidth += spacing;
					buttonContentWidth += (nfloat)Math.Min(titleRectWidth, imageWidth);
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
			var actualSize = bounds.Size;
			bounds = this.ComputeFrame(bounds);

			// During animated transitions, UIKit may trigger LayoutSubviews after the handler
			// has been disconnected. Guard against accessing a null PlatformView.
			if (Handler?.PlatformView is UIButton platformButton)
			{
				LayoutButton(platformButton, this, actualSize);
			}

			return new Size(bounds.Width, bounds.Height);
		}

		/// <summary>
		/// Layout the image and title of the UIButton.
		/// </summary>
		/// <param name="platformButton"></param>
		/// <param name="button"></param>
		/// <param name="actualSize"></param>
		void LayoutButton(UIButton platformButton, Button button, Size actualSize)
		{
			if (platformButton is null)
			{
				return;
			}

			if (actualSize.Width <= 0 || actualSize.Height <= 0)
			{
				// UIKit can retain the configured content's frames when the button collapses to zero.
				if (!platformButton.ClipsToBounds)
				{
					platformButton.ClipsToBounds = true;
					_clipsEmptyBounds = true;
				}
				return;
			}

			RestoreContentClipping(platformButton);

			var layout = button.ContentLayout;
			var borderWidth = button.BorderWidth < 0 ? 0 : button.BorderWidth;

			var image = GetLayoutImage(platformButton);
			var hasTitle = !string.IsNullOrEmpty(platformButton.CurrentTitle);
			var padding = button.Padding;
			if (padding.IsNaN)
				padding = ButtonHandler.DefaultPadding;

			if (image is not null && FitsFontImageDuringArrange &&
				GetFittedImageSize(image, padding, layout, borderWidth, hasTitle, actualSize.Width, actualSize.Height) is { } targetSize)
			{
				ApplyFittedImageSize(platformButton, image, targetSize);
			}

			UpdateContentLayout(platformButton, layout, padding, borderWidth, image is not null && hasTitle);
		}

		/// <summary>
		/// Updates the <see cref="UIButtonConfiguration"/> so UIKit positions the image and title based on the <see cref="ContentLayout"/>.
		/// </summary>
		static void UpdateContentLayout(UIButton platformButton, ButtonContentLayout layout, Thickness padding, double borderWidth, bool hasImageAndTitle)
		{
			// The border is drawn on the layer, inside the bounds of the button, so it must be included in the content insets.
			var insets = new Thickness(
				padding.Left + borderWidth,
				padding.Top + borderWidth,
				padding.Right + borderWidth,
				padding.Bottom + borderWidth);

			var imagePlacement = layout.Position switch
			{
				ButtonContentLayout.ImagePosition.Top => NSDirectionalRectEdge.Top,
				ButtonContentLayout.ImagePosition.Bottom => NSDirectionalRectEdge.Bottom,
				ButtonContentLayout.ImagePosition.Right => NSDirectionalRectEdge.Trailing,
				_ => NSDirectionalRectEdge.Leading,
			};

			platformButton.UpdateContentLayout(insets, imagePlacement, hasImageAndTitle ? layout.Spacing : 0);
		}

		/// <summary>
		/// Estimate the size of the rect containing the title text.
		/// </summary>
		/// <param name="platformButton"></param>
		/// <param name="button"></param>
		/// <param name="imageSize"></param>
		/// <param name="widthConstraint"></param>
		/// <param name="heightConstraint"></param>
		/// <param name="borderWidth"></param>
		/// <param name="padding"></param>
		/// <returns>Returns a <see cref="CGRect"/> that contains the title text.</returns>
		CGRect ComputeTitleRect(UIButton platformButton, Button button, CGSize? imageSize, double widthConstraint, double heightConstraint, double borderWidth, Thickness padding)
		{
			if (string.IsNullOrEmpty(platformButton.CurrentTitle))
			{
				return CGRect.Empty;
			}

			var titleWidthConstraint = widthConstraint - borderWidth * 2 - padding.HorizontalThickness;
			var titleHeightConstraint = heightConstraint - ((nfloat)borderWidth * 2);
			var layout = button.ContentLayout;
			var isHorizontal = layout.Position is ButtonContentLayout.ImagePosition.Left or ButtonContentLayout.ImagePosition.Right;

			if (imageSize is { } image && isHorizontal && titleWidthConstraint != double.PositiveInfinity)
			{
				// The image is placed beside the title, so it reduces the width available to the title.
				titleWidthConstraint -= image.Width + layout.Spacing;
			}

			var titleRect = platformButton.GetTitleBoundingRect(titleWidthConstraint, titleHeightConstraint);

			var currentTitleText = platformButton.CurrentTitle;

			if (isHorizontal && currentTitleText.Length > 0)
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

		void RememberOriginalImage(UIImage image, CGImage cgImage)
		{
			// Resized UIImages share the original CGImage.
			if (_originalImageSize == CGSize.Empty || _originalCGImage is null || cgImage != _originalCGImage)
			{
				_originalCGImage = cgImage;
				_originalImageSize = image.Size;
			}
		}

		static (double Width, double Height) GetSpaceAroundImage(Thickness padding, ButtonContentLayout layout, double borderWidth, bool hasTitle)
		{
			var horizontalSpace = padding.HorizontalThickness + borderWidth * 2;
			var verticalSpace = padding.VerticalThickness + borderWidth * 2;
			if (hasTitle)
			{
				if (layout.Position == ButtonContentLayout.ImagePosition.Left || layout.Position == ButtonContentLayout.ImagePosition.Right)
					horizontalSpace += layout.Spacing;
				else
					verticalSpace += layout.Spacing;
			}

			return (horizontalSpace, verticalSpace);
		}

		static UIImage GetLayoutImage(UIButton platformButton)
		{
			// A configured button may still report its previously rendered image after SetImage.
			var state = platformButton.State;
			return platformButton.ImageForState(state) ??
				(state == UIControlState.Normal ? null : platformButton.ImageForState(UIControlState.Normal)) ??
				platformButton.CurrentImage;
		}

		bool ResizeImageDuringMeasure(UIButton platformButton, UIImage image, Thickness padding, ButtonContentLayout layout, double borderWidth, bool hasTitle, double widthConstraint, double heightConstraint)
		{
			RememberOriginalImage(image, image.CGImage);
			var currentSize = image.Size;
			var (horizontalSpace, verticalSpace) = GetSpaceAroundImage(padding, layout, borderWidth, hasTitle);
			var contentWidth = widthConstraint - horizontalSpace;
			var contentHeight = heightConstraint - verticalSpace;
			const double tolerance = 0.1;
			var availableWidth = Math.Max(currentSize.Width - contentWidth > tolerance ? contentWidth : widthConstraint, 0.1f);
			var availableHeight = Math.Max(currentSize.Height - contentHeight > tolerance ? contentHeight : heightConstraint, 0.1f);

			if (currentSize.Height - availableHeight > tolerance || currentSize.Width - availableWidth > tolerance)
			{
				return TryResizeImage(platformButton, image, new CGSize(availableWidth, availableHeight), shouldScaleUp: false, out _);
			}

			if (availableHeight - verticalSpace - currentSize.Height > tolerance &&
				availableWidth - horizontalSpace - currentSize.Width > tolerance &&
				currentSize.Height != _originalImageSize.Height &&
				currentSize.Width != _originalImageSize.Width)
			{
				return TryResizeImage(platformButton, image, new CGSize(contentWidth, contentHeight), shouldScaleUp: true, out _);
			}

			return false;
		}

		CGSize? GetFittedImageSize(UIImage image, Thickness padding, ButtonContentLayout layout, double borderWidth, bool hasTitle, double widthConstraint, double heightConstraint)
		{
			var cgImage = image?.CGImage;
			if (cgImage is null)
			{
				_originalCGImage = null;
				_originalImageSize = CGSize.Empty;
				return image?.Size;
			}

			RememberOriginalImage(image, cgImage);
			if (_originalImageSize.Width <= 0 || _originalImageSize.Height <= 0)
				return image.Size;

			var (horizontalSpace, verticalSpace) = GetSpaceAroundImage(padding, layout, borderWidth, hasTitle);
			var widthScale = double.IsNaN(widthConstraint) ? 1 : Math.Max(widthConstraint - horizontalSpace, 0.1) / (double)_originalImageSize.Width;
			var heightScale = double.IsNaN(heightConstraint) ? 1 : Math.Max(heightConstraint - verticalSpace, 0.1) / (double)_originalImageSize.Height;
			var scale = Math.Min(1, Math.Min(widthScale, heightScale));
			return new CGSize(_originalImageSize.Width * scale, _originalImageSize.Height * scale);
		}

		CGSize ApplyFittedImageSize(UIButton platformButton, UIImage image, CGSize fittedSize)
		{
			var currentSize = image.Size;
			// UIKit can report a size that differs by a fraction of a pixel.
			const double tolerance = 0.1;
			if (Math.Abs(currentSize.Width - fittedSize.Width) <= tolerance &&
				Math.Abs(currentSize.Height - fittedSize.Height) <= tolerance)
			{
				return currentSize;
			}

			return TryResizeImage(platformButton, image, fittedSize, shouldScaleUp: true, out var resizedImage)
				? resizedImage?.Size ?? currentSize
				: currentSize;
		}

		bool TryResizeImage(UIButton platformButton, UIImage image, CGSize size, bool shouldScaleUp, out UIImage resizedImage)
		{
			try
			{
				resizedImage = image.ResizeImageSource(size.Width, size.Height, _originalImageSize, shouldScaleUp);

				// Preserve AlwaysTemplate if explicitly set (e.g., by a tint behavior),
				// otherwise use AlwaysOriginal to prevent unwanted default tinting
				if (resizedImage?.RenderingMode != UIImageRenderingMode.AlwaysTemplate)
					resizedImage = resizedImage?.ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);

				platformButton.SetImage(resizedImage, UIControlState.Normal);
				if (resizedImage?.RenderingMode == UIImageRenderingMode.AlwaysTemplate)
				{
					// Publish the resized template before SizeChanged observers read the native image view.
					platformButton.ApplyPendingConfigurationUpdate();
					platformButton.LayoutIfNeeded();
				}

				return true;
			}
			catch (Exception)
			{
				Handler?.MauiContext?.CreateLogger<ButtonHandler>()?.LogWarning("Can not load Button ImageSource");
			}

			resizedImage = null;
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
			handler.PlatformView.UpdateContentLayout(button);
		}

		public static void MapText(IButtonHandler handler, Button button)
		{
			handler.PlatformView?.UpdateText(button);
			handler.UpdateValue(nameof(CharacterSpacing));
		}

		internal static void MapBorderWidth(IButtonHandler handler, Button button)
		{
			handler.PlatformView?.UpdateContentLayout(button);
		}

		void RestoreContentClipping(UIButton platformButton)
		{
			if (_clipsEmptyBounds)
			{
				platformButton.ClipsToBounds = false;
				_clipsEmptyBounds = false;
			}
		}

		private protected override void OnHandlerChangingCore(HandlerChangingEventArgs args)
		{
			if (args.OldHandler?.PlatformView is UIButton platformButton)
				RestoreContentClipping(platformButton);

			base.OnHandlerChangingCore(args);
			_originalImageSize = CGSize.Empty;
			_originalCGImage = null;
		}
	}
}
