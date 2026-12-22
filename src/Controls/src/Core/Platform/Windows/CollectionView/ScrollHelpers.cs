#nullable disable
using System;
using System.Diagnostics;
using System.Diagnostics.Contracts;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UWPPoint = Windows.Foundation.Point;
using UWPSize = Windows.Foundation.Size;

namespace Microsoft.Maui.Controls.Platform
{
	internal static class ScrollHelpers
	{
		static UWPPoint Zero = new UWPPoint(0, 0);

		static bool IsVertical(ScrollViewer scrollViewer)
		{
			return scrollViewer.HorizontalScrollMode == Microsoft.UI.Xaml.Controls.ScrollMode.Disabled;
		}

		static UWPPoint AdjustToMakeVisible(UWPPoint point, UWPSize itemSize, ScrollViewer scrollViewer, double headerHeight)
		{
			if (IsVertical(scrollViewer))
			{
				return AdjustToMakeVisibleVertical(point, itemSize, scrollViewer, headerHeight);
			}

			return AdjustToMakeVisibleHorizontal(point, itemSize, scrollViewer);
		}

		static UWPPoint AdjustToStart(UWPPoint point, double height)
		{
			return new UWPPoint(point.X, point.Y - height);
		}

		static UWPPoint AdjustToMakeVisibleVertical(UWPPoint point, UWPSize itemSize, ScrollViewer scrollViewer, double headerHeight)
		{
			if (point.Y > (scrollViewer.VerticalOffset + scrollViewer.ViewportHeight))
			{
				return AdjustToEndVertical(point, itemSize, scrollViewer);
			}

			if (point.Y >= scrollViewer.VerticalOffset + headerHeight
				&& point.Y < (scrollViewer.VerticalOffset + scrollViewer.ViewportHeight - itemSize.Height))
			{
				// The target is already in the viewport and not hidden behind the sticky header
				return new UWPPoint(scrollViewer.HorizontalOffset, scrollViewer.VerticalOffset);
			}

			// Scroll to position, accounting for any sticky group header
			return new UWPPoint(point.X, point.Y - headerHeight);
		}

		static UWPPoint AdjustToMakeVisibleHorizontal(UWPPoint point, UWPSize itemSize, ScrollViewer scrollViewer)
		{
			if (point.X > (scrollViewer.HorizontalOffset + scrollViewer.ViewportWidth))
			{
				return AdjustToEndHorizontal(point, itemSize, scrollViewer);
			}

			if (point.X >= scrollViewer.HorizontalOffset
				&& point.X < (scrollViewer.HorizontalOffset + scrollViewer.ViewportWidth - itemSize.Width))
			{
				// The target is already in the viewport, no reason to scroll at all
				return new UWPPoint(scrollViewer.HorizontalOffset, scrollViewer.VerticalOffset);
			}

			return point;
		}

		static UWPPoint AdjustToEnd(UWPPoint point, UWPSize itemSize, ScrollViewer scrollViewer)
		{
			if (IsVertical(scrollViewer))
			{
				return AdjustToEndVertical(point, itemSize, scrollViewer);
			}

			return AdjustToEndHorizontal(point, itemSize, scrollViewer);
		}

		static UWPPoint AdjustToEndHorizontal(UWPPoint point, UWPSize itemSize, ScrollViewer scrollViewer)
		{
			var adjustment = scrollViewer.ViewportWidth - itemSize.Width;
			return new UWPPoint(point.X - adjustment, point.Y);
		}

		static UWPPoint AdjustToEndVertical(UWPPoint point, UWPSize itemSize, ScrollViewer scrollViewer)
		{
			var adjustment = scrollViewer.ViewportHeight - itemSize.Height;
			return new UWPPoint(point.X, point.Y - adjustment);
		}

		static async Task AdjustToEndAsync(ListViewBase list, ScrollViewer scrollViewer, object targetItem)
		{
			var point = new UWPPoint(scrollViewer.HorizontalOffset, scrollViewer.VerticalOffset);

			if (!(list.ContainerFromItem(targetItem) is UIElement targetContainer))
				return;

			point = AdjustToEnd(point, targetContainer.DesiredSize, scrollViewer);
			await JumpToOffsetAsync(scrollViewer, point.X, point.Y);
		}

		static UWPPoint AdjustToCenter(UWPPoint point, UWPSize itemSize, ScrollViewer scrollViewer)
		{
			if (IsVertical(scrollViewer))
			{
				return AdjustToCenterVertical(point, itemSize, scrollViewer);
			}

			return AdjustToCenterHorizontal(point, itemSize, scrollViewer);
		}

