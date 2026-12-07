using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.SearchBar)]
	public partial class SearchBarTests : ControlsHandlerTestBase
	{
#if ANDROID || IOS || MACCATALYST
		sealed class BatchingSearchBar : SearchBar, IPropertyUpdateBatchingElement
#if ANDROID
			, IPropertyMapperView
#endif
		{
			bool IPropertyUpdateBatchingElement.IsPropertyUpdateBatchingEnabled => true;
			bool IPropertyUpdateBatchingElement.IsAutomaticPropertyUpdateBatchingEnabled => false;
			bool IPropertyUpdateBatchingElement.IsPropertyUpdateBatchingExplicitlyScoped => Batched;

#if ANDROID
			public PropertyMapper<SearchBar> TestMapper { get; init; }

			PropertyMapper IPropertyMapperView.GetPropertyMapperOverrides() => TestMapper;
#endif
		}

		static void AssertPendingTextSurvivesMaxLengthBatch(BatchingSearchBar searchBar, bool repeatMaxLength,
			Func<string> getNativeText, Action<string> setNativeText)
		{
			var initialText = searchBar.Text;
			var newText = repeatMaxLength ? "abcdef" : "new";
			Assert.Equal(initialText, getNativeText());

			searchBar.BatchBegin();
			searchBar.MaxLength = repeatMaxLength ? 10 : 3;
			searchBar.Text = newText;
			if (repeatMaxLength)
				searchBar.MaxLength = 12;
			Assert.Equal(initialText, getNativeText());
			searchBar.BatchCommit();

			Assert.Equal(newText, searchBar.Text);
			Assert.Equal(newText, getNativeText());

			if (repeatMaxLength)
			{
				searchBar.BatchBegin();
				searchBar.MaxLength = 3;
				Assert.Equal(newText, getNativeText());
				searchBar.BatchCommit();

				Assert.Equal("abc", searchBar.Text);
				Assert.Equal("abc", getNativeText());
			}

			setNativeText("ok");
			Assert.Equal("ok", searchBar.Text);
		}

		static void AssertMaxLengthOnlyBatchTruncatesText(BatchingSearchBar searchBar, Func<string> getNativeText)
		{
			searchBar.BatchBegin();
			searchBar.MaxLength = 3;
			Assert.Equal("original", searchBar.Text);
			Assert.Equal("original", getNativeText());
			searchBar.BatchCommit();

			Assert.Equal("ori", searchBar.Text);
			Assert.Equal("ori", getNativeText());
		}
#endif

		// TODO: remove these 2 tests and use SearchBarTextInputTests below

		[Theory(DisplayName = "Text is Transformed Correctly at Initialization")]
		[ClassData(typeof(TextTransformCases))]
		public async Task InitialTextTransformApplied(string text, TextTransform transform, string expected)
		{
			var control = new SearchBar() { Text = text, TextTransform = transform };
			var platformText = await GetPlatformText(await CreateHandlerAsync<SearchBarHandler>(control));
			Assert.Equal(expected, platformText);
		}

		[Theory(DisplayName = "Text is Transformed Correctly after Initialization")]
		[ClassData(typeof(TextTransformCases))]
		public async Task TextTransformUpdated(string text, TextTransform transform, string expected)
		{
			var control = new SearchBar() { Text = text };
			var handler = await CreateHandlerAsync<SearchBarHandler>(control);
			await InvokeOnMainThreadAsync(() => control.TextTransform = transform);
			var platformText = await GetPlatformText(handler);
			Assert.Equal(expected, platformText);
		}

#if MACCATALYST || IOS
		// Only Mac Catalyst and iOS needs the CancelButtonColor nuanced handling verifying
		[Fact(DisplayName = "CancelButtonColor is set correctly")]
		[SkipOnIOSVersion(26, "iOS 26 changed UISearchBar internal structure")]
		public async Task CancelButtonColorSetCorrectly()
		{
			var expected = Graphics.Colors.Red;

			var searchBar = new SearchBar()
			{
				CancelButtonColor = expected,
				Text = "CancelButtonColor is set correctly"
			};

			var actualColor = await GetPlatformCancelButtonColor(await CreateHandlerAsync<SearchBarHandler>(searchBar));

			Assert.Equal(expected, actualColor);
		}
#endif

#if WINDOWS
		// Only Windows needs the IsReadOnly workaround for MaxLength==0 to prevent text from being entered
		[Fact]
		public async Task MaxLengthIsReadOnlyValueTest()
		{
			SearchBar searchBar = new SearchBar();

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<SearchBarHandler>(searchBar);
				var platformControl = GetPlatformControl(handler);

				searchBar.MaxLength = 0;
				Assert.True(MauiAutoSuggestBox.GetIsReadOnly(platformControl));
				searchBar.IsReadOnly = false;
				Assert.True(MauiAutoSuggestBox.GetIsReadOnly(platformControl));

				searchBar.MaxLength = 10;
				Assert.False(MauiAutoSuggestBox.GetIsReadOnly(platformControl));
				searchBar.IsReadOnly = true;
				Assert.True(MauiAutoSuggestBox.GetIsReadOnly(platformControl));
			});
		}
