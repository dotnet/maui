#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Platform
{
    /// <summary>
    /// Manages a UINavigationController for NavigationPage's handler architecture on iOS.
    /// Owns a UINavigationController and provides push/pop/insert/remove operations,
    /// completion tracking, and interactive pop gesture handling.
    ///
    /// Used by NavigationPage and Shell handlers.
    /// </summary>
    /// <remarks>
    /// Consumer-specific behavior is injected via <see cref="INavigationManagerDelegate"/>,
    /// making this class reusable.
    /// </remarks>
    internal class NavigationControllerManager : IDisposable
    {
        readonly INavigationManagerDelegate _delegate;
        readonly UINavigationController _navigationController;
        readonly Dictionary<UIViewController, TaskCompletionSource<bool>> _completionTasks = new();

        TaskCompletionSource<bool>? _popCompletionTask;
        UIViewController[]? _pendingViewControllers;
        bool _firstLayoutCompleted;
        bool _interactivePopGesturePending;
        bool _disposed;
        UIGestureRecognizerDelegate? _gestureDelegate;
        readonly NavigationTransitionDriver _transitionDriver;

        /// <summary>
        /// The managed UINavigationController.
        /// </summary>
        public UINavigationController NavigationController => _navigationController;

        /// <summary>
        /// Creates a new NavigationControllerManager with the specified navbar class.
        /// </summary>
        /// <param name="navBarType">The UINavigationBar subclass to use (e.g., MauiNavigationBar).</param>
        /// <param name="managerDelegate">Consumer-specific behavior delegate.</param>
        public NavigationControllerManager(Type navBarType, INavigationManagerDelegate managerDelegate)
        {
            _delegate = managerDelegate ?? throw new ArgumentNullException(nameof(managerDelegate));
            _navigationController = new MauiNavigationController(navBarType, this);
            _transitionDriver = new NavigationTransitionDriver(_navigationController);
            _navigationController.Delegate = new NavDelegate(this);
        }

        /// <summary>
        /// Sets up the interactive pop gesture recognizers with the managed back-button policy.
        /// Call after the navigation controller's view is loaded.
        /// </summary>
        public void SetupInteractivePopGesture()
        {
            _gestureDelegate = new GestureDelegate(_navigationController, this);
            if (_navigationController.InteractivePopGestureRecognizer is not null)
            {
                _navigationController.InteractivePopGestureRecognizer.Delegate = _gestureDelegate;
            }

            if ((OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26)) &&
                _navigationController.InteractiveContentPopGestureRecognizer is { } contentPopGesture)
            {
                contentPopGesture.Delegate = _gestureDelegate;
            }

            _transitionDriver.AttachInteractivePop();
        }

        #region Push / Pop

        /// <summary>
        /// Pushes a view controller onto the navigation stack.
        /// Returns a TaskCompletionSource that completes when the push animation finishes.
        /// </summary>
        public TaskCompletionSource<bool> PushViewController(UIViewController viewController, bool animated)
        {
            // Matches NavigationRenderer.OnPushRequested behavior:
            // If any text entry controls have focus, we need to end their editing session
            // so that they are not the first responder; if we don't some things (like the activity indicator
            // on pull-to-refresh) will not work correctly.
            _navigationController.View?.Window?.EndEditing(true);

            var completionSource = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pendingViewControllers = null;
            _completionTasks[viewController] = completionSource;

            if (!animated)
            {
                var top = _navigationController.TopViewController;
                NavigationTransitionDriver.OnUnanimatedNavigation(
                    _delegate.NavigationView,
                    UINavigationControllerOperation.Push,
                    top is null ? null : _delegate.GetViewForViewController(top),
                    _delegate.GetViewForViewController(viewController));
            }

            (_navigationController as MauiNavigationController)?.UpdateCurrentTopVC(viewController);
            _navigationController.PushViewController(viewController, animated);
            return completionSource;
        }

        /// <summary>
        /// Pops the top view controller from the navigation stack.
        /// Returns a Task that completes when the pop animation finishes.
        /// </summary>
        public Task<bool> PopViewController(bool animated)
        {
            _pendingViewControllers = null;
            _popCompletionTask = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            if (!animated && _navigationController.ViewControllers is { Length: > 1 } stack)
            {
                NavigationTransitionDriver.OnUnanimatedNavigation(
                    _delegate.NavigationView,
                    UINavigationControllerOperation.Pop,
                    _delegate.GetViewForViewController(stack[stack.Length - 1]),
                    _delegate.GetViewForViewController(stack[stack.Length - 2]));
            }

            _navigationController.PopViewController(animated);
            return _popCompletionTask.Task;
        }

        /// <summary>
        /// Pops all view controllers except the root.
        /// Returns a Task that completes when the animation finishes.
        /// </summary>
        public Task<bool> PopToRootViewController(UIViewController rootViewController, bool animated)
        {
            _pendingViewControllers = null;
            var completionSource = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _completionTasks[rootViewController] = completionSource;
            _navigationController.PopToRootViewController(animated);

            // If not animated, DidShowViewController won't fire — complete immediately.
            if (!animated)
            {
                completionSource.TrySetResult(true);
                _completionTasks.Remove(rootViewController);
            }

            return completionSource.Task;
        }

        /// <summary>
        /// Inserts a view controller at the specified index in the navigation stack.
        /// </summary>
        public void InsertViewController(int index, UIViewController viewController)
        {
            var vcs = new List<UIViewController>(_pendingViewControllers ?? _navigationController.ViewControllers ?? Array.Empty<UIViewController>());
            vcs.Insert(index, viewController);
            _pendingViewControllers = vcs.ToArray();
            _navigationController.ViewControllers = _pendingViewControllers;
        }

        /// <summary>
        /// Removes a view controller from the navigation stack.
        /// </summary>
        public void RemoveViewController(UIViewController viewController)
        {
            var vcs = new List<UIViewController>(_pendingViewControllers ?? _navigationController.ViewControllers ?? Array.Empty<UIViewController>());
            if (vcs.Remove(viewController))
            {
                _pendingViewControllers = vcs.ToArray();
                _navigationController.ViewControllers = _pendingViewControllers;
            }
        }

        /// <summary>
        /// Returns the current VC stack, accounting for pending changes.
        /// </summary>
        public UIViewController[] ActiveViewControllers() =>
            _pendingViewControllers ?? _navigationController.ViewControllers ?? Array.Empty<UIViewController>();

        /// <summary>
        /// Clears the pending view controller state (e.g., on navigation events).
        /// </summary>
        public void ClearPendingViewControllers() => _pendingViewControllers = null;

        /// <summary>
        /// Updates the cached top VC for status bar delegation after SetViewControllers.
        /// </summary>
        public void UpdateTopVCCache(UIViewController vc)
        {
            (_navigationController as MauiNavigationController)?.UpdateCurrentTopVC(vc);
        }

        /// <summary>
        /// Completes a push completion task for a view controller that was
        /// not in the visible tab (no DidShowViewController callback).
        /// </summary>
        public void CompletePushImmediately(UIViewController viewController)
        {
            if (_completionTasks.TryGetValue(viewController, out var source))
            {
                source.TrySetResult(true);
                _completionTasks.Remove(viewController);
            }
        }

        /// <summary>
        /// Completes a pending pop task immediately.
        /// </summary>
        public void CompletePopImmediately()
        {
            _popCompletionTask?.TrySetResult(true);
            _popCompletionTask = null;
        }

        /// <summary>
        /// Resolves all pending push/pop completion tasks immediately, e.g. when the
        /// navigation controller's view disappears (tab switch) without a final
        /// DidShowViewController callback, which would otherwise leave callers awaiting forever.
        /// </summary>
        public void CompletePendingImmediately(bool result)
        {
            foreach (var kvp in _completionTasks)
            {
                kvp.Value.TrySetResult(result);
            }

            _completionTasks.Clear();

            _popCompletionTask?.TrySetResult(result);
            _popCompletionTask = null;
        }

        #endregion

        #region ShouldPopItem

        /// <summary>
        /// Called by <see cref="MauiNavigationController"/> when the navigation bar back button is tapped.
        /// </summary>
        internal bool HandleShouldPopItem()
        {
            // The back callback was already evaluated when admitting the gesture.
            return _interactivePopGesturePending || _delegate.ShouldPop();
        }

        #endregion

        #region MauiNavigationController

        /// <summary>
        /// UINavigationController subclass that intercepts the native back button via
        /// the <c>navigationBar:shouldPopItem:</c> Objective-C selector.
        /// UIKit calls this selector on the navigation controller (which is the
        /// default delegate of its own navigation bar). A plain UINavigationController
        /// always returns true; this subclass delegates to <see cref="NavigationControllerManager"/>.
        /// </summary>
        sealed class MauiNavigationController : UINavigationController
        {
            readonly WeakReference<NavigationControllerManager> _managerRef;
            WeakReference<UIViewController>? _currentTopVC;

            public MauiNavigationController(Type navigationBarType, NavigationControllerManager manager)
                : base(navigationBarType, null!)
            {
                _managerRef = new WeakReference<NavigationControllerManager>(manager);
            }

            internal void UpdateCurrentTopVC(UIViewController vc)
            {
                _currentTopVC = new WeakReference<UIViewController>(vc);
            }

            // UINavigationController's default does NOT delegate status bar queries to topViewController.
            // We must override to route through the ParentingVC which reads from the child page's VC.
            public override UIViewController ChildViewControllerForStatusBarHidden()
            {
                if (_currentTopVC?.TryGetTarget(out var vc) == true)
                {
                    return vc;
                }
                return base.ChildViewControllerForStatusBarHidden()!;
            }

#if !MACCATALYST
            public override UIViewController ChildViewControllerForStatusBarStyle()
            {
                if (_currentTopVC?.TryGetTarget(out var vc) == true)
                {
                    return vc;
                }
                return base.ChildViewControllerForStatusBarStyle()!;
            }
#endif

            [Export("navigationBar:shouldPopItem:")]
            bool ShouldPopItem(UINavigationBar navigationBar, UINavigationItem item)
            {
                if (_managerRef.TryGetTarget(out var manager))
                {
                    return manager.HandleShouldPopItem();
                }

                return true;
            }

            public override void ViewDidAppear(bool animated)
            {
                base.ViewDidAppear(animated);

                // Re-trigger KVO observers on the PlatformView's layer to fire loaded detection.
                // MAUI's loaded detection for non-IUIViewLifeCycleEvents views uses KVO on the
                // layer's bounds/frame. When a parent container (UITabBarController, FlyoutPage)
                // adds this VC, the View may receive its UIWindow assignment without a bounds/frame
                // change, leaving the OnLoaded watcher stuck. At ViewDidAppear, the View IS in
                // the UIWindow, so manually firing KVO makes the watcher re-check IsLoaded() → true.
                if (View?.Layer is CoreAnimation.CALayer layer && View.Window is not null)
                {
                    var key = new Foundation.NSString("bounds");
                    layer.WillChangeValue(key);
                    layer.DidChangeValue(key);
                }

                if (_managerRef.TryGetTarget(out var manager))
                {
                    if (manager._disposed)
                    {
                        return;
                    }

                    manager._delegate.OnNavigationControllerDidAppear();
                }
            }

            public override void ViewDidDisappear(bool animated)
            {
                base.ViewDidDisappear(animated);

                if (_managerRef.TryGetTarget(out var manager))
                {
                    if (manager._disposed)
                    {
                        return;
                    }

                    manager._interactivePopGesturePending = false;
                    manager._delegate.OnNavigationControllerDidDisappear();
                }
            }

            public override void ViewDidLayoutSubviews()
            {
                base.ViewDidLayoutSubviews();

                if (_managerRef.TryGetTarget(out var manager) && View is not null)
                {
                    if (manager._disposed)
                    {
                        return;
                    }

                    manager._delegate.OnViewDidLayoutSubviews(View.Bounds);
                }
            }
        }

        #endregion

        #region Dispose

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _interactivePopGesturePending = false;
            _transitionDriver.Detach();

            // Clear native delegates to prevent late callbacks (DidShowViewController,
            // WillShowViewController) from firing after the handler disconnects.
            // Without this, an in-flight UIKit transition can call back into the
            // disposed manager and dereference stale handler references.
            _navigationController.Delegate = null!;

            if (_navigationController.InteractivePopGestureRecognizer is not null)
            {
                _navigationController.InteractivePopGestureRecognizer.Delegate = null!;
            }

            if ((OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26)) &&
                _navigationController.InteractiveContentPopGestureRecognizer is { } contentPopGesture)
            {
                contentPopGesture.Delegate = null!;
            }
            _gestureDelegate = null;

            // Complete all pending tasks with false rather than cancelling — preserves the
            // soft-fail contract Shell relies on (async void callers can't catch TaskCanceledException).
            CompletePendingImmediately(false);

            _pendingViewControllers = null;
        }

        #endregion

        #region NavDelegate

        /// <summary>
        /// UINavigationController delegate that resolves push/pop completion tasks
        /// and manages nav bar visibility.
        /// </summary>
        sealed class NavDelegate : UINavigationControllerDelegate
        {
            readonly WeakReference<NavigationControllerManager> _managerRef;

            public NavDelegate(NavigationControllerManager manager)
            {
                _managerRef = new WeakReference<NavigationControllerManager>(manager);
            }

            public override void DidShowViewController(
                UINavigationController navigationController,
                [Transient] UIViewController viewController,
                bool animated)
            {
                if (!_managerRef.TryGetTarget(out var manager) || manager._disposed)
                {
                    return;
                }

                manager._interactivePopGesturePending = false;
                manager._transitionDriver.TransitionEnded();

                // UIKit can report a nil controller when the stack moved elsewhere during the
                // transition (for example, into a tab bar's More navigation controller).
                if (viewController is not null && manager._completionTasks.TryGetValue(viewController, out var source))
                {
                    source.TrySetResult(true);
                    manager._completionTasks.Remove(viewController);
                }
                else
                {
                    // No push task — this is a pop completion
                    manager._popCompletionTask?.TrySetResult(true);
                    manager._popCompletionTask = null;
                }

                // First layout guard
                if (!manager._firstLayoutCompleted)
                {
                    manager._firstLayoutCompleted = true;
                }

                // Update cached top VC for status bar delegation after pop.
                if (viewController is not null)
                    (navigationController as MauiNavigationController)?.UpdateCurrentTopVC(viewController);

                // Notify consumer
                manager._delegate.OnNavigationComplete(navigationController, viewController);
            }

            // The navigation's transition, from the page-transition properties and the provider chain.
            // Returning null keeps UIKit's own animation (and its own swipe-back).
            [Export("navigationController:animationControllerForOperation:fromViewController:toViewController:")]
            [Preserve(Conditional = true)]
            public new IUIViewControllerAnimatedTransitioning GetAnimationControllerForOperation(
                UINavigationController navigationController,
                UINavigationControllerOperation operation,
                UIViewController fromViewController,
                UIViewController toViewController)
            {
                if (!_managerRef.TryGetTarget(out var manager) || manager._disposed)
                {
                    return null!;
                }

                var managerDelegate = manager._delegate;
                return manager._transitionDriver.GetAnimationController(
                    managerDelegate.NavigationView,
                    operation,
                    managerDelegate.GetViewForViewController(fromViewController),
                    managerDelegate.GetViewForViewController(toViewController))!;
            }

            [Export("navigationController:interactionControllerForAnimationController:")]
            [Preserve(Conditional = true)]
            public new IUIViewControllerInteractiveTransitioning GetInteractionControllerForAnimationController(
                UINavigationController navigationController,
                IUIViewControllerAnimatedTransitioning animationController)
            {
                if (!_managerRef.TryGetTarget(out var manager) || manager._disposed)
                {
                    return null!;
                }

                return manager._transitionDriver.GetInteractionController()!;
            }

            public override void WillShowViewController(
                UINavigationController navigationController,
                [Transient] UIViewController viewController,
                bool animated)
            {
                if (!_managerRef.TryGetTarget(out var manager) || manager._disposed)
                {
                    return;
                }

                // Nav bar visibility is NOT set here — it is handled by the
                // ParentingViewController's ViewWillAppear (which also fires before
                // the transition animation begins). This matches the renderer's
                // behavior and avoids incorrect defaults when the page's Toolbar
                // is null (e.g. FlyoutPage with HasNavigationBar=false).

                // Handle interactive pop gesture
                var coordinator = viewController.GetTransitionCoordinator();
                if (coordinator is not null && coordinator.IsInteractive)
                {
                    coordinator.NotifyWhenInteractionChanges(manager.OnInteractionChanged);
                }

                // Notify consumer for early toolbar setup
                manager._delegate.OnWillShowViewController(navigationController, viewController, animated);
            }
        }

        #endregion

        #region Interactive Pop

        void OnInteractionChanged(IUIViewControllerTransitionCoordinatorContext context)
        {
            if (_disposed)
            {
                return;
            }

            if (context.IsCancelled)
            {
                _transitionDriver.TransitionEnded();
            }

            if (!context.IsCancelled)
            {
                _popCompletionTask = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _delegate.OnInteractivePopCompleted();
            }
        }

        #endregion

        #region GestureDelegate

        /// <summary>
        /// Gesture recognizer delegate for the interactive pop gesture.
        /// Controls whether the swipe-back gesture should begin.
        /// </summary>
        sealed class GestureDelegate : UIGestureRecognizerDelegate
        {
            readonly WeakReference<UINavigationController> _navigationControllerRef;
            readonly WeakReference<NavigationControllerManager> _managerRef;
            double _touchTimestamp = double.NaN;
            bool? _shouldBegin;

            public GestureDelegate(UINavigationController navController, NavigationControllerManager manager)
            {
                _navigationControllerRef = new WeakReference<UINavigationController>(navController);
                _managerRef = new WeakReference<NavigationControllerManager>(manager);
            }

            public override bool ShouldReceiveTouch(UIGestureRecognizer recognizer, UITouch touch)
            {
                if (_touchTimestamp != touch.Timestamp)
                {
                    _touchTimestamp = touch.Timestamp;
                    _shouldBegin = null;
                }

                return true;
            }

            public override bool ShouldBegin(UIGestureRecognizer recognizer)
            {
                if (!_navigationControllerRef.TryGetTarget(out var navController))
                {
                    return false;
                }

                // Only allow interactive pop if there's more than the root VC
                if ((navController.ViewControllers?.Length ?? 0) <= 1)
                {
                    return false;
                }

                if (!_managerRef.TryGetTarget(out var manager) || manager._disposed)
                {
                    return false;
                }

                // Both edge and content recognizers can ask about the same touch.
                _shouldBegin ??= manager._delegate.ShouldBeginInteractivePop();
                manager._interactivePopGesturePending = _shouldBegin.Value;
                return manager._interactivePopGesturePending;
            }
        }

        #endregion
    }
}
