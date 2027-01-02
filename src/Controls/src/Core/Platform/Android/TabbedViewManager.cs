#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using AndroidX.CoordinatorLayout.Widget;
using AndroidX.Core.Content;
using AndroidX.Fragment.App;
using AndroidX.RecyclerView.Widget;
using AndroidX.ViewPager2.Widget;
using Google.Android.Material.AppBar;
using Google.Android.Material.BottomNavigation;
using Google.Android.Material.BottomSheet;
using Google.Android.Material.Navigation;
using Google.Android.Material.Tabs;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using AColor = Android.Graphics.Color;
using ADrawableCompat = AndroidX.Core.Graphics.Drawable.DrawableCompat;
using AView = Android.Views.View;
using Color = Microsoft.Maui.Graphics.Color;

namespace Microsoft.Maui.Controls.Handlers;

/// <summary>
/// Manages tabbed view UI on Android — handles ViewPager2, BottomNavigationView, TabLayout,
/// fragment placement, and tab appearance. Works against <see cref="ITabbedView"/> so it can be 
/// used by TabbedPageManager, ShellItemHandler (bottom tabs), and ShellSectionHandler (top tabs).
/// </summary>
internal class TabbedViewManager
{

    Fragment _tabLayoutFragment;
    ColorStateList _originalTabTextColors;
    ColorStateList _originalTabIconColors;
    Drawable _originalBottomNavigationViewBackground;
    Drawable _originalTabLayoutBackground;
    ColorStateList _newTabTextColors;
    ColorStateList _newTabIconColors;
    FragmentManager _fragmentManager;
    TabLayout _tabLayout;
    BottomNavigationView _bottomNavigationView;
    ViewPager2 _viewPager;
    int _previousTabIndex = -1;
    int[] _checkedStateSet = null;
    int[] _selectedStateSet = null;
    int[] _emptyStateSet = null;
    int _defaultARGBColor = Colors.Transparent.ToPlatform().ToArgb();
    AColor _defaultAndroidColor = Colors.Transparent.ToPlatform();
    readonly IMauiContext _context;
    readonly Listeners _listeners;
    protected ITabbedViewSource Element { get; set; }

    /// <summary>
    /// Gets or sets the TabLayout used for top tabs.
    /// Set this before calling <see cref="SetElement"/> to provide a pre-configured TabLayout.
    /// If not set, <see cref="SetElement"/> creates a default TabLayout for top tab placement.
    /// </summary>
    public TabLayout TabLayout
    {
        get => _tabLayout;
        set => _tabLayout = value;
    }

    public BottomNavigationView BottomNavigationView => _bottomNavigationView;
    public ViewPager2 ViewPager => _viewPager;
    int _tabplacementId;
    Brush _currentBarBackground;
    Color _currentBarItemColor;
    Color _currentBarTextColor;
    Color _currentBarSelectedItemColor;
    ColorStateList _currentBarTextColorStateList;
    bool _tabItemStyleLoaded;
    TabLayoutMediator _tabLayoutMediator;
    IDisposable _pendingTabAttachment;
    TabbedNavigationSidebar _sidebar;
    (ITabbedViewSource Element, Color Color)? _sidebarBackgroundColorReplay;
    ITabbedViewSource _sidebarForegroundReplay;
    HashSet<int> _deferredTabIconUpdates;
    Dictionary<TabLayout.Tab, object> _topTabIconRequests;
    bool _bottomMenuNeedsRefresh;
    AView _navigationLayout;
    bool _tabsVisible;

    internal bool IsSidebarVisible => _sidebar?.IsAttached == true;
    internal void UpdateSidebarTabVisible(int index, bool visible) => _sidebar?.UpdateVisible(index, visible);

    TabBarDisplayMode DisplayMode => Element?.Owner switch
    {
        TabbedPage page => page.TabBarDisplayMode,
        ShellItem item => Shell.GetEffectiveTabBarDisplayMode(item),
        _ => TabBarDisplayMode.Default
    };

    internal void UpdateTabBarDisplayMode()
    {
        if (_tabsVisible)
            SetTabLayout(replayDisplayModeMapping: false);
    }

    void OnNavigationLayoutChanged(object sender, AView.LayoutChangeEventArgs e)
    {
        if (_tabsVisible && DisplayMode == TabBarDisplayMode.Automatic &&
            e.Right - e.Left != e.OldRight - e.OldLeft &&
            IsSidebarWidth(e.Right - e.Left) != IsSidebarVisible)
            Element?.Owner?.Handler?.UpdateValue(nameof(TabbedPage.TabBarDisplayMode));
    }

    // Android's medium window size class begins at 600 density-independent pixels.
    bool IsSidebarWidth(int width) => width >= _context.Context.ToPixels(600);

    void SelectSidebarTab(int index)
    {
        var element = Element;
        if (element is null)
            return;

        if (index == element.CurrentTabIndex)
        {
            OnTabReselected?.Invoke(index);
            return;
        }

        element.CurrentTab = element.Tabs[index];
        if (!ReferenceEquals(Element, element))
            return;
        if (_managesViewPager)
            ScrollToCurrentTab();
        if (element.CurrentTabIndex == index)
            OnTabSelected?.Invoke(index);
    }

    internal void UpdateSidebarAppearance(bool updateBackground = true)
    {
        _sidebar?.UpdateForeground(
            IsBottomTabPlacement ? _bottomNavigationView?.ItemTextColor : _tabLayout?.TabTextColors,
            IsBottomTabPlacement ? _bottomNavigationView?.ItemIconTintList : _tabLayout?.TabIconTint);
        if (updateBackground)
            UpdateSidebarBackground();
    }

    void UpdateSidebarBackground() =>
        _sidebar?.UpdateBackground(IsBottomTabPlacement ? _bottomNavigationView?.Background : _tabLayout?.Background);

    /// <summary>
    /// Callback invoked when a tab is selected. The consumer (Shell, TabbedPageManager) 
    /// handles the actual navigation/selection.
    /// </summary>
    public Action<int> OnTabSelected { get; set; }

    /// <summary>
    /// Callback invoked when the ViewPager2 page changes (e.g., via swipe).
    /// </summary>
    public Action<int> OnPageSelected { get; set; }

    /// <summary>
    /// Callback invoked when the "More" overflow item is selected.
    /// </summary>
    public Action<int, BottomSheetDialog> OnMoreItemSelected { get; set; }

    /// <summary>
    /// Delegate for creating the ViewPager2 adapter. Consumers provide their own adapter 
    /// (e.g., MultiPageFragmentStateAdapter for TabbedPage, ShellSectionFragmentAdapter for Shell).
    /// </summary>
    public Func<FragmentManager, IMauiContext, RecyclerView.Adapter> CreateAdapter { get; set; }

    /// <summary>
    /// Callback invoked when an already-selected tab is tapped again. Consumers can use this
    /// to implement scroll-to-top or refresh behavior (matching legacy Shell OnTabReselected).
    /// </summary>
    public Action<int> OnTabReselected { get; set; }

    internal Func<bool> ShouldReselectMoreTab { get; set; }

    /// <summary>
    /// Delegate for creating a custom "More" bottom sheet when 5+ tabs overflow.
    /// Receives the select callback and tab items list; returns the configured BottomSheetDialog.
    /// If null, the default BottomNavigationViewUtils.CreateMoreBottomSheet is used.
    /// </summary>
    public Func<Action<int, BottomSheetDialog>, List<(string title, ImageSource icon, bool tabEnabled)>, BottomSheetDialog> CreateMoreBottomSheet { get; set; }

