using System;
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

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task NativeTextCallbackStopsWhenPendingMappingReplacesSearchBar(bool useEditingChanged) =>
			InvokeOnMainThreadAsync(() =>
			{
				var replacement = new BatchingSearchBar { Text = "replacement" };
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
				mapper.AppendToMapping(nameof(ISearchBar.Opacity), (handler, view) =>
				{
					if (view.Opacity == 0.5)
						handler.SetVirtualView(replacement);
				});
				var searchBar = new BatchingSearchBar { Text = "original" };
				var handler = new SearchBarHandler(mapper);
				InitializeViewHandler(searchBar, handler);
				var nativeSearchBar = handler.PlatformView;
				var editor = Assert.IsAssignableFrom<UITextField>(handler.QueryEditor);

				searchBar.BatchBegin();
				try
				{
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
					Assert.Same(handler, replacement.Handler);
					Assert.Same(nativeSearchBar, handler.PlatformView);
					Assert.Equal("original", searchBar.Text);
					Assert.Equal("replacement", replacement.Text);
				}
				finally
				{
					searchBar.BatchCommit();
				}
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

		[Fact]
		public Task DeferredSearchBarSelectionDoesNotOverwritePendingSelection() =>
			AttachAndRun<SearchBarHandler>(new BatchingSearchBar { Text = "abcdef" }, async handler =>
			{
				var searchBar = Assert.IsType<BatchingSearchBar>(handler.VirtualView);
				var editor = Assert.IsAssignableFrom<UITextField>(handler.QueryEditor);
				Assert.True(editor.BecomeFirstResponder());
				Assert.True(searchBar.IsFocused);
				var start = editor.BeginningOfDocument;
				editor.SelectedTextRange = editor.GetTextRange(start, start);
				Assert.Equal(0, searchBar.CursorPosition);
				Assert.Equal(0, searchBar.SelectionLength);

				searchBar.CursorPosition = 1;
				Assert.Equal(0, editor.GetCursorPosition());
				searchBar.BatchBegin();
				try
				{
					searchBar.CursorPosition = 2;
					searchBar.SelectionLength = 2;
					await DrainPostedSelectionAsync();
					Assert.Equal(2, searchBar.CursorPosition);
					Assert.Equal(2, searchBar.SelectionLength);
				}
				finally
				{
					searchBar.BatchCommit();
				}

				await DrainPostedSelectionAsync();
				Assert.Equal(2, editor.GetCursorPosition());
				Assert.Equal(2, editor.GetSelectedTextLength());

				static Task DrainPostedSelectionAsync()
				{
					var drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => drained.SetResult());
					return drained.Task.WaitAsync(TimeSpan.FromSeconds(5));
				}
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