		static UWPPoint AdjustToCenterHorizontal(UWPPoint point, UWPSize itemSize, ScrollViewer scrollViewer)
		{
			var adjustment = (scrollViewer.ViewportWidth / 2) - (itemSize.Width / 2);
			return new UWPPoint(point.X - adjustment, point.Y);
		}

		static UWPPoint AdjustToCenterVertical(UWPPoint point, UWPSize itemSize, ScrollViewer scrollViewer)
		{
			var adjustment = (scrollViewer.ViewportHeight / 2) - (itemSize.Height / 2);
			return new UWPPoint(point.X, point.Y - adjustment);
		}

		static async Task AdjustToCenterAsync(ListViewBase list, ScrollViewer scrollViewer, object targetItem)
		{
			var point = new UWPPoint(scrollViewer.HorizontalOffset, scrollViewer.VerticalOffset);

			if (!(list.ContainerFromItem(targetItem) is UIElement targetContainer))
				return;

			point = AdjustToCenter(point, targetContainer.DesiredSize, scrollViewer);
			await JumpToOffsetAsync(scrollViewer, point.X, point.Y);
		}

		internal static async Task JumpToOffsetAsync(ScrollViewer scrollViewer, double targetHorizontalOffset, double targetVerticalOffset)
		{
			targetHorizontalOffset = Math.Clamp(targetHorizontalOffset, 0, scrollViewer.ScrollableWidth);
			targetVerticalOffset = Math.Clamp(targetVerticalOffset, 0, scrollViewer.ScrollableHeight);

			if (scrollViewer.HorizontalOffset == targetHorizontalOffset
				&& scrollViewer.VerticalOffset == targetVerticalOffset)
			{
				return;
			}

			var tcs = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);

			void ViewChanged(object s, ScrollViewerViewChangedEventArgs e)
			{
				if (!e.IsIntermediate)
					tcs.TrySetResult(null);
			}

			try
			{
				scrollViewer.ViewChanged += ViewChanged;
				if (scrollViewer.ChangeView(targetHorizontalOffset, targetVerticalOffset, null, true))
				{
					await tcs.Task;
				}
			}
			finally
			{
				scrollViewer.ViewChanged -= ViewChanged;
			}
		}

		static async Task<UWPPoint> GetApproximateTargetAsync(ListViewBase list, ScrollViewer scrollViewer, object targetItem)
		{
			if (scrollViewer == null)
				return new UWPPoint(0, 0);

			// Keep track of where we are now
			var horizontalOffset = scrollViewer.HorizontalOffset;
			var verticalOffset = scrollViewer.VerticalOffset;

			// Jump to the target item and record its position. This won't be completely accurate because of 
			// virtualization, but it'll be close enough to give us a direction to scroll toward
			await JumpToItemAsync(list, targetItem, ScrollToPosition.Start);
			var targetContainer = list.ContainerFromItem(targetItem) as UIElement;

			if (targetContainer == null)
				return new UWPPoint(0, 0);

			// Returning to the original offset can recycle the target container.
			var target = targetContainer.TransformToVisual(scrollViewer.Content as UIElement).TransformPoint(Zero);

			// Return to the original position
			await JumpToOffsetAsync(scrollViewer, horizontalOffset, verticalOffset);

			// Return the transformed point
			return target;
		}

		internal static void JumpToIndexAsync(ListViewBase list, int index, ScrollToPosition scrollToPosition)
		{
			var scrollViewer = list.GetFirstDescendant<ScrollViewer>();

			if (scrollViewer is null)
			{
				// If ScrollViewer is not found, do nothing.
				return;
			}

			var con = list.ContainerFromIndex(index);
			if (con is UIElement uIElement)
			{
				var width = uIElement.DesiredSize.Width;

				var current = scrollViewer.HorizontalOffset;
				var delta = (index * width) - current;

				scrollViewer.ChangeView(current + delta, scrollViewer.VerticalOffset, scrollViewer.ZoomFactor, true);
			}
		}

