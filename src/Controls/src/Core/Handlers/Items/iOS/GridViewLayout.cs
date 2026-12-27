#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal interface IDeferredGroupSnapshotReconciler
	{
		void ReconcileDeferredGroups();
	}

	[Obsolete("This type is obsolete on iOS and Mac Catalyst. Use the Items2 handler implementation with UIKit.UICollectionViewLayout instead.")]
	public class GridViewLayout : ItemsViewLayout
	{
		readonly GridItemsLayout _itemsLayout;

		public GridViewLayout(GridItemsLayout itemsLayout, ItemSizingStrategy itemSizingStrategy) : base(itemsLayout, itemSizingStrategy)
		{
			_itemsLayout = itemsLayout;
		}

		protected override void HandlePropertyChanged(PropertyChangedEventArgs propertyChanged)
		{
			if (CollectionView != null && propertyChanged.IsOneOf(GridItemsLayout.SpanProperty, GridItemsLayout.HorizontalItemSpacingProperty,
				GridItemsLayout.VerticalItemSpacingProperty))
			{
				// Update the constraints; ConstrainTo will pick up the new span
				ConstrainTo(CollectionView.Frame.Size);

				// And force the UICollectionView to reload everything with the new span
				(CollectionView.DataSource as IDeferredGroupSnapshotReconciler)?.ReconcileDeferredGroups();
				CollectionView.ReloadData();
			}

			base.HandlePropertyChanged(propertyChanged);
		}

		public override void ConstrainTo(CGSize size)
		{
			var availableSpace = ScrollDirection == UICollectionViewScrollDirection.Vertical
					? size.Width : size.Height;

			var spacing = (nfloat)(ScrollDirection == UICollectionViewScrollDirection.Vertical
					? _itemsLayout.HorizontalItemSpacing
					: _itemsLayout.VerticalItemSpacing);

			spacing = ReduceSpacingToFitIfNeeded(availableSpace, spacing, _itemsLayout.Span);

			spacing *= (_itemsLayout.Span - 1);

			ConstrainedDimension = (availableSpace - spacing) / _itemsLayout.Span;

			// We need to truncate the decimal part of ConstrainedDimension
			// or we occasionally run into situations where the rows/columns don't fit	
			// But this can run into situations where we have an extra gap because we're cutting off too much
			// and we have a small gap; need to determine where the cut-off is that leads to layout dropping a whole row/column
			// and see if we can adjust for that

			// E.G.: We have a CollectionView that's 532 units tall, and we have a span of 3
			// So we end up with ConstrainedDimension of 177.3333333333333...
			// When UICollectionView lays that out, it can't fit all the rows in so it just gives us two rows.
			// Truncating to 177 means the rows fit, but there's a very slight gap
			// There may not be anything we can do about this.

			// Possibly the solution is to round to the tenths or hundredths place, we should look into that. 
			// But for the moment, we need a special case for dimensions < 1, because upon transition from invisible to visible,
			// Forms will briefly layout the CollectionView at a size of 1,1. For a spanned collectionview, that means we 
			// need to accept a constrained dimension of 1/span. If we don't, autolayout will start throwing a flurry of 
			// exceptions (which we can't catch) and either crash the app or spin until we kill the app. 
			if (ConstrainedDimension > 1)
			{
				ConstrainedDimension = (int)ConstrainedDimension;
			}

			DetermineCellSize();
		}

		/* `CollectionViewContentSize` and `LayoutAttributesForElementsInRect` are overridden here to work around what 
		 * appears to be a bug in the UICollectionViewFlowLayout implementation: for horizontally scrolling grid
		 * layouts with auto-sized cells, trailing items which don't fill out a column are never displayed. 
		 * For example, with a span of 3 and either 4 or 5 items, the resulting layout looks like
		 *
		 * 		Item1 
		 * 		Item2
		 * 		Item3
		 * 
		 * But with 6 items, it looks like
		 * 
		 * 		Item1 Item4
		 * 		Item2 Item5
		 * 		Item3 Item6
		 * 
		 * IOW, if there are not enough items to fill out the last column, the last column is ignored.
		 * 
		 * These overrides detect and correct that situation.	 
		 */

		public override CGSize CollectionViewContentSize
		{
			get
			{
				var (_, partialColumnItemCount, _) = GetPartialColumn(ScrollDirection);
				if (partialColumnItemCount == 0)
				{
					return base.CollectionViewContentSize;
				}

				var contentSize = base.CollectionViewContentSize;

				// Add space for the missing column at the end
				var correctedSize = new CGSize(contentSize.Width + EstimatedItemSize.Width, contentSize.Height);

				return correctedSize;
			}
		}

		public override UICollectionViewLayoutAttributes[] LayoutAttributesForElementsInRect(CGRect rect)
		{
			var layoutAttributesForRectElements = base.LayoutAttributesForElementsInRect(rect);
			var scrollDirection = ScrollDirection;

			if (scrollDirection == UICollectionViewScrollDirection.Vertical && NeedsSingleItemHorizontalAlignmentAdjustment(layoutAttributesForRectElements))
			{
				// If there's exactly one item in a vertically scrolling grid, for some reason UICollectionViewFlowLayout
				// tries to center it. This corrects that issue.
				var currentFrame = layoutAttributesForRectElements[0].Frame;
				var newFrame = new CGRect(CollectionView.Frame.Left + CollectionView.ContentInset.Right,
				currentFrame.Top, currentFrame.Width, currentFrame.Height);
				layoutAttributesForRectElements[0].Frame = newFrame;
			}
			else if (scrollDirection == UICollectionViewScrollDirection.Horizontal && layoutAttributesForRectElements.Length == 1)
			{
				// Adjusts alignment for a single item in a horizontally scrolling grid to prevent centering the item
				var currentFrame = layoutAttributesForRectElements[0].Frame;
				var newFrame = new CGRect(currentFrame.Left, CollectionView.Frame.Top + CollectionView.ContentInset.Top,
				currentFrame.Width, currentFrame.Height);
				layoutAttributesForRectElements[0].Frame = newFrame;
			}

			var (itemCount, partialColumnItemCount, hasMultipleSections) = GetPartialColumn(scrollDirection);
			if (partialColumnItemCount == 0 || layoutAttributesForRectElements.Length == itemCount)
			{
				return layoutAttributesForRectElements;
			}

			if (!hasMultipleSections && _itemsLayout.SnapPointsType == SnapPointsType.None)
			{
				return IncludePartialColumnInRect(rect, layoutAttributesForRectElements, itemCount - partialColumnItemCount, itemCount);
			}

			// Keep the original result for multiple sections and snapping, which can use offscreen entries.
			var layoutAttributesForAllCells = new UICollectionViewLayoutAttributes[itemCount];

			layoutAttributesForRectElements.CopyTo(layoutAttributesForAllCells, 0);

			for (int i = layoutAttributesForRectElements.Length; i < layoutAttributesForAllCells.Length; i++)
			{
				layoutAttributesForAllCells[i] = LayoutAttributesForItem(NSIndexPath.FromItemSection(i, 0));
			}

			return layoutAttributesForAllCells;
		}

		UICollectionViewLayoutAttributes[] IncludePartialColumnInRect(CGRect rect, UICollectionViewLayoutAttributes[] attributesInRect, nint firstItem, nint itemCount)
		{
			List<UICollectionViewLayoutAttributes> missing = null;
			for (var item = firstItem; item < itemCount; item++)
			{
				var attributes = LayoutAttributesForItem(NSIndexPath.FromItemSection(item, 0));
				if (attributes != null && rect.IntersectsWith(attributes.Frame) && !ContainsCell(attributesInRect, item))
				{
					(missing ??= new()).Add(attributes);
				}
			}

			if (missing != null)
			{
				var existingCount = attributesInRect.Length;
				Array.Resize(ref attributesInRect, existingCount + missing.Count);
				missing.CopyTo(attributesInRect, existingCount);
			}

			return attributesInRect;
		}

		static bool ContainsCell(UICollectionViewLayoutAttributes[] attributesInRect, nint item)
		{
			foreach (var attributes in attributesInRect)
			{
				// Supplementary elements may have the same index path as a cell.
				if (attributes.RepresentedElementCategory == UICollectionElementCategory.Cell && attributes.IndexPath.Item == item)
				{
					return true;
				}
			}

			return false;
		}

		public override UICollectionViewLayoutInvalidationContext GetInvalidationContext(UICollectionViewLayoutAttributes preferredAttributes, UICollectionViewLayoutAttributes originalAttributes)
		{
			var invalidationContext = base.GetInvalidationContext(preferredAttributes, originalAttributes);

			if (invalidationContext.InvalidatedItemIndexPaths == null)
			{
				return invalidationContext;
			}

			if (invalidationContext.InvalidatedItemIndexPaths.Length == 0)
			{
				return invalidationContext;
			}

			if (ScrollDirection == UICollectionViewScrollDirection.Horizontal
				&& preferredAttributes.Frame.Width - originalAttributes.Frame.Width > 1)
			{
				// If this is a horizontal grid and we're laying out or adjusting a cell 
				// and we've decided it needs to be wider, then this might throw off the alignment of
				// any cells above it in the layout. We'll need to recenter those cells
				CenterAlignCellsInColumn(preferredAttributes);

				// (Technically speaking, we _could_ simply add the cells above the current cell to the invalidationContext;
				// after invalidation, they would be realigned correctly. But doing that causes subsequent calls to 
				// GetInvalidationContext to happen every time a new column needs layout, and those calls will include
				// _every single subsequent cell in the collection_ in the invalidation list. For very large collections,
				// this gets really slow and the scrolling becomes jerky. This one-time realignment is much faster.
			}

			return invalidationContext;
		}

		public override nfloat GetMinimumInteritemSpacingForSection(UICollectionView collectionView, UICollectionViewLayout layout, nint section)
		{
			var requestedSpacing = ScrollDirection == UICollectionViewScrollDirection.Horizontal
				? (nfloat)_itemsLayout.VerticalItemSpacing
				: (nfloat)_itemsLayout.HorizontalItemSpacing;

			var availableSpace = ScrollDirection == UICollectionViewScrollDirection.Horizontal
				? collectionView.Frame.Height
				: collectionView.Frame.Width;

			return ReduceSpacingToFitIfNeeded(availableSpace, requestedSpacing, _itemsLayout.Span);
		}

		void CenterAlignCellsInColumn(UICollectionViewLayoutAttributes preferredAttributes)
		{
			// Determine the set of cells above this one
			var index = preferredAttributes.IndexPath;
			var span = _itemsLayout.Span;

			var column = index.Item / span;
			var start = (int)column * span;

			// If this is the first cell in the column, we don't need to adjust
			if (index.Item > start)
			{
				var currentCenter = preferredAttributes.Frame.GetMidX();

				// Work our way through the column
				for (int n = start; n < index.Item; n++)
				{
					// Get the layout attributes for each cell
					var path = NSIndexPath.FromItemSection(n, index.Section);
					var attr = LayoutAttributesForItem(path);

					// And see if the midpoints line up with the new layout attributes for the current cell
					var center = attr.Frame.GetMidX();

					if (currentCenter - center > 1)
					{
						// If the midpoints don't line up (withing a tolerance), adjust the cell's frame
						var cell = CollectionView.CellForItem(path);
						cell.Frame = new CGRect(currentCenter - cell.Frame.Width / 2, cell.Frame.Top, cell.Frame.Width, cell.Frame.Height);
					}
				}
			}
		}

		bool NeedsSingleItemHorizontalAlignmentAdjustment(UICollectionViewLayoutAttributes[] layoutAttributesForRectElements)
		{
			if (layoutAttributesForRectElements.Length != 1)
			{
				return false;
			}

			// We need to determine whether this 'if' statement is needed, as its relevance is currently uncertain.
			if (layoutAttributesForRectElements[0].Frame.Top != CollectionView.Frame.Top)
			{
				return false;
			}

			return true;
		}

		(nint ItemCount, nint PartialColumnItemCount, bool HasMultipleSections) GetPartialColumn(UICollectionViewScrollDirection scrollDirection)
		{
			if (scrollDirection != UICollectionViewScrollDirection.Horizontal || EstimatedItemSize.IsEmpty)
				return default;

			var collectionView = CollectionView;
			var sectionCount = collectionView.NumberOfSections();
			if (sectionCount == 0)
				return default;

			var itemCount = collectionView.NumberOfItemsInSection(0);
			var span = _itemsLayout.Span;

			// A single partial column does not need the workaround.
			return itemCount < span ? default : (itemCount, itemCount % span, sectionCount > 1);
		}

		static nfloat ReduceSpacingToFitIfNeeded(nfloat available, nfloat requestedSpacing, int span)
		{
			if (span == 1)
			{
				return requestedSpacing;
			}

			var maxSpacing = (available - span) / (span - 1);

			if (maxSpacing < 0)
			{
				return 0;
			}

			return (nfloat)Math.Min(requestedSpacing, maxSpacing);
		}
	}
}