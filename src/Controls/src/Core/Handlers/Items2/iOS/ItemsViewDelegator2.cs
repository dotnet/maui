#nullable disable
using System;
using System.Diagnostics.CodeAnalysis;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Platform;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items2
{
	public class ItemsViewDelegator2<TItemsView, TViewController> : UICollectionViewDelegateFlowLayout, IScrollTrackingDelegator
		where TItemsView : ItemsView
		where TViewController : ItemsViewController2<TItemsView>
	{
		readonly WeakReference<TViewController> _viewController;
		long _gcInteraction;
		bool _notifyingThreshold;
		int? _notifyingScrolledRequest;

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		public UICollectionViewLayout ItemsViewLayout { get; }
		public TViewController ViewController => _viewController.TryGetTarget(out var vc) ? vc : null;

		protected float PreviousHorizontalOffset, PreviousVerticalOffset;

		// Only known delegators without visible-item overrides can skip the virtual hooks.
		internal virtual bool CanSkipVisibleItems => GetType() == typeof(ItemsViewDelegator2<TItemsView, TViewController>);

		public ItemsViewDelegator2(UICollectionViewLayout itemsViewLayout, TViewController ItemsViewController2)
		{
			ItemsViewLayout = itemsViewLayout;
			_viewController = new(ItemsViewController2);
		}

		void IScrollTrackingDelegator.ResetScrollTracking()
		{
			PreviousHorizontalOffset = 0;
			PreviousVerticalOffset = 0;
		}

		public override void Scrolled(UIScrollView scrollView)
		{
			if (scrollView is UICollectionView scrolledCollectionView && ViewController is { } controller)
			{
				controller.NativeScrolled(_notifyingScrolledRequest == controller.CurrentScrollRequest);
				controller.ScrollAnchor?.Scrolled(scrolledCollectionView, controller.ItemsView as StructuredItemsView,
					controller.GetScrollDirection() == UICollectionViewScrollDirection.Vertical);
			}

			if (TrackScrollWithoutVisibleItems(scrollView))
				return;

			var (visibleItems, firstVisibleItemIndex, centerItemIndex, lastVisibleItemIndex) = GetVisibleItemsIndex();

			var contentInset = scrollView.AdjustedContentInset;
			var contentOffsetX = !visibleItems ? 0 : scrollView.ContentOffset.X + contentInset.Left;
			var contentOffsetY = !visibleItems ? 0 : scrollView.ContentOffset.Y + contentInset.Top;

			var viewController = ViewController;
			if (viewController is null)
				return;

			var itemsView = viewController.ItemsView;
			var source = viewController.ItemsSource;
			if (itemsView is null || source is null)
				return;

			var previousNotifyingRequest = _notifyingScrolledRequest;
			_notifyingScrolledRequest = viewController.CurrentScrollRequest;
			viewController.ScrolledNotificationDepth++;
			try
			{
				if (itemsView.HasScrolledObservers)
				{
					itemsView.SendScrolled(new ItemsViewScrolledEventArgs
					{
						HorizontalDelta = contentOffsetX - PreviousHorizontalOffset,
						VerticalDelta = contentOffsetY - PreviousVerticalOffset,
						HorizontalOffset = contentOffsetX,
						VerticalOffset = contentOffsetY,
						FirstVisibleItemIndex = firstVisibleItemIndex,
						CenterItemIndex = centerItemIndex,
						LastVisibleItemIndex = lastVisibleItemIndex
					});
				}

				PreviousHorizontalOffset = (float)contentOffsetX;
				PreviousVerticalOffset = (float)contentOffsetY;

				if (!visibleItems || viewController.ItemsSource != source || _notifyingThreshold)
					return;

				// Collection updates can synchronously scroll and reach the threshold again.
				_notifyingThreshold = true;
				try
				{
					switch (itemsView.RemainingItemsThreshold)
					{
						case -1:
							return;
						case 0:
							if (lastVisibleItemIndex == source.ItemCount - 1)
								itemsView.SendRemainingItemsThresholdReached();
							break;
						default:
							if (source.ItemCount - 1 - lastVisibleItemIndex <= itemsView.RemainingItemsThreshold)
								itemsView.SendRemainingItemsThresholdReached();
							break;
					}
				}
				finally
				{
					_notifyingThreshold = false;
				}
			}
			finally
			{
				viewController.ScrolledNotificationDepth--;
				_notifyingScrolledRequest = previousNotifyingRequest;
			}
		}

		// Finding the visible items on every scroll is expensive, and only the Scrolled event (its handlers and overrides of
		// ItemsView.OnScrolled) and the remaining items threshold use them in built-in delegators. When neither does,
		// Scrolled skips them and only tracks the offsets that the deltas of the next Scrolled event are measured from.
		bool TrackScrollWithoutVisibleItems(UIScrollView scrollView)
		{
			if (!CanSkipVisibleItems
				|| ViewController is not { ItemsView: { } itemsView, ItemsSource: not null } viewController
				|| itemsView.RemainingItemsThreshold != -1 || itemsView.HasScrolledObservers)
			{
				return false;
			}

			// Scrolled reports offsets of 0 while no item is visible.
			bool visibleItems = viewController.CollectionView is { } collectionView && HasItemInViewport(collectionView);
			var contentInset = scrollView.ContentInset;
			var contentOffset = scrollView.ContentOffset;
			PreviousHorizontalOffset = !visibleItems ? 0 : (float)(contentOffset.X + contentInset.Left);
			PreviousVerticalOffset = !visibleItems ? 0 : (float)(contentOffset.Y + contentInset.Top);
			return true;
		}

		public override void DraggingStarted(UIScrollView scrollView)
		{
#if MACCATALYST
			if (scrollView is MauiCollectionView mauiCV)
			{
				mauiCV.ClearPendingScrollRestore();
			}
#endif

			// The user takes over: an animated scroll a drag stops never reports ending, so nothing waits for it to.
			ViewController?.ScrollingToEdge(null);

			BeginUserScroll();
		}

		public override void DraggingEnded(UIScrollView scrollView, bool willDecelerate)
		{
			if (!willDecelerate && scrollView is UICollectionView collectionView)
			{
				ViewController?.ScrollAnchor?.UserScrollEnded(collectionView);
			}

			EndDragging(willDecelerate);
		}

		public override void DecelerationEnded(UIScrollView scrollView)
		{
			if (scrollView is UICollectionView collectionView)
			{
				ViewController?.ScrollAnchor?.UserScrollEnded(collectionView);
			}

			EndUserScroll();
		}

		// Collections are deferred from the start of a drag until the collection view stops moving.
		// Derived delegators that override the dragging callbacks without calling base call these.
		internal void BeginUserScroll()
		{
			if (_gcInteraction == 0)
				_gcInteraction = InteractionGCRegion.BeginInteraction();
		}

		internal void EndDragging(bool willDecelerate)
		{
			if (!willDecelerate)
				EndUserScroll();
		}

		internal void EndUserScroll() =>
			InteractionGCRegion.EndInteraction(ref _gcInteraction);

		protected override void Dispose(bool disposing)
		{
			EndUserScroll();
			base.Dispose(disposing);
		}

		public override UIEdgeInsets GetInsetForSection(UICollectionView collectionView, UICollectionViewLayout layout,
			nint section)
		{
			if (ItemsViewLayout == null)
			{
				return default;
			}

			return default; // TODO: FIx  ItemsViewLayout.GetInsetForSection(collectionView, layout, section);
		}

		public override nfloat GetMinimumInteritemSpacingForSection(UICollectionView collectionView,
			UICollectionViewLayout layout, nint section)
		{
			if (ItemsViewLayout == null)
			{
				return default;
			}

			return default; // TODO: Fix ItemsViewLayout.GetMinimumInteritemSpacingForSection(collectionView, layout, section);
		}

		public override nfloat GetMinimumLineSpacingForSection(UICollectionView collectionView,
			UICollectionViewLayout layout, nint section)
		{
			if (ItemsViewLayout == null)
			{
				return default;
			}

			return default; // TODO: Fix ItemsViewLayout.GetMinimumLineSpacingForSection(collectionView, layout, section);
		}

		public override void CellDisplayingEnded(UICollectionView collectionView, UICollectionViewCell cell, NSIndexPath indexPath)
		{
			ViewController?.CellDisplayingEndedFromDelegate(cell, indexPath);
		}

		protected virtual (bool VisibleItems, NSIndexPath First, NSIndexPath Center, NSIndexPath Last) GetVisibleItemsIndexPath()
		{
			var collectionView = ViewController?.CollectionView;
			if (collectionView is null)
				return default;

			bool isCarousel = typeof(TItemsView) == typeof(CarouselView);
			NSIndexPath layoutFirst = null, layoutLast = null;
			if (!isCarousel)
			{
				// The native visible-cell cache is only needed when the layout or the center hit test has no result.
				(layoutFirst, layoutLast) = GetVisibleIndexPathsUsingLayoutAttributes(collectionView);
				if (layoutFirst is not null && GetCenteredIndexPath(collectionView) is { } center)
					return (true, layoutFirst, center, layoutLast);
			}

			var visible = new VisibleItemIndexPaths();
			if (isCarousel)
			{
				// CarouselView uses native visibility to gate scroll offsets and selection updates.
				var visibleIndexPaths = collectionView.IndexPathsForVisibleItems;
				if (visibleIndexPaths.Length == 0)
					return default;

				foreach (var indexPath in visibleIndexPaths)
					visible.Track(indexPath);

				(layoutFirst, layoutLast) = GetVisibleIndexPathsUsingLayoutAttributes(collectionView);
			}
			else
			{
				var bounds = collectionView.Bounds;
				foreach (var cell in collectionView.VisibleCells)
				{
					if (IsInViewport(cell.Frame, bounds) && collectionView.IndexPathForCell(cell) is { } indexPath)
						visible.Track(indexPath);
				}
			}

			var firstVisibleItemIndex = layoutFirst ?? visible.First;
			if (firstVisibleItemIndex is null)
				return default;

			var centerItemIndex = isCarousel || layoutFirst is null ? GetCenteredIndexPath(collectionView) : null;
			return (true, firstVisibleItemIndex, centerItemIndex ?? visible.FirstByRow ?? firstVisibleItemIndex, layoutLast ?? visible.Last);
		}

		protected virtual (bool VisibleItems, int First, int Center, int Last) GetVisibleItemsIndex()
		{
			var (VisibleItems, First, Center, Last) = GetVisibleItemsIndexPath();
			int firstVisibleItemIndex = -1, centerItemIndex = -1, lastVisibleItemIndex = -1;
			if (VisibleItems)
			{
				IItemsViewSource source = ViewController.ItemsSource;

				firstVisibleItemIndex = GetItemIndex(First, source);
				centerItemIndex = GetItemIndex(Center, source);
				lastVisibleItemIndex = GetItemIndex(Last, source);
			}
			return (VisibleItems, firstVisibleItemIndex, centerItemIndex, lastVisibleItemIndex);
		}

		// UIKit's visible cells can include cells outside the viewport, such as those the Mac Catalyst focus system realizes
		// and sizes off screen, and they lag behind a scroll that UIKit hasn't laid out yet. Only the items the viewport shows
		// are visible. The cells have managed peers already, unlike index paths and layout attributes, so they're checked
		// first; the layout only when none of them is in the viewport.
		static bool HasItemInViewport(UICollectionView collectionView)
		{
			var bounds = collectionView.Bounds;
			foreach (var cell in collectionView.VisibleCells)
			{
				if (IsInViewport(cell.Frame, bounds))
					return true;
			}

			var layoutAttributes = collectionView.CollectionViewLayout?.LayoutAttributesForElementsInRect(bounds);
			if (layoutAttributes is null)
				return false;

			foreach (var attributes in layoutAttributes)
			{
				if (attributes.RepresentedElementCategory == UICollectionElementCategory.Cell && attributes.Frame.IntersectsWith(bounds))
					return true;
			}

			return false;
		}

		// Inclusive, so that a cell without extent still counts while it's within the viewport.
		static bool IsInViewport(CGRect frame, CGRect bounds) =>
			frame.Left <= bounds.Right && frame.Right >= bounds.Left &&
			frame.Top <= bounds.Bottom && frame.Bottom >= bounds.Top;

		static int GetItemIndex(NSIndexPath indexPath, IItemsViewSource itemSource)
		{
			int index = (int)indexPath.Item;

			if (indexPath.Section > 0)
			{
				for (int i = 0; i < indexPath.Section; i++)
				{
					index += itemSource.ItemCountInGroup(i);
				}
			}

			return index;
		}

		static (NSIndexPath First, NSIndexPath Last) GetVisibleIndexPathsUsingLayoutAttributes(UICollectionView collectionView)
		{
			var layout = collectionView.CollectionViewLayout;
			if (layout is null)
				return default;

			var visibleRect = new CGRect(collectionView.ContentOffset, collectionView.Bounds.Size);
			var layoutAttributes = layout.LayoutAttributesForElementsInRect(visibleRect);
			if (layoutAttributes is null || layoutAttributes.Length == 0)
				return default;

			var flowLayout = layout as UICollectionViewFlowLayout;
			bool isVertical = flowLayout?.ScrollDirection != UICollectionViewScrollDirection.Horizontal;
			// Find the first visible cell (not headers/footers) based on scroll direction
			NSIndexPath firstVisibleIndexPath = null, lastVisibleIndexPath = null;
			nfloat minPosition = nfloat.MaxValue;
			nint lastSection = 0, lastItem = 0;

			for (int i = 0; i < layoutAttributes.Length; i++)
			{
				var attr = layoutAttributes[i];
				// Skip non-cell elements (headers, footers, decorations)
				if (attr.RepresentedElementCategory != UICollectionElementCategory.Cell)
					continue;

				// Skip items that don't intersect with visible rect
				var frame = attr.Frame;
				if (!frame.IntersectsWith(visibleRect))
					continue;

				var indexPath = attr.IndexPath;
				nfloat position = isVertical ? frame.Y : frame.X;
				if (position < minPosition)
				{
					minPosition = position;
					firstVisibleIndexPath = indexPath;
				}

				// The native visible-cell cache can lag behind the current viewport during Scrolled.
				var section = indexPath.Section;
				var item = indexPath.Item;
				if (lastVisibleIndexPath is null
					|| section > lastSection
					|| (section == lastSection && item > lastItem))
				{
					lastVisibleIndexPath = indexPath;
					lastSection = section;
					lastItem = item;
				}
			}

			return (firstVisibleIndexPath, lastVisibleIndexPath);
		}

		static NSIndexPath GetCenteredIndexPath(UICollectionView collectionView)
		{
			var center = collectionView.Center;
			var contentOffset = collectionView.ContentOffset;
			var centerPoint = new CGPoint(center.X + contentOffset.X, center.Y + contentOffset.Y);
			return collectionView.IndexPathForItemAtPoint(centerPoint);
		}

		// public override CGSize GetSizeForItem(UICollectionView collectionView, UICollectionViewLayout layout, NSIndexPath indexPath)
		// {
		// 	return ViewController?.GetSizeForItem(indexPath) ?? CGSize.Empty;
		// }
	}
}
