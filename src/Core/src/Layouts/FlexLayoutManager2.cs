#nullable enable
using System;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Primitives;

namespace Microsoft.Maui.Layouts
{
	internal sealed class FlexLayoutManager2(IFlexLayout layout, Func<IView, bool> getWrapBefore) : LayoutManager(layout)
	{
		Pass _completedPass = new();
		int _passDepth;
		int _childrenVersion;

		public double RowGap { get; set; }
		public double ColumnGap { get; set; }
		public FlexJustify? JustifyLastLine { get; set; }
		public int MaxItemsPerLine { get; set; }

		public override Size Measure(double widthConstraint, double heightConstraint)
		{
			var padding = layout.Padding;
			double width = layout.Width;
			double height = layout.Height;
			double minWidth = layout.MinimumWidth;
			double minHeight = layout.MinimumHeight;
			double maxWidth = layout.MaximumWidth;
			double maxHeight = layout.MaximumHeight;
			double availableWidth = ResolveConstraints(widthConstraint, width, widthConstraint, minWidth, maxWidth);
			double availableHeight = ResolveConstraints(heightConstraint, height, heightConstraint, minHeight, maxHeight);
			var content = Calculate(availableWidth - padding.HorizontalThickness,
				availableHeight - padding.VerticalThickness, measure: true);

			return new Size(
				ResolveConstraints(widthConstraint, width, content.Width + padding.HorizontalThickness, minWidth, maxWidth),
				ResolveConstraints(heightConstraint, height, content.Height + padding.VerticalThickness, minHeight, maxHeight));
		}

		public override Size ArrangeChildren(Rect bounds)
		{
			var padding = layout.Padding;
			Calculate(bounds.Width - padding.HorizontalThickness, bounds.Height - padding.VerticalThickness,
				measure: false, new Point(bounds.X + padding.Left, bounds.Y + padding.Top));
			return bounds.Size;
		}

		internal void ChildrenChanged()
		{
			_childrenVersion++;
			_completedPass.FrameCount = 0;
			_completedPass.MeasurementCount = 0;
			_completedPass.PendingPlacement = null;
		}

		internal Rect GetFrame(IView view)
		{
			if (_completedPass.PendingPlacement is { } placement)
			{
				PlaceItems(ref _completedPass, placement);
				_completedPass.PendingPlacement = null;
			}

			for (int i = 0; i < _completedPass.FrameCount; i++)
			{
				if (ReferenceEquals(layout[i], view))
					return _completedPass.Frames[i];
			}
			return Rect.Zero;
		}

		internal Size Calculate(double width, double height, bool measure, Point? arrangeOrigin = null)
		{
			// Child callbacks can reenter this manager. Only the outer pass may reuse its buffers.
			var pass = _passDepth == 0 ? _completedPass : new Pass();
			int version = _childrenVersion;
			_passDepth++;
			_completedPass.FrameCount = 0;
			_completedPass.PendingPlacement = null;
			try
			{
				var size = Calculate(ref pass, width, height, measure);
				if (version == _childrenVersion)
				{
					_completedPass = pass;
					if (arrangeOrigin is { } origin)
					{
						for (int i = 0; i < pass.FrameCount && version == _childrenVersion; i++)
						{
							var child = layout[i];
							if (child.Visibility != Visibility.Collapsed)
								child.Arrange(pass.Frames[i].Offset(origin.X, origin.Y));
						}
						if (version == _childrenVersion)
							_completedPass = pass;
					}
				}
				return size;
			}
			finally
			{
				_passDepth--;
			}
		}

