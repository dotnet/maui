using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using ObjCRuntime;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SearchBarHandlerTests
	{
		// Regression tests for https://github.com/dotnet/maui/issues/30779
		// SearchBar.CursorPosition and SelectionLength were not updated when the user typed

		[Fact(DisplayName = "CursorPosition Updates When SearchBar Gains Focus (Issue 30779)")]
		public async Task CursorPositionUpdatesWhenSearchBarGainsFocus()
		{
			// The actual issue #30779 scenario: user taps SearchBar to focus it,
			// which causes UIKit to position cursor at end of existing text.
			// DidChangeSelection fires → CursorPosition should update to text.Length.
			// Before the fix (no DidChangeSelection handler), CursorPosition stayed at 0.
			var searchBar = new SearchBarStub { Text = "Hello" };

			await AttachAndRun(searchBar, (handler) =>
			{
				var control = handler.QueryEditor;
				// Simulate user tapping the SearchBar to focus it
				control.BecomeFirstResponder();

				// On iOS, BecomeFirstResponder auto-positions cursor at end and fires DidChangeSelection.
				// On Mac Catalyst, the focus model differs and DidChangeSelection may not fire automatically.
				// Explicitly set cursor to end of text to simulate user tap behavior on all platforms.
				var endPos = control.GetPosition(control.BeginningOfDocument, 5);
				control.SelectedTextRange = control.GetTextRange(endPos, endPos);

				// OnSelectionChanged should update CursorPosition via DidChangeSelection
				Assert.Equal(5, searchBar.CursorPosition);
			});

			// Cursor should be at position 5 (end of "Hello") after focus
			Assert.Equal(5, searchBar.CursorPosition);
		}

		[Fact(DisplayName = "CursorPosition Does Not Change When Text Set Programmatically Without Focus (Issue 30779)")]
		public async Task CursorPositionDoesNotChangeWhenTextSetProgrammaticallyWithoutFocus()
		{
			// Verifies the CORRECT behavior: programmatic UISearchBar.Text change on an
			// unfocused SearchBar must NOT update CursorPosition. The user may have
			// intentionally positioned the cursor somewhere; a background data-binding
			// update should not silently reset it.
			var searchBar = new SearchBarStub();
			// CursorPosition default is 0; it must remain 0 after programmatic text set

			await AttachAndRun(searchBar, (handler) =>
			{
				// Set text programmatically — SearchBar is NOT focused (not first responder)
				GetNativeSearchBar(handler).Text = "Hello";

				// Cursor position must stay at 0; it should NOT jump to 5
				Assert.Equal(0, searchBar.CursorPosition);
			});

			Assert.Equal(0, searchBar.CursorPosition);
		}

		[Fact(DisplayName = "SelectionLength Updates When Text Is Selected Natively (Issue 30779)")]
		public async Task SelectionLengthUpdatesWhenTextIsSelectedNatively()
		{
			var searchBar = new SearchBarStub { Text = "Hello World" };
			int virtualSelectionLength = -1;
			int virtualCursorPosition = -1;

			await AttachAndRun(searchBar, (handler) =>
			{
				var control = handler.QueryEditor;
				// Must be focused: OnSelectionChanged only updates cursor/selection when IsFirstResponder.
				control.BecomeFirstResponder();

				// Select the word "Hello" (chars 0–5)
				var startPosition = control.GetPosition(control.BeginningOfDocument, 0);
				var endPosition = control.GetPosition(control.BeginningOfDocument, 5);
				// SelectedTextRange assignment fires DidChangeSelection synchronously
				control.SelectedTextRange = control.GetTextRange(startPosition, endPosition);

				virtualSelectionLength = searchBar.SelectionLength;
				virtualCursorPosition = searchBar.CursorPosition;
			});

			// Selection of 5 characters starting at position 0 should be reflected in the VirtualView
			Assert.Equal(0, virtualCursorPosition);
			Assert.Equal(5, virtualSelectionLength);
		}

		[Fact(DisplayName = "CursorPosition Updates When Cursor Is Repositioned Without Text Change (Issue 30779)")]
		public async Task CursorPositionUpdatesWhenRepositionedWithoutTextChange()
		{
			// Verifies: manually re-positioning the cursor updates CursorPosition (the gap fixed for iOS)
			var searchBar = new SearchBarStub { Text = "Hello World" };
			int cursorAfterReposition = -1;

			await AttachAndRun(searchBar, (handler) =>
			{
				var control = handler.QueryEditor;
				// Must be focused: OnSelectionChanged only updates cursor when IsFirstResponder.
				control.BecomeFirstResponder();

				// Move cursor to position 5 (between "Hello" and " World"), no text change
				var pos = control.GetPosition(control.BeginningOfDocument, 5);
				// SelectedTextRange assignment fires DidChangeSelection synchronously
				control.SelectedTextRange = control.GetTextRange(pos, pos);

				cursorAfterReposition = searchBar.CursorPosition;
			});

			// Cursor should be at position 5 (no text was typed, just repositioned)
			Assert.Equal(5, cursorAfterReposition);
		}

		[Fact(DisplayName = "SelectionLength And CursorPosition Both Update On Text Selection (Issue 30779)")]
		public async Task SelectionLengthAndCursorPositionBothUpdateOnSelection()
		{
			// Verifies: selection length gets the correct selected value (the gap fixed for iOS)
			var searchBar = new SearchBarStub { Text = "Hello World" };
			int cursorAfterSelect = -1;
			int selectionAfterSelect = -1;

			await AttachAndRun(searchBar, (handler) =>
			{
				var control = handler.QueryEditor;
				// Must be focused: OnSelectionChanged only updates cursor/selection when IsFirstResponder.
				control.BecomeFirstResponder();

				// Select " World" (6 chars starting at position 5)
				var start = control.GetPosition(control.BeginningOfDocument, 5);
				var end = control.GetPosition(control.BeginningOfDocument, 11);
				// SelectedTextRange assignment fires DidChangeSelection synchronously
				control.SelectedTextRange = control.GetTextRange(start, end);

				cursorAfterSelect = searchBar.CursorPosition;
				selectionAfterSelect = searchBar.SelectionLength;
			});

			Assert.Equal(5, cursorAfterSelect);
			Assert.Equal(6, selectionAfterSelect);
		}


		[Theory(DisplayName = "Gradient Background Initializes Correctly")]
		[InlineData(0xFFFF0000, 0xFFFE2500)]
		[InlineData(0xFF00FF00, 0xFF04F800)]
		[InlineData(0xFF0000FF, 0xFF0432FE)]
		public async Task GradientBackgroundInitializesCorrectly(uint colorToSet, uint expectedColor)
		{
			var color = Color.FromUint(colorToSet);
			var expected = Color.FromUint(expectedColor);

			var brush = new LinearGradientPaintStub(Colors.Black, color);

			var searchBar = new SearchBarStub
			{
				Background = brush,
				Height = 71,
				Width = 256,
				Text = "Background"
			};

			await ValidateHasColor(searchBar, expected, tolerance: .05);
		}

		[Fact(DisplayName = "ReturnType Initializes Correctly")]
		public async Task ReturnTypeInitializesCorrectly()
		{
			var xplatReturnType = ReturnType.Next;
			var entry = new SearchBarStub()
			{
				Text = "Test",
				ReturnType = xplatReturnType
			};

			UIReturnKeyType expectedValue = UIReturnKeyType.Next;

			var values = await GetValueAsync(entry, (handler) =>
			{
				return new
				{
					ViewValue = entry.ReturnType,
					PlatformViewValue = GetNativeReturnType(handler)
				};
			});

			Assert.Equal(xplatReturnType, values.ViewValue);
			Assert.Equal(expectedValue, values.PlatformViewValue);
		}

		[Fact(DisplayName = "MauiSearchBar disables InsetsLayoutMarginsFromSafeArea to prevent double safe-area inset (#34551)")]
		public async Task MauiSearchBarInsetsLayoutMarginsFromSafeAreaIsFalse()
		{
			var searchBar = new SearchBarStub();

			await InvokeOnMainThreadAsync(() =>
			{
				var platformView = CreateHandler(searchBar).PlatformView;
				var mauiSearchBar = Assert.IsType<MauiSearchBar>(platformView);
				Assert.False(mauiSearchBar.InsetsLayoutMarginsFromSafeArea);
			});
		}

		[Fact]
		public async Task ShouldShowCancelButtonToggles()
		{
			var searchBarStub = new SearchBarStub();

			await AttachAndRun(searchBarStub, handler =>
			{
				var searchBar = handler.PlatformView;
				Assert.True(handler.QueryEditor.BecomeFirstResponder());

				Assert.False(searchBar.ShowsCancelButton);

				searchBarStub.Text = "additional text";
				searchBarStub.Handler.UpdateValue(nameof(ISearchBar.Text));
				Assert.True(searchBar.ShowsCancelButton);

				searchBarStub.Text = "";
				searchBarStub.Handler.UpdateValue(nameof(ISearchBar.Text));
				Assert.False(searchBar.ShowsCancelButton);
			});
		}

		[Theory]
		[InlineData(ClearButtonVisibility.WhileEditing)]
		[InlineData(ClearButtonVisibility.Never)]
		public async Task ClearButtonVisibilityUpdatesAtRuntime(ClearButtonVisibility visibility)
		{
			var searchBar = new SearchBarVisibilityStub { Text = "search", ClearButtonVisibility = visibility };

			await AttachAndRun(searchBar, handler =>
			{
				Assert.True(handler.QueryEditor.BecomeFirstResponder());
				Assert.Equal(visibility == ClearButtonVisibility.WhileEditing, handler.PlatformView.ShowsCancelButton);

				searchBar.ClearButtonVisibility = visibility == ClearButtonVisibility.Never
					? ClearButtonVisibility.WhileEditing : ClearButtonVisibility.Never;
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
				Assert.Equal(visibility == ClearButtonVisibility.Never, handler.PlatformView.ShowsCancelButton);

				searchBar.ClearButtonVisibility = visibility;
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
				Assert.Equal(visibility == ClearButtonVisibility.WhileEditing, handler.PlatformView.ShowsCancelButton);
				Assert.Equal("search", handler.PlatformView.Text);

				Assert.True(handler.QueryEditor.ResignFirstResponder());
				Assert.False(handler.PlatformView.ShowsCancelButton);
#if MACCATALYST
				Assert.True(Assert.IsAssignableFrom<UIButton>(handler.PlatformView.GetClearButton()).Hidden);
#endif
				Assert.True(handler.QueryEditor.BecomeFirstResponder());
				Assert.Equal(visibility == ClearButtonVisibility.WhileEditing, handler.PlatformView.ShowsCancelButton);

				searchBar.Text = null;
				handler.UpdateValue(nameof(ISearchBar.Text));
				Assert.False(handler.PlatformView.ShowsCancelButton);
			});
		}

		[Fact]
		public async Task ClearButtonModeFollowsVisibilityChanges()
		{
			var searchBar = new SearchBarVisibilityStub { Text = "search" };

			await AttachAndRun(searchBar, handler =>
			{
				var editor = Assert.IsAssignableFrom<UITextField>(handler.QueryEditor);
				Assert.True(editor.BecomeFirstResponder());
				editor.ClearButtonMode = UITextFieldViewMode.Always;

				searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
				Assert.False(handler.PlatformView.ShowsCancelButton);
				Assert.Equal(UITextFieldViewMode.Never, editor.ClearButtonMode);
#if MACCATALYST
				Assert.True(Assert.IsAssignableFrom<UIButton>(handler.PlatformView.GetClearButton()).Hidden);
#endif

				searchBar.Text = "changed";
				handler.UpdateValue(nameof(ISearchBar.Text));
				Assert.Equal(UITextFieldViewMode.Never, editor.ClearButtonMode);

				searchBar.ClearButtonVisibility = ClearButtonVisibility.WhileEditing;
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
				Assert.True(handler.PlatformView.ShowsCancelButton);
				Assert.Equal(UITextFieldViewMode.WhileEditing, editor.ClearButtonMode);
#if MACCATALYST
				Assert.False(Assert.IsAssignableFrom<UIButton>(handler.PlatformView.GetClearButton()).Hidden);
#endif

				searchBar.Text = string.Empty;
				handler.UpdateValue(nameof(ISearchBar.Text));
				Assert.False(handler.PlatformView.ShowsCancelButton);
#if MACCATALYST
				Assert.True(Assert.IsAssignableFrom<UIButton>(handler.PlatformView.GetClearButton()).Hidden);
#endif
			});
		}

		[Fact]
		public async Task ClearButtonIsHiddenWhenInitializedWithoutCancelButton()
		{
			var searchBar = new SearchBarVisibilityStub { Text = "search", ClearButtonVisibility = ClearButtonVisibility.Never };

			await AttachAndRun(searchBar, handler =>
			{
				Assert.False(handler.PlatformView.ShowsCancelButton);
				Assert.Equal(UITextFieldViewMode.Never, handler.QueryEditor.ClearButtonMode);
#if MACCATALYST
				Assert.True(Assert.IsAssignableFrom<UIButton>(handler.PlatformView.GetClearButton()).Hidden);
#endif
			});
		}

		[Theory]
		[InlineData(ClearButtonVisibility.WhileEditing, true, UITextFieldViewMode.WhileEditing)]
		[InlineData(ClearButtonVisibility.Never, false, UITextFieldViewMode.Never)]
		public async Task ReusedHandlerTracksTheCurrentSearchBarVisibility(
			ClearButtonVisibility visibility, bool showsCancelButton, UITextFieldViewMode clearButtonMode)
		{
			var original = new SearchBarVisibilityStub { Text = "original" };
			var replacement = new SearchBarVisibilityStub { Text = "replacement", ClearButtonVisibility = visibility };

			await AttachAndRun(original, handler =>
			{
				var editor = Assert.IsAssignableFrom<UITextField>(handler.QueryEditor);
				Assert.True(editor.BecomeFirstResponder());
				Assert.True(original.IsFocused);
				handler.SetVirtualView(replacement);
				Assert.True(editor.IsFirstResponder);
				Assert.True(replacement.IsFocused);
				Assert.Equal(showsCancelButton, handler.PlatformView.ShowsCancelButton);
				Assert.Equal(clearButtonMode, editor.ClearButtonMode);
#if MACCATALYST
				Assert.Equal(!showsCancelButton, Assert.IsAssignableFrom<UIButton>(handler.PlatformView.GetClearButton()).Hidden);
#endif

				editor.Text = "typed";
				editor.SendActionForControlEvents(UIControlEvent.EditingChanged);
				Assert.Equal("typed", replacement.Text);
				Assert.Equal("original", original.Text);
				Assert.Equal(showsCancelButton, handler.PlatformView.ShowsCancelButton);
				Assert.Equal(clearButtonMode, editor.ClearButtonMode);

				replacement.ClearButtonVisibility = ClearButtonVisibility.WhileEditing;
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
				Assert.True(handler.PlatformView.ShowsCancelButton);

				Assert.True(editor.ResignFirstResponder());
				Assert.False(replacement.IsFocused);
				Assert.False(handler.PlatformView.ShowsCancelButton);
				Assert.True(original.IsFocused);

				handler.SetVirtualView(original);

				Assert.False(editor.IsFirstResponder);
				Assert.False(original.IsFocused);
				Assert.False(handler.PlatformView.ShowsCancelButton);
#if MACCATALYST
				Assert.False(handler.PlatformView.GetClearButton() is { Hidden: false });
#endif
			});
		}

		[Fact]
		public Task InitialHandlerSynchronizesFocusForFactorySearchBar() =>
			InvokeOnMainThreadAsync(async () =>
			{
				using var platformView = new MauiSearchBar { Text = "search" };
				var searchBar = new SearchBarVisibilityStub { Text = platformView.Text };
				var handler = new SearchBarHandler();

				await platformView.AttachAndRun(() =>
				{
					var editor = Assert.IsAssignableFrom<UITextField>(platformView.GetSearchTextField());
					Assert.True(editor.BecomeFirstResponder());
					Assert.False(searchBar.IsFocused);

					var previousFactory = SearchBarHandler.PlatformViewFactory;
					try
					{
						SearchBarHandler.PlatformViewFactory = _ => platformView;
						InitializeViewHandler(searchBar, handler);
					}
					finally
					{
						SearchBarHandler.PlatformViewFactory = previousFactory;
					}

					try
					{
						Assert.True(editor.IsFirstResponder);
						Assert.True(searchBar.IsFocused);
						Assert.True(platformView.ShowsCancelButton);
						Assert.Equal(UITextFieldViewMode.WhileEditing, editor.ClearButtonMode);
#if MACCATALYST
						Assert.False(Assert.IsAssignableFrom<UIButton>(platformView.GetClearButton()).Hidden);
#endif
					}
					finally
					{
						((IElementHandler)handler).DisconnectHandler();
					}
				});
			});

		[Fact]
		public Task TextMapperPrependCannotOverwriteReplacementQuery() =>
			InvokeOnMainThreadAsync(() =>
			{
				var original = new SearchBarVisibilityStub { Text = "original" };
				var replacement = new SearchBarVisibilityStub { Text = "replacement" };
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
				bool replaceOnTextMapping = false;
				mapper.PrependToMapping(nameof(ISearchBar.Text), (handler, searchBar) =>
				{
					if (replaceOnTextMapping && ReferenceEquals(searchBar, original))
						handler.SetVirtualView(replacement);
				});
				var handler = new SearchBarHandler(mapper);
				InitializeViewHandler(original, handler);
				try
				{
					var platformView = handler.PlatformView;
					replaceOnTextMapping = true;
					handler.UpdateValue(nameof(ISearchBar.Text));

					Assert.Same(replacement, handler.VirtualView);
					Assert.Same(platformView, handler.PlatformView);
					Assert.Equal("replacement", replacement.Text);
					Assert.Equal("replacement", platformView.Text);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task VisibilityMapperCanDisconnectDuringTextNotification() =>
			InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new SearchBarVisibilityStub { Text = "original" };
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
				bool disconnect = false;
				mapper.PrependToMapping(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility), (handler, _) =>
				{
					if (!disconnect)
						return;

					disconnect = false;
					handler.DisconnectHandler();
				});
				IViewHandler handler = new SearchBarHandler(mapper);
				InitializeViewHandler(searchBar, handler);

				disconnect = true;
				searchBar.Text = "new query";

				Assert.Null(handler.PlatformView);
				Assert.Null(handler.VirtualView);
			});

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public Task NativeTextNotificationDoesNotOverwriteNewerQuery(bool reattachDuringNotification) =>
			InvokeOnMainThreadAsync(() =>
			{
				var original = new SearchBarVisibilityStub { Text = "original" };
				var replacement = new SearchBarVisibilityStub { Text = "replacement" };
				var handler = new SearchBarHandler();
				using var platformView = new MauiSearchBar();
				bool replaceOnTextSet = false;
				platformView.TextSetOrChanged += SupersedeText;
				try
				{
					var previousFactory = SearchBarHandler.PlatformViewFactory;
					try
					{
						SearchBarHandler.PlatformViewFactory = _ => platformView;
						InitializeViewHandler(original, handler);
					}
					finally
					{
						SearchBarHandler.PlatformViewFactory = previousFactory;
					}

					if (!reattachDuringNotification)
						handler.SetVirtualView(replacement);

					replaceOnTextSet = true;
					platformView.Text = "outgoing";

					Assert.Same(replacement, handler.VirtualView);
					var expected = reattachDuringNotification ? "replacement" : "latest";
					Assert.Equal(expected, replacement.Text);
					Assert.Equal(expected, platformView.Text);

					platformView.Text = "new query";
					Assert.Equal("new query", replacement.Text);
				}
				finally
				{
					platformView.TextSetOrChanged -= SupersedeText;
					((IElementHandler)handler).DisconnectHandler();
				}

				void SupersedeText(object sender, UISearchBarTextChangedEventArgs args)
				{
					if (!replaceOnTextSet)
						return;

					replaceOnTextSet = false;
					if (reattachDuringNotification)
						handler.SetVirtualView(replacement);
					else
						platformView.Text = "latest";
				}
			});

		[Fact]
		public Task NativeTextNotificationDoesNotOverwriteReplacementWithSameNativeText() =>
			InvokeOnMainThreadAsync(() =>
			{
				var original = new Controls.SearchBar { Text = "original" };
				var replacement = new Controls.SearchBar { Text = "typed", TextTransform = TextTransform.Uppercase };
				var handler = new SearchBarHandler();
				using var platformView = new MauiSearchBar();
				int notificationCount = 0;
				platformView.TextSetOrChanged += ReplaceOnTyped;
				try
				{
					var previousFactory = SearchBarHandler.PlatformViewFactory;
					try
					{
						SearchBarHandler.PlatformViewFactory = _ => platformView;
						InitializeViewHandler(original, handler);
					}
					finally
					{
						SearchBarHandler.PlatformViewFactory = previousFactory;
					}

					notificationCount = 0;
					platformView.Text = "TYPED";

					// The replacement must not advance the native text version.
					Assert.Equal(1, notificationCount);
					Assert.Same(replacement, handler.VirtualView);
					Assert.Same(platformView, handler.PlatformView);
					Assert.Equal("TYPED", platformView.Text);
					Assert.Equal("typed", replacement.Text);
				}
				finally
				{
					platformView.TextSetOrChanged -= ReplaceOnTyped;
					((IElementHandler)handler).DisconnectHandler();
				}

				void ReplaceOnTyped(object sender, UISearchBarTextChangedEventArgs args)
				{
					notificationCount++;
					if (ReferenceEquals(handler.VirtualView, original) && args.SearchText == "TYPED")
						handler.SetVirtualView(replacement);
				}
			});

		[Fact]
		public Task EarlierEditorSubscriberCannotDeliverEditToReplacement() =>
			InvokeOnMainThreadAsync(() =>
			{
				var original = new Controls.SearchBar { Text = "original" };
				var replacement = new Controls.SearchBar { Text = "typed", TextTransform = TextTransform.Uppercase };
				var handler = new SearchBarHandler();
				using var platformView = new MauiSearchBar();
				var editor = Assert.IsAssignableFrom<UITextField>(platformView.GetSearchTextField());
				editor.EditingChanged += ReplaceOnEdit;
				try
				{
					var previousFactory = SearchBarHandler.PlatformViewFactory;
					try
					{
						SearchBarHandler.PlatformViewFactory = _ => platformView;
						InitializeViewHandler(original, handler);
					}
					finally
					{
						SearchBarHandler.PlatformViewFactory = previousFactory;
					}

					Assert.Same(editor, handler.QueryEditor);
					editor.Text = "TYPED";
					editor.SendActionForControlEvents(UIControlEvent.EditingChanged);

					Assert.Same(replacement, handler.VirtualView);
					Assert.Equal("original", original.Text);
					Assert.Equal("TYPED", editor.Text);
					Assert.Equal("typed", replacement.Text);

					editor.Text = "NEXT";
					editor.SendActionForControlEvents(UIControlEvent.EditingChanged);
					Assert.Equal("NEXT", replacement.Text);
				}
				finally
				{
					editor.EditingChanged -= ReplaceOnEdit;
					((IElementHandler)handler).DisconnectHandler();
				}

				void ReplaceOnEdit(object sender, EventArgs args)
				{
					if (ReferenceEquals(handler.VirtualView, original))
						handler.SetVirtualView(replacement);
				}
			});

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public Task EarlierNativeActionSubscriberCannotDeliverToReplacement(bool cancel) =>
			InvokeOnMainThreadAsync(async () =>
			{
				int nativeActions = 0;
				int originalSearches = 0;
				int replacementSearches = 0;
				var original = new Controls.SearchBar
				{
					Text = "original",
					SearchCommand = new Controls.Command(() => originalSearches++),
				};
				var replacement = new Controls.SearchBar
				{
					Text = "replacement",
					SearchCommand = new Controls.Command(() => replacementSearches++),
				};
				var handler = new SearchBarHandler();
				using var platformView = new MauiSearchBar();
				var selector = new Selector(cancel ? "searchBarCancelButtonClicked:" : "searchBarSearchButtonClicked:");
				if (cancel)
					platformView.CancelButtonClicked += ReplaceOnFirstAction;
				else
					platformView.SearchButtonClicked += ReplaceOnFirstAction;
				try
				{
					var previousFactory = SearchBarHandler.PlatformViewFactory;
					try
					{
						SearchBarHandler.PlatformViewFactory = _ => platformView;
						InitializeViewHandler(original, handler);
					}
					finally
					{
						SearchBarHandler.PlatformViewFactory = previousFactory;
					}

					InvokeAction();
					await AssertEventually(() => nativeActions == 1);

					Assert.Same(replacement, handler.VirtualView);
					Assert.Equal("original", original.Text);
					Assert.Equal(0, originalSearches);
					Assert.Equal("replacement", replacement.Text);
					Assert.Equal(0, replacementSearches);

					InvokeAction();
					await AssertEventually(() => nativeActions == 2);

					Assert.Equal(cancel ? string.Empty : "replacement", replacement.Text);
					Assert.Equal(cancel ? 0 : 1, replacementSearches);
				}
				finally
				{
					if (cancel)
						platformView.CancelButtonClicked -= ReplaceOnFirstAction;
					else
						platformView.SearchButtonClicked -= ReplaceOnFirstAction;
					((IElementHandler)handler).DisconnectHandler();
				}

				void ReplaceOnFirstAction(object sender, EventArgs args)
				{
					if (++nativeActions == 1)
						handler.SetVirtualView(replacement);
				}

				void InvokeAction()
				{
					var nativeDelegate = Assert.IsAssignableFrom<NSObject>(platformView.WeakDelegate);
					Assert.True(nativeDelegate.RespondsToSelector(selector));
					nativeDelegate.PerformSelector(selector, platformView, 0);
				}
			});

		[Fact]
		public Task EarlierNativeFocusSubscriberCanReplaceAndBlurSearchBar() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var original = new SearchBarVisibilityStub { Text = "original" };
				var replacement = new SearchBarVisibilityStub { Text = "replacement" };
				var handler = new SearchBarHandler();
				using var platformView = new MauiSearchBar();
				bool replaced = false;
				platformView.OnEditingStarted += ReplaceAndBlur;
				try
				{
					var previousFactory = SearchBarHandler.PlatformViewFactory;
					try
					{
						SearchBarHandler.PlatformViewFactory = _ => platformView;
						InitializeViewHandler(original, handler);
					}
					finally
					{
						SearchBarHandler.PlatformViewFactory = previousFactory;
					}

					var editor = Assert.IsAssignableFrom<UITextField>(handler.QueryEditor);
					await platformView.AttachAndRun(() =>
					{
						editor.BecomeFirstResponder();

						Assert.True(replaced);
						Assert.Same(replacement, handler.VirtualView);
						Assert.False(editor.IsFirstResponder);
						Assert.False(replacement.IsFocused);
						Assert.False(platformView.ShowsCancelButton);
					});
				}
				finally
				{
					platformView.OnEditingStarted -= ReplaceAndBlur;
					((IElementHandler)handler).DisconnectHandler();
				}

				void ReplaceAndBlur(object sender, EventArgs e)
				{
					if (replaced)
						return;

					replaced = true;
					handler.SetVirtualView(replacement);
					Assert.True(replacement.IsFocused);
					Assert.True(handler.QueryEditor.ResignFirstResponder());
					Assert.False(replacement.IsFocused);
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ReusedHandlerSynchronizesFocusForFactorySearchBar(bool useFreshHandler) =>
			InvokeOnMainThreadAsync(async () =>
			{
				var original = new SearchBarVisibilityStub { Text = "original" };
				var replacement = new SearchBarVisibilityStub { Text = original.Text };
				var handler = new SearchBarHandler();
				using var platformView = new MauiSearchBar();
				var previousFactory = SearchBarHandler.PlatformViewFactory;
				try
				{
					try
					{
						SearchBarHandler.PlatformViewFactory = _ => platformView;
						InitializeViewHandler(original, handler);
					}
					finally
					{
						SearchBarHandler.PlatformViewFactory = previousFactory;
					}

					var editor = Assert.IsAssignableFrom<UITextField>(platformView.GetSearchTextField());
					await platformView.AttachAndRun(() =>
					{
						Assert.True(editor.BecomeFirstResponder());
						Assert.True(original.IsFocused);
						Assert.False(replacement.IsFocused);

						handler.SetVirtualView(replacement);

						Assert.True(editor.IsFirstResponder);
						Assert.True(replacement.IsFocused);
						Assert.True(platformView.ShowsCancelButton);

						Assert.True(editor.ResignFirstResponder());
						Assert.False(replacement.IsFocused);
						Assert.True(original.IsFocused);

						if (useFreshHandler)
						{
							var freshHandler = CreateHandler<SearchBarHandler>(original);
							Assert.False(Assert.IsAssignableFrom<UITextField>(freshHandler.QueryEditor).IsFirstResponder);
							Assert.False(original.IsFocused);
							Assert.False(freshHandler.PlatformView.ShowsCancelButton);
							return;
						}

						handler.SetVirtualView(original);

						Assert.False(editor.IsFirstResponder);
						Assert.False(original.IsFocused);
						Assert.False(platformView.ShowsCancelButton);
					});
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReusedHandlerIgnoresTheOutgoingSearchBarsQueuedSelection(bool reattachOriginal)
		{
			var original = new SearchBarVisibilityStub { Text = "Hello" };
			var replacement = new SearchBarVisibilityStub { Text = original.Text };

			await AttachAndRun(original, async handler =>
			{
				var editor = Assert.IsAssignableFrom<UITextField>(handler.QueryEditor);
				Assert.True(editor.BecomeFirstResponder());
				Assert.True(original.IsFocused);

				var start = editor.GetPosition(editor.BeginningOfDocument, 1);
				editor.SelectedTextRange = editor.GetTextRange(start, start);
				original.CursorPosition = 2;
				handler.UpdateValue(nameof(ISearchBar.CursorPosition));
				Assert.Equal(1, editor.GetCursorPosition());

				handler.SetVirtualView(replacement);
				Assert.True(replacement.IsFocused);
				Assert.Equal(0, editor.GetCursorPosition());

				if (reattachOriginal)
				{
					original.CursorPosition = 0;
					handler.SetVirtualView(original);
					Assert.Same(original, handler.VirtualView);
				}

				await DrainSearchBarMainQueue();

				Assert.Equal(0, editor.GetCursorPosition());
				Assert.Equal(0, replacement.CursorPosition);
				if (reattachOriginal)
					Assert.Equal(0, original.CursorPosition);
			});
		}

		[Fact]
		public async Task FocusedSearchBarAppliesQueuedSelectionAfterSettingTheSameView()
		{
			var searchBar = new SearchBarVisibilityStub { Text = "search" };

			await AttachAndRun(searchBar, async handler =>
			{
				var editor = Assert.IsAssignableFrom<UITextField>(handler.QueryEditor);
				Assert.True(editor.BecomeFirstResponder());
				Assert.True(searchBar.IsFocused);
				await DrainSearchBarMainQueue();

				var start = editor.GetPosition(editor.BeginningOfDocument, 1);
				editor.SelectedTextRange = editor.GetTextRange(start, start);
				searchBar.CursorPosition = 2;
				searchBar.SelectionLength = 3;
				handler.UpdateValue(nameof(ISearchBar.CursorPosition));
				handler.UpdateValue(nameof(ISearchBar.SelectionLength));
				Assert.Equal(1, editor.GetCursorPosition());
				Assert.Equal(0, editor.GetSelectedTextLength());

				handler.SetVirtualView(searchBar);
				await DrainSearchBarMainQueue();

				Assert.True(editor.IsFirstResponder);
				Assert.Equal(2, editor.GetCursorPosition());
				Assert.Equal(3, editor.GetSelectedTextLength());
			});
		}

		[Fact]
		public async Task DisconnectedSearchBarDoesNotApplyQueuedSelection()
		{
			var searchBar = new SearchBarVisibilityStub { Text = "search" };

			await AttachAndRun(searchBar, async handler =>
			{
				var editor = Assert.IsAssignableFrom<UITextField>(handler.QueryEditor);
				Assert.True(editor.BecomeFirstResponder());
				await DrainSearchBarMainQueue();
				Assert.True(editor.IsFirstResponder);
				Assert.True(searchBar.IsFocused);

				var start = editor.GetPosition(editor.BeginningOfDocument, 1);
				editor.SelectedTextRange = editor.GetTextRange(start, start);
				searchBar.CursorPosition = 2;
				searchBar.SelectionLength = 3;
				handler.UpdateValue(nameof(ISearchBar.CursorPosition));
				handler.UpdateValue(nameof(ISearchBar.SelectionLength));
				Assert.Equal(1, editor.GetCursorPosition());
				Assert.Equal(0, editor.GetSelectedTextLength());

				var elementHandler = (IElementHandler)handler;
				elementHandler.DisconnectHandler();
				Assert.Null(elementHandler.PlatformView);
				Assert.Null(elementHandler.VirtualView);
				await DrainSearchBarMainQueue();

				Assert.Equal(1, editor.GetCursorPosition());
				Assert.Equal(0, editor.GetSelectedTextLength());
			});
		}

		[Fact]
		public async Task ReusedUnfocusedHandlerKeepsTheCancelButtonHidden()
		{
			var original = new SearchBarVisibilityStub { Text = "original", ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
			var replacement = new SearchBarVisibilityStub { Text = "replacement", ClearButtonVisibility = ClearButtonVisibility.WhileEditing };

			await AttachAndRun(original, handler =>
			{
				var platformView = handler.PlatformView;
				var editor = Assert.IsAssignableFrom<UITextField>(handler.QueryEditor);
				Assert.False(editor.IsFirstResponder);
				Assert.False(original.IsFocused);
				Assert.False(platformView.ShowsCancelButton);

				handler.SetVirtualView(replacement);

				Assert.Same(replacement, handler.VirtualView);
				Assert.Same(platformView, handler.PlatformView);
				Assert.Same(editor, handler.QueryEditor);
				Assert.Equal("replacement", editor.Text);
				Assert.False(editor.IsFirstResponder);
				Assert.False(original.IsFocused);
				Assert.False(replacement.IsFocused);
				Assert.False(platformView.ShowsCancelButton);
#if MACCATALYST
				Assert.False(platformView.GetClearButton() is { Hidden: false });
#endif
			});
		}

		[Theory]
		[InlineData("original")]
		[InlineData("replacement")]
		public async Task RetainedFocusCanDisconnectTheReplacementSearchBar(string replacementText)
		{
			var original = new SearchBarVisibilityStub { Text = "original" };
			var replacement = new Controls.SearchBar { Text = replacementText, Placeholder = "replacement prompt" };

			await AttachAndRun(original, handler =>
			{
				var editor = Assert.IsAssignableFrom<UITextField>(handler.QueryEditor);
				Assert.True(editor.BecomeFirstResponder());
				Assert.True(original.IsFocused);

				var elementHandler = (IElementHandler)handler;
				var focused = false;
				replacement.Focused += (_, _) =>
				{
					focused = true;
					elementHandler.DisconnectHandler();
				};

				handler.SetVirtualView(replacement);

				Assert.True(focused);
				Assert.Null(elementHandler.PlatformView);
				Assert.Null(elementHandler.VirtualView);
			});
		}

		[Fact]
		public async Task VisibilityDoesNotDependOnTheCancelButtonColorMapper()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var searchBar = new SearchBarVisibilityStub { Text = "search" };
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper)
				{
					[nameof(ISearchBar.CancelButtonColor)] = (_, _) => { }
				};
				var handler = new SearchBarHandler(mapper);
				InitializeViewHandler(searchBar, handler);

				await handler.PlatformView.AttachAndRun(() =>
				{
					Assert.True(handler.QueryEditor.BecomeFirstResponder());
					Assert.True(handler.PlatformView.ShowsCancelButton);
					searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
					handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
					Assert.False(handler.PlatformView.ShowsCancelButton);
					Assert.Equal(UITextFieldViewMode.Never, handler.QueryEditor.ClearButtonMode);
				});
			});
		}

		[Fact]
		public async Task CancelButtonColorMappingCanDisconnectDuringVisibilityUpdate()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new SearchBarVisibilityStub { Text = "search" };
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
				mapper.AppendToMapping(nameof(ISearchBar.CancelButtonColor), (handler, view) =>
				{
					if (view.IsFocused)
						handler.DisconnectHandler();
				});
				var handler = new SearchBarHandler(mapper);
				InitializeViewHandler(searchBar, handler);

				Assert.False(handler.PlatformView.ShowsCancelButton);
				searchBar.IsFocused = true;
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));

				Assert.Null(((IElementHandler)handler).PlatformView);
				Assert.Null(((IElementHandler)handler).VirtualView);
			});
		}

		[Fact]
		public async Task ReusedHandlerRestoresLegacyClearButtonMode()
		{
			var legacy = new SearchBarStub { Text = "legacy" };
			await AttachAndRun(legacy, handler =>
			{
				Assert.False(legacy.IsFocused);
				Assert.True(handler.PlatformView.ShowsCancelButton);
				var editor = Assert.IsAssignableFrom<UITextField>(handler.QueryEditor);
				editor.ClearButtonMode = UITextFieldViewMode.Always;

				handler.SetVirtualView(new SearchBarVisibilityStub { Text = "opt-in", ClearButtonVisibility = ClearButtonVisibility.Never });
				Assert.Equal(UITextFieldViewMode.Never, editor.ClearButtonMode);
				Assert.False(handler.PlatformView.ShowsCancelButton);

				handler.SetVirtualView(legacy);
				Assert.Equal(UITextFieldViewMode.Always, editor.ClearButtonMode);
				Assert.True(handler.PlatformView.ShowsCancelButton);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task SearchBarKeepsReplacementNativeClearButtonMode(bool disconnect) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new MauiSearchBar { Text = "search" };
				var editor = Assert.IsAssignableFrom<UITextField>(native.GetSearchTextField());
				editor.ClearButtonMode = UITextFieldViewMode.Always;
				var searchBar = new Controls.SearchBar { Text = native.Text, ClearButtonVisibility = ClearButtonVisibility.Never };
				var previousFactory = SearchBarHandler.PlatformViewFactory;
				var handler = new SearchBarHandler();
				try
				{
					SearchBarHandler.PlatformViewFactory = _ => native;
					InitializeViewHandler(searchBar, handler);
					Assert.Equal(UITextFieldViewMode.Never, editor.ClearButtonMode);

					editor.ClearButtonMode = UITextFieldViewMode.UnlessEditing;
					if (disconnect)
						((IElementHandler)handler).DisconnectHandler();
					else
						searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;

					Assert.Equal(UITextFieldViewMode.UnlessEditing, editor.ClearButtonMode);
				}
				finally
				{
					SearchBarHandler.PlatformViewFactory = previousFactory;
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public Task DisconnectingSearchBarRestoresNativeButtonVisibility(bool initiallyVisible) =>
			InvokeOnMainThreadAsync(() =>
			{
				const string text = "search";
				using var native = new MauiSearchBar { Text = text, ShowsCancelButton = initiallyVisible };
				var editor = Assert.IsAssignableFrom<UITextField>(native.GetSearchTextField());
				editor.ClearButtonMode = UITextFieldViewMode.Always;
				var searchBar = new SearchBarVisibilityStub
				{
					Text = text,
					ClearButtonVisibility = initiallyVisible ? ClearButtonVisibility.Never : ClearButtonVisibility.WhileEditing,
				};

				var previousFactory = SearchBarHandler.PlatformViewFactory;
				var handler = new SearchBarHandler();
				try
				{
					SearchBarHandler.PlatformViewFactory = _ => native;
					InitializeViewHandler(searchBar, handler);
					if (!initiallyVisible)
					{
						searchBar.IsFocused = true;
						handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
					}

					Assert.Equal(initiallyVisible ? UITextFieldViewMode.Never : UITextFieldViewMode.WhileEditing, editor.ClearButtonMode);
					Assert.Equal(!initiallyVisible, native.ShowsCancelButton);

					((IElementHandler)handler).DisconnectHandler();

					Assert.Equal(UITextFieldViewMode.Always, editor.ClearButtonMode);
					Assert.Equal(initiallyVisible, native.ShowsCancelButton);
				}
				finally
				{
					SearchBarHandler.PlatformViewFactory = previousFactory;
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task DisconnectingSearchBarKeepsNewerNativeVisibility(bool remapAfterNativeChange) =>
			InvokeOnMainThreadAsync(() =>
			{
				const string text = "search";
				using var native = new MauiSearchBar { Text = text, ShowsCancelButton = false };
				var searchBar = new SearchBarVisibilityStub { Text = text, ClearButtonVisibility = ClearButtonVisibility.Never };
				var previousFactory = SearchBarHandler.PlatformViewFactory;
				var handler = new SearchBarHandler();
				try
				{
					SearchBarHandler.PlatformViewFactory = _ => native;
					InitializeViewHandler(searchBar, handler);
					Assert.False(native.ShowsCancelButton);

					native.ShowsCancelButton = true;
					if (remapAfterNativeChange)
					{
						handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
						Assert.False(native.ShowsCancelButton);
					}

					((IElementHandler)handler).DisconnectHandler();

					Assert.True(native.ShowsCancelButton);
				}
				finally
				{
					SearchBarHandler.PlatformViewFactory = previousFactory;
					((IElementHandler)handler).DisconnectHandler();
				}
			});

#if MACCATALYST
		[Fact]
		public async Task DisconnectingSearchBarRestoresInnerClearButtonHiddenState()
		{
			MauiSearchBar native = null!;
			var handler = new SearchBarHandler();
			try
			{
				var (editor, buttonHandle) = await InvokeOnMainThreadAsync(() =>
				{
					native = new MauiSearchBar { Text = "search" };
					var searchBar = new Controls.SearchBar
					{
						Text = "search",
						ClearButtonVisibility = ClearButtonVisibility.PlatformDefault,
					};
					var previousFactory = SearchBarHandler.PlatformViewFactory;
					try
					{
						SearchBarHandler.PlatformViewFactory = _ => native;
						InitializeViewHandler(searchBar, handler);
						var editor = Assert.IsAssignableFrom<UITextField>(handler.QueryEditor);
						editor.ClearButtonMode = UITextFieldViewMode.WhileEditing;
						native.ShowsCancelButton = false;
						return (editor, HideInnerClearButton(native, searchBar));
					}
					finally
					{
						SearchBarHandler.PlatformViewFactory = previousFactory;
					}
				});

				// UIKit retains the native button, but the test must not root its managed wrapper.
				await AssertionExtensions.Collect();

				await InvokeOnMainThreadAsync(() =>
				{
					((IElementHandler)handler).DisconnectHandler();

					Assert.False(native.ShowsCancelButton);
					Assert.Equal(UITextFieldViewMode.WhileEditing, editor.ClearButtonMode);
					var button = Assert.IsAssignableFrom<UIButton>(native.GetClearButton());
					Assert.Equal(buttonHandle, button.Handle);
					Assert.False(button.Hidden);
				});
			}
			finally
			{
				await InvokeOnMainThreadAsync(() =>
				{
					((IElementHandler)handler).DisconnectHandler();
					native?.Dispose();
				});
			}
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static NativeHandle HideInnerClearButton(MauiSearchBar native, Controls.SearchBar searchBar)
		{
			var button = Assert.IsAssignableFrom<UIButton>(native.GetClearButton());
			button.Hidden = false;

			searchBar.ClearButtonVisibility = ClearButtonVisibility.WhileEditing;
			Assert.False(searchBar.IsFocused);
			Assert.Same(button, native.GetClearButton());
			Assert.True(button.Hidden);
			return button.Handle;
		}

		[Fact]
		public async Task CancelButtonColorMappingCanReplaceViewDuringVisibilityUpdate()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var searchBar = new SearchBarVisibilityStub { Text = "search" };
				var replacement = new SearchBarVisibilityStub { Text = "replacement", ClearButtonVisibility = ClearButtonVisibility.Never };
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
				mapper.AppendToMapping(nameof(ISearchBar.CancelButtonColor), (handler, view) =>
				{
					if (ReferenceEquals(view, searchBar) && view.IsFocused)
						handler.SetVirtualView(replacement);
				});
				var handler = new SearchBarHandler(mapper);
				InitializeViewHandler(searchBar, handler);

				await handler.PlatformView.AttachAndRun(() =>
				{
					searchBar.IsFocused = true;
					handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));

					Assert.Same(replacement, ((IElementHandler)handler).VirtualView);
					Assert.True(Assert.IsAssignableFrom<UIButton>(handler.PlatformView.GetClearButton()).Hidden);
				});
			});
		}

		[Fact]
		public async Task EditingRespectsAppendedClearButtonVisibilityMapping()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var searchBar = new SearchBarVisibilityStub { Text = "search" };
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
				mapper.AppendToMapping(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility),
					(handler, _) =>
					{
						if (handler.PlatformView.GetClearButton() is UIButton button)
							button.Hidden = true;
					});
				var handler = new SearchBarHandler(mapper);
				InitializeViewHandler(searchBar, handler);

				await handler.PlatformView.AttachAndRun(() =>
				{
					Assert.True(handler.QueryEditor.BecomeFirstResponder());
					var clearButton = Assert.IsAssignableFrom<UIButton>(handler.PlatformView.GetClearButton());
					Assert.True(clearButton.Hidden);
					handler.QueryEditor.Text = "typed";
					handler.QueryEditor.SendActionForControlEvents(UIControlEvent.EditingChanged);
					Assert.True(clearButton.Hidden);
					searchBar.CancelButtonColor = Colors.Red;
					handler.UpdateValue(nameof(ISearchBar.CancelButtonColor));
					Assert.True(Assert.IsAssignableFrom<UIButton>(handler.PlatformView.GetClearButton()).Hidden);
				});
			});
		}
