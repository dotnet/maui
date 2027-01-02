#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Views.Animations;
using Android.Widget;
using AndroidX.Fragment.App;
using AndroidX.RecyclerView.Widget;
using AndroidX.ViewPager2.Adapter;
using AndroidX.ViewPager2.Widget;
using Google.Android.Material.AppBar;
using Google.Android.Material.Tabs;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using AAnimation = Android.Views.Animations.Animation;
using AView = Android.Views.View;
using LP = Android.Views.ViewGroup.LayoutParams;

namespace Microsoft.Maui.Controls.Handlers
{
    /// <summary>
    /// UNIFIED Handler for ShellSection on Android.
    /// Always uses ViewPager2 for content switching - works for both single and multiple ShellContents.
    /// TabLayout is visible only at the navigation root with multiple content items.
    /// Each ShellContent gets its own StackNavigationManager for independent navigation.
    /// </summary>
    public partial class ShellSectionHandler : ElementHandler<ShellSection, AView>, IAppearanceObserver
    {
        Fragment? _parentFragment; // The wrapper fragment that hosts this handler
        IShellContext? _shellContext;
        IShellSectionController SectionController => (IShellSectionController)VirtualView;
        IShellTabLayoutAppearanceTracker? _tabLayoutAppearanceTracker;
        Shell? _registeredShell; // Cached at AddAppearanceObserver time for reliable removal
        LinearLayout? _rootLayout;
        ShellSectionInsetsListener? _insetsListener;
        ViewPager2? _viewPager;
        TabLayout? _contentTabLayout;
        ShellContentFragmentAdapter? _adapter;
        TabbedViewManager? _tabbedViewManager;
        ShellSectionTabbedViewAdapter? _shellSectionAdapter;
        ViewPagerPageChangeCallback? _pageChangedCallback;
        List<ShellContent>? _subscribedItems; // Tracks exactly which ShellContents currently have OnShellContentPropertyChanged wired up

        /// <summary>
        /// Internal accessor for the ViewPager2 instance. Used by ViewPagerPageChangeCallback
        /// to revert the pager position when navigation is cancelled (PlatformView is the
        /// LinearLayout root, not the ViewPager2).
        /// </summary>
        internal ViewPager2? ViewPager => _viewPager;

        /// <summary>
        /// Gets the toolbar tracker from the parent ShellItemHandler.
        /// The toolbar is managed at ShellItem level.
        /// </summary>
        internal IShellToolbarTracker? ToolbarTracker
        {
            get
            {
                var shellItem = VirtualView?.FindParentOfType<ShellItem>();
                if (shellItem?.Handler is ShellItemHandler itemHandler)
                {
                    return itemHandler._toolbarTracker;
                }
                return null;
            }
        }

        /// <summary>
        /// Gets the virtual toolbar from the parent ShellItemHandler.
        /// </summary>
        internal Toolbar? ShellToolbar
        {
            get
            {
                var shellItem = VirtualView?.FindParentOfType<ShellItem>();
                if (shellItem?.Handler is ShellItemHandler itemHandler)
                {
                    return itemHandler._shellToolbar;
                }
                return null;
            }
        }

        /// <summary>
        /// Property mapper for ShellSection properties.
        /// </summary>
        public static PropertyMapper<ShellSection, ShellSectionHandler> Mapper = new PropertyMapper<ShellSection, ShellSectionHandler>(ElementMapper)
        {
            [nameof(ShellSection.CurrentItem)] = MapCurrentItem,
            [nameof(BaseShellItem.Title)] = MapTitle,
            [nameof(BaseShellItem.Icon)] = MapIcon,
            [nameof(BaseShellItem.IsEnabled)] = MapIsEnabled,
            [nameof(BaseShellItem.BadgeText)] = MapBadge,
            [nameof(BaseShellItem.BadgeColor)] = MapBadge,
            [nameof(BaseShellItem.BadgeTextColor)] = MapBadge,
        };

        /// <summary>
        /// Command mapper for ShellSection commands.
        /// </summary>
        public static CommandMapper<ShellSection, ShellSectionHandler> CommandMapper = new CommandMapper<ShellSection, ShellSectionHandler>(ElementCommandMapper)
        {
        };

        /// <summary>
        /// Initializes a new instance of the ShellSectionHandler class.
        /// </summary>
        public ShellSectionHandler() : base(Mapper, CommandMapper)
        {
        }

        /// <summary>
        /// Sets the parent fragment that hosts this handler. Used for child fragment management.
        /// </summary>
        internal void SetParentFragment(Fragment fragment)
        {
            _parentFragment = fragment;
        }

        /// <summary>
        /// Gets the IShellContext from the parent Shell.
        /// </summary>
        IShellContext GetShellContext()
        {
            var shell = VirtualView?.FindParentOfType<Shell>();
            if (shell?.Handler is IShellContext context)
            {
                return context;
            }
            throw new InvalidOperationException("ShellHandler must implement IShellContext");
        }

        /// <summary>
        /// Creates the platform element by inflating shellsectionlayout.axml.
        /// Uses XML layout inflation consistent with NavigationViewHandler and FlyoutViewHandler patterns.
        /// </summary>
        protected override AView CreatePlatformElement()
        {
            var li = MauiContext?.GetLayoutInflater()
                ?? throw new InvalidOperationException("LayoutInflater cannot be null");

            var rootView = li.Inflate(Resource.Layout.shellsectionlayout, null)
                ?? throw new InvalidOperationException("shellsectionlayout inflation failed");

            _rootLayout = rootView.FindViewById<LinearLayout>(Resource.Id.shellsection_coordinator);
            _viewPager = rootView.FindViewById<ViewPager2>(Resource.Id.shellsection_viewpager);
            _viewPager?.PreferDescendantFocus();

            return rootView;
        }