		Size Calculate(ref Pass pass, double width, double height, bool measure)
		{
			var direction = layout.Direction;
			bool vertical = direction is FlexDirection.Column or FlexDirection.ColumnReverse;
			double mainLimit = Math.Max(0, vertical ? height : width);
			double crossLimit = Math.Max(0, vertical ? width : height);
			double mainGap = vertical ? RowGap : ColumnGap;
			double crossGap = vertical ? ColumnGap : RowGap;
			var wrapMode = layout.Wrap;
			var justify = layout.JustifyContent;
			var justifyLastLine = JustifyLastLine;
			var alignContent = layout.AlignContent;
			bool wrap = wrapMode != FlexWrap.NoWrap;
			bool wrapOnOverflow = wrap && !double.IsPositiveInfinity(mainLimit);
			int maxItemsPerLine = MaxItemsPerLine;
			int count = layout.Count;
			EnsureCapacity(ref pass.Items, count);
			EnsureCapacity(ref pass.Frames, count);
			EnsureCapacity(ref pass.Measurements, count);
			if (measure)
				pass.MeasurementCount = 0;

			int itemCount = CollectItems(ref pass, count, wrap);
			MeasureItems(ref pass, itemCount, mainLimit, crossLimit, vertical, measure);
			bool stretch = !measure && wrapMode == FlexWrap.NoWrap && !double.IsPositiveInfinity(crossLimit);
			int lineCount = 0;
			double desiredMain = 0;
			double desiredCross = 0;
			int first = 0;
			Line line = default;
#if ANDROID || WINDOWS
			// Keep the legacy sub-pixel allowance for platform DPI rounding.
			const double wrapTolerance = 0.1;
#else
			const double wrapTolerance = 0;
#endif
			for (int i = 0; i < itemCount; i++)
			{
				ref var item = ref pass.Items[i];
				double outerMain = item.Main + item.MainLeading + item.MainTrailing;
				if (wrap && i > first && (item.WrapBefore
					|| (maxItemsPerLine > 0 && i - first >= maxItemsPerLine)
					|| (wrapOnOverflow && line.Main + mainGap + outerMain > mainLimit + wrapTolerance)))
				{
					FinishLine(ref pass, first, i, line, mainLimit, vertical, stretch, ref lineCount, ref desiredMain, ref desiredCross);
					first = i;
					line = default;
				}
				line.Main += outerMain + (i == first ? 0 : mainGap);
			}
			if (itemCount > first)
				FinishLine(ref pass, first, itemCount, line, mainLimit, vertical, stretch, ref lineCount, ref desiredMain, ref desiredCross);
			desiredCross += Math.Max(0, lineCount - 1) * crossGap;

			var placement = new Placement(lineCount, mainLimit, crossLimit, mainGap, crossGap, desiredCross,
				direction, wrapMode, justify, justifyLastLine, alignContent);
			pass.FrameCount = count;
			pass.MeasurementCount = count;
			pass.PendingPlacement = null;
			if (measure)
			{
				// Desired size is independent of alignment; materialize aligned frames only on request.
				pass.PendingPlacement = placement;
			}
			else
			{
				PlaceItems(ref pass, placement);
			}
			return vertical ? new Size(desiredCross, desiredMain) : new Size(desiredMain, desiredCross);
		}

		int CollectItems(ref Pass pass, int count, bool wrap)
		{
			int itemCount = 0;
			int previousOrder = int.MinValue;
			bool sorted = true;
			var alignItems = layout.AlignItems;
			for (int i = 0; i < count; i++)
			{
				var child = layout[i];
				if (child.Visibility == Visibility.Collapsed)
				{
					pass.Frames[i] = Rect.Zero;
					pass.Measurements[i] = default;
					continue;
				}

				if (child is IFlexLayout { Position: FlexPosition.Absolute })
				{
					double width = child.Width;
					double height = child.Height;
					pass.Frames[i] = new Rect(0, 0, IsExplicit(width) ? width : 0, IsExplicit(height) ? height : 0);
					pass.Measurements[i] = default;
					continue;
				}

				int order = layout.GetOrder(child);
				sorted &= order >= previousOrder;
				previousOrder = order;
				var align = layout.GetAlignSelf(child);
				pass.Items[itemCount++] = new Item
				{
					Index = i,
					Order = order,
					Basis = layout.GetBasis(child),
					Grow = Weight(layout.GetGrow(child)),
					Shrink = Weight(layout.GetShrink(child)),
					WrapBefore = wrap && getWrapBefore(child),
					Align = align == FlexAlignSelf.Auto ? alignItems : (FlexAlignItems)align
				};
			}

			if (!sorted)
				Array.Sort(pass.Items, 0, itemCount);
			return itemCount;
		}

