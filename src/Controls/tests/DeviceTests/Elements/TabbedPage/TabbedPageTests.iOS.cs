using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using CoreAnimation;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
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
	[Category(TestCategory.TabbedPage)]
	public partial class TabbedPageTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SelectingNativeMoreRowUpdatesCurrentPage(bool useNavigationPage)
		{
			if (UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Phone)
				return;

			SetupBuilder();
			var content = new ContentPage { Title = "Overflow" };
			Page overflow = useNavigationPage ? new NavigationPage(content) { Title = "Overflow" } : content;
			var pages = Enumerable.Range(1, 5).Select(i => (Page)new ContentPage { Title = $"Tab {i}" }).Append(overflow);
			var tabbedPage = CreateBasicTabbedPage(pages: pages);
			var navigatedTo = 0;
			overflow.NavigatedTo += (_, _) => navigatedTo++;

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabbedPage), async _ =>
			{
				await OnLoadedAsync(tabbedPage.Children[0]);
				var tabBar = Assert.IsAssignableFrom<UITabBarController>(((IPlatformViewHandler)tabbedPage.Handler).ViewController);
				await SelectNativeMoreRowAsync(tabBar, 1);

				await AssertEventually(() => tabbedPage.CurrentPage == overflow);
				Assert.Equal(1, navigatedTo);

				if (overflow is NavigationPage navigationPage)
				{
					var detail = new ContentPage { Title = "Detail" };
					var detailNavigatedTo = 0;
					detail.NavigatedTo += (_, _) => detailNavigatedTo++;

					await navigationPage.PushAsync(detail).WaitAsync(TimeSpan.FromSeconds(10));

					Assert.Same(detail, navigationPage.CurrentPage);
					Assert.Same(navigationPage, tabbedPage.CurrentPage);
					Assert.Equal(1, detailNavigatedTo);
					Assert.Equal(1, navigatedTo);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SelectingNativeMoreRowRestoresNativeSelectionAfterReentrantCurrentPageChange(bool useNavigationPage)
		{
			if (UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Phone)
				return;

			SetupBuilder();
			var content = new ContentPage { Title = "Overflow" };
			Page overflow = useNavigationPage ? new NavigationPage(content) { Title = "Overflow" } : content;
			var pages = Enumerable.Range(1, 5).Select(i => (Page)new ContentPage { Title = $"Tab {i}" }).Append(overflow);
			var tabbedPage = CreateBasicTabbedPage(pages: pages);
			var initial = tabbedPage.Children[0];
			var direct = tabbedPage.Children[1];
			var navigatedTo = 0;
			overflow.NavigatedTo += (_, _) => navigatedTo++;

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabbedPage), async _ =>
			{
				await OnLoadedAsync(initial);
				var tabBar = Assert.IsAssignableFrom<UITabBarController>(
					((IPlatformViewHandler)tabbedPage.Handler).ViewController);
				var directController = ((IPlatformViewHandler)direct.Handler).ViewController;
				var overflowController = tabBar.ViewControllers[5];
				Assert.Same(initial, tabbedPage.CurrentPage);
				UIViewController reentrantSelection = null;
				initial.NavigatingFrom += (_, e) =>
				{
					if (e.DestinationPage == overflow)
					{
						tabbedPage.CurrentPage = direct;
						reentrantSelection = tabBar.SelectedViewController;
					}
				};

				await SelectNativeMoreRowAsync(tabBar, 1);

				await AssertEventually(() => navigatedTo > 0);
				Assert.Same(directController, reentrantSelection);
				Assert.Same(overflow, tabbedPage.CurrentPage);
				Assert.True(tabBar.SelectedViewController == overflowController ||
					(tabBar.SelectedViewController == tabBar.MoreNavigationController &&
						tabBar.MoreNavigationController.TopViewController == overflowController));
				Assert.Equal(1, navigatedTo);
			});
		}

		[Fact]
		public async Task SelectingNativeMoreRowRestoresSelectionAfterMoreTopChanges()
		{
			if (UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Phone)
				return;

			SetupBuilder();
			var overflow = new ContentPage { Title = "Overflow" };
			var otherOverflow = new ContentPage { Title = "Other overflow" };
			var pages = Enumerable.Range(1, 5).Select(i => (Page)new ContentPage { Title = $"Tab {i}" })
				.Append(overflow).Append(otherOverflow);
			var tabbedPage = CreateBasicTabbedPage(pages: pages);
			var initial = tabbedPage.Children[0];

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabbedPage), async _ =>
			{
				await OnLoadedAsync(initial);
				var tabBar = Assert.IsAssignableFrom<UITabBarController>(
					((IPlatformViewHandler)tabbedPage.Handler).ViewController);
				var overflowController = tabBar.ViewControllers[5];
				var otherOverflowController = tabBar.ViewControllers[6];
				var more = tabBar.MoreNavigationController;
				Assert.Same(initial, tabbedPage.CurrentPage);

				(UIViewController Selected, UIViewController Top) beforeChange = default;
				(UIViewController Selected, UIViewController Top) afterChange = default;
				bool changedTop = false;
				initial.NavigatingFrom += (_, e) =>
				{
					if (e.DestinationPage != overflow || changedTop)
						return;

					changedTop = true;
					var root = more.ViewControllers[0];
					beforeChange = (tabBar.SelectedViewController, more.TopViewController);
					if (tabBar.SelectedViewController != more)
						tabBar.SelectedViewController = more;
					more.SetViewControllers(new[] { root, otherOverflowController }, false);

					afterChange = (tabBar.SelectedViewController, more.TopViewController);
				};

				// Capture selection before UIKit can process any later appearance callbacks.
				(UIViewController Selected, UIViewController Top) atNavigatedTo = default;
				var navigatedTo = 0;
				overflow.NavigatedTo += (_, _) =>
				{
					atNavigatedTo = (tabBar.SelectedViewController, more.TopViewController);
					navigatedTo++;
				};

				await SelectNativeMoreRowAsync(tabBar, 1);
				await AssertEventually(() => navigatedTo > 0);

				Assert.True(changedTop, "NavigatingFrom should change the More stack's top controller.");
				Assert.True((beforeChange.Selected == more || beforeChange.Selected == overflowController) &&
					beforeChange.Top == overflowController, "The target overflow tab should initially be selected.");
				Assert.True((afterChange.Selected == more || afterChange.Selected == otherOverflowController) &&
					afterChange.Top == otherOverflowController, "The other overflow tab should be selected reentrantly.");
				Assert.Same(overflow, tabbedPage.CurrentPage);
				Assert.True(atNavigatedTo.Selected == overflowController ||
					(atNavigatedTo.Selected == more && atNavigatedTo.Top == overflowController),
					"The overflow tab should be selected natively when NavigatedTo fires.");
				Assert.Equal(1, navigatedTo);
			});
		}

		[Fact]
		public async Task OverflowNavigationPagePreservesDetailThroughTabAndHandlerChanges()
		{
			if (UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Phone)
				return;

			SetupBuilder();
			var root = new ContentPage();
			var detail = new ContentPage();
			var navigationPage = new NavigationPage(root) { Title = "Navigation" };
			var tabbedPage = CreateBasicTabbedPage(pages: Enumerable.Range(1, 4)
				.Select(i => (Page)new ContentPage { Title = $"Tab {i}" }).Append(navigationPage));
			var first = tabbedPage.Children[0];
			tabbedPage.CurrentPage = navigationPage;
			var window = new Window(tabbedPage);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async _ =>
			{
				await OnLoadedAsync(root);
				var oldHandler = (IPlatformViewHandler)tabbedPage.Handler;
				var tabBar = Assert.IsAssignableFrom<UITabBarController>(oldHandler.ViewController);
				var navigation = GetNavigationController();
				Assert.Same(navigation, tabBar.ViewControllers[4]);

				await navigationPage.PushAsync(detail, false).WaitAsync(TimeSpan.FromSeconds(10));
				await OnLoadedAsync(detail);
				tabbedPage.CurrentPage = first;
				await OnLoadedAsync(first);
				tabbedPage.Children.Add(new ContentPage { Title = "Tab 6" });
				var firstWrapper = AssertWrapped(tabBar);
				await SelectAndAssertDetail(tabBar, firstWrapper);

				tabbedPage.CurrentPage = first;
				await OnLoadedAsync(first);
				tabbedPage.Children.Remove(navigationPage);
				Assert.Empty(firstWrapper.ChildViewControllers);
				Assert.DoesNotContain(firstWrapper, tabBar.ViewControllers);
				tabbedPage.Children.Insert(4, navigationPage);
				Assert.Same(first, tabbedPage.CurrentPage);
				var secondWrapper = AssertWrapped(tabBar);
				Assert.NotSame(firstWrapper, secondWrapper);
				await SelectAndAssertDetail(tabBar, secondWrapper);

				tabbedPage.CurrentPage = first;
				await OnLoadedAsync(first);
				window.Page = new ContentPage();
				tabbedPage.Handler?.DisconnectHandler();
				Assert.Null(tabbedPage.Handler);
				Assert.Empty(secondWrapper.ChildViewControllers);

				window.Page = tabbedPage;
				await OnLoadedAsync(first);
				Assert.NotSame(oldHandler, tabbedPage.Handler);
				Assert.Same(first, tabbedPage.CurrentPage);
				var reattachedTabBar = Assert.IsAssignableFrom<UITabBarController>(
					((IPlatformViewHandler)tabbedPage.Handler).ViewController);
				var reattachedWrapper = AssertWrapped(reattachedTabBar);
				Assert.NotSame(secondWrapper, reattachedWrapper);
				await SelectAndAssertDetail(reattachedTabBar, reattachedWrapper);
			});

			UINavigationController GetNavigationController() => Assert.IsAssignableFrom<UINavigationController>(
				((IPlatformViewHandler)navigationPage.Handler).ViewController);

			UIViewController AssertWrapped(UITabBarController tabBar)
			{
				var navigation = GetNavigationController();
				var controllers = tabBar.ViewControllers;
				Assert.Equal(6, controllers.Length);
				var wrapper = controllers[4];
				Assert.NotSame(navigation, wrapper);
				Assert.Same(navigation, Assert.Single(wrapper.ChildViewControllers));
				Assert.Same(wrapper, navigation.ParentViewController);
				return wrapper;
			}

			async Task SelectAndAssertDetail(UITabBarController tabBar, UIViewController wrapper)
			{
				await SelectNativeMoreRowAsync(tabBar, 0);
				await AssertEventually(() => tabbedPage.CurrentPage == navigationPage);
				await OnLoadedAsync(detail);
				Assert.Same(wrapper, tabBar.MoreNavigationController.TopViewController);
				Assert.Same(detail, navigationPage.CurrentPage);
				Assert.Collection(navigationPage.Navigation.NavigationStack,
					page => Assert.Same(root, page),
					page => Assert.Same(detail, page));
			}
		}

		internal static async Task SelectNativeMoreRowAsync(UITabBarController tabBar, int index)
		{
			var more = tabBar.MoreNavigationController;
			tabBar.SelectedViewController = more;
			if (more.ViewControllers.Length > 1)
				more.PopToRootViewController(false);
			await AssertEventually(() => more.TopViewController?.View is UITableView { Window: not null });
			var table = Assert.IsAssignableFrom<UITableView>(more.TopViewController.View);

			var selectionDelegate = Assert.IsAssignableFrom<NSObject>(table.WeakDelegate);
			using var row = NSIndexPath.FromRowSection(index, 0);
			const string selectRow = "tableView:didSelectRowAtIndexPath:";
			Assert.True(selectionDelegate.RespondsToSelector(new Selector(selectRow)));
			// SAFETY: UIKit supplied the live delegate and table; the checked selector takes two objects and returns void.
			unsafe
			{
				SelectNativeMoreRow(selectionDelegate.Handle, Selector.GetHandle(selectRow), table.Handle, row.Handle);
			}
			GC.KeepAlive(selectionDelegate);
			GC.KeepAlive(table);
			GC.KeepAlive(row);
		}

		/// <safety>
		/// The receiver must implement the selector with two live Objective-C object arguments and a void return.
		/// </safety>
		[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
		static unsafe extern void SelectNativeMoreRow(NativeHandle receiver, IntPtr selector, NativeHandle table, NativeHandle row);

		[Fact]
		public async Task InactiveMorePageAppearanceDoesNotChangeCurrentPage()
		{
			if (UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Phone)
				return;

			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var overflow = new ContentPage { Title = "Overflow" };
				var pages = Enumerable.Range(1, 6).Select(i => (Page)new ContentPage { Title = $"Tab {i}" }).Append(overflow);
				var tabbedPage = CreateBasicTabbedPage(pages: pages);
				var handler = Assert.IsAssignableFrom<IPlatformViewHandler>(tabbedPage.ToHandler(MauiContext));
				var tabBar = Assert.IsAssignableFrom<UITabBarController>(handler.ViewController);
				var originalControllers = tabBar.ViewControllers;
				UINavigationController more = null;
				PageViewController overflowController = null;
				try
				{
					var activePage = tabbedPage.Children[0];
					var activeController = Assert.IsAssignableFrom<IPlatformViewHandler>(activePage.Handler).ViewController;
					overflowController = Assert.IsAssignableFrom<PageViewController>(
						Assert.IsAssignableFrom<IPlatformViewHandler>(overflow.Handler).ViewController);
					Assert.Same(overflow, overflowController.CurrentView);
					Assert.Same(tabbedPage, ((IElement)overflow).Parent);

					// Keep More available, but remove the overflow controller from the native tab list
					// before putting it on the More stack. The MAUI page remains a child of TabbedPage.
					tabBar.ViewControllers = originalControllers.Where(controller => controller != overflowController).ToArray();
					tabBar.SelectedViewController = activeController;
					more = tabBar.MoreNavigationController;
					more.PushViewController(overflowController, false);

					Assert.Same(activePage, tabbedPage.CurrentPage);
					Assert.Same(activeController, tabBar.SelectedViewController);
					Assert.Same(overflowController, more.TopViewController);

					var navigatingFrom = 0;
					var navigatedFrom = 0;
					var navigatedTo = 0;
					activePage.NavigatingFrom += (_, _) => navigatingFrom++;
					activePage.NavigatedFrom += (_, _) => navigatedFrom++;
					overflow.NavigatedTo += (_, _) => navigatedTo++;

					overflowController.ViewDidAppear(false);

					Assert.Same(activePage, tabbedPage.CurrentPage);
					Assert.Same(activeController, tabBar.SelectedViewController);
					Assert.Equal(0, navigatingFrom);
					Assert.Equal(0, navigatedFrom);
					Assert.Equal(0, navigatedTo);
				}
				finally
				{
					if (more is not null && more.TopViewController == overflowController)
						more.PopViewController(false);
					tabBar.ViewControllers = originalControllers;
					tabbedPage.Handler = null;
					if (handler is TabbedRenderer renderer)
						renderer.Dispose();
				}
			});
		}

		[Fact]
		public async Task StaleMorePageAppearanceDoesNotChangeCurrentPage()
		{
			if (UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Phone)
				return;

			SetupBuilder();
			var stalePage = new ContentPage { Title = "Stale overflow" };
			var activePage = new ContentPage { Title = "Active overflow" };
			var pages = Enumerable.Range(1, 5).Select(i => (Page)new ContentPage { Title = $"Tab {i}" })
				.Append(stalePage).Append(activePage);
			var tabbedPage = CreateBasicTabbedPage(pages: pages);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabbedPage), async _ =>
			{
				await OnLoadedAsync(tabbedPage.Children[0]);
				var tabBar = Assert.IsAssignableFrom<UITabBarController>(
					((IPlatformViewHandler)tabbedPage.Handler).ViewController);
				var originalControllers = tabBar.ViewControllers;
				var activeController = ((IPlatformViewHandler)activePage.Handler).ViewController;
				UIViewController[] originalMoreStack = null;
				try
				{
					var staleController = Assert.IsAssignableFrom<PageViewController>(
						((IPlatformViewHandler)stalePage.Handler).ViewController);
					Assert.Same(stalePage, staleController.CurrentView);
					Assert.Same(tabbedPage, ((IElement)stalePage).Parent);

					// Keep More available but give it exclusive native ownership of the active controller.
					tabBar.ViewControllers = originalControllers.Where(controller => controller != activeController).ToArray();
					var more = tabBar.MoreNavigationController;
					tabBar.SelectedViewController = more;
					originalMoreStack = more.ViewControllers;
					more.SetViewControllers(new[] { originalMoreStack[0], activeController }, false);
					tabbedPage.CurrentPage = activePage;

					Assert.Same(more, tabBar.SelectedViewController);
					Assert.Same(activeController, more.TopViewController);
					Assert.Same(activePage, tabbedPage.CurrentPage);

					var navigatingFrom = 0;
					var navigatedFrom = 0;
					var staleNavigatedTo = 0;
					var activeNavigatedTo = 0;
					activePage.NavigatingFrom += (_, _) => navigatingFrom++;
					activePage.NavigatedFrom += (_, _) => navigatedFrom++;
					stalePage.NavigatedTo += (_, _) => staleNavigatedTo++;
					activePage.NavigatedTo += (_, _) => activeNavigatedTo++;

					staleController.ViewDidAppear(false);

					Assert.Same(activePage, tabbedPage.CurrentPage);
					Assert.Same(more, tabBar.SelectedViewController);
					Assert.Same(activeController, more.TopViewController);
					Assert.Equal(0, navigatingFrom);
					Assert.Equal(0, navigatedFrom);
					Assert.Equal(0, staleNavigatedTo);
					Assert.Equal(0, activeNavigatedTo);
				}
				finally
				{
					if (originalMoreStack is not null)
						tabBar.MoreNavigationController.SetViewControllers(originalMoreStack, false);
					tabBar.ViewControllers = originalControllers;
				}
			});
		}

		[Fact]
		public async Task WrappedMoreNavigationPageUsesReplacementTabBarItem()
		{
			if (UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Phone)
				return;

			SetupBuilder();
			var navigationPage = new NavigationPage(new ContentPage()) { Title = "Overflow" };
			var pages = Enumerable.Range(1, 5).Select(i => (Page)new ContentPage { Title = $"Tab {i}" })
				.Append(navigationPage);
			var tabbedPage = CreateBasicTabbedPage(pages: pages);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabbedPage), async _ =>
			{
				await OnLoadedAsync(tabbedPage.Children[0]);
				var tabBar = Assert.IsAssignableFrom<UITabBarController>(
					((IPlatformViewHandler)tabbedPage.Handler).ViewController);
				var navigation = Assert.IsAssignableFrom<UINavigationController>(
					((IPlatformViewHandler)navigationPage.Handler).ViewController);
				var wrapper = tabBar.ViewControllers[5];
				Assert.Same(navigation, Assert.Single(wrapper.ChildViewControllers));
				await AssertEventually(() => navigation.TabBarItem?.Title == "Overflow");
				var originalItem = navigation.TabBarItem;
				Assert.Same(originalItem, wrapper.TabBarItem);

				navigationPage.Title = "Renamed overflow";

				await AssertEventually(() => navigation.TabBarItem?.Title == "Renamed overflow");
				var replacementItem = navigation.TabBarItem;
				Assert.NotSame(originalItem, replacementItem);
				Assert.Same(wrapper, tabBar.ViewControllers[5]);
				Assert.Same(replacementItem, wrapper.TabBarItem);
				Assert.Equal("Renamed overflow", wrapper.TabBarItem.Title);
			});
		}

		[Fact]
		public async Task ReattachingTabbedPageLeavesMoreNavigationDelegatesUntouched()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var tabbedPage = CreateBasicTabbedPage();
				var firstHandler = Assert.IsAssignableFrom<IPlatformViewHandler>(tabbedPage.ToHandler(MauiContext));
				var firstController = Assert.IsAssignableFrom<UITabBarController>(firstHandler.ViewController);
				var firstMore = firstController.MoreNavigationController;
				using var firstDelegate = new UINavigationControllerDelegate();
				firstMore.Delegate = firstDelegate;

				Detach(firstHandler);
				Assert.Same(firstDelegate, firstMore.Delegate);

				var secondHandler = Assert.IsAssignableFrom<IPlatformViewHandler>(tabbedPage.ToHandler(MauiContext));
				var secondController = Assert.IsAssignableFrom<UITabBarController>(secondHandler.ViewController);
				var secondMore = secondController.MoreNavigationController;
				using var secondDelegate = new UINavigationControllerDelegate();
				try
				{
					secondMore.Delegate = secondDelegate;
					Assert.Same(firstDelegate, firstMore.Delegate);
				}
				finally
				{
					Detach(secondHandler);
				}
				Assert.Same(secondDelegate, secondMore.Delegate);

				void Detach(IPlatformViewHandler handler)
				{
					tabbedPage.Handler = null;
					if (handler is TabbedRenderer renderer)
						renderer.Dispose();
				}
			});
		}

		[Fact(DisplayName = "TabbedPage BarBackground gradient persists after iOS 15 appearance update")]
		public async Task BarBackgroundGradientPersistsAfteriOS15AppearanceUpdate()
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(15) && !OperatingSystem.IsMacCatalystVersionAtLeast(15))
				return;

			SetupBuilder();
			var tabbedPage = CreateBasicTabbedPage();
			tabbedPage.BarBackground = new LinearGradientBrush(
				new GradientStopCollection
				{
					new GradientStop(Colors.Red, 0),
					new GradientStop(Colors.Blue, 1)
				},
				new Point(0, 0),
				new Point(1, 1));
			tabbedPage.SelectedTabColor = Colors.Green;

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabbedPage), handler =>
			{
				Assert.Single(GetTabBar(tabbedPage).Layer.Sublayers.OfType<CAGradientLayer>());

				tabbedPage.BarTextColor = Colors.Green;

				Assert.Single(GetTabBar(tabbedPage).Layer.Sublayers.OfType<CAGradientLayer>());

				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task GradientGeometryChangesUpdateNativeAppearance()
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(15) && !OperatingSystem.IsMacCatalystVersionAtLeast(15))
				return;

			SetupBuilder();
			var tabbedPage = CreateBasicTabbedPage();
			var gradient = new LinearGradientBrush(
				new GradientStopCollection
				{
					new GradientStop(Colors.Red, 0),
					new GradientStop(Colors.Blue, 1)
				},
				new Point(0, 0),
				new Point(1, 1));
			tabbedPage.BarBackground = gradient;

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabbedPage), handler =>
			{
				var tabBar = GetTabBar(tabbedPage);
				gradient.StartPoint = new Point(0.25, 0.5);
				gradient.EndPoint = new Point(0.75, 0);

				var layer = Assert.Single(tabBar.Layer.Sublayers.OfType<CAGradientLayer>());
				Assert.Equal(0.25, (double)layer.StartPoint.X);
				Assert.Equal(0.5, (double)layer.StartPoint.Y);
				Assert.Equal(0.75, (double)layer.EndPoint.X);
				Assert.Equal(0, (double)layer.EndPoint.Y);
				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task SolidBarBackgroundColorChangesUpdateNativeAppearance()
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(15) && !OperatingSystem.IsMacCatalystVersionAtLeast(15))
				return;

			SetupBuilder();
			var tabbedPage = CreateBasicTabbedPage();
			var original = new SolidColorBrush(Colors.Red);
			tabbedPage.BarBackground = original;

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabbedPage), handler =>
			{
				var tabBar = GetTabBar(tabbedPage);
				Assert.True(ColorComparison.ARGBEquivalent(Colors.Red.ToPlatform(), tabBar.BackgroundColor));

				original.Color = Colors.Blue;
				Assert.True(ColorComparison.ARGBEquivalent(Colors.Blue.ToPlatform(), tabBar.StandardAppearance.BackgroundColor));
				Assert.True(ColorComparison.ARGBEquivalent(Colors.Blue.ToPlatform(), tabBar.BackgroundColor));

				var replacement = new SolidColorBrush(Colors.Green);
				tabbedPage.BarBackground = replacement;
				original.Color = Colors.Yellow;
				Assert.True(ColorComparison.ARGBEquivalent(Colors.Green.ToPlatform(), tabBar.BackgroundColor));

				replacement.Color = Colors.Purple;
				Assert.True(ColorComparison.ARGBEquivalent(Colors.Purple.ToPlatform(), tabBar.BackgroundColor));

				tabbedPage.BarBackground = null;
				replacement.Color = Colors.Red;
				Assert.Null(tabBar.BackgroundColor);
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task UnsupportedBarBackgroundFallsBackToColor(bool customGradient, bool hasBackgroundColor)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(15) && !OperatingSystem.IsMacCatalystVersionAtLeast(15))
				return;

			SetupBuilder();
			var tabbedPage = CreateBasicTabbedPage();
			tabbedPage.BarBackground = customGradient
				? new UnsupportedGradientBrush
				{
					GradientStops = new GradientStopCollection
					{
						new GradientStop(Colors.Red, 0),
						new GradientStop(Colors.Blue, 1)
					}
				}
				: new ImageBrush(ImageSource.FromFile("background.png"));
			if (hasBackgroundColor)
				tabbedPage.BarBackgroundColor = Colors.Blue;

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabbedPage), handler =>
			{
				var tabBar = GetTabBar(tabbedPage);
				var expectedColor = hasBackgroundColor ? Colors.Blue.ToPlatform() : null;
				Assert.True(ColorComparison.ARGBEquivalent(expectedColor, tabBar.StandardAppearance.BackgroundColor));
				Assert.Null(tabBar.BackgroundColor);
				return Task.CompletedTask;
			});
		}

		sealed class UnsupportedGradientBrush : GradientBrush
		{
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LegacyBarBackgroundColorPreservesNativeViewBackground(bool afterGradient)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(15) && !OperatingSystem.IsMacCatalystVersionAtLeast(15))
				return;

			SetupBuilder();
			var tabbedPage = CreateBasicTabbedPage();
			tabbedPage.BarBackgroundColor = Colors.Blue;
			if (afterGradient)
			{
				tabbedPage.BarBackground = new LinearGradientBrush(
					new GradientStopCollection
					{
						new GradientStop(Colors.Red, 0),
						new GradientStop(Colors.Blue, 1)
					},
					new Point(0, 0),
					new Point(1, 1));
			}

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabbedPage), handler =>
			{
				var tabBar = GetTabBar(tabbedPage);
				tabbedPage.BarBackground = null;

				Assert.True(ColorComparison.ARGBEquivalent(Colors.Blue.ToPlatform(), tabBar.StandardAppearance.BackgroundColor));
				Assert.Null(tabBar.BackgroundColor);
				Assert.DoesNotContain(tabBar.Layer.Sublayers ?? Array.Empty<CALayer>(), layer => layer is CAGradientLayer);
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task BarBackgroundTransitionRemovesGradientAndRestoresEffect(bool useSolidBackground)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(15) && !OperatingSystem.IsMacCatalystVersionAtLeast(15))
				return;

			SetupBuilder();
			var tabbedPage = CreateBasicTabbedPage();
			tabbedPage.BarBackground = new LinearGradientBrush(
				new GradientStopCollection
				{
					new GradientStop(Colors.Red, 0),
					new GradientStop(Colors.Blue, 1)
				},
				new Point(0, 0),
				new Point(1, 1));

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabbedPage), handler =>
			{
				var tabBar = GetTabBar(tabbedPage);
				Assert.Single(tabBar.Layer.Sublayers.OfType<CAGradientLayer>());

				tabbedPage.BarBackground = useSolidBackground ? new SolidColorBrush(Colors.Green) : null;

				using var defaultAppearance = new UITabBarAppearance();
				defaultAppearance.ConfigureWithDefaultBackground();
				Assert.Equal(defaultAppearance.BackgroundEffect?.GetType(), tabBar.StandardAppearance.BackgroundEffect?.GetType());
				Assert.True(ColorComparison.ARGBEquivalent(useSolidBackground ? Colors.Green.ToPlatform() : null, tabBar.BackgroundColor));
				Assert.DoesNotContain(tabBar.Layer.Sublayers, layer => layer is CAGradientLayer);
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TabBarBackgroundEffectIsRestoredAfterGradient(bool useSolidBackground)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(15) && !OperatingSystem.IsMacCatalystVersionAtLeast(15))
				return;

			await InvokeOnMainThreadAsync(() =>
			{
				using var tabBar = new UITabBar();
				using var defaultAppearance = new UITabBarAppearance();
				defaultAppearance.ConfigureWithDefaultBackground();
				UITabBarAppearance appearance = null;

				try
				{
					Paint gradient = new LinearGradientBrush(
						new GradientStopCollection
						{
							new GradientStop(Colors.Red, 0),
							new GradientStop(Colors.Blue, 1)
						},
						new Point(0, 0),
						new Point(1, 1));

					tabBar.UpdateiOS15TabBarAppearance(ref appearance, null, null, null, null, gradient, null, null);
					Assert.Null(appearance.BackgroundEffect);

					Paint background = useSolidBackground ? new SolidPaint(Colors.Green) : null;
					tabBar.UpdateiOS15TabBarAppearance(ref appearance, null, null, null, null, background, null, null);

					Assert.Equal(defaultAppearance.BackgroundEffect?.GetType(), appearance.BackgroundEffect?.GetType());
					Assert.True(ColorComparison.ARGBEquivalent(useSolidBackground ? Colors.Green.ToPlatform() : null, tabBar.BackgroundColor));
					Assert.DoesNotContain(tabBar.Layer.Sublayers ?? Array.Empty<CALayer>(), layer => layer is CAGradientLayer);
				}
				finally
				{
					appearance?.Dispose();
				}
			});
		}

		[Fact]
		public async Task BadgePropertiesUpdateNativeTabBarItem()
		{
			SetupBuilder(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<TabbedPage, Microsoft.Maui.Handlers.TabbedViewHandler>();
				});
			});

			var firstPage = new ContentPage { Title = "First" };
			var secondPage = new ContentPage { Title = "Second" };
			TabbedPage.SetBadgeText(firstPage, "7");
			TabbedPage.SetBadgeColor(firstPage, Colors.Blue);
			TabbedPage.SetBadgeTextColor(firstPage, Colors.Yellow);

			var tabbedPage = CreateBasicTabbedPage(pages: new[] { firstPage, secondPage });

			await CreateHandlerAndAddToWindow<Microsoft.Maui.Handlers.TabbedViewHandler>(tabbedPage, async handler =>
			{
				await OnLoadedAsync(firstPage);
				UITabBarItem GetFirstTabBarItem() => handler.Manager?.TabBar?.Items?.FirstOrDefault();

				await AssertEventually(() => GetFirstTabBarItem()?.BadgeValue == "7");
				var tabBarItem = GetFirstTabBarItem();
				Assert.True(ColorComparison.ARGBEquivalent(Colors.Blue.ToPlatform(), tabBarItem.BadgeColor));
				AssertBadgeTextColor(tabBarItem, Colors.Yellow);

				TabbedPage.SetBadgeText(firstPage, "");
				await AssertEventually(() => GetFirstTabBarItem()?.BadgeValue == "");

				TabbedPage.SetBadgeText(firstPage, "New");
				TabbedPage.SetBadgeColor(firstPage, Colors.Orange);
				TabbedPage.SetBadgeTextColor(firstPage, Colors.Black);
				await AssertEventually(() =>
					GetFirstTabBarItem()?.BadgeValue == "New" &&
					ColorComparison.ARGBEquivalent(Colors.Orange.ToPlatform(), GetFirstTabBarItem().BadgeColor));
				tabBarItem = GetFirstTabBarItem();
				AssertBadgeTextColor(tabBarItem, Colors.Black);

				firstPage.ClearValue(TabbedPage.BadgeColorProperty);
				firstPage.ClearValue(TabbedPage.BadgeTextColorProperty);
				await AssertEventually(() =>
					GetFirstTabBarItem() is { } item &&
					item.BadgeColor is null &&
					item.GetBadgeTextAttributes(UIControlState.Normal)?.ForegroundColor is null);

				TabbedPage.SetBadgeText(firstPage, null);
				await AssertEventually(() =>
					GetFirstTabBarItem() is { } item &&
					item.BadgeValue is null);
			});
		}

		[Fact]
		public async Task BadgeTextUpdatePreservesNativeBadgeAppearance()
		{
			SetupBuilder(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<TabbedPage, Microsoft.Maui.Handlers.TabbedViewHandler>();
				});
			});

			var firstPage = new ContentPage { Title = "First" };
			TabbedPage.SetBadgeText(firstPage, "1");
			var tabbedPage = CreateBasicTabbedPage(pages: new[] { firstPage });

			await CreateHandlerAndAddToWindow<Microsoft.Maui.Handlers.TabbedViewHandler>(tabbedPage, async handler =>
			{
				await OnLoadedAsync(firstPage);
				var tabBarItem = handler.Manager?.TabBar?.Items?.FirstOrDefault();
				Assert.NotNull(tabBarItem);

				var attributes = new UIStringAttributes { ForegroundColor = Colors.Green.ToPlatform() };
				tabBarItem.BadgeColor = Colors.Purple.ToPlatform();
				tabBarItem.SetBadgeTextAttributes(attributes, UIControlState.Normal);

				TabbedPage.SetBadgeText(firstPage, "2");

				await AssertEventually(() => tabBarItem.BadgeValue == "2");
				Assert.True(ColorComparison.ARGBEquivalent(Colors.Purple.ToPlatform(), tabBarItem.BadgeColor));
				Assert.True(ColorComparison.ARGBEquivalent(
					Colors.Green.ToPlatform(),
					tabBarItem.GetBadgeTextAttributes(UIControlState.Normal)?.ForegroundColor));
			});
		}

		static void AssertBadgeTextColor(UITabBarItem tabBarItem, Color expected)
		{
			Assert.True(ColorComparison.ARGBEquivalent(
				expected.ToPlatform(),
				tabBarItem.GetBadgeTextAttributes(UIControlState.Normal)?.ForegroundColor));
			Assert.True(ColorComparison.ARGBEquivalent(
				expected.ToPlatform(),
				tabBarItem.GetBadgeTextAttributes(UIControlState.Selected)?.ForegroundColor));
			Assert.True(ColorComparison.ARGBEquivalent(
				expected.ToPlatform(),
				tabBarItem.GetBadgeTextAttributes(UIControlState.Disabled)?.ForegroundColor));
			Assert.True(ColorComparison.ARGBEquivalent(
				expected.ToPlatform(),
				tabBarItem.GetBadgeTextAttributes(UIControlState.Focused)?.ForegroundColor));
		}

		UITabBar GetTabBar(TabbedPage tabbedPage)
		{
			var handler = Assert.IsAssignableFrom<IPlatformViewHandler>(tabbedPage.Handler);
			var controller = Assert.IsAssignableFrom<UITabBarController>(handler.ViewController);
			return controller.TabBar;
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
					GetTabBar(tabbedPage),
					tabText, iconColor, MauiContext);
			}
			else
			{
				await AssertionExtensions.AssertTabItemIconDoesNotContainColor(
					GetTabBar(tabbedPage),
					tabText, iconColor, MauiContext);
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
					GetTabBar(tabbedPage),
					tabText, iconColor, MauiContext);
			}
			else
			{
				await AssertionExtensions.AssertTabItemTextDoesNotContainColor(
					GetTabBar(tabbedPage),
					tabText, iconColor, MauiContext);
			}
		}

		[Theory("Handler: Tab switch fires Appearing/Disappearing on NavigationPage content")]
		[ClassData(typeof(TabbedPagePivots))]
		public async Task Handler_TabSwitchFiresAppearingDisappearing(bool bottomTabs, bool isSmoothScrollEnabled)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler(typeof(VerticalStackLayout), typeof(LayoutHandler));
					handlers.AddHandler(typeof(Toolbar), typeof(ToolbarHandler));
					handlers.AddHandler(typeof(Button), typeof(ButtonHandler));
					handlers.AddHandler<Page, PageHandler>();
					handlers.AddHandler<Label, LabelHandler>();
					RegisterTabbedPageHandler(handlers);
					handlers.AddHandler(typeof(NavigationPage), typeof(NavigationViewHandler));
				});
			});

			var page1Content = new ContentPage { Title = "Tab1 Content", Content = new Label { Text = "Tab 1" } };
			var page2Content = new ContentPage { Title = "Tab2 Content", Content = new Label { Text = "Tab 2" } };
			var navPage1 = new NavigationPage(page1Content) { Title = "Tab 1" };
			var navPage2 = new NavigationPage(page2Content) { Title = "Tab 2" };

			bool page1Appeared = false;
			bool page1Disappeared = false;
			bool page2Appeared = false;
			bool page2Disappeared = false;

			page1Content.Appearing += (_, _) => page1Appeared = true;
			page1Content.Disappearing += (_, _) => page1Disappeared = true;
			page2Content.Appearing += (_, _) => page2Appeared = true;
			page2Content.Disappearing += (_, _) => page2Disappeared = true;

			var tabbedPage = CreateBasicTabbedPage(bottomTabs, isSmoothScrollEnabled, new Page[] { navPage1, navPage2 });

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabbedPage), async (handler) =>
			{
				// Tab 1 is initially selected — its content should have appeared
				await OnNavigatedToAsync(page1Content);
				Assert.True(page1Appeared, "Tab1 content should have appeared on initial load");

				// Switch to Tab 2
				page1Disappeared = false;
				page2Appeared = false;
				tabbedPage.CurrentPage = navPage2;
				await OnNavigatedToAsync(page2Content);
				await AssertEventually(() => page1Disappeared && page2Appeared);

				Assert.True(page1Disappeared, "Tab1 content should have disappeared after switching to Tab2");
				Assert.True(page2Appeared, "Tab2 content should have appeared after switching to Tab2");

				// Switch back to Tab 1
				page1Appeared = false;
				page2Disappeared = false;
				tabbedPage.CurrentPage = navPage1;
				await OnNavigatedToAsync(page1Content);
				await AssertEventually(() => page2Disappeared && page1Appeared);

				Assert.True(page2Disappeared, "Tab2 content should have disappeared after switching back to Tab1");
				Assert.True(page1Appeared, "Tab1 content should have appeared after switching back to Tab1");
			});
		}
	}
}