        /// <summary>
        /// Creates the animation for a navigation transition within this Shell section.
        /// Override to provide custom page transition animations for push/pop navigation.
        /// Return null to use the default navigation animation.
        /// </summary>
        /// <param name="context">The Android context for loading animation resources.</param>
        /// <param name="isPopping">True if navigating back, false if navigating forward.</param>
        /// <param name="enter">True for the entering page's animation, false for the exiting page's animation.</param>
        /// <returns>The animation to use, null to use default, or an animation with zero duration to skip animation.</returns>
        protected virtual AAnimation? OnCreateNavigationAnimation(Context context, bool isPopping, bool enter)
        {
            return null;
        }

        // Internal accessor for ShellStackNavigationManager to invoke the protected virtual
        internal AAnimation? InvokeOnCreateNavigationAnimation(Context context, bool isPopping, bool enter)
            => OnCreateNavigationAnimation(context, isPopping, enter);

        protected override void ConnectHandler(AView platformView)
        {
            base.ConnectHandler(platformView);

            _insetsListener = new ShellSectionInsetsListener();
            platformView.SetOnApplyWindowInsetsListener(_insetsListener);

            _shellContext = GetShellContext();

            // Subscribe to visible items collection changes (fires on add/remove AND visibility changes)
            SectionController.ItemsCollectionChanged += OnItemsCollectionChanged;

            _subscribedItems ??= new List<ShellContent>();
            _subscribedItems.Clear();
            foreach (var item in SectionController.GetItems())
            {
                item.PropertyChanged += OnShellContentPropertyChanged;
                _subscribedItems.Add(item);
            }
            // Wait for the view to be attached before setting up the adapter
            // This ensures the parent fragment is set
            _rootLayout?.ViewAttachedToWindow += OnRootLayoutAttachedToWindow;

            // Try to setup immediately if already attached
            if (_rootLayout is not null && _rootLayout.IsAttachedToWindow && _parentFragment is not null)
            {
                SetupViewPagerAdapter();
            }
        }

        void OnRootLayoutAttachedToWindow(object? sender, AView.ViewAttachedToWindowEventArgs e)
        {
            _rootLayout?.ViewAttachedToWindow -= OnRootLayoutAttachedToWindow;
            SetupViewPagerAdapter();
        }

        /// <summary>
        /// Sets up the ViewPager2 adapter and TabbedViewManager for top tabs.
        /// Called when the view is attached and parent fragment is available.
        /// </summary>
        internal void SetupViewPagerAdapter()
        {
            if (_adapter is not null || _parentFragment is null || VirtualView is null || _viewPager is null || MauiContext is null || _shellContext is null)
            {
                return;
            }

            // Create scoped context with parent fragment's ChildFragmentManager
            var scopedContext = MauiContext.MakeScoped(fragmentManager: _parentFragment.ChildFragmentManager);

            // Create adapter
            _adapter = new ShellContentFragmentAdapter(VirtualView, _parentFragment, scopedContext)
            {
                Handler = this
            };

            _viewPager.Adapter = _adapter;

            // Disable ViewPager2 instance state saving/restoring.
            // When tabs are hidden (0 items) and shown again, FragmentStateAdapter.restoreState()
            // crashes with "Expected the adapter to be 'fresh'" because it tries to restore saved
            // fragment state into an adapter that already has fragments registered.
            // Shell manages its own state, so we don't need ViewPager2's state restoration.
            ((AView)_viewPager).SaveEnabled = false;

            // Keep ALL content fragments alive to prevent FragmentStateAdapter from
            // saving/restoring fragment state. Restored fragments lose MAUI-specific state
            // (StackNavigationManager, etc.) causing crashes.
            var visibleItems = SectionController.GetItems();
            _viewPager.OffscreenPageLimit = Math.Max(visibleItems.Count, 1);

            SetupTabbedViewManager();

            // Update TabLayout visibility based on item count
            UpdateTabLayoutVisibility();

            // Disable user swiping if only one item
            UpdateViewPagerUserInput();

            // Set initial position
            SetInitialPosition();

            var shell = VirtualView.FindParentOfType<Shell>();
            if (shell is not null)
            {
                _registeredShell = shell;
                ((IShellController)shell).AddAppearanceObserver(this, VirtualView);
            }

            // Trigger initial appearance update — only for the active section.
            // During SwitchToShellItem, ViewPager2 recreates fragments for ALL sections.
            // Without this guard, an inactive section (e.g., TabOne with NavStackCount=3)
            // would override the toolbar with its stale page, wiping the flyout icon.
            var currentContent = VirtualView.CurrentItem;
            if (currentContent is not null && IsCurrentlyActiveSection())
            {
                var page = ((IShellContentController)currentContent).GetOrCreateContent();
                if (page is not null && shell is not null)
                {
                    // Update toolbar tracker with current page
                    var toolbarTracker = ToolbarTracker;
                    toolbarTracker?.Page = page;

                    ((IShellController)shell).AppearanceChanged(page, false);
                }
            }
        }

