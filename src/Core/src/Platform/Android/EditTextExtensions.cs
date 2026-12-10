using System;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Text;
using Android.Util;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Graphics;
using static Android.Views.View;
using static Android.Widget.TextView;

namespace Microsoft.Maui.Platform
{
	public static class EditTextExtensions
	{
		public static void UpdateText(this EditText editText, IEntry entry)
		{
			var previousTextLength = editText.Length();

			// Setting the text causes the cursor to reset to position zero
			// Therefore if:
			// User Types => VirtualView Updated => Triggers Native Update
			// Then it will cause the cursor to reset to position zero as the user typed
			editText.Text = entry.Text;
			editText.SetSelection(editText.Text?.Length ?? 0);

			// TODO ezhart The renderer sets the text to selected and shows the keyboard if the EditText is focused
		}

		public static void UpdateText(this EditText editText, IEditor editor)
		{
			// Setting the same text again would move the cursor to the end and drop the selection
			if ((editText.Text ?? string.Empty) == (editor.Text ?? string.Empty))
				return;

			editText.Text = editor.Text;
			editText.SetSelection(editText.Text?.Length ?? 0);
		}

		public static void UpdateTextColor(this EditText editText, ITextStyle entry)
		{
			editText.UpdateTextColor(entry.TextColor);
		}

		public static void UpdateTextColor(this EditText editText, Graphics.Color textColor)
		{
			if (textColor is not null && PlatformInterop.CreateEditTextColorStateList(editText.TextColors, textColor.ToPlatform()) is ColorStateList c)
			{
				editText.SetTextColor(c);
			}
			else if (textColor is null)
			{
				// Fallback to system default color
				if (OperatingSystem.IsAndroidVersionAtLeast(23) && editText.Context?.Theme is Resources.Theme theme)
				{
					using var ta = theme.ObtainStyledAttributes([global::Android.Resource.Attribute.TextColorPrimary]);
					var cs = ta.GetColorStateList(0);

					if (cs is not null)
					{
						int[] DisabledState = [-global::Android.Resource.Attribute.StateEnabled];
						int[] EnabledState = [global::Android.Resource.Attribute.StateEnabled];
						var state = editText.Enabled ? EnabledState : DisabledState;
						var color = new global::Android.Graphics.Color(cs.GetColorForState(state, Colors.Black.ToPlatform()));
						editText.SetTextColor(color);
					}
				}
			}
		}

		public static void UpdateIsPassword(this EditText editText, IEntry entry)
		{
			editText.SetInputType(entry);
		}

		public static void UpdateHorizontalTextAlignment(this EditText editText, ITextAlignment textAlignment)
		{
			editText.UpdateHorizontalAlignment(textAlignment.HorizontalTextAlignment);
		}

		public static void UpdateVerticalTextAlignment(this EditText editText, ITextAlignment entry)
		{
			editText.UpdateVerticalAlignment(entry.VerticalTextAlignment);
		}

		public static void UpdateIsTextPredictionEnabled(this EditText editText, IEntry entry)
		{
			editText.UpdateIsTextPredictionEnabled(entry as ITextInput);
		}

		public static void UpdateIsSpellCheckEnabled(this EditText editText, IEntry entry)
		{
			editText.UpdateIsSpellCheckEnabled(entry as ITextInput);
		}

		public static void UpdateIsTextPredictionEnabled(this EditText editText, IEditor editor)
		{
			editText.UpdateIsTextPredictionEnabled(editor as ITextInput);
		}

		public static void UpdateIsSpellCheckEnabled(this EditText editText, IEditor editor)
		{
			editText.UpdateIsSpellCheckEnabled(editor as ITextInput);
		}

		internal static void UpdateIsTextPredictionEnabled(this EditText editText, ITextInput textInput)
		{
			// Read-only text has no InputType (see SetInputType), and setting one would make it editable again
			if (textInput.IsReadOnly)
				return;

			var keyboard = textInput.Keyboard;

			// TextFlagAutoCorrect will correct "Whats" -> "What's"
			// TextFlagAutoCorrect should not be confused with TextFlagAutocomplete
			// Autocomplete property pertains to fields that will "self-fill" - like an "Address" input box that fills with your saved data
			if (textInput.IsTextPredictionEnabled)
				editText.InputType |= InputTypes.TextFlagAutoCorrect;
			else
				editText.InputType &= ~InputTypes.TextFlagAutoCorrect;
		}

