using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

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

		static async Task<UIViewController> SimulateNativePopAsync(UINavigationController navigationController)
		{
			var controllers = navigationController.ViewControllers;
			Assert.True(controllers.Length > 1);
			await SetSimulatedNativeStackAsync(navigationController, controllers[..^1]);
			return controllers[^1];
		}

		static async Task SetSimulatedNativeStackAsync(UINavigationController navigationController, UIViewController[] controllers)
		{
			// Let UIKit finish any real transition; the test keeps the managed DidShow suspended separately.
			await Task.Yield();
			await AssertEventually(() => navigationController.GetTransitionCoordinator() is null, timeout: 5000,
				message: "The previous UIKit navigation transition did not finish.");
			navigationController.SetViewControllers(controllers, animated: false);
			await AssertEventually(() => controllers.SequenceEqual(navigationController.ViewControllers, ReferenceEqualityComparer.Instance), timeout: 5000,
				message: "UIKit did not reach the expected simulated navigation stack.");
		}

		[Fact]
		public async Task RemovingRootDuringNativePopKeepsRemainingPage()
		{
			SetupBuilder();
			var root = new ContentPage();
			var detail = new ContentPage();
			var navPage = new NavigationPage(root);
			var navigationCount = 0;
			var popCount = 0;
			detail.NavigatedFrom += (_, _) => navigationCount++;
			navPage.Popped += (_, args) =>
			{
				Assert.Same(detail, args.Page);
				popCount++;
			};

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				await navPage.PushAsync(detail).WaitAsync(TimeSpan.FromSeconds(5));
				var navController = (UINavigationController)((IPlatformViewHandler)navPage.Handler).ViewController;
				var rootController = navController.ViewControllers[0];
				var rootHandler = root.Handler;
				var navDelegate = navController.Delegate;

				// Deliver DidShow explicitly after the managed request to model the transition boundary.
				navController.Delegate = null!;
				try
				{
					await SimulateNativePopAsync(navController);
					Assert.Same(detail, navPage.CurrentPage);
					navPage.Navigation.RemovePage(root);
					navDelegate.DidShowViewController(navController, rootController, false);

					Assert.Null(navPage.CurrentNavigationTask);
					Assert.Same(root, Assert.Single(navPage.Navigation.NavigationStack));
					Assert.Same(root, navPage.CurrentPage);
					Assert.Same(root, navPage.RootPage);
					Assert.Same(rootController, Assert.Single(navController.ViewControllers));
					Assert.NotNull(rootHandler);
					Assert.Same(rootHandler, root.Handler);
					Assert.Null(detail.Parent);
					Assert.Equal(1, navigationCount);
					Assert.Equal(1, popCount);
				}
				finally
				{
					navController.Delegate = navDelegate;
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task RemovingRootDuringNativePopPreservesQueuedPages(bool queueInsert)
		{
			SetupBuilder();
			var root = new ContentPage();
			var detail = new ContentPage();
			var next = new ContentPage();
			var inserted = new ContentPage();
			var navPage = new NavigationPage(root);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				await navPage.PushAsync(detail).WaitAsync(TimeSpan.FromSeconds(5));
				var navController = (UINavigationController)((IPlatformViewHandler)navPage.Handler).ViewController;
				var rootController = navController.ViewControllers[0];
				var detailController = navController.ViewControllers[1];
				var rootHandler = root.Handler;
				var navDelegate = navController.Delegate;

				navController.Delegate = null!;
				try
				{
					Assert.Same(detailController, await SimulateNativePopAsync(navController));
					navPage.Navigation.RemovePage(root);
					if (queueInsert)
						navPage.Navigation.InsertPageBefore(inserted, detail);

					var push = navPage.PushAsync(next, animated: false);
					Assert.False(push.IsCompleted);
					Assert.Equal(queueInsert ? new Page[] { inserted, detail, next } : new Page[] { detail, next },
						navPage.Navigation.NavigationStack);

					navDelegate.DidShowViewController(navController, rootController, false);
					var expectedStack = queueInsert ? new Page[] { inserted, root, next } : new Page[] { root, next };
					await AssertEventually(() => navController.ViewControllers.Length == expectedStack.Length);
					Assert.Equal(expectedStack, navPage.Navigation.NavigationStack);
					Assert.Same(rootController, navController.ViewControllers[queueInsert ? 1 : 0]);

					navDelegate.DidShowViewController(navController, navController.TopViewController, false);
					await push.WaitAsync(TimeSpan.FromSeconds(5));

					Assert.Equal(expectedStack, navPage.Navigation.NavigationStack);
					Assert.Same(expectedStack[0], navPage.RootPage);
					Assert.Same(next, navPage.CurrentPage);
					Assert.Same(navPage, root.Parent);
					Assert.NotNull(rootHandler);
					Assert.Same(rootHandler, root.Handler);
					Assert.Null(detail.Parent);
				}
				finally
				{
					navController.Delegate = navDelegate;
				}
			});
		}

		[Fact]
		public async Task RemovingMiddlePagesAfterAnimatedPushUpdatesNativeStackBeforeNextNavigation()
		{
			SetupBuilder();
			var root = new ContentPage();
			var firstRemoved = new ContentPage();
			var secondRemoved = new ContentPage();
			var current = new ContentPage();
			var next = new ContentPage();
			var navPage = new NavigationPage(root);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				await navPage.PushAsync(firstRemoved).WaitAsync(TimeSpan.FromSeconds(5));
				await navPage.PushAsync(secondRemoved).WaitAsync(TimeSpan.FromSeconds(5));
				await navPage.PushAsync(current).WaitAsync(TimeSpan.FromSeconds(5));

				var navController = (UINavigationController)((IPlatformViewHandler)navPage.Handler).ViewController;
				var rootController = navController.ViewControllers[0];
				var currentController = navController.TopViewController;

				navPage.Navigation.RemovePage(firstRemoved);
				navPage.Navigation.RemovePage(secondRemoved);

				Assert.Equal(new Page[] { root, current }, navPage.Navigation.NavigationStack);
				Assert.Equal(new[] { rootController, currentController }, navController.ViewControllers);

				await navPage.PushAsync(next).WaitAsync(TimeSpan.FromSeconds(5));
				Assert.Equal(new Page[] { root, current, next }, navPage.Navigation.NavigationStack);
				Assert.Equal(3, navController.ViewControllers.Length);
				Assert.Same(currentController, navController.ViewControllers[1]);
			});
		}

		[Fact]
		public async Task RemovingPreviousPageFromPushedUpdatesNativeStackBeforePushCompletes()
		{
			SetupBuilder();
			var root = new ContentPage();
			var previous = new ContentPage();
			var next = new ContentPage();
			var navPage = new NavigationPage(root);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				await navPage.PushAsync(previous, animated: false).WaitAsync(TimeSpan.FromSeconds(5));
				var navController = (UINavigationController)((IPlatformViewHandler)navPage.Handler).ViewController;
				var rootController = navController.ViewControllers[0];
				UIViewController nextController = null;
				UIViewController[] controllersAfterRemoval = null;
				navPage.Pushed += (_, args) =>
				{
					if (args.Page == next)
					{
						nextController = navController.TopViewController;
						navPage.Navigation.RemovePage(previous);
						controllersAfterRemoval = navController.ViewControllers;
					}
				};

				await navPage.PushAsync(next, animated: true).WaitAsync(TimeSpan.FromSeconds(5));

				Assert.Equal(new Page[] { root, next }, navPage.Navigation.NavigationStack);
				Assert.Equal(new[] { rootController, nextController }, controllersAfterRemoval);
				Assert.Equal(new[] { rootController, nextController }, navController.ViewControllers);
			});
		}

		[Fact]
		public async Task AnimatedPushCompletingWithNativePopReportsPushArrival()
		{
			SetupBuilder();
			var root = new ContentPage();
			var detail = new ContentPage();
			var next = new ContentPage();
			var navPage = new NavigationPage(root);
			var arrivals = new List<NavigationType>();
			next.NavigatedTo += (_, args) => arrivals.Add(args.NavigationType);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				await navPage.PushAsync(detail, animated: false).WaitAsync(TimeSpan.FromSeconds(5));
				var navController = (UINavigationController)((IPlatformViewHandler)navPage.Handler).ViewController;

				var detailController = navController.TopViewController;
				Assert.Same(detailController, navController.PopViewController(true));
				Assert.True(navController.GetTransitionCoordinator() is { IsAnimated: true },
					"The native pop must still be animating when the managed push starts.");
				Assert.Same(detail, navPage.Navigation.NavigationStack[^1]);
				await navPage.PushAsync(next, animated: true).WaitAsync(TimeSpan.FromSeconds(5));

				Assert.Equal(NavigationType.Push, Assert.Single(arrivals));
				Assert.Equal(new Page[] { root, next }, navPage.Navigation.NavigationStack);
			});
		}

		[Fact]
		public async Task RemovingNonVisibleRootDisconnectsItsHandler()
		{
			SetupBuilder();
			var root = new ContentPage();
			var detail = new ContentPage();
			var navPage = new NavigationPage(root);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				await navPage.PushAsync(detail).WaitAsync(TimeSpan.FromSeconds(5));
				var navHandler = Assert.IsType<NavigationViewHandler>(navPage.Handler);
				var navController = (UINavigationController)((IPlatformViewHandler)navHandler).ViewController;
				var detailController = navController.TopViewController;
				var detailHandler = detail.Handler;
				Assert.NotNull(root.Handler);
				Assert.NotNull(detailHandler);

				navPage.Navigation.RemovePage(root);
				await AssertEventually(() => navPage.CurrentNavigationTask is null && root.Handler is null &&
					navController.ViewControllers.Length == 1);

				Assert.Same(detail, Assert.Single(navPage.Navigation.NavigationStack));
				Assert.Same(detail, navPage.RootPage);
				Assert.Same(detail, navPage.CurrentPage);
				Assert.Same(detailController, Assert.Single(navController.ViewControllers));
				Assert.Same(detailHandler, detail.Handler);
				Assert.Null(root.Parent);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NativePopCompletesInterruptedPush(bool popFromPushCompletion)
		{
			SetupBuilder();
			var root = new ContentPage();
			var detail = new ContentPage();
			var navPage = new NavigationPage(root);
			Task<Page> pop = null;
			var popCount = 0;
			navPage.Pushed += (_, _) =>
			{
				if (popFromPushCompletion)
					pop = navPage.PopAsync(animated: false);
			};
			navPage.Popped += (_, _) => popCount++;

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				var navController = (UINavigationController)((IPlatformViewHandler)navPage.Handler).ViewController;
				var rootController = navController.TopViewController;
				var navDelegate = navController.Delegate;

				navController.Delegate = null!;
				try
				{
					Task push = Task.CompletedTask;
					UIView.PerformWithoutAnimation(() => push = navPage.PushAsync(detail, animated: true));
					Assert.False(push.IsCompleted);
					Assert.Equal(2, navController.ViewControllers.Length);
					var detailController = navController.ViewControllers[1];
					navDelegate.WillShowViewController(navController, detailController, true);

					// Only the reveal of root completes; UIKit never delivers DidShow for detail.
					Assert.Same(detailController, await SimulateNativePopAsync(navController));
					navDelegate.DidShowViewController(navController, rootController, false);
					await push.WaitAsync(TimeSpan.FromSeconds(5));

					if (popFromPushCompletion)
					{
						Assert.NotNull(pop);
						Assert.Same(detail, await pop.WaitAsync(TimeSpan.FromSeconds(5)));
					}

					Assert.Equal(1, popCount);
					Assert.Same(root, Assert.Single(navPage.Navigation.NavigationStack));
					Assert.Same(root, navPage.CurrentPage);
					Assert.Same(rootController, Assert.Single(navController.ViewControllers));
				}
				finally
				{
					navController.Delegate = navDelegate;
				}
			});
		}

		[Fact]
		public async Task NativePopInterruptingPushKeepsNextQueuedPush()
		{
			SetupBuilder();
			var root = new ContentPage();
			var detail = new ContentPage();
			var next = new ContentPage();
			var navPage = new NavigationPage(root);
			var popped = new List<Page>();
			navPage.Popped += (_, args) => popped.Add(args.Page);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				var navController = (UINavigationController)((IPlatformViewHandler)navPage.Handler).ViewController;
				var rootController = navController.TopViewController;
				var navDelegate = navController.Delegate;

				navController.Delegate = null!;
				try
				{
					Task push = Task.CompletedTask;
					UIView.PerformWithoutAnimation(() => push = navPage.PushAsync(detail, animated: true));
					var detailController = navController.ViewControllers[1];
					navDelegate.WillShowViewController(navController, detailController, true);
					var queuedPush = navPage.PushAsync(next, animated: false);
					Assert.False(push.IsCompleted);
					Assert.False(queuedPush.IsCompleted);

					Assert.Same(detailController, await SimulateNativePopAsync(navController));
					navDelegate.DidShowViewController(navController, rootController, false);
					await push.WaitAsync(TimeSpan.FromSeconds(5));
					await AssertEventually(() => navController.ViewControllers.Length == 2);
					Assert.False(queuedPush.IsCompleted);

					var nextController = navController.ViewControllers[1];
					navDelegate.DidShowViewController(navController, nextController, false);
					await queuedPush.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(new Page[] { root, next }, navPage.Navigation.NavigationStack);
					Assert.Equal(new[] { rootController, nextController }, navController.ViewControllers);
					Assert.Same(next, navPage.CurrentPage);
					Assert.Same(detail, Assert.Single(popped));
				}
				finally
				{
					navController.Delegate = navDelegate;
				}
			});
		}

		[Fact]
		public async Task QueuedPushDoesNotRestoreNativelyPoppedPage()
		{
			SetupBuilder();
			var root = new ContentPage();
			var detail = new ContentPage();
			var next = new ContentPage();
			var next2 = new ContentPage();
			var navPage = new NavigationPage(root);
			var popped = new List<Page>();
			var nativeNavigatedFromCount = 0;
			detail.NavigatedFrom += (_, args) =>
			{
				if (args.NavigationType == NavigationType.Pop)
					nativeNavigatedFromCount++;
			};
			navPage.Popped += (_, args) => popped.Add(args.Page);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				await navPage.PushAsync(detail).WaitAsync(TimeSpan.FromSeconds(5));
				var navController = (UINavigationController)((IPlatformViewHandler)navPage.Handler).ViewController;
				var navDelegate = navController.Delegate;
				var rootController = navController.ViewControllers[0];
				var detailController = navController.ViewControllers[1];

				navController.Delegate = null!;
				try
				{
					Assert.Same(detailController, await SimulateNativePopAsync(navController));
					var push = navPage.PushAsync(next, animated: false);
					var nextController = navController.TopViewController;
					var queuedPush = navPage.PushAsync(next2, animated: false);
					Assert.False(push.IsCompleted);
					Assert.False(queuedPush.IsCompleted);
					Assert.Same(nextController, navController.TopViewController);

					navDelegate.DidShowViewController(navController, nextController, false);
					await push.WaitAsync(TimeSpan.FromSeconds(5));
					await AssertEventually(() => navController.ViewControllers.Length == 3);

					var next2Controller = navController.ViewControllers[2];
					navDelegate.DidShowViewController(navController, next2Controller, false);
					await queuedPush.WaitAsync(TimeSpan.FromSeconds(5));

					Assert.Equal(new Page[] { root, next, next2 }, navPage.Navigation.NavigationStack);
					Assert.Equal(new[] { rootController, nextController, next2Controller }, navController.ViewControllers);
					Assert.Null(detail.Parent);
					Assert.Same(detail, Assert.Single(popped));
					Assert.Equal(1, nativeNavigatedFromCount);
				}
				finally
				{
					navController.Delegate = navDelegate;
				}
			});
		}

		[Fact]
		public async Task PushDuringNativeBackKeepsSamePagePushQueuedBeforeCompletion()
		{
			SetupBuilder();
			var root = new ContentPage();
			var detail = new ContentPage();
			var next = new ContentPage();
			var navPage = new NavigationPage(root);
			var popped = new List<Page>();
			navPage.Popped += (_, args) => popped.Add(args.Page);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				await navPage.PushAsync(detail).WaitAsync(TimeSpan.FromSeconds(5));
				var navController = (UINavigationController)((IPlatformViewHandler)navPage.Handler).ViewController;
				var navDelegate = navController.Delegate;
				var rootController = navController.ViewControllers[0];
				var oldDetailController = navController.ViewControllers[1];

				navController.Delegate = null!;
				try
				{
					Assert.Same(oldDetailController, await SimulateNativePopAsync(navController));
					Assert.Same(rootController, Assert.Single(navController.ViewControllers));
					var push = navPage.PushAsync(next, animated: false);
					var nextController = navController.TopViewController;
					Assert.Equal(new[] { rootController, nextController }, navController.ViewControllers);
					Assert.NotSame(oldDetailController, nextController);
					var popToRoot = navPage.PopToRootAsync(animated: false);
					Assert.Same(root, Assert.Single(navPage.Navigation.NavigationStack));
					var repush = navPage.PushAsync(detail, animated: false);
					Assert.Equal(new Page[] { root, detail }, navPage.Navigation.NavigationStack);
					Assert.False(push.IsCompleted);
					Assert.False(popToRoot.IsCompleted);
					Assert.False(repush.IsCompleted);

					navDelegate.DidShowViewController(navController, nextController, false);
					await push.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(new Page[] { root, detail }, navPage.Navigation.NavigationStack);
					await AssertEventually(() => navController.ViewControllers.Length == 2 &&
						navController.TopViewController != nextController);

					var newDetailController = navController.TopViewController;
					Assert.Equal(new[] { rootController, newDetailController }, navController.ViewControllers);
					Assert.NotSame(oldDetailController, newDetailController);
					Assert.False(repush.IsCompleted);
					navDelegate.DidShowViewController(navController, newDetailController, false);

					await popToRoot.WaitAsync(TimeSpan.FromSeconds(5));
					await repush.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(new Page[] { root, detail }, navPage.Navigation.NavigationStack);
					Assert.Equal(new[] { rootController, newDetailController }, navController.ViewControllers);
					Assert.Same(detail, navPage.CurrentPage);
					Assert.Same(detail, Assert.Single(popped));
				}
				finally
				{
					navController.Delegate = navDelegate;
				}
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task OldNativeCompletionWaitsForQueuedPushToEnterStack(bool popBeforeRequest)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler(typeof(Toolbar), typeof(ToolbarHandler));
				handlers.AddHandler(typeof(NavigationPage), typeof(QueuedPushNavigationHandler));
			}));
			var root = new ContentPage();
			var detail = new ContentPage();
			var next = new ContentPage();
			var navPage = new NavigationPage(root);
			var popped = new List<Page>();
			navPage.Popped += (_, args) => popped.Add(args.Page);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				await navPage.PushAsync(detail).WaitAsync(TimeSpan.FromSeconds(5));
				var handler = Assert.IsType<QueuedPushNavigationHandler>(navPage.Handler);
				var navController = Assert.IsAssignableFrom<UINavigationController>(((IPlatformViewHandler)handler).ViewController);
				var navDelegate = navController.Delegate;
				var rootController = navController.ViewControllers[0];
				var detailController = navController.ViewControllers[1];

				navController.Delegate = null!;
				try
				{
					if (popBeforeRequest)
						Assert.Same(detailController, await SimulateNativePopAsync(navController));
					handler.HoldPush = true;
					var push = navPage.PushAsync(next, animated: false);
					var request = navPage.CurrentNavigationTask;
					Assert.NotNull(request);
					var nextController = handler.HeldController;
					Assert.NotNull(nextController);

					if (!popBeforeRequest)
					{
						// No controller was missing when RequestNavigation inspected UIKit.
						Assert.Equal(new[] { rootController, detailController }, navController.ViewControllers);
						Assert.Same(detailController, await SimulateNativePopAsync(navController));
					}

					Assert.Same(rootController, Assert.Single(navController.ViewControllers));

					navDelegate.DidShowViewController(navController, rootController, false);
					Assert.False(push.IsCompleted);
					Assert.Same(request, navPage.CurrentNavigationTask);

					bool pushed = false;
					navPage.Pushed += (_, args) =>
					{
						Assert.Same(next, args.Page);
						Assert.Equal(new Page[] { root, next }, navPage.Navigation.NavigationStack);
						Assert.Equal(new[] { rootController, nextController }, navController.ViewControllers);
						pushed = true;
					};

					handler.ReleasePush(nextController);
					Assert.Same(nextController, navController.TopViewController);
					navDelegate.WillShowViewController(navController, nextController, false);
					navDelegate.DidShowViewController(navController, nextController, false);
					await push.WaitAsync(TimeSpan.FromSeconds(5));

					Assert.True(pushed);
					Assert.Same(detail, Assert.Single(popped));
					Assert.Same(next, navPage.CurrentPage);
				}
				finally
				{
					navController.Delegate = navDelegate;
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task HeldPushPoppedAfterWillShowCompletesAtRoot(bool withEarlierNativePop)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler(typeof(Toolbar), typeof(ToolbarHandler));
				handlers.AddHandler(typeof(NavigationPage), typeof(QueuedPushNavigationHandler));
			}));
			var root = new ContentPage();
			var detail = new ContentPage();
			var next = new ContentPage();
			var navPage = new NavigationPage(root);
			var popped = new List<Page>();
			navPage.Popped += (_, args) =>
			{
				Assert.Same(root, navPage.CurrentPage);
				popped.Add(args.Page);
			};

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				if (withEarlierNativePop)
					await navPage.PushAsync(detail).WaitAsync(TimeSpan.FromSeconds(5));

				var handler = Assert.IsType<QueuedPushNavigationHandler>(navPage.Handler);
				var navController = Assert.IsAssignableFrom<UINavigationController>(((IPlatformViewHandler)handler).ViewController);
				var navDelegate = navController.Delegate;
				var rootController = navController.ViewControllers[0];

				navController.Delegate = null!;
				try
				{
					if (withEarlierNativePop)
					{
						var detailController = navController.TopViewController;
						Assert.Same(detailController, await SimulateNativePopAsync(navController));
						Assert.Same(rootController, Assert.Single(navController.ViewControllers));
					}

					bool pushed = false;
					navPage.Pushed += (_, args) =>
					{
						Assert.Same(next, args.Page);
						Assert.Same(next, navPage.CurrentPage);
						Assert.Empty(popped);
						pushed = true;
					};

					handler.HoldPush = true;
					var push = navPage.PushAsync(next, animated: false);
					var nextController = handler.HeldController;
					Assert.NotNull(nextController);
					Assert.DoesNotContain(navController.ViewControllers, controller => controller.Handle == nextController.Handle);
					Assert.False(push.IsCompleted);

					handler.ReleasePush(nextController);
					Assert.Same(nextController, navController.TopViewController);
					navDelegate.WillShowViewController(navController, nextController, false);
					Assert.Same(nextController, await SimulateNativePopAsync(navController));
					Assert.Same(rootController, Assert.Single(navController.ViewControllers));
					Assert.Empty(popped);

					// UIKit never delivers DidShow for the interrupted push.
					navDelegate.DidShowViewController(navController, rootController, false);
					await push.WaitAsync(TimeSpan.FromSeconds(5));

					Assert.True(pushed);
					Assert.Equal(withEarlierNativePop ? new Page[] { detail, next } : new Page[] { next }, popped);
					Assert.Same(root, Assert.Single(navPage.Navigation.NavigationStack));
					Assert.Same(root, navPage.CurrentPage);
					Assert.Same(rootController, Assert.Single(navController.ViewControllers));
				}
				finally
				{
					navController.Delegate = navDelegate;
				}
			});
		}

		[Fact]
		public async Task NativePopsDiscoveredWhilePushIsHeldFireInChronologicalOrder()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler(typeof(Toolbar), typeof(ToolbarHandler));
				handlers.AddHandler(typeof(NavigationPage), typeof(QueuedPushNavigationHandler));
			}));
			var root = new ContentPage();
			var lower = new ContentPage();
			var middle = new ContentPage();
			var detail = new ContentPage();
			var next = new ContentPage();
			var navPage = new NavigationPage(root);
			var popped = new List<Page>();
			navPage.Popped += (_, args) => popped.Add(args.Page);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				await navPage.PushAsync(lower).WaitAsync(TimeSpan.FromSeconds(5));
				await navPage.PushAsync(middle).WaitAsync(TimeSpan.FromSeconds(5));
				await navPage.PushAsync(detail).WaitAsync(TimeSpan.FromSeconds(5));
				var handler = Assert.IsType<QueuedPushNavigationHandler>(navPage.Handler);
				var navController = Assert.IsAssignableFrom<UINavigationController>(((IPlatformViewHandler)handler).ViewController);
				var navDelegate = navController.Delegate;
				var rootController = navController.ViewControllers[0];
				var lowerController = navController.ViewControllers[1];

				navController.Delegate = null!;
				try
				{
					// The push discovers this pop as one reconciliation batch.
					await SetSimulatedNativeStackAsync(navController, new[] { rootController, lowerController });
					handler.HoldPush = true;
					var push = navPage.PushAsync(next, animated: false);
					var nextController = handler.HeldController;
					Assert.NotNull(nextController);
					Assert.False(push.IsCompleted);

					navDelegate.DidShowViewController(navController, lowerController, false);
					Assert.False(push.IsCompleted);
					Assert.Empty(popped);

					// A second pop occurs while the managed push remains outside UIKit.
					// It is discovered in a separate batch when the push completes.
					Assert.Same(lowerController, await SimulateNativePopAsync(navController));
					Assert.Same(rootController, Assert.Single(navController.ViewControllers));
					navDelegate.DidShowViewController(navController, rootController, false);
					Assert.False(push.IsCompleted);
					Assert.Empty(popped);

					handler.ReleasePush(nextController);
					navDelegate.DidShowViewController(navController, nextController, false);
					await push.WaitAsync(TimeSpan.FromSeconds(5));

					Assert.Equal(new Page[] { detail, middle, lower }, popped);
					Assert.Equal(new Page[] { root, next }, navPage.Navigation.NavigationStack);
					Assert.Equal(new[] { rootController, nextController }, navController.ViewControllers);
				}
				finally
				{
					navController.Delegate = navDelegate;
				}
			});
		}