        void SetupTabbedViewManager()
        {
            if (_tabbedViewManager is not null || VirtualView is null || _viewPager is null || MauiContext is null || _shellContext is null)
            {
                return;
            }

            if (SectionController.GetItems().Count <= 1)
            {
                return;
            }

            var context = MauiContext.Context
                ?? throw new InvalidOperationException("MauiContext.Context cannot be null");

            _contentTabLayout = new TabLayout(context)
            {
                Id = AView.GenerateViewId(),
                LayoutParameters = new LP(LP.MatchParent, context.GetActionBarHeight()),
                Visibility = ViewStates.Gone,
                TabMode = TabLayout.ModeScrollable
            };

            _shellSectionAdapter = new ShellSectionTabbedViewAdapter(VirtualView);
            _tabbedViewManager = new TabbedViewManager(MauiContext, _viewPager)
            {
                TabLayout = _contentTabLayout,
                OnTopTabsAttached = ReapplyTopTabsAppearance
            };
            _tabbedViewManager.SetElement(_shellSectionAdapter);

            _pageChangedCallback = new ViewPagerPageChangeCallback(this);
            _viewPager.RegisterOnPageChangeCallback(_pageChangedCallback);

            _tabLayoutAppearanceTracker = _shellContext.CreateTabLayoutAppearanceTracker(VirtualView);

            if (RuntimeFeature.IsMaterial3Enabled &&
                _tabLayoutAppearanceTracker is ShellTabLayoutAppearanceTracker concreteTabLayoutAppearanceTracker)
            {
                concreteTabLayoutAppearanceTracker.CaptureNativeColors(_contentTabLayout);
            }

            // Initial setup registers the appearance observer immediately afterward. When
            // setup was deferred, replay the appearance for the newly-created TabLayout.
            if (_registeredShell is not null && IsCurrentlyActiveSection() && VirtualView.CurrentItem is ShellContent currentContent)
            {
                var page = ((IShellContentController)currentContent).GetOrCreateContent();
                if (page is not null)
                {
                    ((IShellController)_registeredShell).AppearanceChanged(page, false);
                }
            }
        }

        void SetInitialPosition()
        {
            if (VirtualView?.CurrentItem is null || _viewPager is null)
            {
                return;
            }

            var visibleItems = SectionController.GetItems();
            var currentIndex = visibleItems.IndexOf(VirtualView.CurrentItem);
            if (currentIndex >= 0 && _viewPager.CurrentItem != currentIndex)
            {
                _viewPager.SetCurrentItem(currentIndex, false);
            }
        }

        void UpdateTabLayoutVisibility()
        {
            var shellSection = VirtualView;
            if (shellSection is null)
            {
                return;
            }

            // Only manage the shared top-tabs container for the currently active section.
            // ViewPager2 creates ALL section fragments (offscreenPageLimit = sectionCount),
            // so without this guard, inactive sections with ≤1 content call RemoveTopTabs()
            // which hides the shared navigationlayout_toptabs container — overriding the
            // active section's PlaceTopTabs() and making top tabs invisible.
            if (shellSection.Parent is ShellItem parentItem && parentItem.CurrentItem != shellSection)
            {
                return;
            }

            // Hide top tabs when a page is pushed, even if multiple contents are visible.
            var visibleCount = SectionController.GetItems().Count;
            bool showTabs = visibleCount > 1 && shellSection.Stack.Count == 1;

            if (showTabs)
            {
                PlaceTopTabs();
            }
            else
            {
                RemoveTopTabs();
            }
        }

        void UpdateViewPagerUserInput()
        {
            if (_viewPager is null || VirtualView is null)
            {
                return;
            }

            // Disable user swiping if only 1 visible content
            var visibleCount = SectionController.GetItems().Count;
            bool enableUserInput = visibleCount > 1;
            _viewPager.UserInputEnabled = enableUserInput;
            // A single-page pager would make TalkBack read the whole page as one item (#36304)
            _viewPager.ImportantForAccessibility = enableUserInput ? ImportantForAccessibility.Yes : ImportantForAccessibility.No;
        }

        /// <summary>
        /// Exposes the content TabLayout for TabLayoutMediator and appearance updates.
        /// </summary>
        internal TabLayout? ContentTabLayout => _contentTabLayout;

        AView? FindNavigationLayoutTopTabsContainer()
        {
            var shell = VirtualView?.FindParentOfType<Shell>();
            var rootView = shell?.Handler?.PlatformView as AView;
            return rootView?.FindViewById(Resource.Id.navigationlayout_toptabs);
        }

        /// <summary>
        /// Places the TabLayout into navigationlayout_toptabs via TabbedViewManager.
        /// Delegates fragment placement to TabbedViewManager.SetTabLayout().
        /// </summary>
        internal void PlaceTopTabs()
        {
            if (_tabbedViewManager is null)
            {
                return;
            }

            // Only place if this section is the currently active section.
            // ViewPager2 creates all section fragments (offscreenPageLimit = sectionCount),
            // so without this guard, every multi-content section would call PlaceTopTabs()
            // and the last one wins — showing wrong tabs on the initial active section.
            if (VirtualView?.Parent is ShellItem parentItem && parentItem.CurrentItem != VirtualView)
            {
                return;
            }

            _tabbedViewManager.SetTabLayout();

            // Ensure the container FragmentContainerView is visible when tabs are placed
            var topTabsContainer = FindNavigationLayoutTopTabsContainer();
            topTabsContainer?.Visibility = ViewStates.Visible;

            _contentTabLayout?.Visibility = ViewStates.Visible;
        }

