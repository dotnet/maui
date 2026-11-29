using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SearchBarTests
	{
		static MauiSearchBar GetPlatformControl(SearchBarHandler handler) =>
			handler.PlatformView;

		static Task<string> GetPlatformText(SearchBarHandler handler)
		{
			return InvokeOnMainThreadAsync(() => GetPlatformControl(handler).Text);
		}

		[Fact]
		public Task NativeTextEditRaisesOneTransformedChange() =>
			AssertNativeTextEdit<StockListenersSearchBarHandler>("AB");

		[Fact]
		public Task SearchBarHandlerWithReplacementListenersPreservesRawInput() =>
			AssertNativeTextEdit<ReplacementListenersSearchBarHandler>("aB");

		async Task AssertNativeTextEdit<THandler>(string expected)
			where THandler : SearchBarHandler, new()
		{
			var searchBar = new SearchBar { TextTransform = TextTransform.Uppercase };
			var source = new Entry();
			searchBar.SetBinding(InputView.TextProperty, new Binding(nameof(Entry.Text), source: source));

			await AttachAndRun<THandler>(searchBar, handler =>
			{
				var queryEditor = handler.QueryEditor;
				Assert.NotNull(queryEditor);
				var changes = new List<string>();
				searchBar.TextChanged += (_, args) => changes.Add(args.NewTextValue);

				queryEditor.Text = "aB";
				queryEditor.SendActionForControlEvents(UIControlEvent.EditingChanged);

				Assert.Equal("AB", queryEditor.Text);
				Assert.Equal(expected, searchBar.Text);
				Assert.Equal(expected, source.Text);
				Assert.Equal(expected, Assert.Single(changes));
			});
		}

		sealed class StockListenersSearchBarHandler : SearchBarHandler
		{
		}

		sealed class ReplacementListenersSearchBarHandler : SearchBarHandler
		{
			protected override void ConnectHandler(MauiSearchBar platformView) =>
				QueryEditor!.EditingChanged += OnEditingChanged;

			protected override void DisconnectHandler(MauiSearchBar platformView) =>
				QueryEditor!.EditingChanged -= OnEditingChanged;

			void OnEditingChanged(object sender, EventArgs args) =>
				VirtualView?.UpdateText(QueryEditor?.Text);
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
