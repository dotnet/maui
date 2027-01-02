#nullable disable
using System;
using System.Diagnostics.CodeAnalysis;
using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	[Obsolete("This type is obsolete on iOS and Mac Catalyst. Use Microsoft.Maui.Controls.Handlers.Items2.ItemsViewDelegator2<TItemsView, TViewController> instead.")]
	public class ItemsViewDelegator<TItemsView, TViewController> : UICollectionViewDelegateFlowLayout, IScrollTrackingDelegator
		where TItemsView : ItemsView
		where TViewController : ItemsViewController<TItemsView>
	{
		readonly WeakReference<TViewController> _viewController;

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		public ItemsViewLayout ItemsViewLayout { get; }
		public TViewController ViewController => _viewController.TryGetTarget(out var vc) ? vc : null;

		protected float PreviousHorizontalOffset, PreviousVerticalOffset;

		// Only known delegators without visible-item overrides can skip the virtual hooks.
		internal virtual bool CanSkipVisibleItems => GetType() == typeof(ItemsViewDelegator<TItemsView, TViewController>);

		public ItemsViewDelegator(ItemsViewLayout itemsViewLayout, TViewController itemsViewController)
		{
			ItemsViewLayout = itemsViewLayout;
			_viewController = new(itemsViewController);
		}

		void IScrollTrackingDelegator.ResetScrollTracking()
		{
			PreviousHorizontalOffset = 0;
			PreviousVerticalOffset = 0;
		}

		public override void Scrolled(UIScrollView scrollView)
		{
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

			if (!visibleItems)
			{
				return;
			}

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

		// Finding the visible items on every scroll is expensive, and only the Scrolled event (its handlers and overrides of
		// ItemsView.OnScrolled) and the remaining items threshold use them in built-in delegators. When neither does,
		// Scrolled skips them and only tracks the offsets that the deltas of the next Scrolled event are measured from.
		bool TrackScrollWithoutVisibleItems(UIScrollView scrollView)
		{
			if (!CanSkipVisibleItems
				|| ViewController is not { ItemsView: { } itemsView } viewController
				|| itemsView.RemainingItemsThreshold != -1 || itemsView.HasScrolledObservers)
			{
				return false;
			}

			// Scrolled reports offsets of 0 while no item is visible. UIKit's visible index paths are those of its visible
			// cells, which already have managed peers, unlike the index paths.
			bool visibleItems = viewController.CollectionView is { } collectionView && collectionView.VisibleCells.Length > 0;
			var contentInset = scrollView.ContentInset;
			var contentOffset = scrollView.ContentOffset;
			PreviousHorizontalOffset = !visibleItems ? 0 : (float)(contentOffset.X + contentInset.Left);
			PreviousVerticalOffset = !visibleItems ? 0 : (float)(contentOffset.Y + contentInset.Top);
			return true;
		}

		public override UIEdgeInsets GetInsetForSection(UICollectionView collectionView, UICollectionViewLayout layout,
			nint section)
		{
			if (ItemsViewLayout == null)
			{
				return default;
			}

			return ItemsViewLayout.GetInsetForSection(collectionView, layout, section);
		}

		public override nfloat GetMinimumInteritemSpacingForSection(UICollectionView collectionView,
			UICollectionViewLayout layout, nint section)
		{
			if (ItemsViewLayout == null)
			{
				return default;
			}

			return ItemsViewLayout.GetMinimumInteritemSpacingForSection(collectionView, layout, section);
		}

		public override nfloat GetMinimumLineSpacingForSection(UICollectionView collectionView,
			UICollectionViewLayout layout, nint section)
		{
			if (ItemsViewLayout == null)
			{
				return default;
			}

			return ItemsViewLayout.GetMinimumLineSpacingForSection(collectionView, layout, section);
		}

		public override void WillDisplayCell(UICollectionView collectionView, UICollectionViewCell cell, NSIndexPath indexPath)
		{
			if (cell is TemplatedCell { PlatformHandler.VirtualView: IVisualTreeElement root })
			{
				TemplateHelpers.ResumeActivityIndicators(root);
			}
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

			var visibleIndexPaths = collectionView.IndexPathsForVisibleItems;
			if (visibleIndexPaths.Length == 0)
				return default;

			var visible = new VisibleItemIndexPaths();
			foreach (var path in visibleIndexPaths)
				visible.Track(path);

			return (true, GetFirstVisibleIndexPathUsingLayoutAttributes(collectionView, visible.First),
				GetCenteredIndexPath(collectionView) ?? visible.FirstByRow, visible.Last);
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

		static NSIndexPath GetFirstVisibleIndexPathUsingLayoutAttributes(UICollectionView collectionView, NSIndexPath firstVisibleItem)
		{
			var layout = collectionView.CollectionViewLayout;
			if (layout is null)
				return firstVisibleItem;

			var visibleRect = new CGRect(collectionView.ContentOffset, collectionView.Bounds.Size);
			var layoutAttributes = layout.LayoutAttributesForElementsInRect(visibleRect);
			if (layoutAttributes is null || layoutAttributes.Length == 0)
				return firstVisibleItem;

			var flowLayout = layout as UICollectionViewFlowLayout;
			bool isVertical = flowLayout?.ScrollDirection != UICollectionViewScrollDirection.Horizontal;
			// Find the first visible cell (not headers/footers) based on scroll direction
			NSIndexPath firstVisibleIndexPath = null;
			nfloat minPosition = nfloat.MaxValue;

			for (int i = 0; i < layoutAttributes.Length; i++)
			{
				var attr = layoutAttributes[i];
				// Skip non-cell elements (headers, footers, decorations)
				if (attr.RepresentedElementCategory != UICollectionElementCategory.Cell)
					continue;

				// Skip items that don't intersect with visible rect
				if (!attr.Frame.IntersectsWith(visibleRect))
					continue;

				nfloat position = isVertical ? attr.Frame.Y : attr.Frame.X;
				if (position < minPosition)
				{
					minPosition = position;
					firstVisibleIndexPath = attr.IndexPath;
				}
			}

			return firstVisibleIndexPath ?? firstVisibleItem;
		}

		static NSIndexPath GetCenteredIndexPath(UICollectionView collectionView)
		{
			var centerPoint = new CGPoint(collectionView.Center.X + collectionView.ContentOffset.X, collectionView.Center.Y + collectionView.ContentOffset.Y);
			return collectionView.IndexPathForItemAtPoint(centerPoint);
		}

		public override CGSize GetSizeForItem(UICollectionView collectionView, UICollectionViewLayout layout, NSIndexPath indexPath)
		{
			return ViewController?.GetSizeForItem(indexPath) ?? CGSize.Empty;
		}
	}
}