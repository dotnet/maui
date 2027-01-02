#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using CoreFoundation;
using UIKit;

namespace Microsoft.Maui.Handlers
{
	public partial class NavigationViewHandler : ViewHandler<IStackNavigationView, UIView>, IPlatformViewHandler
	{
		NavigationControllerManager? _navManager;

		/// <summary>
		/// Controls-layer configuration. Set by <c>NavigationPage.RemapForControls()</c> to wire
		/// all callbacks and customization points in one place. When null, the handler uses
		/// Core-only defaults (standard UINavigationBar, no lifecycle callbacks).
		/// </summary>
		internal static NavigationViewHandlerControlsConfiguration? ControlsConfiguration { get; set; }

		public IStackNavigationView NavigationView => ((IStackNavigationView)VirtualView);

		public IReadOnlyList<IView> NavigationStack { get; private set; } = new List<IView>();

		// Maps IView → UIViewController for the navigation stack
		readonly Dictionary<IView, UIViewController> _viewControllerMap = new();

		// The MAUI stack expected after the in-flight UIKit navigation (push or pop) completes.
		// Set in RequestNavigation before calling PushViewController/PopViewController;
		// consumed in OnNavigationComplete (DidShowViewController) to call NavigationFinished.
		// When null, DidShowViewController was triggered by a native pop (back button/swipe).
		List<IView>? _pendingNavigationStack;

		// Before filtering out native pops, the request identifies which removals MAUI owns.
		IReadOnlyList<IView>? _pendingNavigationRequestedStack;

		// UIKit queues a push while another transition is running. Until the requested view controller
		// has been in the UIKit stack, its absence doesn't mean that the user popped it.
		bool _requestedViewControllerEnteredStack;

		// Views that UIKit popped natively while a MAUI navigation was requested before the pop
		// was synced. OnNavigationComplete cleans them up once UIKit has finished animating them.
		readonly List<IView> _unsyncedNativePops = new();

		NavigationRequest? _navigationAfterNativePop;

		/// <summary>
		/// The managed UINavigationController, exposed for Controls-layer appearance helpers.
		/// </summary>
		internal UINavigationController? NavigationController => _navManager?.NavigationController;

		UIViewController? IPlatformViewHandler.ViewController => _navManager?.NavigationController;

		protected override UIView CreatePlatformView()
		{
			var navBarType = ControlsConfiguration?.NavigationBarType ?? typeof(UINavigationBar);
			_navManager = new NavigationControllerManager(navBarType, new NavigationViewDelegate(this));
			return _navManager.NavigationController.View!;
		}

		protected override void ConnectHandler(UIView platformView)
		{
			base.ConnectHandler(platformView);
			_navManager!.SetupInteractivePopGesture();
		}

		private protected override void OnDisconnectHandler(UIView platformView)
		{
			_navManager?.Dispose();
			_navManager = null;

			foreach (var kvp in _viewControllerMap)
			{
				kvp.Value.View?.RemoveFromSuperview();
				(kvp.Value as IDisposable)?.Dispose();
			}
			_viewControllerMap.Clear();
			NavigationStack = new List<IView>();
			_pendingNavigationStack = null;
			_pendingNavigationRequestedStack = null;
			_unsyncedNativePops.Clear();
			_navigationAfterNativePop = null;

			base.OnDisconnectHandler(platformView);
		}

