#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Dispatching;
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

		[Fact]
		public async Task EditorHandlerWithLostFocusTextListenerPreservesRawInput()
		{
			var editor = new Editor { TextTransform = TextTransform.Uppercase };
			var source = new Entry();
			editor.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));

			await AttachAndRun<LostFocusTextListenerEditorHandler>(editor, handler =>
			{
				var changes = new List<string?>();
				editor.TextChanged += (_, args) => changes.Add(args.NewTextValue);

				handler.PlatformView.Text = "aB";
				Assert.Empty(changes);
				handler.CommitText();

				Assert.Equal("AB", handler.PlatformView.Text);
				Assert.Equal("aB", editor.Text);
				Assert.Equal("aB", source.Text);
				Assert.Equal("aB", Assert.Single(changes));
			});
		}

		sealed class LostFocusTextListenerEditorHandler : EditorHandler
		{
			protected override void ConnectHandler(TextBox platformView) =>
				platformView.LostFocus += OnLostFocus;

			protected override void DisconnectHandler(TextBox platformView) =>
				platformView.LostFocus -= OnLostFocus;

			void OnLostFocus(object sender, Microsoft.UI.Xaml.RoutedEventArgs args) => CommitText();

			public void CommitText() => VirtualView?.UpdateText(PlatformView.Text);
		}

		[Fact]
		public async Task NativeTextEditRaisesOneTransformedChange()
		{
			var editor = new Editor { TextTransform = TextTransform.Uppercase };

			await AttachAndRun<EditorHandler>(editor, async handler =>
			{
				var textBox = GetPlatformControl(handler);
				var changes = new List<string?>();
				var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				editor.TextChanged += (_, args) =>
				{
					changes.Add(args.NewTextValue);
					changed.TrySetResult();
				};

				SetPlatformText(handler, "d");
				await changed.Task.WaitAsync(TimeSpan.FromSeconds(5));

				var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				Assert.True(textBox.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => idle.TrySetResult()));
				await idle.Task.WaitAsync(TimeSpan.FromSeconds(5));

				Assert.Equal("D", textBox.Text);
				Assert.Equal("D", editor.Text);
				Assert.Equal("D", Assert.Single(changes));
			});
		}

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
