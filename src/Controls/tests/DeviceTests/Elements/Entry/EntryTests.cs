using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Entry)]
	public partial class EntryTests : ControlsHandlerTestBase
	{
		void SetupBuilder()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Entry, EntryHandler>();
				});
			});
		}

		sealed class BatchingEntry : Entry, IPropertyUpdateBatchingElement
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
			public PropertyMapper<Entry> TestMapper { get; init; }

			PropertyMapper IPropertyMapperView.GetPropertyMapperOverrides()
			{
				if (!UseMaterial3TextMappings)
					return TestMapper;

				// Use the Controls mappings with Handler2 without changing the process-wide feature switch.
				var mapper = TestMapper ?? new PropertyMapper<Entry>();
				static void MapMaterialText(IElementHandler handler, Entry entry) => MapText((EntryHandler2)handler, entry);
				mapper[nameof(Text)] = MapMaterialText;
				mapper[nameof(TextTransform)] = MapMaterialText;

				return mapper;
			}
#endif
		}

#if ANDROID || IOS || MACCATALYST
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task TextMappingKeepsFeedbackForUnqueuedSelectionProperties(bool queueCursorPosition) =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry { Text = "original" };
				var handler = CreateHandler<EntryHandler>(entry);
				var nativeEntry = GetPlatformControl(handler);
#if ANDROID
				nativeEntry.SetSelection(1, 3);
				Assert.Equal(1, nativeEntry.SelectionStart);
#else
				Platform.TextInputExtensions.SetTextRange(nativeEntry, 1, 2);
				Assert.Equal(1, GetPlatformCursorPosition(handler));
#endif
				Assert.Equal(2, GetPlatformSelectionLength(handler));
				Assert.Equal(1, entry.CursorPosition);
				Assert.Equal(2, entry.SelectionLength);

				entry.BatchBegin();
				entry.Text = "abcdef";
				if (queueCursorPosition)
					entry.CursorPosition = 2;
				entry.BatchCommit();

#if ANDROID
				Assert.Equal(queueCursorPosition ? 2 : 6, nativeEntry.SelectionStart);
#else
				Assert.Equal(queueCursorPosition ? 2 : 6, GetPlatformCursorPosition(handler));
#endif
				Assert.Equal(queueCursorPosition ? 2 : 6, entry.CursorPosition);
				Assert.Equal(0, GetPlatformSelectionLength(handler));
				Assert.Equal(0, entry.SelectionLength);
			});

		[Fact]
		public Task MaxLengthMappingPreservesPendingEntryText() =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry { Text = "original" };
				var handler = CreateHandler<EntryHandler>(entry);
				var nativeEntry = GetPlatformControl(handler);

				CommitMaxLengthAndTextBatch(entry, () => nativeEntry.Text);
#if IOS || MACCATALYST
				nativeEntry.Text = "ok";
				Assert.Equal("ok", entry.Text);
#endif
			});

		static void CommitMaxLengthAndTextBatch(Entry entry, Func<string> nativeText)
		{
			entry.BatchBegin();
			entry.MaxLength = 3;
			entry.Text = "new";
			Assert.Equal("original", nativeText());
			entry.BatchCommit();

			Assert.Equal("new", entry.Text);
			Assert.Equal("new", nativeText());
		}
#endif

		[Fact]
		public Task TextMappingPreservesPendingEntrySelection() =>
			InvokeOnMainThreadAsync(() =>
			{
				var entry = new BatchingEntry { Text = "a" };
				var handler = CreateHandler<EntryHandler>(entry);
				var nativeEntry = GetPlatformControl(handler);

				CommitTextAndSelectionBatch(entry, () => Assert.Equal("a", nativeEntry.Text));

				Assert.Equal("abcdef", nativeEntry.Text);
#if ANDROID
				Assert.Equal(2, nativeEntry.SelectionStart);
#else
				Assert.Equal(2, GetPlatformCursorPosition(handler));
#endif
				Assert.Equal(2, GetPlatformSelectionLength(handler));
			});

		static void CommitTextAndSelectionBatch(Entry entry, Action assertBeforeCommit)
		{
			entry.BatchBegin();
			entry.Text = "abcdef";
			entry.CursorPosition = 2;
			entry.SelectionLength = 2;
			assertBeforeCommit();
			entry.BatchCommit();

			Assert.Equal(2, entry.CursorPosition);
			Assert.Equal(2, entry.SelectionLength);
		}

