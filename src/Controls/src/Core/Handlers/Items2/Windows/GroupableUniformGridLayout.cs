using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Microsoft.Maui.Controls.Handlers.Items2
{
	/// <summary>
	/// Custom UniformGridLayout that handles group headers and footers spanning full width/height.
	/// This mimics the behavior of CV1's GridView with GroupStyle support.
	/// </summary>
	internal partial class GroupableUniformGridLayout : UniformGridLayout
	{
		const double DefaultEstimatedRegularExtent = 48;
		const double DefaultEstimatedHeaderExtent = 36;
		const int RealizationBufferRowsOrColumns = 2;

		double _estimatedVerticalRegularExtent = DefaultEstimatedRegularExtent;
		double _estimatedHorizontalRegularExtent = DefaultEstimatedRegularExtent;
		double _estimatedHeaderVerticalExtent = DefaultEstimatedHeaderExtent;
		double _estimatedHeaderHorizontalExtent = DefaultEstimatedHeaderExtent;

		readonly List<double> _bandStartOffsets = new();
		readonly List<double> _bandEndOffsets = new();
		readonly List<double> _bandExtents = new();
		readonly List<int> _bandStartIndices = new();
		readonly List<int> _bandEndIndices = new();

		int[] _itemToBand = Array.Empty<int>();
		bool _bandCacheValid;
		int _bandCacheItemCount = -1;
		int _bandCacheSpan;
		bool _bandCacheIsVertical;
		double _bandCacheRegularExtent;
		double _bandCacheHeaderExtent;
		double _bandCacheSpacing;
		double _cachedTotalPrimaryExtent;

		protected override Size MeasureOverride(VirtualizingLayoutContext context, Size availableSize)
		{
			if (context.ItemCount == 0)
			{
				InvalidateBandCache();
				return new Size(0, 0);
			}

			var span = Math.Max(1, MaximumRowsOrColumns);
			var isVerticalOrientation = Orientation == Orientation.Horizontal;

			// Compute the per-cell cross-axis size so items are measured at their actual
			// arranged width (not the full viewport width), giving correct wrapping heights.
			Size regularMeasureSize;
			if (isVerticalOrientation)
			{
				double totalSpacing = MinColumnSpacing * (span - 1);
				double cellWidth = Math.Max(0, (availableSize.Width - totalSpacing) / span);
				regularMeasureSize = new Size(cellWidth, availableSize.Height);
			}
			else
			{
				double totalSpacing = MinRowSpacing * (span - 1);
				double cellHeight = Math.Max(0, (availableSize.Height - totalSpacing) / span);
				regularMeasureSize = new Size(availableSize.Width, cellHeight);
			}

			EnsureBandCache(context, span, isVerticalOrientation);
			var (realizationRange, anchorRange) = GetRealizationRanges(context, isVerticalOrientation);

			double maxMeasuredRegular = 0;
			double maxMeasuredHeader = 0;

			MeasureRange(realizationRange);
			MeasureRange(anchorRange);

			void MeasureRange((int start, int end) range)
			{
				for (int i = range.start; i <= range.end; i++)
				{
					var element = context.GetOrCreateElementAt(i);
					bool isHeaderOrFooter = IsHeaderOrFooter(element);

					// Headers span full cross-axis; regular items use their cell size.
					element.Measure(isHeaderOrFooter ? availableSize : regularMeasureSize);
					double primaryExtent = isVerticalOrientation ? element.DesiredSize.Height : element.DesiredSize.Width;

					if (isHeaderOrFooter)
					{
						maxMeasuredHeader = Math.Max(maxMeasuredHeader, primaryExtent);
					}
					else
					{
						maxMeasuredRegular = Math.Max(maxMeasuredRegular, primaryExtent);
					}
				}
			}

			// Invalidate the band cache without resetting estimates, so the grown values
			// are used in the rebuild rather than the default 48/36 px constants.
			bool changed = UpdateEstimates(isVerticalOrientation, maxMeasuredRegular, maxMeasuredHeader);
			if (changed)
			{
				_bandCacheValid = false;
				EnsureBandCache(context, span, isVerticalOrientation);
			}

			if (isVerticalOrientation)
			{
				return new Size(availableSize.Width, _cachedTotalPrimaryExtent);
			}

			return new Size(_cachedTotalPrimaryExtent, availableSize.Height);
		}

		protected override Size ArrangeOverride(VirtualizingLayoutContext context, Size finalSize)
		{
			if (context.ItemCount == 0)
			{
				return finalSize;
			}

			var span = Math.Max(1, MaximumRowsOrColumns);
			var minColumnSpacing = MinColumnSpacing;
			var minRowSpacing = MinRowSpacing;
			var isVerticalOrientation = Orientation == Orientation.Horizontal;

			EnsureBandCache(context, span, isVerticalOrientation);
			var (realizationRange, anchorRange) = GetRealizationRanges(context, isVerticalOrientation);

			double cellWidth;
			double cellHeight;

			if (isVerticalOrientation)
			{
				double totalSpacing = minColumnSpacing * (span - 1);
				cellWidth = Math.Max(0, (finalSize.Width - totalSpacing) / span);
				cellHeight = _estimatedVerticalRegularExtent;
			}
			else
			{
				double totalSpacing = minRowSpacing * (span - 1);
				cellHeight = Math.Max(0, (finalSize.Height - totalSpacing) / span);
				cellWidth = _estimatedHorizontalRegularExtent;
			}

			double maxMeasuredRegular = 0;
			double maxMeasuredHeader = 0;

			ArrangeRange(realizationRange);
			ArrangeRange(anchorRange);

			void ArrangeRange((int start, int end) range)
			{
				for (int i = range.start; i <= range.end; i++)
				{
					var child = context.GetOrCreateElementAt(i);
					bool isHeaderOrFooter = IsHeaderOrFooter(child);
					int bandIndex = GetBandIndex(i);
					if (bandIndex < 0)
					{
						continue;
					}

					double bandStart = _bandStartOffsets[bandIndex];
					double bandExtent = _bandExtents[bandIndex];
					if (isHeaderOrFooter)
					{
						if (isVerticalOrientation)
						{
							child.Arrange(new Rect(0, bandStart, finalSize.Width, bandExtent));
							maxMeasuredHeader = Math.Max(maxMeasuredHeader, child.DesiredSize.Height);
						}
						else
						{
							child.Arrange(new Rect(bandStart, 0, bandExtent, finalSize.Height));
							maxMeasuredHeader = Math.Max(maxMeasuredHeader, child.DesiredSize.Width);
						}
					}
					else
					{
						int slot = i - _bandStartIndices[bandIndex];
						if (isVerticalOrientation)
						{
							double x = slot * (cellWidth + minColumnSpacing);
							child.Arrange(new Rect(x, bandStart, cellWidth, bandExtent));
							maxMeasuredRegular = Math.Max(maxMeasuredRegular, child.DesiredSize.Height);
						}
						else
						{
							double y = slot * (cellHeight + minRowSpacing);
							child.Arrange(new Rect(bandStart, y, bandExtent, cellHeight));
							maxMeasuredRegular = Math.Max(maxMeasuredRegular, child.DesiredSize.Width);
						}
					}
				}
			}

			if (UpdateEstimates(isVerticalOrientation, maxMeasuredRegular, maxMeasuredHeader))
			{
				// Invalidate without resetting estimates so the grown values survive into
				// the next rebuild rather than reverting to the 48/36 px defaults.
				_bandCacheValid = false;
			}

			if (isVerticalOrientation)
			{
				return new Size(finalSize.Width, _cachedTotalPrimaryExtent);
			}

			return new Size(_cachedTotalPrimaryExtent, finalSize.Height);
		}

		((int start, int end) viewport, (int start, int end) anchor) GetRealizationRanges(VirtualizingLayoutContext context, bool isVerticalOrientation)
		{
			var viewportRange = GetRealizationIndexRange(context, isVerticalOrientation);
			int band = GetBandIndex(context.RecommendedAnchorIndex);
			if (band < 0)
				return (viewportRange, (0, -1));

			// WinUI can report an origin-relative viewport during a jump. On a return to
			// the first header, that range can contain the anchor but not all its neighbors.
			var viewport = context.VisibleRect;
			double extent = isVerticalOrientation ? viewport.Height : viewport.Width;
			if (!double.IsFinite(extent) || extent <= 0)
				extent = 0;

			int start = _bandStartIndices[FindBandByOffset(_bandStartOffsets[band] - extent)];
			int end = _bandEndIndices[FindBandByOffset(_bandEndOffsets[band] + extent)];
			if (end < viewportRange.start || start > viewportRange.end)
				return (viewportRange, (start, end));

			return ((Math.Min(start, viewportRange.start), Math.Max(end, viewportRange.end)), (0, -1));
		}

		(double start, double end) GetRealizationPrimaryRange(VirtualizingLayoutContext context, bool isVerticalOrientation)
		{
			if (isVerticalOrientation)
			{
				return (context.RealizationRect.Top, context.RealizationRect.Bottom);
			}

			return (context.RealizationRect.Left, context.RealizationRect.Right);
		}

		(int start, int end) GetRealizationIndexRange(VirtualizingLayoutContext context, bool isVerticalOrientation)
		{
			var (realizationStart, realizationEnd) = GetRealizationPrimaryRange(context, isVerticalOrientation);

			int startBand = FindBandByOffset(realizationStart) - RealizationBufferRowsOrColumns;
			int endBand = FindBandByOffset(realizationEnd) + RealizationBufferRowsOrColumns;

			startBand = Math.Max(0, startBand);
			endBand = Math.Min(_bandStartIndices.Count - 1, endBand);
			if (endBand < startBand)
			{
				endBand = startBand;
			}

			return (_bandStartIndices[startBand], _bandEndIndices[endBand]);
		}

		double GetEstimatedPrimarySize(bool isVerticalOrientation, bool isHeaderOrFooter)
		{
			if (isHeaderOrFooter)
			{
				return isVerticalOrientation ? _estimatedHeaderVerticalExtent : _estimatedHeaderHorizontalExtent;
			}

			return isVerticalOrientation ? _estimatedVerticalRegularExtent : _estimatedHorizontalRegularExtent;
		}

		bool IsHeaderOrFooterContext(VirtualizingLayoutContext context, int index)
		{
			var item = context.GetItemAt(index);
			if (item is ItemTemplateContext2 itemTemplateContext)
			{
				return itemTemplateContext.IsHeader || itemTemplateContext.IsFooter;
			}

			return false;
		}

		/// <summary>
		/// Determines if a child element is a header or footer via ElementWrapper metadata.
		/// </summary>
		bool IsHeaderOrFooter(UIElement child)
		{
			return child is ItemContainer itemContainer
				&& itemContainer.Child is ElementWrapper wrapper
				&& wrapper.IsHeaderOrFooter;
		}

		void EnsureBandCache(VirtualizingLayoutContext context, int span, bool isVerticalOrientation)
		{
			double regularExtent = GetEstimatedPrimarySize(isVerticalOrientation, isHeaderOrFooter: false);
			double headerExtent = GetEstimatedPrimarySize(isVerticalOrientation, isHeaderOrFooter: true);
			double spacing = isVerticalOrientation ? MinRowSpacing : MinColumnSpacing;

			if (_bandCacheValid
				&& _bandCacheItemCount == context.ItemCount
				&& _bandCacheSpan == span
				&& _bandCacheIsVertical == isVerticalOrientation
				&& Math.Abs(_bandCacheRegularExtent - regularExtent) < 0.1
				&& Math.Abs(_bandCacheHeaderExtent - headerExtent) < 0.1
				&& Math.Abs(_bandCacheSpacing - spacing) < 0.1)
			{
				return;
			}

			RebuildBandCache(context, span, isVerticalOrientation, regularExtent, headerExtent, spacing);
		}

		void RebuildBandCache(VirtualizingLayoutContext context, int span, bool isVerticalOrientation, double regularExtent, double headerExtent, double spacing)
		{
			_bandStartOffsets.Clear();
			_bandEndOffsets.Clear();
			_bandExtents.Clear();
			_bandStartIndices.Clear();
			_bandEndIndices.Clear();
			_cachedTotalPrimaryExtent = 0;

			if (_itemToBand.Length != context.ItemCount)
			{
				_itemToBand = new int[context.ItemCount];
			}

			Array.Fill(_itemToBand, -1);

			double currentPrimary = 0;
			int runStart = -1;
			int runCount = 0;

			for (int i = 0; i < context.ItemCount; i++)
			{
				if (IsHeaderOrFooterContext(context, i))
				{
					if (runCount > 0)
					{
						AddRegularBands(runStart, runCount, span, regularExtent, spacing, ref currentPrimary);
						runStart = -1;
						runCount = 0;
					}

					AddBand(i, i, isHeader: true, headerExtent, spacing, ref currentPrimary);
				}
				else
				{
					if (runStart < 0)
					{
						runStart = i;
					}

					runCount++;
				}
			}

			if (runCount > 0)
			{
				AddRegularBands(runStart, runCount, span, regularExtent, spacing, ref currentPrimary);
			}

			_cachedTotalPrimaryExtent = currentPrimary;
			_bandCacheValid = true;
			_bandCacheItemCount = context.ItemCount;
			_bandCacheSpan = span;
			_bandCacheIsVertical = isVerticalOrientation;
			_bandCacheRegularExtent = regularExtent;
			_bandCacheHeaderExtent = headerExtent;
			_bandCacheSpacing = spacing;
		}

		void AddRegularBands(int runStart, int runCount, int span, double regularExtent, double spacing, ref double currentPrimary)
		{
			int regularRunEnd = runStart + runCount - 1;
			int bandCount = (runCount + span - 1) / span;

			for (int band = 0; band < bandCount; band++)
			{
				int bandStart = runStart + (band * span);
				int bandEnd = Math.Min(regularRunEnd, bandStart + span - 1);
				AddBand(bandStart, bandEnd, isHeader: false, regularExtent, spacing, ref currentPrimary);
			}
		}

		void AddBand(int startIndex, int endIndex, bool isHeader, double extent, double spacing, ref double currentPrimary)
		{
			if (_bandStartOffsets.Count > 0)
			{
				currentPrimary += spacing;
			}

			double startOffset = currentPrimary;
			currentPrimary += extent;

			int bandIndex = _bandStartOffsets.Count;
			_bandStartOffsets.Add(startOffset);
			_bandEndOffsets.Add(currentPrimary);
			_bandExtents.Add(extent);
			_bandStartIndices.Add(startIndex);
			_bandEndIndices.Add(endIndex);

			for (int i = startIndex; i <= endIndex; i++)
			{
				_itemToBand[i] = bandIndex;
			}
		}

		int FindBandByOffset(double offset)
		{
			int lo = 0;
			int hi = _bandEndOffsets.Count - 1;
			if (hi < 0)
			{
				return 0;
			}

			while (lo <= hi)
			{
				int mid = lo + ((hi - lo) / 2);
				if (_bandEndOffsets[mid] < offset)
				{
					lo = mid + 1;
				}
				else
				{
					hi = mid - 1;
				}
			}

			return Math.Min(_bandEndOffsets.Count - 1, Math.Max(0, lo));
		}

		int GetBandIndex(int itemIndex)
		{
			if ((uint)itemIndex >= (uint)_itemToBand.Length)
			{
				return -1;
			}

			return _itemToBand[itemIndex];
		}

		bool UpdateEstimates(bool isVerticalOrientation, double measuredRegular, double measuredHeader)
		{
			bool changed = false;

			if (isVerticalOrientation)
			{
				if (measuredRegular > _estimatedVerticalRegularExtent + 0.1)
				{
					_estimatedVerticalRegularExtent = measuredRegular;
					changed = true;
				}

				if (measuredHeader > _estimatedHeaderVerticalExtent + 0.1)
				{
					_estimatedHeaderVerticalExtent = measuredHeader;
					changed = true;
				}
			}
			else
			{
				if (measuredRegular > _estimatedHorizontalRegularExtent + 0.1)
				{
					_estimatedHorizontalRegularExtent = measuredRegular;
					changed = true;
				}

				if (measuredHeader > _estimatedHeaderHorizontalExtent + 0.1)
				{
					_estimatedHeaderHorizontalExtent = measuredHeader;
					changed = true;
				}
			}

			return changed;
		}

		void InvalidateBandCache()
		{
			_bandCacheValid = false;
			_bandCacheItemCount = -1;
			_cachedTotalPrimaryExtent = 0;
			// Reset estimates on a genuine structural change (items added/removed/cleared).
			// Do NOT call this from measure/arrange grow-paths — use _bandCacheValid = false
			// directly there so grown estimates survive into the next rebuild.
			_estimatedVerticalRegularExtent = DefaultEstimatedRegularExtent;
			_estimatedHorizontalRegularExtent = DefaultEstimatedRegularExtent;
			_estimatedHeaderVerticalExtent = DefaultEstimatedHeaderExtent;
			_estimatedHeaderHorizontalExtent = DefaultEstimatedHeaderExtent;
		}

		protected override void OnItemsChangedCore(VirtualizingLayoutContext context, object source, NotifyCollectionChangedEventArgs args)
		{
			InvalidateBandCache();
			base.OnItemsChangedCore(context, source, args);
		}
	}
}
