#nullable enable
using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Controls;
using Windows.System;
using Xunit;
using WControl = Microsoft.UI.Xaml.Controls.Control;
using WDependencyProperty = Microsoft.UI.Xaml.DependencyProperty;
using WSetter = Microsoft.UI.Xaml.Setter;
using WStyle = Microsoft.UI.Xaml.Style;
using WTextAlignment = Microsoft.UI.Xaml.TextAlignment;

namespace Microsoft.Maui.DeviceTests
{
	public partial class EntryTests
	{
		[Fact]
		public Task SizeChangedStopsWhenPendingMappingDisconnectsEntry() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var mapper = new PropertyMapper<IEntry, IEntryHandler>(EntryHandler.Mapper);
				mapper.AppendToMapping(nameof(Entry.Opacity), static (handler, view) =>
				{
					if (view.Opacity == 0.5)
						handler.DisconnectHandler();
				});
				var entry = new BatchingEntry { VerticalTextAlignment = TextAlignment.Start };
				var handler = new EntryHandler(mapper);
				InitializeViewHandler(entry, handler);
				var textBox = GetPlatformControl(handler);
				textBox.Width = 120;
				await textBox.AttachAndRun(async () =>
				{
					var content = Assert.IsAssignableFrom<ScrollViewer>(textBox.GetDescendantByName<ScrollViewer>("ContentElement"));
					content.VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Bottom;
					await ResizeAsync(80);
					Assert.Equal(Microsoft.UI.Xaml.VerticalAlignment.Top, content.VerticalAlignment);

					entry.BatchBegin();
					try
					{
						entry.Opacity = 0.5;
						Assert.Same(handler, entry.Handler);
						await ResizeAsync(81);
						Assert.Null(entry.Handler);
					}
					finally
					{
						entry.BatchCommit();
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
		public Task EnterKeyUpStopsWhenPendingMappingDisconnectsNextEntry() =>
			InvokeOnMainThreadAsync(() =>
			{
				var mapper = new PropertyMapper<IEntry, IEntryHandler>(EntryHandler.Mapper);
				mapper.AppendToMapping(nameof(Entry.Opacity), static (handler, view) =>
				{
					if (view.Opacity == 0.5)
						handler.DisconnectHandler();
				});
				var entry = new BatchingEntry { ReturnType = ReturnType.Next };
				var handler = new EntryHandler(mapper);
				InitializeViewHandler(entry, handler);
				var nativeEntry = GetPlatformControl(handler);
				var completed = false;
				entry.Completed += (_, _) => completed = true;

				entry.BatchBegin();
				entry.Opacity = 0.5;
				handler.ProcessPlatformKeyDown(VirtualKey.ProcessKey);
				handler.ProcessPlatformKeyUp(nativeEntry, VirtualKey.Enter);
				Assert.Same(handler, entry.Handler);
				Assert.False(completed);

				handler.ProcessPlatformKeyDown(VirtualKey.Enter);
				handler.ProcessPlatformKeyUp(nativeEntry, VirtualKey.Enter);
				Assert.Null(entry.Handler);
				entry.BatchCommit();
				Assert.False(completed);
			});

		[Fact]
		public Task NativeTextChangeWinsOverPendingEntryText() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var entry = new BatchingEntry { Text = "original" };
				var nativeEntry = GetPlatformControl(CreateHandler<EntryHandler>(entry));
				var textChanged = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
				nativeEntry.TextChanged += (_, _) => textChanged.TrySetResult(entry.Text);

				entry.BatchBegin();
				try
				{
					entry.Text = "app";
					Assert.Equal("original", nativeEntry.Text);
					nativeEntry.Text = "native";
					Assert.Equal("native", await textChanged.Task.WaitAsync(TimeSpan.FromSeconds(5)));
				}
				finally
				{
					entry.BatchCommit();
				}

				Assert.Equal("native", entry.Text);
				Assert.Equal("native", nativeEntry.Text);
			});

		static TextBox GetPlatformControl(EntryHandler handler) =>
			handler.PlatformView;

		static Task<string> GetPlatformText(EntryHandler handler)
		{
			return InvokeOnMainThreadAsync(() => GetPlatformControl(handler).Text);
		}

		Task<float> GetPlatformOpacity(EntryHandler entryHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformControl(entryHandler);
				return (float)nativeView.Opacity;
			});
		}