		void RequestNavigation(NavigationRequest args)
		{
			if (_navManager is not NavigationControllerManager navManager)
			{
				return;
			}

			var newStack = args.NavigationStack;
			var oldStack = NavigationStack;
			bool animated = args.Animated;


			if (newStack.Count == 0)
			{
				return;
			}

			// A native pop removes the view controller when its animation starts, but the MAUI stack
			// is only synced when it ends. Leave the popped pages out of a request made in between,
			// otherwise SyncMiddleOfStack would put them back under the running animation.
			SetAsideNativePops(oldStack);
			if (_unsyncedNativePops.Count > 0)
			{
				newStack = newStack.Except(_unsyncedNativePops).ToList();
				oldStack = NavigationStack;
				if (newStack.Count == 0)
				{
					// The native pop won the race. Keep the remaining UIKit stack instead
					// of removing its last page, and finish the managed request below.
					newStack = oldStack;
				}

				if (newStack[newStack.Count - 1] == oldStack[oldStack.Count - 1])
				{
					// This request would complete inline, letting callbacks reuse a
					// popped page before UIKit has finished with its old controller.
					_navigationAfterNativePop = args;
					return;
				}
			}

			// Determine what navigation operation(s) to perform
			bool midStackChanged = false;
			if (oldStack.Count == 0)
			{
				// Initial load — push all pages
				for (int index = 0; index < newStack.Count; index++)
				{
					var vc = GetOrCreateViewController(newStack[index]);

					if (index == 0)
					{
						navManager.NavigationController.SetViewControllers(new[] { vc }, false);
						navManager.UpdateTopVCCache(vc);
					}
					else
					{
						var tcs = navManager.PushViewController(vc, animated && index == newStack.Count - 1);
						if (!animated || index < newStack.Count - 1)
						{
							navManager.CompletePushImmediately(vc);
						}
					}
				}
			}
			else if (newStack.Count >= oldStack.Count && newStack[newStack.Count - 1] != oldStack[oldStack.Count - 1])
			{
				// Push — top page changed and stack grew or stayed same size
				// First handle any mid-stack inserts (exclude top page — it will be pushed separately)
				if (newStack.Count > 1)
				{
					var midStack = newStack.Take(newStack.Count - 1).ToList();
					if (SyncMiddleOfStack(midStack))
					{
						// Clean up VCs for pages removed from mid-stack during the push.
						// OnNavigationComplete only cleans up pops (pendingStack < NavigationStack),
						// so mid-stack removals during a push would leak without this.
						var midSet = new HashSet<IView>(midStack);
						foreach (var view in oldStack)
						{
							if (view != newStack[newStack.Count - 1] && !midSet.Contains(view))
							{
								if (_viewControllerMap.TryGetValue(view, out var staleVc))
								{
									(staleVc as IDisposable)?.Dispose();
								}
								_viewControllerMap.Remove(view);
							}
						}
					}
				}

				// Push the new top page.
				// Store expected stack; OnNavigationComplete (DidShowViewController) will call
				// NavigationFinished once the push animation finishes.
				var topView = newStack[newStack.Count - 1];
				var vc = GetOrCreateViewController(topView);
				var pendingStack = SetPendingNavigationStack(newStack, args.NavigationStack);
				_requestedViewControllerEnteredStack = false;
				PushPlatformViewController(vc, animated);
				if (_pendingNavigationStack == pendingStack)
				{
					_requestedViewControllerEnteredStack |= navManager.ActiveViewControllers().Contains(vc);
				}

				return;
			}
			else if (newStack.Count < oldStack.Count)
			{
				// Pop — stack shrunk

				if (newStack[newStack.Count - 1] != oldStack[oldStack.Count - 1])
				{
					// Top page changed — pop with animation.
					// Before popping, sync mid-stack changes (inserts/removals below the top).
					// We must keep the OLD top VC in the stack so PopViewController can
					// pop it with animation — otherwise SyncMiddleOfStack would remove it
					// and PopViewController would pop the WRONG page (double-pop bug).
					var oldTopView = oldStack[oldStack.Count - 1];
					var prePopStack = new List<IView>(newStack) { oldTopView };
					SyncMiddleOfStack(prePopStack);

					if (newStack.Count == 1)
					{
						// Pop to root
						var rootVC = GetOrCreateViewController(newStack[0]);
						var pendingStack = SetPendingNavigationStack(newStack, args.NavigationStack);
						_requestedViewControllerEnteredStack = true;

						bool isOnscreen = navManager.NavigationController.ViewIfLoaded?.Window is not null;
						navManager.PopToRootViewController(rootVC, animated && isOnscreen);
						// Only offscreen tabs need the fallback: onscreen pops wait for UIKit to show the root.
						if (!isOnscreen && ReferenceEquals(_pendingNavigationStack, pendingStack))
						{
							navManager.UpdateTopVCCache(rootVC);
							CompletePendingNavigation();
						}

						return;
					}
					else
					{
						SetPendingNavigationStack(newStack, args.NavigationStack);
						_requestedViewControllerEnteredStack = true;
						navManager.PopViewController(animated);

						return;
					}
				}
				else
				{
					// Top page same — just mid-stack removals
					midStackChanged = SyncMiddleOfStack(newStack);
				}
			}
			else
			{
				// Stack size same, top page same — mid-stack changes only
				midStackChanged = SyncMiddleOfStack(newStack);
			}

			NavigationStack = new List<IView>(newStack);
			NavigationView.NavigationFinished(NavigationStack);

			// Clean up VCs for pages removed from the stack (mid-stack removals).
			// Without this, removed pages' VCs stay in _viewControllerMap with active
			// PropertyChanged/CollectionChanged subscriptions, leaking the page.
			if (midStackChanged)
			{
				var newSet = new HashSet<IView>(newStack);
				foreach (var view in oldStack)
				{
					if (!newSet.Contains(view))
					{
						if (_viewControllerMap.TryGetValue(view, out var vc))
						{
							(vc as IDisposable)?.Dispose();
						}
						_viewControllerMap.Remove(view);
					}
				}
			}

			// After mid-stack changes, the top VC's left bar button may need updating
			// (e.g., flyout icon → back button after InsertPageBefore at root).
			// Only fire when SyncMiddleOfStack actually modified VCs to avoid extra
			// ShouldShowToolbarButton calls during initial setup or no-op syncs.
			if (midStackChanged && ControlsConfiguration?.OnMidStackChanged is { } onMidStackChanged)
			{
				var topVC = _navManager?.NavigationController.TopViewController;
				if (topVC is not null)
				{
					onMidStackChanged(topVC);
				}
			}
		}



