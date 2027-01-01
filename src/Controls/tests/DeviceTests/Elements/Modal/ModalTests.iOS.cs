using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Controls.PlatformConfiguration;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
#if IOS
using ObjCRuntime;
using Foundation;
#endif
using UIKit;
using Xunit;
using MauiModalPresentationStyle = Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.UIModalPresentationStyle;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ModalTests : ControlsHandlerTestBase
	{
#if IOS
		[Theory]
		[InlineData(false, true, false)]
		[InlineData(true, true, false)]
		[InlineData(false, false, false)]
		[InlineData(false, true, true)]
		[InlineData(false, false, true)]
		public async Task DismissingSheetNotifiesModalPagePresentationDelegate(bool navigationPage, bool handlesDismiss, bool replaceDelegate)
		{
			SetupBuilder();
			var root = new ContentPage();
			Page modal = navigationPage
				? new NavigationPage(new ContentPage())
				: new ContentPage();
			Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.Page.SetModalPresentationStyle(
				modal.On<iOS>(), MauiModalPresentationStyle.PageSheet);
			var window = new Window(root);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				await root.Navigation.PushModalAsync(modal, false);
				await OnLoadedAsync(modal);

				var wrapper = GetModalWrapper(modal);
				var presentation = Assert.IsAssignableFrom<UIPresentationController>(wrapper.PresentationController);
				Assert.Same(wrapper, presentation.Delegate);

				var controller = ((IPlatformViewHandler)modal.Handler).ViewController;
				var pagePresentation = Assert.IsAssignableFrom<UIPresentationController>(controller.PresentationController);
				Assert.NotSame(presentation, pagePresentation);
				int dismissCount = 0;
				UIPresentationController observedPresentation = null;
				IUIAdaptivePresentationControllerDelegate observer = handlesDismiss
					? new DismissTrackingDelegate(dismissedPresentation =>
					{
						dismissCount++;
						observedPresentation = dismissedPresentation;
					})
					: new AdaptiveStyleOnlyDelegate();
				pagePresentation.Delegate = observer;

				Assert.Equal(handlesDismiss, pagePresentation.WeakDelegate.RespondsToSelector(new Selector("presentationControllerDidDismiss:")));

				int modalPoppingCount = 0;
				int replacementDismissCount = 0;
				if (replaceDelegate)
				{
					IUIAdaptivePresentationControllerDelegate replacement = handlesDismiss
						? new AdaptiveStyleOnlyDelegate()
						: new DismissTrackingDelegate(dismissedPresentation => replacementDismissCount++);
					window.ModalPopping += (_, _) =>
					{
						pagePresentation.Delegate = replacement;
						modalPoppingCount++;
					};
				}

				// UIKit calls the wrapper's delegate when the sheet is swiped away.
				wrapper.DidDismiss(presentation);
				GC.KeepAlive(observer);

				Assert.Equal(replaceDelegate ? 1 : 0, modalPoppingCount);
				Assert.Equal(0, replacementDismissCount);
				Assert.Equal(handlesDismiss ? 1 : 0, dismissCount);
				if (handlesDismiss)
					Assert.Same(presentation, observedPresentation);
				await AssertHelpers.AssertEventually(() => window.Navigation.ModalStack.Count == 0);
			});
		}

		sealed class AdaptiveStyleOnlyDelegate : NSObject, IUIAdaptivePresentationControllerDelegate
		{
			[Export("adaptivePresentationStyleForPresentationController:")]
			public UIKit.UIModalPresentationStyle GetAdaptivePresentationStyle(UIPresentationController presentationController)
				=> UIKit.UIModalPresentationStyle.PageSheet;
		}

		sealed class DismissTrackingDelegate : UIAdaptivePresentationControllerDelegate
		{
			readonly Action<UIPresentationController> _onDismiss;

			public DismissTrackingDelegate(Action<UIPresentationController> onDismiss) => _onDismiss = onDismiss;

			public override void DidDismiss(UIPresentationController presentationController) => _onDismiss(presentationController);
		}
