#nullable disable
using System;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;

namespace Microsoft.Maui.Controls;

sealed class LargeTitleScrollCoordinator
{
	IView _topChild;
	IView _host;
	Rect _safeBounds;
	bool _arranging;
	bool _adjusted;
	bool _ownsContentScrollView;
	WeakReference<UIScrollView> _scrollView;
	WeakReference<UIViewController> _owner;
	WeakReference<UIViewController> _childController;
	WeakReference<Layout> _layout;
	WeakReference<VisualElement> _registeredHost;
	UIScrollViewContentInsetAdjustmentBehavior _previousBehavior;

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
			layout.Parent is not ContentPage page ||
			layout is not ISafeAreaView2 { HasExplicitSafeAreaEdges: false } safeArea ||
			safeArea.GetSafeAreaRegionsForEdge(1) != SafeAreaRegions.Container ||
			layout.Handler?.PlatformView is not UIView root ||
			Math.Abs(bounds.Top - root.SafeAreaInsets.Top) > 1)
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

	public void Prepare(Layout layout, Rect bounds, IView host)
	{
		_host = host;
		_topChild = host;
		while (_topChild.Parent is IView parent && parent != layout)
			_topChild = parent;

		_safeBounds = bounds;
		_adjusted = false;
		_arranging = true;
	}

	public void AdjustBounds(IView child, ref Rect bounds)
	{
		if (!_arranging || child != _topChild ||
			Math.Abs(bounds.Top - _safeBounds.Top) > 1 ||
			bounds.Height < _safeBounds.Height / 2 || bounds.Height > _safeBounds.Height + 1 ||
			GetSupportedScrollView(_host) is null)
			return;

		bounds = new Rect(bounds.X, 0, bounds.Width, bounds.Height + _safeBounds.Top);
		_adjusted = true;
	}

	public void CompleteArrange(Layout layout)
	{
		_arranging = false;
		var host = _host;
		var topChild = _topChild;
		_host = null;
		_topChild = null;
		if (!_adjusted || GetSupportedScrollView(host) is not { } scrollView ||
			layout.Handler?.PlatformView is not UIView root ||
			root.FindResponder<UIViewController>() is not { } pageController ||
			pageController.NavigationController?.TopViewController is not { } owner)
		{
			Reset();
			return;
		}

		if (!IsInPreparedBranch(host, topChild, layout))
		{
			Reset();
			if (layout.Handler?.PlatformView == root)
				root.SetNeedsLayout();
			return;
		}

		if (_scrollView?.TryGetTarget(out var current) == true && current == scrollView &&
			_owner?.TryGetTarget(out var currentOwner) == true && currentOwner == owner &&
			(host.Handler is not IPlatformViewHandler { ViewController: { } controller } ||
				controller.ParentViewController == pageController) &&
			(owner.GetContentScrollView(NSDirectionalRectEdge.Top) is not { } currentSelection || currentSelection == scrollView))
			return;

		Reset();
		// Restoring the previous inset can synchronously call application code.
		if (GetSupportedScrollView(host) != scrollView || layout.Handler?.PlatformView != root ||
			pageController.NavigationController?.TopViewController != owner)
			return;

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
		if (host.Handler is IPlatformViewHandler { ViewController: { ParentViewController: null } child })
		{
			pageController.AddChildViewController(child);
			child.DidMoveToParentViewController(pageController);
			_childController = new(child);
		}

		if (host is VisualElement element)
		{
			_layout = new(layout);
			_registeredHost = new(element);
			layout.DescendantRemoved += OnDescendantRemoved;
			element.HandlerChanging += OnHostHandlerChanging;
		}

		scrollView.ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Always;
		// A synchronous Scrolled subscriber can reset the registration or select its own view.
		if (_scrollView != registration)
			return;

		var selection = owner.GetContentScrollView(NSDirectionalRectEdge.Top);
		if (selection is null)
		{
			_ownsContentScrollView = true;
			owner.SetContentScrollView(scrollView, NSDirectionalRectEdge.Top);
		}
		else if (selection != scrollView)
		{
			Reset();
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
	}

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
		if (_layout?.TryGetTarget(out var layout) == true)
			layout.DescendantRemoved -= OnDescendantRemoved;
		if (_registeredHost?.TryGetTarget(out var host) == true)
			host.HandlerChanging -= OnHostHandlerChanging;
		_layout = null;
		_registeredHost = null;

		if (_scrollView?.TryGetTarget(out var scrollView) == true && scrollView.Handle != IntPtr.Zero &&
			scrollView.ContentInsetAdjustmentBehavior == UIScrollViewContentInsetAdjustmentBehavior.Always)
			scrollView.ContentInsetAdjustmentBehavior = _previousBehavior;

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
		_host = null;
		_topChild = null;
		_arranging = false;
	}
}
