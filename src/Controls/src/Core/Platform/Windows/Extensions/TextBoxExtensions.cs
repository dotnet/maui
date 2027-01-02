using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Controls;

namespace Microsoft.Maui.Controls.Platform
{
	internal static class TextBoxExtensions
	{
		public static void UpdateText(this TextBox platformControl, InputView inputView)
		{
			var hasFocus = platformControl.FocusState != UI.Xaml.FocusState.Unfocused;
			var passwordBox = platformControl as MauiPasswordTextBox;
			var isPassword = passwordBox?.IsPassword ?? false;
			var textTransform = inputView?.TextTransform ?? TextTransform.None;

			// Setting the text causes the cursor to be reset to position zero.
			// So, let's retain the current cursor position and calculate a new cursor
			// position if the text was modified by a Converter.
			var oldText = platformControl.Text ?? string.Empty;
			var newText = TextTransformUtilities.GetTransformedText(
				inputView?.Text,
				isPassword ? TextTransform.None : textTransform
				);

			if (oldText != newText)
			{
				bool moveCursor = platformControl.ShouldMoveCaretOnTextUpdate(inputView, newText.Length);
				int cursorPosition = moveCursor && hasFocus
					? platformControl.GetCursorPosition(newText.Length - oldText.Length)
					: newText.Length;

				if (passwordBox is not null)
					passwordBox.Password = newText;
				else
					platformControl.Text = newText;

				if (moveCursor)
				{
					platformControl.Select(cursorPosition, 0);
				}
			}
		}
	}

}
