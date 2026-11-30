using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Threading.Tasks;
using Android.Text;
using AndroidX.AppCompat.Widget;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
	public partial class EditorTests
	{
		static AppCompatEditText GetPlatformControl(EditorHandler handler) =>
			handler.PlatformView;

		static Task<string> GetPlatformText(EditorHandler handler)
		{
			return InvokeOnMainThreadAsync(() => GetPlatformControl(handler).Text);
		}

		static void SetPlatformText(EditorHandler editorHandler, string text) =>
			GetPlatformControl(editorHandler).SetTextKeepState(text);

		static int GetPlatformCursorPosition(EditorHandler editorHandler)
		{
			var textView = GetPlatformControl(editorHandler);

			if (textView != null)
				return textView.SelectionStart;

			return -1;
		}

		static int GetPlatformSelectionLength(EditorHandler editorHandler)
		{
			var textView = GetPlatformControl(editorHandler);
			return textView?.GetSelectedTextLength() ?? -1;
		}

		Task<float> GetPlatformOpacity(EditorHandler editorHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformControl(editorHandler);
				return nativeView.Alpha;
			});
		}

		Task<bool> GetPlatformIsVisible(EditorHandler editorHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformControl(editorHandler);
				return nativeView.Visibility == global::Android.Views.ViewStates.Visible;
			});
		}

		[Fact]
		public async Task CursorPositionPreservedWhenTextTransformPresent()
		{
			var editor = new Editor
			{
				Text = "TET",
				TextTransform = TextTransform.Uppercase
			};

			await SetValueAsync<int, EditorHandler>(editor, 2, (h, s) => h.PlatformView.SetSelection(2));

			Assert.Equal(2, editor.CursorPosition);

			await SetValueAsync<string, EditorHandler>(editor, "TEsT", SetPlatformText);

			Assert.Equal(2, editor.CursorPosition);
		}

		// A read-only EditText has no InputType flags (TYPE_NULL): only a password keyboard makes an Editor ignore TextTransform.
		[Theory]
		[InlineData(true, "EfGh")]
		[InlineData(false, "EFGH")]
		public async Task ReadOnlyEditorIgnoresTextTransformOnlyWithPasswordKeyboard(bool isPasswordKeyboard, string expectedText)
		{
			var editor = new Editor
			{
				Text = "AbCd",
				Keyboard = isPasswordKeyboard ? Keyboard.Password : Keyboard.Default,
				IsReadOnly = true,
				TextTransform = TextTransform.Uppercase
			};

			var platformText = await GetValueAsync<string, EditorHandler>(editor, handler =>
			{
				editor.Text = "EfGh";
				return GetPlatformControl(handler).Text;
			});

			Assert.Equal(expectedText, platformText);
			Assert.Equal(expectedText, editor.Text);
		}

		[Fact]
		public async Task NativeTextEditRaisesOneTransformedChange()
		{
			var editor = new Editor { TextTransform = TextTransform.Uppercase };

			await AttachAndRun<EditorHandler>(editor, handler =>
			{
				var platformEditor = GetPlatformControl(handler);
				var changes = new List<string>();
				editor.TextChanged += (_, args) => changes.Add(args.NewTextValue);

				var text = platformEditor.EditableText;
				text.Replace(0, text.Length(), "d");

				Assert.Equal("D", platformEditor.Text);
				Assert.Equal("D", editor.Text);
				Assert.Equal("D", Assert.Single(changes));
			});
		}

		[Fact]
		public Task NativeTextEditUsesCustomTextTransform()
		{
			var editor = new TurkishEditor { TextTransform = TextTransform.Uppercase };
			var source = new Entry();
			editor.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), BindingMode.TwoWay, source: source));
			return AttachAndRun<EditorHandler>(editor, handler =>
				AssertNativeEdit(editor, source, GetPlatformControl(handler), "i", "\u0130"));
		}

		sealed class TurkishEditor : Editor, ITextElement
		{
			string ITextElement.UpdateFormsText(string original, TextTransform transform) =>
				transform == TextTransform.Uppercase
					? (original ?? string.Empty).ToUpper(CultureInfo.GetCultureInfo("tr-TR"))
					: UpdateFormsText(original, transform);
		}

		static void AssertNativeEdit(Editor editor, Entry source, global::Android.Widget.EditText platformEditor, string input, string expected)
		{
			var changes = new List<string>();
			editor.TextChanged += (_, args) => changes.Add(args.NewTextValue);
			var text = platformEditor.EditableText;
			text.Replace(0, text.Length(), input);

			Assert.Equal(expected, platformEditor.Text);
			Assert.Equal(expected, editor.Text);
			Assert.Equal(expected, source.Text);
			Assert.Equal(expected, Assert.Single(changes));
		}

		[Fact]
		public async Task PasswordKeyboardPlatformTextPreservesCasing()
		{
			var editor = new Editor { Keyboard = Keyboard.Password, TextTransform = TextTransform.Uppercase };

			await AttachAndRun<EditorHandler>(editor, handler =>
			{
				var changes = 0;
				editor.TextChanged += (_, _) => changes++;

				SetPlatformText(handler, "aB");

				Assert.Equal("aB", editor.Text);
				Assert.Equal("aB", GetPlatformControl(handler).Text);
				Assert.Equal(1, changes);
			});
		}

		[Theory]