#endif

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task RestoringNativeCancelVisibilityDoesNotReviveQueuedOverlay(bool retry) =>
			InvokeOnMainThreadAsync(async () =>
			{
				if (!OperatingSystem.IsIOSVersionAtLeast(26))
					return;

				using var native = new MauiSearchBar(new CGRect(0, 0, 320, 56)) { Text = "search", ShowsCancelButton = true };
				var searchBar = new SearchBarVisibilityStub { Text = "search", IsFocused = true };
				var handler = new SearchBarHandler();
				await native.AttachAndRun(async () =>
				{
					Assert.True(native.GetSearchTextField().BecomeFirstResponder());
					var previousFactory = SearchBarHandler.PlatformViewFactory;
					try
					{
						SearchBarHandler.PlatformViewFactory = _ => native;
						InitializeViewHandler(searchBar, handler);
					}
					finally
					{
						SearchBarHandler.PlatformViewFactory = previousFactory;
					}

					try
					{
						native.LayoutIfNeeded();
						Assert.True(native.ShowsCancelButton);
						var iconFrame = new CGRect(0, 0, 16, 16);
						using var button = new UIButton(new CGRect(0, 0, 24, 24));
						using var icon = new UIImageView(retry ? CGRect.Empty : iconFrame);
						button.AddSubview(icon);
						try
						{
							InsertOverlayTestButton(native, button);
							Assert.Same(icon, button.FindDescendantView<UIImageView>());
							searchBar.CancelButtonColor = Colors.Red;
							handler.UpdateValue(nameof(ISearchBar.CancelButtonColor));
							if (retry)
							{
								// Run teardown after the first dispatch schedules its zero-frame retry, but before the retry runs.
								var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
								CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() =>
								{
									try
									{
										DisconnectAndLayOutIcon();
										disconnected.SetResult();
									}
									catch (Exception ex)
									{
										disconnected.SetException(ex);
									}
								});
								await disconnected.Task.WaitAsync(TimeSpan.FromSeconds(5));
							}
							else
							{
								DisconnectAndLayOutIcon();
							}

							await DrainSearchBarMainQueue();
							Assert.Null(native.ViewWithTag(SearchBarExtensions.CancelButtonColorOverlayTag));
						}
						finally
						{
							button.RemoveFromSuperview();
						}

						void DisconnectAndLayOutIcon()
						{
							Assert.Null(native.ViewWithTag(SearchBarExtensions.CancelButtonColorOverlayTag));
							searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
							handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
							Assert.False(native.ShowsCancelButton);
							((IElementHandler)handler).DisconnectHandler();
							Assert.True(native.ShowsCancelButton);
							// UIKit can move custom subviews when restoring ShowsCancelButton.
							InsertOverlayTestButton(native, button);
							icon.Frame = iconFrame;
						}
					}
					finally
					{
						((IElementHandler)handler).DisconnectHandler();
					}
				});
			});

		[Fact]
		public async Task HidingCancelButtonSuppressesQueuedColorOverlay()
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26))
				return;

			var searchBar = new SearchBarVisibilityStub { Text = "search" };
			await AttachAndRun(searchBar, async handler =>
			{
				var platformView = handler.PlatformView;
				Assert.True(handler.QueryEditor.BecomeFirstResponder());
				platformView.LayoutIfNeeded();
				Assert.True(platformView.ShowsCancelButton);

				using var button = new UIButton(new CGRect(0, 0, 24, 24));
				using var icon = new UIImageView(new CGRect(0, 0, 16, 16));
				button.AddSubview(icon);
				try
				{
					InsertOverlayTestButton(platformView, button);
					searchBar.CancelButtonColor = Colors.Red;
					handler.UpdateValue(nameof(ISearchBar.CancelButtonColor));
					searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
					handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
					// Keep a target so the test catches queued work that ignores the hidden state.
					InsertOverlayTestButton(platformView, button);
					await DrainSearchBarMainQueue();
					Assert.Null(platformView.ViewWithTag(SearchBarExtensions.CancelButtonColorOverlayTag));

					searchBar.ClearButtonVisibility = ClearButtonVisibility.WhileEditing;
					handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
					Assert.True(platformView.ShowsCancelButton);
					InsertOverlayTestButton(platformView, button);
					handler.UpdateValue(nameof(ISearchBar.CancelButtonColor));
					await AssertEventually(() => platformView.ViewWithTag(SearchBarExtensions.CancelButtonColorOverlayTag) is UIImageView);
					var overlay = platformView.ViewWithTag(SearchBarExtensions.CancelButtonColorOverlayTag);
					handler.QueryEditor.Text = "typed";
					handler.QueryEditor.SendActionForControlEvents(UIControlEvent.EditingChanged);
					await DrainSearchBarMainQueue();
					Assert.Equal(overlay?.Handle, platformView.ViewWithTag(SearchBarExtensions.CancelButtonColorOverlayTag)?.Handle);

					searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
					handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
				}
				finally
				{
					searchBar.CancelButtonColor = null;
					handler.UpdateValue(nameof(ISearchBar.CancelButtonColor));
					button.RemoveFromSuperview();
				}
				Assert.False(platformView.ShowsCancelButton);
				Assert.Null(platformView.ViewWithTag(SearchBarExtensions.CancelButtonColorOverlayTag));

				// A tagged view makes an otherwise redundant subtree search observable.
				using var untracked = new UIView { Tag = SearchBarExtensions.CancelButtonColorOverlayTag };
				platformView.AddSubview(untracked);
				try
				{
					handler.QueryEditor.Text = "still typing";
					handler.QueryEditor.SendActionForControlEvents(UIControlEvent.EditingChanged);
					await DrainSearchBarMainQueue();
					Assert.Equal("still typing", searchBar.Text);
					Assert.False(platformView.ShowsCancelButton);
					Assert.Equal(untracked.Handle, platformView.ViewWithTag(SearchBarExtensions.CancelButtonColorOverlayTag)?.Handle);
				}
				finally
				{
					untracked.RemoveFromSuperview();
				}
			});
		}