		internal virtual void PushPlatformViewController(UIViewController controller, bool animated) =>
			_navManager!.PushViewController(controller, animated);

		List<IView> SetPendingNavigationStack(IReadOnlyList<IView> stack, IReadOnlyList<IView> requestedStack)
		{
			var pendingStack = new List<IView>(stack);
			_pendingNavigationRequestedStack = stack == requestedStack ? pendingStack : new List<IView>(requestedStack);
			return _pendingNavigationStack = pendingStack;
		}

		void SetAsideNativePops(IEnumerable<IView> views)
		{
			var activeVCs = _navManager?.ActiveViewControllers() ?? Array.Empty<UIViewController>();
			var poppedViews = views
				.Where(view => _viewControllerMap.TryGetValue(view, out var vc) && !activeVCs.Contains(vc))
				.ToList();

			// A native pop cannot remove the entire stack.
			if (poppedViews.Count > 0 && poppedViews.Count < NavigationStack.Count)
			{
				// Each batch is in bottom-to-top stack order, and a later batch contains
				// pages below the earlier batch. Prepend later discoveries so reversing the
				// full collection preserves chronological order across batches while
				// retaining top-to-bottom order within each batch.
				_unsyncedNativePops.InsertRange(0, poppedViews);
				NavigationStack = NavigationStack.Except(poppedViews).ToList();
			}
		}

		void CompletePendingNavigation()
		{
			if (_pendingNavigationStack is not { } pendingStack)
				return;

			_pendingNavigationStack = null;
			_pendingNavigationRequestedStack = null;

			// Re-pushing a popped page must create a fresh VC and refresh its loaded state.
			if (pendingStack.Count < NavigationStack.Count)
			{
				var newSet = new HashSet<IView>(pendingStack);
				foreach (var view in NavigationStack)
				{
					if (!newSet.Contains(view) && _viewControllerMap.Remove(view, out var vc))
					{
						(vc as IDisposable)?.Dispose();
					}
				}
			}

			NavigationStack = pendingStack;
			NavigationView.NavigationFinished(pendingStack);
		}

		bool SyncMiddleOfStack(IReadOnlyList<IView> newStack)
		{
			if (_navManager is null)
			{
				return false;
			}

			var currentVCs = _navManager.ActiveViewControllers();

			// Build the expected VC array from the new stack
			var expectedVCs = new UIViewController[newStack.Count];

			for (int index = 0; index < newStack.Count; index++)
			{
				expectedVCs[index] = GetOrCreateViewController(newStack[index]);
			}

			// If VCs differ, set them directly
			if (!currentVCs.SequenceEqual(expectedVCs))
			{
				_navManager.NavigationController.SetViewControllers(expectedVCs, false);
				_navManager.ClearPendingViewControllers();
				if (expectedVCs.Length > 0)
				{
					_navManager.UpdateTopVCCache(expectedVCs[expectedVCs.Length - 1]);
				}
				return true;
			}

			return false;
		}

