using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Android.Widget;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using SearchView = AndroidX.AppCompat.Widget.SearchView;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SearchBarTests
	{
		[Theory]
		[InlineData(int.MaxValue, "updated")]
		[InlineData(4, "upda")]
		public Task Material3TextWriteMovesUnfocusedCaretToEnd(int maxLength, string expectedText) =>
			InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new SearchBar { Text = "old", MaxLength = maxLength };
				var previousMapper = SearchBarHandler2.Mapper;
				var mapper = new PropertyMapper<ISearchBar, SearchBarHandler2>(previousMapper)
				{
					[nameof(ISearchBar.Text)] = (handler, view) => SearchBar.MapText(handler, Assert.IsType<SearchBar>(view)),
				};
				SearchBarHandler2 handler;
				try
				{
					SearchBarHandler2.Mapper = mapper;
					handler = new SearchBarHandler2();
				}
				finally
				{
					SearchBarHandler2.Mapper = previousMapper;
				}

				InitializeViewHandler(searchBar, handler, MauiContext);
				bool seededSelection = false;
				handler.QueryEditor.TextChanged += OnTextChanged;
				try
				{
					Assert.False(searchBar.IsFocused);
					searchBar.Text = "updated";

					Assert.True(seededSelection);
					Assert.Same(searchBar, handler.VirtualView);
					Assert.Equal(expectedText, handler.QueryEditor.Text);
					Assert.Equal(expectedText.Length, handler.QueryEditor.SelectionStart);
					Assert.Equal(handler.QueryEditor.SelectionStart, handler.QueryEditor.SelectionEnd);
				}
				finally
				{
					handler.QueryEditor.TextChanged -= OnTextChanged;
					((IElementHandler)handler).DisconnectHandler();
				}

				void OnTextChanged(object sender, global::Android.Text.TextChangedEventArgs args)
				{
					if (seededSelection || args.Text?.ToString() != expectedText)
						return;

					seededSelection = true;
					handler.QueryEditor.SetSelection(1, 3);
				}
			});

		[Theory]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(false, false)]
		[InlineData(false, true)]
		public Task Material3TextWritePreservesSupersedingSelection(bool replaceAttachment, bool restoreOutgoingText) =>
			InvokeOnMainThreadAsync(() =>
			{
				var original = new SearchBar { Text = "original" };
				var replacement = new SearchBar { Text = "replacement" };
				bool replaceOnTextChanged = false;
				var previousMapper = SearchBarHandler2.Mapper;
				var mapper = new PropertyMapper<ISearchBar, SearchBarHandler2>(previousMapper)
				{
					[nameof(ISearchBar.Text)] = (handler, view) => SearchBar.MapText(handler, Assert.IsType<SearchBar>(view)),
				};
				mapper.AppendToMapping(nameof(SearchBar.ClearButtonVisibility), (handler, view) =>
				{
					if (!replaceOnTextChanged || !ReferenceEquals(view, original))
						return;

					replaceOnTextChanged = false;
					Assert.Equal("outgoing", handler.QueryEditor.Text);
					var editor = handler.QueryEditor;
					if (replaceAttachment)
					{
						handler.SetVirtualView(replacement);
						if (restoreOutgoingText)
							handler.SetVirtualView(original);
					}
					else
					{
						editor.Text = replacement.Text;
						if (restoreOutgoingText)
							editor.Text = "outgoing";
						editor.SetSelection(1, 3);
					}
					Assert.Same(editor, handler.QueryEditor);
					if (replaceAttachment)
					{
						var attached = restoreOutgoingText ? original : replacement;
						attached.CursorPosition = 1;
						attached.SelectionLength = 2;
					}
					Assert.Equal(1, editor.SelectionStart);
					Assert.Equal(3, editor.SelectionEnd);
				});

				SearchBarHandler2 handler;
				try
				{
					SearchBarHandler2.Mapper = mapper;
					handler = new SearchBarHandler2();
				}
				finally
				{
					SearchBarHandler2.Mapper = previousMapper;
				}

				InitializeViewHandler(original, handler, MauiContext);
				try
				{
					Assert.False(original.IsFocused);
					replaceOnTextChanged = true;
					original.Text = "outgoing";

					var attached = replaceAttachment && !restoreOutgoingText ? replacement : original;
					Assert.Same(attached, handler.VirtualView);
					Assert.Equal(restoreOutgoingText ? "outgoing" : "replacement", handler.QueryEditor.Text);
					Assert.Equal(1, handler.QueryEditor.SelectionStart);
					Assert.Equal(3, handler.QueryEditor.SelectionEnd);
					if (replaceAttachment)
					{
						Assert.Equal(1, attached.CursorPosition);
						Assert.Equal(2, attached.SelectionLength);
					}
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		static SearchView GetPlatformControl(SearchBarHandler handler) =>
			handler.PlatformView;

		static Task<string> GetPlatformText(SearchBarHandler handler)
		{
			return InvokeOnMainThreadAsync(() => GetPlatformControl(handler).Query);
		}

		static int GetPlatformSelectionLength(SearchBarHandler searchBarHandler)
		{
			var control = GetPlatformControl(searchBarHandler);
			var editText = control.GetChildrenOfType<EditText>().FirstOrDefault();
			return editText.SelectionEnd - editText.SelectionStart;
		}

		static int GetPlatformCursorPosition(SearchBarHandler searchBarHandler)
		{
			var control = GetPlatformControl(searchBarHandler);
			var editText = control.GetChildrenOfType<EditText>().FirstOrDefault();
			return editText.SelectionStart;
		}

		Task<float> GetPlatformOpacity(SearchBarHandler searchBarHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformControl(searchBarHandler);
				return nativeView.Alpha;
			});
		}

		[Fact]
		[Description("The ScaleX property of a SearchBar should match with native ScaleX")]
		public async Task ScaleXConsistent()
		{
			var searchBar = new SearchBar() { ScaleX = 0.45f };
			var expected = searchBar.ScaleX;
			var handler = await CreateHandlerAsync<SearchBarHandler>(searchBar);
			var platformSearchBar = GetPlatformControl(handler);
			var platformScaleX = await InvokeOnMainThreadAsync(() => platformSearchBar.ScaleX);
			Assert.Equal(expected, platformScaleX);
		}

		[Fact]
		[Description("The ScaleY property of a SearchBar should match with native ScaleY")]
		public async Task ScaleYConsistent()
		{
			var searchBar = new SearchBar() { ScaleY = 1.23f };
			var expected = searchBar.ScaleY;
			var handler = await CreateHandlerAsync<SearchBarHandler>(searchBar);
			var platformSearchBar = GetPlatformControl(handler);
			var platformScaleY = await InvokeOnMainThreadAsync(() => platformSearchBar.ScaleY);
			Assert.Equal(expected, platformScaleY);
		}

		[Fact]
		[Description("The Scale property of a SearchBar should match with native Scale")]
		public async Task ScaleConsistent()
		{
			var searchBar = new SearchBar() { Scale = 2.0f };
			var expected = searchBar.Scale;
			var handler = await CreateHandlerAsync<SearchBarHandler>(searchBar);
			var platformSearchBar = GetPlatformControl(handler);
			var platformScaleX = await InvokeOnMainThreadAsync(() => platformSearchBar.ScaleX);
			var platformScaleY = await InvokeOnMainThreadAsync(() => platformSearchBar.ScaleY);
			Assert.Equal(expected, platformScaleX);
			Assert.Equal(expected, platformScaleY);
		}

		[Fact]
		[Description("The RotationX property of a SearchBar should match with native RotationX")]
		public async Task RotationXConsistent()
		{
			var searchBar = new SearchBar() { RotationX = 33.0 };
			var expected = searchBar.RotationX;
			var handler = await CreateHandlerAsync<SearchBarHandler>(searchBar);
			var platformSearchBar = GetPlatformControl(handler);
			var platformRotationX = await InvokeOnMainThreadAsync(() => platformSearchBar.RotationX);
			Assert.Equal(expected, platformRotationX);
		}

		[Fact]
		[Description("The RotationY property of a SearchBar should match with native RotationY")]
		public async Task RotationYConsistent()
		{
			var searchBar = new SearchBar() { RotationY = 87.0 };
			var expected = searchBar.RotationY;
			var handler = await CreateHandlerAsync<SearchBarHandler>(searchBar);
			var platformSearchBar = GetPlatformControl(handler);
			var platformRotationY = await InvokeOnMainThreadAsync(() => platformSearchBar.RotationY);
			Assert.Equal(expected, platformRotationY);
		}

		[Fact]
		[Description("The Rotation property of a SearchBar should match with native Rotation")]
		public async Task RotationConsistent()
		{
			var searchBar = new SearchBar() { Rotation = 23.0 };
			var expected = searchBar.Rotation;
			var handler = await CreateHandlerAsync<SearchBarHandler>(searchBar);
			var platformSearchBar = GetPlatformControl(handler);
			var platformRotation = await InvokeOnMainThreadAsync(() => platformSearchBar.Rotation);
			Assert.Equal(expected, platformRotation);
		}

		[Fact]
		[Description("The IsEnabled of a SearchBar should match with native IsEnabled")]
		public async Task VerifySearchBarIsEnabledProperty()
		{
			var searchBar = new SearchBar
			{
				IsEnabled = false
			};
			var expectedValue = searchBar.IsEnabled;

			var handler = await CreateHandlerAsync<SearchBarHandler>(searchBar);
			var nativeView = GetPlatformControl(handler);
			await InvokeOnMainThreadAsync(() =>
			{
				var isEnabled = nativeView.Enabled;

				Assert.Equal(expectedValue, isEnabled);
			});
		}

		Task<bool> GetPlatformIsVisible(SearchBarHandler searchBarHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformControl(searchBarHandler);
				return nativeView.Visibility == global::Android.Views.ViewStates.Visible;
			});
		}

		//src/Compatibility/Core/tests/Android/TranslationTests.cs
		[Fact]
		[Description("The Translation property of a SearchBar should match with native Translation")]
		public async Task SearchBarTranslationConsistent()
		{
			var searchBar = new SearchBar()
			{
				Text = "SearchBar Test",
				TranslationX = 50,
				TranslationY = -20
			};

			var handler = await CreateHandlerAsync<SearchBarHandler>(searchBar);
			var nativeView = GetPlatformControl(handler);
			await InvokeOnMainThreadAsync(() =>
			{
				AssertTranslationMatches(nativeView, searchBar.TranslationX, searchBar.TranslationY);
			});
		}
	}
}
