using System.ComponentModel;
using System.Threading.Tasks;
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
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task NativeEditorSelectionWinsOverPendingSelection(bool material3) =>
			InvokeOnMainThreadAsync(() =>
			{
				var editor = new BatchingEditor { Text = "abcdef", UseMaterial3TextMappings = material3 };
				var nativeEditor = GetPlatformControl(editor, material3);
				Assert.False(nativeEditor.IsFocused);

				editor.BatchBegin();
				editor.CursorPosition = 2;
				editor.SelectionLength = 1;
				nativeEditor.SetSelection(4, 6);
				editor.BatchCommit();

				Assert.Equal(4, editor.CursorPosition);
				Assert.Equal(2, editor.SelectionLength);
				Assert.Equal(4, nativeEditor.SelectionStart);
				Assert.Equal(6, nativeEditor.SelectionEnd);

				nativeEditor.SetSelection(1, 3);
				Assert.Equal(1, editor.CursorPosition);
				Assert.Equal(2, editor.SelectionLength);
				Assert.Equal(1, nativeEditor.SelectionStart);
				Assert.Equal(3, nativeEditor.SelectionEnd);
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task TransformedNativeEditorTextPreservesCursorWithAutomaticBatching(bool material3) =>
			InvokeOnMainThreadAsync(() =>
			{
				var editor = new BatchingEditor
				{
					AutomaticBatching = true,
					UseMaterial3TextMappings = material3,
					Text = "TET",
					TextTransform = TextTransform.Uppercase
				};
				var nativeEditor = GetPlatformControl(editor, material3);

				nativeEditor.SetSelection(2);
				editor.TextChanged += (_, _) => editor.TextColor = Graphics.Colors.Red;
				using var inserted = new Java.Lang.String("s");
				nativeEditor.EditableText.Replace(2, 2, inserted);

				Assert.Equal("TEST", editor.Text);
				Assert.Equal("TEST", nativeEditor.Text);
				Assert.Equal(3, nativeEditor.SelectionStart);
				Assert.Equal(3, nativeEditor.SelectionEnd);
			});

		[Theory]
		[InlineData(false, "old", 3, 12, "abcdef")]
		[InlineData(true, "old", 3, 12, "abcdef")]
		[InlineData(false, "original", 20, 3, "new")]
		[InlineData(true, "original", 20, 3, "new")]
		public Task RepeatedMaxLengthMapsBeforePendingEditorText(bool material3, string initialText, int initialLength, int finalLength, string newText) =>
			InvokeOnMainThreadAsync(() =>
			{
				var editor = new BatchingEditor { Text = initialText, MaxLength = initialLength, UseMaterial3TextMappings = material3 };
				var nativeEditor = GetPlatformControl(editor, material3);

				editor.BatchBegin();
				editor.MaxLength = 10;
				editor.Text = newText;
				editor.MaxLength = finalLength;
				Assert.Equal(initialText, nativeEditor.Text);
				editor.BatchCommit();

				Assert.Equal(newText, editor.Text);
				Assert.Equal(newText, nativeEditor.Text);

				if (newText.Length > 3)
				{
					editor.BatchBegin();
					editor.MaxLength = 3;
					Assert.Equal(newText, nativeEditor.Text);
					editor.BatchCommit();

					Assert.Equal("abc", editor.Text);
					Assert.Equal("abc", nativeEditor.Text);
				}
			});

		[Fact]
		public Task Material3KeyboardStopsWhenPendingMaxLengthDisconnectsEditor() =>
			InvokeOnMainThreadAsync(() =>
			{
				var editor = new BatchingEditor
				{
					Text = "old",
					TestMapper = new()
					{
						[nameof(Editor.MaxLength)] = (handler, view) =>
						{
							if (view.MaxLength == 12)
								handler.DisconnectHandler();
						}
					}
				};
				var nativeEditor = CreateHandler<EditorHandler2>(editor).PlatformView;

				editor.BatchBegin();
				editor.Keyboard = Keyboard.Chat;
				editor.MaxLength = 12;
				editor.Text = "abcdef";
				editor.BatchCommit();

				Assert.Null(editor.Handler);
				Assert.Equal("old", nativeEditor.Text);
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task FocusGainStopsWhenPendingMappingDisconnectsEditor(bool material3) =>
			InvokeOnMainThreadAsync(() =>
			{
				var editor = new BatchingEditor
				{
					TestMapper = new()
					{
						[nameof(Editor.Opacity)] = (handler, view) =>
						{
							if (view.Opacity == 0.5)
								handler.DisconnectHandler();
						}
					}
				};
				var nativeEditor = GetPlatformControl(editor, material3);
				var listener = Assert.IsAssignableFrom<global::Android.Views.View.IOnFocusChangeListener>(nativeEditor.OnFocusChangeListener);
				Assert.False(editor.IsFocused);

				editor.BatchBegin();
				editor.Opacity = 0.5;
				Assert.NotNull(editor.Handler);
				listener.OnFocusChange(nativeEditor, true);
				Assert.Null(editor.Handler);
				editor.BatchCommit();
				Assert.False(editor.IsFocused);
			});

		AppCompatEditText GetPlatformControl(Editor editor, bool material3) =>
			material3
				? CreateHandler<EditorHandler2>(editor).PlatformView
				: GetPlatformControl(CreateHandler<EditorHandler>(editor));

		static AppCompatEditText GetPlatformControl(EditorHandler handler) =>
			handler.PlatformView;

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task TextMappingKeepsFeedbackForUnqueuedEditorSelection(bool material3, bool queueCursorPosition) =>
			InvokeOnMainThreadAsync(() =>
			{
				var editor = new BatchingEditor { Text = "original" };
				var nativeEditor = GetPlatformControl(editor, material3);
				nativeEditor.SetSelection(1, 3);
				Assert.Equal(1, editor.CursorPosition);
				Assert.Equal(2, editor.SelectionLength);

				editor.BatchBegin();
				editor.Text = "abcdef";
				if (queueCursorPosition)
					editor.CursorPosition = 2;
				editor.BatchCommit();

				Assert.Equal(queueCursorPosition ? 2 : 6, editor.CursorPosition);
				Assert.Equal(editor.CursorPosition, nativeEditor.SelectionStart);
				Assert.Equal(0, editor.SelectionLength);
				Assert.Equal(nativeEditor.SelectionStart, nativeEditor.SelectionEnd);
			});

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
