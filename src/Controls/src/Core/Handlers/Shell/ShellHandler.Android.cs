#nullable enable
using System;
using Android.Content;
using AndroidX.CoordinatorLayout.Widget;
using AndroidX.DrawerLayout.Widget;
using AndroidX.Fragment.App;
using AndroidX.Lifecycle;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Microsoft.Maui.Hosting.Internal;
using AView = Android.Views.View;
using AToolbar = AndroidX.AppCompat.Widget.Toolbar;
using LP = Android.Views.ViewGroup.LayoutParams;
using APaint = Android.Graphics.Paint;
using ACanvas = Android.Graphics.Canvas;
using ADrawable = Android.Graphics.Drawables.Drawable;
using AFormat = Android.Graphics.Format;
using AColorFilter = Android.Graphics.ColorFilter;
using GPaint = Microsoft.Maui.Graphics.Paint;
using Microsoft.Maui.Graphics;
namespace Microsoft.Maui.Controls.Handlers
{
    /// <summary>
    /// Shell handler that uses MauiDrawerLayout (same infrastructure as FlyoutViewHandler).
    /// This replaces the old ShellFlyoutRenderer-based approach.
    /// </summary>
    public partial class ShellHandler : ViewHandler<Shell, MauiDrawerLayout>, IShellContext, IAppearanceObserver
    {
        // MauiDrawerLayout is now the PlatformView (same as FlyoutViewHandler)
        MauiDrawerLayout MauiDrawerLayout => PlatformView;

        // Navigation root (inflated navigationlayout.axml) — provides named slots
        // for content, toolbar, bottom tabs, and top tabs (same as FlyoutViewHandler).
        AView? _navigationRoot;

        // Flyout content view (Shell's flyout menu)
        AView? _flyoutContentView;
        IShellFlyoutContentRenderer? _flyoutContentRenderer;

        // Current shell item renderer
        IShellItemRenderer? _currentShellItemRenderer;

        // ShellItem handler — placed once in navigationlayout_content, reused
        // across ShellItem switches via SwitchToShellItem() (no fragment replacement).
        ShellItemHandler? _shellItemHandler;

        // Track flyout behavior for IShellContext
        FlyoutBehavior _currentBehavior = FlyoutBehavior.Flyout;

        // Track the current scrim brush from appearance observer (matches old ShellFlyoutRenderer pattern).
        // Initialized to Brush.Transparent because the appearance observer fires with null first.
        Brush _scrimBrush = Brush.Transparent;

        // Gradient scrim drawable — replaces the built-in scrim when a non-solid brush is used.
        // Set as Foreground on _navigationRoot so it draws on top of ALL children (including AppBarLayout).
        // Matches ShellFlyoutRenderer's DrawChild + Paint approach using Paint with gradient shader.
        ScrimBrushDrawable? _scrimDrawable;

        // Pending initial fragment transaction.
        IDisposable? _pendingFragment;

        bool _releasingDrawerCallback;

        protected override MauiDrawerLayout CreatePlatformView()
        {
            // Create MauiDrawerLayout (same as FlyoutViewHandler)
            var drawerLayout = new MauiDrawerLayout(Context);

            // Use Padding layout mode to match old ShellFlyoutRenderer behavior.
            // In locked mode, the content is padded left by the flyout width
            // (the drawer stays open and content shifts right).
            drawerLayout.FlyoutLayoutModeValue = MauiDrawerLayout.FlyoutLayoutMode.Padding;

            // Inflate navigationlayout.axml — provides named slots for content,
            // toolbar, bottom tabs, and top tabs (same as FlyoutViewHandler pattern).
            // This enables Shell to use the same NRM infrastructure as non-Shell.
            var layoutInflater = MauiContext?.GetLayoutInflater()
                ?? throw new InvalidOperationException("LayoutInflater missing");
            _navigationRoot = layoutInflater.Inflate(Resource.Layout.navigationlayout, null)
                ?? throw new InvalidOperationException("navigationlayout inflation failed");

            // Add navigation root as content inside MauiDrawerLayout.
            // Fragment transactions target Resource.Id.navigationlayout_content
            // (a static ID from the layout) instead of a dynamic GenerateViewId().
            drawerLayout.AddView(_navigationRoot, new LP(LP.MatchParent, LP.MatchParent));

            // Set as content view for MauiDrawerLayout's internal tracking
            drawerLayout.SetContentView(_navigationRoot);

            return drawerLayout;
        }