#if WINDOWS || IOS || MACCATALYST
		Task VerifyTextTransformMappingKeepsFeedbackForPendingText()
		{
			var entry = new BatchingEntry { Text = "original" };
			return AttachAndRun<EntryHandler>(entry, async handler =>
			{
				var nativeEntry = GetPlatformControl(handler);

				entry.BatchBegin();
				entry.TextTransform = TextTransform.Uppercase;
				entry.Text = "new";
				Assert.Equal("original", nativeEntry.Text);
				entry.BatchCommit();

				Assert.Equal("NEW", nativeEntry.Text);
				await AssertionExtensions.AssertEventually(() => entry.Text == "NEW");
			});
		}
#endif

		[Fact(
#if WINDOWS
		Skip = "Fails on Windows"
#endif
		)]
		public async Task MaxLengthTrims()
		{
			var entry = new Entry
			{
				Text = "This is text",
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<EntryHandler>(entry);

				entry.MaxLength = 4;
				Assert.Equal("This", entry.Text);

				var platformText = await GetPlatformText(handler);
				Assert.Equal("This", platformText);
			});
		}

		[Fact(
#if WINDOWS
		Skip = "Fails on Windows"
#endif
		)]
		public async Task InitializingTextTransformBeforeTextShouldUpdateTextProperty()
		{
			var entry = new Entry
			{
				TextTransform = TextTransform.Uppercase,
				Text = "initial text"
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<EntryHandler>(entry);

				Assert.Equal("INITIAL TEXT", entry.Text);
			});
		}

		[Theory(
#if WINDOWS
		Skip = "Fails on Windows"
#endif
		)]
		[InlineData("hello", "HELLO")]
		[InlineData("woRld", "WORLD")]
		public async Task ChangingPlatformTextPreservesTextTransform(string text, string expected)
		{
			var entry = new Entry
			{
				TextTransform = TextTransform.Uppercase,
				Text = "initial text"
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<EntryHandler>(entry);

				SetPlatformText(handler, text);

				Assert.Equal(expected, entry.Text);
			});
		}

#if WINDOWS
		// Only Windows needs the IsReadOnly workaround for MaxLength==0 to prevent text from being entered
		[Fact]
		public async Task MaxLengthIsReadOnlyValueTest()
		{
			Entry entry = new Entry();

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<EntryHandler>(entry);
				var platformControl = GetPlatformControl(handler);

				entry.MaxLength = 0;
				Assert.True(platformControl.IsReadOnly);
				entry.IsReadOnly = false;
				Assert.True(platformControl.IsReadOnly);

				entry.MaxLength = 10;
				Assert.False(platformControl.IsReadOnly);
				entry.IsReadOnly = true;
				Assert.True(platformControl.IsReadOnly);
			});
		}


		[Fact(DisplayName = "Unfocus will work when page is shown a 2nd time")]
		public async Task UnFocusOnEntryAfterPagePop()
		{
			int unfocused = 0;
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler(typeof(Toolbar), typeof(ToolbarHandler));
					handlers.AddHandler(typeof(NavigationPage), typeof(NavigationViewHandler));
					handlers.AddHandler<Page, PageHandler>();
					handlers.AddHandler(typeof(Window), typeof(WindowHandlerStub));
					handlers.AddHandler(typeof(Entry), typeof(EntryHandler));

				});
			});
			var entry = new Entry();
			entry.Unfocused += (s, e) =>
			{
				if (!e.IsFocused)
				{
					unfocused++;
				}
			};
			var navPage = new NavigationPage(new ContentPage { Content = entry });
			var window = new Window(navPage);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async (handler) =>
			{
				await FocusEntry();
				await UnfocusEntry();
				Assert.Equal(1, unfocused);

				await navPage.PushAsync(new ContentPage());
				await navPage.PopAsync();
				await OnLoadedAsync(entry);

				await FocusEntry();
				await UnfocusEntry();
				Assert.Equal(2, unfocused);

				async Task FocusEntry()
				{
					var platformView = ((EntryHandler)entry.Handler).PlatformView;
					if (!entry.IsFocused)
					{
						// Subscribe before the mutation so even a synchronous focus event is observed.
						var focused = platformView.WaitForFocused();
						entry.Focus();
						await focused;
					}

					Assert.True(entry.IsFocused);
					Assert.Same(platformView, UI.Xaml.Input.FocusManager.GetFocusedElement(platformView.XamlRoot));
				}

				async Task UnfocusEntry()
				{
					var platformView = ((EntryHandler)entry.Handler).PlatformView;
					var unfocusedTask = platformView.WaitForUnFocused();
					entry.Unfocus();
					await unfocusedTask;

					Assert.False(entry.IsFocused);
					Assert.NotSame(platformView, UI.Xaml.Input.FocusManager.GetFocusedElement(platformView.XamlRoot));
				}
			});
		}