		internal static void UpdateIsSpellCheckEnabled(this EditText editText, ITextInput textInput)
		{
			// Read-only text has no InputType (see SetInputType), and setting one would make it editable again
			if (textInput.IsReadOnly)
				return;

			// TextFlagNoSuggestions disables spellchecking (the red squiggly lines)
			if (!textInput.IsSpellCheckEnabled)
				editText.InputType |= InputTypes.TextFlagNoSuggestions;
			else
				editText.InputType &= ~InputTypes.TextFlagNoSuggestions;
		}

		public static void UpdateMaxLength(this EditText editText, IEntry entry) =>
			UpdateMaxLength(editText, entry.MaxLength);

		public static void UpdateMaxLength(this EditText editText, IEditor editor) =>
			UpdateMaxLength(editText, editor.MaxLength);

		public static void UpdateMaxLength(this EditText editText, int maxLength) =>
			PlatformInterop.UpdateMaxLength(editText, maxLength);

		public static void SetLengthFilter(this EditText editText, int maxLength) =>
			PlatformInterop.SetLengthFilter(editText, maxLength);

		public static void UpdatePlaceholder(this EditText editText, IPlaceholder textInput)
		{
			if (editText.Hint == textInput.Placeholder)
				return;

			editText.Hint = textInput.Placeholder;
		}

		public static void UpdatePlaceholderColor(this EditText editText, IPlaceholder placeholder)
		{
			editText.UpdatePlaceholderColor(placeholder.PlaceholderColor);
		}

		public static void UpdatePlaceholderColor(this EditText editText, Graphics.Color placeholderTextColor)
		{
			if (placeholderTextColor is not null && PlatformInterop.CreateEditTextColorStateList(editText.HintTextColors, placeholderTextColor.ToPlatform()) is ColorStateList c)
				editText.SetHintTextColor(c);
			else if (placeholderTextColor is null)
			{
				// Fallback to system default color
				var typedValue = new TypedValue();
				if (OperatingSystem.IsAndroidVersionAtLeast(23) &&
					editText.Context?.Theme is Resources.Theme theme &&
					theme.ResolveAttribute(global::Android.Resource.Attribute.TextColorHint, typedValue, true) &&
					editText.Resources?.GetColor(typedValue.ResourceId, theme) is global::Android.Graphics.Color color)
				{
					editText.SetHintTextColor(color);
				}
			}
		}

		public static void UpdateIsReadOnly(this EditText editText, IEntry entry)
		{
			editText.SetInputType(entry);
			editText.SetCursorVisible(!entry.IsReadOnly);
		}

		public static void UpdateKeyboard(this EditText editText, IEntry entry)
		{
			editText.SetInputType(entry);
		}

		public static void UpdateKeyboard(this EditText editText, IEditor editor)
		{
			editText.SetInputType(editor);
		}

		public static void UpdateIsReadOnly(this EditText editText, IEditor editor)
		{
			editText.SetInputType(editor);
			editText.SetCursorVisible(!editor.IsReadOnly);
		}

		// A read-only input can get focus but can't be typed into, so it hides a keyboard that another input left open
		internal static void HideSoftInputIfReadOnly(this View view, ITextInput textInput, bool hasFocus)
		{
			if (hasFocus && textInput.IsReadOnly)
				view.HideSoftInput();
		}

		public static void UpdateClearButtonVisibility(this EditText editText, IEntry entry)
		{
			if (entry?.Handler is not EntryHandler entryHandler)
			{
				return;
			}

			bool isFocused = editText.IsFocused;
			bool hasText = entry.Text?.Length > 0;

			bool shouldDisplayClearButton = entry.ClearButtonVisibility == ClearButtonVisibility.WhileEditing
				&& !entry.IsReadOnly
				&& hasText
				&& isFocused;

			if (shouldDisplayClearButton)
			{
				entryHandler.ShowClearButton();
			}
			else
			{
				entryHandler.HideClearButton();
			}
		}

