using System;
using System.Runtime.CompilerServices;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Platform
{
	public static class SearchBarExtensions
	{
		static readonly NSString s_clearButtonKey = new("clearButton");

		internal static UITextField? GetSearchTextField(this UISearchBar searchBar)
		{
			if (OperatingSystem.IsIOSVersionAtLeast(13) || OperatingSystem.IsMacCatalystVersionAtLeast(13, 1))
			{
				return searchBar.SearchTextField;
			}

			// Search Subviews up to two levels deep
			// https://stackoverflow.com/a/58056700
			foreach (var child in searchBar.Subviews)
			{
				if (child is UITextField childTextField)
					return childTextField;

				foreach (var grandChild in child.Subviews)
				{
					if (grandChild is UITextField grandChildTextField)
						return grandChildTextField;
				}
			}

			return null;
		}

		internal static void UpdateBackground(this UISearchBar uiSearchBar, ISearchBar searchBar)
		{
			var background = searchBar.Background;

			switch (background)
			{
				case null:
					uiSearchBar.BarTintColor = UISearchBar.Appearance.BarTintColor;
					break;

				case SolidPaint solid:
					if (solid.Color == Colors.Transparent)
					{
						uiSearchBar.BackgroundImage = new UIImage();
						uiSearchBar.BarTintColor = UIColor.Clear;
					}
					else
					{
						uiSearchBar.BackgroundImage = null;
						uiSearchBar.BarTintColor = solid.Color.ToPlatform();
					}
					break;

				case GradientPaint gradientPaint:
					ViewExtensions.UpdateBackground(uiSearchBar, gradientPaint);
					break;
			}
		}

		public static void UpdateIsEnabled(this UISearchBar uiSearchBar, ISearchBar searchBar)
		{
			uiSearchBar.UserInteractionEnabled = searchBar.IsEnabled;
		}

		public static void UpdateText(this UISearchBar uiSearchBar, ISearchBar searchBar)
		{
			uiSearchBar.Text = searchBar.Text;
		}

		public static void UpdatePlaceholder(this UISearchBar uiSearchBar, ISearchBar searchBar, UITextField? textField)
		{
			textField ??= uiSearchBar.GetSearchTextField();

			if (textField == null)
				return;

			var placeholder = searchBar.Placeholder ?? string.Empty;
			var placeholderColor = searchBar.PlaceholderColor is Color color ? color.ToPlatform() : ColorExtensions.PlaceholderColor;
			textField.AttributedPlaceholder = new NSAttributedString(str: placeholder, foregroundColor: placeholderColor);
			textField.AttributedPlaceholder.WithCharacterSpacing(searchBar.CharacterSpacing);
		}

		public static void UpdateFont(this UISearchBar uiSearchBar, ITextStyle textStyle, IFontManager fontManager)
		{
			uiSearchBar.UpdateFont(textStyle, fontManager, null);
		}

		public static void UpdateFont(this UISearchBar uiSearchBar, ITextStyle textStyle, IFontManager fontManager, UITextField? textField)
		{
			textField ??= uiSearchBar.GetSearchTextField();

			if (textField == null)
				return;

			textField.UpdateFont(textStyle, fontManager);
		}

		public static void UpdateVerticalTextAlignment(this UISearchBar uiSearchBar, ISearchBar searchBar)
		{
			uiSearchBar.UpdateVerticalTextAlignment(searchBar, null);
		}

		public static void UpdateVerticalTextAlignment(this UISearchBar uiSearchBar, ISearchBar searchBar, UITextField? textField)
		{
			textField ??= uiSearchBar.GetSearchTextField();

			if (textField == null)
				return;

			textField.VerticalAlignment = searchBar.VerticalTextAlignment.ToPlatformVertical();
		}

		public static void UpdateMaxLength(this UISearchBar uiSearchBar, ISearchBar searchBar)
		{
			var maxLength = searchBar.MaxLength;

			if (maxLength == -1)
				maxLength = int.MaxValue;

			var currentControlText = uiSearchBar.Text;

			if (currentControlText?.Length > maxLength)
				uiSearchBar.Text = currentControlText.Substring(0, maxLength);
		}

		public static void UpdateIsReadOnly(this UISearchBar uiSearchBar, ISearchBar searchBar)
		{
			uiSearchBar.UserInteractionEnabled = !(searchBar.IsReadOnly || searchBar.InputTransparent);
		}

		internal static bool ShouldShowCancelButton(this ISearchBar searchBar) =>
			searchBar.AllowsCancelButton() && !string.IsNullOrEmpty(searchBar.Text);

		// Tag used to identify the cancel button color overlay view added on iOS 26+.
		// Value 0x53424343 encodes "SBCC" (SearchBarCancelColor) to avoid collisions with system-assigned tags.
		internal const nint CancelButtonColorOverlayTag = unchecked((nint)0x53424343);

		static readonly ConditionalWeakTable<UISearchBar, CancelButtonOverlayState> s_overlayStates = new();

		sealed record CancelButtonOverlayState(UIView Overlay, UIButton Button, UIImageView Icon, CGSize Size, UIColor Color);

		static UIButton? FindCancelButton(UISearchBar searchBar) =>
			searchBar.FindDescendantView<UIButton>(button => button.FindParent(view => view is UITextField) == null);

		internal static bool HasStaleCancelButtonOverlay(this UISearchBar searchBar)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26))
				return false;

			// Keep the native wrappers with the overlay so collecting a wrapper does not
			// turn an otherwise unchanged edit into another descendant search.
			if (s_overlayStates.TryGetValue(searchBar, out var state) &&
				state.Button.Handle != IntPtr.Zero && state.Icon.Handle != IntPtr.Zero &&
				state.Overlay.Handle != IntPtr.Zero &&
				state.Button.Superview is UIView cachedParent &&
				state.Overlay.Superview == cachedParent &&
				state.Button.IsDescendantOfView(searchBar) &&
				state.Icon.IsDescendantOfView(state.Button))
			{
				var cachedSize = cachedParent.ConvertRectFromView(state.Icon.Frame, state.Icon.Superview).Size;
				return cachedSize.Width > 0 && cachedSize.Height > 0 && state.Size != cachedSize;
			}

			if (FindCancelButton(searchBar) is not UIButton button ||
				button.Superview is not UIView parent ||
				button.FindDescendantView<UIImageView>() is not UIImageView icon)
			{
				return false;
			}

			var size = parent.ConvertRectFromView(icon.Frame, icon.Superview).Size;
			// None of the cached parts matched; only remap once UIKit has a usable icon.
			return size.Width > 0 && size.Height > 0;
		}

		internal static bool UpdateCancelButtonVisibility(this UISearchBar uiSearchBar, ISearchBar searchBar) =>
			uiSearchBar.SetCancelButtonVisibility(searchBar.ShouldShowCancelButton());

		internal static bool SetCancelButtonVisibility(this UISearchBar uiSearchBar, bool showCancelButton)
		{
			var changed = uiSearchBar.ShowsCancelButton != showCancelButton;
			if (changed)
				uiSearchBar.ShowsCancelButton = showCancelButton;

			// A steady hidden state has no overlay to find unless we still track one.
			if (!uiSearchBar.ShowsCancelButton && OperatingSystem.IsIOSVersionAtLeast(26) &&
				(changed || s_overlayStates.TryGetValue(uiSearchBar, out _)))
			{
				RemoveCancelButtonOverlay(uiSearchBar);
			}

			return changed;
		}

		public static void UpdateCancelButton(this UISearchBar uiSearchBar, ISearchBar searchBar)
		{
			uiSearchBar.UpdateCancelButtonVisibility(searchBar);
			uiSearchBar.UpdateCancelButtonColor(searchBar);
		}

		internal static void UpdateCancelButtonColor(this UISearchBar uiSearchBar, ISearchBar searchBar)
		{
			if (!uiSearchBar.ShowsCancelButton)
			{
				return;
			}

			// We can't cache the cancel button reference because iOS drops it when it's not displayed
			// and creates a brand new one when necessary, so we have to look for it each time.
			// Exclude UIButton instances that are descendants of UITextField — those are the
			// text-clear button inside the search field, not the cancel button outside it.
			var cancelButton = FindCancelButton(uiSearchBar);
			var useOverlay = OperatingSystem.IsIOSVersionAtLeast(26);

			if (searchBar.CancelButtonColor is { } color)
			{
				if (cancelButton is not null)
					ApplyCancelButtonColor(cancelButton, color.ToPlatform());

				// UIKit may create or replace the button during layout or a theme transition.
				if (useOverlay || OperatingSystem.IsMacCatalyst())
				{
					if (useOverlay && cancelButton is null)
						RemoveCancelButtonOverlay(uiSearchBar);
					ScheduleCancelButtonColor(new(uiSearchBar), new(searchBar), (uiSearchBar as MauiSearchBar)?.AttachmentVersion, useOverlay, 0);
				}
			}
			else if (useOverlay)
			{
				// CancelButtonColor was cleared — remove any overlay we previously added
				RemoveCancelButtonOverlay(uiSearchBar);
			}
		}

		static void ApplyCancelButtonColor(UIButton button, UIColor color)
		{
			button.SetTitleColor(color, UIControlState.Normal);
			button.SetTitleColor(color, UIControlState.Highlighted);
			button.SetTitleColor(color, UIControlState.Disabled);

			// Mac Catalyst uses an icon rather than a title.
			if (OperatingSystem.IsMacCatalyst() || button.TraitCollection.UserInterfaceIdiom == UIUserInterfaceIdiom.Mac)
				button.TintColor = color;
		}

		static void ScheduleCancelButtonColor(WeakReference<UISearchBar> nativeView, WeakReference<ISearchBar> virtualView,
			int? attachmentVersion, bool useOverlay, int retryCount)
		{
			CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() =>
			{
				if (!nativeView.TryGetTarget(out var searchBar) ||
					(searchBar as MauiSearchBar)?.AttachmentVersion != attachmentVersion ||
					!searchBar.ShowsCancelButton ||
					!virtualView.TryGetTarget(out var view))
					return;

				var isMacCatalyst = OperatingSystem.IsMacCatalyst();
				if (isMacCatalyst)
				{
					// UIKit can install the cancel button during layout rather than when it is shown.
					searchBar.LayoutIfNeeded();
					if ((searchBar as MauiSearchBar)?.AttachmentVersion != attachmentVersion || !searchBar.ShowsCancelButton)
						return;
				}

				// The desired color may have changed since the update was queued.
				if (view.CancelButtonColor is not { } color)
				{
					if (useOverlay)
						RemoveCancelButtonOverlay(searchBar);
					return;
				}

				if (FindCancelButton(searchBar) is { } button)
				{
					var platformColor = color.ToPlatform();
					var nativeColor = isMacCatalyst ? button.TintColor : button.TitleColor(UIControlState.Normal);
					if (!object.Equals(nativeColor, platformColor))
						ApplyCancelButtonColor(button, platformColor);

					// The overlay keeps the icon colored when UIKit reapplies its own tint.
					if (!useOverlay || TryApplyCancelButtonOverlay(searchBar, button, platformColor))
						return;
				}

				if (retryCount < 2)
					ScheduleCancelButtonColor(nativeView, virtualView, attachmentVersion, useOverlay, retryCount + 1);
			});
		}

		static bool TryApplyCancelButtonOverlay(UISearchBar uiSearchBar, UIButton cancelButton, UIColor color)
		{
			var parentView = cancelButton.Superview;
			if (parentView == null)
				return false;

			// Find the UIImageView that UIButton uses to render the X icon.
			// We need its frame to determine the rendered image size.
			var iv = cancelButton.FindDescendantView<UIImageView>();
			if (iv == null)
				return true;

			// Convert the icon's frame from its local coordinate space to the parent view.
			var iconFrameInParent = parentView.ConvertRectFromView(iv.Frame, iv.Superview);
			if (iconFrameInParent.Width <= 0 || iconFrameInParent.Height <= 0)
			{
				// The cancel button hasn't been laid out yet (e.g. on initial load when
				// CancelButtonColor is set via AppThemeBinding before the view appears).
				// Retry after the next layout pass (up to two times) so we get a valid frame.
				return false;
			}

			var imageSize = iconFrameInParent.Size;
			if (uiSearchBar.ViewWithTag(CancelButtonColorOverlayTag) is UIView existingOverlay)
			{
				if (existingOverlay.Superview == parentView &&
					s_overlayStates.TryGetValue(uiSearchBar, out var state) &&
					state.Overlay.Handle == existingOverlay.Handle && state.Button.Handle == cancelButton.Handle &&
					state.Icon.Handle == iv.Handle &&
					state.Size == imageSize && state.Color.Equals(color))
				{
					return true;
				}

				existingOverlay.RemoveFromSuperview();
			}

			// Render the xmark icon in the requested color using CoreGraphics.
			// AlwaysOriginal prevents UIKit from re-tinting the baked image.
			var xmarkImage = UIImage.GetSystemImage("xmark");
			if (xmarkImage == null)
				return true;

			var renderer = new UIGraphicsImageRenderer(imageSize, new UIGraphicsImageRendererFormat
			{
				Opaque = false,
				Scale = 0,
			});

			var coloredImage = renderer.CreateImage(_ =>
			{
				xmarkImage.Draw(new CGRect(CGPoint.Empty, imageSize));
				var ctx = UIGraphics.GetCurrentContext();
				if (ctx != null)
				{
					ctx.SetBlendMode(CGBlendMode.SourceIn);
					ctx.SetFillColor(color.CGColor);
					ctx.FillRect(new CGRect(CGPoint.Empty, imageSize));
				}
			}).ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);

			// Add the overlay as the last (topmost) sibling of the cancel button.
			// Use Auto Layout constraints so the overlay stays centered over the X icon
			// on rotation, multitasking split view, or dynamic type changes.
			var overlay = new UIImageView
			{
				Image = coloredImage,
				ContentMode = UIViewContentMode.ScaleAspectFit,
				Tag = CancelButtonColorOverlayTag,
				UserInteractionEnabled = false,
				TranslatesAutoresizingMaskIntoConstraints = false,
			};

			parentView.AddSubview(overlay);
			s_overlayStates.Remove(uiSearchBar);
			s_overlayStates.Add(uiSearchBar, new(overlay, cancelButton, iv, imageSize, color));

			NSLayoutConstraint.ActivateConstraints(new NSLayoutConstraint[]
			{
				overlay.CenterXAnchor.ConstraintEqualTo(cancelButton.CenterXAnchor),
				overlay.CenterYAnchor.ConstraintEqualTo(cancelButton.CenterYAnchor),
				overlay.WidthAnchor.ConstraintEqualTo(imageSize.Width),
				overlay.HeightAnchor.ConstraintEqualTo(imageSize.Height),
			});
			return true;
		}

		static void RemoveCancelButtonOverlay(UISearchBar uiSearchBar)
		{
			s_overlayStates.Remove(uiSearchBar);
			// UIView.ViewWithTag searches the entire subtree recursively, so it finds the overlay
			// regardless of where it was placed in the search bar's view hierarchy.
			uiSearchBar.ViewWithTag(CancelButtonColorOverlayTag)?.RemoveFromSuperview();
		}

		internal static void UpdateSearchIcon(this UISearchBar uiSearchBar, ISearchBar searchBar)
		{
			var textField = uiSearchBar.FindDescendantView<UITextField>();

			if (textField?.LeftView is not UIImageView iconView || iconView.Image is null)
				return;

			if (searchBar.SearchIconColor is not null)
			{
				iconView.Image = iconView.Image.ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate);
				iconView.TintColor = searchBar.SearchIconColor.ToPlatform();
			}

		}

		public static void UpdateIsTextPredictionEnabled(this UISearchBar uiSearchBar, ISearchBar searchBar, UITextField? textField = null)
		{
			textField ??= uiSearchBar.GetSearchTextField();

			if (textField == null)
				return;

			if (searchBar.IsTextPredictionEnabled)
				textField.AutocorrectionType = UITextAutocorrectionType.Yes;
			else
				textField.AutocorrectionType = UITextAutocorrectionType.No;
		}

		public static void UpdateIsSpellCheckEnabled(this UISearchBar uiSearchBar, ISearchBar searchBar, UITextField? textField = null)
		{
			textField ??= uiSearchBar.GetSearchTextField();

			if (textField == null)
				return;

			if (searchBar.IsSpellCheckEnabled)
				textField.SpellCheckingType = UITextSpellCheckingType.Yes;
			else
				textField.SpellCheckingType = UITextSpellCheckingType.No;
		}

		public static void UpdateKeyboard(this UISearchBar uiSearchBar, ISearchBar searchBar)
		{
			var keyboard = searchBar.Keyboard;

			uiSearchBar.ApplyKeyboard(keyboard);

			if (keyboard is not CustomKeyboard)
			{
				uiSearchBar.UpdateIsTextPredictionEnabled(searchBar);
				uiSearchBar.UpdateIsSpellCheckEnabled(searchBar);
			}

			uiSearchBar.ReloadInputViews();
		}

		public static void UpdateReturnType(this UISearchBar uiSearchBar, ISearchBar searchBar)
		{
			uiSearchBar.ReturnKeyType = searchBar.ReturnType.ToPlatform();
		}

		internal static void UpdateCursorPosition(this UITextField textField, ISearchBar searchBar, MauiSearchBar? platformView)
		{
			var selectedTextRange = textField.SelectedTextRange;
			if (selectedTextRange is null)
			{
				return;
			}

			if (textField.GetOffsetFromPosition(textField.BeginningOfDocument, selectedTextRange.Start) != searchBar.CursorPosition)
			{
				UpdateCursorSelection(textField, searchBar, platformView);
			}
		}

		internal static void UpdateSelectionLength(this UITextField textField, ISearchBar searchBar, MauiSearchBar? platformView)
		{
			var selectedTextRange = textField.SelectedTextRange;
			if (selectedTextRange is null)
			{
				return;
			}

			if (textField.GetOffsetFromPosition(selectedTextRange.Start, selectedTextRange.End) != searchBar.SelectionLength)
			{
				UpdateCursorSelection(textField, searchBar, platformView);
			}
		}

		// Updates the UITextField.SelectedTextRange based on ISearchBar.CursorPosition and ISearchBar.SelectionLength.
		static void UpdateCursorSelection(UITextField textField, ISearchBar searchBar, MauiSearchBar? platformView)
		{
			if (searchBar.IsReadOnly)
			{
				return;
			}

			// Capture current values to avoid reading stale values after async dispatch
			int cursorPosition = searchBar.CursorPosition;
			int selectionLength = searchBar.SelectionLength;

			if (searchBar.IsFocused)
			{
				DispatchSelectionUpdate(textField, cursorPosition, selectionLength, platformView);
			}
			else
			{
				UpdateSelection(textField, cursorPosition, selectionLength);
			}
		}

		static void DispatchSelectionUpdate(UITextField textField, int cursorPosition, int selectionLength, MauiSearchBar? platformView)
		{
			var attachmentVersion = platformView?.AttachmentVersion;
			CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() =>
			{
				if (attachmentVersion == platformView?.AttachmentVersion)
					UpdateSelection(textField, cursorPosition, selectionLength);
			});
		}

		static void UpdateSelection(UITextField textField, int cursorPosition, int selectionLength)
		{
			if (textField is not null && textField.Handle != IntPtr.Zero)
			{
				UITextPosition start = GetSelectionStart(textField, cursorPosition, out int startOffset);
				UITextPosition end = GetSelectionEnd(textField, start, startOffset, selectionLength);
				textField.SelectedTextRange = textField.GetTextRange(start, end);
			}
		}

		static UITextPosition GetSelectionStart(this UITextField textField, int cursorPosition, out int startOffset)
		{
			int textLength = textField.Text?.Length ?? 0;

			startOffset = Math.Max(0, Math.Min(textLength, cursorPosition));
			return textField.GetPosition(textField.BeginningOfDocument, startOffset) ?? textField.BeginningOfDocument;
		}

		static UITextPosition GetSelectionEnd(UITextField textField, UITextPosition start, int startOffset, int selectionLength)
		{
			int textLength = textField.Text?.Length ?? 0;
			int endOffset = Math.Max(startOffset, Math.Min(textLength, startOffset + selectionLength));
			var end = textField.GetPosition(start, endOffset - startOffset);
			return end ?? start;
		}
		internal static UIButton? GetClearButton(this UISearchBar searchBar) =>
			searchBar.GetSearchTextField()?.ValueForKey(s_clearButtonKey) as UIButton;
	}
}