    protected NavigationRootManager NavigationRootManager { get; }
    public static bool IsDarkTheme => (Application.Current?.RequestedTheme ?? AppInfo.RequestedTheme) == AppTheme.Dark;

    #region Static Factory Methods

    static BottomNavigationView CreateBottomNavigationView(
        Context context,
        int defStyleAttr = 0,
        ViewGroup.LayoutParams layoutParams = null)
    {
        var bottomNav = defStyleAttr != 0
            ? new BottomNavigationView(context, null, defStyleAttr)
            : new BottomNavigationView(context);

        bottomNav.LayoutParameters = layoutParams ?? new ViewGroup.LayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.WrapContent);
        bottomNav.LabelVisibilityMode = Google.Android.Material.BottomNavigation.LabelVisibilityMode.LabelVisibilityLabeled;

        return bottomNav;
    }

    static ViewPager2 CreateViewPager2(
        Context context,
        ViewGroup.LayoutParams layoutParams = null)
    {
        return new ViewPager2(context)
        {
            OverScrollMode = OverScrollMode.Never,
            LayoutParameters = layoutParams ?? new ViewGroup.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.MatchParent)
        };
    }

    static int GetDefaultColorFromTheme(Context context)
    {
        if (context?.Theme is null)
        {
            return IsDarkTheme ? unchecked((int)0xB3FFFFFF) : unchecked((int)0x99000000);
        }

        var styledAttributes = context.Theme.ObtainStyledAttributes(
            null,
            Resource.Styleable.NavigationBarView,
            Resource.Attribute.bottomNavigationStyle,
            0);

        try
        {
            var defaultColors = styledAttributes.GetColorStateList(
                Resource.Styleable.NavigationBarView_itemIconTint);

            if (defaultColors is not null)
            {
                return defaultColors.DefaultColor;
            }

            if (IsDarkTheme)
            {
                return AndroidX.Core.Graphics.ColorUtils.SetAlphaComponent(
                    ContextCompat.GetColor(context, Resource.Color.primary_dark_material_light),
                    153);
            }
            else
            {
                return AndroidX.Core.Graphics.ColorUtils.SetAlphaComponent(
                    ContextCompat.GetColor(context, Resource.Color.primary_dark_material_dark),
                    153);
            }
        }
        finally
        {
            styledAttributes.Recycle();
        }
    }

    #endregion

    // When false, TabbedViewManager does not control the ViewPager2 adapter, position,
    // offscreen limit, or swipe paging. Used by Shell handlers that manage their own VP2.
    readonly bool _managesViewPager;

    public TabbedViewManager(IMauiContext context)
    {
        _context = context;
        _listeners = new Listeners(this);
        _managesViewPager = true;
        _viewPager = CreateViewPager2(context.Context);

        _viewPager.RegisterOnPageChangeCallback(_listeners);
    }

    /// <summary>
    /// Creates a TabbedViewManager that uses an external ViewPager2.
    /// The consumer manages the VP2 adapter, position, and lifecycle.
    /// TabbedViewManager manages BNV/TabLayout creation, fragment placement, and tab appearance.
    /// The VP2 reference is used for TabLayoutMediator (top tabs) only.
    /// </summary>
    public TabbedViewManager(IMauiContext context, ViewPager2 externalViewPager)
    {
        _context = context;
        _listeners = new Listeners(this);
        _viewPager = externalViewPager;
        _managesViewPager = false;
        // Do NOT register page change callback — consumer manages VP2 callbacks
    }

    internal IMauiContext MauiContext => _context;
    protected FragmentManager FragmentManager => _fragmentManager ??= _context.GetFragmentManager();
    public bool IsBottomTabPlacement => Element?.TabBarPlacement == TabBarPlacement.Bottom;

    internal Action OnTopTabsAttached { get; init; }

    public Color BarItemColor => Element?.UnselectedTabColor;

    public Color BarSelectedItemColor => Element?.SelectedTabColor;

    public virtual void SetElement(ITabbedViewSource tabbedView)
    {
        if (Element is not null)
        {
            Element.TabsChanged -= OnTabsCollectionChanged;
            RemoveTabs();
            if (_navigationLayout is not null)
            {
                _navigationLayout.LayoutChange -= OnNavigationLayoutChanged;
                _navigationLayout = null;
            }
            _sidebar?.Dispose();
            _sidebar = null;
            _context.GetNavigationRootManager().RootViewChanged -= RootViewChanged;

            if (_currentBarBackground is GradientBrush currentGradientBrush)
            {
                if (ReferenceEquals(currentGradientBrush.Parent, Element.Owner))
                {
                    currentGradientBrush.Parent = null;
                }

                currentGradientBrush.InvalidateGradientBrushRequested -= OnBarBackgroundChanged;
            }
            _currentBarBackground = null;

            // Detach TabLayoutMediator and remove tab listener during full cleanup only.
            // This prevents stale callbacks after the handler is disconnected.
            // Must NOT be in RemoveTabs() because that's also called during runtime
            // tab hide/show (e.g., navigation push hides top tabs).
            _tabLayoutMediator?.Detach();
            _tabLayoutMediator = null;

            if (_tabLayout is not null)
            {
#pragma warning disable CS0618 // Type or member is obsolete
                _tabLayout.RemoveOnTabSelectedListener(_listeners);
#pragma warning restore CS0618 // Type or member is obsolete
            }

            if (_managesViewPager)
            {
                _viewPager.UnregisterOnPageChangeCallback(_listeners);
                if (_viewPager.Adapter is MultiPageFragmentStateAdapter<Page> oldAdapter)
                {
                    // Treat the adapter as empty before detaching it so pending ViewPager
                    // layouts cannot recreate fragments while teardown is in progress.
                    oldAdapter.BeginTeardown();
                    _viewPager.Adapter = null;
                    oldAdapter.Dispose();
                }
                else
                {
                    _viewPager.Adapter = null;
                }
            }
        }

        _deferredTabIconUpdates = null;
        _topTabIconRequests?.Clear();
        _bottomMenuNeedsRefresh = false;
        Element = tabbedView;

        if (Element is not null)
        {
            // Let consumer provide the ViewPager2 adapter (only when managing VP2)
            if (_managesViewPager && CreateAdapter is not null)
            {
                _viewPager.Adapter = CreateAdapter(FragmentManager, _context);
            }

            if (IsBottomTabPlacement)
            {
                // Shell uses this style for its active indicator, while TabbedPage needs it
                // under Material 3 so clearing MAUI colors can restore the native appearance.
                int styleAttr = !_managesViewPager || RuntimeFeature.IsMaterial3Enabled
                    ? Resource.Attribute.bottomNavigationViewStyle
                    : 0;
                _bottomNavigationView = CreateBottomNavigationView(
                    _context.Context,
                    styleAttr,
                    new CoordinatorLayout.LayoutParams(AppBarLayout.LayoutParams.MatchParent, AppBarLayout.LayoutParams.WrapContent)
                    {
                        Gravity = (int)GravityFlags.Bottom
                    });

                if (RuntimeFeature.IsMaterial3Enabled)
                {
                    _originalBottomNavigationViewBackground = _bottomNavigationView.Background;
                }
            }
            else
            {
                if (_tabLayout is null)
                {
                    _tabLayout = new TabLayout(_context.Context)
                    {
                        TabMode = TabLayout.ModeFixed,
                        TabGravity = TabLayout.GravityFill,
                        LayoutParameters = new AppBarLayout.LayoutParams(AppBarLayout.LayoutParams.MatchParent, AppBarLayout.LayoutParams.WrapContent)
                    };

                    if (RuntimeFeature.IsMaterial3Enabled)
                    {
                        _originalTabLayoutBackground = _tabLayout.Background;
                    }
                }
            }

            OnTabsCollectionChanged(null, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));

            if (_managesViewPager)
            {
                ScrollToCurrentTab();
            }

            if (Element.CurrentTab is not null)
            {
                _previousTabIndex = Element.CurrentTabIndex;
            }

            // ShellItemHandler forwards changes after updating its pager adapter.
            if (Element.Owner is not ShellItem)
                Element.TabsChanged += OnTabsCollectionChanged;

            if (_managesViewPager)
            {
                // Unregister first to ensure single registration.
                _viewPager.UnregisterOnPageChangeCallback(_listeners);
                _viewPager.RegisterOnPageChangeCallback(_listeners);
                SetTabLayout();
            }
        }
    }

    public void RemoveTabs()
    {
        _tabsVisible = false;
        _sidebar?.Detach();
        _pendingTabAttachment?.Dispose();
        _pendingTabAttachment = null;

        if (_tabLayoutFragment is not null)
        {
            var fragment = _tabLayoutFragment;
            _tabLayoutFragment = null;

            var fragmentManager =
                _context
                    .GetNavigationRootManager()
                    .FragmentManager;

            if (!fragmentManager.IsDestroyed(_context?.Context))
            {
                SetContentBottomMargin(0);

                if (_context?.Context is Context c)
                {
                    // This fragment has been retired even if the next layout uses a different container.
                    fragmentManager.RunOrWaitForResume(c, fm =>
                    {
                        fm
                            .BeginTransaction()
                            .Remove(fragment)
                            .SetReorderingAllowed(true)
                            .Commit();
                    });
                }
            }

            _tabplacementId = 0;
        }
    }

    protected virtual void RootViewChanged(object sender, EventArgs e)
    {
        if (sender is NavigationRootManager rootManager)
        {
            rootManager.RootViewChanged -= RootViewChanged;
            SetTabLayout();
        }
    }

    public void SetTabLayout() => SetTabLayout(replayDisplayModeMapping: true);

    void SetTabLayout(bool replayDisplayModeMapping)
    {
        _tabsVisible = true;

        int id;
        var rootManager = _context.GetNavigationRootManager();

        _tabItemStyleLoaded = false;

        if (rootManager.RootView is null)
        {
            rootManager.RootViewChanged += RootViewChanged;
            return;
        }

        var navigationLayout = rootManager.RootView.FindViewById(Resource.Id.navigation_layout);
        if (!ReferenceEquals(_navigationLayout, navigationLayout))
        {
            if (_navigationLayout is not null)
                _navigationLayout.LayoutChange -= OnNavigationLayoutChanged;
            _navigationLayout = navigationLayout;
            if (_navigationLayout is not null)
                _navigationLayout.LayoutChange += OnNavigationLayoutChanged;
        }

        var mode = DisplayMode;
        bool useSidebar = mode == TabBarDisplayMode.Sidebar ||
            (mode == TabBarDisplayMode.Automatic && IsSidebarWidth(_navigationLayout?.Width ?? 0));
        if (useSidebar)
        {
            if (_sidebar?.IsAttached != true)
            {
                RemoveTabs();
                _tabsVisible = true;
                SetContentBottomMargin(0);
                var sidebar = _sidebar ??= new TabbedNavigationSidebar(_context, () => Element, SelectSidebarTab);
                DeferPendingTabIcons();
                var sidebarElement = Element;
                var owner = sidebarElement?.Owner;
                var handler = owner?.Handler;
                bool deferReplay = owner is TabbedPage && handler is { PlatformView: null };
                sidebar.Attach(rootManager.RootView, deferReplay ? () => ReplaySidebarMappings(true) : null);
                UpdateSidebarAppearance();
                if (!deferReplay)
                    ReplaySidebarMappings(replayDisplayModeMapping);

                void ReplaySidebarMappings(bool replayMode)
                {
                    if (sidebarElement is null || handler?.PlatformView is null)
                        return;

                    if (owner is TabbedPage)
                    {
                        ReplayAppearance(nameof(TabbedPage.BarBackgroundColor), preserveTabBackground: true);
                        ReplayAppearance(nameof(TabbedPage.BarBackground));
                        ReplayAppearance(nameof(TabbedPage.BarTextColor), preserveTabForeground: true);
                        ReplayAppearance(nameof(TabbedPage.SelectedTabColor), preserveTabForeground: true);
                        ReplayAppearance(nameof(TabbedPage.UnselectedTabColor), preserveTabForeground: true);
                    }
                    if (replayMode)
                        ReplayAppearance(nameof(TabbedPage.TabBarDisplayMode));

                    void ReplayAppearance(string property, bool preserveTabBackground = false, bool preserveTabForeground = false)
                    {
                        if (ReferenceEquals(sidebar, _sidebar) && sidebar.IsAttached &&
                            ReferenceEquals(sidebarElement, Element) && ReferenceEquals(handler, owner?.Handler) &&
                            handler.PlatformView is not null)
                        {
                            if (!preserveTabBackground && !preserveTabForeground)
                            {
                                handler.UpdateValue(property);
                                return;
                            }

                            // Replay app mappings for the new sidebar without repainting the retained tab bar.
                            var previousBackgroundReplay = _sidebarBackgroundColorReplay;
                            var previousForegroundReplay = _sidebarForegroundReplay;
                            if (preserveTabBackground)
                                _sidebarBackgroundColorReplay = (sidebarElement, sidebarElement.BarBackgroundColor);
                            if (preserveTabForeground)
                                _sidebarForegroundReplay = sidebarElement;
                            try
                            {
                                handler.UpdateValue(property);
                            }
                            finally
                            {
                                _sidebarBackgroundColorReplay = previousBackgroundReplay;
                                _sidebarForegroundReplay = previousForegroundReplay;
                            }
                        }
                    }
                }
            }
            return;
        }

        var elementBeforeDetach = Element;
        _sidebar?.Detach();
        if (!ReferenceEquals(Element, elementBeforeDetach) || !_tabsVisible || IsSidebarVisible)
            return;

        _pendingTabAttachment?.Dispose();
        _pendingTabAttachment = null;

        if (_bottomMenuNeedsRefresh && Element is { } bottomElement)
        {
            _bottomMenuNeedsRefresh = false;
            _deferredTabIconUpdates = null;
            SetupBottomNavigationView();
            if (!ReferenceEquals(Element, bottomElement) || !_tabsVisible || IsSidebarVisible)
                return;
        }

        if (_deferredTabIconUpdates is { } deferred && Element is { } element)
        {
            _deferredTabIconUpdates = null;
            foreach (int index in deferred)
            {
                UpdateTabIcon(index);
                if (!ReferenceEquals(Element, element))
                    return;
                if (!_tabsVisible || IsSidebarVisible)
                {
                    if (_deferredTabIconUpdates is { } pending)
                        deferred.UnionWith(pending);
                    _deferredTabIconUpdates = deferred;
                    return;
                }
            }
        }

        if (IsBottomTabPlacement)
        {
            id = Resource.Id.navigationlayout_bottomtabs;

            if (_tabplacementId == id)
            {
                return;
            }

            SetContentBottomMargin(RuntimeFeature.IsMaterial3Enabled
                ? _context.Context.Resources.GetDimensionPixelSize(Resource.Dimension.m3_bottom_nav_min_height)
                : _context.Context.Resources.GetDimensionPixelSize(Resource.Dimension.design_bottom_navigation_height));
        }
        else
        {
            id = Resource.Id.navigationlayout_toptabs;

            if (_tabplacementId == id)
            {
                return;
            }

            SetContentBottomMargin(0);
        }

        if (_context?.Context is Context c)
        {
            _pendingTabAttachment =
                rootManager
                    .FragmentManager
                    .RunOrWaitForResume(c, fm =>
                    {
                        if (IsBottomTabPlacement)
                        {
                            // Detach from old parent before wrapping in new ViewFragment.
                            // During clear+recreate, the old ViewFragment removal may not have
                            // completed yet, so the view still has a parent — causing
                            // "The specified child already has a parent" crash.
                            if (BottomNavigationView?.Parent is ViewGroup bnvParent)
                            {
                                bnvParent.RemoveView(BottomNavigationView);
                            }

                            _tabLayoutFragment = new ViewFragment(BottomNavigationView);
                        }
                        else
                        {
                            if (TabLayout?.Parent is ViewGroup tabParent)
                            {
                                tabParent.RemoveView(TabLayout);
                            }

                            _tabLayoutFragment = new ViewFragment(TabLayout);
                        }

                        _tabplacementId = id;

                        var transaction = fm
                            .BeginTransactionEx()
                            .ReplaceEx(id, _tabLayoutFragment)
                            .SetReorderingAllowed(true);

                        if (!IsBottomTabPlacement)
                        {
                            transaction.RunOnCommit(new Java.Lang.Runnable(OnTopTabsAttached ?? UpdateSystemChrome));
                        }

                        transaction.Commit();
                    });
        }
    }

    public void SetContentBottomMargin(int bottomMargin)
    {
        var rootManager = _context.GetNavigationRootManager();
        var layoutContent = rootManager.RootView?.FindViewById(Resource.Id.navigationlayout_content);

        if (layoutContent is not null && layoutContent.LayoutParameters is ViewGroup.MarginLayoutParams cl)
        {
            cl.BottomMargin = bottomMargin;
        }
    }

    protected virtual void OnTabsCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        var element = Element;
        if (element is null)
            return;

        _sidebar?.Refresh(e);
        if (!ReferenceEquals(Element, element))
            return;

        if (IsBottomTabPlacement)
        {
            BottomNavigationView bottomNavigationView = _bottomNavigationView;

            if (_managesViewPager)
            {
                NotifyDataSetChanged();
            }

            if (!ReferenceEquals(Element, element))
                return;

            if (Element.Tabs.Count == 0)
            {
                _bottomMenuNeedsRefresh = false;
                bottomNavigationView.Menu.Clear();
                _bottomNavigationView?.SetOnItemSelectedListener(null);
                _bottomNavigationView?.SetOnItemReselectedListener(null);
            }
            else
            {
                SetupBottomNavigationView();
            }
        }
        else
        {
            TabLayout tabs = _tabLayout;
            _topTabIconRequests?.Clear();

            if (_managesViewPager)
            {
                NotifyDataSetChanged();
            }

            if (Element.Tabs.Count == 0)
            {
                tabs.RemoveAllTabs();
                tabs.SetupWithViewPager(null);
                _tabLayoutMediator?.Detach();
                _tabLayoutMediator = null;
            }
            else
            {
                if (_tabLayoutMediator is null && _viewPager is not null)
                {
                    _tabLayoutMediator = new TabLayoutMediator(tabs, _viewPager, _listeners);
                    _tabLayoutMediator.Attach();
                }

                if (IsSidebarVisible)
                {
                    var deferred = _deferredTabIconUpdates ??= new();
                    int count = element.Tabs.Count;
                    for (int i = 0; i < count; i++)
                        deferred.Add(i);
                }
                else
                {
                    UpdateTabIcons();
                }
#pragma warning disable CS0618 // Type or member is obsolete
                tabs.RemoveOnTabSelectedListener(_listeners);
                tabs.AddOnTabSelectedListener(_listeners);
#pragma warning restore CS0618 // Type or member is obsolete
            }
        }

    }

    internal void NotifyDataSetChanged()
    {
        if (!_managesViewPager)
        {
            return;
        }

        var adapter = _viewPager?.Adapter;

        if (adapter is not null)
        {
            var currentIndex = Element.CurrentTabIndex;

            if (_viewPager.CurrentItem != currentIndex && currentIndex < Element.Tabs.Count && currentIndex >= 0)
            {
                _viewPager.SetCurrentItem(currentIndex, false);
            }

            adapter.NotifyDataSetChanged();
        }
    }

    /// <summary>
    /// Programmatically updates the selected tab in the BNV or TabLayout.
    /// Used by Shell handlers when switching sections/contents programmatically.
    /// </summary>
    public void SetSelectedTab(int index)
    {
        _sidebar?.SetSelectedTab(index);
        if (IsBottomTabPlacement)
        {
            if (_bottomNavigationView is not null && index >= 0)
            {
                // Use SetChecked (not SelectedItemId) to update the visual highlight
                // without triggering OnNavigationItemSelected. This matches the legacy
                // ShellItemRenderer pattern.
                var menu = _bottomNavigationView.Menu;
                if (menu is not null && menu.Size() > 0)
                {
                    var clampedIndex = Math.Min(index, menu.Size() - 1);
                    menu.GetItem(clampedIndex)?.SetChecked(true);
                }
            }
        }
        else if (_tabLayout is not null && index >= 0 && index < _tabLayout.TabCount)
        {
            _tabLayout.SelectTab(_tabLayout.GetTabAt(index));
        }
    }

    /// <summary>
    /// Refreshes tab items from the <see cref="ITabbedViewSource.Tabs"/> collection.
    /// Use only for structural changes (add/remove tabs). For individual property changes,
    /// use <see cref="UpdateTabTitle"/>, <see cref="UpdateTabIcon"/>, or <see cref="UpdateTabEnabled"/>.
    /// </summary>
    public void RefreshTabs(NotifyCollectionChangedEventArgs change = null)
    {
        OnTabsCollectionChanged(null, change ?? new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    /// <summary>
    /// Updates the title of a specific tab in-place without rebuilding the menu.
    /// Matches the approach used by the old ShellItemRenderer and TabbedPageRenderer.
    /// </summary>
    public void UpdateTabTitle(int index, string title)
    {
        if (Element is null || index < 0 || index >= Element.Tabs.Count)
        {
            return;
        }

        _sidebar?.UpdateTitle(index, title);
        if (IsBottomTabPlacement)
        {
            if (_bottomNavigationView is null)
            {
                return;
            }

            var menuItem = _bottomNavigationView.Menu.FindItem(index);
            if (menuItem is not null)
            {
                BottomNavigationViewUtils.SetMenuItemTitle(menuItem, title);
            }
        }
        else
        {
            if (_tabLayout is null)
            {
                return;
            }

            var tab = _tabLayout.GetTabAt(index);
            tab?.SetText(title);
        }
    }

    /// <summary>
    /// Updates the icon of a specific tab in-place without rebuilding the menu.
    /// </summary>
    public void UpdateTabIcon(int index)
    {
        var element = Element;
        if (element is null || index < 0)
        {
            return;
        }

        var tabs = element.Tabs;
        if (index >= tabs.Count)
            return;

        if (_sidebar is { IsAttached: true } sidebar)
        {
            (_deferredTabIconUpdates ??= new()).Add(index);
            sidebar.UpdateIcon(index);
            return;
        }

        var tab = tabs[index];

        if (IsBottomTabPlacement)
        {
            if (_bottomNavigationView is null)
            {
                return;
            }

            var menuItem = _bottomNavigationView.Menu.FindItem(index);
            if (menuItem is not null)
            {
                LoadBottomNavIconAsync(menuItem, tab);
            }
        }
        else
        {
            if (_tabLayout is null)
            {
                return;
            }

            var tabLayoutTab = _tabLayout.GetTabAt(index);
            if (tabLayoutTab is not null)
            {
                SetTabIconImageSource(tab, tabLayoutTab);
            }
        }
    }

    /// <summary>
    /// Updates the enabled state of a specific tab in-place without rebuilding the menu.
    /// </summary>
    public void UpdateTabEnabled(int index, bool enabled)
    {
        if (Element is null || index < 0 || index >= Element.Tabs.Count)
        {
            return;
        }

        _sidebar?.UpdateEnabled(index, enabled);
        if (IsBottomTabPlacement)
        {
            if (_bottomNavigationView is null)
            {
                return;
            }

            var menuItem = _bottomNavigationView.Menu.FindItem(index);
            menuItem?.SetEnabled(enabled);
        }
    }

    protected virtual void TabSelected(TabLayout.Tab tab)
    {
        if (Element is null)
        {
            return;
        }

        int selectedIndex = tab.Position;

        if (Element.Tabs.Count > selectedIndex && selectedIndex >= 0)
        {
            Element.CurrentTab = Element.Tabs[selectedIndex];
        }

        SetIconColorFilter(selectedIndex, tab, true);

        OnTabSelected?.Invoke(selectedIndex);
    }

    internal void ScrollToCurrentTab()
    {
        _sidebar?.SetSelectedTab(Element?.CurrentTabIndex ?? -1);
        if (!_managesViewPager || Element?.CurrentTab is null)
        {
            return;
        }

        var currentIndex = Element.CurrentTabIndex;

        if (currentIndex >= 0)
        {
            _viewPager.SetCurrentItem(currentIndex, Element.IsSmoothScrollEnabled);
        }
    }

    internal void UpdateOffscreenPageLimit()
    {
        if (!_managesViewPager)
        {
            return;
        }

        _viewPager.OffscreenPageLimit = Element.OffscreenPageLimit;
    }

    internal void UpdateSwipePaging()
    {
        if (!_managesViewPager)
        {
            return;
        }

        _viewPager.UserInputEnabled = Element.IsSwipePagingEnabled;
    }

    List<(string title, ImageSource icon, bool tabEnabled)> CreateTabList()
    {
        var items = new List<(string title, ImageSource icon, bool tabEnabled)>();

        for (int i = 0; i < Element.Tabs.Count; i++)
        {
            var tab = Element.Tabs[i];
            // ITab.Icon is IImageSource; convert to ImageSource if possible for BottomNavigationViewUtils
            var icon = tab.Icon as ImageSource;
            // Fallback for null/whitespace Title to avoid a blank bottom tab label.
            var title = !string.IsNullOrWhiteSpace(tab.Title) ? tab.Title : $"Tab {i + 1}";
            items.Add((title, icon, tab.IsEnabled));
        }

        return items;
    }

    internal virtual void SetupBottomNavigationView()
    {
        if (_bottomNavigationView is not { } bottomNavigationView || Element is not { } element)
        {
            return;
        }

        if (IsSidebarVisible)
        {
            _bottomMenuNeedsRefresh = true;
            return;
        }

        var menu = bottomNavigationView.Menu;

        var tabs = element.Tabs;
        if (tabs is null || tabs.Count == 0)
        {
            menu.Clear();
            bottomNavigationView.SetOnItemSelectedListener(null);
            bottomNavigationView.SetOnItemReselectedListener(null);
            return;
        }

        // Hide bottom navigation if only one tab — but only for Shell.
        // TabbedPage has historically shown the tab bar even with a single tab.
        if (tabs.Count == 1 && element.Owner is not TabbedPage)
        {
            bottomNavigationView.Visibility = ViewStates.Gone;
            return;
        }

        bottomNavigationView.Visibility = ViewStates.Visible;

        // Use BottomNavigationViewUtils.SetupMenu which does incremental in-place updates
        // (reuses existing IMenuItem objects at unchanged positions, preserving identity).
        // This matches the renderer's ShellItemRenderer.SetupMenu behavior and avoids
        // menu.Clear() which destroys all IMenuItem references on every tab add/remove.
        var items = CreateTabList();

        var currentIndex = element.CurrentTabIndex;
        BottomNavigationViewUtils.SetupMenu(
            menu,
            bottomNavigationView.MaxItemCount,
            items,
            currentIndex,
            bottomNavigationView,
            _context,
            onIconLoaded: menuItem =>
            {
                if (IsCurrentBottomMenu())
                    SetupBottomNavigationViewIconColor(menuItem.ItemId, menuItem);
            },
            shouldContinue: IsCurrentBottomMenu);

        if (!IsCurrentBottomMenu())
        {
            if (ReferenceEquals(Element, element) && IsSidebarVisible)
                _bottomMenuNeedsRefresh = true;
            return;
        }

        bottomNavigationView.SetShiftMode(false, false);

        if (element.CurrentTab is null && tabs.Count > 0)
        {
            element.CurrentTab = tabs[0];
        }

        if (!IsCurrentBottomMenu())
            return;

        UpdateItemIconColor();

        // Set listener AFTER menu population and initial selection.
        // Adding items to an empty BNV auto-selects item 0, firing OnNavigationItemSelected
        // before we establish the correct selection — poisoning Shell's CurrentItem.
        bottomNavigationView.SetOnItemSelectedListener(_listeners);
        bottomNavigationView.SetOnItemReselectedListener(_listeners);

        bool IsCurrentBottomMenu() => ReferenceEquals(Element, element) &&
            ReferenceEquals(_bottomNavigationView, bottomNavigationView) && !IsSidebarVisible;
    }

    async void LoadBottomNavIconAsync(IMenuItem menuItem, ITab tab)
    {
        try
        {
            // Route through BottomNavigationViewUtils.SetMenuItemIcon instead of loading
            // the icon directly here. SetMenuItemIcon guards against a reused IMenuItem
            // being repurposed (by SetupMenu) for a different tab while this load is still
            // in flight -- without that guard, this call could win a race against a newer
            // SetupMenu-driven icon load and overwrite the wrong tab's icon.
            await BottomNavigationViewUtils.SetMenuItemIcon(
                menuItem,
                tab.Icon as ImageSource,
                _context,
                // Apply per-item icon tint after loading so that:
                // 1. FontImageSource with explicit Color shows its own color (tint cleared)
                // 2. FontImageSource without Color gets SelectedTabColor/UnselectedTabColor tint
                // Without this, the global ItemIconTintList overrides baked-in colors.
                onIconLoaded: loadedMenuItem => SetupBottomNavigationViewIconColor(loadedMenuItem.ItemId, loadedMenuItem));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"LoadBottomNavIconAsync failed: {ex.Message}");
        }
    }

    internal virtual void UpdateTabIcons()
    {
        TabLayout tabs = _tabLayout;
        var element = Element;

        if (tabs is null || element is null || tabs.TabCount != element.Tabs.Count)
        {
            return;
        }

        for (var i = 0; ReferenceEquals(Element, element) && ReferenceEquals(_tabLayout, tabs) && i < element.Tabs.Count; i++)
        {
            if (IsSidebarVisible)
            {
                var deferred = _deferredTabIconUpdates ??= new();
                for (int j = i, count = element.Tabs.Count; j < count; j++)
                    deferred.Add(j);
                return;
            }

            ITab child = element.Tabs[i];
            TabLayout.Tab tab = tabs.GetTabAt(i);
            SetTabIconImageSource(child, tab);
        }
    }

    internal virtual void SetTabIconImageSource(ITab tabItem, TabLayout.Tab tab, Drawable icon)
    {
        tab.SetIcon(icon);
        // Use tab.Position instead of Element.Tabs.IndexOf(tabItem) because
        // ITabbedViewSource.Tabs may create new wrapper objects on each access
        // (e.g., TabbedPage.PageTabAdapter), causing IndexOf to return -1
        // when the async icon load callback fires with a stale reference.
        SetIconColorFilter(tab.Position, tab);
    }

    void SetTabIconImageSource(ITab tabItem, TabLayout.Tab tab)
    {
        if (tabItem.Icon is not ImageSource icon)
        {
            _topTabIconRequests?.Remove(tab);
            return;
        }

        var request = new object();
        (_topTabIconRequests ??= new())[tab] = request;
        icon.LoadImage(
            _context,
            result =>
            {
                if (_topTabIconRequests.TryGetValue(tab, out var pending) && ReferenceEquals(pending, request))
                {
                    _topTabIconRequests.Remove(tab);
                    int index = tab.Position;
                    if (index >= 0 && _tabLayout?.GetTabAt(index) == tab)
                        SetTabIconImageSource(tabItem, tab, result?.Value);
                }
            });
    }

    void DeferPendingTabIcons()
    {
        if (Element is not { } element)
            return;

        if (IsBottomTabPlacement)
        {
            if (_bottomNavigationView is not { } bottomTabs)
                return;

            var menu = bottomTabs.Menu;
            int tabCount = element.Tabs.Count;
            for (int i = 0, count = menu.Size(); i < count; i++)
            {
                var item = menu.GetItem(i);
                int index = item.ItemId;
                if (index != BottomNavigationViewUtils.MoreTabId && (uint)index < (uint)tabCount &&
                    BottomNavigationViewUtils.InvalidatePendingMenuIcon(item))
                    (_deferredTabIconUpdates ??= new()).Add(index);
            }
        }
        else if (_topTabIconRequests is { Count: > 0 } requests)
        {
            foreach (var tab in requests.Keys)
            {
                if (tab.Position >= 0)
                    (_deferredTabIconUpdates ??= new()).Add(tab.Position);
            }
            requests.Clear();
        }
    }

    public virtual void UpdateBarBackgroundColor()
    {
        bool preserveTabBackground = false;
        if (_sidebarBackgroundColorReplay is { } replay && ReferenceEquals(replay.Element, Element))
        {
            _sidebarBackgroundColorReplay = null;
            preserveTabBackground = IsSidebarVisible && Equals(replay.Color, Element.BarBackgroundColor);
        }

        if (Element.BarBackground is Brush)
        {
            return;
        }

        if (IsBottomTabPlacement)
        {
            if (!preserveTabBackground && _bottomNavigationView is not null)
            {
                if (Element.BarBackgroundColor is null)
                {
                    if (RuntimeFeature.IsMaterial3Enabled)
                    {
                        RestoreBottomNavigationViewBackground();
                    }
                    else
                    {
                        _bottomNavigationView.SetBackground(null);
                    }
                }
                else
                {
                    _bottomNavigationView.SetBackgroundColor(Element.BarBackgroundColor.ToPlatform());
                }
            }
        }
        else if (!preserveTabBackground)
        {
            Color tintColor = Element.BarBackgroundColor;

            if (tintColor is null)
            {
                _tabLayout.BackgroundTintMode = null;

                if (RuntimeFeature.IsMaterial3Enabled)
                {
                    RestoreTabLayoutBackground();
                }
            }
            else
            {
                _tabLayout.BackgroundTintMode = PorterDuff.Mode.Src;
                _tabLayout.BackgroundTintList = ColorStateList.ValueOf(tintColor.ToPlatform());
            }
        }

        UpdateSidebarBackground();
        UpdateSystemChrome();
    }

    public virtual void UpdateBarBackground()
    {
        var barBackground = Element.BarBackground as Brush;

        if (_currentBarBackground == barBackground)
        {
            return;
        }

        if (_currentBarBackground is GradientBrush oldGradientBrush)
        {
            oldGradientBrush.Parent = null;
            oldGradientBrush.InvalidateGradientBrushRequested -= OnBarBackgroundChanged;
        }

        _currentBarBackground = barBackground;

        if (_currentBarBackground is GradientBrush newGradientBrush)
        {
            newGradientBrush.Parent = Element.Owner;
            newGradientBrush.InvalidateGradientBrushRequested += OnBarBackgroundChanged;

            if (_bottomNavigationView is not null && _bottomNavigationView.Elevation > 0)
            {
                _bottomNavigationView.Elevation = 0;
            }
        }
        else if (_currentBarBackground is SolidColorBrush && _bottomNavigationView is not null && _bottomNavigationView.Elevation == 0)
        {
            _bottomNavigationView.Elevation = _bottomNavigationView.Context.Resources.GetDimension(Resource.Dimension.design_bottom_navigation_elevation);
        }

        RefreshBarBackground();
    }

    void OnBarBackgroundChanged(object sender, EventArgs e)
    {
        RefreshBarBackground();
    }

    internal virtual void RefreshBarBackground()
    {
        bool shouldRestoreNativeBackground = RuntimeFeature.IsMaterial3Enabled &&
            Brush.IsNullOrEmpty(_currentBarBackground) &&
            Element.BarBackgroundColor is null;

        if (IsBottomTabPlacement)
        {
            _bottomNavigationView?.UpdateBackground(_currentBarBackground);

            if (shouldRestoreNativeBackground)
            {
                RestoreBottomNavigationViewBackground();
            }
        }
        else
        {
            _tabLayout.UpdateBackground(_currentBarBackground);

            if (shouldRestoreNativeBackground)
            {
                RestoreTabLayoutBackground();
            }
        }

        UpdateSidebarBackground();
        UpdateSystemChrome();
    }

    void RestoreBottomNavigationViewBackground()
    {
        _bottomNavigationView?.SetBackground(_originalBottomNavigationViewBackground);
    }

    void RestoreTabLayoutBackground()
    {
        _tabLayout?.SetBackground(_originalTabLayoutBackground);
    }

    void UpdateSystemChrome()
    {
        if (Element is null)
        {
            return;
        }

        var background = GetEffectiveBarBackground();

        if (IsBottomTabPlacement)
        {
            AndroidSystemChrome.UpdateBottomChrome(_bottomNavigationView, background);
        }
        else
        {
            AndroidSystemChrome.UpdateTopChrome(_tabLayout, background);
        }
    }

    Brush GetEffectiveBarBackground()
    {
        if (Element.BarBackground is Brush barBackground)
        {
            return barBackground;
        }

        return Element.BarBackgroundColor is null ? null : new SolidColorBrush(Element.BarBackgroundColor);
    }

    internal virtual ColorStateList GetItemTextColorStates()
    {
        if (_originalTabTextColors is null)
        {
            _originalTabTextColors = IsBottomTabPlacement ? _bottomNavigationView.ItemTextColor : _tabLayout.TabTextColors;
        }

        Color barItemColor = BarItemColor;
        Color barTextColor = Element.BarTextColor;
        Color barSelectedItemColor = BarSelectedItemColor;

        if (barItemColor is null && barTextColor is null && barSelectedItemColor is null)
        {
            return _originalTabTextColors;
        }

        if (_newTabTextColors is not null)
        {
            return _newTabTextColors;
        }

        int checkedColor;
        int? defaultColor = null;

        if (barTextColor is not null)
        {
            checkedColor = barTextColor.ToPlatform().ToArgb();
            defaultColor = checkedColor;
        }
        else
        {
            defaultColor = GetItemTextColor(barItemColor, _originalTabTextColors);
            checkedColor = GetItemTextColor(barSelectedItemColor, _originalTabTextColors);
        }

        _newTabTextColors = GetColorStateList(defaultColor.Value, checkedColor);

        return _newTabTextColors;
    }

    int GetItemTextColor(Color customColor, ColorStateList originalColors)
    {
        return customColor?.ToPlatform().ToArgb() ?? originalColors?.DefaultColor ?? 0;
    }

    internal virtual ColorStateList GetItemIconTintColorState(int tabIndex)
    {
        if (tabIndex < 0 || tabIndex >= Element.Tabs.Count)
        {
            return null;
        }

        var tab = Element.Tabs[tabIndex];

        // If the icon is a FontImageSource with a color, don't apply tint
        if (tab.Icon is FontImageSource fontImageSource && fontImageSource.Color is not null)
        {
            return null;
        }

        if (_originalTabIconColors is null)
        {
            _originalTabIconColors = IsBottomTabPlacement ? _bottomNavigationView.ItemIconTintList : _tabLayout.TabIconTint;
        }

        Color barItemColor = BarItemColor;
        Color barSelectedItemColor = BarSelectedItemColor;

        if (barItemColor is null && barSelectedItemColor is null)
        {
            return IsBottomTabPlacement ? _bottomNavigationView.ItemIconTintList : _originalTabIconColors;
        }

        if (_newTabIconColors is not null)
        {
            return _newTabIconColors;
        }

        int defaultColor;
        int checkedColor;

        if (barItemColor is not null)
        {
            defaultColor = barItemColor.ToPlatform().ToArgb();
        }
        else
        {
            defaultColor = GetDefaultColor();
        }

        if (barSelectedItemColor is not null)
        {
            checkedColor = barSelectedItemColor.ToPlatform().ToArgb();
        }
        else
        {
            checkedColor = GetDefaultColor();
        }

        _newTabIconColors = GetColorStateList(defaultColor, checkedColor);
        return _newTabIconColors;
    }

    int GetDefaultColor()
    {
        return GetDefaultColorFromTheme(_context.Context);
    }

    void ShowMoreBottomSheet()
    {
        var items = CreateTabList();
        BottomSheetDialog bottomSheetDialog;
        if (CreateMoreBottomSheet is not null)
        {
            bottomSheetDialog = CreateMoreBottomSheet(
                OnMoreItemSelectedInternal,
                items);
        }
        else
        {
            bottomSheetDialog = BottomNavigationViewUtils.CreateMoreBottomSheet(
                OnMoreItemSelectedInternal,
                _context,
                items,
                Math.Min(_bottomNavigationView.MaxItemCount, BottomNavigationViewUtils.MaxBottomNavigationItems));
        }
        bottomSheetDialog.DismissEvent += (s, e) => OnMoreSheetDismissedInternal(bottomSheetDialog);
        bottomSheetDialog.Show();
    }

    void OnMoreSheetDismissedInternal(BottomSheetDialog dialog)
    {
        if (Element is not { CurrentTabIndex: var index } || index < 0)
        {
            return;
        }

        var menu = _bottomNavigationView?.Menu;

        if (menu is null)
        {
            return;
        }

        int targetIndex = Math.Min(index, menu.Size() - 1);

        if (targetIndex < 0)
        {
            return;
        }

        menu.GetItem(targetIndex)?.SetChecked(true);
    }

    void OnMoreItemSelectedInternal(int selectedIndex, BottomSheetDialog dialog)
    {
        if (selectedIndex >= 0 && Element.Tabs.Count > selectedIndex)
        {
            if (OnTabReselected is { } reselect &&
                selectedIndex == Element.CurrentTabIndex &&
                ShouldReselectMoreTab?.Invoke() == true)
            {
                reselect(selectedIndex);
            }
            else if (_bottomNavigationView.SelectedItemId != selectedIndex)
            {
                Element.CurrentTab = Element.Tabs[selectedIndex];
            }
        }

        OnMoreItemSelected?.Invoke(selectedIndex, dialog);

        dialog.Dismiss();
        dialog.Dispose();
    }

    void UpdateItemIconColor()
    {
        _newTabIconColors = null;

        if (IsBottomTabPlacement)
        {
            for (int i = 0; i < _bottomNavigationView.Menu.Size(); i++)
            {
                var menuItem = _bottomNavigationView.Menu.GetItem(i);
                SetupBottomNavigationViewIconColor(i, menuItem);
            }
        }
        else
        {
            for (int i = 0; i < _tabLayout.TabCount; i++)
            {
                TabLayout.Tab tab = _tabLayout.GetTabAt(i);
                this.SetIconColorFilter(i, tab);
            }
        }
    }

    void SetupBottomNavigationViewIconColor(int tabIndex, IMenuItem menuItem)
    {
        ColorStateList colors = GetItemIconTintColorState(tabIndex);
#pragma warning disable XAOBS001 // Type or member is obsolete
        if (_bottomNavigationView?.GetChildAt(0) is BottomNavigationMenuView menuView)
        {
            if (tabIndex >= 0 && tabIndex < menuView.ChildCount)
            {
                var itemView = menuView.GetChildAt(tabIndex) as BottomNavigationItemView;
                itemView?.SetIconTintList(colors);
            }
        }
#pragma warning restore XAOBS001 // Type or member is obsolete
    }

    internal virtual void UpdateStyleForTabItem()
    {
        Color barItemColor = BarItemColor;
        Color barTextColor = Element.BarTextColor;
        Color barSelectedItemColor = BarSelectedItemColor;

        if ((_tabItemStyleLoaded || (IsSidebarVisible && ReferenceEquals(_sidebarForegroundReplay, Element))) &&
            _currentBarItemColor == barItemColor &&
            _currentBarTextColor == barTextColor &&
            _currentBarSelectedItemColor == barSelectedItemColor)
        {
            return;
        }

        _tabItemStyleLoaded = true;
        _currentBarItemColor = barItemColor;
        _currentBarTextColor = barTextColor;
        _currentBarSelectedItemColor = barSelectedItemColor;

        UpdateBarTextColor();
        UpdateItemIconColor();
    }

    internal void UpdateTabItemStyle()
    {
        UpdateStyleForTabItem();
        UpdateSidebarAppearance(updateBackground: false);
    }

    void UpdateBarTextColor()
    {
        _newTabTextColors = null;

        _currentBarTextColorStateList = GetItemTextColorStates() ?? _originalTabTextColors;

        if (IsBottomTabPlacement)
        {
            _bottomNavigationView.ItemTextColor = _currentBarTextColorStateList;
        }
        else
        {
            _tabLayout.TabTextColors = _currentBarTextColorStateList;
        }

        UpdateSystemChrome();
    }

    void SetIconColorFilter(int tabIndex, TabLayout.Tab tab)
    {
        SetIconColorFilter(tabIndex, tab, _tabLayout.GetTabAt(_tabLayout.SelectedTabPosition) == tab);
    }

    internal virtual void SetIconColorFilter(int tabIndex, TabLayout.Tab tab, bool selected)
    {
        var icon = tab.Icon;

        if (icon is null)
        {
            return;
        }

        ColorStateList colors = GetItemIconTintColorState(tabIndex);

        if (colors is null)
        {
            ADrawableCompat.SetTintList(icon, null);
        }
        else
        {
            int[] _stateSet = null;

            if (selected)
            {
                _stateSet = GetSelectedStateSet();
            }
            else
            {
                _stateSet = GetEmptyStateSet();
            }

            if (colors.GetColorForState(_stateSet, _defaultAndroidColor) == _defaultARGBColor)
            {
                ADrawableCompat.SetTintList(icon, null);
            }
            else
            {
                var wrappedIcon = ADrawableCompat.Wrap(icon);
                if (wrappedIcon != icon)
                {
                    icon = wrappedIcon;
                    tab.SetIcon(wrappedIcon);
                }

                icon.Mutate();
                icon.SetState(_stateSet);

                // FontImageSource has its own color — don't apply tint list
                if (tabIndex >= 0 && tabIndex < Element.Tabs.Count &&
                    Element.Tabs[tabIndex].Icon is not FontImageSource)
                {
                    _tabLayout.TabIconTint = colors;
                }

                ADrawableCompat.SetTintList(icon, colors);
            }
        }
        icon.InvalidateSelf();
    }

    int[] GetSelectedStateSet()
    {
        if (IsBottomTabPlacement)
        {
            if (_checkedStateSet is null)
            {
                _checkedStateSet = new int[] { global::Android.Resource.Attribute.StateChecked };
            }

            return _checkedStateSet;
        }
        else
        {
            if (_selectedStateSet is null)
            {
                _selectedStateSet = GetStateSet(new TempView(_context.Context).SelectedStateSet);
            }

            return _selectedStateSet;
        }
    }

    int[] GetEmptyStateSet()
    {
        if (_emptyStateSet is null)
        {
            _emptyStateSet = GetStateSet(new TempView(_context.Context).EmptyStateSet);
        }

        return _emptyStateSet;
    }

    class TempView : AView
    {
        public new IList<int> EmptyStateSet => AView.EmptyStateSet;
        public new IList<int> SelectedStateSet => AView.SelectedStateSet;
        public TempView(Context context) : base(context)
        {
        }
    }

    int[] GetStateSet(IList<int> stateSet)
    {
        var results = new int[stateSet.Count];
        for (int i = 0; i < results.Length; i++)
        {
            results[i] = stateSet[i];
        }

        return results;
    }

    ColorStateList GetColorStateList(int defaultColor, int checkedColor)
    {
        int[][] states = new int[2][];
        int[] colors = new int[2];

        states[0] = GetSelectedStateSet();
        colors[0] = checkedColor;
        states[1] = GetEmptyStateSet();
        colors[1] = defaultColor;

#pragma warning disable RS0030
        return new ColorStateList(states, colors);
#pragma warning restore RS0030
    }

    class Listeners : ViewPager2.OnPageChangeCallback,
#pragma warning disable CS0618 // Type or member is obsolete
        TabLayout.IOnTabSelectedListener,
#pragma warning restore CS0618 // Type or member is obsolete
        NavigationBarView.IOnItemSelectedListener,
        NavigationBarView.IOnItemReselectedListener,
        TabLayoutMediator.ITabConfigurationStrategy
    {
        readonly TabbedViewManager _manager;

        public Listeners(TabbedViewManager manager)
        {
            _manager = manager;
        }

        public override void OnPageSelected(int position)
        {
            base.OnPageSelected(position);

            var element = _manager.Element;

            if (element is null)
            {
                return;
            }

            var IsBottomTabPlacement = _manager.IsBottomTabPlacement;
            var _bottomNavigationView = _manager._bottomNavigationView;

            if (element.Tabs.Count > 0 && position < element.Tabs.Count)
            {
                element.CurrentTab = element.Tabs[position];
            }

            if (IsBottomTabPlacement)
            {
                var menu = _bottomNavigationView.Menu;
                if (menu.Size() > 0)
                {
                    int targetIndex = Math.Min(position, menu.Size() - 1);
                    menu.GetItem(targetIndex)?.SetChecked(true);
                }
            }

            _manager._previousTabIndex = position;
            _manager._sidebar?.SetSelectedTab(position);
            _manager.OnPageSelected?.Invoke(position);
        }

        void TabLayoutMediator.ITabConfigurationStrategy.OnConfigureTab(TabLayout.Tab p0, int p1)
        {
            if (p1 < _manager.Element.Tabs.Count)
            {
                p0.SetText(_manager.Element.Tabs[p1].Title);
            }
        }

        bool NavigationBarView.IOnItemSelectedListener.OnNavigationItemSelected(IMenuItem item)
        {
            if (_manager.Element is null)
            {
                return false;
            }

            var id = item.ItemId;
            if (id == BottomNavigationViewUtils.MoreTabId)
            {
                _manager.ShowMoreBottomSheet();
            }
            else
            {
                if (_manager._bottomNavigationView.SelectedItemId != item.ItemId && _manager.Element.Tabs.Count > item.ItemId)
                {
                    var previousIndex = _manager.Element.CurrentTabIndex;

                    // If the tapped tab is already the current tab (e.g., during menu rebuild
                    // after tab visibility changes), just allow the selection — it's not a
                    // navigation attempt that can be cancelled.
                    if (previousIndex == item.ItemId)
                    {
                        _manager.OnTabSelected?.Invoke(item.ItemId);
                        return true;
                    }

                    _manager.Element.CurrentTab = _manager.Element.Tabs[item.ItemId];

                    // If the navigation was cancelled (e.g. Shell.Navigating → e.Cancel())
                    // or redirected to another tab while it was being applied, keep the
                    // BottomNavigationView highlight on the current tab. Returning false
                    // stops Android from checking the tapped item.
                    if (_manager.Element.CurrentTabIndex != item.ItemId)
                    {
                        _manager.CheckCurrentTabMenuItem();
                        return false;
                    }

                    _manager.OnTabSelected?.Invoke(item.ItemId);
                }
            }

            return true;
        }

        void TabLayout.IOnTabSelectedListener.OnTabReselected(TabLayout.Tab tab)
        {
            if (tab?.Position >= 0)
            {
                _manager.OnTabReselected?.Invoke(tab.Position);
            }
        }

        void NavigationBarView.IOnItemReselectedListener.OnNavigationItemReselected(IMenuItem item)
        {
            if (_manager.Element is null)
            {
                return;
            }

            var id = item.ItemId;
            if (id == BottomNavigationViewUtils.MoreTabId)
            {
                // Re-show the More bottom sheet on reselection (e.g., user picks an
                // overflow item, then taps More again to switch to a different one).
                _manager.ShowMoreBottomSheet();
            }
            else if (id >= 0 && id < _manager.Element.Tabs.Count)
            {
                _manager.OnTabReselected?.Invoke(id);
            }
        }

        void TabLayout.IOnTabSelectedListener.OnTabSelected(TabLayout.Tab tab)
        {
            _manager.TabSelected(tab);
        }

        void TabLayout.IOnTabSelectedListener.OnTabUnselected(TabLayout.Tab tab)
        {
            if (_manager.Element?.CurrentTab is not null)
            {
                var currentIndex = _manager.Element.CurrentTabIndex;
                _manager.SetIconColorFilter(currentIndex, tab, false);
            }
        }
    }
}
