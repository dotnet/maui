#nullable enable
using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Controls;
using Xunit;
using WFlowDirection = Microsoft.UI.Xaml.FlowDirection;
using WTextAlignment = Microsoft.UI.Xaml.TextAlignment;

namespace Microsoft.Maui.DeviceTests
{
	public partial class EditorTests
	{
		[Fact]
		public Task SizeChangedStopsWhenPendingMappingDisconnectsEditor() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var mapper = new PropertyMapper<IEditor, IEditorHandler>(EditorHandler.Mapper);
				mapper.AppendToMapping(nameof(Editor.Opacity), static (handler, view) =>
				{
					if (view.Opacity == 0.5)
						handler.DisconnectHandler();
				});
				var editor = new BatchingEditor { VerticalTextAlignment = TextAlignment.Start };
				var handler = new EditorHandler(mapper);
				InitializeViewHandler(editor, handler);
				var textBox = GetPlatformControl(handler);
				textBox.Width = 120;
				await textBox.AttachAndRun(async () =>
				{
					var content = Assert.IsAssignableFrom<ScrollViewer>(textBox.GetDescendantByName<ScrollViewer>("ContentElement"));
					content.VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Bottom;
					await ResizeAsync(80);
					Assert.Equal(Microsoft.UI.Xaml.VerticalAlignment.Top, content.VerticalAlignment);

					editor.BatchBegin();
					try
					{
						editor.Opacity = 0.5;
						Assert.Same(handler, editor.Handler);
						await ResizeAsync(81);
						Assert.Null(editor.Handler);
					}
					finally
					{
						editor.BatchCommit();
					}
				}, MauiContext);

				async Task ResizeAsync(double width)
				{
					var resized = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					void OnSizeChanged(object sender, Microsoft.UI.Xaml.SizeChangedEventArgs args)
					{
						if (args.NewSize.Width == width)
							resized.TrySetResult();
					}
					textBox.SizeChanged += OnSizeChanged;
					try
					{
						textBox.Width = width;
						await resized.Task.WaitAsync(TimeSpan.FromSeconds(5));
					}
					finally
					{
						textBox.SizeChanged -= OnSizeChanged;
					}
				}
			});

		[Fact]
		public Task NativeTextChangeWinsOverPendingEditorText() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var editor = new BatchingEditor { Text = "original" };
				var nativeEditor = GetPlatformControl(CreateHandler<EditorHandler>(editor));
				var textChanged = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
				nativeEditor.TextChanged += (_, _) => textChanged.TrySetResult(editor.Text);

				editor.BatchBegin();
				try
				{
					editor.Text = "app";
					Assert.Equal("original", nativeEditor.Text);
					nativeEditor.Text = "native";
					Assert.Equal("native", await textChanged.Task.WaitAsync(TimeSpan.FromSeconds(5)));
				}
				finally
				{
					editor.BatchCommit();
				}

				Assert.Equal("native", editor.Text);
				Assert.Equal("native", nativeEditor.Text);
			});

		[Fact]
		public Task TextCallbackStopsWhenPendingMappingDisconnectsEditor() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var mapper = new PropertyMapper<IEditor, IEditorHandler>(EditorHandler.Mapper);
				mapper.AppendToMapping(nameof(Editor.Opacity), static (handler, view) =>
				{
					if (view.Opacity == 0.5)
						handler.DisconnectHandler();
				});
				var editor = new BatchingEditor { Text = "original" };
				var handler = new EditorHandler(mapper);
				InitializeViewHandler(editor, handler);
				var nativeEditor = GetPlatformControl(handler);
				var textChanged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				nativeEditor.TextChanged += (_, _) =>
				{
					if (nativeEditor.Text == "native")
						textChanged.TrySetResult();
				};

				editor.BatchBegin();
				editor.Opacity = 0.5;
				Assert.Same(handler, editor.Handler);
				nativeEditor.Text = "native";
				await textChanged.Task.WaitAsync(TimeSpan.FromSeconds(5));

				Assert.Null(editor.Handler);
				Assert.Equal("original", editor.Text);
				editor.BatchCommit();
			});

		[Fact]
		public Task RepeatedCursorPositionMapsBeforePendingEditorSelectionLength() =>
			InvokeOnMainThreadAsync(() =>
			{
				var editor = new BatchingEditor { Text = "abcdef" };
				var nativeEditor = GetPlatformControl(CreateHandler<EditorHandler>(editor));
				nativeEditor.Select(6, 0);
				Assert.Equal(6, editor.CursorPosition);

				editor.BatchBegin();
				editor.CursorPosition = 2;
				editor.SelectionLength = 2;
				editor.CursorPosition = 2;
				editor.BatchCommit();

				Assert.Equal(2, editor.CursorPosition);
				Assert.Equal(2, editor.SelectionLength);
				Assert.Equal(2, nativeEditor.SelectionStart);
				Assert.Equal(2, nativeEditor.SelectionLength);

				nativeEditor.Select(4, 1);
				Assert.Equal(4, editor.CursorPosition);
				Assert.Equal(1, editor.SelectionLength);
			});

		[Theory]
		[InlineData(false, 6)]
		[InlineData(true, 2)]
		public Task TextMappingKeepsFeedbackForUnqueuedEditorSelection(bool queueCursorPosition, int expectedCursorPosition) =>
			InvokeOnMainThreadAsync(() =>
			{
				var editor = new BatchingEditor { Text = "original" };
				var nativeEditor = GetPlatformControl(CreateHandler<EditorHandler>(editor));
				nativeEditor.Select(1, 2);
				Assert.Equal(1, editor.CursorPosition);
				Assert.Equal(2, editor.SelectionLength);

				editor.BatchBegin();
				editor.Text = "abcdef";
				if (queueCursorPosition)
					editor.CursorPosition = 2;
				editor.BatchCommit();

				Assert.Equal(expectedCursorPosition, editor.CursorPosition);
				Assert.Equal(expectedCursorPosition, nativeEditor.SelectionStart);
				Assert.Equal(0, editor.SelectionLength);
				Assert.Equal(0, nativeEditor.SelectionLength);
			});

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
