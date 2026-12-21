using System.Threading.Tasks;
using Android.Text;
using Android.Text.Method;
using Android.Views;
using AndroidX.AppCompat.Widget;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Xunit;
using AColor = Android.Graphics.Color;
using ATextAlignemnt = Android.Views.TextAlignment;

namespace Microsoft.Maui.DeviceTests
{
	public partial class EditorHandlerTests
	{
		[Theory(DisplayName = "Default Text Color Follows IsEnabled")]
		[InlineData(true)]
		[InlineData(false)]
		public async Task DefaultTextColorFollowsIsEnabled(bool initiallyEnabled)
		{
			var changing = new EditorStub { Text = "Test", IsEnabled = initiallyEnabled };
			var expected = new EditorStub { Text = "Test", IsEnabled = !initiallyEnabled };

			var changingHandler = await CreateHandlerAsync(changing);
			var expectedHandler = await CreateHandlerAsync(expected);

			await InvokeOnMainThreadAsync(() =>
			{
				var initialColor = GetNativeEditor(changingHandler).CurrentTextColor;
				var expectedColor = GetNativeEditor(expectedHandler).CurrentTextColor;
				Assert.NotEqual(initialColor, expectedColor);

				changing.IsEnabled = !initiallyEnabled;
				changingHandler.UpdateValue(nameof(IView.IsEnabled));

				Assert.Equal(expectedColor, GetNativeEditor(changingHandler).CurrentTextColor);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task LongInitialTextSurvivesInputTypeChanges(bool material3, bool isReadOnly)
		{
			var text = new string('1', 6000);
			var editor = new EditorStub { Text = text, IsReadOnly = isReadOnly };

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateEditorHandler(editor, material3);
				var editText = (AppCompatEditText)handler.PlatformView;

				Assert.Equal(text, editText.Text);
				Assert.Equal(text, editor.Text);

				editText.SetSelection(5500, 5900);
				editor.Keyboard = Keyboard.Numeric;
				handler.UpdateValue(nameof(IEditor.Keyboard));
				editor.IsReadOnly = !isReadOnly;
				handler.UpdateValue(nameof(IEditor.IsReadOnly));

				Assert.Equal(text, editText.Text);
				Assert.Equal(text, editor.Text);
				Assert.Equal((5500, 5900), (editText.SelectionStart, editText.SelectionEnd));
			});
		}

		[Fact(DisplayName = "InputType Keeps MultiLine Flag")]
		public async Task InputTypeKeepsMultiLineFlag()
		{
			var editor = new EditorStub();
			var inputType = await GetValueAsync(editor, (handler) =>
			{
				return GetNativeEditor(handler).InputType;
			});

			Assert.True(inputType.HasFlag(InputTypes.TextFlagMultiLine));
		}

		[Fact(DisplayName = "ReadOnly Keeps MultiLine")]
		public async Task ReadOnlyKeepsMultiLine()
		{
			var editor = new EditorStub() { IsReadOnly = true };

			// A read-only Editor has no key listener (InputType is TYPE_NULL), but keeps its multi-line layout
			var maxLines = await GetValueAsync(editor, (handler) =>
			{
				return GetNativeEditor(handler).MaxLines;
			});

			Assert.NotEqual(1, maxLines);
		}

		[Fact(DisplayName = "ReadOnly Editor Is Still Focusable")]
		public async Task ReadOnlyEditorIsFocusable()
		{
			var editor = new EditorStub() { IsReadOnly = true };

			var focusable = await GetValueAsync(editor, handler =>
				GetNativeEditor(handler).Focusable && GetNativeEditor(handler).FocusableInTouchMode);

			Assert.True(focusable);
		}

		[Theory(DisplayName = "Updating IsReadOnly Keeps The Selection")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task UpdatingIsReadOnlyKeepsSelection(bool isReadOnly)
		{
			var editor = new EditorStub() { Text = "abcdef" };

			var selection = await GetValueAsync(editor, handler =>
			{
				var editText = GetNativeEditor(handler);
				editText.SetSelection(1, 4);

				editor.IsReadOnly = isReadOnly;
				handler.UpdateValue(nameof(IEditor.IsReadOnly));

				return (editText.SelectionStart, editText.SelectionEnd);
			});

			Assert.Equal((1, 4), selection);
			Assert.Equal(3, editor.SelectionLength);
		}

		[Theory(DisplayName = "Turning Off IsReadOnly Restores Editing")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TurningOffIsReadOnlyRestoresEditing(bool material3)
		{
			// The input properties change while the Editor is read-only and must apply once it's editable again
			var editor = new EditorStub() { Text = "123456", IsReadOnly = true };
			var expected = new EditorStub() { Text = "123456", Keyboard = Keyboard.Numeric, IsTextPredictionEnabled = false, IsSpellCheckEnabled = false };

			var (keyListener, isTextEditor, inputType, expectedInputType, text, selection) = await InvokeOnMainThreadAsync(() =>
			{
				var expectedInputType = ((AppCompatEditText)CreateEditorHandler(expected, material3).PlatformView).InputType;

				var handler = CreateEditorHandler(editor, material3);
				var editText = (AppCompatEditText)handler.PlatformView;
				editText.SetSelection(1, 4);

				editor.Keyboard = Keyboard.Numeric;
				handler.UpdateValue(nameof(IEditor.Keyboard));
				editor.IsTextPredictionEnabled = false;
				handler.UpdateValue(nameof(IEditor.IsTextPredictionEnabled));
				editor.IsSpellCheckEnabled = false;
				handler.UpdateValue(nameof(IEditor.IsSpellCheckEnabled));

				editor.IsReadOnly = false;
				handler.UpdateValue(nameof(IEditor.IsReadOnly));

				return (editText.KeyListener, editText.OnCheckIsTextEditor(), editText.InputType, expectedInputType, editText.Text, (editText.SelectionStart, editText.SelectionEnd));
			});

			Assert.NotNull(keyListener);
			Assert.True(isTextEditor);
			Assert.Equal(expectedInputType, inputType);
			Assert.Equal("123456", text);
			Assert.Equal((1, 4), selection);
		}

		IViewHandler CreateEditorHandler(EditorStub editor, bool material3) =>
			material3 ? CreateHandler<EditorHandler2>(editor) : CreateHandler<EditorHandler>(editor);

		[Fact(DisplayName = "CharacterSpacing Initializes Correctly")]
		public async Task CharacterSpacingInitializesCorrectly()
		{
			var xplatCharacterSpacing = 4;

			var editor = new EditorStub()
			{
				CharacterSpacing = xplatCharacterSpacing,
				Text = "Test"
			};

			float expectedValue = editor.CharacterSpacing.ToEm();

			var values = await GetValueAsync(editor, (handler) =>
			{
				return new
				{
					ViewValue = editor.CharacterSpacing,
					PlatformViewValue = GetNativeCharacterSpacing(handler)
				};
			});

			Assert.Equal(xplatCharacterSpacing, values.ViewValue);
			Assert.Equal(expectedValue, values.PlatformViewValue, EmCoefficientPrecision);
		}

		[Fact(DisplayName = "Horizontal TextAlignment Initializes Correctly")]
		public async Task HorizontalTextAlignmentInitializesCorrectly()
		{
			var xplatHorizontalTextAlignment = TextAlignment.End;

			var editorStub = new EditorStub()
			{
				Text = "Test",
				HorizontalTextAlignment = xplatHorizontalTextAlignment
			};

			var values = await GetValueAsync(editorStub, (handler) =>
			{
				return new
				{
					ViewValue = editorStub.HorizontalTextAlignment,
					PlatformViewValue = GetNativeHorizontalTextAlignment(handler)
				};
			});

			Assert.Equal(xplatHorizontalTextAlignment, values.ViewValue);

			(var gravity, var textAlignment) = values.PlatformViewValue;

			// Device Tests runner has RTL support enabled, so we expect TextAlignment values
			// (If it didn't, we'd have to fall back to gravity)
			var expectedValue = ATextAlignemnt.ViewEnd;

			Assert.Equal(expectedValue, textAlignment);
		}

		static AppCompatEditText GetNativeEditor(EditorHandler editorHandler) =>
			(AppCompatEditText)editorHandler.PlatformView;

		string GetNativeText(EditorHandler editorHandler) =>
			GetNativeEditor(editorHandler).Text;

		internal static void SetNativeText(EditorHandler editorHandler, string text) =>
			GetNativeEditor(editorHandler).Text = text;

		internal static int GetCursorStartPosition(EditorHandler editorHandler)
		{
			var control = GetNativeEditor(editorHandler);
			return control.SelectionStart;
		}

		internal static void UpdateCursorStartPosition(EditorHandler editorHandler, int position)
		{
			var control = GetNativeEditor(editorHandler);
			control.SetSelection(position);
		}

		string GetNativePlaceholderText(EditorHandler editorHandler) =>
			GetNativeEditor(editorHandler).Hint;

		Color GetNativePlaceholderColor(EditorHandler editorHandler) =>
			((uint)GetNativeEditor(editorHandler).CurrentHintTextColor).ToColor();


		bool GetNativeIsReadOnly(EditorHandler editorHandler) =>
			!GetNativeEditor(editorHandler).OnCheckIsTextEditor();

		bool GetNativeIsTextPredictionEnabled(EditorHandler editorHandler) =>
			GetNativeEditor(editorHandler).InputType.HasFlag(InputTypes.TextFlagAutoCorrect);

		bool GetNativeIsSpellCheckEnabled(EditorHandler editorHandler) =>
			!GetNativeEditor(editorHandler).InputType.HasFlag(InputTypes.TextFlagNoSuggestions);

		double GetNativeCharacterSpacing(EditorHandler editorHandler)
		{
			var editText = GetNativeEditor(editorHandler);

			if (editText != null)
			{
				return editText.LetterSpacing;
			}

			return -1;
		}

		Color GetNativeTextColor(EditorHandler editorHandler)
		{
			int currentTextColorInt = GetNativeEditor(editorHandler).CurrentTextColor;
			AColor currentTextColor = new AColor(currentTextColorInt);
			return currentTextColor.ToColor();
		}

		(GravityFlags gravity, ATextAlignemnt alignment) GetNativeHorizontalTextAlignment(EditorHandler editorHandler)
		{
			var textView = GetNativeEditor(editorHandler);
			return (textView.Gravity, textView.TextAlignment);
		}

		GravityFlags GetNativeVerticalTextAlignment(EditorHandler editorHandler) =>
			GetNativeEditor(editorHandler).Gravity & GravityFlags.VerticalGravityMask;

		GravityFlags GetNativeVerticalTextAlignment(TextAlignment textAlignment) =>
			textAlignment.ToVerticalGravityFlags();

		bool GetNativeIsNumericKeyboard(EditorHandler editorHandler)
		{
			var textView = GetNativeEditor(editorHandler);
			var inputTypes = textView.InputType;

			return textView.KeyListener is NumberKeyListener
				&& (inputTypes.HasFlag(InputTypes.NumberFlagDecimal) && inputTypes.HasFlag(InputTypes.ClassNumber) && inputTypes.HasFlag(InputTypes.NumberFlagSigned));
		}

		bool GetNativeIsChatKeyboard(EditorHandler editorHandler)
		{
			var textView = GetNativeEditor(editorHandler);
			var inputTypes = textView.InputType;

			return inputTypes.HasFlag(InputTypes.ClassText) && inputTypes.HasFlag(InputTypes.TextFlagCapSentences) && inputTypes.HasFlag(InputTypes.TextFlagAutoComplete);
		}

		bool GetNativeIsEmailKeyboard(EditorHandler editorHandler)
		{
			var textView = GetNativeEditor(editorHandler);
			var inputTypes = textView.InputType;

			return (inputTypes.HasFlag(InputTypes.ClassText) && inputTypes.HasFlag(InputTypes.TextVariationEmailAddress));
		}

		bool GetNativeIsTelephoneKeyboard(EditorHandler editorHandler)
		{
			var textView = GetNativeEditor(editorHandler);
			var inputTypes = textView.InputType;

			return inputTypes.HasFlag(InputTypes.ClassPhone);
		}

		bool GetNativeIsUrlKeyboard(EditorHandler editorHandler)
		{
			var textView = GetNativeEditor(editorHandler);
			var inputTypes = textView.InputType;

			return inputTypes.HasFlag(InputTypes.ClassText) && inputTypes.HasFlag(InputTypes.TextVariationUri);
		}

		bool GetNativeIsTextKeyboard(EditorHandler editorHandler)
		{
			var textView = GetNativeEditor(editorHandler);
			var inputTypes = textView.InputType;

			return inputTypes.HasFlag(InputTypes.ClassText) && inputTypes.HasFlag(InputTypes.TextFlagCapSentences) && inputTypes.HasFlag(InputTypes.TextFlagAutoComplete);
		}

		int GetNativeCursorPosition(EditorHandler editorHandler)
		{
			var textView = GetNativeEditor(editorHandler);

			if (textView != null)
				return textView.SelectionStart;

			return -1;
		}

		int GetNativeSelectionLength(EditorHandler editorHandler)
		{
			var textView = GetNativeEditor(editorHandler);

			if (textView != null)
				return textView.SelectionEnd - textView.SelectionStart;

			return -1;
		}
	}
}