        /// <summary>
        /// Removes the TabLayout from navigationlayout_toptabs via TabbedViewManager.
        /// Called when tabs should be hidden (1 content, page pushed beyond root, or section deactivated).
        /// </summary>
        internal void RemoveTopTabs()
        {
            // Always hide the container FragmentContainerView so it doesn't take space in the AppBarLayout,
            // even if no tabs were placed (initial single-content case)
            var topTabsContainer = FindNavigationLayoutTopTabsContainer();
            topTabsContainer?.Visibility = ViewStates.Gone;

            _tabbedViewManager?.RemoveTabs();

            _contentTabLayout?.Visibility = ViewStates.Gone;

            AndroidSystemChrome.UpdateTopChromeVisibility(topTabsContainer?.GetParentOfType<AppBarLayout>());
        }

        protected override void DisconnectHandler(AView platformView)
        {
            platformView.SetOnApplyWindowInsetsListener(null);
            _insetsListener?.Clear();
            _insetsListener?.Dispose();
            _insetsListener = null;

            // Unsubscribe from events
            _rootLayout?.ViewAttachedToWindow -= OnRootLayoutAttachedToWindow;

            SectionController.ItemsCollectionChanged -= OnItemsCollectionChanged;

            if (_subscribedItems is not null)
            {
                foreach (var item in _subscribedItems)
                {
                    item.PropertyChanged -= OnShellContentPropertyChanged;
                }
                _subscribedItems.Clear();
            }
            // Only remove top tabs from the shared container if this is the active section.
            // When inactive sections are disconnected (e.g., VP2 adapter updates recreate
            // fragments for bottom tabs that reappeared), their DisconnectHandler must NOT
            // hide the shared navigationlayout_toptabs container — it would override the
            // active section's PlaceTopTabs() that already made it visible.
            if (IsCurrentlyActiveSection())
            {
                RemoveTopTabs();
            }

            // Cleanup TabbedViewManager
            _tabbedViewManager?.SetElement(null);
            _tabbedViewManager = null;
            _shellSectionAdapter = null;

            // Unregister page change callback
            if (_pageChangedCallback is not null && _viewPager is not null)
            {
                _viewPager.UnregisterOnPageChangeCallback(_pageChangedCallback);
                _pageChangedCallback = null;
            }

            // Cleanup adapter
            _adapter = null;
            _viewPager?.Adapter = null;
            _viewPager = null;

            // Cleanup TabLayout
            _contentTabLayout = null;

            // Unregister appearance observer (use cached Shell reference for reliable removal
            // even when VirtualView has already been detached from Shell.Items)
            if (_registeredShell is not null)
            {
                ((IShellController)_registeredShell).RemoveAppearanceObserver(this);
                _registeredShell = null;
            }

            // Dispose TabLayout appearance tracker
            _tabLayoutAppearanceTracker?.Dispose();
            _tabLayoutAppearanceTracker = null;

            _rootLayout = null;
            _shellContext = null;

            base.DisconnectHandler(platformView);
        }

        /// <summary>
        /// Maps CurrentItem property changes - just update ViewPager2 position.
        /// </summary>
        public static void MapCurrentItem(ShellSectionHandler handler, ShellSection shellSection)
        {
            if (handler is null || shellSection?.CurrentItem is null || handler._viewPager is null)
            {
                return;
            }

            var visibleItems = ((IShellSectionController)shellSection).GetItems();
            var currentItem = shellSection.CurrentItem;

            if (visibleItems is not null && currentItem is not null)
            {
                handler.SafeNotifyDataSetChanged();

                var targetIndex = visibleItems.IndexOf(currentItem);
                if (targetIndex >= 0)
                {
                    handler.InitializeCurrentContent();
                    if (handler._viewPager.CurrentItem != targetIndex)
                    {
                        handler._viewPager.SetCurrentItem(targetIndex, true);
                    }
                }
            }
        }

        internal void InitializeCurrentContent()
        {
            if (_parentFragment?.IsAdded != true || _adapter is null || VirtualView?.CurrentItem is null || !IsCurrentlyActiveSection())
            {
                return;
            }

            // Cached sections may have skipped inset changes while offscreen.
            _rootLayout?.RequestApplyInsets();

            var fragmentManager = _parentFragment.ChildFragmentManager;
            if (fragmentManager.IsStateSaved)
            {
                return;
            }

            var index = SectionController.GetItems().IndexOf(VirtualView.CurrentItem);
            if (index >= 0 && fragmentManager.FindFragmentByTag($"f{_adapter.GetItemId(index)}") is ShellContentNavigationFragment fragment)
            {
                fragment.InitializeNavigation();
            }
        }

        void OnShellContentPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (sender is not ShellContent shellContent || _adapter is null)
            {
                return;
            }

            if (e.PropertyName == ShellContent.ContentProperty.PropertyName)
            {
                InvalidateShellContent(shellContent);

                // Keep toolbar state in sync when the active tab's content page is replaced.
                if (VirtualView?.CurrentItem == shellContent)
                {
                    var page = ((IShellContentController)shellContent).GetOrCreateContent();
                    if (page is not null)
                    {
                        var toolbarTracker = ToolbarTracker;
                        toolbarTracker?.Page = page;
                    }
                }
            }
        }