		void MeasureItems(ref Pass pass, int itemCount, double mainLimit, double crossLimit, bool vertical, bool measure)
		{
			for (int i = 0; i < itemCount; i++)
			{
				ref var item = ref pass.Items[i];
				var child = layout[item.Index];
				double width = child.Width;
				double height = child.Height;
				double mainRequest = vertical ? height : width;
				double crossRequest = vertical ? width : height;
				double explicitCross = IsExplicit(crossRequest) ? crossRequest : double.NaN;
				var margin = child.Margin;
				double mainOffer = Math.Max(0, mainLimit - (vertical ? margin.VerticalThickness : margin.HorizontalThickness));
				double crossOffer = Math.Max(0, crossLimit - (vertical ? margin.HorizontalThickness : margin.VerticalThickness));
				if (!double.IsNaN(explicitCross))
					crossOffer = Math.Min(crossOffer, explicitCross);

				ref var cache = ref pass.Measurements[item.Index];
				bool hasMeasurement = item.Index < pass.MeasurementCount && cache.Valid;
				bool isImage = child is IImage;
				double offerMain = isImage ? double.PositiveInfinity : mainOffer;
				double offerCross = isImage ? double.PositiveInfinity : crossOffer;
				if (measure || (hasMeasurement && NeedsNewBasis(cache, vertical, offerMain, offerCross)))
				{
					// Preserve the intrinsic first measurement used by the legacy image path.
					var natural = MeasureChild(child, vertical, offerMain, offerCross);
					cache = new Measurement(natural, offerMain, offerCross, vertical);
				}
				else if (!hasMeasurement)
				{
					// An arrange-only pass can still use a request or the child's last desired size.
					cache = new Measurement(child.DesiredSize, double.NaN, double.NaN, vertical);
				}

				double naturalMain = vertical ? cache.Natural.Height : cache.Natural.Width;
				double naturalCross = vertical ? cache.Natural.Width : cache.Natural.Height;
				double main = IsExplicit(mainRequest) ? mainRequest : naturalMain;
				var basis = item.Basis;
				bool hasBasis = !basis.IsAuto && (!basis.IsRelative || !double.IsPositiveInfinity(mainLimit));
				if (hasBasis)
				{
					double length = basis.IsRelative ? mainLimit * basis.Length : basis.Length;
					main = length - (vertical ? margin.VerticalThickness : margin.HorizontalThickness);
				}

				item.Minimum = Math.Max(0, Dimension.ResolveMinimum(vertical ? child.MinimumHeight : child.MinimumWidth));
				double maximum = vertical ? child.MaximumHeight : child.MaximumWidth;
				item.Maximum = double.IsNaN(maximum) ? double.PositiveInfinity : Math.Max(item.Minimum, maximum);
				item.Main = item.BaseMain = Math.Clamp(main, item.Minimum, item.Maximum);
				item.Cross = Math.Max(0, double.IsNaN(explicitCross) ? naturalCross : explicitCross);
				item.NaturalMain = naturalMain;
				item.CrossOffer = crossOffer;
				item.ExplicitCross = !double.IsNaN(explicitCross);
				item.AdjustedBasis = hasBasis || item.Main != Math.Max(0, main);
				item.MainLeading = vertical ? margin.Top : margin.Left;
				item.MainTrailing = vertical ? margin.Bottom : margin.Right;
				item.CrossLeading = vertical ? margin.Left : margin.Top;
				item.CrossTrailing = vertical ? margin.Right : margin.Bottom;
			}
		}

		static bool NeedsNewBasis(in Measurement previous, bool vertical, double main, double cross)
		{
			if (previous.Vertical != vertical)
				return true;

			double measuredMain = vertical ? previous.Natural.Height : previous.Natural.Width;
			double measuredCross = vertical ? previous.Natural.Width : previous.Natural.Height;
			return (main != previous.InitialMainOffer && measuredMain >= Math.Min(main, previous.InitialMainOffer))
				|| (cross != previous.InitialCrossOffer &&
					(cross < previous.InitialCrossOffer && !vertical
						? measuredCross > cross
						: measuredCross >= Math.Min(cross, previous.InitialCrossOffer)));
		}