		static void SetPlatformText(EntryHandler entryHandler, string text) =>
			GetPlatformControl(entryHandler).Text = text;

		static int GetPlatformCursorPosition(EntryHandler entryHandler) =>
			GetPlatformControl(entryHandler).SelectionStart;

		static int GetPlatformSelectionLength(EntryHandler entryHandler) =>
			GetPlatformControl(entryHandler).SelectionLength;

		[Fact]
		public Task PendingEntrySelectionLengthDoesNotReachDisconnectedTextBox() =>
			InvokeOnMainThreadAsync(() =>
			{
				var mapper = new PropertyMapper<IEntry, IEntryHandler>(EntryHandler.Mapper);
				mapper.AppendToMapping(nameof(Entry.CursorPosition), static (handler, view) =>
				{
					if (view.CursorPosition == 2)
						handler.DisconnectHandler();
				});
				var entry = new BatchingEntry { Text = "abcdef" };
				var handler = new EntryHandler(mapper);
				InitializeViewHandler(entry, handler);
				var nativeEntry = GetPlatformControl(handler);
				nativeEntry.Select(6, 0);
				Assert.Equal(6, entry.CursorPosition);

				entry.BatchBegin();
				entry.CursorPosition = 2;
				entry.SelectionLength = 2;
				entry.CursorPosition = 2;
				entry.BatchCommit();

				Assert.Null(entry.Handler);
				Assert.Equal(2, nativeEntry.SelectionStart);
				Assert.Equal(0, nativeEntry.SelectionLength);
			});

		[Fact]
		public Task RepeatedCursorPositionMapsBeforePendingEntrySelectionLength() =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry { Text = "abcdef" };
				var nativeEntry = GetPlatformControl(CreateHandler<EntryHandler>(entry));
				nativeEntry.Select(6, 0);
				Assert.Equal(6, entry.CursorPosition);

				entry.BatchBegin();
				entry.CursorPosition = 2;
				entry.SelectionLength = 2;
				entry.CursorPosition = 2;
				entry.BatchCommit();

				Assert.Equal(2, entry.CursorPosition);
				Assert.Equal(2, entry.SelectionLength);
				Assert.Equal(2, nativeEntry.SelectionStart);
				Assert.Equal(2, nativeEntry.SelectionLength);