		public static async Task JumpToItemAsync(ListViewBase list, object targetItem, ScrollToPosition scrollToPosition, bool realizeBeforeAligning = false)
		{
			if (!list.IsLoaded)
			{
				list.OnLoaded(async () =>
				{
					// If the ListView is not loaded, wait for it to load and reinvoke the JumpToItem.
					await JumpToItemAsync(list, targetItem, scrollToPosition, realizeBeforeAligning);
				});

				return;
			}

			var scrollViewer = list.GetFirstDescendant<ScrollViewer>();

			if (scrollViewer is null)
			{
				// If ScrollViewer is not found, do nothing.
				return;
			}

			var carouselPanel = list.ItemsSource is LoopableCollectionView ? list.ItemsPanelRoot as ItemsStackPanel : null;
			var isCarousel = carouselPanel is not null;
			var isVerticalCarousel = carouselPanel?.Orientation == Orientation.Vertical;
			var directlyAlignStart = scrollToPosition == ScrollToPosition.Start && isCarousel;
			if (!realizeBeforeAligning
				&& (directlyAlignStart || scrollToPosition == ScrollToPosition.Center || scrollToPosition == ScrollToPosition.End)
				&& list.ContainerFromItem(targetItem) is UIElement targetContainer
				&& targetContainer.RenderSize.Width > 0
				&& targetContainer.RenderSize.Height > 0)
			{
				var isVertical = isCarousel ? isVerticalCarousel : IsVertical(scrollViewer);
				var point = new UWPPoint(scrollViewer.HorizontalOffset, scrollViewer.VerticalOffset);
				UWPPoint position;
				if (isVerticalCarousel && scrollViewer.Content is UIElement content)
				{
					var targetOffset = targetContainer.TransformToVisual(content).TransformPoint(Zero).Y;
					position = new UWPPoint(0, targetOffset - point.Y);
					point.Y = targetOffset;
				}
				else
				{
					position = targetContainer.TransformToVisual(scrollViewer).TransformPoint(Zero);
					if (isVertical)
						point.Y += position.Y;
					else
						point.X += position.X;
				}

				var leadingEdge = isVertical ? position.Y : position.X;
				var itemLength = isVertical ? targetContainer.RenderSize.Height : targetContainer.RenderSize.Width;
				var viewportLength = isVertical ? scrollViewer.ViewportHeight : scrollViewer.ViewportWidth;

				// A realized carousel neighbor can sit just outside the viewport. Use its coordinates
				// rather than asking WinUI to look up another copy of the same item.
				if (isVerticalCarousel || (leadingEdge < viewportLength && leadingEdge + itemLength > 0))
				{
					var offset = scrollToPosition switch
					{
						ScrollToPosition.Center when isVerticalCarousel => AdjustToCenterVertical(point, targetContainer.RenderSize, scrollViewer),
						ScrollToPosition.End when isVerticalCarousel => AdjustToEndVertical(point, targetContainer.RenderSize, scrollViewer),
						ScrollToPosition.Center => AdjustToCenter(point, targetContainer.RenderSize, scrollViewer),
						ScrollToPosition.End => AdjustToEnd(point, targetContainer.RenderSize, scrollViewer),
						_ => point
					};
					await JumpToOffsetAsync(scrollViewer, offset.X, offset.Y);
					return;
				}
			}

			var tcs = new TaskCompletionSource<object>();
			Func<Task> adjust = null;

			async void ViewChanged(object s, ScrollViewerViewChangedEventArgs e)
			{
				if (e.IsIntermediate)
				{
					return;
				}

				scrollViewer.ViewChanged -= ViewChanged;

				if (adjust != null)
				{
					// Handle adjustments for non-natively supported scroll positions
					await adjust();
				}

				tcs.TrySetResult(null);
			}

			try
			{
				if (scrollViewer != null)
					scrollViewer.ViewChanged += ViewChanged;

				switch (scrollToPosition)
				{
					case ScrollToPosition.MakeVisible:
						list.ScrollIntoView(targetItem, ScrollIntoViewAlignment.Default);
						break;
					case ScrollToPosition.Start:
						list.ScrollIntoView(targetItem, ScrollIntoViewAlignment.Leading);
						break;
					case ScrollToPosition.Center:
						adjust = () => AdjustToCenterAsync(list, scrollViewer, targetItem);
						list.ScrollIntoView(targetItem, ScrollIntoViewAlignment.Leading);
						break;
					case ScrollToPosition.End:
						adjust = () => AdjustToEndAsync(list, scrollViewer, targetItem);
						list.ScrollIntoView(targetItem, ScrollIntoViewAlignment.Leading);
						break;
				}

				await tcs.Task;
			}
			finally
			{
				if (scrollViewer != null)
					scrollViewer.ViewChanged -= ViewChanged;
			}
		}

		static async Task<bool> ScrollToItemAsync(ListViewBase list, object targetItem, ScrollViewer scrollViewer, ScrollToPosition scrollToPosition)
		{
			var targetContainer = list.ContainerFromItem(targetItem) as UIElement;

			if (targetContainer != null)
			{
				double height = 0;

				if (list.IsGrouping && (scrollToPosition == ScrollToPosition.Start || scrollToPosition == ScrollToPosition.MakeVisible))
				{
					height = GetHeaderHeight(list, targetContainer);
				}

				await ScrollToTargetContainerAsync(targetContainer, scrollViewer, scrollToPosition, height);
				return true;
			}

			return false;
		}

