using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	/// <summary>
	/// Reuses every NavigationPageTests fact/theory under NavigationViewHandler instead of the
	/// base class's NavigationRenderer. Same pattern as ShellHandlerSubclasses.Android.cs.
	/// TabbedPage stays on TabbedRenderer here; its handler migration is out of scope.
	/// </summary>
	[Category(TestCategory.NavigationPage)]
	[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
	[Trait(RendererHandlerVariant.NavigationViewVariantTraitName, RendererHandlerVariant.NavigationViewHandler)] // See RendererHandlerVariant.cs
	public class NavigationPageNavigationHandlerTests : NavigationPageTests
	{
		protected override void RegisterNavigationPageHandlers(IMauiHandlersCollection handlers)
		{
			handlers.AddHandler(typeof(Toolbar), typeof(ToolbarHandler));
			handlers.AddHandler(typeof(NavigationPage), typeof(NavigationViewHandler));
			handlers.AddHandler(typeof(TabbedPage), typeof(TabbedRenderer));
		}

		[Fact]
		public Task ParentingControllerStopsForwardingAfterPageHandlerDisconnects()
		{
			SetupBuilder();

			return InvokeOnMainThreadAsync(() =>
			{
				var page = new ContentPage();
				// Keep the controller off-window so UIKit cannot follow a self-reference.
				using var parentingController = NavigationHandlerParentingViewController.CreateForPage(page, MauiContext);
				var pageController = Assert.IsAssignableFrom<UIViewController>((page.Handler as IPlatformViewHandler)?.ViewController);

				Assert.Same(pageController, parentingController.ChildViewControllerForStatusBarHidden());
				Assert.Same(pageController, parentingController.ChildViewControllerForHomeIndicatorAutoHidden);

				page.DisconnectHandlers();

				Assert.Null(parentingController.ChildViewControllerForStatusBarHidden());
				Assert.Null(parentingController.ChildViewControllerForHomeIndicatorAutoHidden);
			});
		}

		[Fact]
		public async Task NavigatedToRedirectKeepsNonAnimatedPushOrder()
		{
			SetupBuilder();
			var root = new ContentPage();
			var first = new ContentPage();
			var second = new ContentPage();
			var navigation = new NavigationPage(root);
			var timeout = TimeSpan.FromSeconds(5);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async _ =>
			{
				await OnNavigatedToAsync(root, timeout);

				Task redirect = null;
				var events = new List<string>();
				var pushedPages = new List<Page>();
				first.Loaded += (_, _) => events.Add("Loaded");
				first.NavigatedTo += (_, _) =>
				{
					events.Add("NavigatedTo");
					redirect = navigation.PushAsync(second, false);
				};
				navigation.Pushed += (_, args) => pushedPages.Add(args.Page);

				await navigation.PushAsync(first, false).WaitAsync(timeout);
				Assert.NotNull(redirect);
				await redirect.WaitAsync(timeout);

				Assert.Equal(new[] { "Loaded", "NavigatedTo" }, events);
				// The outer push completes (and raises Pushed) before the push started from NavigatedTo,
				// matching the order produced before Loaded/NavigatedTo timing was changed.
				Assert.Equal(new Page[] { first, second }, pushedPages);
				Assert.Same(second, navigation.CurrentPage);
			});
		}

		[Fact]
		public async Task LoadedRedirectNotifiesBothNavigationDestinations()
		{
			SetupBuilder();
			var root = new ContentPage();
			var first = new ContentPage();
			var second = new ContentPage();
			var navigation = new NavigationPage(root);
			var timeout = TimeSpan.FromSeconds(5);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async _ =>
			{
				await OnNavigatedToAsync(root, timeout);

				Task redirect = null;
				int loadedCount = 0;
				var rootDestinations = new List<Page>();
				var firstDestinations = new List<Page>();
				var firstSources = new List<Page>();
				var secondSources = new List<Page>();
				root.NavigatedFrom += (_, args) => rootDestinations.Add(args.DestinationPage);
				first.NavigatedFrom += (_, args) => firstDestinations.Add(args.DestinationPage);
				first.NavigatedTo += (_, args) => firstSources.Add(args.PreviousPage);
				second.NavigatedTo += (_, args) => secondSources.Add(args.PreviousPage);
				first.Loaded += (_, _) =>
				{
					loadedCount++;
					redirect ??= navigation.PushAsync(second, false);
				};

				await navigation.PushAsync(first, false).WaitAsync(timeout);
				Assert.NotNull(redirect);
				await redirect.WaitAsync(timeout);

				Assert.Equal(1, loadedCount);
				Assert.Same(first, Assert.Single(rootDestinations));
				Assert.Same(root, Assert.Single(firstSources));
				Assert.Same(second, Assert.Single(firstDestinations));
				Assert.Same(first, Assert.Single(secondSources));
				Assert.Same(second, navigation.CurrentPage);
			});
		}
	}

	[CollectionDefinition(nameof(NavigationPageLoadedTimingCollection), DisableParallelization = true)]
	public class NavigationPageLoadedTimingCollection
	{
	}

	[Category(TestCategory.NavigationPage)]
	[Collection(nameof(NavigationPageLoadedTimingCollection))]
	[Trait(RendererHandlerVariant.NavigationViewVariantTraitName, RendererHandlerVariant.NavigationViewHandler)]
	public class NavigationPageLoadedTimingTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LoadedRedirectRespectsNativeNavigationTimingSwitch(bool useLegacyTiming)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler(typeof(Toolbar), typeof(ToolbarHandler));
				handlers.AddHandler(typeof(NavigationPage), typeof(NavigationViewHandler));
			}));
			var navigation = new NavigationPage(new ContentPage());
			var first = new ContentPage();
			var second = new ContentPage();
			var timeout = TimeSpan.FromSeconds(5);
			const string switchName = NavigationPage.UseLegacyNavigationPageLoadedTimingSwitch;
			AppContext.TryGetSwitch(switchName, out var previousValue);

			try
			{
				AppContext.SetSwitch(switchName, useLegacyTiming);
				await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async _ =>
				{
					await OnNavigatedToAsync(navigation.CurrentPage, timeout);
					var controller = Assert.IsAssignableFrom<UINavigationController>(
						((IPlatformViewHandler)navigation.Handler).ViewController);
					var loaded = new TaskCompletionSource<(Task Redirect, UIViewController Before, UIViewController After)>(
						TaskCreationOptions.RunContinuationsAsynchronously);
					first.Loaded += (_, _) =>
					{
						if (loaded.Task.IsCompleted)
							return;

						var before = controller.TopViewController;
						var redirect = navigation.PushAsync(second, false);
						loaded.SetResult((redirect, before, controller.TopViewController));
					};

					await navigation.PushAsync(first, false).WaitAsync(timeout);
					var result = await loaded.Task.WaitAsync(timeout);
					await result.Redirect.WaitAsync(timeout);

					Assert.Same(first, Assert.IsType<NavigationHandlerParentingViewController>(result.Before).Child);
					Assert.Same(useLegacyTiming ? second : first,
						Assert.IsType<NavigationHandlerParentingViewController>(result.After).Child);
					Assert.Same(second, Assert.IsType<NavigationHandlerParentingViewController>(controller.TopViewController).Child);
					Assert.Same(second, navigation.CurrentPage);
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, previousValue);
			}
		}
	}
}