		UIViewController GetOrCreateViewController(IView view)
		{
			if (_viewControllerMap.TryGetValue(view, out var existing))
			{
				return existing;
			}

			if (MauiContext is null)
			{
				throw new InvalidOperationException("MauiContext must be set before creating view controllers.");
			}

			UIViewController vc;

			if (ControlsConfiguration?.CreateViewControllerForPage is { } factory)
			{
				// Controls layer provides a ParentingViewController wrapper
				vc = factory(view, MauiContext);
			}
			else
			{
				// Core-only fallback
				var platformHandler = view.ToHandler(MauiContext);
				vc = platformHandler.ViewController
					?? new ContainerViewController(view, platformHandler);
			}

			_viewControllerMap[view] = vc;
			return vc;
		}

		public static void RequestNavigation(INavigationViewHandler arg1, IStackNavigation arg2, object? arg3)
		{
			if (arg1 is NavigationViewHandler platformHandler && arg3 is NavigationRequest ea)
			{
				platformHandler.RequestNavigation(ea);
			}
		}

		/// <summary>
		/// Simple container VC for views that don't have their own VC.
		/// </summary>
		internal sealed class ContainerViewController : UIViewController
		{
			WeakReference<IView>? _viewRef;
			WeakReference<IPlatformViewHandler>? _handlerRef;

			public ContainerViewController(IView view, IPlatformViewHandler handler)
			{
				_viewRef = new WeakReference<IView>(view);
				_handlerRef = new WeakReference<IPlatformViewHandler>(handler);
			}

			public override void LoadView()
			{
				if (_handlerRef?.TryGetTarget(out var handler) == true)
				{
					View = handler.ToPlatform();
				}
				else
				{
					View = new UIView();
				}
			}

			public override void ViewDidLayoutSubviews()
			{
				base.ViewDidLayoutSubviews();

				if (View is not null && _viewRef?.TryGetTarget(out var view) == true)
				{
					view.Arrange(View.Bounds.ToRectangle());
				}
			}
		}

		/// <summary>
		/// INavigationManagerDelegate implementation for NavigationPage.
		/// </summary>
		sealed class NavigationViewDelegate : INavigationManagerDelegate
		{
			readonly WeakReference<NavigationViewHandler> _handlerRef;

			public NavigationViewDelegate(NavigationViewHandler handler)
			{
				_handlerRef = new WeakReference<NavigationViewHandler>(handler);
			}

			public (bool isHidden, bool animate) GetNavigationBarVisibility(UIViewController viewController)
			{
				if (!_handlerRef.TryGetTarget(out var handler))
				{
					return (false, false);
				}

				// Find the IView for this VC
				foreach (var kvp in handler._viewControllerMap)
				{
					if (kvp.Value == viewController)
					{
						bool hasNavBar = true;

						if (kvp.Key is IToolbarElement toolbarElement)
						{
							// NavigationPage uses Toolbar.IsVisible to control nav bar visibility
							hasNavBar = toolbarElement.Toolbar?.IsVisible ?? true;
						}

						return (!hasNavBar, true);
					}
				}

				return (false, true);
			}

			public bool ShouldBeginInteractivePop() => ShouldPop();

			public IView? NavigationView => _handlerRef.TryGetTarget(out var handler) ? ((IElementHandler)handler).VirtualView as IView : null;

			public IView? GetViewForViewController(UIViewController viewController)
			{
				if (!_handlerRef.TryGetTarget(out var handler))
				{
					return null;
				}

				foreach (var kvp in handler._viewControllerMap)
				{
					if (kvp.Value == viewController)
					{
						return kvp.Key;
					}
				}

				return null;
			}

			public bool ShouldPop()
			{
				if (!_handlerRef.TryGetTarget(out var handler) || ((IElementHandler)handler).VirtualView is null)
				{
					return false;
				}

				// Ask the Controls layer if the current page handles the back button press.
				// If it returns true (page handled it), prevent UIKit from popping.
				if (ControlsConfiguration?.OnBackButtonPressed is { } onBackPressed)
				{
					if (onBackPressed(handler.NavigationView))
					{
						return false;
					}
				}

				return true;
			}