		internal static void UpdateClearButtonColor(this EditText editText, Graphics.Color textColor, Drawable? clearButtonDrawable)
		{
			if (textColor is not null)
			{
				clearButtonDrawable?.SetColorFilter(textColor.ToPlatform(), FilterMode.SrcIn);
			}
			else
			{
				if (OperatingSystem.IsAndroidVersionAtLeast(23) && editText.Context?.Theme is Resources.Theme theme)
				{
					using var ta = theme.ObtainStyledAttributes([global::Android.Resource.Attribute.TextColorPrimary]);
					var cs = ta.GetColorStateList(0);

					if (cs is not null)
					{
						// Clear button is only visible when enabled, so just use the enabled state
						int[] enabledState = [global::Android.Resource.Attribute.StateEnabled];
						var color = new global::Android.Graphics.Color(cs.GetColorForState(enabledState, Colors.Black.ToPlatform()));
						clearButtonDrawable?.SetColorFilter(color, FilterMode.SrcIn);
					}
				}
				else
				{
					clearButtonDrawable?.ClearColorFilter();
				}
			}
		}

		public static void UpdateReturnType(this EditText editText, IEntry entry)
		{
			editText.ImeOptions = entry.ReturnType.ToPlatform();

			// Restart the input on the current focused EditText
			InputMethodManager? imm = (InputMethodManager?)editText.Context?.GetSystemService(Context.InputMethodService);
			imm?.RestartInput(editText);
		}

		public static int GetCursorPosition(this EditText editText, int cursorOffset = 0)
		{
			var newCursorPosition = editText.SelectionStart + cursorOffset;
			return Math.Max(0, newCursorPosition);
		}

		public static void UpdateCursorPosition(this EditText editText, ITextInput entry)
		{
			if (editText.SelectionStart != entry.CursorPosition)
				UpdateCursorSelection(editText, entry);
		}

		public static void UpdateSelectionLength(this EditText editText, ITextInput entry)
		{
			if ((editText.SelectionEnd - editText.SelectionStart) != entry.SelectionLength)
				UpdateCursorSelection(editText, entry);
		}

		/* Updates both the IEntry.CursorPosition and IEntry.SelectionLength properties. */
		static void UpdateCursorSelection(EditText editText, ITextInput entry)
		{
			if (!entry.IsReadOnly)// && editText.HasFocus)// || editText.RequestFocus()))//&& editText.RequestFocus())
			{
				int start = GetSelectionStart(editText, entry);
				int end = GetSelectionEnd(editText, entry, start);

				if (editText.IsFocused)
				{
					editText.Post(() =>
					{
						if (editText.IsAlive())
						{
							var length = editText.Length();
							var clampedStart = Math.Min(start, length);
							var clampedEnd = Math.Min(end, length);
							editText.SetSelection(clampedStart, clampedEnd);
						}
					});
				}
				else
				{
					editText.SetSelection(start, end);
				}
			}
		}

		static int GetSelectionStart(EditText editText, ITextInput entry)
		{
			int start = editText.Length();
			int cursorPosition = entry.CursorPosition;

			if (editText.Text != null)
			{
				// Capping cursorPosition to the end of the text if needed
				start = System.Math.Min(editText.Text.Length, cursorPosition);
			}

			if (start != cursorPosition)
			{
				// Update the interface if start was capped
				entry.CursorPosition = start;
			}

			return start;
		}

		static int GetSelectionEnd(EditText editText, ITextInput entry, int start)
		{
			int selectionLength = entry.SelectionLength;
			int end = Math.Max(start, Math.Min(editText.Length(), start + selectionLength));
			int newSelectionLength = Math.Max(0, end - start);

			// When the native EditText has a right-to-left selection (anchor > extent) that
			// exactly matches our start position and requested length, preserve the native
			// selection end to maintain the selection direction. We verify the native state
			// matches to avoid using stale values (e.g., during initial focus when
			// SelectionEnd is 0 and SelectionStart hasn't been updated yet).
			if (selectionLength > 0 &&
				start > editText.SelectionEnd &&
				editText.SelectionStart == start &&
				(start - editText.SelectionEnd) == selectionLength)
			{
				end = editText.SelectionEnd;
				newSelectionLength = selectionLength;
			}

			// Updating this property results in UpdateSelectionLength being called again messing things up
			if (newSelectionLength != selectionLength)
				entry.SelectionLength = newSelectionLength;
			return end;
		}

