using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Windowing;

namespace Microsoft.Maui.Controls.Platform
{
	internal partial class ModalNavigationManager
	{
		WindowRootViewContainer Container =>
			_window.NativeWindow.Content as WindowRootViewContainer ??
			throw new InvalidOperationException("Root container Panel not found");

		bool _firstActivated;

		readonly Dictionary<Page, NavigationRootManager> _modalNavigationRoots = new();
		readonly Dictionary<Page, TaskCompletionSource<bool>> _pendingModalDismissals = new();

		// Tracks the AppWindow subscription used to update the top modal's title bar
		// when the user enters or exits full-screen while a modal is visible.
		AppWindow? _appWindowForPresenterChanges;

		// Captured at subscription time from the WinUI Window (a DependencyObject with a
		// guaranteed non-null DispatcherQueue). AppWindow.DispatcherQueue returns null because
		// AppWindow does not implement IDispatcherQueueObject, so we cannot use sender.DispatcherQueue
		// in the Changed event handler.
		Microsoft.UI.Dispatching.DispatcherQueue? _windowDispatcherQueue;

		partial void CheckModalPushAbandoned(NavigationStepRequest request, int operationVersion, ref bool abandoned) =>
			abandoned = _useBuiltInPlatform && !_modalPages.Contains(request);

		partial void InitializePlatform()
		{
			_window.Created += (_, _) => SyncModalStackWhenPlatformIsReady();
			_window.Destroying += (_, _) => DisconnectPlatformWindow();
			_window.Activated += OnWindowActivated;
			_window.HandlerChanging += OnPlatformWindowHandlerChanging;
		}

		void OnPlatformWindowHandlerChanging(object? sender, HandlerChangingEventArgs e)
		{
			// When the WinUI window handler is recreated (e.g., activity recreation on Windows),
			// the AppWindow instance may change. Clear the subscription to the old AppWindow so
			// that SubscribeToPresenterChanges() can attach to the new one when the modal stack
			// is resynced after the handler is reconnected.
			if (e.OldHandler is not null)
			{
				DisconnectPlatformWindow();
			}
		}

		void DisconnectPlatformWindow()
		{
			_firstActivated = false;
			UnsubscribeFromPresenterChanges();

			ClearIncomingPage()?.TrySetCanceled();

			foreach (var dismissal in _pendingModalDismissals.Values)
				dismissal.TrySetCanceled();
			_pendingModalDismissals.Clear();

			// A modal's native root can outlive its page handler.
			foreach (var modalRoot in _modalNavigationRoots.Values)
			{
				modalRoot.SetTitleBar(null, null);
				modalRoot.Disconnect();
			}
			_modalNavigationRoots.Clear();
		}

		partial void CheckPendingPlatformDismissalReady(ref bool ready)
		{
			// A deferred pop can remove its tracked root without an outgoing page handler.
			ready = _useBuiltInPlatform && IsWindowReady && IsWindowReadyForModals &&
				_platformModalPages.Count > 0 &&
				_pendingPopAnimations.ContainsKey(CurrentPlatformModalPage) &&
				_modalNavigationRoots.ContainsKey(CurrentPlatformModalPage);
		}

		partial void CompletePendingModalDismissal(Page page, Exception? error)
		{
			if (_pendingModalDismissals.Remove(page, out var dismissal))
			{
				if (error is null)
					dismissal.TrySetResult(true);
				else
					dismissal.TrySetException(error);
			}
		}

		void OnWindowActivated(object? sender, EventArgs e)
		{
			if (!_firstActivated)
			{
				_firstActivated = true;
				SyncModalStackWhenPlatformIsReady();
			}
		}

		async Task<Page> PopModalPlatformCoreAsync(bool animated)
		{
			var generation = ScopeGeneration;
			var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			var poppedPage = CurrentPlatformModalPage;
			_platformModalPages.Remove(poppedPage);
			SetCurrent(CurrentPlatformPage, poppedPage, true, completion);
			await completion.Task;
			if (generation != ScopeGeneration)
				throw new OperationCanceledException("The modal navigation scope was invalidated.");
			return poppedPage;
		}

