using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using Microsoft.Maui.Platform;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls.Platform
{
	internal partial class ModalNavigationManager
	{
		// We need to wait for the window to be activated the first time before
		// we push any modal views.
		// After it's been activated we can push modals if the app has been sent to
		// the background so we don't care if it becomes inactive
		bool _platformActivated;
		bool _waitForModalToFinish;
		int _pendingRootPromotionDismissals;
		int _modalRootPromotionVersion;
		// Pops leave both stacks before UIKit releases their wrappers.
		readonly Dictionary<Page, Task> _modalDismissals = new();
		readonly Dictionary<Page, ControlsModalWrapper> _pendingRootPromotionWrappers = new();
		readonly List<Page> _startingModalPushes = new();

		partial void CaptureModalOperationVersion(ref int version) => version = _modalRootPromotionVersion;

		partial void CheckModalOperationInvalidated(int version, bool requirePendingModal, ref bool invalidated) =>
			invalidated = version != _modalRootPromotionVersion || (requirePendingModal && _modalPages.Count == 0);

		partial void CheckModalPushAbandoned(NavigationStepRequest request, int operationVersion, ref bool abandoned) =>
			abandoned = operationVersion != _modalRootPromotionVersion && !_modalPages.Contains(request);

		partial void TrackStartingModalPush(Page modal) => _startingModalPushes.Add(modal);

		partial void UntrackStartingModalPush(Page modal) => _startingModalPushes.Remove(modal);

		partial void InitializePlatform()
		{
			_window.Activated += OnWindowActivated;
			_window.Resumed += (_, _) => SyncPlatformModalStack();
			_window.HandlerChanging += OnPlatformWindowHandlerChanging;
			_window.Destroying += (_, _) => _platformActivated = false;
			_window.PropertyChanging += OnWindowPropertyChanging;
			_platformActivated = _window.IsActivated;
		}

		void OnWindowPropertyChanging(object sender, PropertyChangingEventArgs e)
		{
			if (e.PropertyName != Window.PageProperty.PropertyName)
			{
				return;
			}

			if (_currentPage is not null &&
				_currentPage.Handler is IPlatformViewHandler pvh &&
				pvh.ViewController?.PresentedViewController is ModalWrapper &&
				_window.Page != _currentPage)
			{
				ClearModalPages(xplat: true, platform: true);

				// Dismissing the root modal will dismiss everything
				pvh.ViewController.DismissViewController(false, null);
			}
		}

		internal void PrepareModalPageForRoot(Page page)
		{
			if (_platformOverride is not null)
				return;

			bool isPlatformModal = _platformModalPages.Contains(page);
			var wrapper = (page.Handler as IPlatformViewHandler)?.ViewController?.ParentViewController as ControlsModalWrapper;
			bool isBeingDismissed = wrapper is not null && _modalDismissals.ContainsKey(page);
			bool isAwaitingRootDismissal = wrapper is not null &&
				_pendingRootPromotionWrappers.TryGetValue(page, out var pendingWrapper) &&
				ReferenceEquals(wrapper, pendingWrapper);
			if (!isPlatformModal && !isBeingDismissed && !isAwaitingRootDismissal &&
				!_startingModalPushes.Contains(page) && !_modalPages.TryGetValue(page, out _))
				return;

			var modalPages = new List<Page>(_modalPages.Pages);
			var visibleModal = modalPages.Count > 0 ? modalPages[modalPages.Count - 1] : null;
			// A pop can remove the top request before notifying the still-presented page.
			var outgoingModal = _platformModalPages.Count > 0 && !modalPages.Contains(CurrentPlatformModalPage)
				? CurrentPlatformModalPage
				: null;
			var platformPages = new List<(Page Page, IElementHandler? Handler)>();
			foreach (var modal in _platformModalPages)
			{
				platformPages.Add((modal, modal.Handler));
				if (!modalPages.Contains(modal))
					modalPages.Add(modal);
			}

			var pendingTransitions = new List<Task> { _waitForModalToFinishTask };
			foreach (var (modal, dismissal) in _modalDismissals)
			{
				platformPages.Add((modal, modal.Handler));
				if (!modalPages.Contains(modal))
					modalPages.Add(modal);
				pendingTransitions.Add(dismissal);
			}

			var trackedPages = new List<Page>();
			var wrappers = new List<ControlsModalWrapper>();
			foreach (var (modal, handler) in platformPages)
			{
				if ((handler as IPlatformViewHandler)?.ViewController?.ParentViewController is ControlsModalWrapper modalWrapper)
				{
					if (_pendingRootPromotionWrappers.TryAdd(modal, modalWrapper))
						trackedPages.Add(modal);
					if (!wrappers.Contains(modalWrapper))
						wrappers.Add(modalWrapper);
				}
			}

			if (wrapper is not null && !wrappers.Contains(wrapper))
				wrappers.Add(wrapper);

			var pendingTransition = Task.WhenAll(pendingTransitions);
			var dismissalFinished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			_pendingRootPromotionDismissals++;
			_modalRootPromotionVersion++;
			_waitForModalToFinishTask = Task.WhenAll(pendingTransition, dismissalFinished.Task);

			try
			{
				ClearModalPages(xplat: true, platform: true);
				if (outgoingModal?.Window == _window)
					SendDisappearingToAbandonedModal(outgoingModal, page);
				SendDisappearingToAbandonedModal(visibleModal, page);
				wrapper?.DetachModal();

				foreach (var modal in modalPages)
					_window.RemoveModalPageForRootChange(modal);
			}
			catch
			{
				foreach (var modal in trackedPages)
					_pendingRootPromotionWrappers.Remove(modal);
				_pendingRootPromotionDismissals--;
				dismissalFinished.TrySetResult();
				throw;
			}

			var logger = _window.FindMauiContext(true)?.Services?.CreateLogger<ModalNavigationManager>();
			DismissModalsForRootChangeAsync(page, wrapper, wrappers, platformPages, trackedPages, pendingTransition, dismissalFinished)
				.FireAndForget(logger);
		}

		async Task DismissModalsForRootChangeAsync(
			Page page,
			ControlsModalWrapper? wrapper,
			List<ControlsModalWrapper> wrappers,
			List<(Page Page, IElementHandler? Handler)> platformPages,
			List<Page> trackedPages,
			Task pendingTransition,
			TaskCompletionSource dismissalFinished)
		{
			bool succeeded = false;
			try
			{
				// Finish any native transition before dismissing or disposing its wrappers.
				await pendingTransition;

				// A detached root can still present an upper modal, so dismiss each captured wrapper
				// through its current presenter rather than only dismissing the original root wrapper.
				for (int i = wrappers.Count - 1; i >= 0; i--)
				{
					var modalWrapper = wrappers[i];
					if (modalWrapper.Handle != IntPtr.Zero &&
						modalWrapper.PresentingViewController is UIViewController presenter &&
						presenter.Handle != IntPtr.Zero &&
						presenter.PresentedViewController == modalWrapper)
						await presenter.DismissViewControllerAsync(false);
				}

				wrapper?.Dispose();
				foreach (var (modal, handler) in platformPages)
				{
					if (modal != page && modal.RealParent is null && modal.Handler == handler)
						DisposeHelpers.DisposeModalAndChildHandlers(modal);
				}

				succeeded = true;
			}
			finally
			{
				// Always release waiting modal operations, so a failed cleanup cannot block navigation.
				foreach (var modal in trackedPages)
					_pendingRootPromotionWrappers.Remove(modal);
				_pendingRootPromotionDismissals--;
				dismissalFinished.TrySetResult();

				if (succeeded)
					SyncModalStackWhenPlatformIsReady();
			}
		}

		static void SendDisappearingToAbandonedModal(Page? visibleModal, Page promotedPage)
		{
			if (visibleModal is not null && visibleModal != promotedPage)
				visibleModal.SendDisappearing();
		}

		Task SyncModalStackWhenPlatformIsReadyCoreAsync() =>
			SyncPlatformModalStackAsync();

		bool IsModalPlatformReadyCore => _platformActivated && !_waitForModalToFinish && _pendingRootPromotionDismissals == 0;

		void OnPlatformWindowHandlerChanging(object? sender, HandlerChangingEventArgs e)
		{
			_platformActivated = _window.IsActivated;
		}

		void OnWindowActivated(object? sender, EventArgs e)
		{
			if (!_platformActivated)
			{
				_platformActivated = true;
				SyncModalStackWhenPlatformIsReady();
			}
		}

		UIViewController? WindowViewController
		{
			get
			{
				if (_window?.Page?.Handler is IPlatformViewHandler pvh &&
					pvh.ViewController?.ViewIfLoaded?.Window is not null)
				{
					return pvh.ViewController;
				}

				return WindowMauiContext.
						GetPlatformWindow()?
						.RootViewController;
			}
		}

		async Task<Page> PopModalPlatformCoreAsync(bool animated)
		{
			var modal = CurrentPlatformModalPage;
			var isFinalModal = _platformModalPages.Count == 1;
			_platformModalPages.Remove(modal);

			var handler = modal.Handler;
			var controller = (handler as IPlatformViewHandler)?.ViewController;

			if (controller?.ParentViewController is ModalWrapper modalWrapper &&
				modalWrapper.PresentingViewController is not null)
			{
				var presenter = _platformModalPages.Count > 0 ? _platformModalPages[_platformModalPages.Count - 1] : _window.Page;
				animated = Animations.ModalPageTransitions.PrepareDismiss(modalWrapper, modal, presenter, animated);

				if (isFinalModal &&
					_window.Page is Shell shell &&
					shell.Navigation.ModalStack.Count == 0 &&
					shell.GetCurrentShellPage() is Page shellPage)
				{
					if (isFinalModal &&
						_window.Page is Shell shell &&
						shell.Navigation.ModalStack.Count == 0 &&
						shell.GetCurrentShellPage() is Page shellPage)
					{
						// A Shell item change under the modal can leave its toolbar appearance stale.
						((IShellController)shell).AppearanceChanged(shellPage, false);
					}

					await modalWrapper.PresentingViewController.DismissViewControllerAsync(animated);
					// A root promotion transfers ownership of the detached handler to Window.
					if (modalWrapper is not ControlsModalWrapper { IsModalDetached: true } && modal.Handler == handler)
						DisposeHelpers.DisposeModalAndChildHandlers(modal);
				}
				finally
				{
					_modalDismissals.Remove(modal);
					dismissalFinished.TrySetResult();
				}
				return modal;
			}

			// if the presenting VC is null that means the modal window was already dismissed
			// this will usually happen as a result of swapping out the content on the window
			// which is what was acting as the PresentingViewController
			DisposeHelpers.DisposeModalAndChildHandlers(modal);
			return modal;
		}

		Task PushModalPlatformCoreAsync(Page modal, bool animated)
		{
			EndEditing();

			_platformModalPages.Add(modal);

			if (_window?.Page?.Handler is not null)
			{
				return PresentModal(modal, animated && _window.IsActivated);
			}

			return Task.CompletedTask;
		}

		async Task PresentModal(Page modal, bool animated)
		{
			bool failed = false;
			TaskCompletionSource presentFinished = new TaskCompletionSource();
			try
			{
				_waitForModalToFinishTask = presentFinished.Task;
				_waitForModalToFinish = true;

				var modalHandler = modal.ToHandler(WindowMauiContext);

				// The modal became the window root while its handler was being created.
				if (!_platformModalPages.Contains(modal))
					return;

				var wrapper = new ControlsModalWrapper(modalHandler);

				var presenter = _platformModalPages.Count > 1 ? _platformModalPages[_platformModalPages.Count - 2] : _window.Page;
				animated = Animations.ModalPageTransitions.PreparePresent(wrapper, presenter, modal, animated);

				if (_platformModalPages.Count > 1)
				{
					var topPage = _platformModalPages[_platformModalPages.Count - 2];
					var controller = (topPage?.Handler as IPlatformViewHandler)?.ViewController;
					if (controller?.ViewIfLoaded?.Window is not null)
					{
						await controller.PresentViewControllerAsync(wrapper, animated);
						await Task.Delay(5);
						return;
					}
				}

				// One might wonder why these delays are here... well thats a great question. It turns out iOS will claim the 
				// presentation is complete before it really is. It does not however inform you when it is really done (and thus 
				// would be safe to dismiss the VC). Fortunately this is almost never an issue

				if (WindowViewController is not null)
				{
					// This is branched, because if the modal is a popover and can't display correctly for some reason, we want it to fail
					if (wrapper.ModalPresentationStyle == UIKit.UIModalPresentationStyle.Popover)
					{
						if (wrapper.PopoverPresentationController is not null && WindowViewController.View is not null)
						{
							await WindowViewController.PresentViewControllerAsync(wrapper, animated);
							await Task.Delay(5);
						}
						else
						{
							failed = true;
						}
					}
					else
					{
						await WindowViewController.PresentViewControllerAsync(wrapper, animated);
						await Task.Delay(5);
					}
				}
			}
			catch
			{
				failed = true;
				throw;
			}
			finally
			{
				_waitForModalToFinish = false;
				presentFinished.SetResult();

				if (!failed)
				{
					SyncModalStackWhenPlatformIsReady();
				}
			}

		}

		void EndEditing()
		{
			// If any text entry controls have focus, we need to end their editing session
			// so that they are not the first responder; if we don't some things (like the activity indicator
			// on pull-to-refresh) will not work correctly. 

			// The topmost modal on the stack will have the Window; we can use that to end any current
			// editing that's going on 
			if (_platformModalPages.Count > 0)
			{
				var uiViewController = (_platformModalPages[_platformModalPages.Count - 1].Handler as IPlatformViewHandler)?.ViewController;
				uiViewController?.View?.Window?.EndEditing(true);
				return;
			}

			// TODO MAUI
			// If there aren't any modals, then the platform renderer will have the Window
			_window?.NativeWindow?.EndEditing(true);
		}
	}
}