        protected override void ConnectHandler(MauiDrawerLayout platformView)
        {
            base.ConnectHandler(platformView);

            // Window insets setup for the CoordinatorLayout (same as FlyoutViewHandler)
            if (_navigationRoot is CoordinatorLayout cl)
            {
                MauiWindowInsetListener.SetupViewWithLocalListener(cl);
            }

            // Add appearance observer similar to ShellRenderer
            ((IShellController)VirtualView).AddAppearanceObserver(this, VirtualView);

            // Subscribe to drawer state changes
            platformView.OnPresentedChanged += OnFlyoutPresentedChanged;
            platformView.DrawerSlide += OnDrawerSlide;

            // Handle initial item switch when view is attached to the window.
            // MapCurrentItem fires during SetVirtualView before the view is in the
            // Activity's hierarchy, so we defer the initial load to ViewAttachedToWindow
            // (same pattern as FlyoutViewHandler.DrawerLayoutAttached).
            platformView.ViewAttachedToWindow += OnPlatformViewAttachedToWindow;

            // Initialize flyout behavior
            var behavior = (VirtualView as IFlyoutView)?.FlyoutBehavior ?? FlyoutBehavior.Flyout;
            _currentBehavior = behavior;
            UpdateFlyoutBehaviorInternal(behavior);
        }

        protected override void DisconnectHandler(MauiDrawerLayout platformView)
        {
            if (VirtualView is not null)
            {
                ((IShellController)VirtualView).RemoveAppearanceObserver(this);
            }

            platformView.OnPresentedChanged -= OnFlyoutPresentedChanged;
            platformView.DrawerSlide -= OnDrawerSlide;

            RemoveScrimDrawable();

            _currentShellItemRenderer?.Dispose();
            _currentShellItemRenderer = null;
            _shellItemHandler = null;

            if (_flyoutContentRenderer is IDisposable disposable)
            {
                disposable.Dispose();
            }
            _flyoutContentRenderer = null;
            _flyoutContentView = null;

            // Clean up pending fragment transaction
            _pendingFragment?.Dispose();
            _pendingFragment = null;

            // Clean up ViewAttachedToWindow listener
            platformView.ViewAttachedToWindow -= OnPlatformViewAttachedToWindow;

            // Clean up window insets and navigation root
            if (_navigationRoot is CoordinatorLayout cl)
            {
                MauiWindowInsetListener.RemoveViewWithLocalListener(cl);
            }
            _navigationRoot = null;

            // Disconnect MauiDrawerLayout
            platformView.Disconnect();

            base.DisconnectHandler(platformView);
        }

        internal void ReleaseDrawerCallbackBeforePageChange()
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(36))
            {
                return;
            }