		partial void GetPendingModalDismissal(Page modal, ref Task? dismissal)
		{
			// A page still on the logical stack is a real duplicate; ValidateModalPush rejects it.
			if (!_useBuiltInPlatform || _modalPages.TryGetValue(modal, out _) || !_pendingPopAnimations.ContainsKey(modal))
				return;

			if (!_pendingModalDismissals.TryGetValue(modal, out var pending))
			{
				pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				_pendingModalDismissals[modal] = pending;
			}

			dismissal = pending.Task;
		}

		partial void ValidateModalPush(Page modal)
		{
			if (_modalPages.TryGetValue(modal, out _) || _modalNavigationRoots.ContainsKey(modal))
				throw new InvalidOperationException("The page is already on the modal stack.");
		}

		async Task PushModalPlatformCoreAsync(Page modal, bool animated)
		{
			_ = modal ?? throw new ArgumentNullException(nameof(modal));

			var generation = ScopeGeneration;
			var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			var currentPage = CurrentPlatformPage;
			_platformModalPages.Add(modal);
			SetCurrent(modal, currentPage, false, completion);
			await completion.Task;
			if (generation != ScopeGeneration)
				throw new OperationCanceledException("The modal navigation scope was invalidated.");
		}

		void RemovePage(Page page, bool popping)
		{
			if (page is null)
				return;

			if (!_modalNavigationRoots.TryGetValue(page, out var windowManager))
			{
				var mauiContext = page.FindMauiContext() ??
					throw new InvalidOperationException("Maui Context removed from outgoing page too early");
				windowManager = mauiContext.GetNavigationRootManager();
			}

			Container.RemovePage(windowManager.RootView);

			if (!popping)
				return;

			page
				.FindMauiContext()
				?.GetNavigationRootManager()
				?.Disconnect();

			page.DisconnectHandlers();
		}

		IDisposable? _waitingForIncomingPage;
		Page? _incomingPage;
		UI.Xaml.FrameworkElement? _incomingPlatformView;
		TaskCompletionSource<bool>? _incomingPageCompletion;

		TaskCompletionSource<bool>? ClearIncomingPage()
		{
			var completion = _incomingPageCompletion;
			_waitingForIncomingPage?.Dispose();
			_waitingForIncomingPage = null;
			_incomingPage = null;
			_incomingPlatformView = null;
			_incomingPageCompletion = null;
			return completion;
		}

		void WaitForIncomingPage(Page page, UI.Xaml.FrameworkElement platform, TaskCompletionSource<bool> completion)
		{
			if (platform.IsLoaded)
			{
				completion.TrySetResult(true);
				return;
			}

			_incomingPage = page;
			_incomingPlatformView = platform;
			_incomingPageCompletion = completion;
			_waitingForIncomingPage = platform.OnLoaded(() =>
			{
				if (ReferenceEquals(_incomingPageCompletion, completion))
					ClearIncomingPage()?.TrySetResult(true);
			});
		}

