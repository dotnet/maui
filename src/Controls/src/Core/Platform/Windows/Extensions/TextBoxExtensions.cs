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
				// Moving to the end of long text is expensive in WinUI. Before an Editor is
				// loaded, let the cursor and selection mappings apply the requested position.
				bool moveCursor = inputView is not Editor || platformControl.IsLoaded;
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