#if MATERIAL3_TEXT_TESTS
		[Category("Material3Text")]
		[InlineData(false, false, "d", "D")]
		[InlineData(true, false, "aB", "aB")]
		[InlineData(false, true, "i", "\u0130")]
		public Task Material3EditorNativeEditRaisesOneTextChanged(bool password, bool customTransform, string input, string expected)
		{
			Assert.True(RuntimeFeature.IsMaterial3Enabled);
			return AssertHandler2NativeEdit(password, customTransform, input, expected);
		}
#else
		[InlineData(false, "d")]
		[InlineData(true, "aB")]
		public Task UnmappedEditorHandler2PreservesRawEdit(bool password, string input) =>
			AssertHandler2NativeEdit(password, false, input, input);
#endif

		async Task AssertHandler2NativeEdit(bool password, bool customTransform, string input, string expected)
		{
			Editor editor = customTransform ? new TurkishEditor() : new Editor();
			editor.TextTransform = TextTransform.Uppercase;
			var source = new Entry();
			editor.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), BindingMode.TwoWay, source: source));
			await AttachAndRun<EditorHandler2>(editor, handler =>
			{
				Assert.Equal(RuntimeFeature.IsMaterial3Enabled, Editor.HasMaterial3TextMapping);
				var platformEditor = handler.PlatformView;
				if (password)
					platformEditor.InputType = InputTypes.ClassText | InputTypes.TextVariationPassword;

				AssertNativeEdit(editor, source, platformEditor, input, expected);
			});
		}

		[Fact]
		public async Task NativePasswordInputTypePreservesCasing()
		{
			const string input = "aB";
			var editor = new Editor { TextTransform = TextTransform.Uppercase };
			var bindingSource = new Entry();
			editor.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: bindingSource));

			await AttachAndRun<EditorHandler>(editor, handler =>
			{
				var platformEditor = GetPlatformControl(handler);
				platformEditor.InputType = InputTypes.ClassText | InputTypes.TextVariationPassword;
				var changes = new List<string>();
				editor.TextChanged += (_, args) => changes.Add(args.NewTextValue);

				var text = platformEditor.EditableText;
				text.Replace(0, text.Length(), input);

				Assert.Equal(input, platformEditor.Text);
				Assert.Equal(input, editor.Text);
				Assert.Equal(input, bindingSource.Text);
				Assert.Equal(input, Assert.Single(changes));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task UpdatingIsReadOnlyKeepsSelection(bool isReadOnly)
		{
			var editor = new Editor { Text = "abcdef" };

			var selection = await GetValueAsync<(int, int), EditorHandler>(editor, handler =>
			{
				var editText = GetPlatformControl(handler);
				editText.SetSelection(1, 4);

				editor.IsReadOnly = isReadOnly;
				handler.UpdateValue(nameof(IEditor.IsReadOnly));

				return (editText.SelectionStart, editText.SelectionEnd);
			});

			Assert.Equal((1, 4), selection);
			Assert.Equal(3, editor.SelectionLength);
		}

		[Fact]
		[Description("The ScaleX property of a Editor should match with native ScaleX")]
		public async Task ScaleXConsistent()
		{
			var editor = new Editor() { ScaleX = 0.45f };
			var expected = editor.ScaleX;
			var handler = await CreateHandlerAsync<EditorHandler>(editor);
			var PlatformEditor = GetPlatformControl(handler);
			var platformScaleX = await InvokeOnMainThreadAsync(() => PlatformEditor.ScaleX);
			Assert.Equal(expected, platformScaleX);
		}

		[Fact]
		[Description("The ScaleY property of a Editor should match with native ScaleY")]
		public async Task ScaleYConsistent()
		{
			var editor = new Editor() { ScaleY = 1.23f };
			var expected = editor.ScaleY;
			var handler = await CreateHandlerAsync<EditorHandler>(editor);
			var PlatformEditor = GetPlatformControl(handler);
			var platformScaleY = await InvokeOnMainThreadAsync(() => PlatformEditor.ScaleY);
			Assert.Equal(expected, platformScaleY);
		}

		[Fact]
		[Description("The Scale property of a Editor should match with native Scale")]
		public async Task ScaleConsistent()
		{
			var editor = new Editor() { Scale = 2.0f };
			var expected = editor.Scale;
			var handler = await CreateHandlerAsync<EditorHandler>(editor);
			var PlatformEditor = GetPlatformControl(handler);
			var platformScaleX = await InvokeOnMainThreadAsync(() => PlatformEditor.ScaleX);
			var platformScaleY = await InvokeOnMainThreadAsync(() => PlatformEditor.ScaleY);
			Assert.Equal(expected, platformScaleX);
			Assert.Equal(expected, platformScaleY);
		}

		[Fact]
		[Description("The RotationX property of a Editor should match with native RotationX")]
		public async Task RotationXConsistent()
		{
			var editor = new Editor() { RotationX = 33.0 };
			var expected = editor.RotationX;
			var handler = await CreateHandlerAsync<EditorHandler>(editor);
			var PlatformEditor = GetPlatformControl(handler);
			var platformRotationX = await InvokeOnMainThreadAsync(() => PlatformEditor.RotationX);
			Assert.Equal(expected, platformRotationX);
		}

		[Fact]
		[Description("The RotationY property of a Editor should match with native RotationY")]
		public async Task RotationYConsistent()
		{
			var editor = new Editor() { RotationY = 87.0 };
			var expected = editor.RotationY;
			var handler = await CreateHandlerAsync<EditorHandler>(editor);
			var PlatformEditor = GetPlatformControl(handler);
			var platformRotationY = await InvokeOnMainThreadAsync(() => PlatformEditor.RotationY);
			Assert.Equal(expected, platformRotationY);
		}

		[Fact]
		[Description("The SelectionLength property should handle right-to-left text selection correctly and not return negative values")]
		public async Task SelectionLengthRightToLeft()
		{
			var editor = new Editor()
			{
				Text = "Hello World"
			};

			var handler = await CreateHandlerAsync<EditorHandler>(editor);
			var platformControl = GetPlatformControl(handler);

			await InvokeOnMainThreadAsync(() =>
			{
				platformControl.SetSelection(5, 0);  // SelectionStart=5, SelectionEnd=0
				int platformSelectionLength = GetPlatformSelectionLength(handler);
				Assert.True(platformSelectionLength >= 0,
					$"Platform selection length should never be negative, but got: {platformSelectionLength}");
				Assert.Equal(5, platformSelectionLength);

				// The virtual view should also show positive selection length
				Assert.True(editor.SelectionLength >= 0,
					$"Virtual view selection length should never be negative, but got: {editor.SelectionLength}");
				Assert.Equal(5, editor.SelectionLength);
			});
		}

		[Fact]
		[Description("The Rotation property of a Editor should match with native Rotation")]
		public async Task RotationConsistent()
		{
			var editor = new Editor() { Rotation = 23.0 };
			var expected = editor.Rotation;
			var handler = await CreateHandlerAsync<EditorHandler>(editor);
			var PlatformEditor = GetPlatformControl(handler);
			var platformRotation = await InvokeOnMainThreadAsync(() => PlatformEditor.Rotation);
			Assert.Equal(expected, platformRotation);
		}

		[Fact]
		[Description("The IsEnabled property of a Editor should match with native IsEnabled")]
		public async Task VerifyEditorIsEnabledProperty()
		{
			var editor = new Editor
			{
				IsEnabled = false
			};
			var expectedValue = editor.IsEnabled;

			var handler = await CreateHandlerAsync<EditorHandler>(editor);
			var nativeView = GetPlatformControl(handler);
			await InvokeOnMainThreadAsync(() =>
			{
				var isEnabled = nativeView.Enabled;

				Assert.Equal(expectedValue, isEnabled);
			});
		}

		//src/Compatibility/Core/tests/Android/TranslationTests.cs
		[Fact]
		[Description("The Translation property of a Editor should match with native Translation")]
		public async Task EditorTranslationConsistent()
		{
			var editor = new Editor()
			{
				Text = "Editor Test",
				TranslationX = 50,
				TranslationY = -20
			};

			var handler = await CreateHandlerAsync<EditorHandler>(editor);
			var nativeView = GetPlatformControl(handler);
			await InvokeOnMainThreadAsync(() =>
			{
				AssertTranslationMatches(nativeView, editor.TranslationX, editor.TranslationY);
			});
		}
	}
}