			public void OnNavigationComplete(UINavigationController navigationController, UIViewController? viewController)
			{
				if (!_handlerRef.TryGetTarget(out var handler) ||
					((IElementHandler)handler).VirtualView is not IStackNavigationView navigationView)
				{
					return;
				}

				if (handler._pendingNavigationStack is { } pendingStack &&
					navigationController.GetTransitionCoordinator() is { IsAnimated: true, IsInteractive: false } &&
					navigationController.TopViewController == viewController &&
					handler._viewControllerMap.TryGetValue(pendingStack[pendingStack.Count - 1], out var destination) &&
					destination == viewController)
				{
					// Leave DidShow before managed completion can trigger another UIKit stack edit.
					DispatchQueue.MainQueue.DispatchAsync(() =>
					{
						if (handler._pendingNavigationStack == pendingStack &&
							handler.NavigationController == navigationController &&
							((IElementHandler)handler).VirtualView == navigationView)
						{
							CompleteNavigation(handler, navigationView, navigationController, destination);
						}
					});
					return;
				}

				CompleteNavigation(handler, navigationView, navigationController, viewController);
			}

			static void CompleteNavigation(NavigationViewHandler handler, IStackNavigationView navigationView,
				UINavigationController navigationController, UIViewController viewController)
			{
				IView[]? completedNativePops;
				IView? completedDestination = null;
				IReadOnlyList<IView>? requestedStack = null;
				bool hasRestoredViews;
				if (handler._navigationAfterNativePop is { } deferredRequest)
				{
					if (navigationController.TopViewController == viewController)
						ReplayDeferredNavigation(handler, navigationController, navigationView, deferredRequest);
					return;
				}

				if (handler._pendingNavigationStack is not null)
				{
					// The callback can belong to a native pop that was still animating when MAUI
					// requested this navigation. Wait for the requested page.
					if (handler._viewControllerMap.TryGetValue(handler._pendingNavigationStack[handler._pendingNavigationStack.Count - 1], out var requestedVC) &&
						requestedVC != viewController &&
						(!handler._requestedViewControllerEnteredStack || navigationController.ViewControllers?.Contains(requestedVC) == true))
					{
						return;
					}

					// A MAUI-initiated push or pop has completed (DidShowViewController fired).
					// Consume the pending stack and call NavigationFinished synchronously here
					// on the main thread. This avoids the ContinueWith double-fire issue where
					// the pop's ContinueWith fires after the second push has begun, incorrectly
					// completing the push TCS with the wrong (pop) stack.
					IReadOnlyList<IView> pendingStack = handler._pendingNavigationStack;
					requestedStack = handler._pendingNavigationRequestedStack;
					handler._pendingNavigationStack = null;
					handler._pendingNavigationRequestedStack = null;
					bool reconcileInterruptedNavigation = requestedVC != viewController &&
						ControlsConfiguration?.HasQueuedNavigation?.Invoke(navigationView) == true;

					// UIKit can also run a pop that was queued before this request, after RequestNavigation checked.
					if (requestedVC == viewController)
					{
						handler.SetAsideNativePops(pendingStack.Intersect(handler.NavigationStack));
						pendingStack = pendingStack.Except(handler._unsyncedNativePops).ToList();
					}

					// If this is a pop, remove the popped pages from the VC map so that
					// re-pushing the same page instance creates a fresh VC via CreateForPage.
					// This ensures page.ToPlatform() is called again, which refreshes MAUI's
					// platform-loaded state so OnLoadedAsync can complete.
					if (pendingStack.Count < handler.NavigationStack.Count)
					{
						var newSet = new HashSet<IView>(pendingStack);
						foreach (var view in handler.NavigationStack)
						{
							if (!newSet.Contains(view))
							{
								if (handler._viewControllerMap.TryGetValue(view, out var vc))
								{
									(vc as IDisposable)?.Dispose();
								}

								handler._viewControllerMap.Remove(view);
							}
						}
					}

					if (reconcileInterruptedNavigation)
					{
						// A second stack sync after NavigationFinished could overwrite a queued
						// request. Retire the interrupted page before releasing that request.
						handler.NavigationStack = pendingStack;
						handler.SetAsideNativePops(pendingStack);
						pendingStack = handler.NavigationStack;
					}

					completedNativePops = RetireUnsyncedNativePops(handler, navigationController, out hasRestoredViews);
					if (hasRestoredViews && (requestedVC == viewController || reconcileInterruptedNavigation) &&
						navigationController.ViewControllers is { } restoredControllers)
					{
						pendingStack = GetStackFromControllers(handler, restoredControllers);
						hasRestoredViews = false;
					}

					handler.NavigationStack = pendingStack;
					if (completedNativePops is not null)
					{
						completedDestination = GetViewFromController(handler, viewController);
						ControlsConfiguration?.OnNativePopsReconciled?.Invoke(navigationView, completedNativePops, pendingStack[0], false);
					}
					if (((IElementHandler)handler).VirtualView != navigationView)
						return;
					navigationView.NavigationFinished(pendingStack);
				}
				else
				{
					completedNativePops = RetireUnsyncedNativePops(handler, navigationController, out hasRestoredViews);
					if (completedNativePops is not null)
						completedDestination = GetViewFromController(handler, viewController);
				}

				if (((IElementHandler)handler).VirtualView != navigationView)
				{
					return;
				}

				// Finishing an interrupted push can synchronously request a pop of that same page.
				// This callback already confirmed the native pop; there will not be another DidShow.
				if (handler._navigationAfterNativePop is { } reentrantRequest &&
					navigationController.TopViewController == viewController)
				{
					ReplayDeferredNavigation(handler, navigationController, navigationView, reentrantRequest);
				}

				IReadOnlyList<IView>? newlyCompletedNativePops = null;
				IView? newlyCompletedDestination = null;
				if (handler._pendingNavigationStack is null && handler._navigationAfterNativePop is null &&
					((IElementHandler)handler).VirtualView == navigationView &&
					(hasRestoredViews || (navigationController.ViewControllers?.Length ?? 0) < handler.NavigationStack.Count))
				{
					// No pending MAUI navigation — UIKit stack shrank due to a native pop
					// (back button, swipe gesture, long-press history menu). The pop can also have
					// interrupted the MAUI navigation that was completed above.
					newlyCompletedNativePops = SyncNativeStackToMaui(handler, navigationView, out newlyCompletedDestination);
				}

				// Report earlier pops first. Only the earlier batch was reconciled against the managed request.
				NotifyNativePops(handler, navigationView, completedNativePops, requestedStack, completedDestination);
				NotifyNativePops(handler, navigationView, newlyCompletedNativePops, requestedStack: null, newlyCompletedDestination);
			}

