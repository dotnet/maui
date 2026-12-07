using System;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Editor)]
	public partial class EditorTests : ControlsHandlerTestBase
	{
		sealed class BatchingEditor : Editor, IPropertyUpdateBatchingElement
#if ANDROID
			, IPropertyMapperView
#endif
		{
			bool IPropertyUpdateBatchingElement.IsPropertyUpdateBatchingEnabled => true;
			bool IPropertyUpdateBatchingElement.IsAutomaticPropertyUpdateBatchingEnabled => AutomaticBatching;
			bool IPropertyUpdateBatchingElement.IsPropertyUpdateBatchingExplicitlyScoped => Batched;

			public bool AutomaticBatching { get; init; }

#if ANDROID
			public bool UseMaterial3TextMappings { get; init; }
			public PropertyMapper<Editor> TestMapper { get; init; }

			// Use the Controls mappings with Handler2 without changing the process-wide feature switch.
			PropertyMapper IPropertyMapperView.GetPropertyMapperOverrides() => UseMaterial3TextMappings
				? new PropertyMapper<Editor, EditorHandler2>
				{
					[nameof(Text)] = MapText,
					[nameof(TextTransform)] = MapText
				}
				: TestMapper;
#endif
		}

#if ANDROID
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task TextMappingPreservesPendingEditorSelection(bool material3) =>
#else
		[Fact]
		public Task TextMappingPreservesPendingEditorSelection() =>
#endif
			InvokeOnMainThreadAsync(() =>
			{
				var editor = new BatchingEditor { Text = "a" };
#if ANDROID
				var nativeEditor = GetPlatformControl(editor, material3);
#else
				var handler = CreateHandler<EditorHandler>(editor);
				var nativeEditor = GetPlatformControl(handler);
#endif

				editor.BatchBegin();
				editor.Text = "abcdef";
				editor.CursorPosition = 2;
				editor.SelectionLength = 2;
				Assert.Equal("a", nativeEditor.Text);
				editor.BatchCommit();

				Assert.Equal("abcdef", nativeEditor.Text);
				Assert.Equal(2, editor.CursorPosition);
				Assert.Equal(2, editor.SelectionLength);
#if ANDROID
				Assert.Equal(2, nativeEditor.SelectionStart);
				Assert.Equal(4, nativeEditor.SelectionEnd);
#else
				Assert.Equal(2, GetPlatformCursorPosition(handler));
				Assert.Equal(2, GetPlatformSelectionLength(handler));
#endif
			});

#if ANDROID || IOS || MACCATALYST || WINDOWS
		[Theory]
#if ANDROID
		[InlineData(false, false, "ori")]
		[InlineData(false, true, "new")]
		[InlineData(true, false, "ori")]
		[InlineData(true, true, "new")]
		public Task MaxLengthMappingPreservesPendingEditorText(bool material3, bool queueText, string expectedText) =>
#else
		[InlineData(false, "ori")]
		[InlineData(true, "new")]
		public Task MaxLengthMappingPreservesPendingEditorText(bool queueText, string expectedText) =>
#endif
#if WINDOWS
			InvokeOnMainThreadAsync(async () =>
#else
			InvokeOnMainThreadAsync(() =>
#endif
			{
				var editor = new BatchingEditor { Text = "original" };
#if ANDROID
				var nativeEditor = GetPlatformControl(editor, material3);
#else
				var nativeEditor = GetPlatformControl(CreateHandler<EditorHandler>(editor));
#endif

				editor.BatchBegin();
				editor.MaxLength = 3;
				if (queueText)
					editor.Text = "new";
				Assert.Equal("original", nativeEditor.Text);
				editor.BatchCommit();

				Assert.Equal(expectedText, editor.Text);
				Assert.Equal(expectedText, nativeEditor.Text);

#if WINDOWS
				if (queueText)
				{
					var changed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
					nativeEditor.TextChanged += (_, _) =>
					{
						if (nativeEditor.Text == "ok")
							changed.TrySetResult(editor.Text);
					};
					nativeEditor.Text = "ok";
					Assert.Equal("ok", await changed.Task.WaitAsync(TimeSpan.FromSeconds(5)));
				}
#elif IOS || MACCATALYST
				if (queueText)
				{
					nativeEditor.Text = "ok";
					Assert.Equal("ok", editor.Text);
				}
#endif
			});
#endif

		void SetupBuilder()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Editor, EditorHandler>();
				});
			});
		}

		[Theory]
		[InlineData(EditorAutoSizeOption.Disabled)]
		[InlineData(EditorAutoSizeOption.TextChanges)]
		public async Task AutoSizeInitializesCorrectly(EditorAutoSizeOption option)
		{
			var editor = new Editor
			{
				AutoSize = option,
				Text = "Test"
			};

			var layout = new VerticalStackLayout()
			{
				WidthRequest = 100,
				HeightRequest = 100,
				Children =
				{
					editor
				}
			};

			await AttachAndRun<LayoutHandler>(layout, async (_) =>
			{
				var frame = editor.Frame;

				await Task.Yield();

				var initialHeight = editor.Height;

				editor.Text += Environment.NewLine + " Some new text" + Environment.NewLine + " Some new text" + Environment.NewLine;

				layout.WidthRequest = 1000;
				layout.HeightRequest = 1000;

				await WaitForUIUpdate(frame, editor);

				if (option == EditorAutoSizeOption.TextChanges)
					Assert.True(initialHeight < editor.Height);
				else
					Assert.Equal(initialHeight, editor.Height);
			});
		}

		[Fact]
		public async Task EditorMeasureUpdatesWhenChangingHeight()
		{
			await ValidateEditorLayoutChangesForDisabledAutoSize(
				null,
				(control) => control.HeightRequest = 60,
				(control) =>
				{
					var frame = control.Frame;
					var desiredSize = control.DesiredSize;

					Assert.Equal(60, frame.Bottom, 0.5d);
					Assert.Equal(60, desiredSize.Height, 0.5d);
				});
		}

		[Fact]
		public async Task EditorMeasureUpdatesWhenChangingWidth()
		{

			await ValidateEditorLayoutChangesForDisabledAutoSize(
				null,
				(control) => control.WidthRequest = 60,
				(control) =>
				{
					var frame = control.Frame;
					var desiredSize = control.DesiredSize;

					Assert.Equal(60, frame.Right, 0.5d);
					Assert.Equal(60, desiredSize.Width, 0.5d);
				});
		}

		[Fact]
		public async Task EditorMeasureUpdatesWhenChangingMargin()
		{
			await ValidateEditorLayoutChangesForDisabledAutoSize(
				null,
				(control) => control.Margin = new Thickness(5, 5, 5, 5),
				(control) =>
				{
					var frame = control.Frame;
					var desiredSize = control.DesiredSize;

					Assert.Equal(55, frame.Right, 0.5d);
					Assert.Equal(60, desiredSize.Width, 0.5d);
				});
		}

		[Fact]
		public async Task EditorMeasureUpdatesWhenChangingMinHeight()
		{
			await ValidateEditorLayoutChangesForDisabledAutoSize(
				(control) =>
				{
					control.HeightRequest = Primitives.Dimension.Unset;
				},
				(control) => control.MinimumHeightRequest = 100,
				(control) =>
				{
					var frame = control.Frame;
					var desiredSize = control.DesiredSize;

					Assert.Equal(100, frame.Bottom, 0.5d);
					Assert.Equal(100, desiredSize.Height, 0.5d);
				});
		}

		[Fact]
		public async Task EditorMeasureUpdatesWhenChangingMaxHeight()
		{
			await ValidateEditorLayoutChangesForDisabledAutoSize(
				(control) =>
				{
					control.HeightRequest = Primitives.Dimension.Unset;
				},
				(control) => control.MaximumHeightRequest = 10,
				(control) =>
				{
					var frame = control.Frame;
					var desiredSize = control.DesiredSize;

					Assert.Equal(10, frame.Bottom, 0.5d);
					Assert.Equal(10, desiredSize.Height, 0.5d);
				});
		}

		[Fact]
		public async Task EditorMeasureUpdatesWhenChangingMinWidth()
		{
			await ValidateEditorLayoutChangesForDisabledAutoSize(
				(control) =>
				{
					control.WidthRequest = Primitives.Dimension.Unset;
				},
				(control) => control.MinimumWidthRequest = 100,
				(control) =>
				{
					var frame = control.Frame;
					var desiredSize = control.DesiredSize;

					Assert.Equal(100, frame.Width, 0.5d);
					Assert.Equal(100, desiredSize.Width, 0.5d);
				});
		}

		[Fact]
		public async Task EditorMeasureUpdatesWhenChangingMaxWidth()
		{
			await ValidateEditorLayoutChangesForDisabledAutoSize(
				(control) =>
				{
					control.WidthRequest = Primitives.Dimension.Unset;
					control.Text = String.Join(",", Enumerable.Range(0, 100).Select(x => "a").ToArray());
				},
				(control) =>
				{
					control.MaximumWidthRequest = 10;
				},
				(control) =>
				{
					var frame = control.Frame;
					var desiredSize = control.DesiredSize;

					Assert.Equal(10, frame.Width, 0.5d);
					Assert.Equal(10, desiredSize.Width, 0.5d);
				});
		}

		[Fact]
		[Description("The BackgroundColor of a Editor should match with native background color")]
		public async Task EditorBackgroundColorConsistent()
		{
			var expected = Colors.AliceBlue;
			var editor = new Editor()
			{
				BackgroundColor = expected,
				HeightRequest = 100,
				WidthRequest = 200
			};

			await ValidateHasColor(editor, expected, typeof(EditorHandler));
		}

		async Task ValidateEditorLayoutChangesForDisabledAutoSize(
			Action<Editor> arrange,
			Action<Editor> act,
			Action<Editor> assert
			)
		{
			SetupBuilder();
			var control = new Editor()
			{
				AutoSize = EditorAutoSizeOption.Disabled,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
			};

			control.HeightRequest = 50;
			control.WidthRequest = 50;
			control.MinimumWidthRequest = 0;
			control.MaximumWidthRequest = 100;
			control.MinimumHeightRequest = 0;
			control.MaximumHeightRequest = 100;

			IView layout = new VerticalStackLayout()
			{
				HeightRequest = 100,
				WidthRequest = 100,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				Children =
				{
					control
				}
			};

			arrange?.Invoke(control);

			await AttachAndRun<LayoutHandler>(layout, async (_) =>
			{
				await Task.Yield();
				var frame = control.Frame;
				act.Invoke(control);
				await WaitForUIUpdate(frame, control);
				assert.Invoke(control);
			});
		}

		static async Task WaitForUIUpdate(Graphics.Rect frame, Editor editor, int timeout = 1000, int interval = 100)
		{
			// Wait for layout to happen
			while (editor.Frame == frame && timeout >= 0)
			{
				await Task.Delay(interval);
				timeout -= interval;
			}
		}