		void FinishLine(ref Pass pass, int first, int end, Line line, double mainLimit, bool vertical, bool stretch,
			ref int lineCount, ref double desiredMain, ref double desiredCross)
		{
			if (!double.IsPositiveInfinity(mainLimit))
				DistributeFlex(pass.Items.AsSpan(first, end - first), mainLimit - line.Main);
			line.First = first;
			line.End = end;

			for (int i = first; i < end; i++)
			{
				ref var item = ref pass.Items[i];
				line.Main += item.Main - item.BaseMain;
				ref var cache = ref pass.Measurements[item.Index];
				bool allocated = item.Main != item.BaseMain || (item.AdjustedBasis && item.Main != item.NaturalMain) || cache.UsedAllocation;
				double lastCross = vertical ? cache.Last.Width : cache.Last.Height;
				// Arranging a row at its measured height does not require another width measurement.
				bool sameCross = cache.CrossOffer == item.CrossOffer ||
					(!vertical && item.CrossOffer < cache.CrossOffer && item.CrossOffer == lastCross);
				if ((allocated && cache.MainOffer != item.Main) ||
					(!sameCross && (allocated || (stretch && item.Align == FlexAlignItems.Stretch && !item.ExplicitCross))))
				{
					cache.Last = MeasureChild(layout[item.Index], vertical, item.Main, item.CrossOffer);
					cache.MainOffer = item.Main;
					cache.CrossOffer = item.CrossOffer;
				}
				cache.UsedAllocation = allocated;
				if (allocated && !item.ExplicitCross)
					item.Cross = Math.Max(0, vertical ? cache.Last.Width : cache.Last.Height);

				line.Cross = Math.Max(line.Cross, item.Cross + item.CrossLeading + item.CrossTrailing);
			}

			EnsureCapacity(ref pass.Lines, lineCount + 1);
			pass.Lines[lineCount++] = line;
			desiredMain = Math.Max(desiredMain, line.Main);
			desiredCross += line.Cross;
		}

		static void DistributeFlex(Span<Item> items, double free)
		{
			bool grow = free > 0;
			double remaining = Math.Abs(free);
			// Freeze clamped items after each round, keeping shrink weights based on the original sizes.
			while (remaining > 0)
			{
				double factors = 0;
				foreach (ref readonly var item in items)
				{
					if (grow ? item.Main < item.Maximum : item.Main > item.Minimum)
						factors += grow ? item.Grow : item.Shrink * item.BaseMain;
				}
				if (factors <= 0)
					break;

				bool clamped = false;
				double round = remaining;
				foreach (ref var item in items)
				{
					double capacity = grow ? item.Maximum - item.Main : item.Main - item.Minimum;
					double factor = grow ? item.Grow : item.Shrink * item.BaseMain;
					if (capacity <= 0 || factor <= 0)
						continue;

					double share = round * (factor / factors);
					if (share >= capacity)
					{
						item.Main = grow ? item.Maximum : item.Minimum;
						remaining -= capacity;
						clamped = true;
					}
					else
					{
						item.Main += grow ? share : -share;
						remaining -= share;
					}
				}
				if (!clamped)
					break;
			}
		}

		static void PlaceItems(ref Pass pass, Placement placement)
		{
			var (lineCount, mainLimit, crossLimit, mainGap, crossGap, desiredCross, direction, wrap, justify, justifyLastLine, align) = placement;
			bool vertical = direction is FlexDirection.Column or FlexDirection.ColumnReverse;
			bool boundedMain = !double.IsPositiveInfinity(mainLimit);
			bool boundedCross = !double.IsPositiveInfinity(crossLimit);
			bool reverse = direction is FlexDirection.RowReverse or FlexDirection.ColumnReverse;
			bool crossReverse = wrap == FlexWrap.Reverse;
			bool singleLine = wrap == FlexWrap.NoWrap;
			double lineGrowth = 0;
			double crossOffset = 0;
			double lineSpacing = 0;
			if (!singleLine && boundedCross && lineCount != 0)
			{
				double free = Math.Max(0, crossLimit - desiredCross);
				if (align == FlexAlignContent.Stretch)
					lineGrowth = free / lineCount;
				else
					(crossOffset, lineSpacing) = Distribute((FlexJustify)align, free, lineCount);
			}

			double cross = crossReverse ? (boundedCross ? crossLimit : desiredCross) - crossOffset : crossOffset;
			for (int l = 0; l < lineCount; l++)
			{
				var line = pass.Lines[l];
				double lineCross = singleLine && boundedCross ? crossLimit : line.Cross + lineGrowth;
				double crossStart = crossReverse ? cross - lineCross : cross;
				double main = 0;
				double spacing = 0;
				if (boundedMain)
				{
					var lineJustify = !singleLine && lineCount > 1 && l == lineCount - 1 ? justifyLastLine ?? justify : justify;
					(main, spacing) = Distribute(lineJustify, Math.Max(0, mainLimit - line.Main), line.End - line.First);
				}
				if (reverse)
					main = (boundedMain ? mainLimit : line.Main) - main;

				for (int i = line.First; i < line.End; i++)
				{
					ref var item = ref pass.Items[i];
					double crossSize = item.Cross;
					double crossPosition = crossStart + item.CrossLeading;
					double extra = lineCross - crossSize - item.CrossLeading - item.CrossTrailing;
					switch (item.Align)
					{
						case FlexAlignItems.Stretch when !item.ExplicitCross:
							crossSize = Math.Max(0, lineCross - item.CrossLeading - item.CrossTrailing);
							break;
						case FlexAlignItems.Center:
							crossPosition += extra / 2;
							break;
						case FlexAlignItems.End:
							crossPosition += extra;
							break;
					}

					double mainPosition = reverse ? main - item.MainTrailing - item.Main : main + item.MainLeading;
					pass.Frames[item.Index] = vertical
						? new Rect(crossPosition, mainPosition, crossSize, item.Main)
						: new Rect(mainPosition, crossPosition, item.Main, crossSize);
					double stride = item.MainLeading + item.Main + item.MainTrailing + mainGap + spacing;
					main += reverse ? -stride : stride;
				}

				double crossStride = lineCross + crossGap + lineSpacing;
				cross += crossReverse ? -crossStride : crossStride;
			}
		}

