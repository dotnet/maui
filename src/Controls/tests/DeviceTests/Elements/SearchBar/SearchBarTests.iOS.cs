using System;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SearchBarTests
	{
		[Fact]
		public Task TextMapperPrependCannotOverwriteReplacementQuery() =>
			InvokeOnMainThreadAsync(() =>
			{
				var original = new Controls.SearchBar { Text = "original" };
				var replacement = new Controls.SearchBar { Text = "replacement" };
				var mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(SearchBarHandler.Mapper);
				bool replaceOnTextMapping = false;
				mapper.PrependToMapping(nameof(ISearchBar.Text), (handler, searchBar) =>
				{
					if (replaceOnTextMapping && ReferenceEquals(searchBar, original))
						handler.SetVirtualView(replacement);
				});
				var handler = new SearchBarHandler(mapper);
				InitializeViewHandler(original, handler, MauiContext);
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
		public async Task CancelButtonIsHiddenWithoutFocusByDefault()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var searchBar = new Controls.SearchBar();
				var handler = CreateHandler<SearchBarHandler>(searchBar);

				Assert.False(handler.PlatformView.ShowsCancelButton);
				searchBar.Text = "search";
				Assert.False(handler.PlatformView.ShowsCancelButton);
				searchBar.ClearButtonVisibility = ClearButtonVisibility.PlatformDefault;
				Assert.True(handler.PlatformView.ShowsCancelButton);
				searchBar.Text = string.Empty;
				Assert.False(handler.PlatformView.ShowsCancelButton);
			});
		}

		[Collection(RunInNewWindowCollection)]
		[Category(TestCategory.SearchBar)]
		public class CancelButtonVisibilityTests : ControlsHandlerTestBase
		{
			[Fact]
			public async Task FocusedCancelButtonFollowsAppThemeBinding()
			{
				var searchBar = new Controls.SearchBar { Text = "search" };
				await CreateHandlerAndAddToWindow(searchBar, async () =>
				{
					var app = Assert.IsAssignableFrom<Controls.Application>(searchBar.Window.Parent);
					var handler = Assert.IsAssignableFrom<SearchBarHandler>(searchBar.Handler);
					var platformView = handler.PlatformView;
					var originalTheme = app.UserAppTheme;
					// Use a known outer button on Catalyst so this tests the binding-to-tint path
					// without depending on UIKit's choice of cancel button presentation.
					using var catalystButton = OperatingSystem.IsMacCatalyst()
						? new UIButton { TintColor = UIColor.Green }
						: null;
					try
					{
						app.UserAppTheme = AppTheme.Light;
						Assert.True(searchBar.Focus());
						await AssertEventually(() => searchBar.IsFocused && platformView.ShowsCancelButton);

						if (catalystButton is not null)
							platformView.InsertSubview(catalystButton, 0);

						searchBar.SetBinding(Controls.SearchBar.CancelButtonColorProperty,
							new Controls.AppThemeBinding { Light = Graphics.Colors.Blue, Dark = Graphics.Colors.Red });

						await AssertEventually(() => searchBar.CancelButtonColor == Graphics.Colors.Blue);
						await AssertEventually(() => GetColor() == Graphics.Colors.Blue,
							message: "The native cancel button did not receive the light theme color.");

						app.UserAppTheme = AppTheme.Dark;
						await AssertEventually(() => searchBar.CancelButtonColor == Graphics.Colors.Red);
						Assert.True(searchBar.IsFocused);
						Assert.True(platformView.ShowsCancelButton);
						await AssertEventually(() => GetColor() == Graphics.Colors.Red,
							message: "The native cancel button did not receive the dark theme color.");
					}
					finally
					{
						catalystButton?.RemoveFromSuperview();
						app.UserAppTheme = originalTheme;
					}

					Graphics.Color GetColor() => catalystButton is null
						? GetNativeCancelButtonColor(handler)
						: catalystButton.TintColor?.ToColor();
				});
			}

			[Theory]
			[InlineData(ClearButtonVisibility.WhileEditing)]
			[InlineData(ClearButtonVisibility.Never)]
			public async Task CancelButtonCanBeToggledWhileEditing(ClearButtonVisibility visibility)
			{
				await InvokeOnMainThreadAsync(async () =>
				{
					var searchBar = new Controls.SearchBar { Text = "initial", ClearButtonVisibility = visibility };
					var handler = CreateHandler<SearchBarHandler>(searchBar);

					await handler.PlatformView.AttachAndRun(async () =>
					{
						Assert.True(searchBar.Focus());
						await AssertEventually(() => searchBar.IsFocused);
						Assert.Equal(visibility == ClearButtonVisibility.WhileEditing, handler.PlatformView.ShowsCancelButton);

						searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
						Assert.False(handler.PlatformView.ShowsCancelButton);
						searchBar.CancelButtonColor = Graphics.Colors.Red;
						searchBar.Text = "changed";
						Assert.False(handler.PlatformView.ShowsCancelButton);

						handler.QueryEditor.Text = "typed";
						handler.QueryEditor.SendActionForControlEvents(UIControlEvent.EditingChanged);
						Assert.Equal("typed", searchBar.Text);
						Assert.False(handler.PlatformView.ShowsCancelButton);

						searchBar.ClearButtonVisibility = ClearButtonVisibility.WhileEditing;
						Assert.True(handler.PlatformView.ShowsCancelButton);
						Assert.True(searchBar.IsFocused);
						searchBar.Text = string.Empty;
						Assert.False(handler.PlatformView.ShowsCancelButton);
						searchBar.Text = null;
						Assert.False(handler.PlatformView.ShowsCancelButton);
						searchBar.Text = "again";
						Assert.True(handler.PlatformView.ShowsCancelButton);
						searchBar.Unfocus();
						await AssertEventually(() => !searchBar.IsFocused);
						Assert.False(handler.PlatformView.ShowsCancelButton);
						Assert.True(searchBar.Focus());
						await AssertEventually(() => searchBar.IsFocused);
						Assert.True(handler.PlatformView.ShowsCancelButton);
						searchBar.ClearButtonVisibility = ClearButtonVisibility.Never;
						Assert.False(handler.PlatformView.ShowsCancelButton);
					});
				});
			}
		}

		static MauiSearchBar GetPlatformControl(SearchBarHandler handler) =>
			handler.PlatformView;

		static Task<string> GetPlatformText(SearchBarHandler handler)
		{
			return InvokeOnMainThreadAsync(() => GetPlatformControl(handler).Text);
		}

#nullable enable
		static Task<Graphics.Color?> GetPlatformCancelButtonColor(SearchBarHandler handler) =>
			InvokeOnMainThreadAsync(() => GetNativeCancelButtonColor(handler));

		static Graphics.Color? GetNativeCancelButtonColor(SearchBarHandler handler)
		{
			var cancelButton = FindNativeCancelButton(handler);
			if (cancelButton is null)
				return null;

			// Catalyst can use either a titled UIKit button or a Mac-style icon.
			if (string.IsNullOrEmpty(cancelButton.CurrentTitle) && cancelButton.CurrentAttributedTitle is null &&
				(OperatingSystem.IsMacCatalyst() || cancelButton.TraitCollection.UserInterfaceIdiom == UIUserInterfaceIdiom.Mac))
				return cancelButton.TintColor?.ToColor();

			return cancelButton.TitleColor(UIControlState.Normal)?.ToColor();
		}

		static UIButton? FindNativeCancelButton(SearchBarHandler handler) =>
			GetPlatformControl(handler).FindDescendantView<UIButton>(
				button => button.FindParent(view => view is UITextField) is null);
#nullable restore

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
