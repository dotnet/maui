using System;
using System.Collections.Generic;
using System.Text;
#if ANDROID
using Android.Text;
#endif

namespace Microsoft.Maui
{
	internal interface ITextInputWithNativeEcho
	{
		void SetTextFromEchoingHandler(IElementHandler handler, string text, bool rejectedNativeEdit);
	}

	public static class ITextInputExtensions
	{
		public static void UpdateText(this ITextInput textInput, string? text) =>
			UpdateTextCore(textInput, text, null);

		internal static void UpdateTextFromEchoingHandler(this ITextInput textInput, IElementHandler? handler, string? text) =>
			UpdateTextCore(textInput, text, handler);

		static void UpdateTextCore(ITextInput textInput, string? text, IElementHandler? echoingHandler)
		{
			// Even though <null> is technically different to "", it has no
			// functional difference to apps. Thus, hide it.
			var mauiText = textInput.Text ?? string.Empty;
			var platformText = text ?? string.Empty;

			var maxLength = textInput.MaxLength;

			if (maxLength >= 0 && platformText.Length > maxLength)
				platformText = platformText.Substring(0, maxLength);

			if (mauiText != platformText)
				textInput.SetTextFromHandler(platformText, echoingHandler);
		}

		internal static void SetTextFromHandler(this ITextInput textInput, string text, IElementHandler? echoingHandler, bool rejectedNativeEdit = false)
		{
			if (echoingHandler is not null && textInput is ITextInputWithNativeEcho input)
				input.SetTextFromEchoingHandler(echoingHandler, text, rejectedNativeEdit);
			else
				textInput.Text = text;
		}

#if __IOS__
		public static bool TextWithinMaxLength(this ITextInput textInput, string? text, Foundation.NSRange range, string replacementString) =>
			TextWithinMaxLength(textInput, text, range, replacementString, null);

		internal static bool TextWithinMaxLength(this ITextInput textInput, string? text, Foundation.NSRange range, string replacementString, IElementHandler? echoingHandler)
		{
			var currLength = text?.Length ?? 0;

			// fix a crash on undo
			if (range.Length + range.Location > currLength)
				return false;

			if (textInput.MaxLength < 0)
				return true;

			var addLength = replacementString?.Length ?? 0;
			var remLength = range.Length;

			var newLength = currLength + addLength - remLength;

			var shouldChange = newLength <= textInput.MaxLength;

			// cut text when user is pasting a text longer that maxlength
			if(!shouldChange && !string.IsNullOrWhiteSpace(replacementString) && replacementString!.Length >= textInput.MaxLength)
				textInput.SetTextFromHandler(replacementString!.Substring(0, textInput.MaxLength), echoingHandler, rejectedNativeEdit: true);

			return shouldChange;
		}

		internal static void UpdateCursorPosition(this ITextInput textInput, int cursorPosition)
		{
			if (textInput.CursorPosition != cursorPosition)
			{
				textInput.CursorPosition = cursorPosition;
			}
		}
#endif

#if ANDROID
		public static void UpdateText(this ITextInput textInput, TextChangedEventArgs e) =>
			textInput.UpdateText(GetPlatformText(e));

		internal static void UpdateTextFromEchoingHandler(this ITextInput textInput, IElementHandler handler, TextChangedEventArgs e) =>
			textInput.UpdateTextFromEchoingHandler(handler, GetPlatformText(e));

		static string? GetPlatformText(TextChangedEventArgs e) =>
			e.Text is Java.Lang.ICharSequence cs ? cs.ToString() : e.Text is not null ? String.Concat(e.Text) : null;
#endif
	}
}