        void InvalidateShellContent(ShellContent shellContent)
        {
            // The page inside this ShellContent changed — force ViewPager2 to recreate the
            // fragment so it picks up the new content.
            _adapter?.InvalidateShellContent(shellContent);
            SafeNotifyDataSetChanged();
        }

        void SafeNotifyDataSetChanged()
        {
            var adapter = _adapter;
            var viewPager = _viewPager;
            if (adapter is null || viewPager is null || !viewPager.IsAlive())
            {
                return;
            }

            // https://stackoverflow.com/questions/43221847/cannot-call-this-method-while-recyclerview-is-computing-a-layout-or-scrolling-wh
            // ViewPager2 is based on RecyclerView which really doesn't like NotifyDataSetChanged when a layout is happening
            if (!viewPager.IsInLayout)
            {
                adapter.NotifyDataSetChanged();
            }
            else
            {
                viewPager.Post(() => adapter.NotifyDataSetChanged());
            }
        }

        void UpdateContentPropertyChangedSubscriptions(NotifyCollectionChangedEventArgs e)
        {
            if (_subscribedItems is null)
            {
                return;
            }

            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                foreach (var item in _subscribedItems)
                {
                    item.PropertyChanged -= OnShellContentPropertyChanged;
                }
                _subscribedItems.Clear();

                foreach (var item in SectionController.GetItems())
                {
                    item.PropertyChanged += OnShellContentPropertyChanged;
                    _subscribedItems.Add(item);
                }

                return;
            }

            if (e.OldItems is not null)
            {
                foreach (ShellContent item in e.OldItems)
                {
                    item.PropertyChanged -= OnShellContentPropertyChanged;
                    _subscribedItems.Remove(item);
                }
            }