#if WINDOWS
		// Only Windows needs the IsReadOnly workaround for MaxLength==0 to prevent text from being entered
		[Fact]
		public async Task MaxLengthIsReadOnlyValueTest()
		{
			Editor editor = new Editor();

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<EditorHandler>(editor);
				var platformControl = GetPlatformControl(handler);

				editor.MaxLength = 0;
				Assert.True(platformControl.IsReadOnly);
				editor.IsReadOnly = false;
				Assert.True(platformControl.IsReadOnly);

				editor.MaxLength = 10;
				Assert.False(platformControl.IsReadOnly);
				editor.IsReadOnly = true;
				Assert.True(platformControl.IsReadOnly);
			});
		}
#endif

		[Fact]
		[Description("The Opacity property of a Editor should match with native Opacity")]
		public async Task VerifyEditorOpacityProperty()
		{
			var editor = new Editor
			{
				Opacity = 0.35f
			};
			var expectedValue = editor.Opacity;

			var handler = await CreateHandlerAsync<EditorHandler>(editor);
			await InvokeOnMainThreadAsync(async () =>
			{
				var nativeOpacityValue = await GetPlatformOpacity(handler);
				Assert.Equal(expectedValue, nativeOpacityValue);
			});
		}

		[Fact]
		[Description("The IsVisible property of a Editor should match with native IsVisible")]
		public async Task VerifyEditorIsVisibleProperty()
		{
			var editor = new Editor();
			editor.IsVisible = false;
			var expectedValue = editor.IsVisible;

			var handler = await CreateHandlerAsync<EditorHandler>(editor);
			await InvokeOnMainThreadAsync(async () =>
			{
				var isVisible = await GetPlatformIsVisible(handler);
				Assert.Equal(expectedValue, isVisible);
			});
		}

		[Category(TestCategory.Editor)]
		[Collection(RunInNewWindowCollection)]
		public class EditorTextInputTests : TextInputTests<EditorHandler, Editor>
		{
			protected override int GetPlatformSelectionLength(EditorHandler handler) =>
				EditorTests.GetPlatformSelectionLength(handler);

			protected override int GetPlatformCursorPosition(EditorHandler handler) =>
				EditorTests.GetPlatformCursorPosition(handler);

			protected override Task<string> GetPlatformText(EditorHandler handler) =>
				EditorTests.GetPlatformText(handler);
		}
	}
}