		static double GetHeaderHeight(ListViewBase list, UIElement targetContainer)
		{
			var groupHeader = list.GroupHeaderContainerFromItemContainer(targetContainer);
			if (groupHeader is ListViewHeaderItem headerItem)
			{
				return headerItem.ActualHeight;
			}

			return 0;
		}

		public static async Task AnimateToItemAsync(ListViewBase list, object targetItem, ScrollToPosition scrollToPosition)
		{
			if (!list.IsLoaded)
			{
				list.OnLoaded(async () =>
				{
					// If the ListView is not loaded, wait for it to load and reinvoke the AnimateToItem.
					await AnimateToItemAsync(list, targetItem, scrollToPosition);
				});

				return;
			}

			var scrollViewer = list.GetFirstDescendant<ScrollViewer>();

			if (scrollViewer == null)
			{
				// If ScrollViewer is not found, do nothing.
				return;
			}

			// ScrollToItemAsync will only scroll to the item if it actually exists in the list (that is, it has been
			// been realized and isn't just a virtual item)
			if (await ScrollToItemAsync(list, targetItem, scrollViewer, scrollToPosition))
			{
				// Happy path; the item was already realized and we could just scroll to it
				return;
			}

			// This is the unhappy path. Because of virtualization, the item has not actually been created yet.
			// So we make our best guess about the location of the item
			var targetPoint = await GetApproximateTargetAsync(list, scrollViewer, targetItem);

			// And then we scroll toward that position. The interruptCheck parameter will be run as we're scrolling
			// to see if the item exists yet; if it does, AnimateToOffsetAsync will be canceled and we'll finish
			// off with a smooth scroll to the item
			await AnimateToOffsetAsync(scrollViewer, targetPoint.X, targetPoint.Y,
				async () => await ScrollToItemAsync(list, targetItem, scrollViewer, scrollToPosition));
		}

		static async Task AnimateToOffsetAsync(ScrollViewer scrollViewer, double targetHorizontalOffset, double targetVerticalOffset,
			Func<Task<bool>> interruptCheck = null)
		{
			var tcs = new TaskCompletionSource<object>();

			// This method will fire as the scrollview scrolls along
			async void ViewChanged(object s, ScrollViewerViewChangedEventArgs e)
			{
				if (tcs.Task.IsCompleted)
				{
					return;
				}

				if (e.IsIntermediate)
				{
					// This is an intermediate scroll as part of the larger scroll; we're not all the way there yet
					// We take this opportunity to see if we should interrupt the scrolling

					if (interruptCheck == null)
					{
						return;
					}

					if (await interruptCheck())
					{
						// Cancel the current scrolling and just stop where we are
						scrollViewer.ChangeView(scrollViewer.HorizontalOffset, scrollViewer.VerticalOffset, 1.0f, true);
						tcs.TrySetResult(null);
					}
				}
				else
				{
					tcs.TrySetResult(null);
				}
			}

			try
			{
				scrollViewer.ViewChanged += ViewChanged;
				if (scrollViewer.ChangeView(targetHorizontalOffset, targetVerticalOffset, null, false))
					await tcs.Task;
			}
			finally
			{
				scrollViewer.ViewChanged -= ViewChanged;
			}
		}

		static async Task ScrollToTargetContainerAsync(UIElement targetContainer, ScrollViewer scrollViewer, ScrollToPosition scrollToPosition, double height)
		{
			var transform = targetContainer.TransformToVisual(scrollViewer.Content as UIElement);
			var position = transform?.TransformPoint(Zero);

			if (!position.HasValue)
			{
				return;
			}

			UWPPoint offset = position.Value;

			// We'll use the desired size of the item because the actual size may not be actualized yet, and
			// we'll get a very unhelpful cast exception when it tries to cast to IUIElement10(!)
			var itemSize = targetContainer.DesiredSize;

			switch (scrollToPosition)
			{
				case ScrollToPosition.Start:
					// The transform will put the container at the top of the ScrollViewer; we'll need to adjust for
					// other scroll positions
					offset = AdjustToStart(offset, height);
					break;
				case ScrollToPosition.MakeVisible:
					offset = AdjustToMakeVisible(offset, itemSize, scrollViewer, height);
					break;
				case ScrollToPosition.Center:
					offset = AdjustToCenter(offset, itemSize, scrollViewer);
					break;
				case ScrollToPosition.End:
					offset = AdjustToEnd(offset, itemSize, scrollViewer);
					break;
			}

			await AnimateToOffsetAsync(scrollViewer, offset.X, offset.Y);
		}
	}
}
