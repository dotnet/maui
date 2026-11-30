using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.DeviceTests.TestCases;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class EntryTests
	{
		static UITextField GetPlatformControl(EntryHandler handler) =>
			(UITextField)handler.PlatformView;

		static Task<string> GetPlatformText(EntryHandler handler)
		{
			return InvokeOnMainThreadAsync(() => GetPlatformControl(handler).Text);
		}

		static void SetPlatformText(EntryHandler entryHandler, string text) =>
			GetPlatformControl(entryHandler).Text = text;

		[Theory]
		[InlineData("AB", false, "aB", "AB")]
		[InlineData("", false, "AB", "AB")]
		[InlineData("", true, "aB", "aB")]
		public async Task RejectedOverlongPasteRaisesOneTextChanged(string initial, bool secure, string expectedText, string expectedDisplay)
		{
			var source = new Entry { Text = initial };
			var entry = new Entry { TextTransform = TextTransform.Uppercase, MaxLength = 2 };
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));

			await AttachAndRun<EntryHandler>(entry, handler =>
			{
				var textField = handler.PlatformView;
				textField.SecureTextEntry = secure;
				Assert.Equal(initial, textField.Text ?? string.Empty);
				var changes = new List<TextChangedEventArgs>();
				entry.TextChanged += (_, args) => changes.Add(args);

				var range = new NSRange(0, initial.Length);
				if (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26))
				{
					using var firstRange = NSValue.FromRange(initial.Length == 0 ? range : new NSRange(0, 1));
					using var secondRange = initial.Length == 0 ? null : NSValue.FromRange(new NSRange(1, 1));
					var ranges = secondRange is null ? new[] { firstRange } : new[] { firstRange, secondRange };
					Assert.False(textField.ShouldChangeCharactersInRanges(textField, ranges, "aBc"));
				}
				else
				{
					Assert.False(textField.ShouldChangeCharacters(textField, range, "aBc"));
				}

				Assert.Equal(expectedText, entry.Text);
				Assert.Equal(expectedText, source.Text);
				Assert.Equal(expectedDisplay, textField.Text);
				var change = Assert.Single(changes);
				Assert.Equal(initial, change.OldTextValue);
				Assert.Equal(expectedText, change.NewTextValue);
			});
		}

		[Fact]
		public Task InterfaceEntryHandlerTransformsDisplayWithoutChangingRawInput() =>
			AssertEditingChanged<EditingOnlyEntryHandler>("aB");

		[Fact]
		public Task EntryHandlerWithReplacementListenersPreservesRawInput() =>
			AssertEditingChanged<ReplacementListenersEntryHandler>("aB");

		[Fact]
		public Task EntryHandlerSubclassWithStockListenersRaisesOneTransformedChange() =>
			AssertEditingChanged<StockListenersEntryHandler>("AB");

		async Task AssertEditingChanged<THandler>(string expected)
			where THandler : ViewHandler<IEntry, MauiTextField>, new()
		{
			const string input = "aB";
			var entry = new Entry { TextTransform = TextTransform.Uppercase };
			var source = new Entry();
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));

			await AttachAndRun<THandler>(entry, handler =>
			{
				var changes = new List<string>();
				entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);
				var textField = handler.PlatformView;

				textField.SuppressTextPropertySet(true);
				try
				{
					textField.Text = input;
				}
				finally
				{
					textField.SuppressTextPropertySet(false);
				}
				textField.SendActionForControlEvents(UIControlEvent.EditingChanged);

				Assert.Equal("AB", textField.Text);
				Assert.Equal(expected, entry.Text);
				Assert.Equal(expected, source.Text);
				Assert.Equal(expected, Assert.Single(changes));
			});
		}

		sealed class StockListenersEntryHandler : EntryHandler
		{
		}

		sealed class ReplacementListenersEntryHandler : EntryHandler
		{
			// Intentionally replace the stock listeners, forwarding only the native edit.
			protected override void ConnectHandler(MauiTextField platformView) =>
				platformView.EditingChanged += OnEditingChanged;

			protected override void DisconnectHandler(MauiTextField platformView) =>
				platformView.EditingChanged -= OnEditingChanged;

			void OnEditingChanged(object sender, EventArgs args) =>
				VirtualView?.UpdateText(PlatformView.Text);
		}

		sealed class EditingOnlyEntryHandler : ViewHandler<IEntry, MauiTextField>, IEntryHandler
		{
			public EditingOnlyEntryHandler() : base(EntryHandler.Mapper)
			{
			}

			protected override MauiTextField CreatePlatformView() => new();

			protected override void ConnectHandler(MauiTextField platformView)
			{
				base.ConnectHandler(platformView);
				platformView.EditingChanged += OnEditingChanged;
			}

			protected override void DisconnectHandler(MauiTextField platformView)
			{
				platformView.EditingChanged -= OnEditingChanged;
				base.DisconnectHandler(platformView);
			}

			void OnEditingChanged(object sender, EventArgs args) =>
				VirtualView?.UpdateText(PlatformView.Text);
		}

		[Fact]
		public async Task CaseOnlyPlatformEditPreservesCaretWithoutNotification()
		{
			var entry = new Entry { Text = "ABCD", TextTransform = TextTransform.Uppercase };

			await AttachAndRun<EntryHandler>(entry, handler =>
			{
				var textField = Assert.IsType<MauiTextField>(GetPlatformControl(handler));
				Assert.True(textField.BecomeFirstResponder());
				var changes = 0;
				entry.TextChanged += (_, _) => changes++;

				// Set the text and caret as UIKit would before raising EditingChanged.
				textField.SuppressTextPropertySet(true);
				try
				{
					textField.Text = "AbCD";
					textField.SetTextRange(2, 0);
				}
				finally
				{
					textField.SuppressTextPropertySet(false);
				}
				textField.SendActionForControlEvents(UIControlEvent.EditingChanged);

				Assert.Equal("ABCD", textField.Text);
				Assert.Equal("ABCD", entry.Text);
				Assert.Equal(2, GetPlatformCursorPosition(handler));
				Assert.Equal(0, GetPlatformSelectionLength(handler));
				Assert.Equal(2, entry.CursorPosition);
				Assert.Equal(0, entry.SelectionLength);
				Assert.Equal(0, changes);
			});
		}

		[Fact]
		public async Task NativeTextEditUsesCustomTextTransform()
		{
			const string expected = "\u0130";
			var entry = new TurkishEntry { TextTransform = TextTransform.Uppercase };

			await AttachAndRun<EntryHandler>(entry, handler =>
			{
				var changes = new List<string>();
				entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);

				SetPlatformText(handler, "i");

				Assert.Equal(expected, GetPlatformControl(handler).Text);
				Assert.Equal(expected, entry.Text);
				Assert.Equal(expected, Assert.Single(changes));
			});
		}

		sealed class TurkishEntry : Entry, ITextElement
		{
			string ITextElement.UpdateFormsText(string original, TextTransform transform) =>
				transform == TextTransform.Uppercase
					? (original ?? string.Empty).ToUpper(CultureInfo.GetCultureInfo("tr-TR"))
					: UpdateFormsText(original, transform);
		}

		[Theory]
		[InlineData(1, "A")]
		[InlineData(2, "AA")]
		public async Task ExpandingNativeTextTransformRespectsMaxLength(int maxLength, string expected)
		{
			var entry = new ExpandingEntry { TextTransform = TextTransform.Uppercase, MaxLength = maxLength };
			var source = new Entry();
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));

			await AttachAndRun<EntryHandler>(entry, handler =>
			{
				var changes = new List<string>();
				entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);

				SetPlatformText(handler, "A");

				Assert.Equal(expected, GetPlatformControl(handler).Text);
				Assert.Equal(expected, entry.Text);
				Assert.Equal(expected, source.Text);
				Assert.Equal(expected, Assert.Single(changes));
			});
		}

		sealed class ExpandingEntry : Entry, ITextElement
		{
			int _expansions;

			string ITextElement.UpdateFormsText(string original, TextTransform transform)
			{
				if (transform == TextTransform.Uppercase && original is "A" or "AA")
				{
					// Fail promptly rather than overflowing the stack if the native trim loops.
					Assert.True(++_expansions <= 10, "Native text correction did not converge.");
					return original + "A";
				}

				return UpdateFormsText(original, transform);
			}
		}

		[Fact]
		public async Task RejectedOverlongPasteWithExpandingTransformPreservesUnchangedText()
		{
			var entry = new PasteExpandingEntry { TextTransform = TextTransform.Uppercase, MaxLength = 2 };
			var source = new Entry { Text = "AA" };
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));

			await AttachAndRun<EntryHandler>(entry, handler =>
			{
				var field = handler.PlatformView;
				Assert.Equal("AA", field.Text);
				entry.Expand = true;
				var changes = new List<string>();
				entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);

				if (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26))
				{
					using var first = NSValue.FromRange(new NSRange(0, 1));
					using var second = NSValue.FromRange(new NSRange(1, 1));
					Assert.False(field.ShouldChangeCharactersInRanges(field, new[] { first, second }, "aBc"));
				}
				else
				{
					Assert.False(field.ShouldChangeCharacters(field, new NSRange(0, 2), "aBc"));
				}

				Assert.Equal("AA", field.Text);
				Assert.Equal("AA", entry.Text);
				Assert.Equal("AA", source.Text);
				Assert.Empty(changes);
			});
		}

		sealed class PasteExpandingEntry : Entry, ITextElement
		{
			public bool Expand { get; set; }

			string ITextElement.UpdateFormsText(string original, TextTransform transform) =>
				Expand && transform == TextTransform.Uppercase && original is "aB" or "AA" or "AAA"
					? "AAA"
					: UpdateFormsText(original, transform);
		}

		[Theory]
		[InlineData(false, "AB")]
		[InlineData(true, "A")]
		public async Task EditingChangedOnlyUpdatesTextIfStillAttached(bool disconnect, string expected)
		{
			var source = new Entry { Text = "A" };
			var entry = new Entry { TextTransform = TextTransform.Uppercase };
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));

			await AttachAndRun<CursorTrackingEntryHandler>(entry, handler =>
			{
				var textField = Assert.IsType<MauiTextField>(GetPlatformControl(handler));
				Assert.True(textField.BecomeFirstResponder());
				textField.SuppressTextPropertySet(true);
				try
				{
					textField.Text = "Ab";
					textField.SetTextRange(2, 0);
					entry.CursorPosition = 0;
				}
				finally
				{
					textField.SuppressTextPropertySet(false);
				}
				Assert.Equal(2, GetPlatformCursorPosition(handler));
				Assert.Equal(0, entry.CursorPosition);
				var cursorNotifications = 0;
				var changes = new List<string>();
				entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);
				entry.PropertyChanged += (_, args) =>
				{
					if (args.PropertyName == nameof(Entry.CursorPosition))
					{
						cursorNotifications++;
						if (disconnect)
							entry.Handler = null;
					}
				};

				textField.SendActionForControlEvents(UIControlEvent.EditingChanged);

				Assert.Equal(1, cursorNotifications);
				Assert.Equal(disconnect, entry.Handler is null);
				Assert.Equal(expected, entry.Text);
				Assert.Equal(expected, source.Text);
				if (disconnect)
					Assert.Empty(changes);
				else
					Assert.Equal(expected, Assert.Single(changes));
			});
		}

		sealed class CursorTrackingEntryHandler : EntryHandler
		{
			// Leave the staged native caret in place when resetting the managed cursor.
			public CursorTrackingEntryHandler() : base(new PropertyMapper<IEntry, IEntryHandler>(Mapper)
			{
				[nameof(IEntry.CursorPosition)] = static (_, _) => { },
			})
			{
			}
		}

		[Theory]
		[InlineData(TextTransform.Uppercase, TextTransform.None, "aB")]
		[InlineData(TextTransform.None, TextTransform.Uppercase, "AB")]
		public async Task NativeEditUsesInterfaceTextTransform(TextTransform concreteTransform, TextTransform interfaceTransform, string expected)
		{
			var entry = new InterfaceTransformEntry { TextTransform = concreteTransform };
			((ITextElement)entry).TextTransform = interfaceTransform;
			var source = new Entry();
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));

			await AttachAndRun<EntryHandler>(entry, handler =>
			{
				var changes = new List<string>();
				entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);

				SetPlatformText(handler, "aB");

				Assert.Equal(expected, GetPlatformControl(handler).Text);
				Assert.Equal(expected, entry.Text);
				Assert.Equal(expected, source.Text);
				Assert.Equal(expected, Assert.Single(changes));
			});
		}

		sealed class InterfaceTransformEntry : Entry, ITextElement
		{
			TextTransform ITextElement.TextTransform { get; set; }
		}

		[Fact]
		public async Task NonSecureNativeTextEditRaisesOneTransformedChange()
		{
			var entry = new Entry { TextTransform = TextTransform.Uppercase };

			await AttachAndRun<EntryHandler>(entry, handler =>
			{
				var textField = GetPlatformControl(handler);
				Assert.False(textField.SecureTextEntry);
				var changes = new List<string>();
				entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);

				SetPlatformText(handler, "d");

				Assert.Equal("D", textField.Text);
				Assert.Equal("D", entry.Text);
				Assert.Equal("D", Assert.Single(changes));
			});
		}

		[Fact]
		public async Task NativeTextEditRemapsWhenTextChangedReplacesText()
		{
			var entry = new Entry { TextTransform = TextTransform.Uppercase, MaxLength = 10 };
			var source = new Entry();
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), BindingMode.TwoWay, source: source));

			await AttachAndRun<EntryHandler>(entry, handler =>
			{
				entry.TextChanged += (_, args) =>
				{
					if (args.NewTextValue == "AB")
						entry.Text = "CD";
				};

				SetPlatformText(handler, "aB");

				Assert.Equal("CD", GetPlatformControl(handler).Text);
				Assert.Equal("CD", entry.Text);
				Assert.Equal("CD", source.Text);
			});
		}

		[Fact]
		public async Task NativeTextEditRemapsWhenTextChangedChangesTextTransform()
		{
			var entry = new Entry { TextTransform = TextTransform.Uppercase };

			await AttachAndRun<EntryHandler>(entry, handler =>
			{
				entry.TextChanged += (_, _) => entry.TextTransform = TextTransform.Lowercase;

				SetPlatformText(handler, "aB");

				Assert.Equal(TextTransform.Lowercase, entry.TextTransform);
				Assert.Equal("ab", GetPlatformControl(handler).Text);
			});
		}

		[Fact]
		public async Task NativeSecureTextEntryPreservesCasing()
		{
			var entry = new Entry { TextTransform = TextTransform.Uppercase };
			var bindingSource = new Entry();
			entry.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: bindingSource));

			await AttachAndRun<EntryHandler>(entry, handler =>
			{
				var textField = GetPlatformControl(handler);
				textField.SecureTextEntry = true;
				var changes = new List<string>();
				entry.TextChanged += (_, args) => changes.Add(args.NewTextValue);

				SetPlatformText(handler, "aB");

				Assert.Equal("aB", textField.Text);
				Assert.Equal("aB", entry.Text);
				Assert.Equal("aB", bindingSource.Text);
				Assert.Equal("aB", Assert.Single(changes));
			});
		}

		static int GetPlatformCursorPosition(EntryHandler entryHandler)
		{
			var textField = GetPlatformControl(entryHandler);

			if (textField != null && textField.SelectedTextRange != null)
				return (int)textField.GetOffsetFromPosition(textField.BeginningOfDocument, textField.SelectedTextRange.Start);

			return -1;
		}

		static int GetPlatformSelectionLength(EntryHandler entryHandler)
		{
			var textField = GetPlatformControl(entryHandler);

			if (textField != null && textField.SelectedTextRange != null)
				return (int)textField.GetOffsetFromPosition(textField.SelectedTextRange.Start, textField.SelectedTextRange.End);

			return -1;
		}

		Task<float> GetPlatformOpacity(EntryHandler entryHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformControl(entryHandler);
				return (float)nativeView.Alpha;
			});
		}

		Task<bool> GetPlatformIsVisible(EntryHandler entryHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformControl(entryHandler);
				return !nativeView.Hidden;
			});
		}

		[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
		[Category(TestCategory.Entry)]
		public class ScrollTests : ControlsHandlerTestBase
		{
			[Fact]
			public async Task ScrollSkipsAlert()
			{
				var entry = new Entry();

				EnsureHandlerCreated(builder =>
				{
					builder.ConfigureMauiHandlers(handler =>
					{
						handler.AddHandler<VerticalStackLayout, LayoutHandler>();
						handler.AddHandler<Entry, EntryHandler>();
					});
				});

				var layout = new VerticalStackLayout
			{
				entry
			};

				layout.WidthRequest = 300;
				layout.HeightRequest = 800;

				await InvokeOnMainThreadAsync(async () =>
				{
					var contentViewHandler = CreateHandler<LayoutHandler>(layout);
					await contentViewHandler.PlatformView.AttachAndRun(async () =>
					{
						var initialEntryBox = entry.GetBoundingBox();
						var layoutPlat = layout.ToPlatform();
						var win = layoutPlat.Window;
						if (win is UIWindow uIWindow)
						{
							var alert = UIAlertController.Create("Popup Alert", "This is a popup", UIAlertControllerStyle.Alert);

							alert.AddTextField((textfield) =>
							{
								textfield.Placeholder = "Placeholder Text";
							});

							await uIWindow.RootViewController.PresentViewControllerAsync(alert, true);

							var finalEntryBox = entry.GetBoundingBox();

							var taskCompletion = new TaskCompletionSource<bool>();

							uIWindow.RootViewController.DismissViewController(true, () => { taskCompletion.SetResult(true); });

							await taskCompletion.Task;

							Assert.True(initialEntryBox == finalEntryBox);
							Assert.False(KeyboardAutoManagerScroll.IsKeyboardAutoScrollHandling);
						}
					});
				});
			}

			[Fact]
			public async Task SoftInputParentDoesNotBlockScrollRectToVisible()
			{
				EnsureHandlerCreated(builder =>
				{
					builder.ConfigureMauiHandlers(handler =>
					{
						handler.AddHandler<VerticalStackLayout, LayoutHandler>();
						handler.AddHandler<ScrollView, ScrollViewHandler>();
						handler.AddHandler<Entry, EntryHandler>();
					});
				});

				var entry = new Entry();
				var scrollView = new ScrollView
				{
					HeightRequest = 300,
					Content = new VerticalStackLayout { entry, new VerticalStackLayout { HeightRequest = 2000 } }
				};
				var layout = new VerticalStackLayout { scrollView };
				layout.WidthRequest = 300;
				layout.HeightRequest = 400;
				layout.SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None, SafeAreaRegions.None, SafeAreaRegions.None, SafeAreaRegions.SoftInput);

				await InvokeOnMainThreadAsync(async () =>
				{
					var layoutHandler = CreateHandler<LayoutHandler>(layout);
					await layoutHandler.PlatformView.AttachAndRun(() =>
					{
						var textField = (UITextField)entry.Handler.PlatformView;
						var platformScrollView = (UIScrollView)scrollView.Handler.PlatformView;
						Assert.True(MauiView.IsSoftInputHandledByParent(textField), "The Entry should be inside a SoftInput parent");

						KeyboardAutoManagerScroll.Connect();
						try
						{
							Assert.True(textField.BecomeFirstResponder(), "The Entry should become first responder");

							var offsetBefore = platformScrollView.ContentOffset.Y;
							platformScrollView.ScrollRectToVisible(new CGRect(0, platformScrollView.ContentSize.Height - 10, 10, 10), false);

							Assert.True(platformScrollView.ContentOffset.Y > offsetBefore, $"ScrollRectToVisible should scroll while editing (offset stayed {offsetBefore})");
							Assert.False(KeyboardAutoManagerScroll.IsKeyboardAutoScrollHandling);
						}
						finally
						{
							textField.ResignFirstResponder();
							KeyboardAutoManagerScroll.IsKeyboardAutoScrollHandling = false;
						}
					});
				});
			}
		}

		[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
		[Category(TestCategory.Entry)]
		public class NextKeyboardTests : ControlsHandlerTestBase
		{
			void SetupNextBuilder()
			{
				EnsureHandlerCreated(builder =>
				{
					builder.ConfigureMauiHandlers(handlers =>
					{
#pragma warning disable CS0618 // Type or member is obsolete
						handlers.AddHandler<ListView, ListViewRenderer>();
						handlers.AddHandler<TableView, TableViewRenderer>();
#pragma warning restore CS0618 // Type or member is obsolete
						handlers.AddHandler<VerticalStackLayout, LayoutHandler>();
						handlers.AddHandler<Entry, EntryHandler>();
#pragma warning disable CS0618 // Type or member is obsolete
						handlers.AddHandler<EntryCell, EntryCellRenderer>();
#pragma warning restore CS0618 // Type or member is obsolete
					});
				});
			}

			[Fact]
			public async Task NextListView()
			{
				SetupNextBuilder();

				var entry1 = new Entry
				{
					Text = "Entry 1",
					ReturnType = ReturnType.Next
				};

#pragma warning disable CS0618 // Type or member is obsolete
				var listView = new ListView()
				{
					ItemTemplate = new DataTemplate(() =>
					{
						var cell = new EntryCell();
						cell.SetBinding(EntryCell.TextProperty, ".");
#pragma warning restore CS0618 // Type or member is obsolete
						return cell;
					}),
					ItemsSource = Enumerable.Range(0, 10).Select(i => $"EntryCell {i}").ToList()
				};

				var layout = new VerticalStackLayout()
				{
					entry1,
					listView,
				};

				layout.HeightRequest = 1000;
				layout.WidthRequest = 300;

				await InvokeOnMainThreadAsync(async () =>
				{
					var contentViewHandler = CreateHandler<LayoutHandler>(layout);
					await contentViewHandler.PlatformView.AttachAndRun(() =>
					{
						KeyboardAutoManager.GoToNextResponderOrResign(entry1.ToPlatform(), customSuperView: entry1.ToPlatform().Superview);
						var firstResponder = layout.ToPlatform().FindFirstResponder();
						var field = firstResponder as UITextField;
						Assert.NotNull(field);
						Assert.True(field.Text == "EntryCell 0");
					});
				});
			}

			[Fact]
			public async Task NextTableView()
			{
				SetupNextBuilder();

				var entry1 = new Entry
				{
					Text = "Entry 1",
					ReturnType = ReturnType.Next
				};

#pragma warning disable CS0618 // Type or member is obsolete
				var tableView = new TableView()
				{
					Root = new TableRoot("Table Title") {
						new TableSection ("Section 1 Title") {
							new EntryCell {
								Text = "EntryCell1",
							},
							new EntryCell {
								Text = "EntryCell2",
							},
							new EntryCell {
								Text = "EntryCell3",
							}
						},
					}
				};
#pragma warning restore CS0618 // Type or member is obsolete

				var layout = new VerticalStackLayout()
				{
					entry1,
					tableView,
				};

				layout.HeightRequest = 1000;
				layout.WidthRequest = 300;

				await InvokeOnMainThreadAsync(async () =>
				{
					var contentViewHandler = CreateHandler<LayoutHandler>(layout);
					await contentViewHandler.PlatformView.AttachAndRun(() =>
					{
						KeyboardAutoManager.GoToNextResponderOrResign(entry1.ToPlatform(), customSuperView: entry1.ToPlatform().Superview);
						var firstResponder = layout.ToPlatform().FindFirstResponder();
						var field = firstResponder as UITextField;
						Assert.NotNull(field);
						Assert.True(field.Text == "EntryCell1");
					});
				});
			}
		}

		[Category(TestCategory.Entry)]
		[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
		// This base class exercises TabbedRenderer (via ControlsPageTypesTestCases.Setup) on
		// iOS/MacCatalyst for the TabbedPage/TabbedPageWithNavigationPage cases; the
		// EntryTestsWithWindow_TabbedViewHandler subclass overrides registration to exercise
		// TabbedViewHandler instead, so those cases run against both variants.
		[Trait(RendererHandlerVariant.TabbedViewVariantTraitName, RendererHandlerVariant.TabbedRenderer)] // See RendererHandlerVariant.cs
		public partial class EntryTestsWithWindow : ControlsHandlerTestBase
		{
			[Theory]
			[ClassData(typeof(ControlsPageTypesTestCases))]
			public Task NextMovesToNextEntry(ControlsPageTypesTestCase page) =>
				NextMovesToNextEntryCore(page, includeNavigationViewHandler: true);

			// Also verify NavigationPage doesn't break entry focus advancement when using the
			// legacy NavigationRenderer, not just the NavigationViewHandler above.
			// See RendererHandlerVariant.cs.
			[Fact]
			public Task NextMovesToNextEntry_NavigationPageRenderer() =>
				NextMovesToNextEntryCore(ControlsPageTypesTestCase.NavigationPage, includeNavigationViewHandler: false);

			async Task NextMovesToNextEntryCore(ControlsPageTypesTestCase page, bool includeNavigationViewHandler)
			{
				bool isFocused = false;
				EnsureHandlerCreated(builder =>
				{
					RegisterPageTypeHandlers(builder, includeNavigationViewHandler);
					builder.ConfigureMauiHandlers(handlers =>
					{
						handlers.AddHandler(typeof(Entry), typeof(EntryHandler));
					});
				});

				var entry1 = new Entry
				{
					Text = "Entry 1",
					ReturnType = ReturnType.Next
				};

				var entry2 = new Entry
				{
					Text = "Entry 2",
					ReturnType = ReturnType.Next
				};

				ContentPage contentPage = new ContentPage()
				{
					Content = new VerticalStackLayout()
					{
						entry1,
						entry2
					}
				};

				Page rootPage = ControlsPageTypesTestCases.CreatePageType(page, contentPage);

				await CreateHandlerAndAddToWindow(rootPage, async () =>
				{
					KeyboardAutoManager.GoToNextResponderOrResign(entry1.ToPlatform());
					await AssertEventually(() => entry2.IsFocused);
					isFocused = entry2.IsFocused;
				});

				Assert.True(isFocused, $"{page} failed to focus the second entry DANG");
			}

			// The base class exercises TabbedRenderer on iOS/MacCatalyst;
			// EntryTestsWithWindow_TabbedViewHandler overrides this to exercise TabbedViewHandler
			// instead.
			protected virtual void RegisterPageTypeHandlers(MauiAppBuilder builder, bool includeNavigationViewHandler) =>
				ControlsPageTypesTestCases.Setup(builder, includeNavigationViewHandler);
		}

		[Category(TestCategory.Entry)]
		[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
		[Trait(RendererHandlerVariant.TabbedViewVariantTraitName, RendererHandlerVariant.TabbedViewHandler)] // See RendererHandlerVariant.cs
		public class EntryTestsWithWindow_TabbedViewHandler : EntryTestsWithWindow
		{
			protected override void RegisterPageTypeHandlers(MauiAppBuilder builder, bool includeNavigationViewHandler) =>
				ControlsPageTypesTestCases.Setup(builder, includeNavigationViewHandler, useTabbedViewHandler: true);
		}

		[Category(TestCategory.Entry)]
		public class PlaceholderTests : ControlsHandlerTestBase
		{
			[Fact]
			public async Task PlaceholderFontFamily()
			{
				EnsureHandlerCreated(builder =>
				{
					builder.ConfigureMauiHandlers(handlers =>
					{
						handlers.AddHandler(typeof(Entry), typeof(EntryHandler));
					});
				});

				var expectedFontFamily = "Times New Roman";

				var entry = new Entry
				{
					FontFamily = expectedFontFamily,
					Placeholder = "This is a placeholder"
				};

				ContentPage contentPage = new ContentPage()
				{
					Content = new VerticalStackLayout()
					{
						entry
					}
				};

				await CreateHandlerAndAddToWindow(contentPage, async () =>
				{
					await AssertEventually(() => entry.IsVisible);
					var handler = CreateHandler<EntryHandler>(entry);
					var platformControl = GetPlatformControl(handler);

					var placeholderLabel = handler.PlatformView.Subviews.OfType<UIKit.UILabel>().FirstOrDefault();

					Assert.Equal(expectedFontFamily, placeholderLabel?.Font?.FamilyName);
				});
			}
		}

		//src/Compatibility/Core/tests/iOS/FlowDirectionTests.cs
		[Theory]
		[InlineData(true, FlowDirection.LeftToRight, UITextAlignment.Left)]
		[InlineData(true, FlowDirection.RightToLeft, UITextAlignment.Right)]
		[InlineData(false, FlowDirection.LeftToRight, UITextAlignment.Left)]
		[Description("The Entry's text alignment should match the expected alignment when FlowDirection is applied explicitly or implicitly")]
		public async Task EntryAlignmentMatchesFlowDirection(bool isExplicit, FlowDirection flowDirection, UITextAlignment expectedAlignment)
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
		public async Task IsPasswordTogglePreservesText()
		{
			// https://github.com/dotnet/maui/issues/30085
			var entry = new Entry
			{
				Text = "secret123",
				IsPassword = false,
			};

			SetupBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<EntryHandler>(entry);
				var platformControl = GetPlatformControl(handler);

				// Simulate the field being focused (first responder)
				platformControl.BecomeFirstResponder();

				// Toggle IsPassword on — iOS internally clears SecureTextEntry text
				entry.IsPassword = true;
				handler.UpdateValue(nameof(IEntry.IsPassword));

				var platformText = platformControl.Text;
				Assert.Equal("secret123", platformText);
				Assert.Equal("secret123", entry.Text);

				// Toggle IsPassword off and back on again
				entry.IsPassword = false;
				handler.UpdateValue(nameof(IEntry.IsPassword));

				entry.IsPassword = true;
				handler.UpdateValue(nameof(IEntry.IsPassword));

				platformText = platformControl.Text;
				Assert.Equal("secret123", platformText);
				Assert.Equal("secret123", entry.Text);

				platformControl.ResignFirstResponder();
			});
		}
	}
}