            _releasingDrawerCallback = true;
            try
            {
                PlatformView.CloseFlyout(false);
                PlatformView.SetDrawerLockMode(DrawerLayout.LockModeLockedClosed);
            }
            finally
            {
                _releasingDrawerCallback = false;
            }
        }

        void OnFlyoutPresentedChanged(bool isPresented)
        {
            if (_releasingDrawerCallback)
            {
                return;
            }

            // Sync the Shell's FlyoutIsPresented property with actual drawer state
            if (_currentBehavior == FlyoutBehavior.Flyout)
            {
                VirtualView?.SetValueFromRenderer(Shell.FlyoutIsPresentedProperty, isPresented);
            }
        }

        void SwitchToItem(ShellItem newItem, bool animate)
        {
            if (newItem is null)
            {
                return;
            }

            // Subsequent switches: reuse the permanent fragment, update handler data.
            // No fragment transaction — the wrapper fragment stays in navigationlayout_content.
            if (_shellItemHandler is not null)
            {
                _shellItemHandler.SwitchToShellItem(newItem);
                return;
            }

            // First switch: create handler + fragment, add to layout
            _pendingFragment?.Dispose();
            _pendingFragment = null;

            var context = MauiContext?.Context;

            if (context is null || _navigationRoot is null)
            {
                return;
            }

            var fragmentManager = MauiContext!.GetFragmentManager();
            if (fragmentManager.IsDestroyed(context))
            {
                return;
            }

            _currentShellItemRenderer = CreateShellItemRenderer(newItem);
            _currentShellItemRenderer.ShellItem = newItem;

            var fragment = _currentShellItemRenderer.Fragment;

            // Store handler reference for future switches.
            // After this fragment transaction, the wrapper fragment stays in
            // navigationlayout_content — subsequent ShellItem switches update
            // the handler's data instead of replacing the fragment.
            if (_currentShellItemRenderer is ShellItemHandlerAdapter adapter)
            {
                _shellItemHandler = adapter.GetHandler();
            }

            bool waitForResume = fragmentManager.IsStateSaved;
            if (waitForResume && context.GetActivity() is FragmentActivity activity &&
                fragmentManager == activity.SupportFragmentManager)
            {
                // Shell may be the first fragment, so there is no fragment resume to wait for.
                var lifecycle = activity.Lifecycle;
                var observer = new InitialFragmentResumeObserver(lifecycle, fragmentManager, CommitFragment);
                _pendingFragment = observer;
                lifecycle.AddObserver(observer);
            }
            else
            {
                _pendingFragment = fragmentManager.RunOrWaitForResume(context, CommitFragment);
            }

            void CommitFragment(FragmentManager fm)
            {
                var transaction = fm.BeginTransaction();

                if (animate)
                {
                    transaction.SetTransition((int)global::Android.App.FragmentTransit.FragmentOpen);
                }

                transaction
                    .Replace(Resource.Id.navigationlayout_content, fragment)
                    .SetReorderingAllowed(true);

                if (waitForResume)
                {
                    // A resume callback can run during FragmentManager dispatch.
                    transaction.Commit();
                }
                else
                {
                    transaction.CommitNow();
                }
            }
        }

        void OnPlatformViewAttachedToWindow(object? sender, AView.ViewAttachedToWindowEventArgs e)
        {
            PlatformView.ViewAttachedToWindow -= OnPlatformViewAttachedToWindow;

            // Initial load: now that the view is in the Activity's hierarchy,
            // the FragmentManager can find navigationlayout_content by ID.
            if (VirtualView?.CurrentItem is not null && _navigationRoot is not null)
            {
                SwitchToItem(VirtualView.CurrentItem, animate: false);
            }
        }

        public static void MapCurrentItem(ShellHandler handler, Shell shell)
        {
            // During initial SetVirtualView, MapCurrentItem fires before the view is
            // in the Activity's hierarchy — skip it. The initial load is handled by
            // OnPlatformViewAttachedToWindow (same pattern as FlyoutViewHandler.DrawerLayoutAttached).
            if (!handler.PlatformView.IsAttachedToWindow)
            {
                return;
            }

            handler.SwitchToItem(shell.CurrentItem, animate: true);
        }

        public static void MapIsPresented(ShellHandler handler, Shell shell)
        {
            // Use MauiDrawerLayout's open/close methods
            if (handler.MauiDrawerLayout is not null)
            {
                if (shell.FlyoutIsPresented)
                {
                    handler.MauiDrawerLayout.OpenFlyout();
                }
                else
                {
                    handler.MauiDrawerLayout.CloseFlyout();
                }
            }
        }

        public static void MapFlyoutBehavior(ShellHandler handler, Shell shell)
        {
            var behavior = (shell as IFlyoutView).FlyoutBehavior;
            handler.UpdateFlyoutBehaviorInternal(behavior);
        }

        void UpdateFlyoutBehaviorInternal(FlyoutBehavior behavior)
        {
            _currentBehavior = behavior;

            // Ensure flyout content is added for non-disabled behaviors
            if (behavior != FlyoutBehavior.Disabled)
            {
                EnsureFlyoutContentCreated();
            }

            // Use MauiDrawerLayout's SetBehavior method
            MauiDrawerLayout?.SetBehavior(behavior);

            // Update content padding for locked mode
            if (behavior == FlyoutBehavior.Locked && _navigationRoot is not null)
            {
                var padding = MauiDrawerLayout?.GetLockedContentPadding() ?? 0;
                // Use SetPaddingRelative so padding is applied to the Start side,
                // matching MauiDrawerLayout's GravityFlags.Start drawer placement.
                // In LTR: start = left. In RTL: start = right.
                _navigationRoot.SetPaddingRelative(padding, _navigationRoot.PaddingTop, _navigationRoot.PaddingEnd, _navigationRoot.PaddingBottom);
            }
            else
            {
                _navigationRoot?.SetPaddingRelative(0, _navigationRoot.PaddingTop, _navigationRoot.PaddingEnd, _navigationRoot.PaddingBottom);
            }

            // Sync Shell property
            if (behavior == FlyoutBehavior.Locked)
            {
                VirtualView?.SetValueFromRenderer(Shell.FlyoutIsPresentedProperty, true);
            }
            else if (behavior == FlyoutBehavior.Disabled)
            {
                VirtualView?.SetValueFromRenderer(Shell.FlyoutIsPresentedProperty, false);
            }

            // Re-evaluate scrim for behavior change (locked = no scrim)
            if (VirtualView is not null)
            {
                UpdateScrim(_scrimBrush);
            }
        }

        void EnsureFlyoutContentCreated()
        {
            if (_flyoutContentView is not null)
                return;

            // Create the flyout content renderer
            _flyoutContentRenderer = CreateShellFlyoutContentRenderer();
            _flyoutContentView = _flyoutContentRenderer.AndroidView;

            if (_flyoutContentView is not null)
            {
                // Set flyout width from MauiDrawerLayout's default calculation
                var flyoutWidth = VirtualView.FlyoutWidth;
                if (flyoutWidth == -1)
                {
                    flyoutWidth = MauiDrawerLayout.DefaultFlyoutWidth;
                }
                else
                {
                    flyoutWidth = Context.ToPixels(flyoutWidth);
                }

                MauiDrawerLayout.FlyoutWidth = flyoutWidth;
                MauiDrawerLayout.SetFlyoutView(_flyoutContentView);
            }
        }

        public static void MapFlyoutWidth(ShellHandler handler, Shell shell)
        {
            // Update the flyout width using MauiDrawerLayout
            if (handler.MauiDrawerLayout is not null)
            {
                var width = shell.FlyoutWidth;
                if (width == -1)
                {
                    width = handler.MauiDrawerLayout.DefaultFlyoutWidth;
                }
                else
                {
                    width = handler.Context.ToPixels(width);
                }

                handler.MauiDrawerLayout.FlyoutWidth = width;

                // Update the flyout view's layout params
                if (handler._flyoutContentView?.LayoutParameters is not null)
                {
                    handler._flyoutContentView.LayoutParameters.Width = (int)width;
                    handler._flyoutContentView.RequestLayout();
                }

                // Recompute locked content padding if in locked mode
                if (handler._currentBehavior == FlyoutBehavior.Locked && handler._navigationRoot is not null)
                {
                    var padding = handler.MauiDrawerLayout.GetLockedContentPadding();
                    handler._navigationRoot.SetPaddingRelative(padding, handler._navigationRoot.PaddingTop, handler._navigationRoot.PaddingEnd, handler._navigationRoot.PaddingBottom);
                }
            }
        }

        public static void MapFlyoutHeight(ShellHandler handler, Shell shell)
        {
            if (handler._flyoutContentView?.LayoutParameters is null)
            {
                return;
            }

            var height = shell.FlyoutHeight;
            int heightPixels;
            if (height == -1)
            {
                heightPixels = LP.MatchParent;
            }
            else
            {
                heightPixels = (int)handler.Context.ToPixels(height);
            }

            handler._flyoutContentView.LayoutParameters.Height = heightPixels;
            handler._flyoutContentView.RequestLayout();
        }

        public static void MapFlowDirection(ShellHandler handler, Shell shell)
        {
            // Update the flow direction on the MauiDrawerLayout
            if (handler.MauiDrawerLayout is null)
            {
                return;
            }

            handler.MauiDrawerLayout.LayoutDirection = shell.FlowDirection.ToLayoutDirection();
        }

        const uint DefaultScrimColor = 0x99000000;

        public static void MapFlyoutBackdrop(ShellHandler handler, Shell shell)
        {
            if (handler.MauiDrawerLayout is null)
            {
                return;
            }

            handler._scrimBrush = shell.FlyoutBackdrop;
            handler.UpdateScrim(handler._scrimBrush);
        }

        void UpdateScrim(Brush backdrop)
        {
            if (MauiDrawerLayout is null)
            {
                return;
            }

            if (_currentBehavior == FlyoutBehavior.Locked)
            {
                MauiDrawerLayout.SetScrimColor(Colors.Transparent.ToPlatform());
                RemoveScrimDrawable();
                return;
            }

            if (backdrop is SolidColorBrush solidColor)
            {
                RemoveScrimDrawable();

                var backdropColor = solidColor.Color;
                if (backdropColor is null)
                {
                    unchecked
                    {
                        MauiDrawerLayout.SetScrimColor((int)DefaultScrimColor);
                    }
                }
                else
                {
                    MauiDrawerLayout.SetScrimColor(backdropColor.ToPlatform());
                }
            }
            else if (backdrop is not null && backdrop != Brush.Default && backdrop != Brush.Transparent)
            {
                // Gradient or other non-solid brush: disable built-in scrim and use Foreground drawable.
                // The Foreground draws on top of ALL children (including AppBarLayout/Toolbar),
                // matching ShellFlyoutRenderer's DrawChild + Paint approach.
                MauiDrawerLayout.SetScrimColor(Colors.Transparent.ToPlatform());
                SetScrimDrawable(backdrop);
            }
            else
            {
                // Default scrim for null/default brushes
                RemoveScrimDrawable();
                unchecked
                {
                    MauiDrawerLayout.SetScrimColor((int)DefaultScrimColor);
                }
            }
        }

        void OnDrawerSlide(object? sender, DrawerLayout.DrawerSlideEventArgs e)
        {
            if (_scrimDrawable is ScrimBrushDrawable scrim)
            {
                scrim.Alpha = (int)(e.SlideOffset * 255);
            }
        }

        void SetScrimDrawable(Brush brush)
        {
            var drawable = new ScrimBrushDrawable(brush);

            // Dispose old drawable if replacing
            if (_scrimDrawable is not null)
            {
                _navigationRoot?.Foreground = null;
                _scrimDrawable.Dispose();
            }

            _scrimDrawable = drawable;
            _navigationRoot?.Foreground = _scrimDrawable;
        }

        void RemoveScrimDrawable()
        {
            if (_scrimDrawable is null)
            {
                return;
            }

            _navigationRoot?.Foreground = null;
            _scrimDrawable.Dispose();
            _scrimDrawable = null;
        }

        public static void MapFlyoutBackground(ShellHandler handler, Shell shell)
        {
            // Update the flyout content renderer when background changes
            if (handler._flyoutContentRenderer is ShellFlyoutTemplatedContentRenderer templatedRenderer)
            {
                templatedRenderer.UpdateFlyoutBackground();
            }
        }

        public static void MapFlyoutBackgroundImage(ShellHandler handler, Shell shell)
        {
            // Update the flyout content renderer when background image changes
            if (handler._flyoutContentRenderer is ShellFlyoutTemplatedContentRenderer templatedRenderer)
            {
                templatedRenderer.UpdateFlyoutBackground();
            }
        }

        public static void MapFlyoutHeader(ShellHandler handler, Shell shell)
        {
            // Update the flyout header when it changes
            if (handler._flyoutContentRenderer is ShellFlyoutTemplatedContentRenderer templatedRenderer)
            {
                templatedRenderer.UpdateFlyoutHeader();
            }
        }

        public static void MapFlyoutFooter(ShellHandler handler, Shell shell)
        {
            // Update the flyout footer when it changes
            if (handler._flyoutContentRenderer is ShellFlyoutTemplatedContentRenderer templatedRenderer)
            {
                templatedRenderer.UpdateFlyoutFooter();
            }
        }

        public static void MapFlyoutHeaderBehavior(ShellHandler handler, Shell shell)
        {
            // Update the flyout header behavior when it changes
            if (handler._flyoutContentRenderer is ShellFlyoutTemplatedContentRenderer templatedRenderer)
            {
                templatedRenderer.UpdateFlyoutHeaderBehavior();
            }
        }

        public static void MapFlyoutVerticalScrollMode(ShellHandler handler, Shell shell)
        {
            // Update the flyout vertical scroll mode when it changes
            if (handler._flyoutContentRenderer is ShellFlyoutTemplatedContentRenderer templatedRenderer)
            {
                templatedRenderer.UpdateVerticalScrollMode();
            }
        }

        public static void MapFlyout(ShellHandler handler, Shell shell)
        {
            // Update the flyout content when it changes
            if (handler._flyoutContentRenderer is ShellFlyoutTemplatedContentRenderer templatedRenderer)
            {
                templatedRenderer.UpdateFlyoutContent();
            }
        }

        protected virtual IShellItemRenderer CreateShellItemRenderer(ShellItem shellItem)
        {
            // Resolve the handler through the handler service to allow custom ShellItemHandler subclasses
            // registered for ShellItem to be used.
            var handler = MauiContext!.Handlers.GetHandler(shellItem.GetType(), MauiContext) as ShellItemHandler
                ?? new ShellItemHandler();
            handler.SetMauiContext(MauiContext!);
            handler.SetVirtualView(shellItem);

            // Wrap it in an adapter to make it compatible with IShellItemRenderer
            return new ShellItemHandlerAdapter(handler, MauiContext!);
        }

        protected virtual IShellFlyoutContentRenderer CreateShellFlyoutContentRenderer()
        {
            return new ShellFlyoutTemplatedContentRenderer(this);
        }

        protected virtual IShellObservableFragment CreateFragmentForPage(Page page)
        {
            return new ShellContentFragment(this, page);
        }

        protected virtual IShellSectionRenderer CreateShellSectionRenderer(ShellSection shellSection)
        {
            // Resolve the handler through the handler service to allow custom ShellSectionHandler subclasses
            // registered for ShellSection to be used.
            var handler = MauiContext!.Handlers.GetHandler(shellSection.GetType(), MauiContext) as ShellSectionHandler
                ?? new ShellSectionHandler();

            handler.SetMauiContext(MauiContext!);
            handler.SetVirtualView(shellSection);

            return new ShellSectionHandlerAdapter(handler, MauiContext!);
        }

        protected virtual IShellToolbarTracker CreateTrackerForToolbar(AToolbar toolbar)
        {
            return new ShellToolbarTracker(this, toolbar, MauiDrawerLayout);
        }

        protected virtual IShellToolbarAppearanceTracker CreateToolbarAppearanceTracker()
        {
            return new ShellToolbarAppearanceTracker(this);
        }

        protected virtual IShellTabLayoutAppearanceTracker CreateTabLayoutAppearanceTracker(ShellSection shellSection)
        {
            return new ShellTabLayoutAppearanceTracker(this);
        }

        protected virtual IShellBottomNavViewAppearanceTracker CreateBottomNavViewAppearanceTracker(ShellItem shellItem)
        {
            return new ShellBottomNavViewAppearanceTracker(this, shellItem);
        }

        #region IShellContext Implementation

        Context IShellContext.AndroidContext => Context;

        // Return MauiDrawerLayout (which IS a DrawerLayout)
        DrawerLayout IShellContext.CurrentDrawerLayout => MauiDrawerLayout;

        Shell IShellContext.Shell => VirtualView;

        IShellObservableFragment IShellContext.CreateFragmentForPage(Page page)
        {
            return CreateFragmentForPage(page);
        }

        IShellFlyoutContentRenderer IShellContext.CreateShellFlyoutContentRenderer()
        {
            return CreateShellFlyoutContentRenderer();
        }

        IShellItemRenderer IShellContext.CreateShellItemRenderer(ShellItem shellItem)
        {
            return CreateShellItemRenderer(shellItem);
        }

        IShellSectionRenderer IShellContext.CreateShellSectionRenderer(ShellSection shellSection)
        {
            return CreateShellSectionRenderer(shellSection);
        }

        IShellToolbarTracker IShellContext.CreateTrackerForToolbar(AToolbar toolbar)
        {
            return CreateTrackerForToolbar(toolbar);
        }

        IShellToolbarAppearanceTracker IShellContext.CreateToolbarAppearanceTracker()
        {
            return CreateToolbarAppearanceTracker();
        }

        IShellTabLayoutAppearanceTracker IShellContext.CreateTabLayoutAppearanceTracker(ShellSection shellSection)
        {
            return CreateTabLayoutAppearanceTracker(shellSection);
        }

        IShellBottomNavViewAppearanceTracker IShellContext.CreateBottomNavViewAppearanceTracker(ShellItem shellItem)
        {
            return CreateBottomNavViewAppearanceTracker(shellItem);
        }

        #endregion

        #region IAppearanceObserver

        void IAppearanceObserver.OnAppearanceChanged(ShellAppearance appearance)
        {
            // Match old ShellFlyoutRenderer: null appearance → transparent scrim,
            // non-null appearance → use FlyoutBackdrop from appearance.
            if (appearance is null)
            {
                _scrimBrush = Brush.Transparent;
            }
            else
            {
                _scrimBrush = appearance.FlyoutBackdrop;
            }

            UpdateScrim(_scrimBrush);
        }

        #endregion

        sealed class InitialFragmentResumeObserver(
            Lifecycle lifecycle, FragmentManager fragmentManager, Action<FragmentManager> onResume)
            : Java.Lang.Object, ILifecycleEventObserver
        {
            Lifecycle? _lifecycle = lifecycle;

            public void OnStateChanged(ILifecycleOwner source, Lifecycle.Event @event)
            {
                if (@event == Lifecycle.Event.OnDestroy || fragmentManager.IsDestroyed)
                {
                    Dispose();
                }
                else if (@event == Lifecycle.Event.OnResume && !fragmentManager.IsStateSaved)
                {
                    Dispose();
                    onResume(fragmentManager);
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && _lifecycle is { } registeredLifecycle)
                {
                    _lifecycle = null;
                    registeredLifecycle.RemoveObserver(this);
                }

                base.Dispose(disposing);
            }
        }

        /// <summary>
        /// Lightweight drawable that renders a Brush as a gradient scrim via Paint + shader.
        /// Matches ShellFlyoutRenderer's DrawChild + Paint approach: the shader is created
        /// from the Brush and rendered directly with canvas.DrawRect, supporting alpha control
        /// via DrawerSlide for the fade-in/out effect.
        /// </summary>
        sealed class ScrimBrushDrawable : ADrawable
        {
            readonly APaint _paint = new APaint { AntiAlias = true };
            readonly Brush _brush;
            int _alpha;
            int _cachedWidth;
            int _cachedHeight;

            public ScrimBrushDrawable(Brush brush)
            {
                _brush = brush;
            }

            public override void Draw(ACanvas canvas)
            {
                var bounds = Bounds;
                var width = bounds.Width();
                var height = bounds.Height();

                if (width <= 0 || height <= 0 || _brush is null)
                    return;

                // Recreate shader when bounds change (same as ShellFlyoutRenderer's DrawChild)
                if (width != _cachedWidth || height != _cachedHeight)
                {
                    ((GPaint)_brush).ApplyTo(_paint, height, width);
                    _cachedWidth = width;
                    _cachedHeight = height;
                }

                _paint.Alpha = _alpha;
                canvas.DrawRect(0, 0, width, height, _paint);
            }

            public override void SetAlpha(int alpha)
            {
                _alpha = alpha;
                InvalidateSelf();
            }

            public override int Opacity => (int)AFormat.Translucent;

            public override void SetColorFilter(AColorFilter? colorFilter)
            {
                _paint.SetColorFilter(colorFilter);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _paint.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