			static void ReplayDeferredNavigation(NavigationViewHandler handler, UINavigationController navigationController,
				IStackNavigationView navigationView, NavigationRequest deferredRequest)
			{
				handler._navigationAfterNativePop = null;
				handler.SetAsideNativePops(handler.NavigationStack);
				var completedNativePops = RetireUnsyncedNativePops(handler, navigationController, out bool hasRestoredViews);
				if (hasRestoredViews && navigationController.ViewControllers is { } restoredControllers)
				{
					handler.NavigationStack = GetStackFromControllers(handler, restoredControllers);
				}

				var requestedStack = deferredRequest.NavigationStack;
				var remainingStack = requestedStack;
				IView? completedDestination = null;
				if (completedNativePops is not null)
				{
					if (navigationController.TopViewController is { } topController)
						completedDestination = GetViewFromController(handler, topController);

					var filteredStack = new List<IView>(requestedStack.Count);
					for (int index = 0; index < requestedStack.Count; index++)
					{
						var view = requestedStack[index];
						if (!completedNativePops.Contains(view))
							filteredStack.Add(view);
					}

					bool retainedNativeRoot = filteredStack.Count == 0;
					remainingStack = retainedNativeRoot ? handler.NavigationStack : filteredStack;
					if (ControlsConfiguration?.OnNativePopsReconciled is { } reconcileNativePops)
					{
						// A page already absent from the managed request was removed by
						// Controls. If it is back in Controls' stack, a newer request added it.
						List<IView>? nativeOnlyPops = null;
						foreach (var view in completedNativePops)
						{
							if (requestedStack.Contains(view))
								(nativeOnlyPops ??= new()).Add(view);
						}

						if (nativeOnlyPops is not null)
							reconcileNativePops(navigationView, nativeOnlyPops, handler.NavigationStack[0], retainedNativeRoot);
					}
				}

				if (((IElementHandler)handler).VirtualView != navigationView)
					return;

				handler.RequestNavigation(new NavigationRequest(remainingStack, deferredRequest.Animated));
				// A managed removal reports its own navigation events.
				NotifyNativePops(handler, navigationView, completedNativePops, requestedStack, completedDestination);
			}

