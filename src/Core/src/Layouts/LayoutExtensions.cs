using System;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Primitives;
using static Microsoft.Maui.Primitives.Dimension;

namespace Microsoft.Maui.Layouts
{
	public static class LayoutExtensions
	{
		public static Size ComputeDesiredSize(this IView view, double widthConstraint, double heightConstraint)
		{
			_ = view ?? throw new ArgumentNullException(nameof(view));

			if (view.Handler == null)
			{
				return Size.Zero;
			}

			var margin = view.Margin;

			// Adjust the constraints to account for the margins
			widthConstraint -= margin.HorizontalThickness;
			heightConstraint -= margin.VerticalThickness;

			// Ask the handler to do the actual measuring
			var measureWithoutMargins = view.Handler.GetDesiredSize(widthConstraint, heightConstraint);

			// Account for the margins when reporting the desired size value
			return new Size(measureWithoutMargins.Width + margin.HorizontalThickness,
				measureWithoutMargins.Height + margin.VerticalThickness);
		}

		public static Rect ComputeFrame(this IView view, Rect bounds) =>
			view.ComputeFrame(bounds, view.DesiredSize);

		internal static Rect ComputeFrame(this IView view, Rect bounds, Size desiredSize)
		{
			// Read each property only once; on some platforms/SDKs each property access is a non-trivial lookup
			Thickness margin = view.Margin;
			Size desiredSize = view.DesiredSize;

			var horizontalAlignment = view.HorizontalLayoutAlignment;
			var verticalAlignment = view.VerticalLayoutAlignment;

			bool isWidthExplicit = horizontalAlignment == LayoutAlignment.Fill && IsExplicitSet(view.Width);
			bool isHeightExplicit = verticalAlignment == LayoutAlignment.Fill && IsExplicitSet(view.Height);
			double maximumWidth = horizontalAlignment == LayoutAlignment.Fill && !isWidthExplicit
				? view.MaximumWidth : double.PositiveInfinity;
			double maximumHeight = verticalAlignment == LayoutAlignment.Fill && !isHeightExplicit
				? view.MaximumHeight : double.PositiveInfinity;

			// We need to determine the width the element wants to consume; normally that's the element's DesiredSize.Width
			var consumedWidth = desiredSize.Width;

			// But if the element is set to fill horizontally and it doesn't have an explicitly set width,
			// then we want the minimum between its MaximumWidth and the bounds' width
			// MaximumWidth is always positive infinity if not defined by the user
			if (horizontalAlignment == LayoutAlignment.Fill && !isWidthExplicit)
			{
				consumedWidth = Math.Min(bounds.Width, maximumWidth);
			}

			// And the actual frame width needs to subtract the margins
			var frameWidth = Math.Max(0, consumedWidth - margin.HorizontalThickness);

			// We need to determine the height the element wants to consume; normally that's the element's DesiredSize.Height
			var consumedHeight = desiredSize.Height;

			// But, if the element is set to fill vertically and it doesn't have an explicitly set height,
			// then we want the minimum between its MaximumHeight  and the bounds' height
			// MaximumHeight is always positive infinity if not defined by the user
			if (verticalAlignment == LayoutAlignment.Fill && !isHeightExplicit)
			{
				consumedHeight = Math.Min(bounds.Height, maximumHeight);
			}

			// And the actual frame height needs to subtract the margins
			var frameHeight = Math.Max(0, consumedHeight - margin.VerticalThickness);

			var clampMarginOverflow = view.Parent is not IFlexLayout;

			var frameX = AlignHorizontal(bounds, margin, desiredSize.Width, horizontalAlignment, isWidthExplicit, maximumWidth, clampMarginOverflow);
			var frameY = AlignVertical(bounds, margin, desiredSize.Height, verticalAlignment, isHeightExplicit, maximumHeight, clampMarginOverflow);

			return new Rect(frameX, frameY, frameWidth, frameHeight);
		}

