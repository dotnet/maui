using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Android.Text;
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
		[InlineData(true, true)]
		[InlineData(false, false)]
		[InlineData(false, true)]
		public Task Material3TextWritePreservesSupersedingSelection(bool replaceAttachment, bool restoreOutgoingText) =>
			InvokeOnMainThreadAsync(() =>
			{
				var original = new SearchBar { Text = "original" };
				var replacement = new SearchBar { Text = replaceAttachment ? "outgoing" : "replacement" };
				bool superseded = false;
				bool deferTextMapping = false;
				var previousMapper = SearchBarHandler2.Mapper;
				var mapper = new PropertyMapper<ISearchBar, SearchBarHandler2>(previousMapper)
				{
					[nameof(ISearchBar.Text)] = (handler, view) =>
					{
						if (!deferTextMapping)
							SearchBar.MapText(handler, Assert.IsType<SearchBar>(view));
					},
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

				InitializeViewHandler(original, handler, MauiContext);
				var editor = handler.QueryEditor;
				editor.AfterTextChanged += OnAfterTextChanged;
				try
				{
					Assert.False(original.IsFocused);
					if (!replaceAttachment && restoreOutgoingText)
					{
						// Let each native edit reach the virtual view before the next edit. Mapping
						// inside the initial setter would queue the first edit and hide it from the second.
						deferTextMapping = true;
						original.Text = "outgoing";
						deferTextMapping = false;
						Assert.Equal("original", editor.Text);
						handler.UpdateValue(nameof(ISearchBar.Text));
					}
					else
					{
						original.Text = "outgoing";
					}

					Assert.True(superseded);
					Assert.Same(original, handler.VirtualView);
					Assert.Same(editor, handler.QueryEditor);
					Assert.Equal(restoreOutgoingText ? "outgoing" : "replacement", editor.Text);
					Assert.Equal(editor.Text, original.Text);
					Assert.Equal(1, editor.SelectionStart);
					Assert.Equal(3, editor.SelectionEnd);
				}
				finally
				{
					editor.AfterTextChanged -= OnAfterTextChanged;
					((IElementHandler)handler).DisconnectHandler();
				}

				void OnAfterTextChanged(object sender, AfterTextChangedEventArgs args)
				{
					var editable = args.Editable;
					if (superseded || editable?.ToString() != "outgoing")
						return;

					superseded = true;
					if (replaceAttachment)
					{
						// Keep the native text unchanged so only the attachment generation can detect the swap.
						handler.SetVirtualView(replacement);
						handler.SetVirtualView(original);
					}
					else
					{
						editable.Replace(0, editable.Length(), replacement.Text);
						if (restoreOutgoingText)
						{
							Assert.Equal(replacement.Text, original.Text);
							editable.Replace(0, editable.Length(), "outgoing");
						}
					}
					editor.SetSelection(1, 3);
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
