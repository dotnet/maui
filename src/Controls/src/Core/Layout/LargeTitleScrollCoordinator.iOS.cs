#nullable disable
using System;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;

namespace Microsoft.Maui.Controls;

sealed class LargeTitleScrollCoordinator
{
	static ConditionalWeakTable<UIScrollView, object> s_appInsetOverrides;

	ArrangeState _arrange;
	int _arrangeVersion;
	bool _ownsContentScrollView;
	bool _ownsInsetBehavior;
	bool _assigningInsetBehavior;
	WeakReference<UIScrollView> _scrollView;
	WeakReference<UIViewController> _owner;
	WeakReference<UIViewController> _childController;
	WeakReference<Layout> _layout;
	WeakReference<VisualElement> _registeredHost;
	UIScrollViewContentInsetAdjustmentBehavior _previousBehavior;

	internal struct ArrangeState(IView host, IView topChild, Rect safeBounds, int version, UIViewController owner)
	{
		public readonly IView Host = host;
		public readonly IView TopChild = topChild;
		public readonly Rect SafeBounds = safeBounds;
		public readonly int Version = version;
		public readonly UIViewController Owner = owner;
		public bool Adjusted;
	}

	public static bool IsLargeTitleScroller(IView view) =>
#pragma warning disable CS0618 // Compatibility list controls remain supported.
		view is ListView or TableView;
#pragma warning restore CS0618

	public static UIScrollView GetSupportedScrollView(IView host)
	{
		var handler = host?.Handler;
#pragma warning disable CS0618 // Compatibility list controls remain supported.
		// Only the built-in ListView renderer guarantees that scroll and refresh offsets account for the added inset.
		if (host is ListView && handler?.GetType() != typeof(Handlers.Compatibility.ListViewRenderer))
			return null;
#pragma warning restore CS0618
		return handler?.PlatformView as UIScrollView;
	}

	public static UIViewController GetEligibleOwner(Layout layout, Rect bounds)
	{
		if (!OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalyst() ||
			layout is not ISafeAreaView2 { HasExplicitSafeAreaEdges: false } safeArea ||
			safeArea.GetSafeAreaRegionsForEdge(1) != SafeAreaRegions.Container ||
			layout.Handler?.PlatformView is not UIView root ||
			Math.Abs(bounds.Top - root.SafeAreaInsets.Top) > 1 ||
			layout.GetPresentedLargeTitlePage() is not { } page)
			return null;

		Element ancestor = page.RealParent;
		while (ancestor is not null && ancestor is not NavigationPage)
			ancestor = ancestor.RealParent;

		return ancestor?.Handler is INavigationViewHandler and IPlatformViewHandler { ViewController: UINavigationController navigation } &&
			root.FindResponder<UIViewController>()?.NavigationController == navigation &&
			navigation.TopViewController is { View: { } pageView } top && root.IsDescendantOfView(pageView) &&
			navigation.NavigationBar is { Hidden: false, Translucent: true, PrefersLargeTitles: true } &&
			top.NavigationItem.LargeTitleDisplayMode != UINavigationItemLargeTitleDisplayMode.Never
				? top : null;
	}

	public void Prepare(Layout layout, Rect bounds, IView host, UIViewController owner)
	{
		var topChild = host;
		while (topChild.Parent is IView parent && parent != layout)
			topChild = parent;

		_arrange = new(host, topChild, bounds, _arrangeVersion, owner);
	}

	internal static bool HasAppInsetOverride(LargeTitleScrollCoordinator coordinator, UIScrollView scrollView)
	{
		if (coordinator?._ownsInsetBehavior == true && !coordinator._assigningInsetBehavior &&
			coordinator._scrollView?.TryGetTarget(out var registered) == true && registered == scrollView &&
			scrollView.ContentInsetAdjustmentBehavior != UIScrollViewContentInsetAdjustmentBehavior.Always)
		{
			// A later arrange must distinguish the app's new mode from the renderer's default.
			(s_appInsetOverrides ??= new()).TryAdd(scrollView, typeof(LargeTitleScrollCoordinator));
			return true;
		}

		if (s_appInsetOverrides?.TryGetValue(scrollView, out _) != true)
			return false;

		if (scrollView.ContentInsetAdjustmentBehavior != UIScrollViewContentInsetAdjustmentBehavior.Always)
			return true;

		s_appInsetOverrides.Remove(scrollView);
		return false;
	}

	public ArrangeState SuspendArrange()
	{
		var state = _arrange;
		_arrange = default;
		return state;
	}

	public void RestoreArrange(ArrangeState state) =>
		_arrange = state.Version == _arrangeVersion ? state : default;

