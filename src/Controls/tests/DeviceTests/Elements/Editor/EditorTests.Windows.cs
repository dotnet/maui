#nullable enable
using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Xaml.Controls;
using Xunit;
using WFlowDirection = Microsoft.UI.Xaml.FlowDirection;
using WTextAlignment = Microsoft.UI.Xaml.TextAlignment;

namespace Microsoft.Maui.DeviceTests
{
	public partial class EditorTests
	{
		static TextBox GetPlatformControl(EditorHandler handler) =>
			handler.PlatformView;

		static Task<string> GetPlatformText(EditorHandler handler)
		{
			return InvokeOnMainThreadAsync(() => GetPlatformControl(handler).Text);
		}

		Task<float> GetPlatformOpacity(EditorHandler editorHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformControl(editorHandler);
				return (float)nativeView.Opacity;
			});
		}

		static void SetPlatformText(EditorHandler editorHandler, string text) =>
			GetPlatformControl(editorHandler).Text = text;

		static int GetPlatformCursorPosition(EditorHandler editorHandler) =>
			GetPlatformControl(editorHandler).SelectionStart;

		static int GetPlatformSelectionLength(EditorHandler editorHandler) =>
			GetPlatformControl(editorHandler).SelectionLength;

		Task<bool> GetPlatformIsVisible(EditorHandler editorHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformControl(editorHandler);
				return nativeView.Visibility == Microsoft.UI.Xaml.Visibility.Visible;
			});
		}

		[Fact]
		public async Task SettingLongTextBeforeLoadDoesNotMoveCaretToEnd()
		{
			var editor = new Editor { IsEnabled = false };
			var handler = await CreateHandlerAsync<EditorHandler>(editor);
			var text = new string('x', 64_000);

			await InvokeOnMainThreadAsync(() =>
			{
				var platformEditor = GetPlatformControl(handler);
				Assert.False(platformEditor.IsLoaded);

				editor.Text = text;

				Assert.Equal(text, platformEditor.Text);
				Assert.Equal(0, platformEditor.SelectionStart);
			});
		}

		[Fact]
		public Task SettingTextBelowLongTextThresholdBeforeLoadMovesCaretToEnd()
		{
			var editor = new Editor { Text = "Initial text", IsEnabled = false };
			var text = new string('x', 63_999);

			return InvokeOnMainThreadAsync(() =>
			{
				var platformEditor = GetPlatformControl(CreateHandler<EditorHandler>(editor));
				Assert.False(platformEditor.IsLoaded);

				editor.CursorPosition = 1;
				editor.SelectionLength = 2;
				Assert.Equal(1, platformEditor.SelectionStart);
				Assert.Equal(2, platformEditor.SelectionLength);
				Assert.Equal(1, editor.CursorPosition);
				Assert.Equal(2, editor.SelectionLength);

				editor.Text = text;

				Assert.Equal(text, platformEditor.Text);
				Assert.Equal(text.Length, platformEditor.SelectionStart);
				Assert.Equal(text.Length, editor.CursorPosition);
				Assert.Equal(0, platformEditor.SelectionLength);
				Assert.Equal(0, editor.SelectionLength);
			});
		}

		[Fact]
		public async Task SettingLongTextAfterLoadMovesCaretToEnd()
		{
			var editor = new Editor { Text = "Initial text", IsEnabled = false };
			var text = new string('x', 64_000);

			await AttachAndRun<EditorHandler>(editor, handler =>
			{
				var platformEditor = GetPlatformControl(handler);
				Assert.True(platformEditor.IsLoaded);
				Assert.Equal(Microsoft.UI.Xaml.FocusState.Unfocused, platformEditor.FocusState);

				editor.CursorPosition = 1;
				editor.SelectionLength = 2;
				Assert.Equal(1, platformEditor.SelectionStart);
				Assert.Equal(2, platformEditor.SelectionLength);
				Assert.Equal(1, editor.CursorPosition);
				Assert.Equal(2, editor.SelectionLength);

				editor.Text = text;

				Assert.Equal(text, platformEditor.Text);
				Assert.Equal(text.Length, platformEditor.SelectionStart);
				Assert.Equal(text.Length, editor.CursorPosition);
				Assert.Equal(0, platformEditor.SelectionLength);
				Assert.Equal(0, editor.SelectionLength);
			});
		}

		//src/Compatibility/Core/tests/WinUI/FlowDirectionTests.cs
		[Theory]
		[InlineData(true, FlowDirection.RightToLeft, WTextAlignment.Left, WFlowDirection.RightToLeft)]
		[InlineData(true, FlowDirection.LeftToRight, WTextAlignment.Left, WFlowDirection.LeftToRight)]
		[InlineData(false, FlowDirection.LeftToRight, WTextAlignment.Left, WFlowDirection.LeftToRight)]
		[Description("The Editor's text alignment and flow direction should match the expected values when FlowDirection is applied explicitly or implicitly.")]
		public async Task EditorAlignmentMatchesFlowDirection(bool isExplicit, FlowDirection flowDirection, WTextAlignment expectedAlignment, WFlowDirection expectedFlowDirection)
		{
			var editor = new Editor { Text = " تسجيل الدخول" };
			var contentPage = new ContentPage { Title = "Flow Direction", Content = editor };

			if (isExplicit)
			{
				editor.FlowDirection = flowDirection;
			}
			else
			{
				contentPage.FlowDirection = flowDirection;
			}

			var handler = await CreateHandlerAsync<EditorHandler>(editor);
			var (nativeAlignment, nativeFlowDirection) = await contentPage.Dispatcher.DispatchAsync(() =>
			{
				var textField = GetPlatformControl(handler);
				return (textField.TextAlignment, textField.FlowDirection);
			});

			Assert.Equal(expectedAlignment, nativeAlignment);
			Assert.Equal(expectedFlowDirection, nativeFlowDirection);
		}
	}
}