#if MACCATALYST
		[Fact]
		public Task WarmClearButtonLookupDoesNotAllocateBeyondNativeLookup() =>
			AttachAndRun(new SearchBarVisibilityStub { Text = "search" }, handler =>
			{
				var platformView = handler.PlatformView;
				using var key = new NSString("clearButton");
				var editor = Assert.IsAssignableFrom<UITextField>(platformView.GetSearchTextField());
				var clearButton = Assert.IsAssignableFrom<UIButton>(platformView.GetClearButton());
				const int iterations = 100;
				for (var i = 0; i < iterations; i++)
				{
					platformView.SearchTextField.ValueForKey(key);
					platformView.GetClearButton();
				}

				long baselineStart = GC.GetAllocatedBytesForCurrentThread();
				for (var i = 0; i < iterations; i++)
					platformView.SearchTextField.ValueForKey(key);
				long baseline = GC.GetAllocatedBytesForCurrentThread() - baselineStart;

				long before = GC.GetAllocatedBytesForCurrentThread();
				for (var i = 0; i < iterations; i++)
					platformView.GetClearButton();
				long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

				GC.KeepAlive(editor);
				GC.KeepAlive(clearButton);
				Assert.Equal(baseline, allocated);
			});
#endif

		[Fact]
		public async Task WarmCancelButtonOverlayCheckDoesNotAllocate()
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26))
				return;

			await WithCancelButtonOverlay((handler, _, _, _, _) =>
			{
				var platform = handler.PlatformView;

				const int iterations = 100;
				bool stale = false;
				for (var i = 0; i < iterations; i++)
					stale |= platform.HasStaleCancelButtonOverlay();

				long before = GC.GetAllocatedBytesForCurrentThread();
				for (var i = 0; i < iterations; i++)
					stale |= platform.HasStaleCancelButtonOverlay();
				long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

				Assert.False(stale);
				Assert.Equal(0L, allocated);
				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task CancelButtonOverlayDetectsSameSizeIconReplacement()
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26))
				return;

			await WithCancelButtonOverlay((handler, _, button, icon, _) =>
			{
				var platform = handler.PlatformView;
				Assert.False(platform.HasStaleCancelButtonOverlay());

				using var replacement = new UIImageView(icon.Frame);
				icon.RemoveFromSuperview();
				button.AddSubview(replacement);
				try
				{
					Assert.True(platform.HasStaleCancelButtonOverlay());
				}
				finally
				{
					replacement.RemoveFromSuperview();
					button.AddSubview(icon);
				}
				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task CancelButtonOverlayFollowsIconSizeChangeDuringEditing()
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26))
				return;

			await WithCancelButtonOverlay(async (handler, _, button, icon, original) =>
			{
				var platform = handler.PlatformView;
				icon.Frame = new CGRect(0, 0, 20, 18);
				var parent = button.Superview!;
				var expectedSize = parent.ConvertRectFromView(icon.Frame, icon.Superview).Size;
				Assert.True(platform.HasStaleCancelButtonOverlay());
				handler.QueryEditor.SendActionForControlEvents(UIControlEvent.EditingChanged);
				await DrainSearchBarMainQueue();
				var resized = Assert.IsType<UIImageView>(platform.ViewWithTag(SearchBarExtensions.CancelButtonColorOverlayTag));
				Assert.NotEqual(original.Handle, resized.Handle);
				parent.LayoutIfNeeded();
				Assert.Equal((double)expectedSize.Width, (double)resized.Bounds.Width, 0.01);
				Assert.Equal((double)expectedSize.Height, (double)resized.Bounds.Height, 0.01);
			});
		}

		[Fact]
		public Task ReplacementCancelButtonReceivesMappedColor() =>
			InvokeOnMainThreadAsync(async () =>
			{
				if (!OperatingSystem.IsIOSVersionAtLeast(26) && !OperatingSystem.IsMacCatalyst())
					return;

				var searchBar = new SearchBarVisibilityStub { CancelButtonColor = Colors.Red };
				using var platformView = new UISearchBar(new CGRect(0, 0, 320, 56)) { ShowsCancelButton = true };
				using var original = new UIButton(new CGRect(0, 0, 24, 24));
				using var replacement = new UIButton(new CGRect(0, 0, 24, 24));
				var expectedColor = Colors.Red.ToPlatform();
				replacement.SetTitleColor(UIColor.Blue, UIControlState.Normal);
				replacement.TintColor = UIColor.Blue;

				InsertOverlayTestButton(platformView, original);
				platformView.UpdateCancelButtonColor(searchBar);
				Assert.Equal(expectedColor, original.TitleColor(UIControlState.Normal));

				// Replace the button before the queued update runs, without mapping the color again.
				original.RemoveFromSuperview();
				InsertOverlayTestButton(platformView, replacement);
				Assert.Equal(UIColor.Blue, replacement.TitleColor(UIControlState.Normal));

				await DrainSearchBarMainQueue();

				Assert.Equal(expectedColor, replacement.TitleColor(UIControlState.Normal));
				if (replacement.TraitCollection.UserInterfaceIdiom == UIUserInterfaceIdiom.Mac)
					Assert.Equal(expectedColor, replacement.TintColor);
				GC.KeepAlive(searchBar);
			});

		[Fact]
		public Task CatalystCancelButtonCreatedDuringLayoutReceivesTint() =>
			InvokeOnMainThreadAsync(async () =>
			{
				if (!OperatingSystem.IsMacCatalyst())
					return;

				var searchBar = new SearchBarVisibilityStub { CancelButtonColor = Colors.Red };
				using var platformView = new LayoutCancelButtonSearchBar { ShowsCancelButton = true };
				using var button = new UIButton(new CGRect(0, 0, 24, 24)) { TintColor = UIColor.Blue };
				button.SetTitleColor(Colors.Red.ToPlatform(), UIControlState.Normal);

				platformView.UpdateCancelButtonColor(searchBar);
				platformView.PendingButton = button;
				platformView.SetNeedsLayout();

				await DrainSearchBarMainQueue();

				Assert.Equal(platformView.Handle, Assert.IsAssignableFrom<UISearchBar>(button.Superview).Handle);
				Assert.Equal(Colors.Red.ToPlatform(), button.TintColor);
				GC.KeepAlive(searchBar);
			});

