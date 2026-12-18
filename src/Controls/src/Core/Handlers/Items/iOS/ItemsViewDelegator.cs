#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Platform;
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
			var (visibleItems, firstVisibleItemIndex, centerItemIndex, lastVisibleItemIndex) = GetVisibleItemsIndex();

			var contentInset = scrollView.AdjustedContentInset;
			var contentOffsetX = !visibleItems ? 0 : scrollView.ContentOffset.X + contentInset.Left;
			var contentOffsetY = !visibleItems ? 0 : scrollView.ContentOffset.Y + contentInset.Top;

			var itemsViewScrolledEventArgs = new ItemsViewScrolledEventArgs
			{
				HorizontalDelta = contentOffsetX - PreviousHorizontalOffset,
				VerticalDelta = contentOffsetY - PreviousVerticalOffset,
				HorizontalOffset = contentOffsetX,
				VerticalOffset = contentOffsetY,
				FirstVisibleItemIndex = firstVisibleItemIndex,
				CenterItemIndex = centerItemIndex,
				LastVisibleItemIndex = lastVisibleItemIndex
			};

			var viewController = ViewController;
			if (viewController is null)
				return;

			var itemsView = viewController.ItemsView;
			var source = viewController.ItemsSource;
			itemsView.SendScrolled(itemsViewScrolledEventArgs);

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
			if (cell is TemplatedCell { PlatformHandler: { } handler } &&
				handler.VirtualView is IActivityIndicator { IsRunning: true, Visibility: Visibility.Visible } &&
				handler.PlatformView is MauiActivityIndicator indicator)
			{
				// Recycled cells can become visible without a layout pass or an IsRunning change.
				indicator.StopAnimating();
				handler.UpdateValue(nameof(IActivityIndicator.IsRunning));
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

			// Sort visible item index paths by section and then by row for consistent order in both grouped and ungrouped sources
			var indexPathsForVisibleItems = collectionView.IndexPathsForVisibleItems.OrderBy(x => x.Section).ThenBy(x => x.Row).ToList();

			var visibleItems = indexPathsForVisibleItems.Count > 0;
			NSIndexPath firstVisibleItemIndex = null, centerItemIndex = null, lastVisibleItemIndex = null;

			if (visibleItems)
			{
				firstVisibleItemIndex = GetFirstVisibleIndexPathUsingLayoutAttributes(collectionView, indexPathsForVisibleItems);
				centerItemIndex = GetCenteredIndexPath(collectionView);
				lastVisibleItemIndex = indexPathsForVisibleItems.Last();
			}

			return (visibleItems, firstVisibleItemIndex, centerItemIndex, lastVisibleItemIndex);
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

		static NSIndexPath GetFirstVisibleIndexPathUsingLayoutAttributes(UICollectionView collectionView, IEnumerable<NSIndexPath> indexPathsForVisibleItems)
		{
			if (!indexPathsForVisibleItems.Any())
				return null;

			var layout = collectionView.CollectionViewLayout;
			if (layout is null)
				return indexPathsForVisibleItems.First();

			var visibleRect = new CGRect(collectionView.ContentOffset, collectionView.Bounds.Size);
			var layoutAttributes = layout.LayoutAttributesForElementsInRect(visibleRect);
			if (layoutAttributes is null || layoutAttributes.Length == 0)
				return indexPathsForVisibleItems.First();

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

			return firstVisibleIndexPath ?? indexPathsForVisibleItems.First();
		}

		static NSIndexPath GetCenteredIndexPath(UICollectionView collectionView)
		{
			NSIndexPath centerItemIndex = null;

			var indexPathsForVisibleItems = collectionView.IndexPathsForVisibleItems.OrderBy(x => x.Row).ToList();

			if (indexPathsForVisibleItems.Count == 0)
				return centerItemIndex;

			var firstVisibleItemIndex = indexPathsForVisibleItems.First();

			var centerPoint = new CGPoint(collectionView.Center.X + collectionView.ContentOffset.X, collectionView.Center.Y + collectionView.ContentOffset.Y);
			var centerIndexPath = collectionView.IndexPathForItemAtPoint(centerPoint);
			centerItemIndex = centerIndexPath ?? firstVisibleItemIndex;
			return centerItemIndex;
		}

		public override CGSize GetSizeForItem(UICollectionView collectionView, UICollectionViewLayout layout, NSIndexPath indexPath)
		{
			return ViewController?.GetSizeForItem(indexPath) ?? CGSize.Empty;
		}
	}
}