				nativeEntry.Select(4, 1);
				Assert.Equal(4, entry.CursorPosition);
				Assert.Equal(1, entry.SelectionLength);
			});

		[Fact]
		public Task NativeEntrySelectionWinsOverPendingSelection() =>
			AttachAndRun<EntryHandler>(new BatchingEntry { Text = "abcdef" }, handler =>
			{
				var entry = Assert.IsType<BatchingEntry>(handler.VirtualView);
				var textBox = GetPlatformControl(handler);
				textBox.Select(0, 0);

				entry.BatchBegin();
				entry.CursorPosition = 2;
				entry.SelectionLength = 1;
				Assert.Equal(0, textBox.SelectionStart);
				textBox.Select(4, 2);
				entry.BatchCommit();

				Assert.Equal(4, entry.CursorPosition);
				Assert.Equal(2, entry.SelectionLength);
				Assert.Equal(4, textBox.SelectionStart);
				Assert.Equal(2, textBox.SelectionLength);

				textBox.Select(1, 1);
				Assert.Equal(1, entry.CursorPosition);
				Assert.Equal(1, entry.SelectionLength);
			});

		[Theory]
		[InlineData(1, 2, 2)]
		[InlineData(4, 2, 0)]
		public Task NativeEntrySelectionIsRestoredAfterPendingTextMapping(int start, int length, int expectedLength) =>
			AttachAndRun<EntryHandler>(new BatchingEntry { Text = "abcdef" }, handler =>
			{
				var entry = Assert.IsType<BatchingEntry>(handler.VirtualView);
				var textBox = GetPlatformControl(handler);
				textBox.Select(0, 0);

				entry.BatchBegin();
				entry.Text = "wxyz";
				entry.CursorPosition = 2;
				entry.SelectionLength = 1;
				Assert.Equal("abcdef", textBox.Text);
				textBox.Select(start, length);
				Assert.Equal("wxyz", textBox.Text);
				entry.BatchCommit();

				Assert.Equal("wxyz", entry.Text);
				Assert.Equal(start, entry.CursorPosition);
				Assert.Equal(expectedLength, entry.SelectionLength);
				Assert.Equal(start, textBox.SelectionStart);
				Assert.Equal(expectedLength, textBox.SelectionLength);
			});

		[Fact]
		public Task MaxLengthMappingPreservesPendingEntryText() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var entry = new BatchingEntry { Text = "original" };
				var handler = CreateHandler<EntryHandler>(entry);
				var nativeEntry = GetPlatformControl(handler);

				entry.BatchBegin();
				entry.MaxLength = 3;
				entry.Text = "new";
				Assert.Equal("original", nativeEntry.Text);
				entry.BatchCommit();

				Assert.Equal("new", entry.Text);
				Assert.Equal("new", nativeEntry.Text);

				var changed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
				nativeEntry.TextChanged += (_, _) =>
				{
					if (nativeEntry.Text == "ok")
						changed.TrySetResult(entry.Text);
				};
				nativeEntry.Text = "ok";
				Assert.Equal("ok", await changed.Task.WaitAsync(TimeSpan.FromSeconds(5)));
			});

		[Fact]
		public Task TextTransformMappingKeepsFeedbackForPendingText() =>
			VerifyTextTransformMappingKeepsFeedbackForPendingText();

		[Fact]
		public Task MaxLengthMappingKeepsFeedbackWhenTextIsNotQueued() =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry { Text = "original" };
				var handler = CreateHandler<EntryHandler>(entry);
				var nativeEntry = GetPlatformControl(handler);

				entry.BatchBegin();
				entry.MaxLength = 3;
				Assert.Equal("original", nativeEntry.Text);
				entry.BatchCommit();

				Assert.Equal("ori", entry.Text);
				Assert.Equal("ori", nativeEntry.Text);
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task TextMappingKeepsFeedbackForUnqueuedSelectionProperties(bool queueCursorPosition) =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry { Text = "original" };
				var handler = CreateHandler<EntryHandler>(entry);
				var nativeEntry = GetPlatformControl(handler);
				nativeEntry.Select(1, 2);
				Assert.Equal(1, entry.CursorPosition);
				Assert.Equal(2, entry.SelectionLength);

				entry.BatchBegin();
				entry.Text = "abcdef";
				if (queueCursorPosition)
					entry.CursorPosition = 2;
				entry.BatchCommit();

				Assert.Equal(queueCursorPosition ? 2 : 6, nativeEntry.SelectionStart);
				Assert.Equal(nativeEntry.SelectionStart, entry.CursorPosition);
				Assert.Equal(0, nativeEntry.SelectionLength);
				Assert.Equal(0, entry.SelectionLength);
			});

		Task<bool> GetPlatformIsVisible(EntryHandler entryHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformControl(entryHandler);
				return nativeView.Visibility == Microsoft.UI.Xaml.Visibility.Visible;
			});
		}
		//src/Compatibility/Core/tests/WinUI/FlowDirectionTests.cs
		[Theory]
		[InlineData(true, FlowDirection.LeftToRight, WTextAlignment.Left)]
		[InlineData(true, FlowDirection.RightToLeft, WTextAlignment.Left)]
		[InlineData(false, FlowDirection.LeftToRight, WTextAlignment.Left)]
		[InlineData(false, FlowDirection.RightToLeft, WTextAlignment.Left)]
		[Description("The Entry's text alignment should match the expected alignment when FlowDirection is applied explicitly or implicitly.")]
		public async Task EntryAlignmentMatchesFlowDirection(bool isExplicit, FlowDirection flowDirection, WTextAlignment expectedAlignment)
		{
			var entry = new Entry { Text = "Checking flow direction", HorizontalTextAlignment = TextAlignment.Start };
			var contentPage = new ContentPage { Title = "Flow Direction", Content = entry };

			if (isExplicit)
			{
				entry.FlowDirection = flowDirection;
			}
			else
			{
				contentPage.FlowDirection = flowDirection;
			}

			var handler = await CreateHandlerAsync<EntryHandler>(entry);
			var nativeAlignment = await contentPage.Dispatcher.DispatchAsync(() =>
			{
				var textField = GetPlatformControl(handler);
				return textField.TextAlignment;
			});

			Assert.Equal(expectedAlignment, nativeAlignment);
		}

		[Fact]
		[Description("Password entry should refresh obfuscation when identical text is pasted")]
		public async Task PasswordEntryObfuscatesIdenticalPastedText()
		{
			var entry = new Entry
			{
				Text = "password123",
				IsPassword = true
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<EntryHandler>(entry);
				var platformControl = GetPlatformControl(handler);
				var passwordTextBox = platformControl as Microsoft.Maui.Platform.MauiPasswordTextBox;

				Assert.NotNull(passwordTextBox);
				Assert.True(passwordTextBox.IsPassword);

				// Verify the text is initially obfuscated
				Assert.Equal(new string('●', entry.Text.Length), passwordTextBox.Text);

				// Simulate pasting the same text by setting the same text value
				passwordTextBox.Text = "password123";

				// This is equivalent to what happens when a user pastes identical text via Ctrl+V
				passwordTextBox.GetType().GetMethod("UpdatePasswordIfNeeded",
					System.Reflection.BindingFlags.NonPublic |
					System.Reflection.BindingFlags.Instance)?.Invoke(passwordTextBox, null);


				// Verify the text is still properly obfuscated after the "paste" operation
				Assert.Equal(new string('●', entry.Text.Length), passwordTextBox.Text);
			});
		}

		[Fact]
		[Description("Password entry should not crash when platform text is set from empty")]
		public async Task PasswordEntryPlatformSetDoesNotCrash()
		{
			var entry = new Entry
			{
				Text = string.Empty,
				IsPassword = true
			};

			var handler = await CreateHandlerAsync<EntryHandler>(entry);

			await InvokeOnMainThreadAsync(() =>
			{
				var platformControl = GetPlatformControl(handler);
				var passwordTextBox = platformControl as Microsoft.Maui.Platform.MauiPasswordTextBox;

				Assert.NotNull(passwordTextBox);
				Assert.True(passwordTextBox.IsPassword);

				// Setting Text on an empty password entry triggers TextChanging event which previously threw ArgumentOutOfRangeException
				passwordTextBox.Text = "test";
				Assert.Equal("test", passwordTextBox.Text);
			});
		}

		[Fact]
		public async Task UnfocusPreservesStyleOwnedTabStopState()
		{
			var entry = new Entry();

			await InvokeOnMainThreadAsync(() =>
			{
				var platformControl = GetPlatformControl(CreateHandler<EntryHandler>(entry));
				platformControl.Style = CreateTabStopStyle(true);

				Assert.True(platformControl.IsTabStop);
				Assert.Same(
					WDependencyProperty.UnsetValue,
					platformControl.ReadLocalValue(WControl.IsTabStopProperty));

				platformControl.Unfocus(entry);

				Assert.True(platformControl.IsTabStop);
				Assert.Same(
					WDependencyProperty.UnsetValue,
					platformControl.ReadLocalValue(WControl.IsTabStopProperty));

				platformControl.Style = CreateTabStopStyle(false);
				Assert.False(platformControl.IsTabStop);
				Assert.Same(
					WDependencyProperty.UnsetValue,
					platformControl.ReadLocalValue(WControl.IsTabStopProperty));
			});
		}

		static WStyle CreateTabStopStyle(bool isTabStop)
		{
			var style = new WStyle(typeof(TextBox));
			style.Setters.Add(new WSetter
			{
				Property = WControl.IsTabStopProperty,
				Value = isTabStop
			});
			return style;
		}
	}
}