		public static int GetSelectedTextLength(this EditText editText)
		{
			return Math.Abs(editText.SelectionEnd - editText.SelectionStart);
		}

		internal static void SetInputType(this EditText editText, ITextInput textInput)
		{
			var previousCursorPosition = editText.SelectionStart;
			var previousSelectionEnd = editText.SelectionEnd;
			var keyboard = textInput.Keyboard;

			// Android can install its 5000-character single-line filter before the Editor's
			// MaxLength is mapped. Keep any existing limit, otherwise prevent native truncation.
			if (textInput is IEditor && OperatingSystem.IsAndroidVersionAtLeast(31) &&
				!Array.Exists(editText.GetFilters() ?? [], static filter => filter is InputFilterLengthFilter))
			{
				editText.SetLengthFilter(-1);
			}

			editText.InputType = keyboard.ToInputType();

			if (keyboard is not CustomKeyboard)
			{
				editText.UpdateIsTextPredictionEnabled(textInput);
				editText.UpdateIsSpellCheckEnabled(textInput);
			}

			if (textInput is IEntry entry)
			{
				if (entry.IsPassword)
				{
					if (editText.InputType.HasFlag(InputTypes.ClassText))
						editText.InputType |= InputTypes.TextVariationPassword;

					if (editText.InputType.HasFlag(InputTypes.ClassNumber))
						editText.InputType |= InputTypes.NumberVariationPassword;
				}
				else
				{
					if (editText.InputType.HasFlag(InputTypes.ClassText) &&
						editText.InputType.HasFlag(InputTypes.TextVariationPassword))
						editText.InputType &= ~InputTypes.TextVariationPassword;

					if (editText.InputType.HasFlag(InputTypes.ClassNumber) &&
						editText.InputType.HasFlag(InputTypes.NumberVariationPassword))
						editText.InputType &= ~InputTypes.NumberVariationPassword;
				}
			}

			if (textInput is IEditor)
				editText.InputType |= InputTypes.TextFlagMultiLine;

			if (keyboard == Keyboard.Numeric)
			{
				// InputType changes replace the listener; install it last and retain the final flags.
				var inputType = editText.InputType;
				editText.KeyListener = LocalizedDigitsKeyListener.Create(inputType);
				editText.SetRawInputType(inputType);
			}

			// Read-only text stays focusable. Without a key listener it isn't a text editor
			// (InputType becomes TYPE_NULL), so it can't be typed into and doesn't show the keyboard.
			if (textInput.IsReadOnly)
				editText.KeyListener = null;

			if (textInput is IElement element)
			{
				var services = element.Handler?.MauiContext?.Services;

				if (services == null)
					return;

				var fontManager = services.GetRequiredService<IFontManager>();
				editText.UpdateFont(textInput, fontManager);
			}

			// If we implement the OnSelectionChanged method, this method is called after a keyboard layout change with SelectionStart = 0,
			// Let's restore the cursor position and selection to their previous location.
			editText.SetSelection(previousCursorPosition, previousSelectionEnd);
		}

		internal static bool IsCompletedAction(this EditorActionEventArgs e, ImeAction currentInputImeFlag)
		{
			var actionId = e.ActionId;
			var evt = e.Event;

			// On API 34 it looks like they fixed the issue where the actionId is ImeAction.ImeNull when using a keyboard
			// so I'm just setting the actionId here to whatever the user has 
			if (actionId == ImeAction.ImeNull && evt?.KeyCode == Keycode.Enter)
			{
				actionId = currentInputImeFlag;
			}

			return
				actionId == ImeAction.Done ||
				actionId == currentInputImeFlag ||
				(actionId == ImeAction.ImeNull && evt?.KeyCode == Keycode.Enter && evt?.Action == KeyEventActions.Up);
		}

