using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class ShellNavigatingTests : ShellTestBase
	{

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				Routing.Clear();
			}

			base.Dispose(disposing);
		}

		[Fact]
		public void CancelNavigation()
		{
			var shell = new Shell();

			var one = new ShellItem { Route = "one" };
			var two = new ShellItem { Route = "two" };

			var tabone = MakeSimpleShellSection("tabone", "content");
			var tabtwo = MakeSimpleShellSection("tabtwo", "content");
			var tabthree = MakeSimpleShellSection("tabthree", "content");
			var tabfour = MakeSimpleShellSection("tabfour", "content");

			one.Items.Add(tabone);
			one.Items.Add(tabtwo);

			two.Items.Add(tabthree);
			two.Items.Add(tabfour);

			shell.Items.Add(one);
			shell.Items.Add(two);

			Assert.Equal("//one/tabone/content", shell.CurrentState.Location.ToString());

			shell.Navigating += (s, e) =>
			{
				e.Cancel();
			};

			shell.GoToAsync(new ShellNavigationState("//two/tabfour/"));

			Assert.Equal("//one/tabone/content", shell.CurrentState.Location.ToString());
		}

		[Fact]
		// https://github.com/dotnet/maui/issues/30190
		public async Task NavigationRecoversAfterPageWithMissingStaticResourceThrows()
		{
			Routing.RegisterRoute("brokenpage", new MissingStaticResourcePageFactory());

			var shell = new TestShell
			{
				Items = { CreateShellItem<FlyoutItem>() }
			};

			await Assert.ThrowsAsync<XamlParseException>(() => shell.GoToAsync("brokenpage"));
			Assert.False(shell.NavigationManager.AccumulateNavigatedEvents);

			int navigatingCount = 0;
			shell.Navigating += (_, _) => navigatingCount++;
			shell.NavigatedCount = 0;

			var nextPage = new ContentPage();
			await shell.Navigation.PushAsync(nextPage);

			Assert.Equal(1, navigatingCount);
			Assert.Equal(1, shell.NavigatedCount);
			Assert.Same(nextPage, shell.CurrentPage);
			Assert.Equal(2, shell.Navigation.NavigationStack.Count);
		}

		class MissingStaticResourcePageFactory : RouteFactory
		{
			public override Element GetOrCreate() => new ContentPage().LoadFromXaml("""
				<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
						xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
					<Label Text="test" Style="{StaticResource DefaultText}" />
				</ContentPage>
				""");
			public override Element GetOrCreate(IServiceProvider services) => GetOrCreate();
		}

		[Fact]
		public async Task CancelledPushRemovesOnlyPushedPageImplicitRoute()
		{
			var shell = new TestShell
			{
				Items = { CreateShellItem<FlyoutItem>() }
			};
			var existingPage = new ContentPage();
			var cancelledPage = new ContentPage();
			var existingRoute = Routing.GetRoute(existingPage);
			var cancelledRoute = Routing.GetRoute(cancelledPage);

			Routing.RegisterImplicitPageRoute(existingPage);
			shell.Navigating += (_, args) => args.Cancel();

			await shell.Navigation.PushAsync(cancelledPage);

			Assert.Same(existingPage, Routing.GetOrCreateContent(existingRoute));
			Assert.Null(Routing.GetOrCreateContent(cancelledRoute));
		}

		[Fact]
		public async Task CancelledPushRestoresDisplacedImplicitRoute()
		{
			const string route = "IMPL_cancelledPush";
			var shell = new TestShell
			{
				Items = { CreateShellItem<FlyoutItem>() }
			};
			var existingPage = new ContentPage();
			var cancelledPage = new ContentPage();
			Routing.SetRoute(existingPage, route);
			Routing.SetRoute(cancelledPage, route);

			Routing.RegisterImplicitPageRoute(existingPage);
			shell.Navigating += (_, args) => args.Cancel();

			await shell.Navigation.PushAsync(cancelledPage);

			Assert.Same(existingPage, Routing.GetOrCreateContent(route));
		}

		[Fact]
		public async Task CancelledPushRemovesImplicitRouteWhenPageRouteChangesDuringNavigation()
		{
			var shell = new TestShell
			{
				Items = { CreateShellItem<FlyoutItem>() }
			};
			var cancelledPage = new ContentPage();
			var registeredRoute = Routing.GetRoute(cancelledPage);
			shell.Navigating += (_, args) =>
			{
				Routing.SetRoute(cancelledPage, "ChangedDuringNavigating");
				args.Cancel();
			};

			await shell.Navigation.PushAsync(cancelledPage);

			Assert.Null(Routing.GetOrCreateContent(registeredRoute));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task UnsuccessfulRelativePopRestoresRepeatedImplicitRoute(bool lookupFails)
		{
			const string destinationRoute = "rollbackDestination";
			var item = CreateShellItem(shellContentRoute: "root");
			var otherSection = CreateShellSection(shellContentRoute: "inactive");
			item.Items.Add(otherSection);
			var shell = new TestShell(item);
			var otherShell = new TestShell(CreateShellItem(shellContentRoute: "otherRoot"));
			var activePage = new ContentPage();
			var inactivePage = new ContentPage();
			var otherPage = new ContentPage();
			var sharedRoute = Routing.GetRoute(activePage);
			Routing.SetRoute(inactivePage, sharedRoute);
			Routing.SetRoute(otherPage, sharedRoute);

			if (lookupFails)
			{
				Routing.RegisterRoute(destinationRoute, typeof(ContentPage));
				await shell.GoToAsync(destinationRoute);
			}
			else
			{
				await shell.Navigation.PushAsync(new ContentPage());
			}

			await shell.Navigation.PushAsync(activePage);
			await otherSection.Navigation.PushAsync(inactivePage);
			await otherShell.Navigation.PushAsync(otherPage);
			Assert.Same(activePage, shell.CurrentPage);
			Assert.Same(inactivePage, otherSection.Navigation.NavigationStack.Last());
			Assert.Same(otherPage, Routing.GetOrCreateContent(sharedRoute));

			if (lookupFails)
				Routing.UnRegisterRoute(destinationRoute);

			var navigating = false;
			shell.Navigating += (_, args) =>
			{
				navigating = true;
				Assert.Same(otherPage, Routing.GetOrCreateContent(sharedRoute));
				args.Cancel();
			};

			if (lookupFails)
				await Assert.ThrowsAsync<ArgumentException>(() => shell.GoToAsync(".."));
			else
				await shell.GoToAsync("..");

			Assert.Equal(!lookupFails, navigating);
			Assert.Same(otherPage, Routing.GetOrCreateContent(sharedRoute));
			Assert.Same(activePage, shell.CurrentPage);
		}

		[Fact]
		public void CancelNavigationOccurringOutsideGotoAsyncWithoutDelay()
		{
			var flyoutItem = CreateShellItem<FlyoutItem>();
			TestShell shell = new TestShell()
			{
				Items = { flyoutItem }
			};

			var navigatingToShellContent = CreateShellContent();
			shell.Items[0].Items[0].Items.Add(navigatingToShellContent);

			bool executed = false;
			TaskCompletionSource<object> taskCompletionSource = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);

			ShellContent contentActiveBeforeCompletingDeferral = null;
			shell.Navigating += (_, args) =>
			{
				var deferral = args.GetDeferral();
				contentActiveBeforeCompletingDeferral = flyoutItem.Items[0].Items[0];
				args.Cancel();
				deferral.Complete();
				executed = true;
			};

			bool result = shell.Controller.ProposeNavigation(
				ShellNavigationSource.ShellContentChanged, flyoutItem, flyoutItem.Items[0], navigatingToShellContent, flyoutItem.Items[0].Stack, true);

			Assert.True(executed);
			Assert.False(result);
		}

		[Fact]
		public async Task CancelNavigationOccurringOutsideGotoAsync()
		{
			var flyoutItem = CreateShellItem<FlyoutItem>();
			TestShell shell = new TestShell()
			{
				Items = { flyoutItem }
			};

			var navigatingToShellContent = CreateShellContent();
			shell.Items[0].Items[0].Items.Add(navigatingToShellContent);

			TaskCompletionSource<object> taskCompletionSource = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);

			ShellNavigatingDeferral deferral = null;
			shell.Navigating += (_, args) => deferral = deferral ?? args.GetDeferral();

			shell.Navigated += (_, args) =>
			{
				taskCompletionSource.TrySetResult(true);
			};

			bool result = shell.Controller.ProposeNavigation(
				ShellNavigationSource.ShellContentChanged, flyoutItem, flyoutItem.Items[0], navigatingToShellContent, flyoutItem.Items[0].Stack, true);

			// The navigation is parked on the deferral: nothing has changed yet.
			Assert.False(result);
			Assert.NotNull(deferral);
			Assert.False(taskCompletionSource.Task.IsCompleted);
			var contentActiveBeforeCompletingDeferral = flyoutItem.Items[0].CurrentItem;
			Assert.NotEqual(contentActiveBeforeCompletingDeferral, navigatingToShellContent);
			Assert.Equal(flyoutItem.Items[0].Items[0], contentActiveBeforeCompletingDeferral);

			deferral.Complete();
			await taskCompletionSource.Task.WaitAsync(TimeSpan.FromSeconds(10));

			Assert.Equal(flyoutItem.Items[0].CurrentItem, navigatingToShellContent);
		}

		[Fact]
		public async Task ImmediatelyCompleteDeferral()
		{
			TestShell shell = new TestShell()
			{
				Items = { CreateShellItem<FlyoutItem>() }
			};

			bool executed = false;
			shell.Navigating += (_, args) =>
			{
				var deferral = args.GetDeferral();
				executed = true;
				deferral.Complete();
			};

			await shell.Navigation.PushAsync(new ContentPage());
			Assert.True(executed);
			Assert.Equal(2, shell.Navigation.NavigationStack.Count);
		}

		[Theory]
		[InlineData("PopToRoot")]
		[InlineData("Pop")]
		public async Task DeferPopNavigation(string testCase)
		{
			TestShell shell = new TestShell()
			{
				Items = { CreateShellItem<FlyoutItem>() }
			};

			await shell.Navigation.PushAsync(new ContentPage());
			await shell.Navigation.PushAsync(new ContentPage());

			ShellNavigatingDeferral deferral = null;
			shell.Navigating += (_, args) => deferral = deferral ?? args.GetDeferral();

			// Navigated is raised before Shell resets the implicit page routes. xUnit v3 has no async
			// test synchronization context, so an inline continuation would let this test (and the
			// next ones) run inside that callback and have their routes reset underneath them.
			var source = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
			shell.Navigated += (_, args) =>
			{
				source.TrySetResult(true);
			};

			var pop = testCase == "Pop"
				? shell.Navigation.PopAsync()
				: shell.Navigation.PopToRootAsync();

			// The pop is parked on the deferral and has not touched the stack yet.
			Assert.NotNull(deferral);
			Assert.False(pop.IsCompleted);
			Assert.False(source.Task.IsCompleted);
			Assert.Equal(3, shell.Navigation.NavigationStack.Count);

			deferral.Complete();
			await pop.WaitAsync(TimeSpan.FromSeconds(10));
			await source.Task.WaitAsync(TimeSpan.FromSeconds(10));

			if (testCase == "Pop")
				Assert.Equal(2, shell.Navigation.NavigationStack.Count);
			else
				Assert.Single(shell.Navigation.NavigationStack);
		}

		[Fact]
		public async Task OverlappingRelativePopsEachPopAPage()
		{
			Routing.RegisterRoute("overlapPopPage1", typeof(ShellTestPage));
			Routing.RegisterRoute("overlapPopPage2", typeof(ContentPage));
			TestShell shell = new TestShell(CreateShellItem(shellContentRoute: "root"));

			await shell.GoToAsync($"overlapPopPage1?{nameof(ShellTestPage.SomeQueryParameter)}=1");
			await shell.GoToAsync("overlapPopPage2");

			ShellNavigatingDeferral deferral = null;
			shell.Navigating += (_, args) => deferral = deferral ?? args.GetDeferral();

			// The first pop resolves ".." against the current stack and then parks on the deferral.
			var pop1 = shell.GoToAsync("..");
			Assert.NotNull(deferral);
			Assert.False(pop1.IsCompleted);

			// The second pop completes while the first is still deferred.
			await shell.GoToAsync("..");

			deferral.Complete();
			await pop1;

			// Two ".." navigations should pop two pages, not replay the same stale target twice.
			Assert.Equal("//root", shell.CurrentState.Location.ToString());
			Assert.Single(shell.Navigation.NavigationStack);
		}

		[Fact]
		public async Task OverlappingRelativePopsPreserveQueryParameters()
		{
			Routing.RegisterRoute("overlapQueryPage1", typeof(ShellTestPage));
			Routing.RegisterRoute("overlapQueryPage2", typeof(ContentPage));
			Routing.RegisterRoute("overlapQueryPage3", typeof(ContentPage));
			TestShell shell = new TestShell(CreateShellItem(shellContentRoute: "root"));

			await shell.GoToAsync($"overlapQueryPage1?{nameof(ShellTestPage.SomeQueryParameter)}=1");
			var page1 = (ShellTestPage)shell.CurrentPage;
			await shell.GoToAsync("overlapQueryPage2");
			await shell.GoToAsync("overlapQueryPage3");

			ShellNavigatingDeferral deferral = null;
			shell.Navigating += (_, args) => deferral = deferral ?? args.GetDeferral();

			var pop1 = shell.GoToAsync("..");
			Assert.NotNull(deferral);

			await shell.GoToAsync("..");

			deferral.Complete();
			await pop1;

			Assert.Equal(2, shell.Navigation.NavigationStack.Count);
			Assert.Same(page1, shell.CurrentPage);
			Assert.Equal("1", page1.SomeQueryParameter);
		}

		[Fact]
		public async Task OverlappingRelativePopWithQueryParametersPopsAPage()
		{
			Routing.RegisterRoute("overlapQueryPopPage1", typeof(ContentPage));
			Routing.RegisterRoute("overlapQueryPopPage2", typeof(ContentPage));
			var rootPage = new ShellTestPage();
			TestShell shell = new TestShell(CreateShellItem(page: rootPage, shellContentRoute: "root"));

			await shell.GoToAsync("overlapQueryPopPage1");
			await shell.GoToAsync("overlapQueryPopPage2");

			ShellNavigatingDeferral deferral = null;
			shell.Navigating += (_, args) => deferral = deferral ?? args.GetDeferral();

			// A ".." pop that carries a query string is still a relative pop.
			var pop1 = shell.GoToAsync($"..?{nameof(ShellTestPage.SomeQueryParameter)}=1");
			Assert.NotNull(deferral);
			Assert.False(pop1.IsCompleted);

			// The second pop completes while the first is still deferred.
			await shell.GoToAsync("..");

			deferral.Complete();
			await pop1;

			// Two ".." navigations should pop two pages, and the query parameter
			// should reach the page revealed by the deferred pop.
			Assert.Equal("//root", shell.CurrentState.Location.ToString());
			Assert.Single(shell.Navigation.NavigationStack);
			Assert.Equal("1", rootPage.SomeQueryParameter);
		}

		[Fact]
		public async Task DeferredRelativePopAfterShellItemSwitchPopsOriginalStack()
		{
			Routing.RegisterRoute("tabOneDetail", typeof(ContentPage));
			Routing.RegisterRoute("tabTwoDetail", typeof(ContentPage));
			var itemOne = CreateShellItem(shellContentRoute: "tabOne");
			var itemTwo = CreateShellItem(shellContentRoute: "tabTwo");
			TestShell shell = new TestShell(itemOne);
			shell.Items.Add(itemTwo);

			await shell.GoToAsync("//tabTwo/tabTwoDetail");
			await shell.GoToAsync("//tabOne/tabOneDetail");

			ShellNavigatingDeferral deferral = null;
			shell.Navigating += (_, args) => deferral = deferral ?? args.GetDeferral();

			// The pop originates on the first item and parks on the deferral.
			var pop1 = shell.GoToAsync("..");
			Assert.NotNull(deferral);
			Assert.False(pop1.IsCompleted);

			// Switch to the second item while the pop is still deferred.
			shell.CurrentItem = itemTwo;

			deferral.Complete();
			await pop1;

			// The deferred ".." belongs to the first item's stack; completing it
			// must not pop the second item's stack.
			Assert.Equal(2, itemTwo.CurrentItem.Stack.Count);
			Assert.Single(itemOne.CurrentItem.Stack);
		}

		[Theory]
		[InlineData("PopToRoot")]
		[InlineData("Pop")]
		[InlineData("GoToAsync")]
		[InlineData("Push")]
		public async Task NavigationTaskCompletesAfterDeferralHasFinished(string testCase)
		{
			Routing.RegisterRoute(nameof(NavigationTaskCompletesAfterDeferralHasFinished), typeof(ContentPage));
			var shell = new TestShell()
			{
				Items = { CreateShellItem<FlyoutItem>() }
			};

			ShellNavigatingDeferral _token = null;
			shell.Navigating += (_, args) => _token = _token ?? args.GetDeferral();

			Task navigation = testCase switch
			{
				"PopToRoot" => shell.Navigation.PopToRootAsync(),
				"Pop" => shell.Navigation.PopAsync(),
				"GoToAsync" => shell.GoToAsync(nameof(NavigationTaskCompletesAfterDeferralHasFinished)),
				"Push" => shell.Navigation.PushAsync(new ContentPage()),
				_ => throw new ArgumentOutOfRangeException(nameof(testCase)),
			};

			// The navigation task must stay pending while the deferral is outstanding.
			Assert.NotNull(_token);
			Assert.False(navigation.IsCompleted);

			_token.Complete();
			await navigation.WaitAsync(TimeSpan.FromSeconds(10));

			Assert.True(_token.IsCompleted);
		}

		[Fact]
		public void CompletingTheSameDeferralTokenTwiceDoesntDoAnything()
		{
			var args = CreateShellNavigatedEventArgs();
			var token = args.GetDeferral();
			args.GetDeferral();

			Assert.Equal(2, args.DeferralCount);
			token.Complete();
			Assert.Equal(1, args.DeferralCount);
			token.Complete();
			Assert.Equal(1, args.DeferralCount);
		}

		[Fact]
		public async Task DotDotNavigateBackFromPagesWithDefaultRoute()
		{
			var flyoutItem = CreateShellItem<FlyoutItem>();
			var itemRoute = Routing.GetRoute(flyoutItem.CurrentItem.CurrentItem);
			var page1 = new ContentPage();
			var page2 = new ContentPage();
			TestShell shell = new TestShell()
			{
				Items = { flyoutItem }
			};

			Assert.Equal(shell.CurrentState.Location.ToString(), $"//{itemRoute}");

			await shell.Navigation.PushAsync(page1);

			Assert.Equal(shell.CurrentState.Location.ToString(), $"//{itemRoute}/{Routing.GetRoute(page1)}");

			await shell.Navigation.PushAsync(page2);

			Assert.Equal(shell.CurrentState.Location.ToString(), $"//{itemRoute}/{Routing.GetRoute(page1)}/{Routing.GetRoute(page2)}");

			await shell.GoToAsync("..");

			Assert.Equal(shell.CurrentState.Location.ToString(), $"//{itemRoute}/{Routing.GetRoute(page1)}");
		}

		[Fact]
		public async Task InsertTwoPagesAtSeparatePoints()
		{
			Routing.RegisterRoute("pagefirstmiddle", typeof(ContentPage));
			Routing.RegisterRoute("pagesecondmiddle", typeof(ContentPage));
			Routing.RegisterRoute("last", typeof(ContentPage));
			Routing.RegisterRoute("middle", typeof(ContentPage));

			var shell = new TestShell(
				CreateShellItem(shellItemRoute: "item")
			);

			await shell.GoToAsync("//item/middle/last");
			await shell.GoToAsync("//item/pagefirstmiddle/middle/pagesecondmiddle/last");

			Assert.Equal("//item/pagefirstmiddle/middle/pagesecondmiddle/last", shell.CurrentState.Location.ToString());
		}

		[Fact]
		public async Task NavigationPushAndPopBasic()
		{
			var flyoutItem =
				CreateShellItem<FlyoutItem>(
					 shellItemRoute: "item",
					 shellSectionRoute: "section",
					 shellContentRoute: "content"
					);

			var itemRoute = "item/section/content";
			var page1 = new ContentPage();
			var page2 = new ContentPage();
			var shell = new TestShell(flyoutItem);

			Assert.Equal(shell.CurrentState.Location.ToString(),
				$"//{itemRoute}");

			await shell.Navigation.PushAsync(page1);

			Assert.Equal(shell.CurrentState.Location.ToString(),
				$"//{itemRoute}/{Routing.GetRoute(page1)}");

			await shell.Navigation.PushAsync(page2);

			Assert.Equal(shell.CurrentState.Location.ToString(),
				$"//{itemRoute}/{Routing.GetRoute(page1)}/{Routing.GetRoute(page2)}");

			await shell.Navigation.PopAsync();

			Assert.Equal(shell.CurrentState.Location.ToString(),
				$"//{itemRoute}/{Routing.GetRoute(page1)}");
		}

		[Fact]
		public async Task NavigateToDefaultShellContent()
		{
			TestShell testShell = new TestShell(CreateShellItem<FlyoutItem>());
			var page = new ContentPage();

			var contentRoute = testShell.CurrentItem.CurrentItem.CurrentItem.Route;
			var pageRoute = Routing.GetRoute(page);

			await testShell.Navigation.PushAsync(new ContentPage());
			await testShell.Navigation.PushAsync(page);

			await testShell.GoToAsync($"//{contentRoute}/{pageRoute}");


			Assert.Equal(testShell.CurrentState.Location.ToString(),
				$"//{contentRoute}/{pageRoute}");
		}

		[Fact]
		public async Task PopToRootWithMultipleFlyoutItems()
		{
			TestShell testShell = new TestShell(
				CreateShellItem<FlyoutItem>(shellItemRoute: "store", shellContentRoute: "home"),
				CreateShellItem<FlyoutItem>(shellItemRoute: "second", shellContentRoute: "home")
			);

			await testShell.Navigation.PushAsync(new ContentPage());
			await testShell.Navigation.PushAsync(new ContentPage());
			await testShell.Navigation.PopToRootAsync();
		}

		[Fact]
		public async Task MultiplePopsRemoveMiddlePagesBeforeFinalPop()
		{
			TestShell testShell = new TestShell(
				CreateShellSection<NavigationMonitoringTab>(shellContentRoute: "rootpage")
			);

			var pageLeftOnStack = new ContentPage();
			var tab = (NavigationMonitoringTab)testShell.CurrentItem.CurrentItem;
			await testShell.Navigation.PushAsync(pageLeftOnStack);
			await testShell.Navigation.PushAsync(new ContentPage());
			await testShell.Navigation.PushAsync(new ContentPage());
			tab.NavigationsFired.Clear();
			await testShell.GoToAsync("../..");
			Assert.Equal(testShell.CurrentState.Location.ToString(),
				$"//rootpage/{Routing.GetRoute(pageLeftOnStack)}");

			Assert.Equal("OnRemovePage", tab.NavigationsFired[0]);
			Assert.Equal("OnPopAsync", tab.NavigationsFired[1]);
			Assert.Equal(2, tab.NavigationsFired.Count);
		}

		[Fact]
		public async Task AbsoluteRoutePrefixedWithDotDotSegmentsPopsPagesFromPreviousSection()
		{
			var shellItem = new FlyoutItem();
			shellItem.Items.Add(CreateShellSection<Tab>(shellContentRoute: "Page1"));
			shellItem.Items.Add(CreateShellSection<Tab>(shellContentRoute: "Page2"));
			shellItem.Items.Add(CreateShellSection<Tab>(shellContentRoute: "Page3"));
			TestShell shell = new TestShell(shellItem);
			shell.RegisterPage("Page4");
			shell.RegisterPage("Page5");
			var page3Section = shellItem.Items[2];

			await shell.GoToAsync("//Page3");
			await shell.GoToAsync("Page4");
			await shell.GoToAsync("Page5");
			Assert.Equal(3, page3Section.Stack.Count);

			await shell.GoToAsync("//../../Page2");

			Assert.Equal("//Page2", shell.CurrentState.Location.ToString());
			Assert.Single(page3Section.Stack);
		}

		[Fact]
		public async Task EachDotDotSegmentOnAbsoluteRoutePopsOnePageFromPreviousSection()
		{
			var shellItem = new FlyoutItem();
			shellItem.Items.Add(CreateShellSection<Tab>(shellContentRoute: "Page1"));
			shellItem.Items.Add(CreateShellSection<Tab>(shellContentRoute: "Page2"));
			shellItem.Items.Add(CreateShellSection<Tab>(shellContentRoute: "Page3"));
			TestShell shell = new TestShell(shellItem);
			var page4 = shell.RegisterPage("Page4");
			shell.RegisterPage("Page5");
			var page3Section = shellItem.Items[2];

			await shell.GoToAsync("//Page3");
			await shell.GoToAsync("Page4");
			await shell.GoToAsync("Page5");
			Assert.Equal(3, page3Section.Stack.Count);

			await shell.GoToAsync("//../Page2");

			Assert.Equal("//Page2", shell.CurrentState.Location.ToString());
			Assert.Equal(2, page3Section.Stack.Count);
			Assert.Equal(page4, page3Section.Stack[1]);
		}

		[Fact]
		public async Task PopToRootRemovesMiddlePagesBeforePoppingVisibleModalPages()
		{
			Routing.RegisterRoute("ModalTestPage", typeof(ShellModalTests.ModalTestPage));
			TestShell testShell = new TestShell(
				CreateShellSection<NavigationMonitoringTab>(shellContentRoute: "rootpage")
			);

			var middlePage = new ContentPage();
			var tab = (NavigationMonitoringTab)testShell.CurrentItem.CurrentItem;
			await testShell.Navigation.PushAsync(middlePage);
			await testShell.GoToAsync("ModalTestPage");
			tab.NavigationsFired.Clear();

			await testShell.GoToAsync("../..");
			Assert.Equal($"//rootpage", testShell.CurrentState.Location.ToString());

			Assert.Equal("OnRemovePage", tab.NavigationsFired[0]);
			Assert.Equal("OnPopModal", tab.NavigationsFired[1]);
			Assert.Equal(2, tab.NavigationsFired.Count);
		}



		[Fact]
		public async Task MultiplePopsRemoveMiddlePagesBeforeFinalPopWhenUsingModal()
		{
			Routing.RegisterRoute("ModalTestPage", typeof(ShellModalTests.ModalTestPage));
			TestShell testShell = new TestShell(
				CreateShellSection<NavigationMonitoringTab>(shellContentRoute: "rootpage")
			);

			var pageLeftOnStack = new ContentPage();
			var middlePage = new ContentPage();
			var tab = (NavigationMonitoringTab)testShell.CurrentItem.CurrentItem;
			await testShell.Navigation.PushAsync(pageLeftOnStack);
			await testShell.Navigation.PushAsync(middlePage);
			await testShell.GoToAsync("ModalTestPage");
			tab.NavigationsFired.Clear();

			await testShell.GoToAsync("../..");

			Assert.Equal(testShell.CurrentState.Location.ToString(),
				$"//rootpage/{Routing.GetRoute(pageLeftOnStack)}");

			Assert.Equal("OnRemovePage", tab.NavigationsFired[0]);
			Assert.Equal("OnPopModal", tab.NavigationsFired[1]);
			Assert.Equal(2, tab.NavigationsFired.Count);
		}


		[Fact]
		public async Task SwappingOutVisiblePageDoesntRevealPreviousPage()
		{
			TestShell testShell = new TestShell(
				CreateShellSection<NavigationMonitoringTab>(shellContentRoute: "rootpage")
			);


			testShell.RegisterPage("firstPage");
			testShell.RegisterPage("pageToSwapIn");

			var tab = (NavigationMonitoringTab)testShell.CurrentItem.CurrentItem;
			await testShell.GoToAsync("firstPage");
			tab.NavigationsFired.Clear();

			await testShell.GoToAsync($"../pageToSwapIn");
			Assert.Equal($"//rootpage/pageToSwapIn", testShell.CurrentState.Location.ToString());

			Assert.Equal("OnPushAsync", tab.NavigationsFired[0]);
			Assert.Equal("OnRemovePage", tab.NavigationsFired[1]);
			Assert.Equal(2, tab.NavigationsFired.Count);
		}


		[Fact]
		public async Task MiddleRoutesAreRemovedWithoutPoppingStack()
		{
			TestShell testShell = new TestShell(
				CreateShellSection<NavigationMonitoringTab>(shellContentRoute: "rootpage")
			);

			testShell.RegisterPage("firstPage");
			testShell.RegisterPage("secondPage");
			testShell.RegisterPage("thirdPage");
			testShell.RegisterPage("fourthPage");
			testShell.RegisterPage("fifthPage");

			var tab = (NavigationMonitoringTab)testShell.CurrentItem.CurrentItem;
			await testShell.GoToAsync("firstPage/secondPage/thirdPage/fourthPage/fifthPage");
			tab.NavigationsFired.Clear();

			Assert.Equal($"//rootpage/firstPage/secondPage/thirdPage/fourthPage/fifthPage", testShell.CurrentState.Location.ToString());

			await testShell.GoToAsync($"//rootpage/thirdPage/fifthPage");
			Assert.Equal($"//rootpage/thirdPage/fifthPage", testShell.CurrentState.Location.ToString());

			Assert.Equal("OnRemovePage", tab.NavigationsFired[0]);
			Assert.Equal("OnRemovePage", tab.NavigationsFired[1]);
			Assert.Equal("OnRemovePage", tab.NavigationsFired[2]);
			Assert.Equal(3, tab.NavigationsFired.Count);
		}

		[Fact]
		public async Task PoppingSetsCorrectNavigationSource()
		{
			var shell = new TestShell(CreateShellItem(shellContentRoute: "item1"));
			shell.RegisterPage("page1");
			shell.RegisterPage("page2");

			await shell.GoToAsync("page1");
			await shell.GoToAsync("page2");
			var navigatedVersion = shell.NavigatedEventVersion;
			await shell.Navigation.PopAsync();

			shell.TestNavigatingArgs(ShellNavigationSource.Pop,
				"//item1/page1/page2", $"..");

			await shell.TestNavigatedArgs(ShellNavigationSource.Pop,
				"//item1/page1/page2", $"//item1/page1", navigatedVersion);
		}

		[Theory]
		[InlineData(true, 2)]
		[InlineData(false, 2)]
		[InlineData(true, 3)]
		[InlineData(false, 3)]
		public async Task ShellItemContentRouteWithGlobalRouteRelative(bool modal, int depth)
		{
			var shell = new Shell();
			var item1 = CreateShellItem<FlyoutItem>(asImplicit: true, shellItemRoute: "animals", shellContentRoute: "monkeys");

			string route = "monkeys/details";

			if (depth == 3)
			{
				route = "animals/monkeys/details";
			}

			if (modal)
				Routing.RegisterRoute(route, typeof(ShellModalTests.ModalTestPage));
			else
				Routing.RegisterRoute(route, typeof(ContentPage));

			shell.Items.Add(item1);

			await shell.GoToAsync("details");
			Assert.Equal("//animals/monkeys/details", shell.CurrentState.Location.ToString());
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task GotoSameGlobalRoutesCollapsesUriCorrectly(bool modal)
		{
			var shell = new Shell();
			var item1 = CreateShellItem<FlyoutItem>(asImplicit: true, shellItemRoute: "animals", shellContentRoute: "monkeys");

			if (modal)
				Routing.RegisterRoute("details", typeof(ShellModalTests.ModalTestPage));
			else
				Routing.RegisterRoute("details", typeof(ContentPage));

			shell.Items.Add(item1);

			await shell.GoToAsync("details");
			await shell.GoToAsync("details");
			Assert.Equal("//animals/monkeys/details/details", shell.CurrentState.Location.ToString());
		}

		[Fact]
		public async Task ShellSectionWithGlobalRouteAbsolute()
		{
			var shell = new Shell();
			var item1 = CreateShellItem(asImplicit: true, shellContentRoute: "rootlevelcontent1", shellSectionRoute: "section1");

			Routing.RegisterRoute("edit", typeof(ContentPage));

			shell.Items.Add(item1);

			var request = ShellUriHandler.GetNavigationRequest(shell, CreateUri("//rootlevelcontent1/edit"));

			Assert.Single(request.Request.GlobalRoutes);
			Assert.Equal("edit", request.Request.GlobalRoutes.First());
		}

		[Fact]
		public async Task ShellSectionWithRelativeEdit()
		{
			var shell = new Shell();
			var item1 = CreateShellItem(asImplicit: true, shellContentRoute: "rootlevelcontent1", shellSectionRoute: "section1");
			var editShellContent = CreateShellContent(shellContentRoute: "edit");


			item1.Items[0].Items.Add(editShellContent);
			shell.Items.Add(item1);

			await shell.GoToAsync("//rootlevelcontent1");
			var location = shell.CurrentState.FullLocation;
			await shell.NavigationManager.GoToAsync("edit", false, true);

			Assert.Equal(editShellContent, shell.CurrentItem.CurrentItem.CurrentItem);
		}


		[Fact]
		public async Task ShellContentOnlyWithGlobalEdit()
		{
			var shell = new Shell();
			var item1 = CreateShellItem(asImplicit: true, shellContentRoute: "rootlevelcontent1");
			var item2 = CreateShellItem(asImplicit: true, shellContentRoute: "rootlevelcontent2");

			shell.Items.Add(item1);
			shell.Items.Add(item2);

			Routing.RegisterRoute("//rootlevelcontent1/edit", typeof(ContentPage));
			await shell.GoToAsync("//rootlevelcontent1/edit");
		}


		[Fact]
		public async Task RouteWithGlobalPageRoute()
		{

			var shell = new Shell();
			var item1 = CreateShellItem(asImplicit: true, shellItemRoute: "animals", shellSectionRoute: "domestic", shellContentRoute: "dogs");
			var item2 = CreateShellItem(asImplicit: true, shellItemRoute: "animals", shellSectionRoute: "domestic", shellContentRoute: "cats");

			shell.Items.Add(item1);
			shell.Items.Add(item2);

			Routing.RegisterRoute("catdetails", typeof(ContentPage));
			await shell.GoToAsync("//cats/catdetails?name=3");

			Assert.Equal("//animals/domestic/cats/catdetails", shell.CurrentState.Location.ToString());
		}

		[Theory]
		[InlineData(typeof(PageWithDependency))]
		[InlineData(typeof(PageWithDependencyAndMultipleConstructors))]
		[InlineData(typeof(PageWithUnregisteredDependencyAndParameterlessConstructor))]
		public async Task GlobalRouteWithDependencyResolution(Type pageType)
		{
			var serviceCollection = new ServiceCollection();
			serviceCollection.AddTransient<Dependency>();
			IServiceProvider services = serviceCollection.BuildServiceProvider();
			var fakeMauiContext = Substitute.For<IMauiContext>();
			var fakeHandler = Substitute.For<IElementHandler>();
			fakeMauiContext.Services.Returns(services);
			fakeHandler.MauiContext.Returns(fakeMauiContext);

			var flyoutItem = CreateShellItem<FlyoutItem>();
			flyoutItem.Items.Add(CreateShellContent(asImplicit: true, shellContentRoute: "cats"));
			var shell = new TestShell
			{
				Items = { flyoutItem }
			};
			shell.Parent.Handler = fakeHandler;
			var routeName = pageType.Name;
			Routing.RegisterRoute(routeName, pageType);
			await shell.GoToAsync(routeName);

			Assert.NotNull(shell.Navigation);
			Assert.NotNull(shell.Navigation.NavigationStack);
			var page = shell.Navigation.NavigationStack[1];
			Assert.NotNull(page);
			if (pageType == typeof(PageWithDependency) || pageType == typeof(Dependency))
			{
				Assert.IsType<PageWithDependency>(page);
				Assert.NotNull((page as PageWithDependency).TestDependency);
			}

			if (pageType == typeof(PageWithDependencyAndMultipleConstructors))
			{
				Assert.IsType<PageWithDependencyAndMultipleConstructors>(page);
				var testPage = page as PageWithDependencyAndMultipleConstructors;
				Assert.NotNull(testPage.TestDependency);
				Assert.Null(testPage.OtherTestDependency);
			}

			if (pageType == typeof(PageWithUnregisteredDependencyAndParameterlessConstructor))
			{
				Assert.IsType<PageWithUnregisteredDependencyAndParameterlessConstructor>(page);
			}
		}

		[Fact]
		public async Task AbsoluteRoutingToPage()
		{

			var shell = new Shell();
			var item1 = CreateShellItem(asImplicit: true, shellItemRoute: "animals", shellSectionRoute: "domestic", shellContentRoute: "dogs");
			shell.Items.Add(item1);

			Routing.RegisterRoute("catdetails", typeof(ContentPage));

			await Assert.ThrowsAnyAsync<Exception>(async () => await shell.GoToAsync($"//catdetails"));
		}

		[Theory]
		[InlineData("catdetails")]
		[InlineData("catdetails/dogdetails")]
		public async Task RoutingToContentThatIsNotAPageThrows(string route)
		{
			var shell = new Shell();
			var item1 = CreateShellItem(asImplicit: true, shellItemRoute: "animals", shellSectionRoute: "domestic", shellContentRoute: "dogs");
			shell.Items.Add(item1);

			Routing.RegisterRoute("catdetails", typeof(ContentView));
			Routing.RegisterRoute("dogdetails", typeof(ContentPage));

			var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => shell.GoToAsync(route));
			Assert.Contains("catdetails", exception.Message, StringComparison.Ordinal);
			Assert.Contains(typeof(ContentView).FullName, exception.Message, StringComparison.Ordinal);
		}

		[Fact]
		public async Task LocationRemovesImplicit()
		{

			var shell = new Shell();
			var item1 = CreateShellItem(asImplicit: true, shellContentRoute: "rootlevelcontent1");

			shell.Items.Add(item1);

			Assert.Equal("//rootlevelcontent1", shell.CurrentState.Location.ToString());
		}

		[Fact]
		public async Task GlobalNavigateTwice()
		{

			var shell = new Shell();
			var item1 = CreateShellItem(asImplicit: true, shellContentRoute: "rootlevelcontent1");

			shell.Items.Add(item1);
			Routing.RegisterRoute("cat", typeof(ContentPage));
			Routing.RegisterRoute("details", typeof(ContentPage));

			await shell.GoToAsync("cat");
			await shell.GoToAsync("details");

			Assert.Equal("//rootlevelcontent1/cat/details", shell.CurrentState.Location.ToString());
			await shell.GoToAsync("//rootlevelcontent1/details");
			Assert.Equal("//rootlevelcontent1/details", shell.CurrentState.Location.ToString());
		}

		[Fact]
		public async Task GlobalRoutesRegisteredHierarchicallyNavigateCorrectly()
		{
			Routing.RegisterRoute("first", typeof(TestPage1));
			Routing.RegisterRoute("first/second", typeof(TestPage2));
			Routing.RegisterRoute("first/second/third", typeof(TestPage3));
			var shell = new TestShell(
				CreateShellItem(shellContentRoute: "MainPage")
			);

			await shell.GoToAsync("//MainPage/first/second");

			Assert.Equal(typeof(TestPage1), shell.Navigation.NavigationStack[1].GetType());
			Assert.Equal(typeof(TestPage2), shell.Navigation.NavigationStack[2].GetType());

			await shell.GoToAsync("//MainPage/first/second/third");

			Assert.Equal(typeof(TestPage1), shell.Navigation.NavigationStack[1].GetType());
			Assert.Equal(typeof(TestPage2), shell.Navigation.NavigationStack[2].GetType());
			Assert.Equal(typeof(TestPage3), shell.Navigation.NavigationStack[3].GetType());
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task PoppingWithHierarchicalRoutesIsIndependentOfRegistrationOrder(bool childFirst)
		{
			if (childFirst)
			{
				Routing.RegisterRoute("home", typeof(TestPage1));
				Routing.RegisterRoute("home/savings/search/levels", typeof(ContentPage));
				Routing.RegisterRoute("home/savings/search", typeof(TestPage3));
				Routing.RegisterRoute("home/savings", typeof(TestPage2));
			}
			else
			{
				Routing.RegisterRoute("home", typeof(TestPage1));
				Routing.RegisterRoute("home/savings", typeof(TestPage2));
				Routing.RegisterRoute("home/savings/search", typeof(TestPage3));
				Routing.RegisterRoute("home/savings/search/levels", typeof(ContentPage));
			}

			var shell = new TestShell(CreateShellItem(shellContentRoute: "root"));

			await shell.GoToAsync("//root/home");
			await shell.GoToAsync("savings");
			await shell.GoToAsync("search");
			await shell.GoToAsync("levels");

			await shell.GoToAsync("..");

			Assert.Equal("//root/home/savings/search", shell.CurrentState.Location.ToString());
			Assert.Equal(4, shell.Navigation.NavigationStack.Count);
			Assert.Equal(typeof(TestPage1), shell.Navigation.NavigationStack[1].GetType());
			Assert.Equal(typeof(TestPage2), shell.Navigation.NavigationStack[2].GetType());
			Assert.Equal(typeof(TestPage3), shell.Navigation.NavigationStack[3].GetType());
		}

		[Fact]
		public async Task PoppingWithHierarchicalTemplateRoutesPreservesIntermediatePages()
		{
			// Templated keys keep first-match order, so this covers the registration order that works on main.
			Routing.RegisterRoute("product/{id:int}", typeof(TestPage1));
			Routing.RegisterRoute("product/{id:int}/details", typeof(TestPage2));

			Routing.RegisterRoute("edit", typeof(TestPage3));

			var shell = new TestShell(CreateShellItem(shellContentRoute: "root"));

			await shell.GoToAsync("//root/product/5");
			await shell.GoToAsync("details");
			await shell.GoToAsync("edit");

			Assert.Equal(4, shell.Navigation.NavigationStack.Count);

			await shell.GoToAsync("..");

			Assert.Equal("//root/product/5/details", shell.CurrentState.Location.ToString());
			Assert.Equal(3, shell.Navigation.NavigationStack.Count);
			Assert.Equal(typeof(TestPage1), shell.Navigation.NavigationStack[1].GetType());
			Assert.Equal(typeof(TestPage2), shell.Navigation.NavigationStack[2].GetType());
		}

		[Fact]
		public async Task GlobalRoutesRegisteredHierarchicallyNavigateCorrectlyVariation()
		{
			Routing.RegisterRoute("monkeys/monkeyDetails", typeof(TestPage1));
			Routing.RegisterRoute("monkeyDetails/monkeygenome", typeof(TestPage2));
			var shell = new TestShell(
				CreateShellItem(shellContentRoute: "monkeys", shellItemRoute: "animals2"),
				CreateShellItem(shellContentRoute: "monkeys", shellItemRoute: "animals")
			);

			await shell.GoToAsync("//animals/monkeys/monkeyDetails?id=123");
			await shell.GoToAsync("monkeygenome");
			Assert.Equal("//animals/monkeys/monkeyDetails/monkeygenome", shell.CurrentState.Location.ToString());
		}

		[Fact]
		public async Task GlobalRoutesRegisteredHierarchicallyWithDoublePop()
		{
			Routing.RegisterRoute("monkeys/monkeyDetails", typeof(TestPage1));
			Routing.RegisterRoute("monkeyDetails/monkeygenome", typeof(TestPage2));
			var shell = new TestShell(
				CreateShellItem(shellContentRoute: "monkeys", shellItemRoute: "animals2"),
				CreateShellItem(shellContentRoute: "monkeys", shellItemRoute: "animals")
			);

			await shell.GoToAsync("//animals/monkeys/monkeyDetails?id=123");
			await shell.GoToAsync("monkeygenome");
			await shell.GoToAsync("../..");
			Assert.Equal("//animals/monkeys", shell.CurrentState.Location.ToString());
		}

		[Fact]
		public async Task GlobalRoutesRegisteredHierarchicallyWithDoubleSplash()
		{
			Routing.RegisterRoute("//animals/monkeys/monkeyDetails", typeof(TestPage1));
			var shell = new TestShell(
				CreateShellItem(shellContentRoute: "monkeys", shellItemRoute: "animals")
			);

			await shell.GoToAsync("//animals/monkeys/monkeyDetails?id=123");
			Assert.Equal("//animals/monkeys/monkeyDetails", shell.CurrentState.Location.ToString());
		}


		[Fact]
		public async Task RemovePageWithNestedRoutes()
		{
			Routing.RegisterRoute("monkeys/monkeyDetails", typeof(TestPage1));
			Routing.RegisterRoute("monkeyDetails/monkeygenome", typeof(TestPage2));
			var shell = new TestShell(
				CreateShellItem(shellContentRoute: "monkeys", shellItemRoute: "animals")
			);

			await shell.GoToAsync("//animals/monkeys/monkeyDetails");
			await shell.GoToAsync("monkeygenome");
			shell.Navigation.RemovePage(shell.Navigation.NavigationStack[1]);
			await shell.Navigation.PopAsync();
		}

		[Fact]
		public async Task GlobalRoutesRegisteredHierarchicallyNavigateCorrectlyWithAdditionalItems()
		{
			Routing.RegisterRoute("monkeys/monkeyDetails", typeof(TestPage1));
			Routing.RegisterRoute("monkeyDetails/monkeygenome", typeof(TestPage2));
			var shell = new TestShell(
				CreateShellItem(shellContentRoute: "cats", shellSectionRoute: "domestic", shellItemRoute: "animals")
			);

			shell.Items[0].Items.Add(CreateShellContent(shellContentRoute: "monkeys"));
			shell.Items[0].Items.Add(CreateShellContent(shellContentRoute: "elephants"));
			shell.Items[0].Items.Add(CreateShellContent(shellContentRoute: "bears"));
			shell.Items[0].Items[0].Items.Add(CreateShellContent(shellContentRoute: "dogs"));
			shell.Items.Add(CreateShellContent(shellContentRoute: "about"));
			await shell.GoToAsync("//animals/monkeys/monkeyDetails?id=123");
			await shell.GoToAsync("monkeygenome");
			Assert.Equal("//animals/monkeys/monkeyDetails/monkeygenome", shell.CurrentState.Location.ToString());
		}

		[Fact]
		public async Task GoBackFromRouteWithMultiplePaths()
		{
			Routing.RegisterRoute("monkeys/monkeyDetails", typeof(TestPage1));

			var shell = new TestShell(
				CreateShellItem()
			);

			await shell.GoToAsync("monkeys/monkeyDetails");
			await shell.GoToAsync("monkeys/monkeyDetails");
			await shell.Navigation.PopAsync();
			await shell.Navigation.PopAsync();
		}

		[Fact]
		public async Task GoBackFromRouteWithMultiplePathsHierarchical()
		{
			Routing.RegisterRoute("monkeys/monkeyDetails", typeof(TestPage1));
			Routing.RegisterRoute("monkeyDetails/monkeygenome", typeof(TestPage2));

			var shell = new TestShell(
				CreateShellItem()
			);

			await shell.GoToAsync("monkeys/monkeyDetails");
			await shell.GoToAsync("monkeygenome");
			await shell.Navigation.PopAsync();
			await shell.Navigation.PopAsync();
		}

		[Fact]
		public async Task HierarchicalNavigation()
		{
			Routing.RegisterRoute("page1/page2", typeof(ShellTestPage));
			var shell = new TestShell(
				CreateShellItem(shellSectionRoute: "page1")
			);

			await shell.GoToAsync($"page1/page2?{nameof(ShellTestPage.SomeQueryParameter)}=1");

			Assert.Equal("1", ((ShellTestPage)shell.CurrentPage).SomeQueryParameter);
		}

		[Fact]
		public async Task HierarchicalNavigationMultipleRoutes()
		{
			Routing.RegisterRoute("page1/page2", typeof(ShellTestPage));
			Routing.RegisterRoute("page1/page2/page3", typeof(TestPage1));
			var shell = new TestShell(
				CreateShellItem(shellSectionRoute: "page1")
			);

			await shell.GoToAsync($"page1/page2?{nameof(ShellTestPage.SomeQueryParameter)}=1");

			Assert.Equal("1", ((ShellTestPage)shell.CurrentPage).SomeQueryParameter);
			await shell.GoToAsync($"page1/page2/page3");

			Assert.True(shell.CurrentPage is TestPage1);
			Assert.True(shell.Navigation.NavigationStack[1] is ShellTestPage);
		}

		[Fact]
		public async Task HierarchicalNavigationMultipleRoutesVariation1()
		{
			Routing.RegisterRoute("page1/page2", typeof(ShellTestPage));
			Routing.RegisterRoute("page1/page2/page3", typeof(TestPage1));
			var shell = new TestShell(
				CreateShellItem(shellSectionRoute: "page1")
			);

			await shell.GoToAsync($"page1/page2/page3");

			Assert.True(shell.CurrentPage is TestPage1);
			Assert.True(shell.Navigation.NavigationStack[1] is ShellTestPage);
		}

		[Fact]
		public async Task HierarchicalNavigationWithBackNavigation()
		{
			Routing.RegisterRoute("page1/page2", typeof(ShellTestPage));
			Routing.RegisterRoute("page1/page2/page3", typeof(TestPage1));
			var shell = new TestShell(
				CreateShellItem(shellSectionRoute: "page1")
			);

			await shell.GoToAsync($"page1/page2");
			await shell.GoToAsync($"page1/page2/page3");
			Assert.True(shell.CurrentPage is TestPage1);
			await shell.GoToAsync($"..");
			Assert.True(shell.CurrentPage is ShellTestPage);
			await shell.GoToAsync($"..");
			Assert.True(shell.CurrentPage is ContentPage);
		}

		[Fact]
		public async Task NavigatedFiresAfterSwitchingFlyoutItemsBothWithPushedPages()
		{
			var shellContent1 = new ShellContent() { Content = new ContentPage() };
			var shellContent2 = new ShellContent() { Content = new ContentPage() };

			var shell = new TestShell(shellContent1, shellContent2);
			IShellController shellController = shell;
			await shell.Navigation.PushAsync(new ContentPage());
			await shellController.OnFlyoutItemSelectedAsync(shellContent2);
			await shell.Navigation.PushAsync(new ContentPage());
			await shellController.OnFlyoutItemSelectedAsync(shellContent1);

			Assert.Equal(2, shell.Items[0].Items[0].Navigation.NavigationStack.Count);
			Assert.Equal(2, shell.Items[1].Items[0].Navigation.NavigationStack.Count);
		}

		public class NavigationMonitoringTab : Tab
		{
			public List<string> NavigationsFired = new List<string>();

			public NavigationMonitoringTab()
			{
				Navigation = new NavigationImpl(this, Navigation);
			}

			protected override Task OnPushAsync(Page page, bool animated)
			{
				NavigationsFired.Add(nameof(OnPushAsync));
				return base.OnPushAsync(page, animated);
			}

			protected override void OnRemovePage(Page page)
			{
				base.OnRemovePage(page);
				NavigationsFired.Add(nameof(OnRemovePage));
			}

			protected override Task<Page> OnPopAsync(bool animated)
			{
				NavigationsFired.Add(nameof(OnPopAsync));
				return base.OnPopAsync(animated);
			}

			public class NavigationImpl : NavigationProxy
			{
				readonly NavigationMonitoringTab _navigationMonitoringTab;
				readonly NavigationProxy _navigation;

				public NavigationImpl(
					NavigationMonitoringTab navigationMonitoringTab,
					INavigation navigation)
				{
					_navigationMonitoringTab = navigationMonitoringTab;
					_navigation = (NavigationProxy)navigation;
				}

				protected override IReadOnlyList<Page> GetModalStack() => _navigation.ModalStack;

				protected override IReadOnlyList<Page> GetNavigationStack() => _navigation.NavigationStack;

				protected override void OnInsertPageBefore(Page page, Page before) => _navigation.InsertPageBefore(page, before);

				protected override Task<Page> OnPopAsync(bool animated) => _navigation.PopAsync(animated);

				protected override Task<Page> OnPopModal(bool animated)
				{
					_navigationMonitoringTab.NavigationsFired.Add(nameof(OnPopModal));
					return _navigation.PopModalAsync(animated);
				}

				protected override Task OnPopToRootAsync(bool animated) => _navigation.PopToRootAsync(animated);

				protected override Task OnPushAsync(Page page, bool animated) => _navigation.PushAsync(page, animated);

				protected override Task OnPushModal(Page modal, bool animated)
				{
					_navigationMonitoringTab.NavigationsFired.Add(nameof(OnPushModal));
					return _navigation.PushModalAsync(modal, animated);
				}

				protected override void OnRemovePage(Page page) => _navigation.RemovePage(page);
			}
		}

		[Fact]
		public async Task RemovePageDisconnectsHandlerInShell()
		{
			Routing.RegisterRoute("page1", typeof(TestPage1));
			Routing.RegisterRoute("page2", typeof(TestPage2));
			var shell = new TestShell(
				CreateShellItem(shellContentRoute: "root", shellItemRoute: "main")
			);

			await shell.GoToAsync("//main/root/page1");
			await shell.GoToAsync("page2");

			// Get the middle page and assign a handler
			var middlePage = shell.Navigation.NavigationStack[1];
			var mockHandler = new HandlerStub();
			middlePage.Handler = mockHandler;

			// Act: Remove the middle page
			shell.Navigation.RemovePage(middlePage);

			// Assert: Handler should be disconnected
			Assert.Null(middlePage.Handler);
			Assert.Equal(2, shell.Navigation.NavigationStack.Count);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TabReselectionRaisesNavigatingWithRootTargetAndPopsToRoot(bool explicitRoutes)
		{
			Routing.RegisterRoute("Detail1", typeof(ContentPage));
			Routing.RegisterRoute("Detail2", typeof(ContentPage));

			var tabBar = new TabBar();
			var homeTab = new Tab { Title = "Home" };
			if (explicitRoutes)
			{
				tabBar.Route = "tabs";
				homeTab.Route = "home";
			}

			var homeContent = new ShellContent
			{
				Route = "MainPage",
				Content = new ContentPage()
			};
			homeTab.Items.Add(homeContent);
			tabBar.Items.Add(homeTab);

			var shell = new TestShell(tabBar);
			var firstPushed = new ContentPage();
			var secondPushed = new ContentPage();
			Routing.SetRoute(firstPushed, "Detail1");
			Routing.SetRoute(secondPushed, "Detail2");

			await shell.Navigation.PushAsync(firstPushed);
			await shell.Navigation.PushAsync(secondPushed);

			var expectedRoot = explicitRoutes ? "//tabs/home/MainPage" : "//MainPage";
			var expectedDeep = $"{expectedRoot}/Detail1/Detail2";
			Assert.Equal(expectedDeep, shell.CurrentState.Location.ToString());
			Assert.Equal(3, shell.Navigation.NavigationStack.Count);

			var navigatingEvents = new List<ShellNavigatingEventArgs>();
			var navigatedEvents = new List<ShellNavigatedEventArgs>();
			shell.Navigating += (_, args) => navigatingEvents.Add(args);
			shell.Navigated += (_, args) => navigatedEvents.Add(args);

			await shell.CurrentItem.SendTabReselectedAsync(shell.CurrentSection);

			var navigating = Assert.Single(navigatingEvents);
			Assert.Equal(ShellNavigationSource.ShellSectionChanged, navigating.Source);
			Assert.Equal(expectedDeep, navigating.Current.Location.ToString());
			Assert.Equal(expectedRoot, navigating.Target.Location.ToString());
			Assert.True(navigating.CanCancel);

			Assert.Single(shell.Navigation.NavigationStack);
			Assert.Equal(expectedRoot, shell.CurrentState.Location.ToString());

			var navigated = Assert.Single(navigatedEvents);
			Assert.Equal(ShellNavigationSource.PopToRoot, navigated.Source);
			Assert.Equal(expectedDeep, navigated.Previous.Location.ToString());
			Assert.Equal(expectedRoot, navigated.Current.Location.ToString());
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task TabReselectionUsesApprovedTargetWhenNavigatingChangesContent(bool native, bool hasDetail)
		{
			var first = new ShellContent { Route = "first", Content = new ContentPage() };
			var second = new ShellContent { Route = "second", Content = new ContentPage() };
			var tab = new Tab { Route = "home", Items = { first, second } };
			var shell = new TestShell(new TabBar { Route = "tabs", Items = { tab } });
			if (hasDetail)
			{
				Routing.RegisterRoute("reselectionDetail", typeof(ContentPage));
				await shell.GoToAsync("reselectionDetail");
			}
			var events = new List<ShellNavigatingEventArgs>();
			shell.Navigating += (_, args) =>
			{
				events.Add(args);
				if (args.Source == ShellNavigationSource.ShellSectionChanged)
					tab.CurrentItem = second;
			};

			if (native)
				Assert.False(shell.CurrentItem.ProposeTabReselection(tab));
			else
				await shell.CurrentItem.SendTabReselectedAsync(tab);

			var reselection = Assert.Single(events, args => args.Source == ShellNavigationSource.ShellSectionChanged);
			Assert.Equal("//tabs/home/first", reselection.Target.Location.ToString());
			var contentSwitch = Assert.Single(events, args => args.Source == ShellNavigationSource.ShellContentChanged);
			Assert.Equal(hasDetail ? "//tabs/home/second/reselectionDetail" : "//tabs/home/second", contentSwitch.Target.Location.ToString());
			Assert.Equal(2, events.Count);
			Assert.Same(first, tab.CurrentItem);
			Assert.Single(shell.Navigation.NavigationStack);
			Assert.Equal(reselection.Target.Location, shell.CurrentState.Location);
		}

		[Fact]
		public async Task ManagedNativeTabReselectionWithOneDetailReportsPopToRoot()
		{
			var shell = new TestShell(CreateShellItem<TabBar>());
			await shell.Navigation.PushAsync(new ContentPage());
			var navigating = new List<ShellNavigationSource>();
			var completed = new TaskCompletionSource<ShellNavigatedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
			shell.Navigating += (_, args) => navigating.Add(args.Source);
			shell.Navigated += (_, args) => completed.SetResult(args);

			Assert.False(shell.CurrentItem.ProposeTabReselection(shell.CurrentSection, manageSinglePagePop: true));

			var navigated = await completed.Task.WaitAsync(TimeSpan.FromSeconds(2));
			Assert.Equal(ShellNavigationSource.ShellSectionChanged, Assert.Single(navigating));
			Assert.Equal(ShellNavigationSource.PopToRoot, navigated.Source);
			Assert.Single(shell.Navigation.NavigationStack);
		}

		[Fact]
		public async Task NativeTabReselectionWithOneDetailKeepsPopNotificationWhenOptedOut()
		{
			const string switchName = "Microsoft.Maui.RuntimeFeature.IsAppleShellTabReselectionPopToRootEnabled";
			var original = !AppContext.TryGetSwitch(switchName, out bool enabled) || enabled;
			try
			{
				AppContext.SetSwitch(switchName, false);
				var shell = new TestShell(CreateShellItem<TabBar>());
				var detail = new ContentPage();
				await shell.Navigation.PushAsync(detail);
				var navigating = new List<ShellNavigatingEventArgs>();
				var navigated = new List<ShellNavigatedEventArgs>();
				shell.Navigating += (_, args) => navigating.Add(args);
				shell.Navigated += (_, args) => navigated.Add(args);

				Assert.True(shell.CurrentItem.ProposeTabReselection(shell.CurrentSection, manageSinglePagePop: true));

				var proposal = Assert.Single(navigating);
				Assert.Equal(ShellNavigationSource.ShellSectionChanged, proposal.Source);
				Assert.NotEqual(proposal.Current.Location, proposal.Target.Location);
				Assert.Same(detail, shell.Navigation.NavigationStack[1]);
				Assert.Empty(navigated);

				((IShellSectionController)shell.CurrentSection).SendPopping(Task.CompletedTask);

				Assert.Equal(ShellNavigationSource.Pop, Assert.Single(navigated).Source);
				Assert.Single(shell.Navigation.NavigationStack);
			}
			finally
			{
				AppContext.SetSwitch(switchName, original);
			}
		}

		[Fact]
		public async Task TabReselectionCanBeCancelledInOnNavigating()
		{
			var tabBar = new TabBar();
			var homeTab = new Tab { Title = "Home" };
			homeTab.Items.Add(new ShellContent
			{
				Route = "MainPage",
				ContentTemplate = new DataTemplate(() => new ContentPage())
			});
			tabBar.Items.Add(homeTab);

			var shell = new TestShell(tabBar);
			var pushedPage = new ContentPage();
			await shell.Navigation.PushAsync(pushedPage);

			Assert.Equal(2, shell.Navigation.NavigationStack.Count);
			var expectedDeep = shell.CurrentState.Location.ToString();
			Assert.NotEqual("//MainPage", expectedDeep);

			bool navigatedFired = false;
			ShellNavigatingEventArgs capturedNavigating = null;
			shell.Navigating += (_, args) =>
			{
				capturedNavigating = args;
				if (args.Source == ShellNavigationSource.ShellSectionChanged)
				{
					args.Cancel();
				}
			};
			shell.Navigated += (_, _) => navigatedFired = true;

			await shell.CurrentItem.SendTabReselectedAsync(shell.CurrentSection);

			Assert.NotNull(capturedNavigating);
			Assert.Equal(expectedDeep, capturedNavigating.Current.Location.ToString());
			Assert.Equal("//MainPage", capturedNavigating.Target.Location.ToString());
			Assert.Equal(2, shell.Navigation.NavigationStack.Count);
			Assert.Equal(expectedDeep, shell.CurrentState.Location.ToString());
			Assert.False(navigatedFired);
		}

		[Fact]
		public async Task TabReselectionAtRootRaisesNavigatingWithoutPopping()
		{
			var tabBar = new TabBar();
			var homeTab = new Tab { Title = "Home" };
			homeTab.Items.Add(new ShellContent
			{
				Route = "MainPage",
				Content = new ContentPage()
			});
			tabBar.Items.Add(homeTab);

			var shell = new TestShell(tabBar);
			ShellNavigatingEventArgs capturedNavigating = null;
			bool navigatedFired = false;

			shell.Navigating += (_, args) => capturedNavigating = args;
			shell.Navigated += (_, _) => navigatedFired = true;

			await shell.CurrentItem.SendTabReselectedAsync(shell.CurrentSection);

			Assert.NotNull(capturedNavigating);
			Assert.Equal(ShellNavigationSource.ShellSectionChanged, capturedNavigating.Source);
			Assert.Equal("//MainPage", capturedNavigating.Current.Location.ToString());
			Assert.Equal("//MainPage", capturedNavigating.Target.Location.ToString());
			Assert.False(navigatedFired);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task TabReselectionHonorsControllerVeto(bool isNative, bool vetoInTabBar)
		{
			var tab = new Tab();
			tab.Items.Add(new ShellContent { Route = "VetoReselectionRoot", Content = new ContentPage() });
			var tabBar = vetoInTabBar ? new VetoReselectionTabBar() : new TabBar();
			tabBar.Items.Add(tab);
			var shell = vetoInTabBar ? new TestShell(tabBar) : new VetoReselectionShell(tabBar);
			var detail = new ContentPage();
			await shell.Navigation.PushAsync(detail);

			shell.Navigating += (_, _) => Assert.Fail("A controller veto must prevent the navigation proposal.");
			if (isNative)
				Assert.False(shell.CurrentItem.ProposeTabReselection(tab));
			else
				await shell.CurrentItem.SendTabReselectedAsync(tab);

			Assert.Equal(2, shell.Navigation.NavigationStack.Count);
			Assert.Same(detail, shell.Navigation.NavigationStack[1]);
		}

		[Fact]
		public async Task NativeTabReselectionDoesNotRewriteReentrantPopProposal()
		{
			var tabBar = new VetoReselectionTabBar();
			var section = MakeSimpleShellSection("reentrant", "root");
			tabBar.Items.Add(section);
			var shell = new TestShell(tabBar);
			var firstPage = new ContentPage();
			await shell.Navigation.PushAsync(firstPage);
			var intermediateState = shell.CurrentState.Location;
			await shell.Navigation.PushAsync(new ContentPage());

			var proposals = new List<ShellNavigatingEventArgs>();
			shell.Navigating += (_, args) => proposals.Add(args);
			tabBar.BeforeVeto = () => shell.Controller.ProposeNavigation(ShellNavigationSource.Pop, tabBar,
				section, section.CurrentItem, new Page[] { null, firstPage }, canCancel: true);

			Assert.False(tabBar.ProposeTabReselection(section));
			var proposal = Assert.Single(proposals);
			Assert.Equal(ShellNavigationSource.Pop, proposal.Source);
			Assert.Equal(intermediateState, proposal.Target.Location);
			Assert.Equal(3, shell.Navigation.NavigationStack.Count);
		}

		[Fact]
		public async Task TabReselectionProjectsRootForForwardedStackSnapshot()
		{
			var section = MakeSimpleShellSection("snapshotTab", "snapshotRoot");
			var tabBar = new SnapshotReselectionTabBar { Route = "tabs", Items = { section } };
			var shell = new TestShell(tabBar);
			var detail = new ContentPage();
			await shell.Navigation.PushAsync(detail);
			var proposals = new List<ShellNavigatingEventArgs>();
			shell.Navigating += (_, args) =>
			{
				proposals.Add(args);
				if (args.Current.Location != args.Target.Location)
					args.Cancel();
			};

			Assert.False(tabBar.ProposeTabReselection(section));

			Assert.Equal("//tabs/snapshotTab/snapshotRoot", Assert.Single(proposals).Target.Location.ToString());
			Assert.Same(detail, shell.Navigation.NavigationStack[1]);
		}

		[Theory]
		[InlineData(false, "//tabs/snapshotTab/snapshotRoot/first")]
		[InlineData(true, "//tabs/snapshotTab/snapshotRoot/first/second")]
		public async Task TabReselectionPreservesTargetForDifferentStackSnapshot(bool replacePage, string expectedTarget)
		{
			var section = MakeSimpleShellSection("snapshotTab", "snapshotRoot");
			var tabBar = new SnapshotReselectionTabBar { Route = "tabs", Items = { section } };
			var shell = new TestShell(tabBar);
			Routing.RegisterRoute("first", typeof(ContentPage));
			Routing.RegisterRoute("second", typeof(ContentPage));
			await shell.GoToAsync("first/second");
			var stack = shell.Navigation.NavigationStack.ToArray();

			var replacement = new ContentPage();
			// Keep the route unchanged so only page identity distinguishes the equal-length snapshot.
			Routing.SetRoute(replacement, "second");
			tabBar.ForwardedStack = replacePage ? [stack[0], stack[1], replacement] : stack[..^1];
			var proposals = new List<ShellNavigatingEventArgs>();
			shell.Navigating += (_, args) =>
			{
				proposals.Add(args);
				args.Cancel();
			};

			Assert.False(tabBar.ProposeTabReselection(section));

			var proposal = Assert.Single(proposals);
			Assert.Equal(ShellNavigationSource.ShellSectionChanged, proposal.Source);
			Assert.Equal(expectedTarget, proposal.Target.Location.ToString());
			Assert.Equal(stack, shell.Navigation.NavigationStack);
		}

		sealed class SnapshotReselectionTabBar : TabBar, IShellItemController
		{
			public IReadOnlyList<Page> ForwardedStack { get; set; }

			bool IShellItemController.ProposeSection(ShellSection section, bool setValue) =>
				((IShellController)Parent).ProposeNavigation(ShellNavigationSource.ShellSectionChanged, this,
					section, section.CurrentItem, ForwardedStack ?? section.Stack.ToArray(), canCancel: true);
		}

		sealed class VetoReselectionTabBar : TabBar, IShellItemController
		{
			public Action BeforeVeto { get; set; }

			bool IShellItemController.ProposeSection(ShellSection shellSection, bool setValue)
			{
				Assert.Same(CurrentItem, shellSection);
				Assert.False(setValue);
				BeforeVeto?.Invoke();
				return false;
			}
		}

		sealed class VetoReselectionShell(ShellItem item) : TestShell(item), IShellController
		{
			bool IShellController.ProposeNavigation(ShellNavigationSource source, ShellItem shellItem,
				ShellSection shellSection, ShellContent shellContent, IReadOnlyList<Page> stack, bool canCancel)
			{
				if (source != ShellNavigationSource.ShellSectionChanged)
					return true;

				Assert.Same(shellSection.Stack, stack);
				Assert.True(canCancel);
				return false;
			}
		}

		[Fact]
		public async Task TabReselectionOptOutPreservesStackAndSkipsNavigationEvents()
		{
			const string switchName = "Microsoft.Maui.RuntimeFeature.IsShellTabReselectionEnabled";
			var original = !AppContext.TryGetSwitch(switchName, out bool enabled) || enabled;
			try
			{
				AppContext.SetSwitch(switchName, false);
				var shell = new TestShell(CreateShellItem<TabBar>());
				var detail = new ContentPage();
				await shell.Navigation.PushAsync(detail);
				shell.Navigating += (_, _) => Assert.Fail("Opted-out reselection must not raise Navigating.");
				shell.Navigated += (_, _) => Assert.Fail("Opted-out reselection must not raise Navigated.");

				await shell.CurrentItem.SendTabReselectedAsync(shell.CurrentSection);

				Assert.Equal(2, shell.Navigation.NavigationStack.Count);
				Assert.Same(detail, shell.Navigation.NavigationStack[1]);
			}
			finally
			{
				AppContext.SetSwitch(switchName, original);
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task DeferredTabReselectionWaitsForApproval(bool isNative, bool cancel)
		{
			const string rootRoute = "DeferredReselectionRoot";
			const string firstRoute = "DeferredReselectionFirst";
			const string secondRoute = "DeferredReselectionSecond";
			Routing.RegisterRoute(firstRoute, typeof(ContentPage));
			Routing.RegisterRoute(secondRoute, typeof(ContentPage));
			var shell = new TestShell(new TabBar
			{
				Items = { new Tab { Items = { new ShellContent { Route = rootRoute, Content = new ContentPage() } } } }
			});
			await shell.GoToAsync($"{firstRoute}/{secondRoute}");
			var deepState = $"//{rootRoute}/{firstRoute}/{secondRoute}";
			var stack = shell.Navigation.NavigationStack.ToArray();
			var proposals = new List<ShellNavigatingEventArgs>();
			var notifications = new List<ShellNavigatedEventArgs>();
			ShellNavigatingDeferral deferral = null;
			shell.Navigating += (_, args) =>
			{
				proposals.Add(args);
				deferral = args.GetDeferral();
			};
			shell.Navigated += (_, args) => notifications.Add(args);

			if (isNative)
				Assert.False(shell.CurrentItem.ProposeTabReselection(shell.CurrentSection));
			else
				await shell.CurrentItem.SendTabReselectedAsync(shell.CurrentSection);

			var proposal = Assert.Single(proposals);
			Assert.Equal(ShellNavigationSource.ShellSectionChanged, proposal.Source);
			Assert.Equal(deepState, proposal.Current.Location.ToString());
			Assert.Equal($"//{rootRoute}", proposal.Target.Location.ToString());
			Assert.Equal(stack, shell.Navigation.NavigationStack);
			Assert.Empty(notifications);

			var deferredTask = proposal.DeferredTask;
			Assert.NotNull(deferredTask);
			if (cancel)
				Assert.True(proposal.Cancel());
			deferral.Complete();
			Assert.Equal(!cancel, await deferredTask.WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.Single(proposals);

			if (cancel)
			{
				Assert.Equal(stack, shell.Navigation.NavigationStack);
				Assert.Equal(deepState, shell.CurrentState.Location.ToString());
				Assert.Empty(notifications);
			}
			else
			{
				Assert.Same(stack[0], Assert.Single(shell.Navigation.NavigationStack));
				Assert.Equal($"//{rootRoute}", shell.CurrentState.Location.ToString());
				Assert.Equal(ShellNavigationSource.PopToRoot, Assert.Single(notifications).Source);
			}
		}

		[Fact]
		public async Task DeferredNativePopKeepsIntermediatePage()
		{
			const string rootRoute = "NativePopRoot";
			const string firstRoute = "NativePopFirst";
			const string secondRoute = "NativePopSecond";
			Routing.RegisterRoute(firstRoute, typeof(ContentPage));
			Routing.RegisterRoute(secondRoute, typeof(ContentPage));

			var shell = new TestShell(new TabBar
			{
				Items = { new Tab { Items = { new ShellContent { Route = rootRoute, Content = new ContentPage() } } } }
			});
			await shell.GoToAsync($"{firstRoute}/{secondRoute}");
			var firstPage = shell.Navigation.NavigationStack[1];
			var secondPage = shell.Navigation.NavigationStack[2];

			ShellNavigatingDeferral deferral = null;
			ShellNavigatingEventArgs proposal = null;
			var navigated = new TaskCompletionSource<ShellNavigatedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
			shell.Navigating += (_, args) =>
			{
				proposal = args;
				deferral = args.GetDeferral();
			};
			shell.Navigated += (_, args) => navigated.TrySetResult(args);
			var section = shell.CurrentSection;
			var accepted = shell.Controller.ProposeNavigation(ShellNavigationSource.Pop, shell.CurrentItem,
				section, section.CurrentItem, new Page[] { null, firstPage }, true);

			Assert.False(accepted);
			Assert.Equal($"//{rootRoute}/{firstRoute}", proposal.Target.Location.ToString());
			Assert.Same(secondPage, shell.Navigation.NavigationStack[2]);
			deferral.Complete();
			Assert.Equal(ShellNavigationSource.Pop, (await navigated.Task.WaitAsync(TimeSpan.FromSeconds(5))).Source);
			Assert.Equal(2, shell.Navigation.NavigationStack.Count);
			Assert.Equal($"//{rootRoute}/{firstRoute}", shell.CurrentState.Location.ToString());
		}

		ShellNavigatingEventArgs CreateShellNavigatedEventArgs() =>
			new ShellNavigatingEventArgs("..", "../newstate", ShellNavigationSource.Push, true);
	}
}