		static double AlignHorizontal(Rect bounds, Thickness margin, double desiredWidth, LayoutAlignment alignment,
			bool isWidthExplicit, double maximumWidth, bool clampMarginOverflow)
		{
			if (alignment == LayoutAlignment.Fill && (isWidthExplicit || !double.IsInfinity(maximumWidth)))
			{
				// If the view has an explicit width (or non-infinite MaxWidth) set and the layout alignment is Fill,
				// we just treat the view as centered within the space it "fills"
				alignment = LayoutAlignment.Center;

				// If the width is not set, we use the minimum between the MaxWidth or the bound's width
				desiredWidth = isWidthExplicit ? desiredWidth : Math.Min(bounds.Width, maximumWidth);
			}

			return AlignHorizontal(bounds.X, margin.Left, margin.Right, bounds.Width, desiredWidth, alignment, clampMarginOverflow);
		}

		static double AlignHorizontal(double startX, double startMargin, double endMargin, double boundsWidth,
			double desiredWidth, LayoutAlignment horizontalLayoutAlignment, bool clampMarginOverflow)
		{
			double frameX = startX + startMargin;
			var availableWidth = boundsWidth - desiredWidth;

			// Preserve alignment when content overflows; clamp only when margins leave no room for it.
			if (clampMarginOverflow && availableWidth < 0 && startMargin > 0 &&
				startMargin + endMargin >= boundsWidth && desiredWidth - startMargin - endMargin <= boundsWidth)
			{
				availableWidth = 0;
			}

			switch (horizontalLayoutAlignment)
			{
				case LayoutAlignment.Center:
					frameX += availableWidth / 2;
					break;

				case LayoutAlignment.End:
					frameX += availableWidth;
					break;
			}

			return frameX;
		}

		static double AlignVertical(Rect bounds, Thickness margin, double desiredHeight, LayoutAlignment alignment,
			bool isHeightExplicit, double maximumHeight, bool clampMarginOverflow)
		{
			if (alignment == LayoutAlignment.Fill && (isHeightExplicit || !double.IsInfinity(maximumHeight)))
			{
				// If the view has an explicit height (or non-infinite MaxHeight) set and the layout alignment is Fill,
				// we just treat the view as centered within the space it "fills"
				alignment = LayoutAlignment.Center;

				// If the height is not set, we use the minimum between the MaxHeight or the bound's height
				desiredHeight = isHeightExplicit ? desiredHeight : Math.Min(bounds.Height, maximumHeight);
			}

			double frameY = bounds.Y + margin.Top;
			var availableHeight = bounds.Height - desiredHeight;

			if (clampMarginOverflow && availableHeight < 0 && margin.Top > 0 &&
				margin.VerticalThickness >= bounds.Height && desiredHeight - margin.VerticalThickness <= bounds.Height)
			{
				availableHeight = 0;
			}

			switch (alignment)
			{
				case LayoutAlignment.Center:
					frameY += availableHeight / 2;
					break;

				case LayoutAlignment.End:
					frameY += availableHeight;
					break;
			}

			return frameY;
		}

		public static Size MeasureContent(this IContentView contentView, double widthConstraint, double heightConstraint)
		{
			return contentView.MeasureContent(contentView.Padding, widthConstraint, heightConstraint);
		}

		public static Size MeasureContent(this IContentView contentView, Thickness inset, double widthConstraint, double heightConstraint)
		{
			var content = contentView.PresentedContent;

			if (Dimension.IsExplicitSet(contentView.Width))
			{
				widthConstraint = contentView.Width;
			}

			if (Dimension.IsExplicitSet(contentView.Height))
			{
				heightConstraint = contentView.Height;
			}

			var contentSize = Size.Zero;

			// Android can measure a GONE view at full size, so locally collapsed content must be skipped.
			if (content != null && !content.IsCollapsedForMeasure())
			{
				contentSize = content.Measure(widthConstraint - inset.HorizontalThickness,
					heightConstraint - inset.VerticalThickness);
			}

			return new Size(contentSize.Width + inset.HorizontalThickness, contentSize.Height + inset.VerticalThickness);
		}

