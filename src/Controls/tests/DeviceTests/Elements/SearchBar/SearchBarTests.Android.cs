using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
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

		[Theory]
#if MATERIAL3_TEXT_TESTS
		[Category("Material3Text")]
		[InlineData(true, true, false, "aB", "aB")]
		[InlineData(true, false, false, "d", "D")]
		[InlineData(true, false, true, "i", "\u0130")]
		// The explicitly selected legacy handler keeps the Core mapper in this profile.
		[InlineData(false, false, false, "aB", "aB")]
#else
		[InlineData(false, false, false, "aB", "AB")]
		[InlineData(false, true, false, "aB", "AB")]
		[InlineData(true, true, false, "aB", "aB")]
		[InlineData(true, false, false, "d", "d")]
		[InlineData(false, false, true, "i", "I")]
		[InlineData(true, false, true, "i", "i")]
#endif
		public async Task PlatformEditRespectsSearchBarHandlerAndKeyboard(bool material3, bool passwordKeyboard, bool customTransform, string input, string expectedText)
		{
			SearchBar searchBar = customTransform ? new TurkishSearchBar() : new SearchBar();
			searchBar.Keyboard = passwordKeyboard ? Keyboard.Password : Keyboard.Default;
			searchBar.TextTransform = TextTransform.Uppercase;
			var source = new Entry();
			searchBar.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));
#if MATERIAL3_TEXT_TESTS
			Assert.True(RuntimeFeature.IsMaterial3Enabled);
#endif

			if (material3)
				await AttachAndRun<SearchBarHandler2>(searchBar, handler => AssertPlatformEdit(handler.QueryEditor));
			else
				await AttachAndRun<SearchBarHandler>(searchBar, handler => AssertPlatformEdit(handler.QueryEditor));

			void AssertPlatformEdit(EditText queryEditor)
			{
				Assert.Equal(RuntimeFeature.IsMaterial3Enabled, SearchBar.HasMaterial3TextMapping);
				if (!material3)
					Assert.Equal(!RuntimeFeature.IsMaterial3Enabled, SearchBar.HasLegacyTextMapping);
				Assert.NotNull(queryEditor);
				var changes = new List<string>();
				searchBar.TextChanged += (_, args) => changes.Add(args.NewTextValue);

				var text = queryEditor.EditableText;
				text.Replace(0, text.Length(), input);

				Assert.Equal(expectedText, queryEditor.Text);
				Assert.Equal(expectedText, searchBar.Text);
				Assert.Equal(expectedText, source.Text);
				Assert.Equal(expectedText, Assert.Single(changes));
			}
		}

		sealed class TurkishSearchBar : SearchBar, ITextElement
		{
			string ITextElement.UpdateFormsText(string original, TextTransform transform) =>
				transform == TextTransform.Uppercase
					? (original ?? string.Empty).ToUpper(CultureInfo.GetCultureInfo("tr-TR"))
					: UpdateFormsText(original, transform);
		}

		[Theory]
#if MATERIAL3_TEXT_TESTS
		[Category("Material3Text")]
		[InlineData(true, "aB")]
#else
		[InlineData(false, "AB")]
		[InlineData(true, "aB")]
#endif
		public async Task NativeEditUsesInterfaceTextTransformOnlyForMaterial3(bool material3, string expected)
		{
			var searchBar = new InterfaceTransformSearchBar { TextTransform = TextTransform.Uppercase };
			((ITextElement)searchBar).TextTransform = TextTransform.None;
#if MATERIAL3_TEXT_TESTS
			Assert.True(RuntimeFeature.IsMaterial3Enabled);
#endif

			if (material3)
				await AttachAndRun<SearchBarHandler2>(searchBar, handler => AssertNativeEdit(handler.QueryEditor));
			else
				await AttachAndRun<SearchBarHandler>(searchBar, handler => AssertNativeEdit(handler.QueryEditor));

			void AssertNativeEdit(EditText queryEditor)
			{
				Assert.Equal(RuntimeFeature.IsMaterial3Enabled, SearchBar.HasMaterial3TextMapping);
				if (!material3)
					Assert.True(SearchBar.HasLegacyTextMapping);
				Assert.NotNull(queryEditor);
				var changes = new List<string>();
				searchBar.TextChanged += (_, args) => changes.Add(args.NewTextValue);

				var text = queryEditor.EditableText;
				text.Replace(0, text.Length(), "aB");

				Assert.Equal(expected, queryEditor.Text);
				Assert.Equal(expected, searchBar.Text);
				Assert.Equal(expected, Assert.Single(changes));
			}
		}

		sealed class InterfaceTransformSearchBar : SearchBar, ITextElement
		{
			TextTransform ITextElement.TextTransform { get; set; }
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
