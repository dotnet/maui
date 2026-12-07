using System.Threading.Tasks;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SearchBarTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task NativeTextCallbackStopsWhenPendingMappingDisconnectsSearchBar(bool useEditingChanged) =>
			InvokeOnMainThreadAsync(() =>
			{
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
				mapper.AppendToMapping(nameof(ISearchBar.Opacity), static (handler, view) =>
				{
					if (view.Opacity == 0.5)
						handler.DisconnectHandler();
				});
				var searchBar = new BatchingSearchBar { Text = "original" };
				var handler = new SearchBarHandler(mapper);
				InitializeViewHandler(searchBar, handler);
				var nativeSearchBar = handler.PlatformView;
				var editor = Assert.IsAssignableFrom<UITextField>(handler.QueryEditor);

				searchBar.BatchBegin();
				searchBar.Opacity = 0.5;
				Assert.Same(handler, searchBar.Handler);
				if (useEditingChanged)
				{
					editor.Text = "native";
					editor.SendActionForControlEvents(UIControlEvent.EditingChanged);
				}
				else
				{
					nativeSearchBar.Text = "native";
				}

				Assert.Null(searchBar.Handler);
				Assert.Equal("original", searchBar.Text);
				searchBar.BatchCommit();
			});

		[Fact]
		public Task MaxLengthOnlyBatchTruncatesSearchBarText() =>
			InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new BatchingSearchBar { Text = "original" };
				var nativeSearchBar = GetPlatformControl(CreateHandler<SearchBarHandler>(searchBar));
				AssertMaxLengthOnlyBatchTruncatesText(searchBar, () => nativeSearchBar.Text);
			});

		[Fact]
		public Task MaxLengthMappingPreservesPendingSearchBarText() =>
			InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new BatchingSearchBar { Text = "original" };
				var nativeSearchBar = GetPlatformControl(CreateHandler<SearchBarHandler>(searchBar));
				AssertPendingTextSurvivesMaxLengthBatch(searchBar, false, () => nativeSearchBar.Text, text => nativeSearchBar.Text = text);
			});

		static MauiSearchBar GetPlatformControl(SearchBarHandler handler) =>
			handler.PlatformView;

		static Task<string> GetPlatformText(SearchBarHandler handler)
		{
			return InvokeOnMainThreadAsync(() => GetPlatformControl(handler).Text);
		}

		static Task<Graphics.Color> GetPlatformCancelButtonColor(SearchBarHandler handler) => InvokeOnMainThreadAsync(() =>
		{
			if (handler.PlatformView.TraitCollection.UserInterfaceIdiom == UIUserInterfaceIdiom.Mac)
				return GetPlatformControl(handler).FindDescendantView<UIButton>().TintColor.ToColor();

			return GetPlatformControl(handler).FindDescendantView<UIButton>().TitleColor(UIControlState.Normal).ToColor();
		});

		static int GetPlatformSelectionLength(SearchBarHandler searchBarHandler)
		{
			var control = searchBarHandler.QueryEditor;
			return control.GetSelectedTextLength();
		}

		static int GetPlatformCursorPosition(SearchBarHandler searchBarHandler)
		{
			var control = searchBarHandler.QueryEditor;
			return control.GetCursorPosition();
		}

		Task<float> GetPlatformOpacity(SearchBarHandler searchBarHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformControl(searchBarHandler);
				return (float)nativeView.Alpha;
			});
		}

		Task<bool> GetPlatformIsVisible(SearchBarHandler searchBarHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformControl(searchBarHandler);
				return !nativeView.Hidden;
			});
		}
	}
}