#nullable enable
		public class QueuedPushNavigationHandler : NavigationViewHandler
		{
			public bool HoldPush { get; set; }
			public UIViewController? HeldController { get; private set; }

			internal override void PushPlatformViewController(UIViewController controller, bool animated)
			{
				if (HoldPush)
					HeldController = controller;
				else
					base.PushPlatformViewController(controller, animated);
			}
#nullable restore

			public void ReleasePush(UIViewController controller)
			{
				Assert.Same(controller, HeldController);
				HeldController = null;
				HoldPush = false;
				base.PushPlatformViewController(controller, animated: false);
			}
		}

		[Fact]
		public async Task PushCompletionCanPushPageFromOverlappingNativePop()
		{
			SetupBuilder();
			var root = new ContentPage();
			var detail = new ContentPage();
			var next = new ContentPage();
			var navPage = new NavigationPage(root);
			Task repush = null;
			var popCount = 0;
			navPage.Pushed += (_, args) =>
			{
				if (args.Page == next)
					repush = navPage.PushAsync(detail, animated: false);
			};
			navPage.Popped += (_, _) => popCount++;

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				await navPage.PushAsync(detail).WaitAsync(TimeSpan.FromSeconds(5));
				var navController = (UINavigationController)((IPlatformViewHandler)navPage.Handler).ViewController;
				var originalController = navController.ViewControllers[1];
				var navDelegate = navController.Delegate;

				navController.Delegate = null!;
				try
				{
					Assert.Same(originalController, await SimulateNativePopAsync(navController));
					var push = navPage.PushAsync(next, animated: false);
					Assert.False(push.IsCompleted);
					Assert.Equal(2, navController.ViewControllers.Length);
					navDelegate.DidShowViewController(navController, navController.ViewControllers[1], false);

					await push.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.NotNull(repush);
					Assert.False(repush.IsCompleted);
					Assert.Equal(3, navController.ViewControllers.Length);
					var newController = navController.ViewControllers[2];
					Assert.NotSame(originalController, newController);
					Assert.NotEqual<IntPtr>(IntPtr.Zero, newController.Handle);
					var handler = detail.Handler;
					Assert.NotNull(handler);
					Assert.False(detail.HasNavigatedTo);

					navDelegate.DidShowViewController(navController, newController, false);
					await repush.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(new Page[] { root, next, detail }, navPage.Navigation.NavigationStack);
					Assert.Same(detail, navPage.CurrentPage);
					Assert.Same(newController, navController.TopViewController);
					Assert.Same(handler, detail.Handler);
					Assert.True(detail.HasNavigatedTo);
					Assert.Equal(1, popCount);
				}
				finally
				{
					navController.Delegate = navDelegate;
				}
			});
		}

		[Fact]
		public async Task OverlappingNativePopDoesNotCompleteReentrantPush()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler(typeof(Toolbar), typeof(ToolbarHandler));
				handlers.AddHandler(typeof(NavigationPage), typeof(QueuedPushNavigationHandler));
			}));
			var root = new ContentPage();
			var detail = new ContentPage();
			var next = new ContentPage();
			var other = new ContentPage();
			var navPage = new NavigationPage(root);
			var arrivals = new List<NavigationType>();
			var popDestinations = new List<Page>();
			var popped = new List<Page>();
			detail.NavigatedFrom += (_, args) =>
			{
				if (args.NavigationType == NavigationType.Pop)
					popDestinations.Add(args.DestinationPage);
			};
			other.NavigatedTo += (_, args) => arrivals.Add(args.NavigationType);
			navPage.Popped += (_, args) => popped.Add(args.Page);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				await navPage.PushAsync(detail).WaitAsync(TimeSpan.FromSeconds(5));
				var handler = Assert.IsType<QueuedPushNavigationHandler>(navPage.Handler);
				var navController = (UINavigationController)((IPlatformViewHandler)handler).ViewController;
				var navDelegate = navController.Delegate;
				var detailController = navController.TopViewController;
				Task reentrantPush = null;
				navPage.Pushed += (_, args) =>
				{
					if (args.Page == next)
					{
						handler.HoldPush = true;
						reentrantPush = navPage.PushAsync(other, animated: true);
					}
				};

				navController.Delegate = null!;
				try
				{
					Assert.Same(detailController, await SimulateNativePopAsync(navController));
					var push = navPage.PushAsync(next, animated: false);
					Assert.False(push.IsCompleted);
					navDelegate.DidShowViewController(navController, navController.ViewControllers[1], false);
					await push.WaitAsync(TimeSpan.FromSeconds(5));

					Assert.NotNull(reentrantPush);
					Assert.False(reentrantPush.IsCompleted);
					Assert.Same(other, navPage.CurrentPage);
					Assert.Empty(arrivals);
					Assert.Same(next, Assert.Single(popDestinations));
					Assert.Same(detail, Assert.Single(popped));

					var otherController = handler.HeldController;
					Assert.NotNull(otherController);
					handler.ReleasePush(otherController);
					navDelegate.DidShowViewController(navController, otherController, true);
					await reentrantPush.WaitAsync(TimeSpan.FromSeconds(5));

					Assert.Equal(NavigationType.Push, Assert.Single(arrivals));
					Assert.Equal(new Page[] { root, next, other }, navPage.Navigation.NavigationStack);
					Assert.Same(detail, Assert.Single(popped));
				}
				finally
				{
					navController.Delegate = navDelegate;
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ManagedPopCompletionCanPushPageFromOverlappingNativePop(bool cancelNativePop)
		{
			SetupBuilder();
			var root = new ContentPage();
			var detail = new ContentPage();
			var navPage = new NavigationPage(root);
			Task repush = null;
			var popCount = 0;
			navPage.Popped += (_, args) =>
			{
				if (++popCount == 1 && args.Page == detail)
					repush = navPage.PushAsync(detail, animated: false);
			};

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				await navPage.PushAsync(detail).WaitAsync(TimeSpan.FromSeconds(5));
				var navController = (UINavigationController)((IPlatformViewHandler)navPage.Handler).ViewController;
				var rootController = navController.ViewControllers[0];
				var originalController = navController.ViewControllers[1];
				var navDelegate = navController.Delegate;

				navController.Delegate = null!;
				try
				{
					Assert.Same(originalController, await SimulateNativePopAsync(navController));
					Assert.Same(detail, navPage.CurrentPage);
					var pop = navPage.PopAsync(animated: false);
					Assert.False(pop.IsCompleted);

					if (cancelNativePop)
					{
						await SetSimulatedNativeStackAsync(navController, new[] { rootController, originalController });
					}

					// An old callback cannot complete the pop; if UIKit restored detail,
					// this callback instead starts the still-requested managed pop.
					navDelegate.DidShowViewController(navController, originalController, false);
					Assert.False(pop.IsCompleted);
					Assert.Same(rootController, Assert.Single(navController.ViewControllers));

					// Complete the pop, then the push started by the managed Popped event.
					navDelegate.DidShowViewController(navController, rootController, false);
					Assert.Same(detail, await pop.WaitAsync(TimeSpan.FromSeconds(5)));
					Assert.NotNull(repush);
					Assert.Equal(2, navController.ViewControllers.Length);
					var newController = navController.ViewControllers[1];
					Assert.NotSame(originalController, newController);
					Assert.NotEqual<IntPtr>(IntPtr.Zero, newController.Handle);

					navDelegate.DidShowViewController(navController, newController, false);
					await repush.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(new Page[] { root, detail }, navPage.Navigation.NavigationStack);
					Assert.Equal(new[] { rootController, newController }, navController.ViewControllers);
					Assert.Same(detail, navPage.CurrentPage);
					Assert.NotNull(detail.Handler);
					Assert.Equal(1, popCount);
				}
				finally
				{
					navController.Delegate = navDelegate;
				}
			});
		}

		[Fact]
		public async Task PopToRootDuringNativeBackReportsDepartureOnce()
		{
			SetupBuilder();
			var root = new ContentPage();
			var middle = new ContentPage();
			var detail = new ContentPage();
			var navPage = new NavigationPage(root);
			var departures = new List<NavigationType>();
			var popped = new List<Page>();
			var poppedToRoot = new List<PoppedToRootEventArgs>();
			detail.NavigatedFrom += (_, args) => departures.Add(args.NavigationType);
			navPage.Popped += (_, args) => popped.Add(args.Page);
			navPage.PoppedToRoot += (_, args) => poppedToRoot.Add(Assert.IsType<PoppedToRootEventArgs>(args));

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				await navPage.PushAsync(middle).WaitAsync(TimeSpan.FromSeconds(5));
				await navPage.PushAsync(detail).WaitAsync(TimeSpan.FromSeconds(5));
				var navController = (UINavigationController)((IPlatformViewHandler)navPage.Handler).ViewController;
				var controllers = navController.ViewControllers;
				var navDelegate = navController.Delegate;

				navController.Delegate = null!;
				try
				{
					Assert.Same(controllers[2], await SimulateNativePopAsync(navController));
					Assert.Same(detail, navPage.CurrentPage);
					var popToRoot = navPage.PopToRootAsync(animated: false);
					Assert.False(popToRoot.IsCompleted);
					Assert.Same(controllers[0], Assert.Single(navController.ViewControllers));

					// The native Back's DidShow must not complete the managed pop to root.
					navDelegate.DidShowViewController(navController, controllers[1], false);
					Assert.False(popToRoot.IsCompleted);
					navDelegate.DidShowViewController(navController, controllers[0], false);
					await popToRoot.WaitAsync(TimeSpan.FromSeconds(5));

					Assert.Equal(new[] { NavigationType.PopToRoot }, departures);
					Assert.Empty(popped);
					var completed = Assert.Single(poppedToRoot);
					Assert.Same(root, completed.Page);
					Assert.Equal(new Page[] { middle, detail }, completed.PoppedPages);
					Assert.Same(root, Assert.Single(navPage.Navigation.NavigationStack));
				}
				finally
				{
					navController.Delegate = navDelegate;
				}
			});
		}

		[Fact]
		public async Task ManagedPopKeepsSamePagePushQueuedBeforeNativeCompletion()
		{
			SetupBuilder();
			var root = new ContentPage();
			var detail = new ContentPage();
			var navPage = new NavigationPage(root);
			var popped = new List<Page>();
			navPage.Popped += (_, args) => popped.Add(args.Page);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				await navPage.PushAsync(detail).WaitAsync(TimeSpan.FromSeconds(5));
				var navController = (UINavigationController)((IPlatformViewHandler)navPage.Handler).ViewController;
				var rootController = navController.ViewControllers[0];
				var oldDetailController = navController.ViewControllers[1];
				var navDelegate = navController.Delegate;

				navController.Delegate = null!;
				try
				{
					Assert.Same(oldDetailController, await SimulateNativePopAsync(navController));
					var pop = navPage.PopAsync(animated: false);
					var repush = navPage.PushAsync(detail, animated: false);
					Assert.False(pop.IsCompleted);
					Assert.False(repush.IsCompleted);
					Assert.Same(detail, navPage.Navigation.NavigationStack[1]);

					navDelegate.DidShowViewController(navController, rootController, false);
					Assert.Same(detail, await pop.WaitAsync(TimeSpan.FromSeconds(5)));
					await AssertEventually(() => navController.ViewControllers.Length == 2);
					Assert.False(repush.IsCompleted);

					var detailController = navController.ViewControllers[1];
					Assert.NotSame(oldDetailController, detailController);
					navDelegate.DidShowViewController(navController, detailController, false);
					await repush.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(new Page[] { root, detail }, navPage.Navigation.NavigationStack);
					Assert.Equal(new[] { rootController, detailController }, navController.ViewControllers);
					Assert.Same(detail, navPage.CurrentPage);
					Assert.Same(detail, Assert.Single(popped));
				}
				finally
				{
					navController.Delegate = navDelegate;
				}
			});
		}

		[Fact]
		public async Task CancelledNativePopKeepsRestoredControllerDuringPush()
		{
			SetupBuilder();
			var root = new ContentPage();
			var detail = new ContentPage();
			var next = new ContentPage();
			var navPage = new NavigationPage(root);
			var popCount = 0;
			navPage.Popped += (_, _) => popCount++;

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				await navPage.PushAsync(detail).WaitAsync(TimeSpan.FromSeconds(5));
				var navController = (UINavigationController)((IPlatformViewHandler)navPage.Handler).ViewController;
				var originalControllers = navController.ViewControllers;
				var detailController = originalControllers[1];
				var detailHandler = detail.Handler;
				var navDelegate = navController.Delegate;

				navController.Delegate = null!;
				try
				{
					Assert.Same(detailController, await SimulateNativePopAsync(navController));
					var push = navPage.PushAsync(next, animated: false);
					Assert.False(push.IsCompleted);
					Assert.Equal(2, navController.ViewControllers.Length);
					var nextController = navController.ViewControllers[1];
					Assert.NotSame(detailController, nextController);

					// Model UIKit restoring detail before delivering the queued push's completion.
					var restoredControllers = new[] { originalControllers[0], detailController, nextController };
					await SetSimulatedNativeStackAsync(navController, restoredControllers);
					navDelegate.DidShowViewController(navController, detailController, false);
					Assert.False(push.IsCompleted);
					navDelegate.DidShowViewController(navController, nextController, false);
					await push.WaitAsync(TimeSpan.FromSeconds(5));

					Assert.Equal(new Page[] { root, detail, next }, navPage.Navigation.NavigationStack);
					Assert.Equal(restoredControllers, navController.ViewControllers);
					Assert.True(detailController.Handle != IntPtr.Zero);
					Assert.NotNull(detailHandler);
					Assert.Same(detailHandler, detail.Handler);
					Assert.Same(next, navPage.CurrentPage);
					Assert.Equal(0, popCount);
				}
				finally
				{
					navController.Delegate = navDelegate;
				}
			});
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