	public void AdjustBounds(IView child, ref Rect bounds)
	{
		if (child != _arrange.TopChild ||
			Math.Abs(bounds.Top - _arrange.SafeBounds.Top) > 1 ||
			bounds.Height < _arrange.SafeBounds.Height / 2 || bounds.Height > _arrange.SafeBounds.Height + 1 ||
			GetSupportedScrollView(_arrange.Host) is not { } scrollView || HasAppInsetOverride(this, scrollView))
			return;

		bounds = new Rect(bounds.X, 0, bounds.Width, bounds.Height + _arrange.SafeBounds.Top);
		_arrange.Adjusted = true;
	}

	public void CompleteArrange(Layout layout)
	{
		var state = SuspendArrange();
		var host = state.Host;
		var topChild = state.TopChild;
		var owner = state.Owner;
		if (host is null)
			return;

		if (!state.Adjusted || GetSupportedScrollView(host) is not { } scrollView ||
			layout.Handler?.PlatformView is not UIView root ||
			root.FindResponder<UIViewController>() is not { } pageController ||
			!IsCurrentOwner(root, pageController, owner))
		{
			ResetRegistration();
			return;
		}

		if (!IsInPreparedBranch(host, topChild, layout))
		{
			ResetRegistration();
			if (layout.Handler?.PlatformView == root)
				root.SetNeedsLayout();
			return;
		}

		if (HasAppInsetOverride(this, scrollView))
		{
			ResetRegistration();
			root.SetNeedsLayout();
			return;
		}

		if (_scrollView?.TryGetTarget(out var current) == true && current == scrollView &&
			_owner?.TryGetTarget(out var currentOwner) == true && currentOwner == owner &&
			(host.Handler is not IPlatformViewHandler { ViewController: { } controller } ||
				controller.ParentViewController == pageController) &&
			(owner.GetContentScrollView(NSDirectionalRectEdge.Top) is not { } currentSelection || currentSelection == scrollView))
			return;

		ResetRegistration();
		// Restoring the previous inset can synchronously call application code.
		if (!CanRegister())
			return;

		// The compatibility renderer arranges its table inside a wrapper. Flush the wrapper's
		// new bounds before capturing or changing the table's native safe-area inset.
		if (host.Handler is IPlatformViewHandler { ContainerView: { } container } && container == scrollView.Superview)
		{
			container.LayoutIfNeeded();
			if (!CanRegister())
				return;
		}

		if (!IsInPreparedBranch(host, topChild, layout) ||
			(owner.GetContentScrollView(NSDirectionalRectEdge.Top) is { } selected && selected != scrollView))
		{
			root.SetNeedsLayout();
			return;
		}

		var registration = _scrollView = new WeakReference<UIScrollView>(scrollView);
		_previousBehavior = scrollView.ContentInsetAdjustmentBehavior;
		_owner = new(owner);
		var initialOffset = scrollView.ContentOffset;
		var initialInset = scrollView.AdjustedContentInset.Top;

		// A UITableViewController needs containment to inherit the page's safe area.
		if (host.Handler is IPlatformViewHandler { ViewController: { ParentViewController: null } child } platformHandler)
		{
			pageController.AddChildViewController(child);
			_childController = new(child);
			if (platformHandler is Handlers.Compatibility.ListViewRenderer &&
				child.ViewIfLoaded == scrollView && scrollView.Window is not null &&
				scrollView.SafeAreaInsets.Top == 0 && platformHandler.ContainerView is { } parent &&
				scrollView.Superview == parent && root.SafeAreaInsets.Top > 0)
			{
				// A table already in the window can retain its uncontained safe area.
				// Install the controller's root view after AddChild, as UIKit containment requires.
				var index = Array.IndexOf(parent.Subviews, scrollView);
				if (index >= 0)
				{
					scrollView.RemoveFromSuperview();
					if (host.Handler == platformHandler && GetSupportedScrollView(host) == scrollView &&
						parent.Handle != IntPtr.Zero && scrollView.Superview is null)
						parent.InsertSubview(scrollView, index);
				}
			}
			if (_scrollView != registration)
				return;
			child.DidMoveToParentViewController(pageController);
			if (_scrollView != registration)
				return;
			if (!IsCurrentOwner(root, pageController, owner) || !IsInPreparedBranch(host, topChild, layout) ||
				GetSupportedScrollView(host) != scrollView)
			{
				ResetRegistration();
				root.SetNeedsLayout();
				return;
			}
		}

		if (host is VisualElement element)
		{
			_layout = new(layout);
			_registeredHost = new(element);
			layout.DescendantRemoved += OnDescendantRemoved;
			element.HandlerChanging += OnHostHandlerChanging;
		}

		_ownsInsetBehavior = true;
		var wasAssigning = _assigningInsetBehavior;
		_assigningInsetBehavior = true;
		try
		{
			scrollView.ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Always;
		}
		finally
		{
			_assigningInsetBehavior = wasAssigning;
		}
		// A synchronous Scrolled subscriber can reset the registration or select its own view.
		if (_scrollView != registration)
			return;

		if (!IsCurrentOwner(root, pageController, owner))
		{
			ResetRegistration();
			return;
		}

		if (HasAppInsetOverride(this, scrollView))
		{
			ResetRegistration();
			root.SetNeedsLayout();
			return;
		}

		var selection = owner.GetContentScrollView(NSDirectionalRectEdge.Top);
		if (selection is null)
		{
			_ownsContentScrollView = true;
			owner.SetContentScrollView(scrollView, NSDirectionalRectEdge.Top);

			// A callback during selection can navigate or replace this registration.
			if (_scrollView != registration)
				return;
			if (!IsCurrentOwner(root, pageController, owner))
			{
				ResetRegistration();
				return;
			}
		}
		else if (selection != scrollView)
		{
			ResetRegistration();
			root.SetNeedsLayout();
		}

		// UIKit may leave the old resting offset in place when a laid-out list first extends under the bar.
		// Do not reposition a list that was already scrolled or an offset updated by UIKit or the app.
		if (_scrollView == registration && !scrollView.Dragging && !scrollView.Decelerating &&
			Math.Abs((double)(initialOffset.Y + initialInset)) <= 1 && scrollView.ContentOffset == initialOffset &&
			scrollView.AdjustedContentInset.Top > initialInset)
		{
			scrollView.SetContentOffset(new CoreGraphics.CGPoint(initialOffset.X, -scrollView.AdjustedContentInset.Top), false);
		}

		bool CanRegister() =>
			_scrollView is null && state.Version == _arrangeVersion && GetSupportedScrollView(host) == scrollView &&
			layout.Handler?.PlatformView == root && IsCurrentOwner(root, pageController, owner);
	}

