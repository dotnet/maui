using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using WContentPresenter = Microsoft.UI.Xaml.Controls.ContentPresenter;
using WFrame = Microsoft.UI.Xaml.Controls.Frame;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WPage = Microsoft.UI.Xaml.Controls.Page;
using WSolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;

namespace Microsoft.Maui.DeviceTests
{

	[Category(TestCategory.TabbedPage)]
	public partial class TabbedPageTests : ControlsHandlerTestBase
	{
		[Fact(DisplayName = "Toolbar Visible When Pushing To TabbedPage")]
		public async Task ToolbarVisibleWhenPushingToTabbedPage()
		{
			SetupBuilder();
			var navPage = new NavigationPage(new ContentPage()) { Title = "App Page" };

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async (handler) =>
			{
				// When the current active page is a TabbedPage then
				// we put to toolbar inside the PaneFooter so it's
				// to the right of the tabs

				await navPage.PushAsync(CreateBasicTabbedPage());
				var navView = GetMauiNavigationView(handler.MauiContext);
				var header = (WFrameworkElement)navView.PaneFooter;
				Assert.NotNull(header);
				Assert.True(header.ActualHeight > 0);
				Assert.True(header.ActualWidth > 0);
				await navPage.PopAsync();
				header = (WFrameworkElement)navView.Header;
				Assert.NotNull(header);
				Assert.True(header.ActualHeight > 0);
				Assert.True(header.ActualWidth > 0);
				await navPage.PushAsync(CreateBasicTabbedPage());
				header = (WFrameworkElement)navView.PaneFooter;
				Assert.NotNull(header);
				Assert.True(header.ActualHeight > 0);
				Assert.True(header.ActualWidth > 0);
			});
		}

		[Fact(DisplayName = "TabbedPage Disconnects")]
		public async Task TabbedViewHandlerDisconnects()
		{
			SetupBuilder();
			var tabbedPage = CreateBasicTabbedPage();

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, (handler) =>
			{
				// Validate that no exceptions are thrown
				((IElementHandler)handler).DisconnectHandler();
				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Swapping Root Window Content for New Tabbed Page")]
		public async Task SwapWindowContentForNewTabbedPage()
		{
			SetupBuilder();
			var window = new Window()
			{
				Page = CreateBasicTabbedPage()
			};

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async windowHandler =>
			{
				window.Page.Handler.DisconnectHandler();

				// Swap out main page 
				window.Page = CreateBasicTabbedPage();

				// wait for new handler to finish loading
				await ((IPlatformViewHandler)window.Page.Handler).PlatformView.OnLoadedAsync();
				var navView = GetMauiNavigationView(window.Page.Handler.MauiContext);

				// make sure root view is displaying as top tabs
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, navView.PaneDisplayMode);
			});
		}