#nullable enable
		sealed class LayoutCancelButtonSearchBar() : UISearchBar(new CGRect(0, 0, 320, 56))
		{
			public UIButton? PendingButton { get; set; }

			public override void LayoutSubviews()
			{
				base.LayoutSubviews();
				if (PendingButton is { } button)
				{
					PendingButton = null;
					InsertSubview(button, 0);
				}
			}
		}
#nullable restore

		[Fact]
		public async Task VisibleCancelButtonOverlayRendersUpdatedColor()
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26))
				return;

			await WithCancelButtonOverlay(async (handler, searchBar, _, _, red) =>
			{
				var platformView = handler.PlatformView;
				AssertOverlayColor(red, 0);

				searchBar.CancelButtonColor = Colors.Blue;
				handler.UpdateValue(nameof(ISearchBar.CancelButtonColor));
				await AssertEventually(() =>
					platformView.ViewWithTag(SearchBarExtensions.CancelButtonColorOverlayTag) is UIImageView current &&
					current.Handle != red.Handle);
				Assert.True(platformView.ShowsCancelButton);
				var blue = Assert.IsType<UIImageView>(platformView.ViewWithTag(SearchBarExtensions.CancelButtonColorOverlayTag));
				AssertOverlayColor(blue, 2);
			});
		}

		Task WithCancelButtonOverlay(Func<SearchBarHandler, SearchBarVisibilityStub, UIButton, UIImageView, UIImageView, Task> action)
		{
			var searchBar = new SearchBarVisibilityStub { Text = "search" };
			return AttachAndRun(searchBar, async handler =>
			{
				Assert.True(handler.QueryEditor.BecomeFirstResponder());
				var platform = handler.PlatformView;
				platform.LayoutIfNeeded();
				Assert.True(platform.ShowsCancelButton);

				using var button = new UIButton(new CGRect(0, 0, 24, 24));
				using var icon = new UIImageView(new CGRect(0, 0, 16, 16));
				button.AddSubview(icon);
				try
				{
					InsertOverlayTestButton(platform, button);
					searchBar.CancelButtonColor = Colors.Red;
					handler.UpdateValue(nameof(ISearchBar.CancelButtonColor));
					await DrainSearchBarMainQueue();
					var overlay = Assert.IsType<UIImageView>(platform.ViewWithTag(SearchBarExtensions.CancelButtonColorOverlayTag));
					await action(handler, searchBar, button, icon, overlay);
				}
				finally
				{
					searchBar.CancelButtonColor = null;
					handler.UpdateValue(nameof(ISearchBar.CancelButtonColor));
					button.RemoveFromSuperview();
				}
			});
		}

		static void InsertOverlayTestButton(UISearchBar searchBar, UIButton button)
		{
			searchBar.InsertSubview(button, 0);
			var candidate = searchBar.FindDescendantView<UIButton>(view => view.FindParent(parent => parent is UITextField) is null);
			Assert.NotNull(candidate);
			Assert.Equal(button.Handle, candidate.Handle);
		}

		static void AssertOverlayColor(UIImageView overlay, int channel)
		{
			var image = overlay.Image?.CGImage;
			Assert.NotNull(image);
			var width = (int)image.Width;
			var height = (int)image.Height;
			var pixels = new byte[width * height * 4];
			using var colorSpace = CGColorSpace.CreateDeviceRGB();
			using (var context = new CGBitmapContext(pixels, width, height, 8, width * 4, colorSpace, CGImageAlphaInfo.PremultipliedLast))
				context.DrawImage(new CGRect(0, 0, width, height), image);

			for (var i = 0; i < pixels.Length; i += 4)
			{
				if (pixels[i + 3] < 128)
					continue;

				Assert.InRange((int)pixels[i + channel], 128, 255);
				Assert.InRange((int)pixels[i + (2 - channel)], 0, 8);
				return;
			}

			Assert.Fail("The cancel button overlay did not contain a visible glyph.");
		}

		static async Task DrainSearchBarMainQueue()
		{
			var dispatched = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => dispatched.SetResult(true));
			await dispatched.Task.WaitAsync(TimeSpan.FromSeconds(5));
		}

		[Fact(DisplayName = "Horizontal TextAlignment Updates Correctly")]
		public async Task HorizontalTextAlignmentInitializesCorrectly()
		{
			var xplatHorizontalTextAlignment = TextAlignment.End;

			var searchBarStub = new SearchBarStub()
			{
				Text = "Test",
				HorizontalTextAlignment = xplatHorizontalTextAlignment
			};

			UITextAlignment expectedValue = UITextAlignment.Right;

			var values = await GetValueAsync(searchBarStub, (handler) =>
			{
				return new
				{
					ViewValue = searchBarStub.HorizontalTextAlignment,
					PlatformViewValue = GetNativeHorizontalTextAlignment(handler)
				};
			});

			Assert.Equal(xplatHorizontalTextAlignment, values.ViewValue);
			values.PlatformViewValue.AssertHasFlag(expectedValue);
		}

		[Fact(DisplayName = "Horizontal TextAlignment Updates Correctly")]
		public async Task VerticalTextAlignmentInitializesCorrectly()
		{
			var xplatVerticalTextAlignment = TextAlignment.End;

			var searchBarStub = new SearchBarStub()
			{
				Text = "Test",
				VerticalTextAlignment = xplatVerticalTextAlignment
			};

			UIControlContentVerticalAlignment expectedValue = UIControlContentVerticalAlignment.Bottom;

			var values = await GetValueAsync(searchBarStub, (handler) =>
			{
				return new
				{
					ViewValue = searchBarStub.VerticalTextAlignment,
					PlatformViewValue = GetNativeVerticalTextAlignment(handler)
				};
			});

			Assert.Equal(xplatVerticalTextAlignment, values.ViewValue);
			values.PlatformViewValue.AssertHasFlag(expectedValue);
		}

		[Fact(DisplayName = "CharacterSpacing Initializes Correctly")]
		public async Task CharacterSpacingInitializesCorrectly()
		{
			string originalText = "Test";
			var xplatCharacterSpacing = 4;

			var searchBar = new SearchBarStub()
			{
				CharacterSpacing = xplatCharacterSpacing,
				Text = originalText
			};

			var values = await GetValueAsync(searchBar, (handler) =>
			{
				return new
				{
					ViewValue = searchBar.CharacterSpacing,
					PlatformViewValue = GetNativeCharacterSpacing(handler)
				};
			});

			Assert.Equal(xplatCharacterSpacing, values.ViewValue);
			Assert.Equal(xplatCharacterSpacing, values.PlatformViewValue);
		}

		double GetInputFieldHeight(SearchBarHandler searchBarHandler)
		{
			return GetNativeSearchBar(searchBarHandler).Bounds.Height;
		}

		static UISearchBar GetNativeSearchBar(SearchBarHandler searchBarHandler) =>
			(UISearchBar)searchBarHandler.PlatformView;

		Color GetNativeBackgroundColor(SearchBarHandler searchBarHandler) =>
			GetNativeSearchBar(searchBarHandler).BarTintColor.ToColor();

		string GetNativeText(SearchBarHandler searchBarHandler) =>
			GetNativeSearchBar(searchBarHandler).Text;

		static void SetNativeText(SearchBarHandler searchBarHandler, string text) =>
			GetNativeSearchBar(searchBarHandler).Text = text;

		UIReturnKeyType GetNativeReturnType(SearchBarHandler searchBarHandler) =>
			GetNativeSearchBar(searchBarHandler).ReturnKeyType;

		static int GetCursorStartPosition(SearchBarHandler searchBarHandler)
		{
			var control = searchBarHandler.QueryEditor;
			return (int)control.GetOffsetFromPosition(control.BeginningOfDocument, control.SelectedTextRange.Start);
		}

		static void UpdateCursorStartPosition(SearchBarHandler searchBarHandler, int position)
		{
			var control = searchBarHandler.QueryEditor;
			var endPosition = control.GetPosition(control.BeginningOfDocument, position);
			control.SelectedTextRange = control.GetTextRange(endPosition, endPosition);
		}

		Color GetNativeTextColor(SearchBarHandler searchBarHandler)
		{
			var uiSearchBar = GetNativeSearchBar(searchBarHandler);
			var textField = uiSearchBar.FindDescendantView<UITextField>();

			if (textField is null)
				return Colors.Transparent;

			return textField.TextColor.ToColor();
		}

		string GetNativePlaceholder(SearchBarHandler searchBarHandler) =>
			GetNativeSearchBar(searchBarHandler).Placeholder;

		UITextAlignment GetNativeHorizontalTextAlignment(SearchBarHandler searchBarHandler)
		{
			var uiSearchBar = GetNativeSearchBar(searchBarHandler);
			var textField = uiSearchBar.FindDescendantView<UITextField>();

			if (textField is null)
				return UITextAlignment.Left;

			return textField.TextAlignment;
		}

		UIControlContentVerticalAlignment GetNativeVerticalTextAlignment(SearchBarHandler searchBarHandler)
		{
			var uiSearchBar = GetNativeSearchBar(searchBarHandler);
			var textField = uiSearchBar.FindDescendantView<UITextField>();

			if (textField is null)
				return UIControlContentVerticalAlignment.Center;

			return textField.VerticalAlignment;
		}

		double GetNativeCharacterSpacing(SearchBarHandler searchBarHandler)
		{
			var searchBar = GetNativeSearchBar(searchBarHandler);
			var textField = searchBar.FindDescendantView<UITextField>();

			return textField.AttributedText.GetCharacterSpacing();
		}

		double GetNativeUnscaledFontSize(SearchBarHandler searchBarHandler)
		{
			var uiSearchBar = GetNativeSearchBar(searchBarHandler);
			var textField = uiSearchBar.FindDescendantView<UITextField>();

			if (textField is null)
				return -1;

			return textField.Font.PointSize;
		}

		bool GetNativeIsReadOnly(SearchBarHandler searchBarHandler)
		{
			var uiSearchBar = GetNativeSearchBar(searchBarHandler);

			return !uiSearchBar.UserInteractionEnabled;
		}

		bool GetNativeIsNumericKeyboard(SearchBarHandler searchBarHandler)
		{
			var uiSearchBar = GetNativeSearchBar(searchBarHandler);
			var textField = uiSearchBar.FindDescendantView<UITextField>();

			if (textField is null)
				return false;

			return textField.KeyboardType == UIKeyboardType.DecimalPad;
		}

		bool GetNativeIsEmailKeyboard(SearchBarHandler searchBarHandler)
		{
			var uiSearchBar = GetNativeSearchBar(searchBarHandler);
			var textField = uiSearchBar.FindDescendantView<UITextField>();

			if (textField is null)
				return false;

			return textField.KeyboardType == UIKeyboardType.EmailAddress;
		}

		bool GetNativeIsTelephoneKeyboard(SearchBarHandler searchBarHandler)
		{
			var uiSearchBar = GetNativeSearchBar(searchBarHandler);
			var textField = uiSearchBar.FindDescendantView<UITextField>();

			if (textField is null)
				return false;

			return textField.KeyboardType == UIKeyboardType.PhonePad;
		}

		bool GetNativeIsUrlKeyboard(SearchBarHandler searchBarHandler)
		{
			var uiSearchBar = GetNativeSearchBar(searchBarHandler);
			var textField = uiSearchBar.FindDescendantView<UITextField>();

			if (textField is null)
				return false;

			return textField.KeyboardType == UIKeyboardType.Url;
		}

		bool GetNativeIsTextKeyboard(SearchBarHandler searchBarHandler)
		{
			var uiSearchBar = GetNativeSearchBar(searchBarHandler);
			var textField = uiSearchBar.FindDescendantView<UITextField>();

			if (textField is null)
				return false;

			return textField.AutocapitalizationType == UITextAutocapitalizationType.Sentences &&
				textField.AutocorrectionType == UITextAutocorrectionType.Yes &&
				textField.SpellCheckingType == UITextSpellCheckingType.Yes;
		}

		bool GetNativeIsChatKeyboard(SearchBarHandler searchBarHandler)
		{
			var uiSearchBar = GetNativeSearchBar(searchBarHandler);
			var textField = uiSearchBar.FindDescendantView<UITextField>();

			if (textField is null)
				return false;

			return textField.AutocapitalizationType == UITextAutocapitalizationType.Sentences &&
				textField.AutocorrectionType == UITextAutocorrectionType.Yes &&
				textField.SpellCheckingType == UITextSpellCheckingType.Yes;
		}
		bool GetNativeIsTextPredictionEnabled(SearchBarHandler searchBarHandler)
		{
			var searchView = GetNativeSearchBar(searchBarHandler);
			var textField = searchView.GetSearchTextField();

			if (textField is null)
				return false;

			return textField.AutocorrectionType == UITextAutocorrectionType.Yes;
		}

		bool GetNativeIsSpellCheckEnabled(SearchBarHandler searchBarHandler)
		{
			var searchView = GetNativeSearchBar(searchBarHandler);
			var textField = searchView.GetSearchTextField();

			if (textField is null)
				return false;

			return textField.SpellCheckingType == UITextSpellCheckingType.Yes;
		}
	}
}