            if (e.NewItems is not null)
            {
                foreach (ShellContent item in e.NewItems)
                {
                    item.PropertyChanged += OnShellContentPropertyChanged;
                    _subscribedItems.Add(item);
                }
            }
        }

        void OnItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            UpdateContentPropertyChangedSubscriptions(e);

            if (_adapter is null || _viewPager is null || _parentFragment is null || VirtualView is null || MauiContext is null)
            {
                return;
            }

            // When items go from 0 → N, we must create a fresh adapter because
            // FragmentStateAdapter saves internal fragment state when items are removed.
            // Reusing the same adapter with new items that have matching IDs triggers
            // "Expected the adapter to be 'fresh' while restoring state" crash.
            var previousCount = _adapter.ItemCount;
            _adapter.OnItemsCollectionChanged();
            var newCount = _adapter.ItemCount;

            if (previousCount == 0 && newCount > 0)
            {
                // Replace with a fresh adapter to avoid stale state restoration
                _viewPager?.Adapter = null;

                _adapter = new ShellContentFragmentAdapter(VirtualView, _parentFragment, MauiContext.MakeScoped(fragmentManager: _parentFragment.ChildFragmentManager))
                {
                    Handler = this
                };
                _viewPager?.Adapter = _adapter;
                _viewPager?.SaveEnabled = false;

                // Refresh TabbedViewManager's mediator for the new adapter
                _tabbedViewManager?.RefreshTabs();
            }
            else
            {
                SafeNotifyDataSetChanged();
            }

            // Update OffscreenPageLimit for new visible count
            var visibleCount = SectionController.GetItems().Count;
            _viewPager?.OffscreenPageLimit = Math.Max(visibleCount, 1);

            SetupTabbedViewManager();
            UpdateTabLayoutVisibility();
            UpdateViewPagerUserInput();
        }

        /// <summary>
        /// Maps Title property changes. Both ShellContent.Title and ShellSection.Title resolve
        /// to "Title", so this single handler updates top tabs (ShellContent titles) and
        /// notifies the parent ShellItemHandler to update the bottom tab title.
        /// </summary>
        static void MapTitle(ShellSectionHandler handler, ShellSection section)
        {
            if (handler.IsConnectingHandler())
            {
                // On initial load, SetupBottomNavigationView already populates tab titles.
                // Skip redundant mapping during handler connection.
                return;
            }

            // Update top tab titles (ShellContent titles in TabLayout)
            UpdateTabTitle(handler, section);

            // Update bottom tab title (ShellSection title in BottomNavigationView)
            var shellItem = section?.FindParentOfType<ShellItem>();
            if (shellItem?.Handler is ShellItemHandler itemHandler)
            {
                itemHandler.UpdateBottomTabTitle(section);
            }
        }

        /// <summary>
        /// Maps Icon property changes. Notifies the parent ShellItemHandler to update
        /// the bottom tab icon for this section.
        /// </summary>
        static void MapIcon(ShellSectionHandler handler, ShellSection section)
        {
            if (handler.IsConnectingHandler())
            {
                // On initial load, SetupBottomNavigationView already populates tab icons.
                // Skip redundant mapping during handler connection.
                return;
            }

            var shellItem = section?.FindParentOfType<ShellItem>();
            if (shellItem?.Handler is ShellItemHandler itemHandler)
            {
                itemHandler.UpdateBottomTabIcon(section);
            }
        }

        /// <summary>
        /// Maps IsEnabled property changes. Notifies the parent ShellItemHandler to update
        /// the bottom tab enabled state for this section.
        /// </summary>
        static void MapIsEnabled(ShellSectionHandler handler, ShellSection section)
        {
            if (handler.IsConnectingHandler())
            {
                // On initial load, SetupBottomNavigationView already populates tab enabled state.
                // Skip redundant mapping during handler connection.
                return;
            }

            var shellItem = section?.FindParentOfType<ShellItem>();
            if (shellItem?.Handler is ShellItemHandler itemHandler)
            {
                itemHandler.UpdateBottomTabEnabled(section);
            }
        }

        /// <summary>
        /// Maps BadgeText, BadgeColor, BadgeTextColor property changes.
        /// Notifies the parent ShellItemHandler to update the bottom tab badge.
        /// </summary>
        static void MapBadge(ShellSectionHandler handler, ShellSection section)
        {
            if (handler.IsConnectingHandler())
            {
                return;
            }

            var shellItem = section?.FindParentOfType<ShellItem>();
            if (shellItem?.Handler is ShellItemHandler itemHandler)
            {
                itemHandler.UpdateBottomTabBadge(section);
            }
        }

        /// <summary>
        /// Updates all top tab titles from current visible ShellContent items.
        /// Called via mapper when a child ShellContent.Title changes — ShellContent.OnPropertyChanged
        /// propagates the change to the parent ShellSection handler via UpdateValue("Title").
        /// </summary>
        static void UpdateTabTitle(ShellSectionHandler handler, ShellSection section)
        {
            if (handler._contentTabLayout is null || section is null)
            {
                return;
            }

            var visibleItems = ((IShellSectionController)section).GetItems();
            for (int i = 0; i < visibleItems.Count; i++)
            {
                var tab = handler._contentTabLayout.GetTabAt(i);
                tab?.SetText(new Java.Lang.String(visibleItems[i].Title));
            }
        }

        /// <summary>
        /// Checks if this ShellSection is currently the active one in the Shell hierarchy.
        /// </summary>
        internal bool IsCurrentlyActiveSection()
        {
            if (VirtualView is null)
                return false;

            var shellItem = VirtualView.FindParentOfType<ShellItem>();
            if (shellItem is null || shellItem.CurrentItem != VirtualView)
                return false;

            var shell = shellItem.FindParentOfType<Shell>();
            if (shell is null || shell.CurrentItem != shellItem)
                return false;

            return true;
        }

        #region IAppearanceObserver - TabLayout Appearance Only

        void ReapplyTopTabsAppearance()
        {
            if (RuntimeFeature.UseMauiAndroidSystemBarBackgrounds &&
                VirtualView is { } section &&
                _registeredShell is { } shell &&
                _contentTabLayout is { IsShown: true } tabLayout &&
                IsCurrentlyActiveSection())
            {
                var appearance = shell.GetAppearanceForPivot(section);
                if (appearance?.Background is { } background && !Brush.IsNullOrEmpty(background))
                {
                    // Reattachment should not replace the shared app bar brush with the tab color.
                    AndroidSystemChrome.UpdateTopChrome(tabLayout, background);
                }
                else
                {
                    ((IAppearanceObserver)this).OnAppearanceChanged(appearance);
                }
            }
        }

        /// <summary>
        /// Called when Shell appearance changes.
        /// ONLY updates TabLayout appearance.
        /// Toolbar appearance is handled by ShellItemHandler.
        /// </summary>
        void IAppearanceObserver.OnAppearanceChanged(ShellAppearance appearance)
        {
            // A theme change can reach this observer after the TabLayout's Java peer has been disposed.
            if (_tabLayoutAppearanceTracker is not null && _contentTabLayout.IsAlive())
            {
                if (appearance is not null)
                {
                    _tabLayoutAppearanceTracker.SetAppearance(_contentTabLayout, appearance);
                }
                else
                {
                    _tabLayoutAppearanceTracker.ResetAppearance(_contentTabLayout);
                }
            }
        }

        #endregion

        internal bool ApplyPendingInsets() =>
            PlatformView is { } view && _insetsListener?.ApplyPendingInsets(view) == true;
    }

    internal sealed class ShellSectionInsetsListener : Java.Lang.Object, AView.IOnApplyWindowInsetsListener
    {
        global::Android.Graphics.Rect? _visibleRect;
        WindowInsets? _pendingInsets;

        internal bool ApplyPendingInsets(AView view)
        {
            if (_pendingInsets is { } insets && view.IsAttachedToWindow &&
                _visibleRect is { } visibleRect && view.GetGlobalVisibleRect(visibleRect))
            {
                // Replay the insets that reached this section before the pager draws it.
                // A window-wide request could run after the section has scrolled off again.
                _pendingInsets = null;
                view.DispatchApplyWindowInsets(insets);
                return true;
            }

            return false;
        }

        internal void Clear()
        {
            _pendingInsets = null;
            _visibleRect?.Dispose();
            _visibleRect = null;
        }

        public WindowInsets OnApplyWindowInsets(AView view, WindowInsets insets)
        {
            // Before API 30, consuming insets can prevent delivery to sibling sections.
            if (OperatingSystem.IsAndroidVersionAtLeast(30) &&
                view is { IsLaidOut: true, Parent: AView container } &&
                container.Parent is RecyclerView recyclerView &&
                recyclerView.Parent is ViewPager2 pager &&
                recyclerView.GetChildAdapterPosition(container) != pager.CurrentItem)
            {
                // Selection changes before the outgoing section finishes animating.
                _visibleRect ??= new global::Android.Graphics.Rect();
                if (!view.GetGlobalVisibleRect(_visibleRect))
                {
                    _pendingInsets = insets;
                    return WindowInsets.Consumed;
                }
            }

            _pendingInsets = null;
            return view.OnApplyWindowInsets(insets) ?? insets;
        }
    }

    #region ViewPager2 Support Classes

    /// <summary>
    /// FragmentStateAdapter for managing ShellContent fragments in ViewPager2
    /// </summary>
    internal class ShellContentFragmentAdapter : FragmentStateAdapter
    {
        readonly ShellSection _shellSection;
        readonly IMauiContext _mauiContext;
        IList<ShellContent>? _visibleItems;
        long _itemIdCounter;
        readonly Dictionary<ShellContent, long> _contentIds = new Dictionary<ShellContent, long>();
        IShellSectionController SectionController => (IShellSectionController)_shellSection;

        public ShellContentFragmentAdapter(ShellSection shellSection, Fragment parentFragment, IMauiContext mauiContext)
            : base(parentFragment)
        {
            _shellSection = shellSection;
            _mauiContext = mauiContext;
            _visibleItems = SectionController.GetItems();
        }

        public override int ItemCount => _visibleItems?.Count ?? 0;

        public ShellSectionHandler? Handler { get; set; }

        /// <summary>
        /// Refreshes the visible items list. Called when items collection changes (add/remove/visibility).
        /// Removes stale IDs for items no longer present so ContainsItem returns false,
        /// causing FragmentStateAdapter to remove their fragments.
        /// </summary>
        public void OnItemsCollectionChanged()
        {
            var newItems = SectionController.GetItems();

            // Remove IDs for items that are no longer visible
            var toRemove = new List<ShellContent>();
            foreach (var kvp in _contentIds)
            {
                if (!newItems.Contains(kvp.Key))
                    toRemove.Add(kvp.Key);
            }
            foreach (var item in toRemove)
                _contentIds.Remove(item);

            _visibleItems = newItems;
        }

        internal void InvalidateShellContent(ShellContent shellContent)
        {
            if (_visibleItems is null || !_visibleItems.Contains(shellContent))
            {
                return;
            }

            _contentIds.Remove(shellContent);
        }

        public override Fragment CreateFragment(int position)
        {
            if (_visibleItems is null || position >= _visibleItems.Count)
            {
                return null!;
            }

            var shellContent = _visibleItems[position];
            return new ShellContentNavigationFragment(shellContent, _mauiContext, Handler);
        }

        /// <summary>
        /// Returns a stable ID for each ShellContent. Uses an incrementing counter
        /// with a dictionary to avoid hash collisions (GetHashCode is not guaranteed unique).
        /// Same pattern as ShellSectionFragmentAdapter.GetItemId.
        /// </summary>
        public override long GetItemId(int position)
        {
            if (_visibleItems is null || position >= _visibleItems.Count)
            {
                return -1;
            }
            var content = _visibleItems[position];
            if (!_contentIds.TryGetValue(content, out var id))
            {
                id = ++_itemIdCounter;
                _contentIds[content] = id;
            }
            return id;
        }

        public override bool ContainsItem(long itemId)
        {
            if (_visibleItems is null)
            {
                return false;
            }
            foreach (var kvp in _contentIds)
            {
                if (kvp.Value == itemId && _visibleItems.Contains(kvp.Key))
                    return true;
            }
            return false;
        }
    }

    /// <summary>
    /// ViewPager2 page change callback to update toolbar when swiping between content tabs.
    /// </summary>
    internal class ViewPagerPageChangeCallback : ViewPager2.OnPageChangeCallback
    {
        readonly ShellSectionHandler _handler;
        bool _selecting; // Matches legacy ShellSectionRenderer._selecting — prevents re-entrant OnPageSelected during cancel revert
        public ViewPagerPageChangeCallback(ShellSectionHandler handler)
        {
            _handler = handler;
        }

        public override void OnPageSelected(int position)
        {
            base.OnPageSelected(position);

            if (_selecting)
            {
                return;
            }

            // Close any active action modes (e.g., ListView context menus) from the previous page.
            // OffscreenPageLimit keeps all fragment views attached, so OnDetachedFromWindow never
            // fires on ListViews. OnPageSelected is the reliable hook for page changes.
            ShellContentNavigationFragment.CloseActiveActionModes(_handler.PlatformView);

            var virtualView = _handler.VirtualView;

            if (virtualView is null)
            {
                return;
            }

            var visibleItems = ((IShellSectionController)virtualView).GetItems();

            if (position >= visibleItems.Count)
            {
                return;
            }

            // Only update toolbar if this section is currently active
            if (!_handler.IsCurrentlyActiveSection())
            {
                return;
            }

            var newCurrentItem = visibleItems[position];

            // Skip if already on this content (e.g. programmatic GoToAsync set CurrentItem
            // before VP2 moved, or MapCurrentItem drove VP2 to the correct position).
            if (newCurrentItem == virtualView.CurrentItem)
            {
                return;
            }

            // This is the single authority for ShellContent navigation proposals.
            // The ShellSectionTabbedViewAdapter.CurrentTab setter is intentionally a no-op
            // to avoid double Shell.Navigating events on tab tap (TabSelected + OnPageSelected
            // both fire for the same user action via TabLayoutMediator).
            var shell = virtualView.FindParentOfType<Shell>();
            if (shell is not null)
            {
                var shellSection = virtualView;
                var shellItem = shellSection.Parent as ShellItem;
                var stack = shellSection.Stack.ToList();
                bool accepted = ((IShellController)shell).ProposeNavigation(
                    ShellNavigationSource.ShellContentChanged,
                    shellItem, shellSection, newCurrentItem, stack, true);

                if (!accepted)
                {
                    // Navigation was cancelled — revert ViewPager2 and TabLayout.
                    // Matches legacy ShellSectionRenderer._selecting pattern: guard flag
                    // prevents re-entrant OnPageSelected during the deferred revert.
                    if (virtualView.CurrentItem is not null)
                    {
                        var currentPosition = visibleItems.IndexOf(virtualView.CurrentItem);

                        if (currentPosition >= 0)
                        {
                            _selecting = true;

                            _handler.ViewPager?.Post(() =>
                            {
                                _handler.ViewPager?.SetCurrentItem(currentPosition, false);

                                // Revert TabLayout indicator and text color state.
                                // SetScrollPosition forces a full visual state reset
                                // (including tab text colors that get stuck during swipe).
                                var tabLayout = _handler.ContentTabLayout;
                                if (tabLayout is not null && currentPosition < tabLayout.TabCount)
                                {
                                    tabLayout.SetScrollPosition(currentPosition, 0f, true);
                                    tabLayout.SelectTab(tabLayout.GetTabAt(currentPosition));
                                }

                                _selecting = false;
                            });
                        }
                    }
                    return;
                }
            }

            var page = ((IShellContentController)newCurrentItem).GetOrCreateContent();

            if (page is null)
            {
                return;
            }

            // Update toolbar title
            var toolbarTracker = _handler.ToolbarTracker;
            toolbarTracker?.Page = page;

            // Update CurrentItem
            virtualView.SetValueFromRenderer(ShellSection.CurrentItemProperty, newCurrentItem);

            // Trigger appearance update
            if (shell is not null)
            {
                ((IShellController)shell).AppearanceChanged(page, false);
            }
        }
    }

    /// <summary>
    /// TabLayout configuration strategy for ShellContent tabs
    /// </summary>
    internal class ShellTabConfigurationStrategy : Java.Lang.Object, TabLayoutMediator.ITabConfigurationStrategy
    {
        readonly ShellSection _shellSection;
        IShellSectionController SectionController => (IShellSectionController)_shellSection;

        public ShellTabConfigurationStrategy(ShellSection shellSection)
        {
            _shellSection = shellSection;
        }

        public void OnConfigureTab(TabLayout.Tab tab, int position)
        {
            var visibleItems = SectionController.GetItems();
            if (visibleItems is null || position >= visibleItems.Count)
                return;

            var shellContent = visibleItems[position];
            tab.SetText(shellContent.Title);
        }
    }

    #endregion ViewPager2 Support Classes

    /// <summary>
    /// Adapter that bridges ShellSectionHandler with IShellSectionRenderer interface.
    /// </summary>
    internal class ShellSectionHandlerAdapter : IShellSectionRenderer
    {
        readonly ShellSectionHandler _handler;
        ShellSectionWrapperFragment? _wrapperFragment;

        public ShellSectionHandlerAdapter(ShellSectionHandler handler, IMauiContext mauiContext)
        {
            _handler = handler ?? throw new ArgumentNullException(nameof(handler));
        }

        public Fragment Fragment
        {
            get
            {
                if (_wrapperFragment is null)
                {
                    _wrapperFragment = new ShellSectionWrapperFragment(_handler);
                }
                return _wrapperFragment;
            }
        }

        public ShellSection ShellSection
        {
            get => _handler.VirtualView;
            set
            {
                if (_handler.VirtualView != value)
                {
                    _handler.SetVirtualView(value);
                }
            }
        }

        // Required by IShellSectionRenderer → IShellObservableFragment interface.
        // The new handler architecture (ShellItemHandler) does not subscribe to this event;
        // it was only consumed by the old ShellItemRendererBase.HandleFragmentUpdate().
#pragma warning disable CS0067
        public event EventHandler? AnimationFinished;
#pragma warning restore CS0067

        public event EventHandler? Destroyed;

        public void Dispose()
        {
            Destroyed?.Invoke(this, EventArgs.Empty);

            // Disconnect the handler to unsubscribe from required events and clean up resources.
            ((IElementHandler)_handler).DisconnectHandler();

            // Do not dispose the wrapper fragment here; AndroidX FragmentManager still owns
            // it and will call OnDestroyView/OnDestroy on its own teardown schedule. Disposing
            // the managed wrapper early crashes native callbacks that run after this point.
            _wrapperFragment = null;
        }
    }

    /// <summary>
    /// StackNavigationManager subclass that delegates animation creation to the ShellSectionHandler,
    /// enabling custom page transition animations in Shell via protected virtual override.
    /// </summary>
    internal class ShellStackNavigationManager : StackNavigationManager
    {
        readonly ShellSectionHandler _handler;

        public ShellStackNavigationManager(IMauiContext mauiContext, ShellSectionHandler handler)
            : base(mauiContext)
        {
            _handler = handler;
        }

        public override AAnimation? OnCreateNavigationAnimation(
            Context context, bool isPopping, bool enter)
        {
            return _handler.InvokeOnCreateNavigationAnimation(context, isPopping, enter)
                ?? base.OnCreateNavigationAnimation(context, isPopping, enter);
        }
    }
}