		[Fact(DisplayName = "Tab Title")]
		public async Task TabTitle()
		{
			SetupBuilder();
			await CreateHandlerAndAddToWindow<TabbedViewHandler>(CreateBasicTabbedPage(), async handler =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);
				var navItem = GetNavigationViewItems(navView).ToList()[0];
				Assert.Equal("Page 1", navItem.Content);
				(handler.VirtualView as TabbedPage).Children[0].Title = "New Page Name";
				// The item only follows the title while it is loaded, and NavigationView can briefly unload it.
				await AssertEventually(() => Equals(navItem.Content, "New Page Name"),
					message: $"The tab title did not update. IsLoaded={navItem.IsLoaded}");
			});
		}

		[Fact(DisplayName = "Badge Properties Update NavigationView Item")]
		public async Task BadgePropertiesUpdateNavigationViewItem()
		{
			SetupBuilder();

			var firstPage = new ContentPage { Title = "First" };
			TabbedPage.SetBadgeText(firstPage, "New");
			var tabbedPage = new TabbedPage { Children = { firstPage } };

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);
				var item = Assert.Single((IEnumerable<NavigationViewItemViewModel>)navView.MenuItemsSource);
				var navItem = Assert.Single(GetNavigationViewItems(navView));
				var infoBadge = navItem.InfoBadge;
				Assert.NotNull(infoBadge);
				var defaultBackgroundColor = Assert.IsType<WSolidColorBrush>(infoBadge.Background).Color;
				var defaultForegroundColor = Assert.IsType<WSolidColorBrush>(infoBadge.Foreground).Color;
				Assert.NotEqual(Colors.Blue.ToWindowsColor(), defaultBackgroundColor);
				Assert.NotEqual(Colors.Yellow.ToWindowsColor(), defaultForegroundColor);

				TabbedPage.SetBadgeColor(firstPage, Colors.Blue);
				TabbedPage.SetBadgeTextColor(firstPage, Colors.Yellow);

				Assert.Equal("New", item.BadgeText);
				Assert.Equal(-1, item.BadgeValue);
				Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(item.BadgeBackground).Color);
				Assert.Equal(Colors.Yellow.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(item.BadgeForeground).Color);
				await AssertEventually(() =>
					infoBadge.Background is WSolidColorBrush background &&
					infoBadge.Foreground is WSolidColorBrush foreground &&
					background.Color == Colors.Blue.ToWindowsColor() &&
					foreground.Color == Colors.Yellow.ToWindowsColor());

				TabbedPage.SetBadgeText(firstPage, "42");
				TabbedPage.SetBadgeColor(firstPage, null);
				TabbedPage.SetBadgeTextColor(firstPage, null);

				Assert.Equal("42", item.BadgeText);
				Assert.Equal(42, item.BadgeValue);
				Assert.Null(item.BadgeBackground);
				Assert.Null(item.BadgeForeground);
				await AssertEventually(() =>
					infoBadge.Background is WSolidColorBrush background &&
					infoBadge.Foreground is WSolidColorBrush foreground &&
					background.Color == defaultBackgroundColor &&
					foreground.Color == defaultForegroundColor);
			});
		}

		[Fact(DisplayName = "Adding and Removing Pages Propagates Correctly")]
		public async Task AddingAndRemovingPagesPropagatesCorrectly()
		{
			SetupBuilder();
			await CreateHandlerAndAddToWindow<TabbedViewHandler>(CreateBasicTabbedPage(), async handler =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);
				var items = GetNavigationViewItems(navView).ToList();
				Assert.Single(items);
				(handler.VirtualView as TabbedPage).Children.Add(new ContentPage());

				// Wait for the navitem to propagate
				await Task.Delay(100);
				items = GetNavigationViewItems(navView).ToList();
				Assert.Equal(2, items.Count);
				(handler.VirtualView as TabbedPage).Children.RemoveAt(1);

				// Wait for the navitem to propagate
				await Task.Delay(100);
				items = GetNavigationViewItems(navView).ToList();
				Assert.Single(items);
			});
		}

		[Fact(DisplayName = "Selected Item Changed Propagates to CurrentPage")]
		public async Task SelectedItemChangedPropagatesToCurrentPage()
		{
			SetupBuilder();

			var tabbedPage = CreateBasicTabbedPage();
			tabbedPage.Children.Add(new ContentPage());



			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, handler =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);
				var secondItem = (navView.MenuItemsSource as IEnumerable<NavigationViewItemViewModel>).Skip(1).FirstOrDefault();
				navView.SelectedItem = secondItem;

				Assert.Equal(tabbedPage.CurrentPage, tabbedPage.Children[1]);
				return Task.CompletedTask;
			});
		}

		[Theory(DisplayName = "Issue 42447 - ItemsSource Tabs Display Content After Native Selection")]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task ItemsSourceTabsDisplayContentAfterNativeSelection(bool replaceItemsSource, bool cancelFirstNavigation)
		{
			SetupBuilder();

			var items = new[] { "One", "Two", "Three" };
			var tabbedPage = new TabbedPage
			{
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					var page = new ContentPage { Content = label };
					page.SetBinding(Page.TitleProperty, ".");
					return page;
				}),
				ItemsSource = items
			};

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, handler =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);
				var frame = Assert.IsType<WFrame>(handler.PlatformView);

				AssertCurrentPageContent(0);

				if (replaceItemsSource)
				{
					var originalPage = tabbedPage.CurrentPage;
					items = new[] { "Four", "Five", "Six" };
					tabbedPage.ItemsSource = items;

					Assert.NotSame(originalPage, tabbedPage.CurrentPage);
					AssertCurrentPageContent(0);
				}

				var navigationItems = ((IEnumerable<NavigationViewItemViewModel>)navView.MenuItemsSource).ToList();
				if (cancelFirstNavigation)
				{
					var retainedPage = Assert.IsType<WPage>(frame.Content);
					var retainedPresenter = Assert.IsType<WContentPresenter>(retainedPage.Content);
					var navigationCancelled = false;
					void CancelNavigation(object sender, UI.Xaml.Navigation.NavigatingCancelEventArgs args)
					{
						args.Cancel = true;
						navigationCancelled = true;
					}

					frame.Navigating += CancelNavigation;
					try
					{
						navView.SelectedItem = navigationItems[1];
					}
					finally
					{
						frame.Navigating -= CancelNavigation;
					}

					Assert.True(navigationCancelled);
					Assert.Same(retainedPage, frame.Content);
					Assert.Same(retainedPresenter, retainedPage.Content);
					AssertCurrentPageContent(1);
				}

				foreach (var index in new[] { 2, 1, 0, 2, 1, 0 })
				{
					var oldPage = Assert.IsType<WPage>(frame.Content);
					var oldPresenter = Assert.IsType<WContentPresenter>(oldPage.Content);

					// Select through WinUI so CurrentPage is updated by the native selection callback.
					navView.SelectedItem = navigationItems[index];

					AssertCurrentPageContent(index);
					Assert.NotSame(oldPage, frame.Content);
					Assert.Null(oldPresenter.Content);
				}

				return Task.CompletedTask;

				void AssertCurrentPageContent(int index)
				{
					var expectedPage = tabbedPage.Children[index];
					Assert.Same(expectedPage, tabbedPage.CurrentPage);
					Assert.Equal(items[index], tabbedPage.SelectedItem);

					var platformPage = Assert.IsType<WPage>(frame.Content);
					var presenter = Assert.IsType<WContentPresenter>(platformPage.Content);
					Assert.NotNull(expectedPage.Handler);
					Assert.Same(expectedPage.ToPlatform(handler.MauiContext), presenter.Content);
				}
			});
		}

		MauiNavigationView GetMauiNavigationView(TabbedPage tabbedPage)
		{
			return (tabbedPage.Handler as IPlatformViewHandler)
				.PlatformView
				.GetParentOfType<MauiNavigationView>();
		}

		async Task ValidateTabBarIconColor(
			TabbedPage tabbedPage,
			string tabText,
			Color iconColor,
			bool hasColor)
		{
			if (hasColor)
			{
				await AssertionExtensions.AssertTabItemIconContainsColor(
					GetMauiNavigationView(tabbedPage),
					tabText, iconColor, tabbedPage.FindMauiContext());
			}
			else
			{
				await AssertionExtensions.AssertTabItemIconDoesNotContainColor(
					GetMauiNavigationView(tabbedPage),
					tabText, iconColor, tabbedPage.FindMauiContext());
			}
		}

		async Task ValidateTabBarTextColor(
			TabbedPage tabbedPage,
			string tabText,
			Color iconColor,
			bool hasColor)
		{
			if (hasColor)
			{
				await AssertionExtensions.AssertTabItemTextContainsColor(
					GetMauiNavigationView(tabbedPage),
					tabText, iconColor, tabbedPage.FindMauiContext());
			}
			else
			{
				await AssertionExtensions.AssertTabItemTextDoesNotContainColor(
					GetMauiNavigationView(tabbedPage),
					tabText, iconColor, tabbedPage.FindMauiContext());
			}
		}

		[Fact(DisplayName = "Issue 32824 - Tab Switch Clears Old Content To Prevent Crash")]
		public async Task TabSwitchClearsOldContentToPreventCrash()
		{
			// https://github.com/dotnet/maui/issues/32824
			// When switching tabs, the old ContentPresenter.Content must be cleared
			// before navigation to prevent "Element is already the child of another element" crash.
			SetupBuilder();

			var page1 = new ContentPage { Title = "Tab 1", Content = new Label { Text = "Page 1" } };
			var page2 = new ContentPage { Title = "Tab 2", Content = new Label { Text = "Page 2" } };
			var tabbedPage = new TabbedPage { Children = { page1, page2 } };

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, handler =>
			{
				var frame = typeof(TabbedPage)
					.GetField("_navigationFrame", BindingFlags.NonPublic | BindingFlags.Instance)
					?.GetValue(tabbedPage) as WFrame;

				Assert.NotNull(frame);

				var oldPresenter = (frame.Content as WPage)?.Content as WContentPresenter;
				Assert.NotNull(oldPresenter);
				Assert.NotNull(oldPresenter.Content);

				// Switch tabs - oldPresenter.Content should be cleared before navigation
				tabbedPage.CurrentPage = page2;

				//old presenter content must be null to prevent crash
				Assert.Null(oldPresenter.Content);

				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Issue 26214 - Nested TabbedPage Back Navigation Keeps Tabs Intact")]
		public async Task NestedTabbedPageBackNavigationKeepsTabsIntact()
		{
			// https://github.com/dotnet/maui/issues/26214
			// TabbedPages pushed onto a NavigationPage share the same root NavigationView.
			// Popping back after switching tabs must not let the hidden TabbedPage steal
			// the visible page's selection, and the tab bar must show the revealed page's tabs.
			SetupBuilder();

			var mainTabbedPage = CreateBasicTabbedPage(pages: new[]
			{
				new ContentPage() { Title = "Home Tab 1" },
				new ContentPage() { Title = "Home Tab 2" }
			});
			var productTabbedPage = CreateBasicTabbedPage(pages: new[]
			{
				new ContentPage() { Title = "Product Tab 1" },
				new ContentPage() { Title = "Product Tab 2" }
			});
			var navPage = new NavigationPage(mainTabbedPage);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async (handler) =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);

				await navPage.PushAsync(productTabbedPage);
				productTabbedPage.CurrentPage = productTabbedPage.Children[1];
				await navPage.PopAsync();

				// The popped page must not have adopted the revealed page's tab
				Assert.Equal(productTabbedPage.Children[1], productTabbedPage.CurrentPage);
				Assert.DoesNotContain(mainTabbedPage.Children[0], productTabbedPage.Children);

				// The shared tab bar must be showing this page's tabs with its selection restored
				var items = (navView.MenuItemsSource as IEnumerable<NavigationViewItemViewModel>).ToList();
				Assert.Equal(mainTabbedPage.Children.Count, items.Count);
				Assert.All(items, item => Assert.Contains(item.Data, mainTabbedPage.Children));
				Assert.Equal(mainTabbedPage.CurrentPage, (navView.SelectedItem as NavigationViewItemViewModel)?.Data);
			});
		}

		[Fact(DisplayName = "Issue 26214 - ContentPage Push Pop Keeps TabbedPage Intact")]
		public async Task ContentPagePushPopKeepsTabbedPageIntact()
		{
			// A ContentPage pushed over a TabbedPage must not disturb the shared tab bar:
			// popping back restores this page's tabs and selection.
			SetupBuilder();

			var mainTabbedPage = CreateBasicTabbedPage(pages: new[]
			{
				new ContentPage() { Title = "Home Tab 1" },
				new ContentPage() { Title = "Home Tab 2" }
			});
			var navPage = new NavigationPage(mainTabbedPage);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async (handler) =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);

				await navPage.PushAsync(new ContentPage() { Title = "Overlay" });
				mainTabbedPage.CurrentPage = mainTabbedPage.Children[1];
				await navPage.PopAsync();

				var items = (navView.MenuItemsSource as IEnumerable<NavigationViewItemViewModel>).ToList();
				Assert.Equal(mainTabbedPage.Children.Count, items.Count);
				Assert.All(items, item => Assert.Contains(item.Data, mainTabbedPage.Children));
				Assert.Equal(mainTabbedPage.CurrentPage, (navView.SelectedItem as NavigationViewItemViewModel)?.Data);
			});
		}

		[Fact(DisplayName = "Issue 26214 - Revealed TabbedPage Switches Tabs After Pop")]
		public async Task RevealedTabbedPageSwitchesTabsAfterPop()
		{
			// After popping back, the revealed TabbedPage must be fully interactive and
			// the popped page must not observe its tab switches.
			SetupBuilder();

			var mainTabbedPage = CreateBasicTabbedPage(pages: new[]
			{
				new ContentPage() { Title = "Home Tab 1" },
				new ContentPage() { Title = "Home Tab 2" }
			});
			var productTabbedPage = CreateBasicTabbedPage(pages: new[]
			{
				new ContentPage() { Title = "Product Tab 1" },
				new ContentPage() { Title = "Product Tab 2" }
			});
			var navPage = new NavigationPage(mainTabbedPage);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async (handler) =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);

				await navPage.PushAsync(productTabbedPage);
				productTabbedPage.CurrentPage = productTabbedPage.Children[1];
				await navPage.PopAsync();

				mainTabbedPage.CurrentPage = mainTabbedPage.Children[1];

				Assert.Equal(mainTabbedPage.Children[1], mainTabbedPage.CurrentPage);
				Assert.Equal(mainTabbedPage.Children[1], (navView.SelectedItem as NavigationViewItemViewModel)?.Data);
				Assert.Equal(productTabbedPage.Children[1], productTabbedPage.CurrentPage);
			});
		}

		[Fact(DisplayName = "Issue 26214 - Empty TabbedPage Pops Cleanly")]
		public async Task EmptyTabbedPagePopsCleanly()
		{
			// A TabbedPage with no children owns no tab items, so its teardown must
			// neither throw nor leave another page's tabs behind.
			SetupBuilder();

			var mainTabbedPage = new TabbedPage();
			var productTabbedPage = CreateBasicTabbedPage(pages: new[]
			{
				new ContentPage() { Title = "Product Tab 1" },
				new ContentPage() { Title = "Product Tab 2" }
			});
			var navPage = new NavigationPage(mainTabbedPage);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async (handler) =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);

				await navPage.PushAsync(productTabbedPage);
				productTabbedPage.CurrentPage = productTabbedPage.Children[1];
				await navPage.PopAsync();

				var items = (navView.MenuItemsSource as IEnumerable<NavigationViewItemViewModel>).ToList();
				Assert.Empty(items);
				Assert.Null(navView.SelectedItem);
			});
		}

		[Fact(DisplayName = "Issue 26214 - Disconnect Then Pop Restores Tabs")]
		public async Task DisconnectThenPopRestoresTabs()
		{
			// If the pushed page's handler is torn down before the pop (order
			// variation), the pop's Appearing pass must still restore this page's tabs.
			SetupBuilder();

			var mainTabbedPage = CreateBasicTabbedPage(pages: new[]
			{
				new ContentPage() { Title = "Home Tab 1" },
				new ContentPage() { Title = "Home Tab 2" }
			});
			var productTabbedPage = CreateBasicTabbedPage(pages: new[]
			{
				new ContentPage() { Title = "Product Tab 1" },
				new ContentPage() { Title = "Product Tab 2" }
			});
			var navPage = new NavigationPage(mainTabbedPage);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async (handler) =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);

				await navPage.PushAsync(productTabbedPage);
				productTabbedPage.CurrentPage = productTabbedPage.Children[1];

				((IElementHandler)productTabbedPage.Handler).DisconnectHandler();
				Assert.Null(navView.SelectedItem);

				await navPage.PopAsync();

				var items = (navView.MenuItemsSource as IEnumerable<NavigationViewItemViewModel>).ToList();
				Assert.Equal(mainTabbedPage.Children.Count, items.Count);
				Assert.All(items, item => Assert.Contains(item.Data, mainTabbedPage.Children));
				Assert.Equal(mainTabbedPage.CurrentPage, (navView.SelectedItem as NavigationViewItemViewModel)?.Data);
			});
		}
	}
}