#endif

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task PresentedModalCanBecomeWindowRoot(bool nested, bool navigationPage)
		{
			SetupBuilder();
			var root = new ContentPage();
			var lowerModal = new ContentPage();
			Page promoted = navigationPage
				? new NavigationPage(new ContentPage())
				: new ContentPage();
			var upperModal = new ContentPage();
			var window = new Window(root);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				if (nested)
					await root.Navigation.PushModalAsync(lowerModal, false);

				await root.Navigation.PushModalAsync(promoted, false);
				await OnLoadedAsync(promoted);
				if (nested)
				{
					await root.Navigation.PushModalAsync(upperModal, false);
					await OnLoadedAsync(upperModal);
				}

				var promotedHandler = promoted.Handler;
				var lowerHandler = lowerModal.Handler;
				var upperHandler = upperModal.Handler;
				var lowerWrapper = nested ? GetModalWrapper(lowerModal) : null;
				var upperWrapper = nested ? GetModalWrapper(upperModal) : null;
				window.Page = promoted;

				Assert.Empty(window.Navigation.ModalStack);
				Assert.Same(window, promoted.Parent);
				Assert.Same(promoted, Assert.Single(((IElementController)window).LogicalChildren));
				Assert.Same(promotedHandler, promoted.Handler);
				Assert.IsNotType<ControlsModalWrapper>(((IPlatformViewHandler)promoted.Handler).ViewController.ParentViewController);

				var nextModal = new ContentPage();
				await promoted.Navigation.PushModalAsync(nextModal, false);
				await OnLoadedAsync(nextModal);
				if (nested)
				{
					Assert.Null(lowerModal.Handler);
					Assert.Null(upperModal.Handler);
					Assert.Null(lowerHandler.VirtualView);
					Assert.Null(upperHandler.VirtualView);
					// UIKit can retain the native controllers after the managed wrappers are disposed.
					Assert.True(lowerWrapper.IsDisposed);
					Assert.True(upperWrapper.IsDisposed);
				}
				await promoted.Navigation.PopModalAsync(false);
				Assert.Same(promotedHandler, promoted.Handler);
				Assert.Empty(window.Navigation.ModalStack);
			});
		}

		[Fact]
		public async Task PresentedModalCanBecomeNativeWindowRoot()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<Window, WindowHandler>()));

			await InvokeOnMainThreadAsync(async () =>
			{
				var previousWindow = Assert.IsAssignableFrom<UIWindow>(UIApplication.SharedApplication.GetKeyWindow());
				var scene = previousWindow.WindowScene;
#pragma warning disable CA1422 // Device hosts without a scene use the same fallback as MAUI window creation.
				using var nativeWindow = scene is not null ? new UIWindow(scene) : new UIWindow(previousWindow.Bounds);
#pragma warning restore CA1422
				var context = MauiContext.MakeWindowScope(nativeWindow, out var scope);
				using var windowScope = scope;
				var root = new ContentPage();
				var promoted = new ContentPage();
				var window = new Window(root);
				UIViewController originalController = null;

				try
				{
					nativeWindow.SetWindowHandler(window, context);
					Assert.IsType<WindowHandler>(window.Handler);
					originalController = nativeWindow.RootViewController;
					nativeWindow.MakeKeyAndVisible();
					((IWindow)window).Activated();
					await OnLoadedAsync(root);

					await root.Navigation.PushModalAsync(promoted, false);
					await OnLoadedAsync(promoted);
					var handler = (IPlatformViewHandler)promoted.Handler;
					var controller = handler.ViewController;
					var wrapper = GetModalWrapper(promoted);
					Assert.NotNull(wrapper.PresentingViewController);

					window.Page = promoted;

					Assert.Empty(window.Navigation.ModalStack);
					Assert.Same(handler, promoted.Handler);
					Assert.NotSame(originalController, nativeWindow.RootViewController);
#if MACCATALYST
					Assert.Same(nativeWindow.RootViewController, controller.ParentViewController);
#else
					Assert.Same(controller, nativeWindow.RootViewController);
#endif
					await OnLoadedAsync(promoted);
					Assert.Same(nativeWindow, controller.ViewIfLoaded?.Window);
					await AssertHelpers.AssertEventually(() => wrapper.IsDisposed);

					var nextModal = new ContentPage();
					await promoted.Navigation.PushModalAsync(nextModal, false).WaitAsync(TimeSpan.FromSeconds(5));
					await OnLoadedAsync(nextModal);
					await promoted.Navigation.PopModalAsync(false);
					Assert.Same(handler, promoted.Handler);
					Assert.Empty(window.Navigation.ModalStack);
				}
				finally
				{
					try
					{
						if (nativeWindow.RootViewController is { PresentedViewController: not null } presenter)
							await presenter.DismissViewControllerAsync(false);
						if (originalController?.PresentedViewController is not null)
							await originalController.DismissViewControllerAsync(false);
					}
					finally
					{
						nativeWindow.Hidden = true;
						previousWindow.MakeKeyWindow();
						window.Handler?.DisconnectHandler();
						nativeWindow.RootViewController = null;
					}
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ModalCanBecomeWindowRootDuringModalPushing(bool replaceAgain)
		{
			SetupBuilder();
			var root = new ContentPage();
			var promoted = new ContentPage();
			var replacement = new ContentPage();
			var window = new Window(root);
			var pushedModals = new List<Page>();
			window.ModalPushing += (_, e) =>
			{
				if (e.Modal == promoted)
				{
					window.Page = promoted;
					if (replaceAgain)
						window.Page = replacement;
				}
			};
			window.ModalPushed += (_, e) => pushedModals.Add(e.Modal);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				await root.Navigation.PushModalAsync(promoted, false);

				var currentRoot = replaceAgain ? replacement : promoted;
				await OnLoadedAsync(currentRoot);
				Assert.Empty(pushedModals);
				Assert.Empty(window.Navigation.ModalStack);
				Assert.Same(currentRoot, Assert.Single(((IElementController)window).LogicalChildren));
				Assert.Same(currentRoot, Assert.Single(((IVisualTreeElement)window).GetVisualChildren()));
				Assert.IsNotType<ControlsModalWrapper>(((IPlatformViewHandler)currentRoot.Handler).ViewController.ParentViewController);
				if (replaceAgain)
					Assert.Null(promoted.Parent);

				var nextModal = new ContentPage();
				await currentRoot.Navigation.PushModalAsync(nextModal, false);
				await OnLoadedAsync(nextModal);
				await currentRoot.Navigation.PopModalAsync(false);
				Assert.Same(nextModal, Assert.Single(pushedModals));
			});
		}

		[Fact]
		public async Task ModalCanBecomeWindowRootDuringAppearing()
		{
			SetupBuilder();
			var root = new ContentPage();
			var promoted = new ContentPage();
			var window = new Window(root);
			promoted.Appearing += (_, _) => window.Page = promoted;

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				await root.Navigation.PushModalAsync(promoted, false);
				await OnLoadedAsync(promoted);

				Assert.Empty(window.Navigation.ModalStack);
				Assert.Same(window, promoted.Parent);
				Assert.Same(promoted, Assert.Single(((IElementController)window).LogicalChildren));
				Assert.IsNotType<ControlsModalWrapper>(((IPlatformViewHandler)promoted.Handler).ViewController.ParentViewController);
			});
		}

		[Fact]
		public async Task ModalCanBecomeWindowRootWhileHandlerIsCreated()
		{
			SetupBuilder();
			var root = new ContentPage();
			var promoted = new ContentPage();
			var window = new Window(root);
			promoted.HandlerChanged += (_, _) =>
			{
				if (promoted.Handler is not null && window.Page != promoted)
					window.Page = promoted;
			};

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				await root.Navigation.PushModalAsync(promoted, false);
				await OnLoadedAsync(promoted);

				Assert.Empty(window.Navigation.ModalStack);
				Assert.Same(promoted, Assert.Single(((IElementController)window).LogicalChildren));
				Assert.IsNotType<ControlsModalWrapper>(((IPlatformViewHandler)promoted.Handler).ViewController.ParentViewController);

				var nextModal = new ContentPage();
				await promoted.Navigation.PushModalAsync(nextModal, false);
				await OnLoadedAsync(nextModal);
				await promoted.Navigation.PopModalAsync(false);
				Assert.Empty(window.Navigation.ModalStack);
			});
		}

		[Fact]
		public async Task ModalCanBecomeWindowRootWhilePresenting()
		{
			SetupBuilder();
			var root = new ContentPage();
			var promoted = new ContentPage();
			var window = new Window(root);
			var pushedModals = new List<Page>();
			window.ModalPushed += (_, e) => pushedModals.Add(e.Modal);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				var pushTask = root.Navigation.PushModalAsync(promoted, true);
				window.Page = promoted;
				await pushTask;
				await OnLoadedAsync(promoted);

				Assert.Empty(pushedModals);
				Assert.Empty(window.Navigation.ModalStack);
				Assert.Same(promoted, Assert.Single(((IElementController)window).LogicalChildren));
				Assert.IsNotType<ControlsModalWrapper>(((IPlatformViewHandler)promoted.Handler).ViewController.ParentViewController);

				var nextModal = new ContentPage();
				await promoted.Navigation.PushModalAsync(nextModal, false);
				await OnLoadedAsync(nextModal);
				await promoted.Navigation.PopModalAsync(false);
				Assert.Empty(window.Navigation.ModalStack);
			});
		}

		[Fact]
		public async Task ModalCanBecomeWindowRootWhileDismissing()
		{
			SetupBuilder();
			var root = new ContentPage();
			var promoted = new ContentPage();
			var window = new Window(root);
			int modalPopped = 0;
			int disappearing = 0;
			int navigatedFrom = 0;
			bool disappearedAfterPromotion = false;
			window.ModalPopped += (_, e) =>
			{
				if (e.Modal == promoted)
					modalPopped++;
			};
			promoted.Disappearing += (_, _) =>
			{
				disappearing++;
				disappearedAfterPromotion |= ReferenceEquals(window.Page, promoted);
			};
			promoted.NavigatedFrom += (_, _) => navigatedFrom++;

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				await root.Navigation.PushModalAsync(promoted, false);
				await OnLoadedAsync(promoted);
				var promotedHandler = promoted.Handler;

				var popTask = root.Navigation.PopModalAsync(true);
				Assert.False(popTask.IsCompleted);
				Assert.Empty(window.Navigation.ModalStack);
				window.Page = promoted;

				Assert.IsNotType<ControlsModalWrapper>(((IPlatformViewHandler)promoted.Handler).ViewController.ParentViewController);
				await popTask;

				Assert.Equal(0, modalPopped);
				Assert.Equal(1, disappearing);
				Assert.False(disappearedAfterPromotion);
				Assert.Equal(0, navigatedFrom);
				Assert.Same(promotedHandler, promoted.Handler);
				Assert.Same(promoted, Assert.Single(((IElementController)window).LogicalChildren));
				Assert.Same(window, promoted.Parent);

				var nextModal = new ContentPage();
				await promoted.Navigation.PushModalAsync(nextModal, false);
				await OnLoadedAsync(nextModal);
				await promoted.Navigation.PopModalAsync(false);
				Assert.Same(promotedHandler, promoted.Handler);
				Assert.Same(window, promoted.Parent);
				Assert.Empty(window.Navigation.ModalStack);
			});
		}

		[Fact]
		public async Task PopIsCanceledWhenModalBecomesRootDuringModalPopping()
		{
			SetupBuilder();
			var root = new ContentPage();
			var promoted = new ContentPage();
			var window = new Window(root);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				await root.Navigation.PushModalAsync(promoted, false);
				await OnLoadedAsync(promoted);
				var promotedHandler = Assert.IsAssignableFrom<IPlatformViewHandler>(promoted.Handler);
				var wrapper = GetModalWrapper(promoted);

				int canceled = 0;
				int modalPopped = 0;
				int navigatingFrom = 0;
				int navigatedFrom = 0;
				int disappearing = 0;
				window.ModalPopping += (_, e) =>
				{
					Assert.Same(promoted, e.Modal);
					window.Page = promoted;
				};
				window.PopCanceled += (_, _) => canceled++;
				window.ModalPopped += (_, _) => modalPopped++;
				promoted.NavigatingFrom += (_, _) => navigatingFrom++;
				promoted.NavigatedFrom += (_, _) => navigatedFrom++;
				promoted.Disappearing += (_, _) => disappearing++;

				var popped = await root.Navigation.PopModalAsync(false);
				await AssertHelpers.AssertEventually(() => wrapper.IsDisposed);

				Assert.Null(popped);
				Assert.Equal(1, canceled);
				Assert.Equal(0, modalPopped);
				Assert.Equal(0, navigatingFrom);
				Assert.Equal(0, navigatedFrom);
				Assert.Equal(0, disappearing);
				Assert.Empty(window.Navigation.ModalStack);
				Assert.Same(promoted, window.Page);
				Assert.Same(window, promoted.Parent);
				Assert.Same(promoted, Assert.Single(((IElementController)window).LogicalChildren));
				Assert.Same(promoted, Assert.Single(((IVisualTreeElement)window).GetVisualChildren()));
				Assert.Same(promotedHandler, promoted.Handler);
			});
		}

		[Fact]
		public async Task PopDoesNotCompleteLifecycleWhenPoppedModalBecomesRootDuringNavigatingFrom()
		{
			SetupBuilder();
			var root = new ContentPage();
			var promoted = new ContentPage();
			var window = new Window(root);
			int disappearing = 0;
			int modalPopped = 0;

			promoted.NavigatingFrom += (_, _) => window.Page = promoted;
			promoted.Disappearing += (_, _) => disappearing++;
			window.ModalPopped += (_, e) =>
			{
				if (e.Modal == promoted)
					modalPopped++;
			};

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				await root.Navigation.PushModalAsync(promoted, false);
				await OnLoadedAsync(promoted);
				var promotedHandler = promoted.Handler;

				var popped = await root.Navigation.PopModalAsync(false);

				Assert.Same(promoted, popped);
				Assert.Equal(0, disappearing);
				Assert.Equal(0, modalPopped);
				Assert.Same(window, promoted.Parent);
				Assert.Same(promotedHandler, promoted.Handler);
				Assert.Same(promoted, Assert.Single(((IElementController)window).LogicalChildren));
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task PopCompletesLifecycleWhenCallbackPromotesLowerModal(bool promoteOnDisappearing, bool isBusy)
		{
			SetupBuilder();
			var root = new ContentPage();
			var lowerModal = new ContentPage();
			var upperModal = new ContentPage();
			var window = new Window(root);
			int disappearing = 0;
			int modalPopped = 0;
			int navigatedFrom = 0;

			Window disappearingWindow = null;
			if (!promoteOnDisappearing)
				upperModal.NavigatingFrom += (_, _) => window.Page = lowerModal;
			upperModal.Disappearing += (_, _) =>
			{
				disappearing++;
				disappearingWindow = upperModal.Window;
				if (promoteOnDisappearing)
					window.Page = lowerModal;
			};
			upperModal.NavigatedFrom += (_, _) => navigatedFrom++;
			window.ModalPopped += (_, e) =>
			{
				if (e.Modal == upperModal)
					modalPopped++;
			};

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				await root.Navigation.PushModalAsync(lowerModal, false);
				await OnLoadedAsync(lowerModal);
				await root.Navigation.PushModalAsync(upperModal, false);
				await OnLoadedAsync(upperModal);
#pragma warning disable CS0618 // IsBusy exercises disappearing cleanup while the modal still belongs to the window.
				upperModal.IsBusy = isBusy;
#pragma warning restore CS0618

				var application = Assert.IsAssignableFrom<Application>(window.Parent);
				int applicationDisappearing = 0;
				application.PageDisappearing += OnPageDisappearing;
				try
				{
					var popped = await root.Navigation.PopModalAsync(false);
					Assert.Same(upperModal, popped);
					Assert.Equal(1, applicationDisappearing);
				}
				finally
				{
					application.PageDisappearing -= OnPageDisappearing;
				}

				Assert.Equal(1, disappearing);
				Assert.Same(window, disappearingWindow);
				Assert.Equal(1, modalPopped);
				Assert.Equal(1, navigatedFrom);
				Assert.Empty(window.Navigation.ModalStack);
				Assert.Same(lowerModal, window.Page);
				Assert.Same(window, lowerModal.Parent);
				Assert.Null(upperModal.Parent);

				void OnPageDisappearing(object sender, Page page)
				{
					if (page == upperModal)
						applicationDisappearing++;
				}
			});
		}

		[Fact]
		public async Task PopWaitingForPresentationIsCanceledByRootPromotion()
		{
			SetupBuilder();
			var root = new ContentPage();
			var promoted = new ContentPage();
			var window = new Window(root);
			int canceled = 0;
			window.PopCanceled += (_, _) => canceled++;

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				var pushTask = root.Navigation.PushModalAsync(promoted, true);
				Assert.False(pushTask.IsCompleted);
				var popTask = root.Navigation.PopModalAsync(false);
				Assert.False(popTask.IsCompleted);
				window.Page = promoted;

				await pushTask;
				Assert.Null(await popTask);
				Assert.Equal(1, canceled);
				Assert.Empty(window.Navigation.ModalStack);
				Assert.Same(promoted, Assert.Single(((IElementController)window).LogicalChildren));
			});
		}

		[Fact]
		public async Task SecondPopWaitingForPresentationThrowsWhenFirstPopEmptiesStack()
		{
			SetupBuilder();
			var root = new ContentPage();
			var modal = new ContentPage();
			var window = new Window(root);
			int canceled = 0;
			window.PopCanceled += (_, _) => canceled++;

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				var pushTask = root.Navigation.PushModalAsync(modal, true);
				Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
				var firstPop = root.Navigation.PopModalAsync(false);
				var secondPop = root.Navigation.PopModalAsync(false);
				Assert.False(pushTask.IsCompleted);
				Assert.False(firstPop.IsCompleted);
				Assert.False(secondPop.IsCompleted);

				await pushTask;
				Assert.Same(modal, await firstPop);
				await Assert.ThrowsAsync<InvalidOperationException>(() => secondPop);
				Assert.Equal(0, canceled);
			});
		}

		[Fact]
		public async Task ReplacingPromotedRootDoesNotCompleteAbandonedPush()
		{
			SetupBuilder();
			var root = new ContentPage();
			var promoted = new ContentPage();
			var replacement = new ContentPage();
			var window = new Window(root);
			var pushedModals = new List<Page>();
			window.ModalPushed += (_, e) => pushedModals.Add(e.Modal);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				var pushTask = root.Navigation.PushModalAsync(promoted, true);
				Assert.False(pushTask.IsCompleted);
				window.Page = promoted;
				window.Page = replacement;
				await pushTask;
				await OnLoadedAsync(replacement);

				Assert.Empty(pushedModals);
				Assert.Empty(window.Navigation.ModalStack);
				Assert.Null(promoted.Parent);
				Assert.Same(replacement, Assert.Single(((IElementController)window).LogicalChildren));
				Assert.Same(replacement, Assert.Single(((IVisualTreeElement)window).GetVisualChildren()));

				var nextModal = new ContentPage();
				await replacement.Navigation.PushModalAsync(nextModal, false);
				await OnLoadedAsync(nextModal);
				await replacement.Navigation.PopModalAsync(false);
				Assert.Same(nextModal, Assert.Single(pushedModals));
			});
		}

		[Fact]
		public async Task AnotherModalCanBecomeRootWhilePromotionDismissalIsPending()
		{
			SetupBuilder();
			var root = new ContentPage();
			var firstRoot = new ContentPage();
			var secondRoot = new ContentPage();
			var presenting = new ContentPage();
			var window = new Window(root);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				await root.Navigation.PushModalAsync(firstRoot, false);
				await OnLoadedAsync(firstRoot);
				await root.Navigation.PushModalAsync(secondRoot, false);
				await OnLoadedAsync(secondRoot);
				var secondController = ((IPlatformViewHandler)secondRoot.Handler).ViewController;

				var pushTask = root.Navigation.PushModalAsync(presenting, true);
				Assert.False(pushTask.IsCompleted);
				window.Page = firstRoot;
				Assert.IsType<ControlsModalWrapper>(secondController.ParentViewController);
				window.Page = secondRoot;
				Assert.IsNotType<ControlsModalWrapper>(secondController.ParentViewController);

				await pushTask;
				var nextModal = new ContentPage();
				await secondRoot.Navigation.PushModalAsync(nextModal, false);
				await OnLoadedAsync(nextModal);
				await secondRoot.Navigation.PopModalAsync(false);

				Assert.Same(secondRoot, Assert.Single(((IElementController)window).LogicalChildren));
				Assert.Same(window, secondRoot.Parent);
				Assert.Empty(window.Navigation.ModalStack);
			});
		}

		[Fact]
		public async Task QueuedModalsAreDetachedWhenOneBecomesWindowRoot()
		{
			SetupBuilder();
			var root = new ContentPage();
			var lowerModal = new ContentPage();
			var promoted = new ContentPage();
			var upperModal = new ContentPage();
			var window = new Window(root);

			// The window has no handler yet, so these pushes stay queued.
			await root.Navigation.PushModalAsync(lowerModal, false);
			await root.Navigation.PushModalAsync(promoted, false);
			await root.Navigation.PushModalAsync(upperModal, false);
			window.Page = promoted;

			Assert.Empty(window.Navigation.ModalStack);
			Assert.Null(lowerModal.Parent);
			Assert.Null(upperModal.Parent);
			Assert.Same(promoted, Assert.Single(((IElementController)window).LogicalChildren));

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(promoted);
				Assert.Empty(window.Navigation.ModalStack);
				Assert.Null(lowerModal.Handler);
				Assert.Null(upperModal.Handler);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task UpperModalDisappearsWhenLowerModalBecomesWindowRoot(bool isBusy)
		{
			SetupBuilder();
			var root = new ContentPage();
			var promoted = new ContentPage();
			var upperModal = new ContentPage();
			var window = new Window(root);
			int appearing = 0, disappearing = 0;
			Window disappearingWindow = null;
			upperModal.Appearing += (_, _) => appearing++;
			upperModal.Disappearing += (_, _) =>
			{
				disappearing++;
				disappearingWindow = upperModal.Window;
			};

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				await root.Navigation.PushModalAsync(promoted, false);
				await OnLoadedAsync(promoted);
				await root.Navigation.PushModalAsync(upperModal, false);
				await OnLoadedAsync(upperModal);
				Assert.Equal(1, appearing);

#pragma warning disable CS0618 // IsBusy is required to exercise the disappearing cleanup.
				upperModal.IsBusy = isBusy;
#pragma warning restore CS0618
				var application = Assert.IsAssignableFrom<Application>(window.Parent);
				var disappearingPages = new List<Page>();
				application.PageDisappearing += OnPageDisappearing;
				try
				{
					window.Page = promoted;
					Assert.Equal(1, disappearing);
					Assert.Same(window, disappearingWindow);
					Assert.Contains(upperModal, disappearingPages);
				}
				finally
				{
					application.PageDisappearing -= OnPageDisappearing;
				}

				await promoted.Navigation.PushModalAsync(upperModal, false);
				await OnLoadedAsync(upperModal);
				Assert.Equal(2, appearing);
				await promoted.Navigation.PopModalAsync(false);

				void OnPageDisappearing(object sender, Page page) => disappearingPages.Add(page);
			});
		}

		[Theory]
		[ClassData(typeof(PageTypes))]
		public async Task PushModalUsingTransparencies(Page rootPage, Page modalPage)
		{
			SetupBuilder();

			var expected = Colors.Red;

			rootPage.BackgroundColor = expected;
			modalPage.BackgroundColor = Colors.Transparent;

			await CreateHandlerAndAddToWindow<IWindowHandler>(rootPage,
				async (handler) =>
				{
					var currentPage = rootPage.GetCurrentPage();
					await currentPage.Navigation.PushModalAsync(modalPage);
					await OnLoadedAsync(modalPage);
					Assert.Single(currentPage.Navigation.ModalStack);

					var rootView = handler.PlatformView;
					Assert.NotNull(rootView);

					var currentView = currentPage.Handler.PlatformView as UIView;
					Assert.NotNull(currentView);
					Assert.NotNull(currentView.Window);
				});
		}
	}
}