#endif

		[Fact]
		[Description("The BackgroundColor of a Entry should match with native background color")]
		public async Task EntryBackgroundColorConsistent()
		{
			var expected = Colors.AliceBlue;
			var entry = new Entry()
			{
				BackgroundColor = expected,
				HeightRequest = 100,
				WidthRequest = 200
			};

			await ValidateHasColor(entry, expected, typeof(EntryHandler));
		}

		[Fact]
		[Description("The Opacity property of an Entry should match with native Opacity")]
		public async Task VerifyEntryOpacityProperty()
		{
			var entry = new Entry
			{
				Opacity = 0.35f
			};
			var expectedValue = entry.Opacity;

			var handler = await CreateHandlerAsync<EntryHandler>(entry);
			await InvokeOnMainThreadAsync(async () =>
			{
				var nativeOpacityValue = await GetPlatformOpacity(handler);
				Assert.Equal(expectedValue, nativeOpacityValue);
			});
		}

		[Fact]
		[Description("The IsVisible property of a Entry should match with native IsVisible")]
		public async Task VerifyEntryIsVisibleProperty()
		{
			var entry = new Entry();
			entry.IsVisible = false;
			var expectedValue = entry.IsVisible;

			var handler = await CreateHandlerAsync<EntryHandler>(entry);
			await InvokeOnMainThreadAsync(async () =>
			{
				var isVisible = await GetPlatformIsVisible(handler);
				Assert.Equal(expectedValue, isVisible);
			});
		}

		[Fact(DisplayName = "Android crash when Entry has more than 5000 characters")]
		[Category(TestCategory.Entry)]
		public async Task EntryWithLongTextDoesNotCrash()
		{
			string longText = new string('A', 5001);
			var entry = new Entry
			{
				Text = longText,
			};

			var handler = await CreateHandlerAsync<EntryHandler>(entry);
			var platformEntry = GetPlatformControl(handler);
			Assert.NotNull(platformEntry);
			Assert.Equal(longText, await GetPlatformText(handler));

		}

		[Fact(DisplayName = "Entry with longer text and short text updates correctly")]
		[Category(TestCategory.Entry)]
		public async Task EntryWithLongTextAndShortText_UpdatesTextCorrectly()
		{
			string longText = new string('A', 5001);
			var entry = new Entry
			{
				Text = longText
			};

			var handler = await CreateHandlerAsync<EntryHandler>(entry);
#if !ANDROID
		    	await InvokeOnMainThreadAsync(() =>
			{
				SetPlatformText(handler, "short");
			});
#else
			SetPlatformText(handler, "short");
#endif
			Assert.Equal("short", await GetPlatformText(handler));
		}

		[Fact(
#if WINDOWS
		Skip = "Fails on Windows"
#endif
		)]
		[Description("Entry MaxLength and Text property order is respected")]
		[Category(TestCategory.Entry)]
		public async Task EntryMaxLengthAndTextOrder_RespectsMaxLength()
		{
			string longText = new string('C', 50);
			var entry = new Entry
			{
				MaxLength = 10,
				Text = longText
			};

			var handler = await CreateHandlerAsync<EntryHandler>(entry);
			Assert.Equal(longText.Substring(0, 10), await GetPlatformText(handler));
		}

		[Category(TestCategory.Entry)]
		[Collection(RunInNewWindowCollection)]
		public class EntryTextInputTests : TextInputTests<EntryHandler, Entry>
		{
			protected override int GetPlatformSelectionLength(EntryHandler handler) =>
				EntryTests.GetPlatformSelectionLength(handler);

			protected override int GetPlatformCursorPosition(EntryHandler handler) =>
				EntryTests.GetPlatformCursorPosition(handler);

			protected override Task<string> GetPlatformText(EntryHandler handler) =>
				EntryTests.GetPlatformText(handler);
		}
	}
}
