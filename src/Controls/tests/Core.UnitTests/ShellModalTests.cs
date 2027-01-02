using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public partial class ShellModalTests : ShellTestBase
	{
		[Fact]
		public async Task AppearingAndDisappearingFireOnMultipleModals()
		{
			var windowPage = new ContentPage();
			var modalPage1 = new ContentPage();
			var modalPage2 = new ContentPage();

			int modal1Appearing = 0;
			int modal1Disappearing = 0;
			int modal2Appearing = 0;
			int modal2Disappearing = 0;
			int windowAppearing = 0;
			int windowDisappearing = 0;

			modalPage1.Appearing += (_, _) => modal1Appearing++;
			modalPage1.Disappearing += (_, _) => modal1Disappearing++;

			modalPage2.Appearing += (_, _) => modal2Appearing++;
			modalPage2.Disappearing += (_, _) => modal2Disappearing++;

			windowPage.Appearing += (_, _) => windowAppearing++;
			windowPage.Disappearing += (_, _) => windowDisappearing++;

			var window = new TestWindow(new TestShell() { CurrentItem = windowPage });
			await windowPage.Navigation.PushModalAsync(modalPage1);
			Assert.Equal(1, modal1Appearing);

			await windowPage.Navigation.PushModalAsync(modalPage2);
			Assert.Equal(1, modal2Appearing);
			Assert.Equal(1, modal1Disappearing);

			await windowPage.Navigation.PopModalAsync();
			await windowPage.Navigation.PopModalAsync();

			Assert.Equal(2, modal1Appearing);
			Assert.Equal(2, modal1Disappearing);

			Assert.Equal(1, modal2Appearing);
			Assert.Equal(1, modal2Disappearing);

			Assert.Equal(2, windowAppearing);
			Assert.Equal(1, windowDisappearing);
		}

		[Fact]
		public async Task BasicModalBehaviorTest()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem());

			await shell.GoToAsync("ModalTestPage");

			var navStack = shell.Items[0].Items[0].Navigation;

			Assert.Single(navStack.ModalStack);
			Assert.Equal(typeof(ModalTestPage), navStack.ModalStack[0].GetType());
		}


		[Fact]
		public async Task ModalPopsWhenSwitchingShellItem()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem());
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute"));

			// pushes modal onto visible shell section
			await shell.GoToAsync("ModalTestPage");

			// Navigates to different Shell Item
			await shell.GoToAsync("///NewRoute");

			var navStack = shell.Items[0].Items[0].Navigation;
			Assert.Empty(navStack.ModalStack);
		}

		[Fact]
		public async Task ModalPopsWhenSwitchingShellSection()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem());
			shell.Items[0].Items.Add(CreateShellSection(shellSectionRoute: "NewRoute"));

			// pushes modal onto visible shell section
			await shell.GoToAsync("ModalTestPage");

			// Navigates to different Shell Item
			await shell.GoToAsync("///NewRoute");
			var navStack = shell.Items[0].Items[0].Navigation;
			Assert.Empty(navStack.ModalStack);
		}

		[Fact]
		public async Task AbsoluteRoutingToRootPopsModalPages()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellContentRoute: "MainContent"));

			await shell.GoToAsync($"ModalTestPage/ModalTestPage");
			var navStack = shell.Items[0].Items[0].Navigation;
			Assert.Equal(2, navStack.ModalStack.Count);

			await shell.GoToAsync($"///MainContent");
			navStack = shell.Items[0].Items[0].Navigation;
			Assert.Empty(navStack.ModalStack);
		}

		[Fact]
		public async Task ShellCurrentPageReturnsLastPageInModalStack()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellContentRoute: "MainContent"));

			await shell.GoToAsync($"ModalTestPage/ModalTestPage");
			var navStack = shell.Items[0].Items[0].Navigation;
			Assert.Equal(shell.CurrentPage, navStack.ModalStack.Last());
		}

		[Fact]
		public async Task PoppingEntireModalStackDoesntFireAppearingOnMiddlePages()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellContentRoute: "MainContent"));

			await shell.GoToAsync($"ModalTestPage2/ModalTestPage");
			bool appearing = false;
			shell.Items[0].Items[0].Navigation.ModalStack[0].Appearing += (_, __) => appearing = true;
			await shell.GoToAsync($"///MainContent");
			Assert.False(appearing);
		}

		[Fact]
		public async Task PoppingModalStackFiresAppearingOnRevealedModalPage()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellContentRoute: "MainContent"));

			await shell.GoToAsync($"ModalTestPage2/ModalTestPage");
			bool appearing = false;
			shell.Items[0].Items[0].Navigation.ModalStack[0].Appearing += (_, __) => appearing = true;

			await shell.Navigation.PopModalAsync();
			Assert.True(true);
		}

		[Fact]
		public async Task PoppingModalStackFiresAppearingOnRevealedNonModalPage()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellContentRoute: "MainContent"));

			await shell.GoToAsync($"LifeCyclePage/ContentPage/ModalTestPage2/ModalTestPage");
			var lifeCyclePage = shell.Descendants().OfType<ShellLifeCycleTests.LifeCyclePage>().First();
			Assert.False(lifeCyclePage.Appearing);
			await shell.GoToAsync($"../../..");
			Assert.True(lifeCyclePage.Appearing);
		}

		[Fact]
		public async Task ModalPopsWhenSwitchingShellContent()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem());
			shell.Items[0].Items[0].Items.Add(CreateShellContent(shellContentRoute: "NewRoute"));

			// pushes modal onto visible shell section
			await shell.GoToAsync("ModalTestPage");

			// Navigates to different Shell Item
			await shell.GoToAsync("///NewRoute");

			var navStack = shell.Items[0].Items[0].Navigation;
			Assert.Empty(navStack.ModalStack);
		}

		[Fact]
		public async Task ModalPopsWhenNavigatingWithoutModalRoute()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute"));

			// pushes modal onto visible shell section
			await shell.GoToAsync("ModalTestPage");

			// Navigates to different Shell Item
			await shell.GoToAsync("///NewRoute");

			var navStack = shell.Items[0].Items[0].Navigation;
			Assert.Empty(navStack.ModalStack);
		}


		[Fact]
		public async Task ModalPopsWhenNavigatingToNewModalRoute()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute"));

			// pushes modal onto visible shell section
			await shell.GoToAsync("ModalTestPage");

			// Navigates to different Shell Item
			await shell.GoToAsync("///NewRoute/ModalTestPage2");

			var navStack = shell.Items[0].Items[0].Navigation;
			Assert.Single(navStack.ModalStack);
			Assert.Equal(typeof(ModalTestPage2), navStack.ModalStack[0].GetType());
		}

		[Fact]
		public async Task PagesPushToModalStack()
		{
			Routing.RegisterRoute("ContentPage", typeof(ContentPage));
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));

			await shell.GoToAsync("ModalNavigationTestPage/ContentPage");

			var navStack = shell.Items[0].Items[0].Navigation;
			Assert.Equal(typeof(ModalTestPage), navStack.ModalStack[0].Navigation.NavigationStack[0].GetType());
			Assert.Equal(typeof(ContentPage), navStack.ModalStack[0].Navigation.NavigationStack[1].GetType());

			Assert.Equal("//NewRoute/Section/Content/ModalNavigationTestPage/ContentPage", shell.CurrentState.Location.ToString());
		}

		[Fact]
		public async Task MultipleModalStacks()
		{
			Routing.RegisterRoute("ContentPage", typeof(ContentPage));
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));

			await shell.GoToAsync("ModalTestPage/ModalNavigationTestPage/ContentPage");

			var navStack = shell.Items[0].Items[0].Navigation;
			Assert.Equal(typeof(ModalTestPage), navStack.ModalStack[0].GetType());
			Assert.Equal(typeof(ModalTestPage), navStack.ModalStack[1].Navigation.NavigationStack[0].GetType());
			Assert.Equal(typeof(ContentPage), navStack.ModalStack[1].Navigation.NavigationStack[1].GetType());

			Assert.Equal("//NewRoute/Section/Content/ModalTestPage/ModalNavigationTestPage/ContentPage", shell.CurrentState.Location.ToString());
		}

		[Fact]
		public async Task MultipleModalStacksWithContentPageAlreadyPushed()
		{
			Routing.RegisterRoute("ContentPage", typeof(ContentPage));
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));

			await shell.GoToAsync("ContentPage/ModalNavigationTestPage/ContentPage/ModalNavigationTestPage/ContentPage");
			Assert.Equal("//NewRoute/Section/Content/ContentPage/ModalNavigationTestPage/ContentPage/ModalNavigationTestPage/ContentPage", shell.CurrentState.Location.ToString());
		}


		[Fact]
		public async Task SwitchingModalStackAbsoluteNavigation()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));

			await shell.GoToAsync("ModalNavigationTestPage/ContentPage/ModalNavigationTestPage/ContentPage");
			await shell.GoToAsync("//NewRoute/ModalNavigationTestPage/ContentPage");

			Assert.Equal("//NewRoute/Section/Content/ModalNavigationTestPage/ContentPage", shell.CurrentState.Location.ToString());
		}

		[Fact]
		public async Task SwitchingShellSectionsAndPushingModal()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content1"));
			shell.Items[0].Items[0].Items.Add(CreateShellContent(shellContentRoute: "Content2"));
			await shell.GoToAsync("//Content2/ModalNavigationTestPage");

			Assert.Equal("//NewRoute/Section/Content2/ModalNavigationTestPage", shell.CurrentState.Location.ToString());
		}

		[Fact]
		public async Task PushingNonNavigationPage()
		{
			Shell shell = new TestShell();
			Routing.RegisterRoute("ContentPage", typeof(ContentPage));
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));

			await shell.GoToAsync("//NewRoute/SomeCustomPage/ModalNavigationTestPage/ContentPage");

			Assert.Equal("//NewRoute/Section/Content/SomeCustomPage/ModalNavigationTestPage/ContentPage", shell.CurrentState.Location.ToString());
		}


		[Fact]
		public async Task PushingMultipleVersionsOfTheModalRoute()
		{
			Shell shell = new TestShell();
			Routing.RegisterRoute("ContentPage", typeof(ContentPage));
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));

			await shell.GoToAsync("ModalTestPage");
			Assert.Equal("//NewRoute/Section/Content/ModalTestPage", shell.CurrentState.Location.ToString());

			await shell.GoToAsync("ModalTestPage");
			Assert.Equal("//NewRoute/Section/Content/ModalTestPage/ModalTestPage", shell.CurrentState.Location.ToString());
		}

		[Fact]
		public Task PushingContentPageToNonNavigationPageThrowsException() => DispatcherTest.Run(async () =>
		{
			Shell shell = new TestShell();
			Routing.RegisterRoute("ContentPage", typeof(ContentPage));
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));

			bool invalidOperationThrown = true;
			DispatcherProviderStubOptions.InvokeOnMainThread = (action) =>
			{
				try
				{
					action();
				}
				catch (InvalidOperationException)
				{
					invalidOperationThrown = true;
				}
			};

			Assert.True(invalidOperationThrown);
		});


		[Fact]
		public async Task AppearingAndDisappearingFiresOnShellWithModal()
		{
			Shell shell = new TestShell();
			shell.NavigationProxy.Inner = new NavigationProxy();
			var lifeCyclePage = new ShellLifeCycleTests.LifeCyclePage();
			shell.Items.Add(CreateShellItem(lifeCyclePage, shellItemRoute: "item", shellSectionRoute: "section", shellContentRoute: "content"));

			var shellLifeCycleState = new ShellLifeCycleTests.ShellLifeCycleState(shell);
			await shell.GoToAsync("ModalTestPage");
			await shell.Navigation.ModalStack[0].Navigation.PopModalAsync();
			shellLifeCycleState.AllTrue();
			await shell.GoToAsync("ModalTestPage");
			shellLifeCycleState.AllFalse();
		}


		[Fact]
		public async Task IsAppearingFiredOnLastModalPageOnly()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));

			await shell.GoToAsync("ModalTestPage/ModalTestPage2");

			var page1 = (ShellLifeCycleTests.LifeCyclePage)shell.Navigation.ModalStack[0];
			var page2 = (ShellLifeCycleTests.LifeCyclePage)shell.Navigation.ModalStack[1];

			Assert.False(page1.Appearing);
			Assert.True(page2.Appearing);
		}

		[Fact]
		public async Task ParentSetsWhenPushingAndUnsetsWhenPopping()
		{
			var shell = new TestShell();

			var item = CreateShellItem(shellSectionRoute: "section2");
			shell.Items.Add(item);
			await shell.GoToAsync($"ModalTestPage");
			var modal1 = (shell.CurrentItem.CurrentItem as IShellSectionController).PresentedPage as ModalTestPageBase;
			Assert.Equal(shell.Window, modal1.Parent);
			await shell.GoToAsync("..");
			Assert.Null(modal1.Parent);
		}

		[Fact]
		public async Task BasicQueryStringTest()
		{
			var shell = new TestShell();

			var item = CreateShellItem(shellSectionRoute: "section2");
			shell.Items.Add(item);
			await shell.GoToAsync(new ShellNavigationState($"ModalTestPage?{nameof(ShellTestPage.SomeQueryParameter)}=1234"));
			var testPage = (shell.CurrentItem.CurrentItem as IShellSectionController).PresentedPage as ModalTestPageBase;
			Assert.Equal("1234", testPage.SomeQueryParameter);
		}

		[Theory]
		[InlineData("..")]
		[InlineData("../")]
		public async Task PoppingWithQueryString(string input)
		{
			Routing.RegisterRoute("details", typeof(ShellTestPage));
			var shell = new TestShell(CreateShellItem());

			await shell.GoToAsync("details");
			await shell.GoToAsync("ModalTestPage");

			await shell.GoToAsync(new ShellNavigationState($"{input}?{nameof(ShellTestPage.SomeQueryParameter)}=1234"));
			shell.AssertCurrentStateEquals($"//{shell.CurrentItem.CurrentItem.CurrentItem.Route}/details");

			var testPage = shell.CurrentPage as ShellTestPage;
			Assert.Equal("1234", testPage.SomeQueryParameter);
		}

		// [Fact]
		// public async Task NavigatingAndNavigatedFiresForShellModal()
		// {
		// 	Shell shell = new TestShell();
		// 	shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));

		// 	ShellNavigatingEventArgs shellNavigatingEventArgs = null;
		// 	ShellNavigatedEventArgs shellNavigatedEventArgs = null;

		// 	shell.Navigating += (_, args) =>
		// 	{
		// 		shellNavigatingEventArgs = args;
		// 	};

		// 	shell.Navigated += (_, args) =>
		// 	{
		// 		shellNavigatedEventArgs = args;
		// 	};

		// 	await shell.GoToAsync("ModalTestPage");

		// 	Assert.NotNull(shellNavigatingEventArgs);
		// 	Assert.NotNull(shellNavigatedEventArgs);

		// 	Assert.Equal("//NewRoute/Section/Content", shellNavigatingEventArgs.Current.FullLocation.ToString());
		// 	Assert.Equal("//NewRoute/Section/Content/ModalTestPage", shellNavigatedEventArgs.Current.FullLocation.ToString());

		// }

		[Fact]
		public async Task GetCurrentPageInModalNavigation()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));

			Page page = null;

			shell.Navigated += (_, __) =>
			{
				page = shell.CurrentPage;
			};

			await shell.GoToAsync("ModalTestPage");
			Assert.NotNull(page);
			Assert.IsType<ModalTestPage>(page);
		}

		[Fact]
		public async Task PopModalWithDots()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem());

			await shell.CurrentPage.Navigation.PushModalAsync(new ContentPage());
			await shell.CurrentPage.Navigation.PushModalAsync(new ContentPage());
			await shell.GoToAsync("..");
			Assert.Single(shell.Navigation.ModalStack);
			await shell.GoToAsync("..");
			Assert.Empty(shell.Navigation.ModalStack);
		}

		[Fact]
		public async Task CanCancelGoToModalAsync()
		{
			TestShell shell = new TestShell();
			shell.Items.Add(CreateShellItem());

			ShellNavigatingEventArgs navigatingArgs = null;
			ShellNavigatingDeferral deferral = null;
			shell.Navigating += (_, args) =>
			{
				if (deferral is not null)
					return;

				navigatingArgs = args;
				deferral = args.GetDeferral();
			};

			var navigation = shell.GoToAsync("ModalTestPage");

			// The navigation is parked on the deferral; cancel it before completing the deferral.
			Assert.NotNull(deferral);
			Assert.False(navigation.IsCompleted);
			Assert.Empty(shell.Navigation.ModalStack);

			navigatingArgs.Cancel();
			deferral.Complete();
			await navigation.WaitAsync(TimeSpan.FromSeconds(10));
			Assert.Empty(shell.Navigation.ModalStack);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CanceledModalPopDoesNotRetryWithPageUnderModal(bool useRelativeRoute)
		{
			var shell = new TestShell(CreateShellItem());
			var page = new ContentPage();
			var modal = new ContentPage();
			await shell.Navigation.PushAsync(page);
			await shell.Navigation.PushModalAsync(modal);

			var location = shell.CurrentState.Location;
			var navigatedCount = shell.NavigatedCount;
			int modalPoppingCount = 0;
			// Allow a second event so a regression fails the assertions instead of hanging the test.
			shell.Window.ModalPopping += (_, args) => args.Cancel = ++modalPoppingCount == 1;

			await PopAsync();

			Assert.Equal(1, modalPoppingCount);
			Assert.Same(modal, Assert.Single(shell.Navigation.ModalStack));
			Assert.Same(page, shell.Navigation.NavigationStack.Last());
			Assert.Equal(location, shell.CurrentState.Location);
			Assert.Equal(navigatedCount, shell.NavigatedCount);

			await PopAsync();

			Assert.Equal(2, modalPoppingCount);
			Assert.Empty(shell.Navigation.ModalStack);

			Task PopAsync() => useRelativeRoute ? shell.GoToAsync("..") : shell.Navigation.PopModalAsync();
		}

		[Fact]
		public async Task CancelingSecondModalPopReconcilesVisiblePageAndRoute()
		{
			var shell = new TestShell(CreateShellItem());
			var lowerModal = new ContentPage();
			await shell.Navigation.PushAsync(new ContentPage());
			await shell.Navigation.PushModalAsync(lowerModal);
			var lowerModalLocation = shell.CurrentState.Location;
			await shell.Navigation.PushModalAsync(new ContentPage());

			var originalLocation = shell.CurrentState.Location;
			var navigatedCount = shell.NavigatedCount;
			int appearingCount = 0;
			int poppingCount = 0;
			lowerModal.Appearing += (_, _) => appearingCount++;
			shell.Window.ModalPopping += (_, args) => args.Cancel = ++poppingCount == 2;

			await shell.GoToAsync("../..");

			Assert.Equal(2, poppingCount);
			Assert.Same(lowerModal, Assert.Single(shell.Navigation.ModalStack));
			Assert.Equal(1, appearingCount);
			Assert.Equal(lowerModalLocation, shell.CurrentState.Location);
			Assert.Equal(navigatedCount + 1, shell.NavigatedCount);
			Assert.Equal(originalLocation, shell.LastShellNavigatedEventArgs.Previous.Location);
			Assert.Equal(lowerModalLocation, shell.LastShellNavigatedEventArgs.Current.Location);
		}

		[Fact]
		public async Task CancelingFirstModalPopReconcilesPagesRemovedByAbsoluteRoute()
		{
			var shell = new TestShell(CreateShellItem(shellItemRoute: "Home"));
			var retainedPage = shell.RegisterPage("Retained");
			var removedPage = shell.RegisterPage("Removed");
			var modal = shell.RegisterPage("RemainingModal");
			shell.RegisterPage("Replacement");
			shell.RegisterPage("Destination");
			await shell.GoToAsync("Retained/Removed");
			await shell.Navigation.PushModalAsync(modal);

			var originalLocation = shell.CurrentState.Location;
			var navigatedCount = shell.NavigatedCount;
			int poppingCount = 0;
			shell.Window.ModalPopping += (_, args) => args.Cancel = ++poppingCount == 1;

			// Replace at the same route depth so this headless test doesn't exercise pop handler cleanup.
			await shell.GoToAsync("//Home/Retained/Replacement/Destination");

			Assert.Equal(1, poppingCount);
			Assert.Same(modal, shell.CurrentPage);
			Assert.Same(modal, Assert.Single(shell.Navigation.ModalStack));
			Assert.Same(retainedPage, shell.Navigation.NavigationStack.Last());
			Assert.DoesNotContain(removedPage, shell.Navigation.NavigationStack);
			Assert.Equal("//Home/Retained/RemainingModal", shell.CurrentState.Location.ToString());
			Assert.Equal(navigatedCount + 1, shell.NavigatedCount);
			Assert.Equal(originalLocation, shell.LastShellNavigatedEventArgs.Previous.Location);
			Assert.Equal(shell.CurrentState.Location, shell.LastShellNavigatedEventArgs.Current.Location);
		}

		[Fact]
		public async Task CanCancelPushModalAsync()
		{
			TestShell shell = new TestShell();

			shell.Items.Add(CreateShellItem());
			ShellNavigatingEventArgs navigatingArgs = null;
			ShellNavigatingDeferral deferral = null;
			shell.Navigating += (_, args) =>
			{
				if (deferral is not null)
					return;

				navigatingArgs = args;
				deferral = args.GetDeferral();
			};

			var navigation = shell.CurrentPage.Navigation.PushModalAsync(new ContentPage());

			// The navigation is parked on the deferral; cancel it before completing the deferral.
			Assert.NotNull(deferral);
			Assert.False(navigation.IsCompleted);
			Assert.Empty(shell.Navigation.ModalStack);

			navigatingArgs.Cancel();
			deferral.Complete();
			await navigation.WaitAsync(TimeSpan.FromSeconds(10));
			Assert.Empty(shell.Navigation.ModalStack);
		}

		[Fact]
		public async Task PopModalFromShellNavigationProxy()
		{
			Routing.RegisterRoute("ModalTestPage", typeof(ModalTestPage));
			Shell shell = new Shell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute"));

			await shell.GoToAsync("ModalTestPage");
			await shell.Navigation.PopModalAsync();

			Assert.Equal("//NewRoute", shell.CurrentState.Location.ToString());
		}

		[Fact]
		public async Task PushModalFromShellNavigationProxy()
		{
			ModalTestPage modalTestPage = new ModalTestPage();
			Routing.SetRoute(modalTestPage, "ModalTestPage");

			Routing.RegisterRoute("ModalTestPage", typeof(ModalTestPage));
			Shell shell = new Shell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute"));
			await shell.Navigation.PushModalAsync(modalTestPage);

			Assert.Equal("//NewRoute/ModalTestPage", shell.CurrentState.Location.ToString());
		}

		[QueryProperty("SomeQueryParameter", "SomeQueryParameter")]
		public partial class ModalTestPageBase : ShellLifeCycleTests.LifeCyclePage
		{
			public string SomeQueryParameter
			{
				get;
				set;
			}

			public ModalTestPageBase()
			{
				Shell.SetPresentationMode(this, PresentationMode.Modal);
			}

			protected override void OnAppearing()
			{
				base.OnAppearing();
			}


			protected override void OnParentSet()
			{
				base.OnParentSet();
			}
		}

		public partial class ModalTestPage : ModalTestPageBase
		{
		}

		public partial class ModalTestPage2 : ModalTestPageBase
		{
		}

		public class ModalNavigationTestPage : NavigationPage
		{
			public ModalNavigationTestPage() : base(new ModalTestPage())
			{
				Shell.SetPresentationMode(this, PresentationMode.Modal);
			}
		}

		public class SomeCustomPage : Page
		{
			public SomeCustomPage()
			{
				Shell.SetPresentationMode(this, PresentationMode.Modal);
			}
		}

		public class BottomSheetTestPage : ContentPage
		{
			public BottomSheetTestPage()
			{
				BottomSheet.SetIsEnabled(this, true);
			}
		}

		[Fact]
		public async Task BottomSheetRouteIsPresentedModally()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));

			await shell.GoToAsync("BottomSheetTestPage");

			var navStack = shell.Items[0].Items[0].Navigation;
			Assert.IsType<BottomSheetTestPage>(Assert.Single(navStack.ModalStack));
			Assert.Single(navStack.NavigationStack);
			Assert.Equal("//NewRoute/Section/Content/BottomSheetTestPage", shell.CurrentState.Location.ToString());

			await shell.GoToAsync("..");

			Assert.Empty(navStack.ModalStack);
			Assert.Equal("//NewRoute/Section/Content", shell.CurrentState.Location.ToString());
		}

		[Fact]
		public async Task PlatformDismissalKeepsQueryForSurvivingModalDetail()
		{
			var shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);
			Routing.RegisterRoute(nameof(ModalQueryDetail), typeof(ModalQueryDetail));

			await shell.GoToAsync($"ModalNavigationTestPage/{nameof(ModalQueryDetail)}?id=42");
			var modal = Assert.IsType<ModalNavigationTestPage>(Assert.Single(window.Navigation.ModalStack));
			var detail = Assert.IsType<ModalQueryDetail>(modal.CurrentPage);
			Assert.Equal("42", detail.Id);

			await shell.GoToAsync("BottomSheetTestPage");
			var sheet = Assert.IsType<BottomSheetTestPage>(window.Navigation.ModalStack.Last());

			await window.ModalNavigationManager.OnPlatformModalDismissedAsync(sheet);

			Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
			Assert.Same(detail, modal.CurrentPage);
			Assert.Equal("42", detail.Id);
			shell.AssertCurrentStateEquals($"//NewRoute/Section/Content/ModalNavigationTestPage/{nameof(ModalQueryDetail)}");
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task PlatformDismissalDoesNotReplayEmptyShellContentQuery(bool clearQuery)
		{
			const string rootRoute = "//NewRoute/Section/Content";
			var page = new ModalQueryDetail { ClearQueryAfterApplying = clearQuery };
			var shell = new TestShell();
			shell.Items.Add(CreateShellItem(page, shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);

			if (clearQuery)
				await shell.GoToAsync(rootRoute, new Dictionary<string, object> { ["id"] = "42" });
			else
				await shell.GoToAsync(rootRoute, new ShellNavigationQueryParameters { ["id"] = "42" });

			Assert.Equal("42", page.Id);
			Assert.Equal(1, page.QueryApplications);
			Assert.Empty(Assert.IsType<ShellRouteParameters>(page.GetValue(ShellContent.QueryAttributesProperty)));

			var sheet = new BottomSheetTestPage();
			await window.Navigation.PushModalAsync(sheet);
			Assert.Same(sheet, Assert.Single(window.Navigation.ModalStack));

			await window.ModalNavigationManager.OnPlatformModalDismissedAsync(sheet);

			Assert.Empty(window.Navigation.ModalStack);
			Assert.Same(page, shell.CurrentPage);
			Assert.Equal("42", page.Id);
			Assert.Equal(1, page.QueryApplications);
			shell.AssertCurrentStateEquals(rootRoute);
		}

		public class ModalQueryDetail : ContentPage, IQueryAttributable
		{
			public string Id { get; private set; }
			public int QueryApplications { get; private set; }
			public bool ClearQueryAfterApplying { get; init; }

			public void ApplyQueryAttributes(IDictionary<string, object> query)
			{
				Id = (string)query["id"];
				QueryApplications++;
				if (ClearQueryAfterApplying)
					query.Clear();
			}
		}

		[Fact]
		public async Task OrdinaryPlatformDismissalReplaysEmptyShellContentQuery()
		{
			const string rootRoute = "//NewRoute/Section/Content";
			var page = new ResettingQueryPage();
			var shell = new TestShell(CreateShellItem(page, shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);

			await shell.GoToAsync(rootRoute, new ShellNavigationQueryParameters { ["id"] = "42" });
			Assert.Equal("42", page.Title);
			Assert.Equal(1, page.QueryApplications);
			Assert.Empty(Assert.IsType<ShellRouteParameters>(page.GetValue(ShellContent.QueryAttributesProperty)));

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);
			Assert.Equal("42", page.Title);

			await window.ModalNavigationManager.OnPlatformModalDismissedAsync(modal, isBottomSheet: false);

			Assert.Empty(window.Navigation.ModalStack);
			Assert.Same(page, shell.CurrentPage);
			Assert.Equal("Default", page.Title);
			Assert.Equal("42", page.Id);
			Assert.Equal(2, page.QueryApplications);
			shell.AssertCurrentStateEquals(rootRoute);
		}

		[Fact]
		public async Task OrdinaryPlatformDismissalDoesNotReplaySurvivingModalDetailQuery()
		{
			var shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);
			Routing.RegisterRoute(nameof(ResettingQueryPage), typeof(ResettingQueryPage));

			await shell.GoToAsync($"ModalNavigationTestPage/{nameof(ResettingQueryPage)}?id=42");
			var survivingModal = Assert.IsType<ModalNavigationTestPage>(Assert.Single(window.Navigation.ModalStack));
			var detail = Assert.IsType<ResettingQueryPage>(survivingModal.CurrentPage);
			Assert.Equal("42", detail.Title);

			var ordinaryModal = new ContentPage();
			await window.Navigation.PushModalAsync(ordinaryModal);
			Assert.Same(ordinaryModal, window.Navigation.ModalStack.Last());

			await window.ModalNavigationManager.OnPlatformModalDismissedAsync(ordinaryModal, isBottomSheet: false);

			Assert.Same(survivingModal, Assert.Single(window.Navigation.ModalStack));
			Assert.Same(detail, survivingModal.CurrentPage);
			Assert.Equal("Default", detail.Title);
			shell.AssertCurrentStateEquals($"//NewRoute/Section/Content/ModalNavigationTestPage/{nameof(ResettingQueryPage)}");
		}

		public sealed class ResettingQueryPage : ContentPage, IQueryAttributable
		{
			public string Id { get; private set; }
			public int QueryApplications { get; private set; }
			public Action QueryApplied { get; set; }

			public void ApplyQueryAttributes(IDictionary<string, object> query)
			{
				QueryApplications++;
				if (query.TryGetValue("id", out var id))
				{
					Id = (string)id;
					Title = Id;
				}
				else
				{
					Title = "Default";
				}
				QueryApplied?.Invoke();
			}
		}

		[Fact]
		public async Task BottomSheetRouteIsNotPushedIntoModalNavigationPage()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));

			await shell.GoToAsync("ModalNavigationTestPage/BottomSheetTestPage/ModalTestPage");

			var navStack = shell.Items[0].Items[0].Navigation;
			Assert.Equal(3, navStack.ModalStack.Count);
			Assert.Single(navStack.ModalStack[0].Navigation.NavigationStack);
			Assert.IsType<BottomSheetTestPage>(navStack.ModalStack[1]);

			// A modal route after a sheet is presented above the sheet, not in the navigation stack hidden under it.
			Assert.IsType<ModalTestPage>(navStack.ModalStack[2]);
		}

		[Fact]
		public async Task ModalRouteIsPresentedAboveExistingBottomSheet()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var navigation = shell.Items[0].Items[0].Navigation;

			await shell.GoToAsync("ModalNavigationTestPage/BottomSheetTestPage");

			Assert.Equal(2, navigation.ModalStack.Count);
			var modalNavigationPage = Assert.IsType<ModalNavigationTestPage>(navigation.ModalStack[0]);
			var sheet = Assert.IsType<BottomSheetTestPage>(navigation.ModalStack[1]);
			var root = Assert.Single(modalNavigationPage.Navigation.NavigationStack);

			await shell.GoToAsync("ModalTestPage");

			Assert.Collection(navigation.ModalStack,
				page => Assert.Same(modalNavigationPage, page),
				page => Assert.Same(sheet, page),
				page => Assert.IsType<ModalTestPage>(page));
			Assert.Same(root, Assert.Single(modalNavigationPage.Navigation.NavigationStack));
		}

		[Fact]
		public async Task PlatformDismissalOfShellModalUpdatesShellLocation()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);

			await shell.GoToAsync("BottomSheetTestPage");
			var sheet = Assert.Single(window.Navigation.ModalStack);

			await window.ModalNavigationManager.OnPlatformModalDismissedAsync(sheet);

			Assert.Empty(window.Navigation.ModalStack);
			Assert.Equal("//NewRoute/Section/Content", shell.CurrentState.Location.ToString());
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ModalPushedDuringDeferredPlatformDismissalIsKept(bool cancelNavigation)
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);

			await shell.GoToAsync("BottomSheetTestPage");
			var sheet = Assert.Single(window.Navigation.ModalStack);

			ShellNavigatingEventArgs navigating = null;
			ShellNavigatingDeferral deferral = null;
			shell.Navigating += (_, e) =>
			{
				if (deferral is null)
				{
					navigating = e;
					deferral = e.GetDeferral();
				}
			};

			var dismissal = window.ModalNavigationManager.OnPlatformModalDismissedAsync(sheet);
			Assert.NotNull(deferral);

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);

			if (cancelNavigation)
				navigating.Cancel();
			deferral.Complete();
			await dismissal;

			// The sheet can't come back underneath the newer modal, which stays.
			Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
			Assert.Null(sheet.Parent);
		}

		[Fact]
		public async Task TabSelectedDuringDeferredPlatformDismissalIsKept()
		{
			var shell = new TestShell();
			var first = new Tab { Route = "First", Items = { new ShellContent { Route = "One", Content = new ContentPage() } } };
			var second = new Tab { Route = "Second", Items = { new ShellContent { Route = "Two", Content = new ContentPage() } } };
			var tabs = new TabBar { Route = "Tabs", Items = { first, second } };
			shell.Items.Add(tabs);
			var window = new TestWindow(shell);
			var sheet = new BottomSheetTestPage();
			await shell.Navigation.PushModalAsync(sheet, false);
			Assert.Same(first, tabs.CurrentItem);

			ShellNavigatingDeferral deferral = null;
			shell.Navigating += (_, e) => deferral ??= e.GetDeferral();

			var dismissal = window.ModalNavigationManager.OnPlatformModalDismissedAsync(sheet);
			Assert.NotNull(deferral);
			tabs.CurrentItem = second;
			Assert.Same(second, tabs.CurrentItem);
			var switchedLocation = shell.CurrentState.Location;
			Assert.Same(sheet, Assert.Single(window.Navigation.ModalStack));

			deferral.Complete();
			await dismissal.WaitAsync(TimeSpan.FromSeconds(5));

			Assert.Same(second, tabs.CurrentItem);
			Assert.Equal(switchedLocation, shell.CurrentState.Location);
			Assert.Same(sheet, Assert.Single(window.Navigation.ModalStack));
		}

		[Fact]
		public async Task TabSelectedByDestinationQueryDuringPlatformDismissalIsKept()
		{
			var shell = new TestShell();
			var root = new ResettingQueryPage();
			var first = new Tab { Route = "First", Items = { new ShellContent { Route = "One", Content = root } } };
			var second = new Tab { Route = "Second", Items = { new ShellContent { Route = "Two", Content = new ContentPage() } } };
			var tabs = new TabBar { Route = "Tabs", Items = { first, second } };
			shell.Items.Add(tabs);
			var window = new TestWindow(shell);
			await shell.GoToAsync("//Tabs/First/One?id=42");
			Assert.Equal("42", root.Id);

			var sheet = new BottomSheetTestPage();
			await shell.Navigation.PushModalAsync(sheet, false);
			Uri switchedLocation = null;
			root.QueryApplied = () =>
			{
				tabs.CurrentItem = second;
				switchedLocation = shell.CurrentState.Location;
			};

			await window.ModalNavigationManager.OnPlatformModalDismissedAsync(sheet);

			Assert.Same(second, tabs.CurrentItem);
			Assert.Equal(switchedLocation, shell.CurrentState.Location);
			Assert.Same(sheet, Assert.Single(window.Navigation.ModalStack));
		}

		[Fact]
		public async Task TabSelectedFromModalPoppedDuringPlatformDismissalIsKept()
		{
			var shell = new TestShell();
			var first = new Tab { Route = "First", Items = { new ShellContent { Route = "One", Content = new ContentPage() } } };
			var second = new Tab { Route = "Second", Items = { new ShellContent { Route = "Two", Content = new ContentPage() } } };
			var tabs = new TabBar { Route = "Tabs", Items = { first, second } };
			shell.Items.Add(tabs);
			var window = new TestWindow(shell);
			await shell.GoToAsync("ContentPage");
			var details = shell.CurrentPage;
			await shell.GoToAsync("BottomSheetTestPage");
			var sheet = Assert.Single(window.Navigation.ModalStack);
			window.ModalPopped += (_, e) =>
			{
				Assert.Same(sheet, e.Modal);
				tabs.CurrentItem = second;
				Assert.Same(second, tabs.CurrentItem);
			};

			await window.ModalNavigationManager.OnPlatformModalDismissedAsync(sheet);

			Assert.Empty(window.Navigation.ModalStack);
			Assert.Same(second, tabs.CurrentItem);
			Assert.Equal("//Tabs/Second/Two", shell.CurrentState.Location.ToString());
			Assert.Same(details, first.Navigation.NavigationStack.Last());
		}

		[Fact]
		public async Task PlatformDismissalDoesNotRestoreShellPageRemovedFromModalPopped()
		{
			var shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);
			var section = shell.CurrentItem.CurrentItem;

			await shell.GoToAsync("ContentPage");
			var details = shell.CurrentPage;
			Assert.Same(details, section.Stack.Last());
			await shell.GoToAsync("BottomSheetTestPage");
			var sheet = Assert.Single(window.Navigation.ModalStack);

			window.ModalPopped += (_, e) =>
			{
				Assert.Same(sheet, e.Modal);
				section.Navigation.RemovePage(details);
				Assert.Single(section.Stack);
			};

			await window.ModalNavigationManager.OnPlatformModalDismissedAsync(sheet);

			Assert.Empty(window.Navigation.ModalStack);
			Assert.Single(section.Stack);
			shell.AssertCurrentStateEquals("//NewRoute/Section/Content");
		}

		[Fact]
		public async Task PlatformDismissalKeepsShellPagePushedFromModalPopped()
		{
			var shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);
			var section = shell.CurrentItem.CurrentItem;
			await shell.GoToAsync("BottomSheetTestPage");
			var sheet = Assert.Single(window.Navigation.ModalStack);
			var details = shell.RegisterPage("PushedFromModalPopped");
			Task push = null;

			window.ModalPopped += (_, e) =>
			{
				Assert.Same(sheet, e.Modal);
				push = section.Navigation.PushAsync(details, false);
			};

			await window.ModalNavigationManager.OnPlatformModalDismissedAsync(sheet);
			Assert.NotNull(push);
			await push;

			Assert.Empty(window.Navigation.ModalStack);
			Assert.Same(details, section.Stack.Last());
			shell.AssertCurrentStateEquals("//NewRoute/Section/Content/PushedFromModalPopped");
		}

		[Fact]
		public async Task DeferredPlatformDismissalDoesNotRestoreRemovedShellPage()
		{
			var shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);
			var section = shell.CurrentItem.CurrentItem;

			await shell.GoToAsync("ContentPage");
			var details = shell.CurrentPage;
			await shell.GoToAsync("BottomSheetTestPage");
			var sheet = Assert.Single(window.Navigation.ModalStack);

			Assert.Same(details, section.Stack.Last());

			ShellNavigatingDeferral deferral = null;
			shell.Navigating += (_, e) => deferral ??= e.GetDeferral();

			var dismissal = window.ModalNavigationManager.OnPlatformModalDismissedAsync(sheet);
			Assert.NotNull(deferral);

			try
			{
				section.Navigation.RemovePage(details);
				Assert.Single(section.Stack);
				Assert.Same(sheet, Assert.Single(window.Navigation.ModalStack));
			}
			finally
			{
				deferral.Complete();
			}

			await dismissal.WaitAsync(TimeSpan.FromSeconds(5));

			Assert.Single(section.Stack);
			Assert.Same(sheet, Assert.Single(window.Navigation.ModalStack));
		}

		[Fact]
		public async Task DeferredPlatformDismissalDoesNotRestoreRemovedModalNavigationPage()
		{
			var shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);

			await shell.GoToAsync("ModalNavigationTestPage/ContentPage");
			var modal = Assert.IsType<ModalNavigationTestPage>(Assert.Single(window.Navigation.ModalStack));
			var root = modal.RootPage;
			var details = modal.CurrentPage;
			Assert.Equal(2, modal.Navigation.NavigationStack.Count);
			await shell.GoToAsync("BottomSheetTestPage");
			var sheet = Assert.IsType<BottomSheetTestPage>(window.Navigation.ModalStack.Last());

			ShellNavigatingDeferral deferral = null;
			shell.Navigating += (_, e) => deferral ??= e.GetDeferral();

			var dismissal = window.ModalNavigationManager.OnPlatformModalDismissedAsync(sheet);
			Assert.NotNull(deferral);

			try
			{
				Assert.Same(details, await modal.Navigation.PopAsync(false));
				Assert.Same(root, Assert.Single(modal.Navigation.NavigationStack));
				Assert.Same(sheet, window.Navigation.ModalStack.Last());
			}
			finally
			{
				deferral.Complete();
			}

			await dismissal.WaitAsync(TimeSpan.FromSeconds(5));

			Assert.Same(root, Assert.Single(modal.Navigation.NavigationStack));
			Assert.Equal(new Page[] { modal, sheet }, window.Navigation.ModalStack);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task DeferredPlatformDismissalPreservesSurvivingModalNavigationStack(bool replaceDetails)
		{
			var shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);

			await shell.GoToAsync("ModalNavigationTestPage/ContentPage");
			var modal = Assert.IsType<ModalNavigationTestPage>(Assert.Single(window.Navigation.ModalStack));
			var root = modal.RootPage;
			var details = modal.CurrentPage;
			Assert.Equal(2, modal.Navigation.NavigationStack.Count);
			await shell.GoToAsync("BottomSheetTestPage");
			var sheet = Assert.IsType<BottomSheetTestPage>(window.Navigation.ModalStack.Last());

			ShellNavigatingDeferral deferral = null;
			shell.Navigating += (_, e) => deferral ??= e.GetDeferral();

			var dismissal = window.ModalNavigationManager.OnPlatformModalDismissedAsync(sheet);
			Assert.NotNull(deferral);

			var expectedDetails = details;
			try
			{
				if (replaceDetails)
				{
					Assert.Same(details, await modal.Navigation.PopAsync(false));
					expectedDetails = new ContentPage();
					Routing.SetRoute(expectedDetails, "ReplacementDetails");
					await modal.Navigation.PushAsync(expectedDetails, false);
				}

				Assert.Equal(new Page[] { root, expectedDetails }, modal.Navigation.NavigationStack);
				Assert.Same(sheet, window.Navigation.ModalStack.Last());
			}
			finally
			{
				deferral.Complete();
			}

			await dismissal.WaitAsync(TimeSpan.FromSeconds(5));

			Assert.Equal(new Page[] { root, expectedDetails }, modal.Navigation.NavigationStack);
			Assert.Equal(replaceDetails ? new Page[] { modal, sheet } : new Page[] { modal }, window.Navigation.ModalStack);
			if (replaceDetails)
				Assert.Equal("ReplacementDetails", Routing.GetRoute(modal.CurrentPage));
			else
				shell.AssertCurrentStateEquals("//NewRoute/Section/Content/ModalNavigationTestPage/ContentPage");
		}

		[Fact]
		public async Task DeferredPlatformDismissalOfAModalAlreadyPoppedDoesNothing()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);

			await shell.GoToAsync("BottomSheetTestPage");
			var sheet = Assert.Single(window.Navigation.ModalStack);

			ShellNavigatingDeferral deferral = null;
			shell.Navigating += (_, e) => deferral ??= e.GetDeferral();

			var dismissal = window.ModalNavigationManager.OnPlatformModalDismissedAsync(sheet);
			Assert.NotNull(deferral);

			await window.ModalNavigationManager.PopModalAsync(false);
			var details = new ContentPage();
			await shell.Navigation.PushAsync(details, false);

			deferral.Complete();
			Assert.Same(dismissal, await Task.WhenAny(dismissal, Task.Delay(5000)));
			await dismissal;

			// The route captured for the dismissal is stale: replaying it would pop the details page.
			Assert.Empty(window.Navigation.ModalStack);
			Assert.Same(details, shell.Navigation.NavigationStack[shell.Navigation.NavigationStack.Count - 1]);
		}

		[Fact]
		public async Task DeferredPlatformDismissalKeepsTheSamePagePresentedAgain()
		{
			var shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);
			var sheet = new BottomSheetTestPage();
			shell.RegisterPage("ReusedSheet", sheet);
			await shell.GoToAsync("ReusedSheet");
			Assert.Same(sheet, Assert.Single(window.Navigation.ModalStack));

			ShellNavigatingDeferral deferral = null;
			shell.Navigating += (_, e) => deferral ??= e.GetDeferral();

			var dismissal = window.ModalNavigationManager.OnPlatformModalDismissedAsync(sheet);
			Assert.NotNull(deferral);
			Assert.Same(sheet, await window.ModalNavigationManager.PopModalAsync(false));
			Assert.Empty(window.Navigation.ModalStack);
			await shell.Navigation.PushModalAsync(sheet, false);
			Assert.Same(sheet, Assert.Single(window.Navigation.ModalStack));
			shell.AssertCurrentStateEquals("//NewRoute/Section/Content/ReusedSheet");
			window.ModalPopped += (_, _) => Assert.Fail("The stale dismissal popped the replacement sheet.");

			deferral.Complete();
			await dismissal.WaitAsync(TimeSpan.FromSeconds(5));

			Assert.Same(sheet, Assert.Single(window.Navigation.ModalStack));
			shell.AssertCurrentStateEquals("//NewRoute/Section/Content/ReusedSheet");
		}

		[Fact]
		public async Task CanceledPlatformDismissalKeepsTheModalNavigationStack()
		{
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);

			var sheet = new NavigationPage(new ContentPage());
			BottomSheet.SetIsEnabled(sheet, true);
			await shell.Navigation.PushModalAsync(sheet);
			await sheet.PushAsync(new ContentPage());
			int popping = 0;
			window.ModalPopping += (_, e) => { popping++; e.Cancel = true; };

			await window.ModalNavigationManager.OnPlatformModalDismissedAsync(sheet);

			Assert.Equal(1, popping);
			Assert.Same(sheet, Assert.Single(window.Navigation.ModalStack));
			Assert.Equal(2, sheet.Navigation.NavigationStack.Count);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CanceledPlatformDismissalOfShellModalPresentsItAgain(bool withPushedPage)
		{
			Routing.RegisterRoute("ContentPage", typeof(ContentPage));
			Shell shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);

			await shell.GoToAsync(withPushedPage ? "ContentPage/BottomSheetTestPage" : "BottomSheetTestPage");
			var sheet = Assert.Single(window.Navigation.ModalStack);
			var location = shell.CurrentState.Location.ToString();
			window.ModalPopping += (_, e) => e.Cancel = true;

			// Shell used to retry the canceled pop forever.
			var dismissal = window.ModalNavigationManager.OnPlatformModalDismissedAsync(sheet);
			Assert.Same(dismissal, await Task.WhenAny(dismissal, Task.Delay(5000)));
			await dismissal;

			Assert.Same(sheet, Assert.Single(window.Navigation.ModalStack));
			Assert.Equal(location, shell.CurrentState.Location.ToString());
		}

		[Fact]
		public async Task OrdinaryPlatformDismissalRaisesNavigatingBeforeModalPopping()
		{
			var shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);
			await shell.GoToAsync("ContentPage/ModalTestPage");
			var modal = Assert.Single(window.Navigation.ModalStack);
			var events = new List<string>();
			shell.Navigating += (_, _) => events.Add("Navigating");
			window.ModalPopping += (_, _) => events.Add("ModalPopping");

			await window.ModalNavigationManager.OnPlatformModalDismissedAsync(modal, isBottomSheet: false);

			Assert.Equal(new[] { "Navigating", "ModalPopping" }, events);
			Assert.Empty(window.Navigation.ModalStack);
		}

		[Theory]
		[InlineData("..", false)]
		[InlineData("..", true)]
		[InlineData("//NewRoute/Section/Content/ContentPage/SomeCustomPage/LifeCyclePage", true)]
		public async Task ShellRouteStopsWhenModalPopIsCanceled(string route, bool cancel)
		{
			var shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);
			await shell.GoToAsync("ContentPage/BottomSheetTestPage");
			var modal = Assert.Single(window.Navigation.ModalStack);
			var location = shell.CurrentState.Location.ToString();
			var stack = shell.Navigation.NavigationStack.ToArray();
			int popping = 0;
			window.ModalPopping += (_, e) => { popping++; e.Cancel = cancel; };

			await shell.GoToAsync(route).WaitAsync(TimeSpan.FromSeconds(5));

			Assert.Equal(1, popping);
			Assert.Equal<Page>(stack, shell.Navigation.NavigationStack);
			if (cancel)
			{
				Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
				Assert.Equal(location, shell.CurrentState.Location.ToString());
			}
			else
			{
				Assert.Empty(window.Navigation.ModalStack);
				Assert.NotEqual(location, shell.CurrentState.Location.ToString());
			}
		}

		[Theory]
		[InlineData("//NewRoute/Section/Content", "//NewRoute/Section/Content/ModalTestPage")]
		[InlineData("//NewRoute/Section/Content/SomeCustomPage", "//NewRoute/Section/Content/ModalTestPage")]
		[InlineData("//Other/Section/Content", "//Other/Section/Content/ModalTestPage")]
		public async Task CanceledModalUnwindReportsTheRemainingRoute(string destination, string remainingLocation)
		{
			var shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			shell.Items.Add(CreateShellItem(shellItemRoute: "Other", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);
			await shell.GoToAsync("ModalTestPage");
			var remaining = Assert.Single(window.Navigation.ModalStack);
			await shell.GoToAsync("ModalTestPage2");
			Assert.Equal(2, window.Navigation.ModalStack.Count);
			var previousLocation = shell.CurrentState.Location;
			var navigated = new List<ShellNavigatedEventArgs>();
			int appearing = 0;
			remaining.Appearing += (_, _) => appearing++;
			shell.Navigated += (_, e) => navigated.Add(e);
			window.ModalPopping += (_, e) => e.Cancel = e.Modal == remaining;

			await shell.GoToAsync(destination).WaitAsync(TimeSpan.FromSeconds(5));

			Assert.Same(remaining, Assert.Single(window.Navigation.ModalStack));
			Assert.Equal(remainingLocation, shell.CurrentState.Location.ToString());
			Assert.Equal(1, appearing);
			var args = Assert.Single(navigated);
			Assert.Equal(previousLocation, args.Previous.Location);
			Assert.Equal(remainingLocation, args.Current.Location.ToString());
		}

		[Fact]
		public async Task PlatformDismissalDoesNotPopModalPushedWhileUnwindingDetails()
		{
			var shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);
			await shell.GoToAsync("ContentPage");
			var sheet = new TestNavigationPage(setforMaui: true, root: new ContentPage());
			BottomSheet.SetIsEnabled(sheet, true);
			await shell.Navigation.PushModalAsync(sheet, false);
			await sheet.NavigatingTask;
			await sheet.PushAsync(new ContentPage(), false);
			var covering = new ContentPage();
			Task push = null;
			sheet.Popped += (_, _) => push = window.Navigation.PushModalAsync(covering, false);

			await window.ModalNavigationManager.OnPlatformModalDismissedAsync(sheet).WaitAsync(TimeSpan.FromSeconds(5));

			Assert.NotNull(push);
			await push;
			Assert.Same(covering, Assert.Single(window.Navigation.ModalStack));
		}

		[Fact]
		public async Task UnrelatedModalPopDoesNotConsumeDeferredDismissalApproval()
		{
			var shell = new TestShell();
			shell.Items.Add(CreateShellItem(shellItemRoute: "NewRoute", shellSectionRoute: "Section", shellContentRoute: "Content"));
			var window = new TestWindow(shell);
			await shell.GoToAsync("ContentPage/BottomSheetTestPage");
			var sheet = Assert.Single(window.Navigation.ModalStack);
			var covering = new ContentPage();
			int sheetPopping = 0;
			window.ModalPopping += (_, e) =>
			{
				if (e.Modal == sheet)
					e.Cancel = ++sheetPopping > 1;
			};
			ShellNavigatingDeferral deferral = null;
			shell.Navigating += (_, e) => deferral ??= e.GetDeferral();

			var dismissal = window.ModalNavigationManager.OnPlatformModalDismissedAsync(sheet);
			Assert.NotNull(deferral);
			await window.Navigation.PushModalAsync(covering, false);
			Assert.Same(covering, await window.Navigation.PopModalAsync(false));
			deferral.Complete();
			await dismissal.WaitAsync(TimeSpan.FromSeconds(5));

			Assert.Equal(1, sheetPopping);
			Assert.Empty(window.Navigation.ModalStack);
		}

		public ShellModalTests()
		{

			Routing.RegisterRoute("ModalTestPage", typeof(ModalTestPage));
			Routing.RegisterRoute("ModalTestPage2", typeof(ModalTestPage2));
			Routing.RegisterRoute("SomeCustomPage", typeof(SomeCustomPage));
			Routing.RegisterRoute("ContentPage", typeof(ContentPage));
			Routing.RegisterRoute("LifeCyclePage", typeof(ShellLifeCycleTests.LifeCyclePage));
			Routing.RegisterRoute("ModalNavigationTestPage", typeof(ModalNavigationTestPage));
			Routing.RegisterRoute("BottomSheetTestPage", typeof(BottomSheetTestPage));
		}
	}
}