			static void NotifyNativePops(NavigationViewHandler handler, IStackNavigationView navigationView, IReadOnlyList<IView>? completedNativePops, IReadOnlyList<IView>? requestedStack, IView? completedDestination)
			{
				if (completedNativePops is not null && ControlsConfiguration?.OnNativePopCompleted is { } onPopCompleted)
				{
					for (int index = completedNativePops.Count - 1; index >= 0 && ((IElementHandler)handler).VirtualView == navigationView; index--)
					{
						var view = completedNativePops[index];
						if (requestedStack is null || requestedStack.Contains(view))
							onPopCompleted(navigationView, view, completedDestination);
					}
				}
			}

			static IView[]? RetireUnsyncedNativePops(NavigationViewHandler handler, UINavigationController navigationController, out bool hasRestoredViews)
			{
				hasRestoredViews = false;
				if (handler._unsyncedNativePops.Count == 0)
				{
					return null;
				}

				// A cancelled back swipe restores its controller. Keep it and retire only
				// completed pops before NavigationFinished can start another request.
				var activeControllers = navigationController.ViewControllers ?? Array.Empty<UIViewController>();
				hasRestoredViews = handler._unsyncedNativePops.RemoveAll(view =>
					handler._viewControllerMap.TryGetValue(view, out var vc) && activeControllers.Contains(vc)) > 0;
				if (handler._unsyncedNativePops.Count == 0)
				{
					return null;
				}

				var poppedViews = handler._unsyncedNativePops.ToArray();
				handler._unsyncedNativePops.Clear();

				for (int index = poppedViews.Length - 1; index >= 0; index--)
				{
					if (handler._viewControllerMap.Remove(poppedViews[index], out var vc))
					{
						(vc as IDisposable)?.Dispose();
					}
				}

				return poppedViews;
			}

			public void OnWillShowViewController(UINavigationController navigationController, UIViewController viewController, bool animated)
			{
				// No early toolbar setup needed for NavigationPage
				// (NavigationRenderer uses ParentingViewController for this, but we handle it through mappers)
				if (_handlerRef.TryGetTarget(out var handler) &&
					handler._pendingNavigationStack is { } pendingStack &&
					handler._viewControllerMap.TryGetValue(pendingStack[pendingStack.Count - 1], out var requestedVC) &&
					requestedVC == viewController)
				{
					handler._requestedViewControllerEnteredStack = true;
				}
			}

			public void OnInteractivePopCompleted()
			{
				// No-op: DidShowViewController (OnNavigationComplete) handles the sync
				// after the animation completes. Calling SyncNativeStackToMaui here would
				// dispose the popped VC while UIKit is still animating it, freezing the app.
			}

			public void OnNavigationControllerDidAppear()
			{
				if (!_handlerRef.TryGetTarget(out var handler) || ((IElementHandler)handler).VirtualView is null)
				{
					return;
				}

				ControlsConfiguration?.OnControllerAppeared?.Invoke(handler.NavigationView);
			}

			public void OnNavigationControllerDidDisappear()
			{
				if (!_handlerRef.TryGetTarget(out var handler) || ((IElementHandler)handler).VirtualView is null)
				{
					return;
				}

				ControlsConfiguration?.OnControllerDisappeared?.Invoke(handler.NavigationView);
			}

			public void OnViewDidLayoutSubviews(CoreGraphics.CGRect bounds)
			{
				if (!_handlerRef.TryGetTarget(out var handler) || ((IElementHandler)handler).VirtualView is null)
				{
					return;
				}

				// Propagate UIKit layout to the MAUI NavigationPage element.
				// This mirrors NavigationRenderer.ViewDidLayoutSubviews → Element.Arrange().
				// Without this, NavigationPage.Frame remains {-1,-1} under the handler because
				// no one calls Arrange on it when UIKit lays out the nav controller's view.
				handler.VirtualView?.Arrange(bounds.ToRectangle());
			}

