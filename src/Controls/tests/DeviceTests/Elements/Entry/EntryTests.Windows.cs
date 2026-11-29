#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;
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

		[Fact]
		public async Task CaseOnlyPlatformEditPreservesCaretWithoutNotification()
		{
			var entry = new Entry { Text = "ABCD", TextTransform = TextTransform.Uppercase };

			await AttachAndRun<EntryHandler>(entry, async handler =>
			{
				var textBox = GetPlatformControl(handler);
				Assert.True(textBox.Focus(Microsoft.UI.Xaml.FocusState.Programmatic));

				async Task DrainTextChanges()
				{
					var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					Assert.True(textBox.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => idle.TrySetResult()));
					await idle.Task.WaitAsync(TimeSpan.FromSeconds(5));
				}

				await DrainTextChanges();
				var changes = 0;
				entry.TextChanged += (_, _) => changes++;

				textBox.Text = "AbCD";
				// TextChanged is queued; verify the correction hasn't run before setting the caret.
				Assert.Equal("AbCD", textBox.Text);
				textBox.Select(2, 0);
				await DrainTextChanges();

				Assert.Equal("ABCD", textBox.Text);
				Assert.Equal("ABCD", entry.Text);
				Assert.Equal(2, GetPlatformCursorPosition(handler));
				Assert.Equal(0, GetPlatformSelectionLength(handler));
				Assert.Equal(2, entry.CursorPosition);
				Assert.Equal(0, entry.SelectionLength);
				Assert.Equal(0, changes);
			});
		}

		[Fact]
		public async Task NonSecureNativeTextEditRaisesOneTransformedChange()
		{
			var entry = new Entry { TextTransform = TextTransform.Uppercase };

			await AttachAndRun<EntryHandler>(entry, async handler =>
			{
				var textBox = Assert.IsType<MauiPasswordTextBox>(GetPlatformControl(handler));
				Assert.False(textBox.IsPassword);
				var changes = new List<string>();
				var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				entry.TextChanged += (_, args) =>
				{
					changes.Add(args.NewTextValue);
					changed.TrySetResult();
				};

				SetPlatformText(handler, "d");
				await changed.Task.WaitAsync(TimeSpan.FromSeconds(5));

				// Drain the native echo before checking the number of managed notifications.
				var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				Assert.True(textBox.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => idle.TrySetResult()));
				await idle.Task.WaitAsync(TimeSpan.FromSeconds(5));

				Assert.Equal("D", textBox.Text);
				Assert.Equal("D", entry.Text);
				Assert.Equal("D", Assert.Single(changes));
			});
		}

		[Fact]
		public async Task NativePasswordTextBoxPreservesCasing()
		{
			const string input = "aB";
			var entry = new Entry { TextTransform = TextTransform.Uppercase };

			await AttachAndRun<EntryHandler>(entry, async handler =>
			{
				var passwordBox = Assert.IsType<MauiPasswordTextBox>(GetPlatformControl(handler));
				passwordBox.IsPassword = true;
				var changes = new List<string>();
				var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				entry.TextChanged += (_, args) =>
				{
					changes.Add(args.NewTextValue);
					changed.TrySetResult();
				};

				passwordBox.Password = input;
				await changed.Task.WaitAsync(TimeSpan.FromSeconds(5));

				Assert.Equal(input, passwordBox.Password);
				Assert.Equal(input, entry.Text);
				Assert.Equal(input, Assert.Single(changes));
			});
		}

		static int GetPlatformCursorPosition(EntryHandler entryHandler) =>
			GetPlatformControl(entryHandler).SelectionStart;

		static int GetPlatformSelectionLength(EntryHandler entryHandler) =>
			GetPlatformControl(entryHandler).SelectionLength;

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