#endif

		[Fact]
		[Description("The Opacity property of a SearchBar should match with native Opacity")]
		public async Task VerifySearchBarOpacityProperty()
		{
			var searchBar = new SearchBar
			{
				Opacity = 0.35f
			};
			var expectedValue = searchBar.Opacity;

			var handler = await CreateHandlerAsync<SearchBarHandler>(searchBar);
			await InvokeOnMainThreadAsync(async () =>
			{
				var nativeOpacityValue = await GetPlatformOpacity(handler);
				Assert.Equal(expectedValue, nativeOpacityValue);
			});
		}

		[Fact]
		[Description("The IsVisible property of a SearchBar should match with native IsVisible")]
		public async Task VerifySearchBarIsVisibleProperty()
		{
			var searchBar = new SearchBar
			{
				IsVisible = false
			};
			var expectedValue = searchBar.IsVisible;

			var handler = await CreateHandlerAsync<SearchBarHandler>(searchBar);
			await InvokeOnMainThreadAsync(async () =>
   			{
				   var isVisible = await GetPlatformIsVisible(handler);
				   Assert.Equal(expectedValue, isVisible);
			   });
		}

#if false
		// TODO: The search bar controls are composite controls and need to be attached to the UI to run
		[Category(TestCategory.SearchBar)]
		[Category(TestCategory.TextInput)]
		[Collection(RunInNewWindowCollection)]
		public class SearchBarTextInputTests : TextInputTests<SearchBarHandler, SearchBar>
		{
			protected override int GetPlatformSelectionLength(SearchBarHandler handler) =>
				SearchBarTests.GetPlatformSelectionLength(handler);

			protected override int GetPlatformCursorPosition(SearchBarHandler handler) =>
				SearchBarTests.GetPlatformCursorPosition(handler);

			protected override Task<string> GetPlatformText(SearchBarHandler handler) =>
				SearchBarTests.GetPlatformText(handler);
		}
#endif

#if MACCATALYST || IOS
		[Theory(DisplayName = "SearchBar renders with specified WidthRequest on iOS/Mac")]
		[InlineData(200)]
		[InlineData(250)]
		[InlineData(300)]
		public async Task ValidateSearchBarWidthRequestRendering(double requestedWidth)
		{
			var searchBar = new SearchBar
			{
				WidthRequest = requestedWidth,
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<SearchBarHandler>(searchBar);
				var platformControl = GetPlatformControl(handler);

				double actualWidth = 0;

				if (platformControl is UIKit.UISearchBar uiSearchBar)
				{
					actualWidth = uiSearchBar.Frame.Width;
				}

				Assert.Equal(requestedWidth, actualWidth);
			});
		}


		[Theory(DisplayName = "SearchBar renders with specified HeightRequest on iOS/Mac")]
		[InlineData(100)]
		[InlineData(150)]
		[InlineData(80)]
		public async Task ValidateSearchBarHeightRequestRendering(double requestedHeight)
		{
			var searchBar = new SearchBar
			{
				HeightRequest = requestedHeight,
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<SearchBarHandler>(searchBar);
				var platformControl = GetPlatformControl(handler);

				double actualHeight = 0;

				if (platformControl is UIKit.UISearchBar uiSearchBar)
				{
					actualHeight = uiSearchBar.Frame.Height;
				}

				Assert.Equal(requestedHeight, actualHeight);
			});
		}

		[Theory(DisplayName = "SearchBar small HeightRequest keeps intrinsic minimum height on iOS/Mac")]
		[InlineData(35)]
		[InlineData(20)]
		public async Task ValidateSearchBarSmallHeightRequestRendering(double requestedHeight)
		{
			// This test is gated to iOS/MacCatalyst 26+ where the handler clamp is applied
			if (!OperatingSystem.IsIOSVersionAtLeast(26) && !OperatingSystem.IsMacCatalystVersionAtLeast(26))
			{
				return;
			}

			var searchBar = new SearchBar
			{
				HeightRequest = requestedHeight,
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<SearchBarHandler>(searchBar);
				var platformControl = GetPlatformControl(handler);

				double actualHeight = 0;
				double intrinsicHeight = 0;

				if (platformControl is UIKit.UISearchBar uiSearchBar)
				{
					actualHeight = uiSearchBar.Frame.Height;
					intrinsicHeight = uiSearchBar.IntrinsicContentSize.Height;
				}

				Assert.True(actualHeight >= intrinsicHeight, $"Expected SearchBar height to remain at least the intrinsic height ({intrinsicHeight}), but was {actualHeight} for HeightRequest={requestedHeight}.");
			});
		}
#endif
	}
}