		/// <summary>
		/// Checks whether the touched position on the EditText is inbounds with clear button and clears if so.
		/// This will return True to handle OnTouch to prevent re-activating keyboard after clearing the text.
		/// </summary>
		/// <returns>True if clear button is clicked and Text is cleared. False if not.</returns>
		internal static bool HandleClearButtonTouched(this EditText? platformView, TouchEventArgs? touchEvent, Func<Drawable?>? getClearButtonDrawable)
		{
			if (platformView is null)
				return false;

			var motionEvent = touchEvent?.Event;
			if (motionEvent is null)
				return false;

			if (motionEvent.Action != MotionEventActions.Up)
				return false;

			var rBounds = getClearButtonDrawable?.Invoke()?.Bounds;

			if (rBounds is null)
			{
				// The button doesn't exist, or we can't retrieve it. 
				return false;
			}

			var buttonRect = GetClearButtonLocation(rBounds, platformView);

			if (!RectContainsMotionEvent(buttonRect, motionEvent))
			{
				return false;
			}

			platformView.Text = null;
			return true;
		}

		// Android.Graphics.Rect has a Containts(x,y) method, but it only takes `int` and the coordinates from
		// the motion event are `float`. The we use GetX() and GetY() so our coordinates are relative to the
		// bounds of the EditText.
		static bool RectContainsMotionEvent(global::Android.Graphics.Rect rect, MotionEvent motionEvent)
		{
			var x = motionEvent.GetX();

			if (x < rect.Left || x > rect.Right)
			{
				return false;
			}

			var y = motionEvent.GetY();

			if (y < rect.Top || y > rect.Bottom)
			{
				return false;
			}

			return true;
		}

		// Gets the location of the "Clear" button relative to the bounds of the EditText
		static global::Android.Graphics.Rect GetClearButtonLocation(global::Android.Graphics.Rect buttonRect, EditText platformView)
		{
			// Determine the top and bottom edges of the button
			// This assumes the button is vertically centered within the padded area of the EditText

			var buttonHeight = buttonRect.Height();
			var editAreaTop = platformView.PaddingTop;
			var editAreaHeight = platformView.Bottom - platformView.Top - platformView.PaddingTop - platformView.PaddingBottom;
			var editAreaVerticalCenter = editAreaTop + (editAreaHeight / 2);

			var topEdge = editAreaVerticalCenter - (buttonHeight / 2);
			var bottomEdge = topEdge + buttonHeight;

			// The horizontal location of the button depends on the layout direction
			var flowDirection = platformView.LayoutDirection;

			if (flowDirection == global::Android.Views.LayoutDirection.Ltr)
			{
				var rightEdge = platformView.Width - platformView.PaddingRight;
				var leftEdge = rightEdge - buttonRect.Width();

				return new global::Android.Graphics.Rect(leftEdge, topEdge, rightEdge, bottomEdge);
			}
			else
			{
				var leftEdge = platformView.PaddingLeft;
				var rightEdge = leftEdge + buttonRect.Width();

				return new global::Android.Graphics.Rect(leftEdge, topEdge, rightEdge, bottomEdge);
			}
		}

		/// <summary>
		/// Ensures <see cref="ImeFlags.NoFullscreen"/> is set on the EditText's ImeOptions,
		/// preventing the IME from entering full-screen extract mode in landscape orientation.
		/// </summary>
		/// <remarks>
		/// Call this helper after any assignment to <c>editText.ImeOptions</c> inside the
		/// SearchBar platform code (MauiSearchView and SearchViewExtensions), or the
		/// NoFullscreen flag will be lost and the landscape IME regression (#14708) will
		/// silently re-appear. ImeOptions is typed as <see cref="ImeAction"/> in the Android
		/// binding, but it holds combined ImeAction + ImeFlags bits; NoFullscreen is an
		/// ImeFlags value (0x02000000).
		/// </remarks>
		internal static void EnsureNoFullscreenFlag(this EditText editText)
		{
			editText.ImeOptions = (ImeAction)((int)editText.ImeOptions | (int)ImeFlags.NoFullscreen);
		}
	}
}