		void SetCurrent(
			Page newPage,
			Page previousPage,
			bool popping,
			TaskCompletionSource<bool> completion)
		{
			var completesDismissedPush = popping && ReferenceEquals(_incomingPage, previousPage);
			// A user's Loaded handler can start another transition before our Loaded callback runs.
			var previousPageLoaded = _incomingPlatformView?.IsLoaded == true;
			var previousCompletion = ClearIncomingPage();
			if (!completesDismissedPush && previousCompletion is not null)
			{
				if (previousPageLoaded)
					previousCompletion.TrySetResult(true);
				else
					previousCompletion.TrySetCanceled();
			}

			try
			{
				if (popping)
				{
					RemovePage(previousPage, popping);
				}
				else if (newPage.BackgroundColor.IsDefault() && newPage.Background.IsEmpty)
				{
					RemovePage(previousPage, popping);
				}

				if (Container is null || newPage is null)
					return;

				// pushing modal
				if (!popping)
				{
					var modalContext =
						WindowMauiContext
							.MakeScoped(registerNewNavigationRoot: true);

					newPage.Toolbar ??= new Toolbar(newPage);
					_ = newPage.Toolbar.ToPlatform(modalContext);

					// Hide titlebar on previous page
					var previousContext = previousPage.FindMauiContext();
					if (previousContext is not null)
					{
						var navRoot = previousContext.GetNavigationRootManager();
						if (navRoot.RootView is WindowRootView wrv && wrv.AppTitleBarContainer is not null)
						{
							wrv.SetTitleBarVisibility(UI.Xaml.Visibility.Collapsed);
						}
					}

					var windowManager = modalContext.GetNavigationRootManager();
					if (windowManager is not null)
					{
						_modalNavigationRoots.Add(newPage, windowManager);

						// The NavigationRootManager constructor unconditionally reserves 32px for the
						// title bar based on ExtendsContentIntoTitleBar (true by default). Suppress
						// this reservation when the app has hidden the title bar (IsVisible = false)
						// or when running in full-screen mode (no OS window controls to avoid).
						// This also clears the InputNonClientPointerSource passthrough regions, fixing
						// the unclickable top area that would otherwise remain in full-screen mode.
						// Use the same predicate as the pop/presenter-change paths so all paths agree.
						bool showTitleBarOnPush = !IsWindowFullScreen() && ((_window.TitleBar as TitleBar)?.IsVisible ?? true);
						if (!showTitleBarOnPush)
						{
							windowManager.SetTitleBarVisibility(false);
						}

						// Set the titlebar on the new navigation root
						if (previousPage is not null &&
							previousPage.GetParentWindow() is Window window &&
							window.TitleBar is TitleBar titlebar)
						{
							windowManager.SetTitleBar(titlebar, modalContext);
						}

						var platform = newPage.ToPlatform(modalContext);
						// Handler creation can pop this modal and remove its root before it is attached.
						if (!_modalNavigationRoots.TryGetValue(newPage, out var currentRoot) ||
							!ReferenceEquals(currentRoot, windowManager))
						{
							if (newPage.Parent is null && ReferenceEquals(newPage.Handler?.MauiContext, modalContext))
								newPage.DisconnectHandlers();
							completion.TrySetResult(true);
							return;
						}

						WaitForIncomingPage(newPage, platform, completion);
						windowManager.Connect(platform);
						Container.AddPage(windowManager.RootView);

						// Subscribe once (when first modal is pushed) so that full-screen
						// entry/exit while the modal is shown updates the modal's title bar.
						if (_platformModalPages.Count == 1)
						{
							SubscribeToPresenterChanges();
						}
					}
				}
				// popping modal
				else
				{
					// Unsubscribe from presenter changes once the last modal is popped.
					if (_platformModalPages.Count == 0)
					{
						UnsubscribeFromPresenterChanges();
					}

					var context = newPage.FindMauiContext();
					var windowManager = context?.GetNavigationRootManager() ??
						throw new InvalidOperationException("Previous Page Has Lost its MauiContext");

					var navRoot = context.GetNavigationRootManager();
					// Combine presenter state with the app's explicit TitleBar.IsVisible setting.
					// Casting to the concrete TitleBar type is safe — ModalNavigationManager is in the
					// same assembly and TitleBar is the only platform implementation on Windows.
					// Defaults to true (show title bar) when no custom TitleBar is set.
					bool showTitleBar = !IsWindowFullScreen() && ((_window.TitleBar as TitleBar)?.IsVisible ?? true);

					if (navRoot.RootView is WindowRootView wrv && wrv.AppTitleBarContainer is not null)
					{
						// Always restore the visual containers to Visible. The reserved height
						// (WindowTitleBarContentControlMinHeight via navRoot.SetTitleBarVisibility below)
						// will be 0 in full-screen, so no space is taken. Keeping the container Visible
						// avoids a permanent collapse when the window later exits full-screen after
						// the modal has already been dismissed. Height is restored by the
						// WM_STYLECHANGING handler in MauiWinUIWindow when the window leaves full-screen.
						wrv.SetTitleBarVisibility(UI.Xaml.Visibility.Visible);
					}

					navRoot?.SetTitleBarVisibility(showTitleBar);

					// Restore the titlebar
					if (_window.TitleBar is TitleBar titlebar)
					{
						windowManager.SetTitleBar(titlebar, context);
					}

					var platform = newPage.ToPlatform();

					if (popping &&
						newPage is Shell shell &&
						shell.Navigation.ModalStack.Count == 0 &&
						shell.GetCurrentShellPage() is Page shellPage)
					{
						// A Shell item switch under the modal can reset its retained toolbar before it is shown again.
						((IShellController)shell).AppearanceChanged(shellPage, false);
					}

					WaitForIncomingPage(newPage, platform, completion);
					Container.AddPage(windowManager.RootView);
				}
			}
			catch (Exception error) when (error.HResult == -2147417842)
			{
				//This exception prevents the Main Page from being changed in a child
				//window or a different thread, except on the Main thread.
				//HEX 0x8001010E 
				throw new InvalidOperationException(
					"Changing the current page is only allowed if it's being called from the same UI thread." +
					"Please ensure that the new page is in the same UI thread as the current page.", error);
			}
			finally
			{
				// A deferred dismissal can remove a modal before it loads. Its push no longer needs to wait for Loaded.
				if (completesDismissedPush)
					previousCompletion?.TrySetResult(true);
			}
		}

