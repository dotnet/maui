#nullable disable
using System;
using CoreFoundation;
using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items2
{
	public class CarouselViewDelegator2 : ItemsViewDelegator2<CarouselView, CarouselViewController2>
	{
		public CarouselViewDelegator2(UICollectionViewLayout itemsViewLayout, CarouselViewController2 ItemsViewController2)
			: base(itemsViewLayout, ItemsViewController2)
		{
		}

		CGPoint? _previousSectionOffset;
		bool _skipNextSectionSample;

		public override void Scrolled(UIScrollView scrollView)
		{
			var viewController = ViewController;

			// With the carousel layout, a horizontal carousel never scrolls the collection view itself;
			// SectionScrolled reports its swipes. Before the initial position is applied a looping
			// carousel also sits on the leading copy of the last item, which would report that item
			// as visible.
			if (viewController?.ItemsView is CarouselView carouselView &&
				((viewController.UsesOrthogonalSectionScrolling && carouselView.ItemsLayout?.Orientation == ItemsLayoutOrientation.Horizontal) ||
				(carouselView.Loop && !viewController.InitialPositionSet)))
			{
				viewController.UpdateIsScrolling(true);
				return;
			}

			base.Scrolled(scrollView);

			viewController?.UpdateIsScrolling(true);
		}

		public override void ScrollAnimationEnded(UIScrollView scrollView)
		{
			ViewController?.UpdateIsScrolling(false);
		}

		public override void DecelerationEnded(UIScrollView scrollView)
		{
			ViewController?.UpdateIsScrolling(false);
			EndUserScroll();
		}

		public override void DraggingStarted(UIScrollView scrollView)
		{
			BeginUserScroll();
			ViewController?.DraggingStarted(scrollView);

			var contentInset = scrollView.AdjustedContentInset;
			PreviousHorizontalOffset = (float)(scrollView.ContentOffset.X + contentInset.Left);
			PreviousVerticalOffset = (float)(scrollView.ContentOffset.Y + contentInset.Top);
		}

		public override void DraggingEnded(UIScrollView scrollView, bool willDecelerate)
		{
			PreviousHorizontalOffset = 0;
			PreviousVerticalOffset = 0;

			ViewController?.DraggingEnded(scrollView, willDecelerate);
			EndDragging(willDecelerate);
		}

		// A horizontal carousel scrolls inside its section's orthogonal scroll view, so UIKit never
		// calls Scrolled on the collection view for a swipe. The layout reports the section offset
		// instead; raise Scrolled and RemainingItemsThresholdReached from it.
		internal void SectionScrolled(INSCollectionLayoutVisibleItem[] visibleItems, CGPoint offset, CGSize containerSize)
		{
			var viewController = ViewController;
			var source = viewController?.ItemsSource;
			if (viewController is null || source is null || source.ItemCount == 0 ||
				!viewController.UsesOrthogonalSectionScrolling || !viewController.InitialPositionSet ||
				viewController.IsUpdating() || viewController.IsRotating())
			{
				return;
			}

			if (_skipNextSectionSample)
			{
				_skipNextSectionSample = false;
				_previousSectionOffset = offset;
				return;
			}

			if (_previousSectionOffset == offset)
			{
				return;
			}

			var previousOffset = _previousSectionOffset ?? offset;
			_previousSectionOffset = offset;

			// A looping source has a copy of the last item before the first one and a copy of the
			// first item after the last one. They must not count as the end of the items.
			var loopSource = viewController.ItemsView?.Loop == true ? source as Items.ILoopItemsViewSource : null;
			var trailingCopyRow = loopSource is { Loop: true } ? loopSource.LoopCount - 1 : -1;

			NSIndexPath first = null, center = null, last = null;
			int thresholdIndex = -1;
			nfloat centerDistance = nfloat.MaxValue;
			var viewportStart = offset.X;
			var viewportEnd = offset.X + containerSize.Width;
			var viewportCenter = offset.X + containerSize.Width / 2;

			foreach (var visibleItem in visibleItems)
			{
				// The layout also reports items it keeps around just outside the viewport.
				var frame = visibleItem.Frame;
				if (visibleItem.RepresentedElementCategory != UICollectionElementCategory.Cell ||
					frame.Right <= viewportStart || frame.Left >= viewportEnd)
				{
					continue;
				}

				var indexPath = visibleItem.IndexPath;
				if (first is null || indexPath.Item < first.Item)
				{
					first = indexPath;
				}

				if (last is null || indexPath.Item > last.Item)
				{
					last = indexPath;
				}

				if (trailingCopyRow == -1 || (indexPath.Item > 0 && indexPath.Item < trailingCopyRow))
				{
					thresholdIndex = Math.Max(thresholdIndex, viewController.GetIndexFromIndexPath(indexPath));
				}

				var distance = (nfloat)Math.Abs(frame.GetMidX() - viewportCenter);
				if (distance < centerDistance)
				{
					centerDistance = distance;
					center = indexPath;
				}
			}

			if (first is null)
			{
				return;
			}

			var args = new ItemsViewScrolledEventArgs
			{
				HorizontalDelta = offset.X - previousOffset.X,
				VerticalDelta = offset.Y - previousOffset.Y,
				HorizontalOffset = offset.X,
				VerticalOffset = offset.Y,
				FirstVisibleItemIndex = viewController.GetIndexFromIndexPath(first),
				CenterItemIndex = viewController.GetIndexFromIndexPath(center),
				LastVisibleItemIndex = viewController.GetIndexFromIndexPath(last)
			};

			if (thresholdIndex == -1)
			{
				thresholdIndex = args.LastVisibleItemIndex;
			}

			// This runs during a layout pass, where changing the ItemsSource from an event handler
			// would corrupt the collection view, so raise the events once the pass has finished,
			// unless the items changed in the meantime and the indexes are no longer valid.
			var itemsVersion = viewController.ItemsVersion;
			DispatchQueue.MainQueue.DispatchAsync(() =>
			{
				var controller = ViewController;
				var itemsView = controller?.ItemsView;
				if (itemsView is null || controller.CollectionView?.Window is null || !IsCurrent(controller))
				{
					return;
				}

				itemsView.SendScrolled(args);

				if (IsCurrent(controller))
				{
					CheckRemainingItemsThreshold(controller, itemsView, source, true, thresholdIndex);
				}
			});

			bool IsCurrent(CarouselViewController2 controller) =>
				controller.CollectionView?.CollectionViewLayout == ItemsViewLayout &&
				ReferenceEquals(controller.ItemsSource, source) && controller.ItemsVersion == itemsVersion;
		}

		// Called when the carousel jumps without the user scrolling (loop correction, new items
		// source, re-attach), so the next report doesn't include the jump as a scroll delta.
		internal void ResetSectionScrollTracking() => _previousSectionOffset = null;

		// The loop correction moves from a copy of an item to the item itself; take the offset
		// it lands on as the new baseline instead of reporting the jump.
		internal void BeginLoopCorrection() => _skipNextSectionSample = true;

		internal void EndLoopCorrection()
		{
			// The layout didn't report the new offset during the jump; start from it next time.
			if (_skipNextSectionSample)
			{
				_skipNextSectionSample = false;
				_previousSectionOffset = null;
			}
		}

		protected override (bool VisibleItems, int First, int Center, int Last) GetVisibleItemsIndex()
		{
			var (VisibleItems, First, Center, Last) = GetVisibleItemsIndexPath();
			int firstVisibleItemIndex = -1, centerItemIndex = -1, lastVisibleItemIndex = -1;
			if (VisibleItems && ViewController is CarouselViewController2 vc)
			{
				firstVisibleItemIndex = vc.GetIndexFromIndexPath(First);
				centerItemIndex = vc.GetIndexFromIndexPath(Center);
				lastVisibleItemIndex = vc.GetIndexFromIndexPath(Last);
			}
			return (VisibleItems, firstVisibleItemIndex, centerItemIndex, lastVisibleItemIndex);
		}
	}
}