			/// <summary>
			/// Rebuilds the MAUI NavigationStack from the UIKit VC stack and returns the popped pages in stack order.
			/// Used after native back button pops and interactive pop gestures.
			/// </summary>
			static List<IView>? SyncNativeStackToMaui(NavigationViewHandler handler, IStackNavigationView navigationView, out IView? completedDestination)
			{
				completedDestination = null;
				var navController = handler._navManager?.NavigationController;
				if (navController?.ViewControllers is UIViewController[] vcs)
				{
					// Identify pages that were popped (in old stack but not in new UIKit stack)
					var oldStack = handler.NavigationStack;

					var newStack = GetStackFromControllers(handler, vcs);

					// Find and clean up pages that were popped
					var poppedPages = new List<IView>();
					var newSet = new HashSet<IView>(newStack);

					foreach (var view in oldStack)
					{
						if (!newSet.Contains(view))
						{
							poppedPages.Add(view);
							if (handler._viewControllerMap.TryGetValue(view, out var vc))
							{
								(vc as IDisposable)?.Dispose();
							}
							handler._viewControllerMap.Remove(view);
						}
					}

					handler.NavigationStack = newStack;
					if (newStack.Count > 0)
						completedDestination = newStack[^1];
					navigationView.NavigationFinished(newStack);
					return poppedPages;
				}

				return null;
			}

			static List<IView> GetStackFromControllers(NavigationViewHandler handler, UIViewController[] controllers)
			{
				var stack = new List<IView>(controllers.Length);
				foreach (var controller in controllers)
				{
					if (GetViewFromController(handler, controller) is { } view)
						stack.Add(view);
				}

				return stack;
			}

			static IView? GetViewFromController(NavigationViewHandler handler, UIViewController controller)
			{
				foreach (var kvp in handler._viewControllerMap)
				{
					if (kvp.Value == controller)
						return kvp.Key;
				}

				return null;
			}
		}
	}

	/// <summary>
	/// Configuration record for Controls-layer integration with NavigationViewHandler.
	/// All callbacks and customization points that the Controls layer needs to wire are
	/// consolidated here. Set via <see cref="NavigationViewHandler.ControlsConfiguration"/>
	/// in <c>NavigationPage.RemapForControls()</c>.
	/// </summary>
	internal sealed class NavigationViewHandlerControlsConfiguration
	{
		/// <summary>
		/// The UINavigationBar subclass to use when creating the UINavigationController.
		/// Controls layer sets this to MauiNavigationBar for Mac Catalyst title bar support.
		/// </summary>
		public required Type NavigationBarType { get; init; }

		/// <summary>
		/// Factory to create a wrapper VC for each page (NavigationHandlerParentingViewController).
		/// Manages toolbar items, nav bar visibility, back button, title, etc.
		/// </summary>
		public required Func<IView, IMauiContext, UIViewController> CreateViewControllerForPage { get; init; }

		/// <summary>
		/// Callback invoked after a UIKit-initiated pop (back button, swipe, long-press history menu)
		/// has completed. The last argument is the page shown by the completed transition, not a
		/// page selected by a newer navigation request.
		/// </summary>
		public required Action<IStackNavigationView, IView, IView?> OnNativePopCompleted { get; init; }

		/// <summary>
		/// Reconciles completed native removals before managed navigation advances its queue.
		/// The final argument indicates whether the deferred request kept the native root to avoid an empty stack.
		/// </summary>
		public Action<IStackNavigationView, IReadOnlyList<IView>, IView, bool>? OnNativePopsReconciled { get; init; }

		/// <summary>
		/// Indicates whether Controls has a speculative stack for requests waiting behind the active request.
		/// </summary>
		public Func<IStackNavigationView, bool>? HasQueuedNavigation { get; init; }

		/// <summary>
		/// Callback invoked when the UINavigationController's ViewDidAppear fires.
		/// Re-evaluates Loaded state (H1 fix) and fires SendAppearing for tab switch scenarios (H3 fix).
		/// </summary>
		public required Action<IStackNavigationView> OnControllerAppeared { get; init; }

		/// <summary>
		/// Callback invoked when the UINavigationController's ViewDidDisappear fires.
		/// Fires SendDisappearing for tab switch scenarios (H3 fix).
		/// </summary>
		public required Action<IStackNavigationView> OnControllerDisappeared { get; init; }

		/// <summary>
		/// Callback invoked on the top VC after a mid-stack insert/remove changes the
		/// underlying stack without a push/pop animation. The visible page may need to
		/// update its left bar button item (e.g., flyout icon → back button).
		/// </summary>
		public Action<UIViewController>? OnMidStackChanged { get; init; }

		/// <summary>
		/// Callback invoked when the native back button is tapped or an interactive pop begins.
		/// Returns true if the page handled the back press (prevents UIKit pop).
		/// Wired to NavigationPage.CurrentPage.SendBackButtonPressed().
		/// </summary>
		public Func<IStackNavigationView, bool>? OnBackButtonPressed { get; init; }
	}
}