		static (double Offset, double Spacing) Distribute(FlexJustify align, double space, int count) => align switch
		{
			FlexJustify.Start => (0, 0),
			FlexJustify.Center => (space / 2, 0),
			FlexJustify.End => (space, 0),
			FlexJustify.SpaceBetween => (0, count > 1 ? space / (count - 1) : 0),
			FlexJustify.SpaceAround => (space / count / 2, space / count),
			FlexJustify.SpaceEvenly => (space / (count + 1), space / (count + 1)),
			_ => throw new ArgumentOutOfRangeException(nameof(align))
		};

		static Size MeasureChild(IView view, bool vertical, double main, double cross) =>
			vertical ? view.Measure(cross, main) : view.Measure(main, cross);

		static bool IsExplicit(double size) => Dimension.IsExplicitSet(size) && size >= 0;

		static double Weight(float value) => value > 0 ? Math.Min(float.MaxValue, value) : 0;

		static void EnsureCapacity<T>(ref T[] buffer, int length)
		{
			if (buffer.Length < length)
				Array.Resize(ref buffer, Math.Max(length, Math.Max(4, buffer.Length * 2)));
		}

		struct Item : IComparable<Item>
		{
			public int Index, Order;
			public double Main, BaseMain, Minimum, Maximum, Cross, NaturalMain, CrossOffer, Grow, Shrink;
			public double MainLeading, MainTrailing, CrossLeading, CrossTrailing;
			public bool ExplicitCross, AdjustedBasis, WrapBefore;
			public FlexBasis Basis;
			public FlexAlignItems Align;

			public readonly int CompareTo(Item other) => Order == other.Order ? Index.CompareTo(other.Index) : Order.CompareTo(other.Order);
		}

		struct Line
		{
			public int First, End;
			public double Main, Cross;
		}

		struct Measurement(Size natural, double mainOffer, double crossOffer, bool vertical)
		{
			public readonly Size Natural = natural;
			public readonly bool Valid = true;
			public readonly bool Vertical = vertical;
			public readonly double InitialMainOffer = mainOffer;
			public readonly double InitialCrossOffer = crossOffer;
			public Size Last = natural;
			public double MainOffer = mainOffer;
			public double CrossOffer = crossOffer;
			public bool UsedAllocation;
		}

		readonly record struct Placement(int LineCount, double MainLimit, double CrossLimit, double MainGap, double CrossGap,
			double DesiredCross, FlexDirection Direction, FlexWrap Wrap, FlexJustify Justify, FlexJustify? JustifyLastLine,
			FlexAlignContent AlignContent);

		struct Pass()
		{
			public Item[] Items = [];
			public Line[] Lines = [];
			public Measurement[] Measurements = [];
			public Rect[] Frames = [];
			public int FrameCount, MeasurementCount;
			public Placement? PendingPlacement;
		}
	}
}
