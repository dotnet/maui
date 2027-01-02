#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using PassKit;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items2
{
	public abstract class ItemsViewController2<TItemsView> : UICollectionViewController, IItemsUpdateObserver, IContentOffsetListener, Items.ILayoutInvalidationListener
	where TItemsView : ItemsView
	{
		public const int EmptyTag = 333;
		readonly WeakReference<TItemsView> _itemsView;

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		public Items.IItemsViewSource ItemsSource { get; protected set; }
		public TItemsView ItemsView => _itemsView.GetTargetOrDefault();

		// ItemsViewLayout provides an accessor to the typed UICollectionViewLayout. It's also important to note that the
		// initial UICollectionViewLayout which is passed in to the ItemsViewController2 (and accessed via the Layout property)
		// _does not_ get updated when the layout is updated for the CollectionView. That property only refers to the
		// original layout. So it's unlikely that you would ever want to use .Layout; use .ItemsViewLayout instead.
		// See https://developer.apple.com/documentation/uikit/uicollectionviewcontroller/1623980-collectionviewlayout
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		protected UICollectionViewLayout ItemsViewLayout { get; set; }

		bool _initialized;
		bool _isEmpty = true;
		bool _hasNoItems = true;
		bool _emptyViewDisplayed;
		bool _disposed;
		bool _isReconfiguringItems;
		bool _isRotating;
		bool _hostingControllerContainmentEnabled;
		bool _ownsControllerContainment;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe in test: MemoryTests.CarouselViewController2ControllerDoesNotLeakAfterNavigationPop")]
		NSObject _orientationObserver;

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		UIView _emptyUIView;
		VisualElement _emptyViewFormsElement;
		readonly Items.CellReuseIdCache _cellReuseIds = new();
		CGSize _previousContentSize;
		CollectionViewScrollAnchor _scrollAnchor;

		// The number of items when a scroll to the end of a view that doesn't follow its end still goes the rest of the way
		// after the next layout (see FinishScrollToEnd), or null when no scroll does.
		nint? _finishingScrollToEnd;
		int _forcedLayouts;
		int _scrollLayoutDepth;
		int _layoutInvalidationDepth;

		// Counts the scroll requests (see StartScrollRequest).
		int _scrollRequests;
		int _executingScrollRequest;

		// Counts the scroll animations UIKit reported ending (see ScrollAnimationEnded).
		int _scrollAnimationsEnded;

		// Whether UIKit is scrolling to an item for a ScrollTo, and the ScrollToStart or ScrollToEnd the app requested meanwhile,
		// which scrolls once it's done (see ScrollToItem).
		bool _scrollingToItem;
		(int Request, bool ToEnd, bool Animate)? _scrollToEdgeAfterScrollingToItem;

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		protected UICollectionViewDelegateFlowLayout Delegator { get; set; }

		protected UICollectionViewScrollDirection ScrollDirection { get; private set; } =
			UICollectionViewScrollDirection.Vertical;

		protected ItemsViewController2(TItemsView itemsView, UICollectionViewLayout layout) : base(layout)
		{
			_itemsView = new(itemsView);
			ItemsViewLayout = layout;
		}

		public void UpdateLayout(UICollectionViewLayout newLayout)
		{
			// Ignore calls to this method if the new layout is the same as the old one
			if (CollectionView.CollectionViewLayout == newLayout)
				return;

			if (newLayout is UICollectionViewCompositionalLayout compositionalLayout)
			{
				// Note: on carousel layout, the scroll direction is always vertical to achieve horizontal paging with snapping.
				// Thanks to it, we can use OrthogonalScrollingBehavior.GroupPagingCentered to scroll the section horizontally.
				// And even if CarouselView is vertically oriented, each section scrolls horizontally — which results in the carousel-style behavior.
				ScrollDirection = compositionalLayout.Configuration.ScrollDirection;
			}

			ItemsViewLayout = newLayout;
			_initialized = false;

			EnsureLayoutInitialized();

			if (_initialized)
			{
				// Reload the data so the currently visible cells are arranged according to the new layout
				ReloadData();
			}
		}

		protected override void Dispose(bool disposing)
		{
			if (_disposed)
				return;

			_disposed = true;

			if (disposing)
			{
				DisposeObserver();
				ItemsSource?.Dispose();

				((IUIViewLifeCycleEvents)CollectionView).MovedToWindow -= MovedToWindow;
				if (CollectionView is Items.MauiCollectionView invalidatedView)
				{
					invalidatedView.LayoutInvalidationListener = null;
				}
#if MACCATALYST
				if (CollectionView is Items.MauiCollectionView mauiCollectionView)
				{
					mauiCollectionView.ContentOffsetListener = null;
				}
#endif

				DetachFromHostingController();
				CollectionView.Delegate = null;
				Delegator?.Dispose();

				_emptyUIView?.Dispose();
				_emptyUIView = null;

				_emptyViewFormsElement = null;

				ItemsViewLayout?.Dispose();
				CollectionView?.Dispose();
			}

			base.Dispose(disposing);
		}

		public override UICollectionViewCell GetCell(UICollectionView collectionView, NSIndexPath indexPath)
		{
			// UIKit requires reconfiguration to dequeue the existing cell's reuse identifier,
			// even when a template selector returns a new template instance.
			var reuseId = _isReconfiguringItems
				? collectionView.CellForItem(indexPath)?.ReuseIdentifier
				: null;
			reuseId ??= GetNativeCellReuseId(indexPath);
			var cell = collectionView.DequeueReusableCell(reuseId, indexPath) as UICollectionViewCell;

			// We need to get the index path that is adjusted for the item source
			// Some ItemsView like CarouselView have a loop feature that will make the index path different from the item source
			var indexpathAdjusted = GetAdjustedIndexPathForItemSource(indexPath);

			if (cell is TemplatedCell2 TemplatedCell2)
			{
				TemplatedCell2.ScrollDirection = ScrollDirection;

				// Ensure this cell is treated as a regular item cell (not a supplementary view)
				TemplatedCell2.isSupplementaryView = false;
				TemplatedCell2.Bind(ItemsView.ItemTemplate, ItemsSource[indexpathAdjusted], ItemsView);
			}
			else if (cell is DefaultCell2 DefaultCell2)
			{
				DefaultCell2.Label.Text = ItemsSource[indexpathAdjusted].ToString();
				if (ItemsView is CollectionView)
					DefaultCell2.UpdateAccessibilityTraits(ItemsView, updateSelectionTraitForDefaultCell: false);
			}

			return cell;
		}

		public override nint GetItemsCount(UICollectionView collectionView, nint section)
		{
			// UIKit asks for NumberOfSections, which checks for an empty source, before it asks for
			// the item count of each section. A grouped source has one section per group, so checking
			// again here would scan the groups once per section on every reload.
			if (ItemsSource is not Items.ObservableGroupedSource)
			{
				CheckForEmptySource();
			}

			return ItemsSource.ItemCountInGroup(section);
		}

		void CheckForEmptySource()
		{
			var wasEmpty = _isEmpty;
			var hadNoItems = _hasNoItems;

			_hasNoItems = ItemsSource.HasNoItems();
			// Same result as IsEmptySource(), without counting the items a second time.
			_isEmpty = ItemsView is GroupableItemsView { IsGrouped: true }
				? ItemsSource.GroupCount == 0
				: _hasNoItems;

			if (wasEmpty != _isEmpty)
			{
				UpdateEmptyViewVisibility(_isEmpty);
			}

			if (hadNoItems && !_hasNoItems)
			{
				// If we're going from empty to having stuff, it's possible that we've never actually measured
				// a prototype cell and our itemSize or estimatedItemSize are wrong/unset
				// So trigger a constraint update; if we need a measurement, that will make it happen
				// TODO: Fix ItemsViewLayout.ConstrainTo(CollectionView.Bounds.Size);
			}
		}

		public override void ViewDidLoad()
		{
			base.ViewDidLoad();

			ItemsSource = CreateItemsViewSource();

			if (!(OperatingSystem.IsIOSVersionAtLeast(11) || OperatingSystem.IsMacCatalystVersionAtLeast(11)
#if TVOS
				|| OperatingSystem.IsTvOSVersionAtLeast(11)
#endif
			))
			{
				AutomaticallyAdjustsScrollViewInsets = false;
			}

			CollectionView.ScrollsToTop = true;

			RegisterViewTypes();

			EnsureLayoutInitialized();

			// Rotation doesn't invalidate a UICollectionViewCompositionalLayout by default (its
			// ShouldInvalidateLayoutForBoundsChange override returns false), so cells that were
			// already measured before the rotation can end up with stale/empty content 
			var weakController = new WeakReference<ItemsViewController2<TItemsView>>(this);
			UIDevice.CurrentDevice.BeginGeneratingDeviceOrientationNotifications();
			_orientationObserver = NSNotificationCenter.DefaultCenter.AddObserver(UIDevice.OrientationDidChangeNotification, _ => DeviceOrientationChanged(weakController));
		}

		static void DeviceOrientationChanged(WeakReference<ItemsViewController2<TItemsView>> weakController)
		{
			var orientation = UIDevice.CurrentDevice.Orientation;
			if (orientation is not (UIDeviceOrientation.Portrait
				or UIDeviceOrientation.PortraitUpsideDown
				or UIDeviceOrientation.LandscapeLeft
				or UIDeviceOrientation.LandscapeRight))
			{
				return;
			}

			if (weakController.TryGetTarget(out var controller))
			{
				controller._isRotating = true;
			}
		}

		public override void LoadView()
		{
			base.LoadView();
			var collectionView = new ReloadAwareCollectionView(CGRect.Empty, ItemsViewLayout);
			((IUIViewLifeCycleEvents)collectionView).MovedToWindow += MovedToWindow;
			collectionView.LayoutInvalidationListener = this;
			CollectionView = collectionView;
		}

		// Hidden CollectionViews skip incremental item updates. Neither item nor supplementary
		// layout should use the stale native item count before the visibility reload.
		internal bool ShouldUpdateCellLayout(Items.MauiCollectionView collectionView) =>
			collectionView.NeedsCellLayout &&
			(!collectionView.Hidden || ItemsView is not Microsoft.Maui.Controls.CollectionView);

		public override void ViewWillLayoutSubviews()
		{
			ScrollLayoutStarting();

			if (CollectionView is Items.MauiCollectionView { NeedsCellLayout: true } collectionView)
			{
				InvalidateLayoutIfItemsMeasureChanged();
				collectionView.NeedsCellLayout = false;
			}

			if (_isRotating)
			{
				_isRotating = false;

				// Force a genuine layout invalidation so cells are re-measured/re-rendered with
				// their new bounds after the rotation completes 
				CollectionView?.CollectionViewLayout?.InvalidateLayout();
			}

			base.ViewWillLayoutSubviews();
			LayoutEmptyView();
			InvalidateMeasureIfContentSizeChanged();
		}

		public override void ViewDidLayoutSubviews()
		{
			base.ViewDidLayoutSubviews();

			InvalidateMeasureIfContentSizeChanged(afterLayout: true);

			ScrollLayoutFinished();
			FinishScrollToEnd();
		}

		internal CollectionViewScrollAnchor ScrollAnchor => _scrollAnchor;

		/// <summary>
		/// Starts a scroll request: a <c>ScrollTo</c>, a <c>ScrollToStart</c> or <c>ScrollToEnd</c>, or a new
		/// <see cref="StructuredItemsView.AnchorMode"/> or set of items, which scroll to the edge they select.
		/// </summary>
		/// <returns>The request, for <see cref="IsLatestScrollRequest"/>.</returns>
		internal int StartScrollRequest() => ++_scrollRequests;
		internal int CurrentScrollRequest => _scrollRequests;
		internal int ScrolledNotificationDepth { get; set; }

		/// <summary>
		/// Gets whether <paramref name="request"/> is the latest scroll request. The app can make a newer one from what a
		/// request's scroll raises (its <c>Scrolled</c> event): the newer one wins, and the older one doesn't do what it would
		/// once its scroll returns (scroll again, keep the item in view, go the rest of the way once its animation ends).
		/// </summary>
		internal bool IsLatestScrollRequest(int request) => request == _scrollRequests;

		internal bool HasSupersededNativeScrollRequest =>
			_executingScrollRequest != 0 && !IsLatestScrollRequest(_executingScrollRequest);

		internal bool IsExecutingNativeScrollRequest => _executingScrollRequest != 0;

		internal virtual void NativeScrolled(bool reenteredScrolled)
		{
		}

		internal bool IsInScrollLayout =>
			_scrollLayoutDepth > 0 || _layoutInvalidationDepth > 0 ||
			CollectionView is Items.MauiCollectionView { IsLayingOutSubviews: true };

		void Items.ILayoutInvalidationListener.LayoutInvalidating() => _layoutInvalidationDepth++;

		void Items.ILayoutInvalidationListener.LayoutInvalidated()
		{
			_layoutInvalidationDepth--;
			OnLayoutInvalidated();
		}

		private protected virtual void OnLayoutInvalidated()
		{
		}

		internal void LayoutGroupHeaderIfNeeded(UICollectionView collectionView)
		{
			_scrollLayoutDepth++;
			try
			{
				collectionView.LayoutIfNeeded();
			}
			finally
			{
				_scrollLayoutDepth--;
			}
		}

		readonly struct NativeScrollRequestScope : IDisposable
		{
			readonly ItemsViewController2<TItemsView> _controller;
			readonly int _previousRequest;

			public NativeScrollRequestScope(ItemsViewController2<TItemsView> controller, int request)
			{
				_controller = controller;
				_previousRequest = controller._executingScrollRequest;
				controller._executingScrollRequest = request;
			}

			public void Dispose() => _controller._executingScrollRequest = _previousRequest;
		}

		/// <summary>
		/// Scrolls to an item for a <c>ScrollTo</c> request. UIKit can put the item back where this put it as it measures rows
		/// in a later layout, unless the view scrolled after this returned: a scroll the app requests from the <c>Scrolled</c>
		/// event this raises happens before, and UIKit undoes it. So a <c>ScrollToStart</c> or <c>ScrollToEnd</c> requested
		/// from there scrolls once this returns (see <see cref="ScrolledToItem"/>).
		/// </summary>
		/// <returns>
		/// Whether UIKit animates the scroll once this returns, and reports when the animation ends. It doesn't animate when the
		/// item is where the request puts it already, and never reports an end then, nor for a view that isn't in a window, which
		/// it scrolls at once. Before iOS and Mac Catalyst 17, which don't tell, this returns <see langword="false"/>.
		/// </returns>
		internal bool ScrollToItem(NSIndexPath indexPath, UICollectionViewScrollPosition scrollPosition, bool animated)
		{
			using var scrollRequest = new NativeScrollRequestScope(this, _scrollRequests);
			var scrollingToItem = _scrollingToItem;
			_scrollingToItem = true;
			try
			{
				CollectionView.ScrollToItem(indexPath, scrollPosition, animated);
			}
			finally
			{
				_scrollingToItem = scrollingToItem;
			}

			// An animation this replaced reported its end as this ran: whether one runs now is what tells.
			return animated
				&& (OperatingSystem.IsIOSVersionAtLeast(17, 4) || OperatingSystem.IsMacCatalystVersionAtLeast(17, 4))
				&& CollectionView.ScrollAnimating;
		}

		internal void StopScrollAnimation(int request)
		{
			using var scrollRequest = new NativeScrollRequestScope(this, request);
			CollectionView.SetContentOffset(CollectionView.ContentOffset, false);
		}

		internal bool ScrollToGroupHeaderOffset(CGPoint offset, bool animated, int request)
		{
			using var scrollRequest = new NativeScrollRequestScope(this, request);
			var scrollAnchor = _scrollAnchor;
			var animationsEnded = _scrollAnimationsEnded;
			bool animating = false;
			scrollAnchor?.ScrollRequesting();
			try
			{
				CollectionView.SetContentOffset(offset, animated);
				animating = animated && ((OperatingSystem.IsIOSVersionAtLeast(17, 4) || OperatingSystem.IsMacCatalystVersionAtLeast(17, 4))
					? CollectionView.ScrollAnimating
					: animationsEnded == _scrollAnimationsEnded);
				return animating;
			}
			finally
			{
				scrollAnchor?.ScrollRequested(CollectionView, IsLatestScrollRequest(request), animating);
			}
		}

		/// <summary>
		/// Called once a <c>ScrollTo</c> request's scroll returned and the request isn't the latest: scrolls to the edge the app
		/// requested meanwhile, if that's still the latest request.
		/// </summary>
		internal void ScrolledToItem()
		{
			if (_scrollingToItem || _scrollToEdgeAfterScrollingToItem is not { } scroll)
			{
				return;
			}

			_scrollToEdgeAfterScrollingToItem = null;
			if (!IsLatestScrollRequest(scroll.Request))
			{
				return;
			}

			if (scroll.ToEnd)
			{
				ScrollToEnd(scroll.Animate);
			}
			else
			{
				ScrollToStart(scroll.Animate);
			}
		}

		// Called as ScrollToStart or ScrollToEnd starts: while UIKit scrolls to an item, the scroll waits until it's done (see
		// ScrollToItem). Returns whether it waits. It's the latest request until the app makes another one.
		bool ScrollToEdgeAfterScrollingToItem(bool toEnd, bool animate)
		{
			if (!_scrollingToItem || ScrollDirection != UICollectionViewScrollDirection.Vertical)
			{
				return false;
			}

			_scrollToEdgeAfterScrollingToItem = (StartScrollRequest(), toEnd, animate);
			return true;
		}

		// UIKit lays the view out for a change in the items as the items source has it update the view, and can move the
		// content offset before it updates the content size: that's UIKit laying out, not a scroll.
		void IItemsUpdateObserver.ItemsUpdating() => ScrollLayoutStarting();

		void IItemsUpdateObserver.ItemsUpdated() => ScrollLayoutFinished();

		void ScrollLayoutStarting()
		{
			_scrollLayoutDepth++;
			_scrollAnchor?.LayoutStarting(CollectionView);
		}

		void ScrollLayoutFinished()
		{
			try
			{
				_scrollAnchor?.LayoutFinished(CollectionView, ItemsView as StructuredItemsView, ScrollDirection == UICollectionViewScrollDirection.Vertical);
			}
			finally
			{
				if (_scrollLayoutDepth > 0)
					_scrollLayoutDepth--;
			}
		}

		internal void UpdateAnchorMode()
		{
			var mode = ItemsView is StructuredItemsView structuredItemsView
				? structuredItemsView.AnchorMode & (ScrollAnchorMode.Start | ScrollAnchorMode.End)
				: ScrollAnchorMode.None;

			if (mode == ScrollAnchorMode.None)
			{
				// Turning anchoring off only stops following. It isn't a scroll: a scroll the app requested carries on to where
				// it was going. An edge the view starts to follow is a scroll to that edge, and stops it (below).
				// An animated ScrollToStart or ScrollToEnd the anchor followed on its way to the edge goes the rest of the way
				// once its animation ends, as for a view that doesn't follow that edge: UIKit measures the rows it brings into
				// view as it goes, which moves the edge past where it stops.
				var edgeAnimation = _scrollAnchor?.EdgeAnimation;
				var request = _scrollRequests;
				DetachScrollAnchor();

				// Not when the app requested a scroll as it heard the view no longer follows an edge: that one wins.
				if (edgeAnimation is { } animation && IsLatestScrollRequest(request))
				{
					var target = animation.Target;
					double contentHeight = CollectionView.ContentSize.Height;
					ScrollingToEdge(animation.Edge == ScrollAnchorMode.End
						? () => ScrollToEndAnimationEnded(from: double.NaN, target)
						: () => CollectionViewScrollAnchor.ScrollToStartOnceEnded(CollectionView, contentHeight));
				}

				return;
			}

			if (_scrollAnchor?.Edges == mode)
			{
				return;
			}

			// A layout that doesn't scroll vertically isn't anchored (see CollectionViewScrollAnchor): the mode has no effect on
			// it, and a scroll the app requested carries on to where it was going.
			var isVertical = ScrollDirection == UICollectionViewScrollDirection.Vertical;
			if (isVertical)
			{
				// It scrolls to the edge it selects: it's newer than any scroll requested before.
				StartScrollRequest();

#if MACCATALYST
				// It scrolls to an edge: a restore armed by an earlier ScrollTo (see MauiCollectionView) would scroll back.
				(CollectionView as Items.MauiCollectionView)?.ClearPendingScrollRestore();
#endif
				// So would what an earlier scroll left for when its animation ends, or for the next layout.
				ScrollingToEdge(null);
			}

			if (_scrollAnchor is null)
			{
				_scrollAnchor = new CollectionViewScrollAnchor(mode);
#if MACCATALYST
				// The controller hears of every change of the content offset only while it anchors (see
				// IContentOffsetListener.ContentOffsetChanged): on every scroll tick of a view that doesn't, that's for nothing.
				if (CollectionView is Items.MauiCollectionView mauiCollectionView)
				{
					mauiCollectionView.ContentOffsetListener = this;
				}
#endif
				CollectionView.SetNeedsLayout();
			}
			else
			{
				_scrollAnchor.UpdateMode(CollectionView, mode);
			}

			// And an animated scroll would carry on to where it was going, also when the view is at the edge it follows now and
			// nothing scrolls it there: stop it where it is. A drag or a deceleration is the user's, and carries on.
			if (isVertical && !CollectionView.Dragging && !CollectionView.Decelerating)
			{
				CollectionView.SetContentOffset(CollectionView.ContentOffset, false);
			}
		}

		internal void DetachScrollAnchor()
		{
			_scrollAnchor?.Detach(CollectionView, ItemsView as StructuredItemsView);
			_scrollAnchor = null;
#if MACCATALYST
			if (CollectionView is Items.MauiCollectionView mauiCollectionView)
			{
				mauiCollectionView.ContentOffsetListener = null;
			}
#endif
		}

		internal bool ScrollToStart(bool animate)
		{
			if (ScrollToEdgeAfterScrollingToItem(toEnd: false, animate))
			{
				return true;
			}

			if (!PrepareScrollToEdge(out var request))
			{
				return false;
			}

			// The app can request another scroll from the Scrolled event laying the view out raised: that one wins.
			if (!IsLatestScrollRequest(request))
			{
				return true;
			}

			using var scrollRequest = new NativeScrollRequestScope(this, request);
			var scrollAnchor = _scrollAnchor;
			if (scrollAnchor is not null && scrollAnchor.CanFollow(ScrollAnchorMode.Start))
			{
				scrollAnchor.ScrollToStart(CollectionView, ItemsView as StructuredItemsView, animate);
				return true;
			}

			// A scroll the app requests: an anchor that follows the end judges where it lands.
			var animating = false;
			var animationsEnded = _scrollAnimationsEnded;
			double contentHeight = CollectionView.ContentSize.Height;
			scrollAnchor?.ScrollRequesting();
			try
			{
				// UIKit doesn't animate a view that isn't in a window: it scrolls the view to the start, and reports that the
				// animation ended before this returns. Nothing is left to do then.
				animating = CollectionViewScrollAnchor.ScrollToStartOnce(CollectionView, animate) && animationsEnded == _scrollAnimationsEnded;
			}
			finally
			{
				scrollAnchor?.ScrollRequested(CollectionView, IsLatestScrollRequest(request), animating);
			}

			if (animating && IsLatestScrollRequest(request))
			{
				var collectionView = CollectionView;
				ScrollingToEdge(() => CollectionViewScrollAnchor.ScrollToStartOnceEnded(collectionView, contentHeight));
			}

			return true;
		}

		internal bool ScrollToEnd(bool animate)
		{
			if (ScrollToEdgeAfterScrollingToItem(toEnd: true, animate))
			{
				return true;
			}

			if (!PrepareScrollToEdge(out var request))
			{
				return false;
			}

			// The app can request another scroll from the Scrolled event laying the view out raised: that one wins.
			if (!IsLatestScrollRequest(request))
			{
				return true;
			}

			using var scrollRequest = new NativeScrollRequestScope(this, request);
			var scrollAnchor = _scrollAnchor;
			if (scrollAnchor is not null && scrollAnchor.CanFollow(ScrollAnchorMode.End))
			{
				scrollAnchor.ScrollToEnd(CollectionView, ItemsView as StructuredItemsView, animate);
				return true;
			}

			// A scroll the app requests: an anchor that follows the start judges where it lands.
			double? target = null;
			var from = (double)CollectionView.ContentOffset.Y;
			var animationsEnded = _scrollAnimationsEnded;
			scrollAnchor?.ScrollRequesting();
			try
			{
				if (animate)
				{
					// UIKit doesn't animate a view that isn't in a window: it scrolls the view to the end as laid out, and
					// reports that the animation ended before this returns. It goes the rest of the way as from the end as laid
					// out (below).
					target = CollectionViewScrollAnchor.AnimateToEndOnce(CollectionView);
					if (animationsEnded != _scrollAnimationsEnded)
					{
						target = null;
					}
				}
				else
				{
					// Scroll to the end as laid out in the next layout, and the rest of the way in the ones after, once the rows
					// there are measured (see FinishScrollToEnd). The app can request another scroll from the Scrolled event either
					// raises: that one wins.
					FinishingScrollToEnd();
					_forcedLayouts++;
					try
					{
						CollectionView.LayoutIfNeeded();
						CollectionView.LayoutIfNeeded();
					}
					finally
					{
						_forcedLayouts--;
					}

					// UIKit can measure the rows there in a layout pass of its own, after the ones forced here: finish in one.
					if (_finishingScrollToEnd is not null)
					{
						CollectionView.SetNeedsLayout();
					}
				}
			}
			finally
			{
				scrollAnchor?.ScrollRequested(CollectionView, IsLatestScrollRequest(request), target is not null);
			}

			// The app can request another scroll from the Scrolled event this one raised: that one wins.
			if (!IsLatestScrollRequest(request))
			{
				return true;
			}

			if (target is double end)
			{
				ScrollingToEdge(() => ScrollToEndAnimationEnded(from, end));
			}
			else if (animate)
			{
				// At the end as laid out, or scrolled there without animating: it still goes the rest of the way if measuring
				// the rows there moves the end.
				FinishingScrollToEnd();
			}

			return true;
		}

		// Called when the animated scroll to the end of a view that doesn't follow its end has stopped. UIKit measures the
		// rows the animation brought into view as it lays them out, which moves the end past where the animation stopped:
		// go the rest of the way once it has. Measuring rows only moves the view and its end further on, so a view that is
		// back before where the animation stopped was scrolled away, as a tap on the status bar scrolls to the top.
		//
		// Started from the Scrolled event of the last step of another animation, as when the app scrolls to the end as soon as
		// a scroll to the start gets there, it can hear UIKit report that animation's end before it has moved: it waits for its own.
		// From is where the animation started, or NaN for one already on its way.
		void ScrollToEndAnimationEnded(double from, double target)
		{
			var offset = (double)CollectionView.ContentOffset.Y;
			if (offset >= target - 0.5)
			{
				FinishingScrollToEnd();
			}
			else if (Math.Abs(offset - from) <= 0.5)
			{
				ScrollingToEdge(() => ScrollToEndAnimationEnded(from, target));
			}
		}

		void FinishingScrollToEnd()
		{
			_finishingScrollToEnd = CountItems();
			CollectionView.SetNeedsLayout();
		}

		// Called once the view is laid out. A scroll to the end goes the rest of the way to the end, which the layout moves as
		// it measures the rows the scroll brought into view, until a layout UIKit runs on its own leaves the end where it is: a
		// layout forced right after the scroll may not have measured them yet. It doesn't follow items added or removed
		// meanwhile: those aren't the rows it scrolled to. It stops for a newer scroll request, which the app can make from the
		// Scrolled event its own scroll raises (see ScrollingToEdge).
		void FinishScrollToEnd()
		{
			if (_finishingScrollToEnd is not nint count)
			{
				return;
			}

			_finishingScrollToEnd = null;
			if (ScrollDirection != UICollectionViewScrollDirection.Vertical || count != CountItems())
			{
				return;
			}

			// The scroll brings rows into view: look again once the layout it causes has measured them.
			_finishingScrollToEnd = count;
			if (CollectionViewScrollAnchor.SetOffsetToEnd(CollectionView, animated: false) is null)
			{
				if (_forcedLayouts == 0)
				{
					_finishingScrollToEnd = null;
				}
			}
			else if (_finishingScrollToEnd is not null)
			{
				CollectionView.SetNeedsLayout();
			}
		}

		nint CountItems()
		{
			nint count = 0;
			var sections = CollectionView.NumberOfSections();
			for (nint section = 0; section < sections; section++)
			{
				count += CollectionView.NumberOfItemsInSection(section);
			}

			return count;
		}

		// Starts a scroll to an edge of the content, which the view makes in a vertical layout: returns whether it does, and
		// the request it starts, which the caller checks is still the latest.
		bool PrepareScrollToEdge(out int request)
		{
			request = 0;
			if (ScrollDirection != UICollectionViewScrollDirection.Vertical)
			{
				return false;
			}

			// It's newer than any scroll requested before.
			request = StartScrollRequest();

#if MACCATALYST
			// A new scroll request: a restore armed by an earlier ScrollTo (see MauiCollectionView) would scroll back.
			(CollectionView as Items.MauiCollectionView)?.ClearPendingScrollRestore();
#endif

			// So would a correction an earlier animated ScrollTo, ScrollToStart or ScrollToEnd left for when its animation ends.
			ScrollingToEdge(null);

			// And the animation itself would carry on to where that scroll was going, even when the view is at the edge
			// already and this one doesn't move it: stop it where it is.
			CollectionView.SetContentOffset(CollectionView.ContentOffset, false);

			// It scrolls to the edge as laid out: lay the view out now. That can raise Scrolled, from which the app can request
			// another scroll, which wins (see IsLatestScrollRequest).
			CollectionView.LayoutIfNeeded();
			return true;
		}

		/// <summary>
		/// Called as <see cref="ScrollToStart"/> or <see cref="ScrollToEnd"/> starts, and again once either started an
		/// animated scroll to an edge the view doesn't follow, with what to do when that animation ends. It's also called
		/// with <see langword="null"/> when the user starts dragging or the app requests another scroll: those stop an
		/// earlier scroll to the end from going the rest of the way, and an animated scroll a request started from scrolling
		/// as a fling does (see <see cref="CollectionViewScrollAnchor.ScrollRequested"/>). A controller told when a scroll
		/// animation ends replaces what it does then: nothing, or <paramref name="animationEnded"/>.
		/// </summary>
		internal virtual void ScrollingToEdge(Action animationEnded)
		{
			_finishingScrollToEnd = null;
			if (animationEnded is null)
			{
				_scrollAnchor?.RequestedScrollEnded(CollectionView);
			}
		}

		/// <summary>
		/// Called when UIKit reports that a scroll animation ended: one that got where it was going, one a scroll stopped, or
		/// one UIKit didn't run, as for a view that isn't in a window, which it reports as it scrolls the view. An animated
		/// scroll a request started no longer scrolls as a fling does (see <see cref="CollectionViewScrollAnchor.ScrollRequested"/>),
		/// and one to the edge the view follows that a scroll stopped short is judged by where it stopped (see
		/// <see cref="CollectionViewScrollAnchor.ScrollAnimationEnded"/>).
		/// </summary>
		internal void ScrollAnimationEnded()
		{
			_scrollAnimationsEnded++;
			_scrollAnchor?.ScrollAnimationEnded(CollectionView);
		}

		void InvalidateLayoutIfItemsMeasureChanged()
		{
			var collectionView = CollectionView;
			var visibleCells = collectionView.VisibleCells;
			List<NSIndexPath> invalidatedIndexPaths = null;

			var visibleCellsLength = visibleCells.Length;
			for (int n = 0; n < visibleCellsLength; n++)
			{
				if (visibleCells[n] is TemplatedCell2 { MeasureInvalidated: true } cell)
				{
					var indexPath = collectionView.IndexPathForCell(cell);
					if (indexPath is not null && Items.IndexPathHelpers.IsIndexPathValid(ItemsSource, indexPath))
					{
						invalidatedIndexPaths ??= [];
						invalidatedIndexPaths.Add(indexPath);
					}
				}
			}

			if (invalidatedIndexPaths is not null)
			{
				var indexPathsArray = invalidatedIndexPaths.ToArray();

				// Workaround for layout issue observed on iPadOS 18+ with UICollectionViewCompositionalLayout
				// where self-sizing cells can cause scroll position jumps during invalidation
				if (ShouldApplyCellReConfiguration())
				{
					// Wrap in PerformWithoutAnimation to prevent ReconfigureItems from animating
					// the scroll position adjustment that would otherwise occur during the layout pass.
					UIView.PerformWithoutAnimation(() =>
					{
						var wasReconfiguringItems = _isReconfiguringItems;
						_isReconfiguringItems = true;
						try
						{
							// Reconfigure size changes without recreating the existing cells.
							collectionView.ReconfigureItems(indexPathsArray);
						}
						finally
						{
							_isReconfiguringItems = wasReconfiguringItems;
						}
					});
				}

				var layoutInvalidationContext = new UICollectionViewLayoutInvalidationContext();
				layoutInvalidationContext.InvalidateItems(indexPathsArray);
				collectionView.CollectionViewLayout.InvalidateLayout(layoutInvalidationContext);
			}
		}

		static bool ShouldApplyCellReConfiguration()
		{
			return OperatingSystem.IsIOSVersionAtLeast(15);
		}

		// Mac Catalyst can move the content offset without telling the scroll view delegate or laying the view out, as it can
		// when the window changes: the anchor looks again. Only Mac Catalyst observes the content offset (see
		// MauiCollectionView.ContentOffsetListener).
		void IContentOffsetListener.ContentOffsetChanged() => _scrollAnchor?.OffsetObserved(CollectionView);

		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		private void MovedToWindow(object sender, EventArgs e)
		{
			if (CollectionView?.Window != null)
			{
				AttachToHostingController();
				AttachingToWindow();
			}
			else
			{
				DetachingFromWindow();
				DetachFromHostingController();
			}
		}

		void AttachToHostingController()
		{
			if (!_hostingControllerContainmentEnabled ||
				OperatingSystem.IsMacCatalyst() || !OperatingSystem.IsIOSVersionAtLeast(26) ||
				ItemsView is not Microsoft.Maui.Controls.CollectionView ||
				ParentViewController is not null || ViewIfLoaded?.Superview is not UIView superview ||
				superview.FindResponder<UIViewController>() is not UIViewController parent || parent == this ||
				parent is UINavigationController or UITabBarController or UISplitViewController or UIPageViewController)
			{
				return;
			}

			// MAUI inserts the native view; UIKit also needs the owning controller in its hierarchy.
			parent.AddChildViewController(this);
			_ownsControllerContainment = true;
			DidMoveToParentViewController(parent);
		}

		internal void SetHostingControllerContainmentEnabled(bool enabled)
		{
			_hostingControllerContainmentEnabled = enabled;
			if (!enabled)
			{
				DetachFromHostingController();
			}
		}

		void DetachFromHostingController()
		{
			if (!_ownsControllerContainment)
			{
				return;
			}

			_ownsControllerContainment = false;
			if (ParentViewController is not null)
			{
				WillMoveToParentViewController(null);
				RemoveFromParentViewController();
			}
		}

		internal void ReloadData()
		{
			(ItemsSource as Items.ObservableGroupedSource)?.ReconcileDeferredGroups();
			// Reset cached first item size when reloading data
			if (ItemsView.Handler is CollectionViewHandler2 handler)
			{
				handler.SetCachedFirstItemSize(CoreGraphics.CGSize.Empty);
			}

			CollectionView.ReloadData();
		}

		internal void ReloadDataForVisibility()
		{
			ReloadData();
			// UIKit can defer data-source callbacks while the collection has zero bounds.
			CheckForEmptySource();
		}

		internal void DisposeItemsSource()
		{
			ItemsSource?.Dispose();
			ItemsSource = new Items.EmptySource();
			ReloadData();
		}

		// remove the orientation observer when the controller is disposed to avoid a memory leak
		internal void DisposeObserver()
		{
			if (_orientationObserver is null)
			{
				return;
			}

			NSNotificationCenter.DefaultCenter.RemoveObserver(_orientationObserver);
			_orientationObserver = null;
			UIDevice.CurrentDevice.EndGeneratingDeviceOrientationNotifications();
		}

		void EnsureLayoutInitialized()
		{
			if (_initialized)
			{
				return;
			}

			_initialized = true;

			Delegator = CreateDelegator();
			CollectionView.Delegate = Delegator;

			// UIKit lays the view out for the new layout, and can move the content offset before it updates the content size.
			ScrollLayoutStarting();
			try
			{
				var contentOffset = CollectionView.ContentOffset;

				CollectionView.SetCollectionViewLayout(ItemsViewLayout, false);

				// UIKit already preserves scrolled content when replacing the layout.
				// Only restore the offset at the origin, where self-sizing can shift the first item out of view.
				if (contentOffset == CGPoint.Empty && CollectionView.ContentOffset != contentOffset)
				{
					(Delegator as IScrollTrackingDelegator)?.ResetScrollTracking();
					CollectionView.ContentOffset = contentOffset;
				}
			}
			finally
			{
				ScrollLayoutFinished();
			}

			UpdateEmptyView();
		}

		protected virtual UICollectionViewDelegateFlowLayout CreateDelegator()
		{
			return new ItemsViewDelegator2<TItemsView, ItemsViewController2<TItemsView>>(ItemsViewLayout, this);
		}

		protected virtual Items.IItemsViewSource CreateItemsViewSource()
		{
			return Items.ItemsSourceFactory.Create(ItemsView.ItemsSource, this, ItemsView is SelectableItemsView { IsItemTapEnabled: true });
		}

		public virtual void UpdateItemsSource()
		{
			// What an earlier ScrollTo, ScrollToStart or ScrollToEnd left for later was for the old items: the new items are
			// newer, also than a scroll that raised the Scrolled event the app replaced the items from.
			StartScrollRequest();
			ScrollingToEdge(null);

			ItemsSource?.Dispose();
			ItemsSource = CreateItemsViewSource();

			ReloadData();
			CollectionView.CollectionViewLayout.InvalidateLayout();

			// UIKit can defer data-source callbacks while the collection has zero bounds.
			// Refresh emptiness before measuring so a collapsed collection can grow again.
			CheckForEmptySource();

			// New items start at their end, as the view did when it first appeared. Start over before resetting the offset:
			// the app can request a scroll from the Scrolled event that raises, which is newer.
			_scrollAnchor?.Reset(CollectionView);

			// iOS/MacCatalyst: UIKit does not reset ContentOffset during ReloadData.
			// ResetScrollTracking must run before the assignment so the UIKit-triggered
			// scrollViewDidScroll callback computes delta from zero, not the stale previous offset.
			var startOffset = Items.MauiCollectionView.GetStartContentOffset(CollectionView);
			if (CollectionView.ContentOffset != startOffset)
			{
				(Delegator as IScrollTrackingDelegator)?.ResetScrollTracking();
				CollectionView.ContentOffset = startOffset;
			}

			(ItemsView as IView)?.InvalidateMeasure();
		}

		public virtual void UpdateFlowDirection()
		{
			if (ItemsView.Handler.PlatformView is UIView itemsView)
			{
				itemsView.UpdateFlowDirection(ItemsView);
				foreach (var child in ItemsView.LogicalChildrenInternal)
				{
					// Skip the empty view element — its flow direction is handled
					// separately in AlignEmptyView to avoid double application
					if (child == _emptyViewFormsElement)
					{
						continue;
					}

					if (child is VisualElement ve && ve.Handler?.PlatformView is UIView view)
					{
						view.UpdateFlowDirection(ve);
					}
				}

				// If we don't have an ItemTemplate, then we need to update the default cell's flow direction
				if (ItemsView.ItemTemplate is null && CollectionView?.VisibleCells is UICollectionViewCell[] visibleCells)
				{
					foreach (var cell in visibleCells.OfType<DefaultCell2>())
					{
						cell.Label.UpdateFlowDirection(ItemsView);
					}
				}

				CollectionView.UpdateFlowDirection(ItemsView);
			}

			if (_emptyViewDisplayed)
			{
				UpdateEmptyViewFlowDirection();
				AlignEmptyView();
			}

			Layout.InvalidateLayout();
		}

		public override nint NumberOfSections(UICollectionView collectionView)
		{
			// https://github.com/dotnet/maui/issues/26997
			// On iOS versions 15 and 16, this method is called immediately after the base LoadView method is invoked.
			// At this point, ItemsSource was not set, which caused a crash when accessed.
			// To handle this scenario, we check if ItemsSource is null before proceeding.
			// In iOS 17 and later versions, this behavior works properly, as the method is no longer called prematurely.
			// To ensure compatibility with older iOS versions, we include this null check and return 0 if ItemsSource is null.
			if (ItemsSource == null)
			{
				return 0;
			}

			CheckForEmptySource();
			return ItemsSource.GroupCount;
		}


		public virtual NSIndexPath GetIndexForItem(object item)
		{
			return ItemsSource.GetIndexForItem(item);
		}

		protected object GetItemAtIndex(NSIndexPath index)
		{
			return ItemsSource[index];
		}

		protected virtual string DetermineCellReuseId(NSIndexPath indexPath)
		{
			if (ItemsView.ItemTemplate != null)
			{
				var item = ItemsSource[indexPath];

				var dataTemplate = ItemsView.ItemTemplate.SelectDataTemplate(item, ItemsView);

				(Type cellType, var cellTypeReuseId) = DetermineTemplatedCellType();

				return _cellReuseIds.GetOrRegisterTemplatedReuseId(
					CollectionView,
					cellType,
					cellTypeReuseId,
					ScrollDirection == UICollectionViewScrollDirection.Horizontal,
					dataTemplate.Id,
					static (typeReuseId, isHorizontal, templateId) =>
						$"{typeReuseId}.{(isHorizontal ? "Horizontal" : "Vertical")}.{templateId}");
			}

			return _cellReuseIds.GetManagedReuseId(ScrollDirection == UICollectionViewScrollDirection.Horizontal ? HorizontalDefaultCell2.ReuseId : VerticalDefaultCell2.ReuseId);
		}

		internal NSString GetNativeCellReuseId(NSIndexPath indexPath)
			=> _cellReuseIds.GetNativeReuseId(DetermineCellReuseId(indexPath));

		private protected virtual (Type CellType, string CellTypeReuseId) DetermineTemplatedCellType()
			=> (typeof(TemplatedCell2), TemplatedCell2.ReuseId);

		protected virtual void RegisterViewTypes()
		{
			CollectionView.RegisterClassForCell(typeof(HorizontalDefaultCell2), HorizontalDefaultCell2.ReuseId);
			CollectionView.RegisterClassForCell(typeof(VerticalDefaultCell2), VerticalDefaultCell2.ReuseId);
			CollectionView.RegisterClassForCell(typeof(HorizontalCell2), HorizontalCell2.ReuseId);
			CollectionView.RegisterClassForCell(typeof(VerticalCell2), VerticalCell2.ReuseId);
		}

		protected abstract bool IsHorizontal { get; }

		protected virtual CGRect DetermineEmptyViewFrame()
		{
			return new CGRect(CollectionView.Frame.X, CollectionView.Frame.Y,
				CollectionView.Frame.Width, CollectionView.Frame.Height);
		}

		void InvalidateMeasureIfContentSizeChanged(bool afterLayout = false)
		{
			if (CollectionView?.CollectionViewLayout?.CollectionViewContentSize is not { } contentSize)
			{
				return;
			}

			// Native bounds and self-sized content can differ by floating-point rounding.
			const double sizeTolerance = 0.001;
			if (afterLayout && CollectionView.Bounds is { } currentBounds &&
				(IsHorizontal ? contentSize.Width > currentBounds.Width + sizeTolerance : contentSize.Height > currentBounds.Height + sizeTolerance))
			{
				// Leave overflowing estimates for the pre-layout check. Caching them here
				// can prevent an unconstrained collection inside a ScrollView from growing.
				// UIKit need not schedule another pass when only its content size changed.
				if (_initialized && contentSize != _previousContentSize)
				{
					CollectionView.SetNeedsLayout();
				}

				return;
			}

			var previousContentSize = _previousContentSize;
			_previousContentSize = contentSize;

			bool widthChanged = previousContentSize.Width != contentSize.Width;
			bool heightChanged = previousContentSize.Height != contentSize.Height;

			if (_initialized && (widthChanged || heightChanged))
			{
				if (CollectionView?.Bounds is not { } bounds)
				{
					return;
				}

				var cvWidth = bounds.Width + sizeTolerance;
				var cvHeight = bounds.Height + sizeTolerance;
				bool invalidate = false;

				// If both the previous content size and the current content size are larger
				// than the UICollectionView size, then we know that we're already maxed out and the 
				// CollectionView items are scrollable. There's no reason to force an invalidation
				// of the CollectionView to expand/contract it.

				// If either size is smaller than that, we need to invalidate to ensure that the 
				// CollectionView is re-measured and set to the correct size.

				if (widthChanged && (contentSize.Width <= cvWidth || previousContentSize.Width <= cvWidth))
				{
					invalidate = true;
				}
				else if (heightChanged && (contentSize.Height <= cvHeight || previousContentSize.Height <= cvHeight))
				{
					invalidate = true;
				}

				if (invalidate)
				{
					(ItemsView as IView)?.InvalidateMeasure();
				}
			}
		}

		internal Size GetSize()
		{
			if (_emptyViewDisplayed)
			{
				// Preserve empty-slot measurement independently of the template's rendered size.
				return _emptyViewSlotSize.ToSize();
			}

			return CollectionView.CollectionViewLayout.CollectionViewContentSize.ToSize();
		}

		// True when the CV has no items AND no EmptyView is showing.
		// Uses _isEmpty field (defaults to true, updated in CheckForEmptySource) rather than
		// ItemsSource?.ItemCount == 0 to correctly handle a null ItemsSource.
		// Exposed so the handler can avoid the expansive-size fallback without
		// reaching into _emptyViewDisplayed or ItemsSource directly.
		internal bool IsEmpty
		{
			get
			{
				// On macOS 27, UIKit can defer data-source callbacks until the CollectionView
				// has usable bounds. Therefore, _isEmpty may still have its initial value
				// during the first measurement.
				if (OperatingSystem.IsMacCatalystVersionAtLeast(27, 0))
				{
					return (ItemsSource?.ItemCount ?? 0) == 0 && !_emptyViewDisplayed;
				}

				return _isEmpty && !_emptyViewDisplayed;
			}
		}

		internal UICollectionViewScrollDirection GetScrollDirection()
		{
			return ScrollDirection;
		}

		internal void UpdateView(object view, DataTemplate viewTemplate, ref UIView uiView, ref VisualElement formsElement)
		{
			// Is view set on the ItemsView?
			if (view is null && (viewTemplate is null || viewTemplate is DataTemplateSelector))
			{
				if (formsElement != null)
				{
					//Platform.GetRenderer(formsElement)?.DisposeRendererAndChildren();
				}

				uiView = null;
				formsElement?.Handler?.DisconnectHandler();
				formsElement = null;
			}
			else
			{
				// Create the native renderer for the view, and keep the actual Forms element (if any)
				// around for updating the layout later
				(uiView, formsElement) = Items.TemplateHelpers.RealizeView(view, viewTemplate, ItemsView);
			}
		}

		internal void UpdateEmptyView()
		{
			if (!_initialized)
			{
				return;
			}

			// Get rid of the old view
			TearDownEmptyView();

			// Set up the new empty view
			UpdateView(ItemsView?.EmptyView, ItemsView?.EmptyViewTemplate, ref _emptyUIView, ref _emptyViewFormsElement);

			// We may need to show the updated empty view
			UpdateEmptyViewVisibility(IsEmptySource());
		}

		bool IsEmptySource()
		{
			if (ItemsSource is null)
			{
				return true;
			}

			return ItemsView is GroupableItemsView { IsGrouped: true }
				? ItemsSource.GroupCount == 0
				: ItemsSource.ItemCount == 0;
		}

		void UpdateEmptyViewVisibility(bool isEmpty)
		{
			if (!_initialized)
			{
				return;
			}

			if (isEmpty)
			{
				ShowEmptyView();
			}
			else
			{
				HideEmptyView();
			}
		}

		void AlignEmptyView()
		{
			if (_emptyUIView == null)
			{
				return;
			}

			// Keep the empty view inside the collection view so its pan gesture can drive pull-to-refresh.
			// In RTL, cancel the collection layout's coordinate-system flip; content flow direction is applied below.
			var transform = CollectionView.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft
				? CGAffineTransform.MakeScale(-1, 1)
				: CGAffineTransform.MakeIdentity();

			if (!_emptyUIView.Transform.Equals(transform))
			{
				_emptyUIView.Transform = transform;
			}
		}

		void UpdateEmptyViewFlowDirection()
		{
			if (_emptyViewFormsElement is not null)
			{
				if (_emptyViewFormsElement.Handler?.PlatformView is UIView emptyView)
				{
					emptyView.UpdateFlowDirection(_emptyViewFormsElement);
				}
			}
			else if (_emptyUIView is UILabel label)
			{
				// For UILabel, set the text alignment to center to ensure consistent behavior with Windows and Android
				label.TextAlignment = UITextAlignment.Center;
				label.SemanticContentAttribute = ItemsView.FlowDirection switch
				{
					FlowDirection.RightToLeft => UISemanticContentAttribute.ForceRightToLeft,
					FlowDirection.LeftToRight => UISemanticContentAttribute.ForceLeftToRight,
					_ => CollectionView.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft
						? UISemanticContentAttribute.ForceRightToLeft
						: UISemanticContentAttribute.ForceLeftToRight
				};
			}
		}

		void ShowEmptyView()
		{
			if (_emptyViewDisplayed || _emptyUIView == null)
			{
				return;
			}

			_emptyUIView.Tag = EmptyTag;
			CollectionView.AddSubview(_emptyUIView);

			if (((IElementController)ItemsView).LogicalChildren.IndexOf(_emptyViewFormsElement) == -1)
			{
				ItemsView.AddLogicalChild(_emptyViewFormsElement);
			}

			UpdateEmptyViewFlowDirection();
			LayoutEmptyView();

			_emptyViewDisplayed = true;
		}

		void HideEmptyView()
		{
			if (!_emptyViewDisplayed || _emptyUIView == null)
			{
				return;
			}

			_emptyUIView.RemoveFromSuperview();

			_emptyViewDisplayed = false;
		}

		void TearDownEmptyView()
		{
			HideEmptyView();

			// RemoveLogicalChild will trigger a disposal of the native view and its content
			ItemsView.RemoveLogicalChild(_emptyViewFormsElement);

			_emptyUIView = null;
			_emptyViewFormsElement = null;
			_emptyViewSlotSize = CGSize.Empty;
		}

		virtual internal CGRect LayoutEmptyView()
		{
			if (!_initialized || _emptyUIView == null || _emptyUIView.Superview == null)
			{
				return CGRect.Empty;
			}

			var frame = DetermineEmptyViewFrame();
			_emptyViewSlotSize = frame.Size;
			var isWrapped = _emptyUIView is GeneralWrapperView;
			var nativeFrame = frame;

			// Direct templates use collection-local coordinates, retaining the header offset.
			if (!isWrapped && _emptyViewFormsElement != null)
			{
				nativeFrame.X = CollectionView.Bounds.X;
				nativeFrame.Y -= CollectionView.Frame.Y;
			}

			// Frame is only defined without the RTL transform; AlignEmptyView restores it below.
			_emptyUIView.Transform = CGAffineTransform.MakeIdentity();

			if (frame.Width > 0 && frame.Height > 0 && _emptyViewFormsElement != null &&
				((IElementController)ItemsView).LogicalChildren.IndexOf(_emptyViewFormsElement) != -1)
			{
				_emptyViewFormsElement.Measure(frame.Width, frame.Height);

				// Only wrapped content uses local coordinates; templates are direct CollectionView children.
				var bounds = isWrapped ? new Rect(0, 0, frame.Width, frame.Height) : nativeFrame.ToRectangle();
				_emptyViewFormsElement.Arrange(bounds);

				if (!isWrapped)
				{
					var clippedFrame = CGRect.Intersect(_emptyUIView.Frame, nativeFrame);
					nativeFrame = clippedFrame.IsEmpty
						? new CGRect(nativeFrame.Location, CGSize.Empty)
						: clippedFrame;
				}
			}

			if (!_emptyUIView.Frame.Equals(nativeFrame))
			{
				_emptyUIView.Frame = nativeFrame;
			}

			AlignEmptyView();

			return frame;
		}

		internal protected virtual void UpdateVisibility()
		{
			if (ItemsView is not IView itemsView)
				return;

			if (itemsView.Visibility == Visibility.Visible)
			{
				if (CollectionView.Hidden)
				{
					(ItemsSource as Items.ObservableGroupedSource)?.ReconcileDeferredGroups();
					CollectionView.ReloadData();
					CollectionView.Hidden = false;
					Layout.InvalidateLayout();
					CollectionView.LayoutIfNeeded();
				}
			}
			else
			{
				CollectionView.Hidden = true;
			}
		}

		private protected virtual void AttachingToWindow()
		{

		}

		private protected virtual void DetachingFromWindow()
		{
		}

		private protected virtual NSIndexPath GetAdjustedIndexPathForItemSource(NSIndexPath indexPath)
		{
			return indexPath;
		}

		internal virtual void CellDisplayingEndedFromDelegate(UICollectionViewCell cell, NSIndexPath indexPath)
		{
			if (cell is TemplatedCell2 templatedCell2 &&
				(templatedCell2.PlatformHandler?.VirtualView as View)?.BindingContext is { } bindingContext)
			{
				// We want to unbind a cell that is no longer present in the items source. Unfortunately
				// it's too expensive to check directly, so let's check that the current binding context
				// matches the item at a given position.

				indexPath = GetAdjustedIndexPathForItemSource(indexPath);

				var itemsSource = ItemsSource;
				if (itemsSource is null ||
					!Items.IndexPathHelpers.IsIndexPathValid(itemsSource, indexPath) ||
					!Equals(itemsSource[indexPath], bindingContext))
				{
					templatedCell2.Unbind();
				}
			}
		}
	}
}