	static bool IsCurrentOwner(UIView root, UIViewController pageController, UIViewController owner) =>
		pageController.NavigationController?.TopViewController == owner &&
		owner.ViewIfLoaded is { } pageView && root.IsDescendantOfView(pageView);

	static bool IsInPreparedBranch(IView host, IView topChild, Layout layout)
	{
		if (topChild?.Parent != layout || layout is ISafeAreaView2 { HasExplicitSafeAreaEdges: true })
			return false;

		for (var view = host; view is not null && view != layout; view = view.Parent as IView)
		{
			// SizeChanged can opt a wrapper out after Prepare has already collected the branch.
			if (view is Layout and ISafeAreaView2 { HasExplicitSafeAreaEdges: true })
				return false;
			if (view == topChild)
				return true;
		}

		return false;
	}

	public bool IsRegisteredHost(Element element) =>
		_registeredHost?.TryGetTarget(out var host) == true && element == host;

	public bool IncludesRegisteredLayout(Layout layout)
	{
		if (_registeredHost?.TryGetTarget(out var host) == true)
		{
			for (var parent = host.RealParent; parent is Layout; parent = parent.RealParent)
			{
				if (parent == layout)
					return true;
			}
		}

		return false;
	}

	void OnDescendantRemoved(object sender, ElementEventArgs args)
	{
		if (IsRegisteredHost(args.Element))
			Reset();
	}

	void OnHostHandlerChanging(object sender, HandlerChangingEventArgs args) => Reset();

	public void Reset()
	{
		// A lifecycle reset also invalidates any passes suspended by reentrant arrangement.
		_arrange = default;
		_arrangeVersion++;
		ResetRegistration();
	}

	public void ResetRegistration()
	{
		if (_layout?.TryGetTarget(out var layout) == true)
			layout.DescendantRemoved -= OnDescendantRemoved;
		if (_registeredHost?.TryGetTarget(out var host) == true)
			host.HandlerChanging -= OnHostHandlerChanging;
		_layout = null;
		_registeredHost = null;

		if (_scrollView?.TryGetTarget(out var scrollView) == true && scrollView.Handle != IntPtr.Zero)
		{
			var overridden = HasAppInsetOverride(this, scrollView);
			_ownsInsetBehavior = false;
			if (!overridden && scrollView.ContentInsetAdjustmentBehavior == UIScrollViewContentInsetAdjustmentBehavior.Always)
				scrollView.ContentInsetAdjustmentBehavior = _previousBehavior;
		}
		_ownsInsetBehavior = false;

		if (_ownsContentScrollView && _owner?.TryGetTarget(out var owner) == true && owner.Handle != IntPtr.Zero &&
			_scrollView?.TryGetTarget(out var registered) == true &&
			owner.GetContentScrollView(NSDirectionalRectEdge.Top) == registered)
		{
			owner.SetContentScrollView(null, NSDirectionalRectEdge.Top);
		}

		if (_childController?.TryGetTarget(out var child) == true && child.Handle != IntPtr.Zero)
		{
			child.WillMoveToParentViewController(null);
			child.RemoveFromParentViewController();
		}

		_scrollView = null;
		_owner = null;
		_childController = null;
		_ownsContentScrollView = false;
	}
}
