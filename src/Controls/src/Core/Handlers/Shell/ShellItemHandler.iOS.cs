#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers
{
    /// <summary>
    /// Handles the iOS Shell item tab bar.
    /// </summary>
    public partial class ShellItemHandler : ElementHandler<ShellItem, UIView>, IAppearanceObserver, IDisconnectable, ITabBarManagerDelegate
    {
        readonly static UITableViewCell[] EmptyUITableViewCellArray = Array.Empty<UITableViewCell>();

        IShellContext? _shellContext;
        TabBarControllerManager? _tabManager;
        internal UITabBarController _tabBarController = null!;
        internal IShellTabBarAppearanceTracker? _appearanceTracker;
        bool _nativeSelectionInProgress;
        bool _hasUsedAdaptiveTabs;
        readonly Dictionary<UIViewController, IShellSectionRenderer> _sectionRenderers = new Dictionary<UIViewController, IShellSectionRenderer>();
        readonly Dictionary<UITableViewCell, UIColor?> _defaultMoreTextLabelTextColors = new();
        ShellSection? _currentSection;
        Page? _displayedPage;
        readonly ShellItemRenderer.TabSwitchBackgroundState _tabSwitchBackground = new();

        internal IShellSectionRenderer? CurrentRenderer { get; private set; }

        IShellItemController ShellItemController => (IShellItemController)VirtualView;

        #region Mapper & Constructor

        public static PropertyMapper<ShellItem, ShellItemHandler> Mapper =
            new PropertyMapper<ShellItem, ShellItemHandler>(ElementMapper)
            {
                [nameof(ShellItem.CurrentItem)] = MapCurrentItem,
                [nameof(Element.AutomationId)] = MapAutomationId,
                [Shell.TabBarIsVisibleProperty.PropertyName] = MapTabBarIsVisible,
                [Shell.TabBarDisplayModeProperty.PropertyName] = MapTabBarDisplayMode,
                [PlatformConfiguration.iOSSpecific.Page.PrefersHomeIndicatorAutoHiddenProperty.PropertyName] = MapPrefersHomeIndicatorAutoHidden,
                [PlatformConfiguration.iOSSpecific.Page.PrefersStatusBarHiddenProperty.PropertyName] = MapPrefersStatusBarHidden,
                [PlatformConfiguration.iOSSpecific.Page.PreferredStatusBarUpdateAnimationProperty.PropertyName] = MapPreferredStatusBarUpdateAnimation,
            };

        public static CommandMapper<ShellItem, ShellItemHandler> CommandMapper =
            new CommandMapper<ShellItem, ShellItemHandler>(ElementCommandMapper);

        public ShellItemHandler() : base(Mapper, CommandMapper)
        {
        }

        #endregion

        #region Handler Lifecycle

        protected override UIView CreatePlatformElement()
        {
            _tabManager = new TabBarControllerManager(managerDelegate: this);
            _tabBarController = _tabManager.TabBarController;
            return _tabManager.View;
        }

        protected override void ConnectHandler(UIView platformView)
        {
            base.ConnectHandler(platformView);

            _shellContext = VirtualView!.FindParentOfType<Shell>()?.Handler as IShellContext;

            _appearanceTracker = _shellContext?.CreateTabBarAppearanceTracker();

            if (_shellContext?.Shell is IShellController shellController)
            {
                shellController.AddAppearanceObserver(this, VirtualView);
            }

            ShellItemController.ItemsCollectionChanged += OnItemsCollectionChanged;

            // Wire event-based lifecycle callbacks from the manager.
            if (_tabManager is not null)
            {
                _tabManager.GetCurrentPageViewControllerFunc = ((ITabBarManagerDelegate)this).GetCurrentPageViewController;
                _tabManager.ViewDidAppear += OnTabManagerViewDidAppear;
                _tabManager.ViewDidDisappear += OnTabManagerViewDidDisappear;
            }

            // Force the view to load (usually already loaded via CreatePlatformElement) instead of
            // manually invoking the ViewDidLoad() override, which would re-run DisableiOS18ToolbarTabs().
            _ = _tabBarController.View;
            _tabBarController.ShouldSelectViewController = (tabController, viewController) =>
            {
                // Prevent UIKit from popping the active tab to root while its navigation transition is in progress.
                if ((OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26)) &&
                    ReferenceEquals(viewController, _tabBarController.SelectedViewController) &&
                    _tabBarController.SelectedViewController?.GetTransitionCoordinator() is not null)
                {
                    return false;
                }

                bool accept = true;
                var renderer = viewController is null ? null : RendererForViewController(viewController);
                if (renderer is not null)
                {
                    // iOS 26+ can still drag-select disabled tabs.
                    if (!renderer.ShellSection.IsEnabled && (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26)))
                    {
                        return false;
                    }

                    accept = ReferenceEquals(viewController, tabController.SelectedViewController) &&
                        VirtualView.CurrentItem == renderer.ShellSection
                        ? VirtualView.ProposeTabReselection(renderer.ShellSection, manageSinglePagePop: true)
                        : ((IShellItemController)VirtualView).ProposeSection(renderer.ShellSection, false);
                }

                // UIKit does not call setSelectedViewController: for individual More-list item picks,
                // so OnTabSelected never runs for the More button tap. Set the delegate here instead.
                if (_tabManager is not null && ReferenceEquals(viewController, _tabManager.MoreNavigationController))
                {
                    _moreNavigationDelegate ??= new MoreNavigationDelegate(this);
                    _tabManager.MoreNavigationController.Delegate = _moreNavigationDelegate;
                }

                return accept;
            };

            // ITabBarManagerDelegate.OnTabSelected handles native selection callbacks.

            CreateTabRenderers();
        }

        protected override void DisconnectHandler(UIView platformView)
        {
            ((IDisconnectable)this).Disconnect();

            // Must clear ShouldSelectViewController BEFORE disposing _tabManager:
            // Dispose() releases the UITabBarController, so accessing it afterward crashes
            // on UITabBarController.get_WeakDelegate() with a SIGSEGV.
            _tabBarController.ShouldSelectViewController = null;

            if (_tabManager is not null)
            {
                _tabManager.ViewDidAppear -= OnTabManagerViewDidAppear;
                _tabManager.ViewDidDisappear -= OnTabManagerViewDidDisappear;
                _tabManager.GetCurrentPageViewControllerFunc = null;
                _tabManager.Dispose();
                _tabManager = null;
            }

            foreach (var kvp in _sectionRenderers.ToList())
            {
                var renderer = kvp.Value;
                RemoveRenderer(renderer);
            }

            _sectionRenderers.Clear();
            _defaultMoreTextLabelTextColors.Clear();
            CurrentRenderer = null;
            _hasUsedAdaptiveTabs = false;
            _mapVisibilityAfterLayout = false;
            _currentSection = null;
            _displayedPage = null;
            _moreNavigationDelegate?.Detach();
            _moreNavigationDelegate = null;
            _appearanceTracker?.Dispose();
            _appearanceTracker = null;
            _shellContext = null;

            base.DisconnectHandler(platformView);
        }

        #endregion

        #region IDisconnectable

        void IDisconnectable.Disconnect()
        {
            // No-op if already disconnected, to avoid a throw from ShellItemController's typed VirtualView.
            if (((IElementHandler)this).VirtualView is null)
            {
                return;
            }

            // Also clear here, not just in DisconnectHandler, since this can run without it.
            _tabBarController.ShouldSelectViewController = null;

            foreach (var kvp in _sectionRenderers.ToList())
            {
                var renderer = kvp.Value as IDisconnectable;
                renderer?.Disconnect();
                kvp.Value.ShellSection.PropertyChanged -= OnShellSectionPropertyChanged;
            }

            if (_displayedPage is not null)
            {
                _displayedPage.PropertyChanged -= OnDisplayedPagePropertyChanged;
            }

            if (_currentSection is not null)
            {
                ((IShellSectionController)_currentSection).RemoveDisplayedPageObserver(this);
            }

            if (_shellContext?.Shell is IShellController shellController)
            {
                shellController.RemoveAppearanceObserver(this);
            }

            ShellItemController.ItemsCollectionChanged -= OnItemsCollectionChanged;
            _tabSwitchBackground.Reset();
        }

        #endregion

        #region IAppearanceObserver

        void IAppearanceObserver.OnAppearanceChanged(ShellAppearance appearance)
        {
            UpdateShellAppearance(appearance);
        }

        #endregion

        #region ITabBarManagerDelegate

        void ITabBarManagerDelegate.OnTabSelected(int index)
        {
            // VirtualView (typed) throws if accessed after disconnect; check the interface
            // member instead, which returns null. Guards against a selection callback that
            // was already queued on the run loop landing after DisconnectHandler runs.
            if (((IElementHandler)this).VirtualView is not ShellItem)
            {
                return;
            }

            _nativeSelectionInProgress = true;
            try
            {
                var selectedVC = _tabBarController.SelectedViewController;
                if (selectedVC is null)
                {
                    return;
                }

                var renderer = RendererForViewController(selectedVC);
                if (renderer is not null)
                {
                    VirtualView.SetValueFromRenderer(ShellItem.CurrentItemProperty, renderer.ShellSection);
                    CurrentRenderer = renderer;

                    // Keep _currentSection in sync so programmatic GoTo (e.g. GoToAsync("//home"))
                    // doesn't think the previous section is still current and skip the switch.
                    if (_currentSection != renderer.ShellSection)
                    {
                        ((IShellSectionController?)_currentSection)?.RemoveDisplayedPageObserver(this);
                        _currentSection = renderer.ShellSection;
                        ((IShellSectionController)_currentSection).AddDisplayedPageObserver(this, OnDisplayedPageChanged);
                    }
                }

                UpdateMoreCellsEnabled();
            }
            finally
            {
                _nativeSelectionInProgress = false;
            }
        }

        void ITabBarManagerDelegate.OnTabsReordered(UIViewController[] viewControllers)
        {
            // Shell disables tab reordering; re-apply the guard.
            if (_tabManager is not null)
            {
                _tabManager.CustomizableViewControllers = null;
            }
        }

        UIViewController ITabBarManagerDelegate.GetCurrentPageViewController()
        {
            // Return the top VC of the current section's nav stack for status-bar routing.
            var sectionVC = CurrentRenderer?.ViewController;
            if (sectionVC is UINavigationController navCtrl)
            {
                return navCtrl.TopViewController ?? navCtrl;
            }
            return sectionVC ?? _tabBarController.SelectedViewController ?? _tabBarController;
        }

        void ITabBarManagerDelegate.OnViewDidAppear()
        {
            _tabManager?.RaiseViewDidAppear();
        }

        void ITabBarManagerDelegate.OnViewDidDisappear()
        {
            _tabManager?.RaiseViewDidDisappear();
        }

        void ITabBarManagerDelegate.OnViewWillLayoutSubviews()
        {
            UpdateTabBarHidden();
            UpdateLargeTitles();
        }

        void ITabBarManagerDelegate.OnViewDidLayoutSubviews()
        {
            if (_tabManager is not { } manager || ((IElementHandler)this).VirtualView is not ShellItem item)
                return;

            manager.DisplayMode.RestoreAdaptiveSidebarAfterLayout(_tabBarController);
            ReconcileMoreNavigationStack();
            if (!ReferenceEquals(manager, _tabManager) || !ReferenceEquals(item, ((IElementHandler)this).VirtualView))
                return;

            _appearanceTracker?.UpdateLayout(_tabBarController);
            UpdateNavBarHidden();
            UpdateTabBarAutomationIds();
            UpdateMoreCellsEnabled();
            if (_mapVisibilityAfterLayout)
            {
                _mapVisibilityAfterLayout = false;
                UpdateValue(Shell.TabBarIsVisibleProperty.PropertyName);
            }
        }

        void ITabBarManagerDelegate.OnTraitCollectionDidChange(UITraitCollection previousTraitCollection)
        {
            OnTraitCollectionDidChange(previousTraitCollection);
        }

        #endregion

        #region Tab Renderers

        void UpdateTabBarFlowDirection()
        {
            if (_shellContext?.Shell is { } shell)
            {
                _tabBarController.TabBar.UpdateFlowDirection(shell);
            }
        }

        void CreateTabRenderers()
        {
            if (VirtualView.CurrentItem is null)
            {
                throw new InvalidOperationException($"Content not found for active {VirtualView}. Title: {VirtualView.Title}. Route: {VirtualView.Route}.");
            }

            if (_shellContext is null)
            {
                throw new InvalidOperationException($"{nameof(ShellItemHandler)} has no {nameof(IShellContext)}. The parent Shell's handler must be connected before creating tab renderers.");
            }

            var items = ShellItemController.GetItems();
            var count = items.Count;
            int maxTabs = 5;
            bool willUseMore = count > maxTabs;

            UIViewController[] viewControllers = new UIViewController[count];
            int i = 0;

            foreach (var shellSection in items)
            {
                var renderer = _shellContext.CreateShellSectionRenderer(shellSection);

                renderer.IsInMoreTab = willUseMore && i >= maxTabs - 1;
                renderer.ShellSection = shellSection;

                AddRenderer(renderer);
                viewControllers[i++] = renderer.ViewController;
            }

            _tabManager!.ViewControllers = viewControllers;

            // Reapply after attaching the shared tab bar; the earlier RTL update runs too soon.
            UpdateTabBarFlowDirection();

            // Apply enabled/badge state once the tab bar has appeared. Applying it earlier
            // doesn't reliably affect the native tab bar UI yet.
            // SetTabItemsEnabledState() is called from OnTabManagerViewDidAppear instead.

            UpdateTabBarHidden();

            GoTo(VirtualView.CurrentItem);
            UpdateTabBarAutomationIds();
            UpdateMoreCellsEnabled();
        }

        #endregion

        #region Tab Selection

        void SetSelectedViewController(UIViewController? value)
        {
            _tabBarController.SelectedViewController = value;

            var renderer = value is not null ? RendererForViewController(value) : null;
            if (renderer is not null)
            {
                VirtualView.SetValueFromRenderer(ShellItem.CurrentItemProperty, renderer.ShellSection);
                CurrentRenderer = renderer;
            }

            // Programmatic selection reports the overflow section's controller even though UIKit displays it in More.
            if (ReferenceEquals(value, _tabBarController.MoreNavigationController)
                || (value is not null && _tabBarController.ViewControllers is { Length: > 5 } controllers
                    && Array.IndexOf(controllers, value) >= 4))
            {
                _moreNavigationDelegate ??= new MoreNavigationDelegate(this);
                _tabBarController.MoreNavigationController.Delegate = _moreNavigationDelegate;
            }

            UpdateMoreCellsEnabled();
        }

        /// <summary>
        /// Handles the post-selection callback for visible tabs and the system "More" list.
        /// </summary>
        MoreNavigationDelegate? _moreNavigationDelegate;

        void OnTabManagerViewDidAppear(object? sender, EventArgs e)
        {
            // Apply enabled/badge state once the tab bar has appeared. Applying it earlier
            // doesn't reliably affect the native tab bar UI yet.
            SetTabItemsEnabledState();

            _displayedPage?.SendAppearing();
        }

        void OnTabManagerViewDidDisappear(object? sender, EventArgs e)
        {
            _displayedPage?.SendDisappearing();
        }

        /// <summary>
        /// Keeps <see cref="ShellItem.CurrentItem"/> in sync for MoreNavigationController selections.
        /// </summary>
        internal sealed class MoreNavigationDelegate : UINavigationControllerDelegate
        {
            readonly WeakReference<ShellItemHandler> _handlerRef;

            public MoreNavigationDelegate(ShellItemHandler handler)
            {
                _handlerRef = new WeakReference<ShellItemHandler>(handler);
            }

            Microsoft.Maui.Platform.NavigationTransitionDriver? _transitionDriver;
            WeakReference<UIViewController>? _morePopSource;
            WeakReference<UIViewController>? _lastShownMoreController;

            /// <summary>Whether the More controller's current push or pop runs a page transition (set while UIKit asks for
            /// the animator, so it is known as soon as PushViewController/PopViewController returns).</summary>
            internal bool RunsPageTransition { get; private set; }

            internal void ResetPageTransition() => RunsPageTransition = false;

            /// <summary>Stops following the More controller's swipe-back. Call when the delegate is dropped.</summary>
            internal void Detach()
            {
                _morePopSource = null;
                _lastShownMoreController = null;
                _transitionDriver?.Detach();
            }

            // The More controller pushes the overflow section's pages itself, so page transitions are resolved here.
            [Export("navigationController:animationControllerForOperation:fromViewController:toViewController:")]
            [Preserve(Conditional = true)]
            public new IUIViewControllerAnimatedTransitioning GetAnimationControllerForOperation(UINavigationController navigationController, UINavigationControllerOperation operation, UIViewController fromViewController, UIViewController toViewController)
            {
                if (!_handlerRef.TryGetTarget(out var handler) || ((IElementHandler)handler).VirtualView is not ShellItem)
                {
                    return null!;
                }

                _morePopSource = handler._hasUsedAdaptiveTabs && operation == UINavigationControllerOperation.Pop
                    ? new(fromViewController) : null;

                if (_transitionDriver is null)
                {
                    _transitionDriver = new Microsoft.Maui.Platform.NavigationTransitionDriver(navigationController);
                    _transitionDriver.AttachInteractivePop();
                }

                var section = handler.CurrentRenderer?.ShellSection;
                var animator = _transitionDriver.GetAnimationController(
                    section as IView,
                    operation,
                    PageForViewController(section, handler.CurrentRenderer, fromViewController),
                    PageForViewController(section, handler.CurrentRenderer, toViewController));
                RunsPageTransition = animator is not null;
                return animator!;
            }

            [Export("navigationController:interactionControllerForAnimationController:")]
            [Preserve(Conditional = true)]
            public new IUIViewControllerInteractiveTransitioning GetInteractionControllerForAnimationController(UINavigationController navigationController, IUIViewControllerAnimatedTransitioning animationController)
                => _transitionDriver?.GetInteractionController()!;

            static Page? PageForViewController(ShellSection? section, IShellSectionRenderer? renderer, UIViewController viewController)
            {
                if (section is null)
                {
                    return null;
                }

                // The section's own mapping knows its root view controller (which shows the current content page, and is
                // what the More controller has on its stack) and the trackers of pages already taken off the stack.
                var sectionHandler = renderer as ShellSectionHandler ?? (renderer as ShellSectionHandler.ShellSectionHandlerAdapter)?.Handler;
                if (sectionHandler is not null)
                {
                    return ((Microsoft.Maui.Platform.INavigationManagerDelegate)sectionHandler).GetViewForViewController(viewController) as Page;
                }

                foreach (var page in section.Stack)
                {
                    if (page?.Handler is IPlatformViewHandler { ViewController: var vc } && vc == viewController)
                    {
                        return page;
                    }
                }

                return null;
            }

            public override void DidShowViewController(UINavigationController navigationController, [Transient] UIViewController viewController, bool animated)
            {
                UIViewController? popSource = null;
                _morePopSource?.TryGetTarget(out popSource);
                _morePopSource = null;
                _transitionDriver?.TransitionEnded();

                if (!_handlerRef.TryGetTarget(out var handler) || !IsCurrentDelegate(handler))
                {
                    return;
                }

                // TryGetTarget succeeding only means the handler object hasn't been GC'd yet;
                // it doesn't mean it's still connected. The typed VirtualView throws once
                // DisconnectHandler has run, so check the interface accessor instead — this can
                // fire after disconnect if the Shell root is replaced while a More-item pick is
                // still in flight.
                if (((IElementHandler)handler).VirtualView is not ShellItem)
                {
                    return;
                }

                bool isMore = ReferenceEquals(navigationController, handler._tabBarController.MoreNavigationController);
                if (isMore && handler._hasUsedAdaptiveTabs)
                {
                    // UIKit does not ask for an animator for unanimated pops.
                    if (!animated && _lastShownMoreController?.TryGetTarget(out var previous) == true &&
                        (previous.NavigationController is not { } owner || owner == navigationController))
                        popSource ??= previous;

                    (_lastShownMoreController ??= new(viewController)).SetTarget(viewController);
                }

                // UIKit bypasses our SelectedViewController override for More-item picks;
                // read SelectedVC here — it is already updated to the section's nav controller.
                var renderer = handler._tabBarController.SelectedViewController is { } selectedVC
                    ? handler.RendererForViewController(selectedVC)
                    : null;

                if (renderer is not null)
                {
                    handler.VirtualView.SetValueFromRenderer(ShellItem.CurrentItemProperty, renderer.ShellSection);
                    if (!IsCurrentDelegate(handler))
                        return;
                    handler.CurrentRenderer = renderer;
                }

                if (popSource is not null && isMore &&
                    IsCurrentDelegate(handler) &&
                    ((IElementHandler)handler).VirtualView is ShellItem { CurrentItem: { } current } &&
                    handler.RendererForShellContent(current) is ShellSectionHandler.ShellSectionHandlerAdapter section)
                {
                    section.Handler.OnMoreNavigationCompleted(navigationController, popSource, viewController);
                }

                if (isMore && IsCurrentDelegate(handler) &&
                    ((IElementHandler)handler).VirtualView is ShellItem { CurrentItem: { } shownSection } &&
                    handler.RendererForShellContent(shownSection) is ShellSectionHandler.ShellSectionHandlerAdapter { Handler.IsAwaitingRootInMore: true })
                    handler.ReconcileMoreNavigationStack();

                if (IsCurrentDelegate(handler))
                    handler.UpdateMoreCellsEnabled();
            }

            internal void RecordMoreTop(UIViewController controller) =>
                (_lastShownMoreController ??= new(controller)).SetTarget(controller);

            internal void SyncCompletedMorePop(UINavigationController more)
            {
                if (_lastShownMoreController?.TryGetTarget(out var previous) == true &&
                    previous.NavigationController is null && more.TopViewController is { } shown &&
                    shown != previous && more.GetTransitionCoordinator() is null)
                    DidShowViewController(more, shown, false);
            }

            bool IsCurrentDelegate(ShellItemHandler handler) =>
                ReferenceEquals(handler._moreNavigationDelegate, this) && handler._tabBarController.Handle != IntPtr.Zero;
        }

        #endregion

        #region Property Changes

        void OnShellSectionPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == BaseShellItem.IsEnabledProperty.PropertyName)
            {
                var shellSection = (ShellSection)sender!;
                var renderer = RendererForShellContent(shellSection);
                var tabBarItem = renderer?.ViewController?.TabBarItem;
                if (tabBarItem is not null)
                {
                    UpdateTabBarItemEnabled(tabBarItem, shellSection.IsEnabled);
                }
            }
            else if (e.PropertyName == BaseShellItem.BadgeTextProperty.PropertyName ||
                     e.PropertyName == BaseShellItem.BadgeColorProperty.PropertyName ||
                     e.PropertyName == BaseShellItem.BadgeTextColorProperty.PropertyName)
            {
                var shellSection = (ShellSection)sender!;
                var renderer = RendererForShellContent(shellSection);
                var tabBarItem = renderer?.ViewController?.TabBarItem;
                if (tabBarItem is not null)
                {
                    UpdateTabBarItemBadge(tabBarItem, shellSection);
                }
            }
        }

        void OnDisplayedPagePropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == Shell.TabBarIsVisibleProperty.PropertyName)
            {
                UpdateTabBarHidden();
            }
            else if (e.PropertyName == VisualElement.BackgroundColorProperty.PropertyName ||
                e.PropertyName == VisualElement.BackgroundProperty.PropertyName ||
                e.PropertyName == VisualElement.OpacityProperty.PropertyName)
            {
                ShellItemRenderer.UpdateTabSwitchBackground(PlatformView, _displayedPage, _tabSwitchBackground);
            }
        }

        #endregion

        #region Items Collection Changed

        void OnItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.OldItems is not null)
            {
                var removedViewControllers = new HashSet<UIViewController>();
                foreach (ShellSection shellSection in e.OldItems)
                {
                    var renderer = RendererForShellContent(shellSection);
                    if (renderer is not null)
                    {
                        removedViewControllers.Add(renderer.ViewController);
                        RemoveRenderer(renderer);
                    }
                }

                if (removedViewControllers.Count > 0 && _tabManager is not null && _tabBarController.ViewControllers is not null)
                {
                    _tabManager.ViewControllers = _tabBarController.ViewControllers
                        .Where(vc => !removedViewControllers.Contains(vc)).ToArray();
                }

                // Recompute IsInMoreTab after removals in case sections move across the 5-tab "More" threshold.
                var remainingItems = ShellItemController.GetItems();
                var remainingCount = remainingItems.Count;
                var stillUsesMore = remainingCount > 5;
                for (int j = 0; j < remainingCount; j++)
                {
                    var renderer = RendererForShellContent(remainingItems[j]);
                    if (renderer is not null)
                    {
                        renderer.IsInMoreTab = stillUsesMore && j >= 4;
                    }
                }
            }

            if (e.NewItems is not null && e.NewItems.Count > 0)
            {
                var items = ShellItemController.GetItems();
                var count = items.Count;
                UIViewController[] viewControllers = new UIViewController[count];

                int maxTabs = 5;
                bool willUseMore = count > maxTabs;

                int i = 0;
                bool goTo = false;
                var current = VirtualView.CurrentItem;
                for (int j = 0; j < items.Count; j++)
                {
                    var shellContent = items[j];
                    var renderer = RendererForShellContent(shellContent) ?? _shellContext!.CreateShellSectionRenderer(shellContent);

                    renderer.IsInMoreTab = willUseMore && j >= maxTabs - 1;
                    renderer.ShellSection = shellContent;

                    AddRenderer(renderer);
                    viewControllers[i++] = renderer.ViewController;

                    if (shellContent == current)
                    {
                        goTo = true;
                    }
                }

                _tabManager!.ViewControllers = viewControllers;

                // Reapply after reattaching the tab bar.
                UpdateTabBarFlowDirection();

                SetTabItemsEnabledState();

                if (goTo)
                {
                    GoTo(VirtualView.CurrentItem);
                }
            }

            ReconcileMoreNavigationStack();
            UpdateTabBarHidden();
        }

        #endregion

        #region Navigation

        void GoTo(ShellSection? shellSection)
        {
            if (shellSection is null || _currentSection == shellSection)
            {
                return;
            }

            var renderer = RendererForShellContent(shellSection);
            if (renderer?.ViewController != _tabBarController.SelectedViewController)
            {
                SetSelectedViewController(renderer?.ViewController);
            }

            CurrentRenderer = renderer;

            if (_currentSection is not null)
            {
                ((IShellSectionController)_currentSection).RemoveDisplayedPageObserver(this);
            }

            _currentSection = shellSection;

            if (_currentSection is not null)
            {
                ((IShellSectionController)_currentSection).AddDisplayedPageObserver(this, OnDisplayedPageChanged);
            }
        }

        void OnDisplayedPageChanged(Page page)
        {
            if (page == _displayedPage)
            {
                return;
            }

            if (_displayedPage is not null)
            {
                _displayedPage.PropertyChanged -= OnDisplayedPagePropertyChanged;
            }

            _displayedPage = page;

            if (_displayedPage is not null)
            {
                _displayedPage.PropertyChanged += OnDisplayedPagePropertyChanged;
                UpdateTabBarHidden();
                UpdateLargeTitles();
                UpdateNavBarHidden();
            }

            ShellItemRenderer.UpdateTabSwitchBackground(PlatformView, _displayedPage, _tabSwitchBackground);
        }

        #endregion

        #region Tab Bar Visibility

        internal void UpdateTabBarHidden()
        {
            if (((IElementHandler)this).VirtualView is not ShellItem shellItem)
            {
                return;
            }

            var shellItemController = (IShellItemController)shellItem;

            if (_tabManager?.DisplayMode.UsingAdaptiveTabs == true)
            {
                _tabManager.DisplayMode.UpdateVisibility(_tabBarController, shellItemController.ShowTabs);
                return;
            }

            if (OperatingSystem.IsMacCatalystVersionAtLeast(18) || OperatingSystem.IsIOSVersionAtLeast(18))
            {
#if MACCATALYST
                if (_tabBarController.TabBar is not null && _tabBarController.TabBar.Hidden != !shellItemController.ShowTabs)
                {
                    // TabSidebar mode can leave the tab bar hidden/transparent on iOS/MacCatalyst 18+.
                    _tabBarController.TabBar.Alpha = 1.0f;
                    _tabBarController.TabBar.Hidden = !shellItemController.ShowTabs;
                }
#endif

                if (_tabBarController.TabBarHidden != !shellItemController.ShowTabs)
                    _tabBarController.TabBarHidden = !shellItemController.ShowTabs;

                if (shellItemController.ShowTabs)
                    _tabManager?.DisplayMode.RestoreDefaultSidebarVisibility(_tabBarController);
            }
            else
            {
                _tabBarController.TabBar.Hidden = !shellItemController.ShowTabs;
            }
        }

        #endregion

        #region Appearance

        void UpdateShellAppearance(ShellAppearance? appearance)
        {
            if (appearance is null)
            {
                _appearanceTracker?.ResetAppearance(_tabBarController);
                return;
            }
            _appearanceTracker?.SetAppearance(_tabBarController, appearance);
        }

        #endregion

        #region Large Titles & Nav Bar

        void UpdateLargeTitles()
        {
            var page = _displayedPage;

            if (page is null || !OperatingSystem.IsIOSVersionAtLeast(11))
            {
                return;
            }

            if (!page.IsSet(PlatformConfiguration.iOSSpecific.Page.LargeTitleDisplayProperty))
            {
                return;
            }

            var largeTitleDisplayMode = page.OnThisPlatform().LargeTitleDisplay();

            if (_tabBarController.SelectedViewController is UINavigationController navigationController)
            {
                navigationController.NavigationBar.PrefersLargeTitles = largeTitleDisplayMode != LargeTitleDisplayMode.Never;
                var top = navigationController.TopViewController;

                if (top is not null)
                {
                    top.NavigationItem.LargeTitleDisplayMode = largeTitleDisplayMode switch
                    {
                        LargeTitleDisplayMode.Always => UINavigationItemLargeTitleDisplayMode.Always,
                        LargeTitleDisplayMode.Automatic => UINavigationItemLargeTitleDisplayMode.Automatic,
                        _ => UINavigationItemLargeTitleDisplayMode.Never
                    };
                }
            }
        }

        void UpdateNavBarHidden()
        {
            if (_tabBarController.SelectedViewController is UINavigationController navigationController && _displayedPage is not null)
            {
                navigationController.SetNavigationBarHidden(!Shell.GetNavBarIsVisible(_displayedPage), Shell.GetNavBarVisibilityAnimationEnabled(_displayedPage));
            }
        }

        #endregion

        #region Helpers

        void AddRenderer(IShellSectionRenderer renderer)
        {
            if (_sectionRenderers.ContainsKey(renderer.ViewController))
            {
                return;
            }

            _sectionRenderers[renderer.ViewController] = renderer;
            renderer.ShellSection.PropertyChanged += OnShellSectionPropertyChanged;
        }

        void RemoveRenderer(IShellSectionRenderer renderer)
        {
            if (_sectionRenderers.Remove(renderer.ViewController))
            {
                renderer.ShellSection.PropertyChanged -= OnShellSectionPropertyChanged;
            }

            renderer?.Dispose();

            if (CurrentRenderer == renderer)
            {
                CurrentRenderer = null;
            }
        }

        IShellSectionRenderer? RendererForShellContent(ShellSection shellSection)
        {
            foreach (var item in _sectionRenderers)
            {
                if (item.Value.ShellSection == shellSection)
                {
                    return item.Value;
                }
            }
            return null;
        }

        IShellSectionRenderer? RendererForViewController(UIViewController viewController)
        {
            if (_sectionRenderers.TryGetValue(viewController, out var value))
            {
                return value;
            }

            return null;
        }

        // Reassign per-item title/icon state on every enable change; global disabled appearance does not repaint reliably.
        void UpdateTabBarItemEnabled(UITabBarItem tabBarItem, bool isEnabled)
        {
            tabBarItem.Enabled = isEnabled;

            var disabledColor = _shellContext?.Shell is null ? null : Shell.GetTabBarDisabledColor(_shellContext.Shell)?.ToPlatform();
            if (disabledColor is null)
            {
                return;
            }

            var textAttributes = isEnabled ? null : new UIStringAttributes { ForegroundColor = disabledColor };
            tabBarItem.SetTitleTextAttributes(textAttributes!, UIControlState.Disabled);

            if (tabBarItem.Image is not null)
            {
                tabBarItem.Image = isEnabled
                    ? tabBarItem.Image.ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate)
                    : CreateTintedImage(tabBarItem.Image, disabledColor).ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
            }
        }

        static UIImage CreateTintedImage(UIImage image, UIColor color)
        {
            var renderer = new UIGraphicsImageRenderer(image.Size, new UIGraphicsImageRendererFormat { Opaque = false, Scale = image.CurrentScale });
            return renderer.CreateImage(ctx =>
            {
                image.Draw(new CGRect(CGPoint.Empty, image.Size));
                color.SetFill();
                ctx.FillRect(new CGRect(CGPoint.Empty, image.Size), CGBlendMode.SourceIn);
            });
        }

        void SetTabItemsEnabledState()
        {
            var items = ShellItemController.GetItems();

            if (items is null)
            {
                return;
            }

            var viewControllers = _tabBarController.ViewControllers;

            if (viewControllers is null)
            {
                return;
            }

            // Update each view controller's TabBarItem directly; TabBar.Items only covers visible tabs and the system "More" item.
            var count = Math.Min(items.Count, viewControllers.Length);
            for (int tabIndex = 0; tabIndex < count; tabIndex++)
            {
                var tabBarItem = viewControllers[tabIndex].TabBarItem;
                if (tabBarItem is null)
                {
                    continue;
                }

                UpdateTabBarItemEnabled(tabBarItem, items[tabIndex].IsEnabled);
                UpdateTabBarItemBadge(tabBarItem, items[tabIndex]);
            }
        }

        internal static void UpdateTabBarItemBadge(UITabBarItem tabBarItem, ShellSection shellSection)
        {
            var badgeText = shellSection.BadgeText;
            tabBarItem.BadgeValue = badgeText is null ? null : (badgeText.Length > 0 ? badgeText : "");

            var badgeColor = shellSection.BadgeColor;

            if (badgeColor is not null)
            {
                tabBarItem.BadgeColor = badgeColor.ToPlatform();
            }
            else
            {
                tabBarItem.BadgeColor = null!;
            }

            var badgeTextColor = shellSection.BadgeTextColor;

            if (badgeTextColor is not null)
            {
                var attrs = new UIStringAttributes { ForegroundColor = badgeTextColor.ToPlatform() };
                tabBarItem.SetBadgeTextAttributes(attrs, UIControlState.Normal);
                tabBarItem.SetBadgeTextAttributes(attrs, UIControlState.Selected);
                tabBarItem.SetBadgeTextAttributes(attrs, UIControlState.Disabled);
                tabBarItem.SetBadgeTextAttributes(attrs, UIControlState.Focused);
            }
            else
            {
                tabBarItem.SetBadgeTextAttributes(null!, UIControlState.Normal);
                tabBarItem.SetBadgeTextAttributes(null!, UIControlState.Selected);
                tabBarItem.SetBadgeTextAttributes(null!, UIControlState.Disabled);
                tabBarItem.SetBadgeTextAttributes(null!, UIControlState.Focused);
            }
        }

        void UpdateMoreCellsEnabled()
        {
            var moreNavigationCells = GetMoreNavigationCells();
            var viewControllers = _tabBarController.ViewControllers;

            if (viewControllers is null)
            {
                return;
            }

            var viewControllersLength = viewControllers.Length;

            for (int i = 4; i < viewControllersLength; i++)
            {
                if ((i - 4) >= moreNavigationCells.Length)
                {
                    break;
                }

                var renderer = RendererForViewController(viewControllers[i]);

                if (renderer is null)
                {
                    continue;
                }

                var cell = moreNavigationCells[i - 4];
                cell.AccessibilityIdentifier = GetAutomationId(renderer.ShellSection);

#pragma warning disable CA1416, CA1422 // TODO: 'UITableViewCell.TextLabel' is unsupported on: 'ios' 14.0 and later
                if (!renderer.ShellSection.IsEnabled)
                {
                    cell.UserInteractionEnabled = false;

                    if (!_defaultMoreTextLabelTextColors.ContainsKey(cell))
                    {
                        _defaultMoreTextLabelTextColors[cell] = cell.TextLabel?.TextColor;
                    }

                    if (cell.TextLabel is not null)
                    {
                        cell.TextLabel.TextColor = Color.FromRgb(213, 213, 213).ToPlatform();
                    }
                }
                else if (!cell.UserInteractionEnabled)
                {
                    cell.UserInteractionEnabled = true;

                    if (cell.TextLabel is not null)
                    {
                        if (_defaultMoreTextLabelTextColors.Remove(cell, out var defaultTextColor))
                        {
                            cell.TextLabel.TextColor = defaultTextColor;
                        }
                    }
                }
#pragma warning restore CA1416, CA1422
            }

            UITableViewCell[] GetMoreNavigationCells()
            {
                if (_tabBarController.MoreNavigationController?.TopViewController?.View is UITableView uITableView && uITableView.Window is not null)
                {
                    return uITableView.VisibleCells;
                }

                return EmptyUITableViewCellArray;
            }
        }

        void UpdateTabBarAutomationIds()
        {
            if (VirtualView is not TabBar shellItem || !ShellItemController.ShowTabs)
            {
                return;
            }

            _tabBarController.TabBar.AccessibilityIdentifier = shellItem.AutomationId;
        }

        static string? GetAutomationId(ShellSection shellSection) =>
            shellSection.AutomationId ?? shellSection.CurrentItem?.AutomationId;

        #endregion

        #region Trait Collection

        internal void OnTraitCollectionDidChange(UITraitCollection? previousTraitCollection)
        {
            if (_tabBarController is null)
            {
                return;
            }

            if (previousTraitCollection?.HorizontalSizeClass != _tabBarController.TraitCollection.HorizontalSizeClass)
                ReconcileMoreNavigationStack();

            if (previousTraitCollection?.VerticalSizeClass == _tabBarController.TraitCollection.VerticalSizeClass)
            {
                return;
            }

            if (_tabBarController.TabBar?.Items is null)
            {
                return;
            }

            foreach (var item in _tabBarController.TabBar.Items)
            {
                if (item.Image is not null)
                {
                    item.Image = TabbedViewExtensions.AutoResizeTabBarImage(_tabBarController.TraitCollection, item.Image);
                }
            }
        }

        #endregion

        #region Layout

        // Layout callbacks are forwarded through ITabBarManagerDelegate.OnViewWillLayoutSubviews/OnViewDidLayoutSubviews.

        #endregion

        #region Static Map Methods

        internal static void MapAutomationId(ShellItemHandler handler, ShellItem shellItem)
        {
            if (shellItem is TabBar && ((IShellItemController)shellItem).ShowTabs)
            {
                handler.UpdateTabBarAutomationIds();
            }
        }

        public static void MapCurrentItem(ShellItemHandler handler, ShellItem shellItem)
        {
            if (handler._nativeSelectionInProgress)
            {
                return;
            }
            handler.GoTo(shellItem.CurrentItem);
            handler.UpdateTabBarHidden();
        }

        public static void MapTabBarIsVisible(ShellItemHandler handler, ShellItem shellItem)
        {
            handler.UpdateTabBarHidden();
        }

        internal static void MapTabBarDisplayMode(ShellItemHandler handler, ShellItem shellItem)
        {
            handler.UpdateTabBarDisplayMode();
        }

        bool _mapVisibilityAfterLayout;

        void UpdateTabBarDisplayMode()
        {
            if (_tabManager is null || ((IElementHandler)this).VirtualView is not ShellItem shellItem)
                return;

            if (shellItem.CurrentItem is { IsManagedPopPending: true } section)
            {
                section.DeferTabBarDisplayModeUpdate(() =>
                {
                    if (_tabManager is not null && ReferenceEquals(((IElementHandler)this).VirtualView, shellItem))
                        UpdateValue(Shell.TabBarDisplayModeProperty.PropertyName);
                });
                return;
            }

            var displayMode = _tabManager.DisplayMode;
            bool wasUsingAdaptiveTabs = displayMode.UsingAdaptiveTabs;
            var mode = Shell.GetEffectiveTabBarDisplayMode(shellItem);
            bool deferVisibility = false;
            if (OperatingSystem.IsIOSVersionAtLeast(18) || OperatingSystem.IsMacCatalystVersionAtLeast(18))
            {
                var previousMode = _tabBarController.Mode;
                _tabBarController.UpdateTabBarDisplayMode(mode, displayMode);
                if (!ReferenceEquals(displayMode, _tabManager?.DisplayMode) ||
                    !ReferenceEquals(shellItem, ((IElementHandler)this).VirtualView))
                    return;

                // UIKit can ignore mapper overrides until the new mode has laid out.
                deferVisibility = _tabBarController.Mode != previousMode && _tabBarController.View?.Window is not null;
            }
            if (!wasUsingAdaptiveTabs && !displayMode.UsingAdaptiveTabs)
                return;

            _hasUsedAdaptiveTabs |= displayMode.UsingAdaptiveTabs;
            _mapVisibilityAfterLayout |= deferVisibility;
            ReconcileMoreNavigationStack();
            if (!_mapVisibilityAfterLayout && ReferenceEquals(displayMode, _tabManager?.DisplayMode) &&
                ReferenceEquals(shellItem, ((IElementHandler)this).VirtualView))
            UpdateValue(Shell.TabBarIsVisibleProperty.PropertyName);
        }

        void ReconcileMoreNavigationStack()
        {
            if (!_hasUsedAdaptiveTabs ||
                ((IElementHandler)this).VirtualView is not ShellItem { CurrentItem: { IsManagedPopPending: false } current } item ||
                RendererForShellContent(current) is not ShellSectionHandler.ShellSectionHandlerAdapter renderer)
                return;

            if (_tabBarController.MoreNavigationController is not { } more)
                return;

            _moreNavigationDelegate?.SyncCompletedMorePop(more);
            if (!ReferenceEquals(item, ((IElementHandler)this).VirtualView) ||
                item.CurrentItem != current || current.IsManagedPopPending)
                return;

            bool useMore = renderer.Handler.IsMoreTabIndex && _tabBarController.UsesLegacyMoreNavigation(item);
            if (renderer.Handler.ReconcileMoreNavigationStack(_tabBarController, useMore))
            {
                if (useMore && more.TopViewController is { } top)
                    _moreNavigationDelegate?.RecordMoreTop(top);

                var selected = _tabBarController.SelectedViewController;
                // Select the registered section, not UIKit's synthetic More controller.
                if (selected != renderer.ViewController && (!useMore || selected != more))
                    SetSelectedViewController(renderer.ViewController);
            }
        }

        public static void MapPrefersHomeIndicatorAutoHidden(ShellItemHandler handler, ShellItem item)
        {
            handler._tabBarController?.SetNeedsUpdateOfHomeIndicatorAutoHidden();
        }

        public static void MapPrefersStatusBarHidden(ShellItemHandler handler, ShellItem item)
        {
            handler._tabBarController?.SetNeedsStatusBarAppearanceUpdate();
        }

        public static void MapPreferredStatusBarUpdateAnimation(ShellItemHandler handler, ShellItem item)
        {
            handler._tabBarController?.SetNeedsStatusBarAppearanceUpdate();
        }

        #endregion

        #region Adapter

        /// <summary>
        /// Adapter that exposes <see cref="ShellItemHandler"/> as <see cref="IShellItemRenderer"/>.
        /// </summary>
        internal class ShellItemHandlerAdapter : IShellItemRenderer
        {
            readonly ShellItemHandler _handler;

            public ShellItemHandlerAdapter(ShellItemHandler handler)
            {
                _handler = handler;
            }

            public ShellItem ShellItem
            {
                get => _handler.VirtualView;
                set
                {
                    // Setter exists only for interface compatibility; the handler owns VirtualView.
                }
            }

            public UIViewController ViewController => _handler._tabBarController;

            public void Dispose()
            {
                (_handler as IDisconnectable)?.Disconnect();
                (_handler as IElementHandler)?.DisconnectHandler();
            }
        }

        #endregion
    }
}
