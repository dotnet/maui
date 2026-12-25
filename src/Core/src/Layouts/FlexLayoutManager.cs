#nullable enable
using System;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Layouts
{
	public class FlexLayoutManager : ILayoutManager
	{
		IFlexLayout FlexLayout { get; }

		readonly IFlexLayoutItemBounds? _itemBounds;

		public FlexLayoutManager(IFlexLayout flexLayout)
		{
			FlexLayout = flexLayout;
			_itemBounds = flexLayout as IFlexLayoutItemBounds;
		}

		public Size ArrangeChildren(Rect bounds)
		{
			var padding = FlexLayout.Padding;

			double top = padding.Top + bounds.Top;
			double left = padding.Left + bounds.Left;
			double availableWidth = bounds.Width - padding.HorizontalThickness;
			double availableHeight = bounds.Height - padding.VerticalThickness;

			FlexLayout.Layout(availableWidth, availableHeight);

			foreach (var child in FlexLayout)
			{
				var frame = GetItemBounds(child);
				if (double.IsNaN(frame.X)
					|| double.IsNaN(frame.Y)
					|| double.IsNaN(frame.Width)
					|| double.IsNaN(frame.Height))
					throw new Exception("something is deeply wrong");

				frame = frame.Offset(left, top);
				child.Arrange(frame);
			}

			return bounds.Size;
		}

		Rect GetItemBounds(IView child) =>
			_itemBounds?.GetFlexItemBounds(child) ?? FlexLayout.GetFlexFrame(child);

		public Size Measure(double widthConstraint, double heightConstraint)
		{
			var padding = FlexLayout.Padding;

			var availableWidth = widthConstraint - padding.HorizontalThickness;
			var availableHeight = heightConstraint - padding.VerticalThickness;

			double measuredHeight = 0;
			double measuredWidth = 0;

			bool isRow = FlexLayout.Direction == FlexDirection.Row || FlexLayout.Direction == FlexDirection.RowReverse;
			bool unboundedCrossAxis = FlexLayout.Wrap == FlexWrap.NoWrap
				&& double.IsPositiveInfinity(isRow ? availableHeight : availableWidth);

			FlexLayout.Layout(availableWidth, availableHeight);

			foreach (var child in FlexLayout)
			{
				if (child.IsCollapsedForMeasure())
				{
					continue;
				}

				// The flex engine computes nested frames without invoking the child's measure
				// callback. Measure the nested layout at its allocated size so its handler
				// can refresh the native layout even when its bounds have not changed.
				if (child is IFlexLayout)
				{
					// GetItemBounds can already include margins. Start with the content frame
					// because IView.Measure subtracts the margins before calling the handler.
					var content = FlexLayout.GetFlexFrame(child);
					var margin = child.Margin;
					child.Measure(
						Math.Max(0, content.Width) + margin.HorizontalThickness,
						Math.Max(0, content.Height) + margin.VerticalThickness);
				}

				var frame = GetItemBounds(child);
				bool centered = false;
				if (unboundedCrossAxis)
				{
					var alignSelf = FlexLayout.GetAlignSelf(child);
					centered = alignSelf == FlexAlignSelf.Center
						|| (alignSelf == FlexAlignSelf.Auto && FlexLayout.AlignItems == FlexAlignItems.Center);
				}

				// The engine centers against zero on an unbounded cross axis. A negative alignment
				// offset must not reduce the child's contribution, but a positive one (e.g. from an
				// asymmetric margin) must still be reserved.
				measuredHeight = Math.Max(measuredHeight, centered && isRow ? Math.Max(frame.Height, frame.Bottom) : frame.Bottom);
				measuredWidth = Math.Max(measuredWidth, centered && !isRow ? Math.Max(frame.Width, frame.Right) : frame.Right);
			}

			var finalHeight = LayoutManager.ResolveConstraints(heightConstraint, FlexLayout.Height, measuredHeight + padding.VerticalThickness,
				FlexLayout.MinimumHeight, FlexLayout.MaximumHeight);

			var finalWidth = LayoutManager.ResolveConstraints(widthConstraint, FlexLayout.Width, measuredWidth + padding.HorizontalThickness,
				FlexLayout.MinimumWidth, FlexLayout.MaximumWidth);

			return new Size(finalWidth, finalHeight);
		}
	}
}