		// Returns true when the window is currently in full-screen presentation mode.
		bool IsWindowFullScreen()
		{
			var platformWindow = WindowMauiContext?.GetPlatformWindow();
			if (platformWindow is null)
			{
				return false;
			}

			return platformWindow.GetAppWindow()?.Presenter?.Kind == AppWindowPresenterKind.FullScreen;
		}

		// Subscribes to AppWindow.Changed (once) when the first modal is pushed so that
		// entering or exiting full-screen while a modal is visible is handled correctly.
		void SubscribeToPresenterChanges()
		{
			if (_appWindowForPresenterChanges is not null)
			{
				return;
			}

			var platformWindow = WindowMauiContext?.GetPlatformWindow();
			if (platformWindow is null)
			{
				return;
			}

			var appWindow = platformWindow.GetAppWindow();
			if (appWindow is null)
			{
				return;
			}

			_windowDispatcherQueue = platformWindow.DispatcherQueue;
			_appWindowForPresenterChanges = appWindow;
			_appWindowForPresenterChanges.Changed += OnAppWindowPresenterChanged;
		}

		// Removes the AppWindow.Changed subscription when the last modal is popped or
		// the window is being destroyed.
		void UnsubscribeFromPresenterChanges()
		{
			if (_appWindowForPresenterChanges is null)
			{
				return;
			}

			_appWindowForPresenterChanges.Changed -= OnAppWindowPresenterChanged;
			_appWindowForPresenterChanges = null;
			_windowDispatcherQueue = null;
		}

		// Fires whenever the window's AppWindow.Presenter changes (e.g., windowed ↔ full-screen).
		// Updates the top-most modal's NavigationRootManager so its title bar height and margins
		// match the new presenter mode.
		void OnAppWindowPresenterChanged(AppWindow sender, AppWindowChangedEventArgs args)
		{
			if (!args.DidPresenterChange)
			{
				return;
			}

			// AppWindow.Changed is not guaranteed to fire on the UI thread, so marshal ALL
			// MAUI/WinUI state reads (modal list, MauiContext, Presenter) onto the dispatcher.
			// This avoids races with modal pop/disconnect and COM apartment violations.
			// Re-check that a modal is still present at dispatch time before acting.
			// NOTE: sender.DispatcherQueue is null for AppWindow (it does not implement
			// IDispatcherQueueObject), so we use the window's DispatcherQueue captured at
			// subscription time instead.
			_windowDispatcherQueue?.TryEnqueue(() =>
			{
				if (_platformModalPages.Count == 0)
				{
					return;
				}

				var topModal = _platformModalPages[_platformModalPages.Count - 1];
				var rootManager = topModal.FindMauiContext()?.GetNavigationRootManager();
				if (rootManager is null)
				{
					return;
				}

				bool isFullScreen = sender.Presenter?.Kind == AppWindowPresenterKind.FullScreen;
				// Combine presenter state with the app's explicit TitleBar.IsVisible setting so that
				// an app that intentionally hides its TitleBar does not have the reservation forced
				// back on when leaving full-screen. Defaults to true when no TitleBar is set.
				bool showTitleBar = !isFullScreen && ((_window.TitleBar as TitleBar)?.IsVisible ?? true);
				rootManager.SetTitleBarVisibility(showTitleBar);
			});
		}
	}
}
