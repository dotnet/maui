#nullable enable
using System.ComponentModel;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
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

		static int GetPlatformCursorPosition(EntryHandler entryHandler) =>
			GetPlatformControl(entryHandler).SelectionStart;

		static int GetPlatformSelectionLength(EntryHandler entryHandler) =>
			GetPlatformControl(entryHandler).SelectionLength;

		[Fact]
		public Task TextMappingPreservesPendingEntrySelection() =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry { Text = "a" };
				var handler = CreateHandler<EntryHandler>(entry);
				var nativeEntry = GetPlatformControl(handler);

				entry.BatchBegin();
				entry.Text = "abcdef";
				entry.CursorPosition = 2;
				entry.SelectionLength = 2;
				Assert.Equal("a", nativeEntry.Text);
				entry.BatchCommit();

				Assert.Equal("abcdef", nativeEntry.Text);
				Assert.Equal(2, entry.CursorPosition);
				Assert.Equal(2, entry.SelectionLength);
				Assert.Equal(2, nativeEntry.SelectionStart);
				Assert.Equal(2, nativeEntry.SelectionLength);

				nativeEntry.Select(4, 1);
				Assert.Equal(4, entry.CursorPosition);
				Assert.Equal(1, entry.SelectionLength);
			});

		sealed class BatchingEntry : Entry, IPropertyUpdateBatchingElement
		{
			bool IPropertyUpdateBatchingElement.IsPropertyUpdateBatchingEnabled => true;
			bool IPropertyUpdateBatchingElement.IsAutomaticPropertyUpdateBatchingEnabled => false;
			bool IPropertyUpdateBatchingElement.IsPropertyUpdateBatchingExplicitlyScoped => Batched;
		}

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
