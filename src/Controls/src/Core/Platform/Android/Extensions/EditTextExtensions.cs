#nullable disable
using System;
using Android.Text;
using Android.Widget;
using AndroidX.Core.Widget;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Platform.Android;
using Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;
using Microsoft.Maui.Platform;

namespace Microsoft.Maui.Controls.Platform
{
	public static class EditTextExtensions
	{
		public static void UpdateImeOptions(this EditText editText, Entry entry)
		{
			var imeOptions = entry.OnThisPlatform().ImeOptions().ToPlatform();

			editText.ImeOptions = imeOptions;
		}

		internal static string GetTransformedText(EditText editText, string text, ITextElement textElement)
		{
			var inputType = editText.InputType;

			// A read-only EditText has no InputType flags (TYPE_NULL), so check what sets the password ones too:
			// IsPassword on an Entry, the keyboard on other inputs
			bool isPasswordEnabled =
				(textElement is Entry entry ? entry.IsPassword : textElement is InputView inputView && inputView.Keyboard == Keyboard.Password) ||
				(inputType.HasFlag(InputTypes.ClassText) &&
					inputType.HasFlag(InputTypes.TextVariationPassword)) ||
				(inputType.HasFlag(InputTypes.ClassNumber) &&
					inputType.HasFlag(InputTypes.NumberVariationPassword));

			return textElement.UpdateFormsText(text,
				isPasswordEnabled ? TextTransform.None : textElement.TextTransform);
		}

		public static void UpdateText(this EditText editText, InputView inputView)
		{
			var newText = GetTransformedText(editText, inputView.Text, inputView);
			if (PlatformInterop.SetTextIfChanged(editText, newText))
				MoveSelectionToEnd(editText, newText);
		}

		internal static void UpdateText(this EditText editText, SearchHandler searchHandler)
		{
			var query = searchHandler.Query;
			// Snapshot native text before calling the overridable Shell text transformation.
			var oldText = editText.Text ?? string.Empty;
			var newText = GetTransformedText(editText, query, searchHandler);
			if (oldText != newText)
			{
				editText.Text = newText;
				MoveSelectionToEnd(editText, newText);
			}
		}

		static void MoveSelectionToEnd(EditText editText, string newText) =>
			// Native filters and text callbacks can shorten the text before we move the caret.
			editText.SetSelection(Math.Min(newText.Length, editText.Length()));

		internal static void UpdateTextFromPlatform(this EditText editText, InputView inputView)
		{
			var newText = GetTransformedText(editText, inputView.Text, inputView);
			if (!PlatformInterop.TextMatches(editText, newText))
				ReplaceTextPreservingSelection(editText, newText);
		}

		internal static void UpdateTextFromPlatform(this EditText editText, SearchHandler searchHandler)
		{
			var query = searchHandler.Query;
			var oldText = editText.Text ?? string.Empty;
			var newText = GetTransformedText(editText, query, searchHandler);
			if (oldText != newText)
				ReplaceTextPreservingSelection(editText, newText);
		}

		static void ReplaceTextPreservingSelection(EditText editText, string newText)
		{
			// Use Editable.Replace() instead of SetTextKeepState() to avoid re-entering setText()
			// inside afterTextChanged.
			// SetTextKeepState() causes EmojiTextWatcher to crash with stale span positions
			// when a StringFormat binding updates the text programmatically.
			// https://github.com/dotnet/maui/issues/25728
			var editable = editText.EditableText;

			if (editable is not null)
			{
				// Preserve cursor position across the replace (matches SetTextKeepState behavior)
				int selStart = editText.SelectionStart;
				int selEnd = editText.SelectionEnd;

				editable.Replace(0, editable.Length(), newText);

				// Clamp selection to new text length before restoring
				int len = editText.Length();
				selStart = Math.Min(selStart, len);
				selEnd = Math.Min(selEnd, len);

				if (selStart >= 0 && selEnd >= selStart)
				{
					editText.SetSelection(selStart, selEnd);
				}
			}
			else
			{
				editText.SetTextKeepState(newText);
			}
		}
	}
}