		internal static Size MeasureContent(
			this IContentView contentView,
			Thickness inset,
			double widthConstraint,
			double heightConstraint,
			bool constrainPresentedContentWidthToExplicitDimsOnContentView,
			bool constrainPresentedContentHeightToExplicitDimsOnContentView)
		{
			var content = contentView.PresentedContent;

			if (Dimension.IsExplicitSet(contentView.Width) && constrainPresentedContentWidthToExplicitDimsOnContentView)
			{
				widthConstraint = contentView.Width;
			}

			if (Dimension.IsExplicitSet(contentView.Height) && constrainPresentedContentHeightToExplicitDimsOnContentView)
			{
				heightConstraint = contentView.Height;
			}

			var contentSize = Size.Zero;

			if (content != null && !content.IsCollapsedForMeasure())
			{
				contentSize = content.Measure(widthConstraint - inset.HorizontalThickness,
					heightConstraint - inset.VerticalThickness);
			}

			return new Size(contentSize.Width + inset.HorizontalThickness, contentSize.Height + inset.VerticalThickness);
		}

		// Effective visibility includes ancestors, but explicitly measuring a hidden container needs local visibility.
		internal static bool IsCollapsedForMeasure(this IView view) =>
			view.Visibility == Visibility.Collapsed &&
			(view is not IViewLocalVisibility localVisibility || !localVisibility.IsLocallyVisible);

		public static void ArrangeContent(this IContentView contentView, Rect bounds)
		{
			if (contentView.PresentedContent == null)
			{
				return;
			}

			var padding = contentView.Padding;

			var targetBounds = new Rect(bounds.Left + padding.Left, bounds.Top + padding.Top,
				bounds.Width - padding.HorizontalThickness, bounds.Height - padding.VerticalThickness);

			_ = contentView.PresentedContent.Arrange(targetBounds);
		}

		internal static void ArrangeContent(this IContentView contentView, Thickness inset, Rect bounds)
		{
			contentView.PresentedContent?.Arrange(new Rect(bounds.Left + inset.Left, bounds.Top + inset.Top,
				Math.Max(0, bounds.Width - inset.HorizontalThickness),
				Math.Max(0, bounds.Height - inset.VerticalThickness)));
		}

		public static Size AdjustForFill(this Size size, Rect bounds, IView view)
		{
			if (view.HorizontalLayoutAlignment == LayoutAlignment.Fill)
			{
				size.Width = Math.Max(bounds.Width, size.Width);
			}

			if (view.VerticalLayoutAlignment == LayoutAlignment.Fill)
			{
				size.Height = Math.Max(bounds.Height, size.Height);
			}

			return size;
		}

		/// <summary>
		/// Arranges content which can exceed the bounds of the IContentView.
		/// </summary>
		/// <remarks>
		/// Useful for arranging content where the IContentView provides a viewport to a portion of the content (e.g, 
		/// the content of an IScrollView).
		/// </remarks>
		/// <param name="contentView"></param>
		/// <param name="bounds"></param>
		/// <returns>The Size of the arranged content</returns>
		public static Size ArrangeContentUnbounded(this IContentView contentView, Rect bounds)
		{
			var presentedContent = contentView.PresentedContent;

			if (presentedContent == null)
			{
				return bounds.Size;
			}

			var padding = contentView.Padding;

			// Normally we'd just want the content to be arranged within the ContentView's Frame,
			// but in this case the content may exceed the size of the Frame.
			// So in each dimension, we assume the larger of the two values.

			bounds.Width = Math.Max(bounds.Width, presentedContent.DesiredSize.Width + padding.HorizontalThickness);
			bounds.Height = Math.Max(bounds.Height, presentedContent.DesiredSize.Height + padding.VerticalThickness);

			contentView.ArrangeContent(bounds);

			return bounds.Size;
		}
	}
}
