using System;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Graphics;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Platform
{
	public static class TextFieldExtensions
	{
		public static void UpdateText(this UITextField textField, IEntry entry)
		{
			textField.Text = entry.Text;
		}

		public static void UpdateTextColor(this UITextField textField, ITextStyle textStyle)
		{
			var textColor = textStyle.TextColor;

			if (textColor is not null)
			{
				textField.TextColor = textColor.ToPlatform(ColorExtensions.LabelColor);
			}
			else
			{
				textField.TextColor = ColorExtensions.LabelColor;
			}
		}

		public static void UpdateIsPassword(this UITextField textField, IEntry entry)
		{
			if (entry.IsPassword && textField.IsFirstResponder)
			{
				var currentText = textField.Text;
				textField.Enabled = false;
				textField.SecureTextEntry = true;
				textField.Enabled = entry.IsEnabled;
				textField.BecomeFirstResponder();
				if (!string.IsNullOrEmpty(currentText) && textField is MauiTextField mauiTextField)
				{
					mauiTextField.SuppressTextPropertySet(true);
					try
					{
						textField.Text = string.Empty;
						textField.InsertText(currentText);
					}
					finally
					{
						mauiTextField.SuppressTextPropertySet(false);
					}
				}
			}
			else
			{
				textField.SecureTextEntry = entry.IsPassword;
			}
#if MACCATALYST
			textField.TextContentType = UITextContentType.OneTimeCode;
#endif
		}

		public static void UpdateHorizontalTextAlignment(this UITextField textField, ITextAlignment textAlignment)
		{
			textField.TextAlignment = textAlignment.HorizontalTextAlignment.ToPlatformHorizontal(textField.EffectiveUserInterfaceLayoutDirection);
		}

		public static void UpdateVerticalTextAlignment(this UITextField textField, ITextAlignment textAlignment)
		{
			textField.VerticalAlignment = textAlignment.VerticalTextAlignment.ToPlatformVertical();
		}

		public static void UpdateIsTextPredictionEnabled(this UITextField textField, IEntry entry)
		{
			if (entry.IsTextPredictionEnabled)
				textField.AutocorrectionType = UITextAutocorrectionType.Yes;
			else
				textField.AutocorrectionType = UITextAutocorrectionType.No;
		}

		public static void UpdateIsSpellCheckEnabled(this UITextField textField, IEntry entry)
		{
			if (entry.IsSpellCheckEnabled)
				textField.SpellCheckingType = UITextSpellCheckingType.Yes;
			else
				textField.SpellCheckingType = UITextSpellCheckingType.No;
		}

		public static void UpdateMaxLength(this UITextField textField, IEntry entry)
		{
			var attributedText = textField.AttributedText;
			var newText = attributedText.TrimToMaxLength(entry.MaxLength);
			if (newText is not null && !ReferenceEquals(attributedText, newText))
			{
				textField.AttributedText = newText;
			}
		}

		public static void UpdatePlaceholder(this UITextField textField, IEntry entry, Color? defaultPlaceholderColor = null)
		{
			var placeholder = entry.Placeholder;
			if (placeholder == null)
			{
				textField.AttributedPlaceholder = null;
				return;
			}

			var placeholderColor = entry.PlaceholderColor;
			var foregroundColor = placeholderColor ?? defaultPlaceholderColor;

			textField.AttributedPlaceholder = foregroundColor == null
 				? new NSAttributedString(placeholder)
 				: new NSAttributedString(str: placeholder, foregroundColor: foregroundColor.ToPlatform());

			textField.AttributedPlaceholder.WithCharacterSpacing(entry.CharacterSpacing);
		}

		public static void UpdateIsReadOnly(this UITextField textField, IEntry entry)
		{
			if (textField is not MauiTextField mauiTextField)
			{
				textField.UserInteractionEnabled = !(entry.IsReadOnly || entry.InputTransparent);
				return;
			}

			mauiTextField.IsReadOnly = entry.IsReadOnly;
			textField.UserInteractionEnabled = mauiTextField.IsEntryInteractionEnabled(entry);
			if (mauiTextField.RestrictsReadOnlyFocus && textField.IsFirstResponder)
			{
				textField.ResignFirstResponder();
			}
		}

		public static void UpdateFont(this UITextField textField, ITextStyle textStyle, IFontManager fontManager)
		{
			var uiFont = fontManager.GetFont(textStyle.Font, UIFont.LabelFontSize);
			textField.Font = uiFont;
		}

		public static void UpdateReturnType(this UITextField textField, IEntry entry)
		{
			textField.ReturnKeyType = entry.ReturnType.ToPlatform();
		}

		public static void UpdateCharacterSpacing(this UITextField textField, ITextStyle textStyle)
		{
			var textAttr = textField.AttributedText?.WithCharacterSpacing(textStyle.CharacterSpacing);
			if (textAttr != null)
				textField.AttributedText = textAttr;

			textAttr = textField.AttributedPlaceholder?.WithCharacterSpacing(textStyle.CharacterSpacing);
			if (textAttr != null)
				textField.AttributedPlaceholder = textAttr;
		}

		public static void UpdateKeyboard(this UITextField textField, IEntry entry)
		{
			var keyboard = entry.Keyboard;

			textField.ApplyKeyboard(keyboard);

			if (keyboard is not CustomKeyboard)
			{
				textField.UpdateIsTextPredictionEnabled(entry);
				textField.UpdateIsSpellCheckEnabled(entry);
			}

			textField.ReloadInputViews();
		}

		public static void UpdateCursorPosition(this UITextField textField, IEntry entry)
		{
			var selectedTextRange = textField.SelectedTextRange;
			if (selectedTextRange == null)
				return;
			if (textField.GetOffsetFromPosition(textField.BeginningOfDocument, selectedTextRange.Start) != entry.CursorPosition)
				UpdateCursorSelection(textField, entry);
		}

		public static void UpdateSelectionLength(this UITextField textField, IEntry entry)
		{
			var selectedTextRange = textField.SelectedTextRange;
			if (selectedTextRange == null)
				return;
			if (textField.GetOffsetFromPosition(selectedTextRange.Start, selectedTextRange.End) != entry.SelectionLength)
				UpdateCursorSelection(textField, entry);
		}

		/* Updates both the IEntry.CursorPosition and IEntry.SelectionLength properties. */
		static void UpdateCursorSelection(this UITextField textField, IEntry entry)
		{
			if (!entry.IsReadOnly)
			{
				UITextPosition start = GetSelectionStart(textField, entry, out int startOffset);
				UITextPosition end = GetSelectionEnd(textField, entry, start, startOffset);

				textField.SelectedTextRange = textField.GetTextRange(start, end);
			}
		}

		static UITextPosition GetSelectionStart(UITextField textField, IEntry entry, out int startOffset)
		{
			int cursorPosition = entry.CursorPosition;

			UITextPosition start = textField.GetPosition(textField.BeginningOfDocument, cursorPosition) ?? textField.EndOfDocument;
			startOffset = Math.Max(0, (int)textField.GetOffsetFromPosition(textField.BeginningOfDocument, start));

			if (startOffset != cursorPosition)
				entry.CursorPosition = startOffset;

			return start;
		}

		static UITextPosition GetSelectionEnd(UITextField textField, IEntry entry, UITextPosition start, int startOffset)
		{
			int selectionLength = entry.SelectionLength;
			int textFieldLength = textField.Text == null ? 0 : textField.Text.Length;
			// Get the desired range in respect to the actual length of the text we are working with
			UITextPosition end = textField.GetPosition(start, Math.Min(textFieldLength - entry.CursorPosition, selectionLength)) ?? start;
			int endOffset = Math.Max(startOffset, (int)textField.GetOffsetFromPosition(textField.BeginningOfDocument, end));

			int newSelectionLength = Math.Max(0, endOffset - startOffset);
			if (newSelectionLength != selectionLength)
				entry.SelectionLength = newSelectionLength;

			return end;
		}

		public static void UpdateClearButtonVisibility(this UITextField textField, IEntry entry)
		{
			if (entry.ClearButtonVisibility == ClearButtonVisibility.WhileEditing)
			{
				textField.ClearButtonMode = UITextFieldViewMode.WhileEditing;
				textField.UpdateClearButtonColor(entry);
			}
			else
				textField.ClearButtonMode = UITextFieldViewMode.Never;
		}

		internal static void UpdateClearButtonColor(this UITextField textField, ITextStyle textStyle)
		{
			if (textField.ValueForKey(new NSString("clearButton")) is UIButton clearButton)
			{
				if (textStyle.TextColor is null)
				{
					// Setting TintColor to null allows the system to automatically apply the appropriate color based on the current theme (light or dark mode)
					clearButton.TintColor = null;
					// SetImage(null) releases the custom tinted bitmap so UIKit restores its system default.
					// The color path (else branch) reads ImageForState(.Highlighted) to get that original
					// image as the source for tinting. Without these calls, TintColor=null has no visual effect.
					clearButton.SetImage(null, UIControlState.Normal);
					clearButton.SetImage(null, UIControlState.Highlighted);
				}
				else
				{
					// On a null→color transition, UIKit restores the system image after SetImage(null),
					// so ImageForState(Highlighted) returns the system clear button image as the tinting source.
					UIImage? defaultClearImage = clearButton.ImageForState(UIControlState.Highlighted);
					clearButton.TintColor = textStyle.TextColor.ToPlatform();

					var tintedClearImage = GetClearButtonTintImage(
						defaultClearImage,
						textStyle.TextColor.ToPlatform(),
						(nfloat)textField.GetDisplayScale());
					if (tintedClearImage is not null)
					{
						clearButton.SetImage(tintedClearImage, UIControlState.Normal);
						clearButton.SetImage(tintedClearImage, UIControlState.Highlighted);
					}
				}
			}
		}

		internal static UIImage? GetClearButtonTintImage(UIImage? image, UIColor color, nfloat scale)
		{
			if (image is null)
			{
				return null;
			}

			var size = image.Size;

			var renderer = new UIGraphicsImageRenderer(size, new UIGraphicsImageRendererFormat()
			{
				Opaque = false,
				Scale = scale,
			});

			if (renderer is null)
			{
				return null;
			}

			return renderer.CreateImage((context) =>
			{
				// Draw a bitmap-backed copy of the clear button's image rather than the image itself.
				// Drawing the image directly produced reduced alpha, and since the SourceIn fill below
				// caps the final color's alpha at the drawn shape's alpha, that reduced alpha made the
				// tinted clear button appear dimmed. Drawing a plain CGImage-backed UIImage avoids this
				// and renders at full opacity.
				var bitmapImage = image.CGImage is CGImage cgImage
					? new UIImage(cgImage, image.CurrentScale, image.Orientation)
					: image;
				// bitmapImage's Size can be smaller than the original image's Size, so drawing it at
				// CGPoint.Empty shifts it to the top-left instead of centering it. Center it manually
				// to preserve the original image's rendered position.
				var origin = new CGPoint((size.Width - bitmapImage.Size.Width) / 2, (size.Height - bitmapImage.Size.Height) / 2);
				bitmapImage.Draw(origin, CGBlendMode.Normal, 1.0f);
				color.ColorWithAlpha(1.0f).SetFill();

				var rect = new CGRect(CGPoint.Empty.X, CGPoint.Empty.Y, image.Size.Width, image.Size.Height);
				context?.FillRect(rect, CGBlendMode.SourceIn);
			});
		}

		internal static void AddMauiDoneAccessoryView(this UITextField textField, IViewHandler handler)
		{
#if !MACCATALYST
			var accessoryView = new MauiDoneAccessoryView();
			accessoryView.SetDataContext(handler);
			accessoryView.SetDoneClicked(OnDoneClicked);
			textField.InputAccessoryView = accessoryView;
#endif
		}

		static void OnDoneClicked(object sender)
		{
			if (sender is IEntryHandler entryHandler)
			{
				entryHandler.PlatformView.ResignFirstResponder();
				entryHandler.VirtualView.Completed();
			}
		}
	}
}
