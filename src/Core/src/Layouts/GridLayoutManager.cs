#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Primitives;

namespace Microsoft.Maui.Layouts
{
	public class GridLayoutManager : LayoutManager
	{
		GridStructure? _gridStructure;
		GridStructure? _spareGridStructure;

		public GridLayoutManager(IGridLayout layout) : base(layout)
		{
			Grid = layout;
		}

		public IGridLayout Grid { get; }

		public override Size Measure(double widthConstraint, double heightConstraint)
		{
			// Measure into a spare structure, never the current one: if a child's Measure throws, the last
			// complete structure stays in use and the partially initialized one is discarded; a reentrant
			// Measure finds no spare (it was taken here) and allocates its own.
			var gridStructure = _spareGridStructure ?? new GridStructure(Grid);
			_spareGridStructure = null;

			gridStructure.Initialize(widthConstraint, heightConstraint);

			var previous = _gridStructure;
			_gridStructure = gridStructure;
			if (previous is not null)
			{
				previous.ReleaseChildren();
				_spareGridStructure = previous;
			}

			var measuredWidth = gridStructure.MeasuredGridWidth();
			var measuredHeight = gridStructure.MeasuredGridHeight();

			return new Size(measuredWidth, measuredHeight);
		}

		public override Size ArrangeChildren(Rect bounds)
		{
			if (_gridStructure is null)
			{
				var gridStructure = new GridStructure(Grid);
				gridStructure.Initialize(bounds.Width, bounds.Height);
				_gridStructure = gridStructure;
			}

			_gridStructure.PrepareForArrange(bounds.Size);

			// Preserve the collection's fail-fast behavior if a child changes it during arrange.
			foreach (var view in new LayoutChildEnumerator(Grid))
			{
				if (view.Visibility == Visibility.Collapsed)
				{
					continue;
				}

				var cell = _gridStructure.GetCellBoundsFor(view, bounds.Left, bounds.Top);

				if (!_gridStructure.WasMeasured(view))
				{
					// The view became visible after the measure pass and has no desired size yet
					view.Measure(cell.Width, cell.Height);
				}

				view.Arrange(cell);
			}

			var actual = new Size(_gridStructure.MeasuredGridWidth(), _gridStructure.MeasuredGridHeight());

			return actual.AdjustForFill(bounds, Grid);
		}

		class GridStructure
		{
			readonly IGridLayout _grid;
			double _gridWidthConstraint;
			double _gridHeightConstraint;

			double _explicitGridHeight;
			double _explicitGridWidth;
			double _gridMaxHeight;
			double _gridMinHeight;
			double _gridMaxWidth;
			double _gridMinWidth;

			bool _isStarWidthPrecomputable;
			bool _isStarHeightPrecomputable;

			double _rowStarCount;
			double _columnStarCount;

			Definition[] _rows = Array.Empty<Definition>();
			Definition[] _columns = Array.Empty<Definition>();
			int _lastRowOffset;
			int _lastColumnOffset;

			IView[] _childrenToLayOut = Array.Empty<IView>();
			Cell[] _cells = Array.Empty<Cell>();
			int _childCount;

			Thickness _padding;
			double _rowSpacing;
			double _columnSpacing;

			Dictionary<SpanKey, double>? _spans;

			public GridStructure(IGridLayout grid)
			{
				_grid = grid;
			}

			// The spare structure keeps its capacity, but must not keep views alive.
			public void ReleaseChildren()
			{
				Array.Clear(_childrenToLayOut, 0, _childCount);
				_childCount = 0;
			}

			public void Initialize(double widthConstraint, double heightConstraint)
			{
				var grid = _grid;
				_spans?.Clear();

				_explicitGridHeight = _grid.Height;
				_explicitGridWidth = _grid.Width;

				_gridWidthConstraint = Dimension.IsExplicitSet(_explicitGridWidth) ? _explicitGridWidth : widthConstraint;
				_gridHeightConstraint = Dimension.IsExplicitSet(_explicitGridHeight) ? _explicitGridHeight : heightConstraint;

				_gridMaxHeight = _grid.MaximumHeight;
				_gridMinHeight = _grid.MinimumHeight;
				_gridMaxWidth = _grid.MaximumWidth;
				_gridMinWidth = _grid.MinimumWidth;

				// Cache these GridLayout properties so we don't have to keep looking them up via _grid
				// (Property access via _grid may have performance implications for some SDKs.)
				_padding = grid.Padding;
				_columnSpacing = grid.ColumnSpacing;
				_rowSpacing = grid.RowSpacing;

				_rows = GridStructure.InitializeRows(grid.RowDefinitions, _rows);
				_columns = GridStructure.InitializeColumns(grid.ColumnDefinitions, _columns);

				_rowStarCount = CountStars(_rows);
				_columnStarCount = CountStars(_columns);

				// Determine whether we can figure out the * values before doing any measurements
				// i.e., are there any Auto values in the relevant dimensions, and are we working 
				// with fixed constraints on the Grid itself
				_isStarHeightPrecomputable = IsStarHeightPrecomputable();
				_isStarWidthPrecomputable = IsStarWidthPrecomputable();

				// Capture non-collapsed children without allocating an enumerator or an array when there are none.
				var gridChildCount = _grid.Count;
				if (gridChildCount < 0)
				{
					throw new OverflowException("The grid child count cannot be negative.");
				}

				for (int n = 0; n < gridChildCount; n++)
				{
					var child = _grid[n];
					if (child.IsCollapsedForMeasure())
					{
						continue;
					}

					// Size both buffers for all children so visibility changes only affect the active range.
					if (_childCount == 0 && _childrenToLayOut.Length < gridChildCount)
					{
						_childrenToLayOut = new IView[gridChildCount];
						_cells = new Cell[gridChildCount];
					}

					_childrenToLayOut[_childCount++] = child;
				}

				InitializeCells();

				MeasureCells();
				// A reentrant Measure can replace the structure during an ongoing arrange.
				ResetOffsets();
			}

			static Definition[] Implied(Definition[] existing)
			{
				var definitions = existing.Length == 1 ? existing : new Definition[1];
				definitions[0] = new Definition(GridLength.Star);
				return definitions;
			}

			static Definition[] InitializeRows(IReadOnlyList<IGridRowDefinition> rowDefinitions, Definition[] existing)
			{
				int count = rowDefinitions.Count;

				if (count == 0)
				{
					// Since no rows are specified, we'll create an implied row 0 
					return Implied(existing);
				}

				var rows = existing.Length == count ? existing : new Definition[count];

				for (int n = 0; n < count; n++)
				{
					var definition = rowDefinitions[n];
					rows[n] = new Definition(definition.Height);
				}

				return rows;
			}

			static Definition[] InitializeColumns(IReadOnlyList<IGridColumnDefinition> columnDefinitions, Definition[] existing)
			{
				int count = columnDefinitions.Count;

				if (count == 0)
				{
					// Since no columns are specified, we'll create an implied column 0 
					return Implied(existing);
				}

				var definitions = existing.Length == count ? existing : new Definition[count];

				for (int n = 0; n < count; n++)
				{
					var definition = columnDefinitions[n];
					definitions[n] = new Definition(definition.Width);
				}

				return definitions;
			}

			void InitializeCells()
			{
				for (int n = 0; n < _childCount; n++)
				{
					var view = _childrenToLayOut[n];
					ref var cell = ref _cells[n];

					if (view.IsCollapsedForMeasure())
					{
						cell = default;
						continue;
					}

					var column = _grid.GetColumn(view).Clamp(0, _columns.Length - 1);
					var columnSpan = _grid.GetColumnSpan(view).Clamp(1, _columns.Length - column);

					var columnGridLengthType = GridLengthType.None;

					for (int columnIndex = column; columnIndex < column + columnSpan; columnIndex++)
					{
						columnGridLengthType |= ToGridLengthType(_columns[columnIndex].GridLength.GridUnitType);
						_columns[columnIndex].HasContent = true;
					}

					var row = _grid.GetRow(view).Clamp(0, _rows.Length - 1);
					var rowSpan = _grid.GetRowSpan(view).Clamp(1, _rows.Length - row);

					var rowGridLengthType = GridLengthType.None;

					for (int rowIndex = row; rowIndex < row + rowSpan; rowIndex++)
					{
						rowGridLengthType |= ToGridLengthType(_rows[rowIndex].GridLength.GridUnitType);
						_rows[rowIndex].HasContent = true;
					}

					cell = new Cell(n, row, column, rowSpan, columnSpan, columnGridLengthType, rowGridLengthType);

					// We may have enough info at this point to determine some of the measurement constraints for cells
					DetermineCellMeasureWidth(ref cell);
					DetermineCellMeasureHeight(ref cell);
				}

				if (_isStarWidthPrecomputable)
				{
					// We have enough information to go ahead and work out the sizes of the * columns
					ResolveStarColumns(_gridWidthConstraint);
				}

				if (_isStarHeightPrecomputable)
				{
					// We have enough information to go ahead and work out the sizes of the * rows
					ResolveStarRows(_gridHeightConstraint);
				}
			}

			public bool WasMeasured(IView view)
			{
				if (_childrenToLayOut.Length == _grid.Count)
				{
					return true;
				}

				return Array.IndexOf(_childrenToLayOut, view) >= 0;
			}

			public Rect GetCellBoundsFor(IView view, double xOffset, double yOffset)
			{
				var firstColumn = _grid.GetColumn(view).Clamp(0, _columns.Length - 1);
				var columnSpan = _grid.GetColumnSpan(view).Clamp(1, _columns.Length - firstColumn);
				var lastColumn = firstColumn + columnSpan;

				var firstRow = _grid.GetRow(view).Clamp(0, _rows.Length - 1);
				var rowSpan = _grid.GetRowSpan(view).Clamp(1, _rows.Length - firstRow);
				var lastRow = firstRow + rowSpan;

				double top = TopEdgeOfRow(firstRow);
				double left = LeftEdgeOfColumn(firstColumn);

				double width = 0;
				double height = 0;

				for (int n = firstColumn; n < lastColumn; n++)
				{
					width += _columns[n].Size;
				}

				for (int n = firstRow; n < lastRow; n++)
				{
					height += _rows[n].Size;
				}

				// Account for any space between spanned rows/columns
				width += (columnSpan - 1) * _columnSpacing;
				height += (rowSpan - 1) * _rowSpacing;

				return new Rect(left + xOffset, top + yOffset, width, height);
			}

			double GridHeight()
			{
				return SumDefinitions(_rows, _rowSpacing) + _padding.VerticalThickness;
			}

			double GridWidth()
			{
				return SumDefinitions(_columns, _columnSpacing) + _padding.HorizontalThickness;
			}

			double GridMinimumHeight()
			{
				return SumDefinitions(_rows, _rowSpacing, minimize: true) + _padding.VerticalThickness;
			}

			double GridMinimumWidth()
			{
				return SumDefinitions(_columns, _columnSpacing, minimize: true) + _padding.HorizontalThickness;
			}

			public double MeasuredGridHeight()
			{
				var height = Dimension.IsExplicitSet(_explicitGridHeight) ? _explicitGridHeight : GridMinimumHeight();

				if (_gridMaxHeight >= 0 && height > _gridMaxHeight)
				{
					height = _gridMaxHeight;
				}

				if (_gridMinHeight >= 0 && height < _gridMinHeight)
				{
					height = _gridMinHeight;
				}

				return height;
			}

			public double MeasuredGridWidth()
			{
				var width = Dimension.IsExplicitSet(_explicitGridWidth) ? _explicitGridWidth : GridMinimumWidth();

				if (_gridMaxWidth >= 0 && width > _gridMaxWidth)
				{
					width = _gridMaxWidth;
				}

				if (_gridMinWidth >= 0 && width < _gridMinWidth)
				{
					width = _gridMinWidth;
				}

				return width;
			}

			static double SumDefinitions(Definition[] definitions, double spacing, bool minimize = false)
			{
				double sum = 0;

				for (int n = 0; n < definitions.Length; n++)
				{
					sum += minimize ? definitions[n].MinimumSize : definitions[n].Size;

					if (n > 0)
					{
						sum += spacing;
					}
				}

				return sum;
			}

			void MeasureCells()
			{
				FirstMeasurePass();

				// A cell in an Auto row which also spans a * column can only be measured once the * column sizes are
				// known (and likewise for an Auto column spanning a * row). In that case, resolve the * sizes the cell
				// is waiting for first and measure it, so the * sizes in the other direction only get the space
				// that's left over.
				// This can only happen if the * sizes couldn't be worked out up front in either direction. If cells are
				// waiting in both directions, there's no order which works for all of them, so we leave it as it is.
				bool bothDirectionsDeferred = !_isStarWidthPrecomputable && !_isStarHeightPrecomputable;
				bool autoRowsNeedStarColumns = bothDirectionsDeferred && AnyCellNeedsStarColumnsToSizeAutoRows();
				bool autoColumnsNeedStarRows = bothDirectionsDeferred && AnyCellNeedsStarRowsToSizeAutoColumns();
				bool starColumnsFirst = autoRowsNeedStarColumns && !autoColumnsNeedStarRows && !double.IsInfinity(_gridHeightConstraint);
				bool starRowsFirst = autoColumnsNeedStarRows && !autoRowsNeedStarColumns && !double.IsInfinity(_gridWidthConstraint);

				if (starRowsFirst)
				{
					ResolveStarRows(_gridHeightConstraint);
					SecondMeasurePass(onlyCellsWithKnownConstraints: true);
				}

				if (!_isStarWidthPrecomputable)
				{
					// We didn't have enough info to work out the * column sizes earlier, but now that
					// we've measured the Auto dimensions, we can finalize those values
					ResolveStarColumns(_gridWidthConstraint);
				}

				if (starColumnsFirst)
				{
					SecondMeasurePass(onlyCellsWithKnownConstraints: true);
				}

				if (!_isStarHeightPrecomputable && !starRowsFirst)
				{
					// We didn't have enough info to work out the * row sizes earlier, but now that
					// we've measured the Auto dimensions, we can finalize those values
					ResolveStarRows(_gridHeightConstraint);
				}

				SecondMeasurePass();

				ResolveSpans();

				// Compress the star values to their minimums for measurement 
				MinimizeStarsForMeasurement();
			}

			Size MeasureCell(in Cell cell, double width, double height)
			{
				var child = _childrenToLayOut[cell.ViewIndex];
				var result = child.Measure(width, height);
				return result;
			}

			void FirstMeasurePass()
			{
				for (int n = 0; n < _childCount; n++)
				{
					ref var cell = ref _cells[n];

					bool treatCellHeightAsAuto = TreatCellHeightAsAuto(cell);
					bool treatCellWidthAsAuto = TreatCellWidthAsAuto(cell);

					if (double.IsNaN(cell.MeasureHeight) || double.IsNaN(cell.MeasureWidth))
					{
						// We still have some unknown measure constraints (* rows/columns that need to have
						// the Auto measurements settled before we can measure them). So mark this cell for the 
						// second pass, to be done once we know the constraints.
						cell.NeedsSecondPass = true;

						continue;
					}

					var measure = MeasureCell(cell, cell.MeasureWidth, cell.MeasureHeight);

					if (treatCellWidthAsAuto)
					{
						if (cell.ColumnSpan == 1)
						{
							_columns[cell.Column].Update(measure.Width);
						}
						else
						{
							TrackSpan(new SpanKey(cell.Column, cell.ColumnSpan, true), measure.Width);
						}
					}

					if (treatCellHeightAsAuto)
					{
						if (cell.RowSpan == 1)
						{
							_rows[cell.Row].Update(measure.Height);
						}
						else
						{
							TrackSpan(new SpanKey(cell.Row, cell.RowSpan, false), measure.Height);
						}
					}
				}
			}

			bool AnyCellNeedsStarColumnsToSizeAutoRows()
			{
				for (int n = 0; n < _childCount; n++)
				{
					ref var cell = ref _cells[n];
					if (cell.NeedsSecondPass && double.IsNaN(cell.MeasureWidth) && TreatCellHeightAsAuto(cell))
					{
						return true;
					}
				}

				return false;
			}

			bool AnyCellNeedsStarRowsToSizeAutoColumns()
			{
				for (int n = 0; n < _childCount; n++)
				{
					ref var cell = ref _cells[n];
					if (cell.NeedsSecondPass && double.IsNaN(cell.MeasureHeight) && TreatCellWidthAsAuto(cell))
					{
						return true;
					}
				}

				return false;
			}

			void SecondMeasurePass(bool onlyCellsWithKnownConstraints = false)
			{
				for (int i = 0; i < _childCount; i++)
				{
					ref var cell = ref _cells[i];

					if (!cell.NeedsSecondPass)
					{
						continue;
					}

					if (onlyCellsWithKnownConstraints && (double.IsNaN(cell.MeasureWidth) || double.IsNaN(cell.MeasureHeight)))
					{
						continue;
					}

					double width = 0;
					double height = 0;

					if (double.IsInfinity(cell.MeasureHeight))
					{
						height = double.PositiveInfinity;
					}
					else
					{
						for (int n = cell.Row; n < cell.Row + cell.RowSpan; n++)
						{
							height += _rows[n].Size;
						}
						height += _rowSpacing * (cell.RowSpan > 0 ? cell.RowSpan - 1 : 0);
					}

					if (double.IsInfinity(cell.MeasureWidth))
					{
						width = double.PositiveInfinity;
					}
					else
					{
						for (int n = cell.Column; n < cell.Column + cell.ColumnSpan; n++)
						{
							width += _columns[n].Size;
						}
						width += _columnSpacing * (cell.ColumnSpan > 0 ? cell.ColumnSpan - 1 : 0);
					}

					if (width == 0 || height == 0)
					{
						continue;
					}

					var measure = MeasureCell(cell, width, height);
					cell.NeedsSecondPass = false;

					if (cell.IsColumnSpanStar && cell.ColumnSpan > 1)
					{
						TrackSpan(new SpanKey(cell.Column, cell.ColumnSpan, true), measure.Width);
					}
					else if (cell.ColumnSpan == 1)
					{
						if (TreatCellWidthAsAuto(cell))
						{
							_columns[cell.Column].Update(measure.Width);
						}
					}

					if (cell.IsRowSpanStar && cell.RowSpan > 1)
					{
						TrackSpan(new SpanKey(cell.Row, cell.RowSpan, false), measure.Height);
					}
					else if (cell.RowSpan == 1)
					{
						if (TreatCellHeightAsAuto(cell))
						{
							_rows[cell.Row].Update(measure.Height);
						}
					}
				}
			}

			void TrackSpan(SpanKey key, double requested)
			{
				_spans ??= new Dictionary<SpanKey, double>();

				// This span may replace an equivalent but smaller span
				if (!_spans.TryGetValue(key, out double otherRequested) || requested > otherRequested)
				{
					_spans[key] = requested;
				}
			}

			void ResolveSpans()
			{
				if (_spans is null)
				{
					return;
				}

				foreach (var span in _spans)
				{
					var key = span.Key;

					if (key.IsColumn)
					{
						ResolveSpan(_columns, key.Start, key.Length, _columnSpacing, span.Value);
					}
					else
					{
						ResolveSpan(_rows, key.Start, key.Length, _rowSpacing, span.Value);
					}
				}
			}

			static void ResolveSpan(Definition[] definitions, int start, int length, double spacing, double requestedSize)
			{
				double currentSize = 0;
				var end = start + length;

				// Determine how large the spanned area currently is
				for (int n = start; n < end; n++)
				{
					currentSize += definitions[n].Size;

					if (n > start)
					{
						currentSize += spacing;
					}
				}

				if (requestedSize <= currentSize)
				{
					// If our request fits in the current size, we're good
					return;
				}

				// Figure out how much more space we need in this span
				double required = requestedSize - currentSize;

				// And how many parts of the span to distribute that space over
				int autoCount = 0;
				for (int n = start; n < end; n++)
				{
					if (definitions[n].IsAuto)
					{
						autoCount += 1;
					}
					else if (definitions[n].IsStar)
					{
						// Ah, part of this span is a Star; that means it doesn't count
						// for sizing the Auto parts of the span at all. We can just cut out now.
						return;
					}
				}

				double distribution = required / autoCount;

				// And distribute that over the rows/columns in the span
				for (int n = start; n < end; n++)
				{
					if (definitions[n].IsAuto)
					{
						definitions[n].Size += distribution;
					}
				}
			}

			double LeftEdgeOfColumn(int column)
			{
				return GetOffset(_columns, column, ref _lastColumnOffset, _columnSpacing);
			}

			double TopEdgeOfRow(int row)
			{
				return GetOffset(_rows, row, ref _lastRowOffset, _rowSpacing);
			}

			static double GetOffset(Definition[] definitions, int index, ref int lastOffset, double spacing)
			{
				if (index <= lastOffset)
				{
					return definitions[index].Offset;
				}

				// Preserve the original addition order when extending the cache.
				var offset = definitions[lastOffset].Offset;
				for (int n = lastOffset; n < index; n++)
				{
					offset += definitions[n].Size;
					offset += spacing;
					definitions[n + 1].Offset = offset;
				}

				lastOffset = index;
				return offset;
			}

			void ResetOffsets()
			{
				_lastRowOffset = 0;
				_lastColumnOffset = 0;
				_rows[0].Offset = _padding.Top;
				_columns[0].Offset = _padding.Left;
			}

			void ResolveStars(Definition[] defs, double availableSpace, Func<Cell, bool> cellCheck, Func<Size, double> dimension, double starCount)
			{
				Debug.Assert(starCount > 0, "The caller of ResolveStars has already checked that there are star values to resolve.");

				if (availableSpace <= 0)
				{
					// This can happen if an Auto-measured part of a span is larger than the Grid's constraint;
					// There's a negative amount of space left for the Star values. Just bail, the
					// Star values are already zero and they can't get any smaller.
					return;
				}

				double starSize = 0;

				if (double.IsInfinity(availableSpace))
				{
					// If the available space we're measuring is infinite, then the 'star' doesn't really mean anything
					// (each one would be infinite). So instead we'll use the size of the actual view in the star row/column.
					// This means that an empty star row/column goes to zero if the available space is infinite. 

					for (int n = 0; n < _childCount; n++)
					{
						ref var cell = ref _cells[n];
						if (cellCheck(cell)) // Check whether this cell should count toward the type of star value we're measuring
						{
							// Update the star size if the view in this cell is bigger
							starSize = Math.Max(starSize, dimension(_childrenToLayOut[cell.ViewIndex].DesiredSize));
						}
					}
				}
				else
				{
					// If we have a finite space, we can divvy it up among the full star weight
					starSize = availableSpace / starCount;
				}

				for (int n = 0; n < defs.Length; n++)
				{
					ref var definition = ref defs[n];

					if (definition.IsStar)
					{
						// Give the star row/column the appropriate portion of the space based on its weight
						definition.Size = starSize * definition.GridLength.Value;
					}
				}
			}

			void ResolveStarColumns(double widthConstraint)
			{
				if (_columnStarCount == 0)
				{
					return;
				}

				var availableSpace = widthConstraint - GridWidth();
				static bool cellCheck(Cell cell) => cell.IsColumnSpanStar;
				static double getDimension(Size size) => size.Width;

				ResolveStars(_columns, availableSpace, cellCheck, getDimension, _columnStarCount);

				for (int n = 0; n < _childCount; n++)
				{
					ref var cell = ref _cells[n];

					if (double.IsNaN(cell.MeasureWidth))
					{
						UpdateKnownMeasureWidth(ref cell);
					}
				}
			}

			void ResolveStarRows(double heightConstraint)
			{
				if (_rowStarCount == 0)
				{
					return;
				}

				var availableSpace = heightConstraint - GridHeight();
				static bool cellCheck(Cell cell) => cell.IsRowSpanStar;
				static double getDimension(Size size) => size.Height;

				ResolveStars(_rows, availableSpace, cellCheck, getDimension, _rowStarCount);

				for (int n = 0; n < _childCount; n++)
				{
					ref var cell = ref _cells[n];

					if (double.IsNaN(cell.MeasureHeight))
					{
						UpdateKnownMeasureHeight(ref cell);
					}
				}
			}

			void MinimizeStarsForMeasurement()
			{
				MinimizeStarRows();
				MinimizeStarColumns();

				if (_rowStarCount > 0 && !double.IsInfinity(_gridHeightConstraint)
					&& (Dimension.IsExplicitSet(_explicitGridHeight) || _grid.VerticalLayoutAlignment == LayoutAlignment.Fill)
					&& HasEmptyStarAndOccupiedStar(_rows))
				{
					NormalizeStarMinimums(_rows, isColumn: false);
				}

				if (_columnStarCount > 0 && !double.IsInfinity(_gridWidthConstraint)
					&& (Dimension.IsExplicitSet(_explicitGridWidth) || _grid.HorizontalLayoutAlignment == LayoutAlignment.Fill)
					&& HasEmptyStarAndOccupiedStar(_columns))
				{
					NormalizeStarMinimums(_columns, isColumn: true);
				}
			}

			static bool HasEmptyStarAndOccupiedStar(Definition[] definitions)
			{
				bool hasEmptyStar = false;
				bool hasOccupiedStar = false;

				for (int definitionIndex = 0; definitionIndex < definitions.Length; definitionIndex++)
				{
					if (!definitions[definitionIndex].IsStar || definitions[definitionIndex].GridLength.Value == 0)
					{
						continue;
					}

					hasOccupiedStar |= definitions[definitionIndex].HasContent;
					hasEmptyStar |= !definitions[definitionIndex].HasContent;

					if (hasEmptyStar && hasOccupiedStar)
					{
						return true;
					}
				}

				return false;
			}

			void NormalizeStarMinimums(Definition[] definitions, bool isColumn)
			{
				double minimumStarSize = 0;
				double spacing = isColumn ? _columnSpacing : _rowSpacing;
				double constraint = isColumn ? _gridWidthConstraint : _gridHeightConstraint;
				double padding = isColumn ? _padding.HorizontalThickness : _padding.VerticalThickness;
				double starCount = isColumn ? _columnStarCount : _rowStarCount;
				// Auto spans can grow after star sizes were initially resolved.
				double maximumStarSize = Math.Max(0, ComputeStarSizeForTarget(constraint - padding, definitions, spacing, starCount));

				for (int n = 0; n < _cells.Length; n++)
				{
					var cell = _cells[n];
					if (isColumn ? !cell.IsColumnSpanStar : !cell.IsRowSpanStar)
					{
						continue;
					}

					int start = isColumn ? cell.Column : cell.Row;
					int span = isColumn ? cell.ColumnSpan : cell.RowSpan;
					var desiredSize = _childrenToLayOut[cell.ViewIndex].DesiredSize;
					double required = Math.Min(constraint, isColumn ? desiredSize.Width : desiredSize.Height) - spacing * (span - 1);
					double starWeight = 0;

					for (int index = start; index < start + span; index++)
					{
						var definition = definitions[index];
						if (definition.IsStar)
						{
							starWeight += definition.GridLength.Value;
						}
						else
						{
							required -= definition.Size;
						}
					}

					if (starWeight > 0)
					{
						// A spanning child's requirement is shared by the combined star weight.
						minimumStarSize = Math.Max(minimumStarSize, required / starWeight);
					}
				}

				minimumStarSize = Math.Min(minimumStarSize, maximumStarSize);

				// Include empty stars in the measured minimum so arranging at that size
				// can preserve the star ratios without shrinking occupied cells.
				for (int n = 0; n < definitions.Length; n++)
				{
					var definition = definitions[n];
					if (definition.IsStar)
					{
						definition.MinimumSize = minimumStarSize * definition.GridLength.Value;
					}
				}
			}

			void MinimizeStarRows()
			{
				// Iterate over the cells; determine if they span any star rows
				// and find the mininum sizes for those star rows to contain the cell contents

				for (int n = 0; n < _childCount; n++)
				{
					ref var cell = ref _cells[n];

					if (!cell.IsRowSpanStar)
					{
						// This cell doesn't span any star rows, nothing to do
						continue;
					}

					var start = cell.Row;
					var end = start + cell.RowSpan;

					var cellRequiredHeight = Math.Min(_gridHeightConstraint, _childrenToLayOut[cell.ViewIndex].DesiredSize.Height);

					DetermineMinimumStarSizesInSpan(cellRequiredHeight, _rows, start, end);
				}
			}

			void MinimizeStarColumns()
			{
				// Iterate over the cells; determine if they span any star columns
				// and find the mininum sizes for those star columns to contain the cell contents

				for (int n = 0; n < _childCount; n++)
				{
					ref var cell = ref _cells[n];

					if (!cell.IsColumnSpanStar)
					{
						// This cell doesn't span any star columns, nothing to do
						continue;
					}

					var start = cell.Column;
					var end = start + cell.ColumnSpan;

					var cellRequiredWidth = Math.Min(_gridWidthConstraint, _childrenToLayOut[cell.ViewIndex].DesiredSize.Width);

					DetermineMinimumStarSizesInSpan(cellRequiredWidth, _columns, start, end);
				}
			}

			static void DetermineMinimumStarSizesInSpan(double spaceNeeded, Definition[] definitions, int start, int end)
			{
				// Remove the parts of spaceNeeded which are already covered by explicit and auto columns in the span
				for (int n = start; n < end; n++)
				{
					if (definitions[n].IsAbsolute || definitions[n].IsAuto)
					{
						spaceNeeded -= definitions[n].Size;
					}
				}

				// Determine how much space the star sizes in the span are already requesting
				// (because of other overlapping cells, parts of this span may have already been processed)

				double spaceAvailable = 0;
				int starsInSpan = 0;
				for (int n = start; n < end; n++)
				{
					if (definitions[n].IsStar)
					{
						starsInSpan += 1;
						spaceAvailable += definitions[n].MinimumSize;
					}
				}

				// If previous inflations from other cells haven't given us enough room,
				// distribute the amount of space we still need evenly across the stars in the span
				if (spaceAvailable < spaceNeeded)
				{
					var toAdd = (spaceNeeded - spaceAvailable) / starsInSpan;
					for (int n = start; n < end; n++)
					{
						if (definitions[n].IsStar)
						{
							definitions[n].MinimumSize += toAdd;
							if (definitions[n].MinimumSize > definitions[n].Size)
							{
								definitions[n].MinimumSize = definitions[n].Size;
							}
						}
					}
				}
			}

			public void PrepareForArrange(Size targetSize)
			{
				// Minimize all the star values (if any); then we can expand them to the target size if necessary
				MinimizeStars(_rows);
				MinimizeStars(_columns);

				bool expandStarRows = _rowStarCount > 0
					&& (Dimension.IsExplicitSet(_explicitGridHeight)
					|| _grid.VerticalLayoutAlignment == LayoutAlignment.Fill);

				bool expandStarColumns = _columnStarCount > 0
					&& (Dimension.IsExplicitSet(_explicitGridWidth)
					|| _grid.HorizontalLayoutAlignment == LayoutAlignment.Fill);

				if (expandStarRows)
				{
					// If the grid is constrained vertically, we will need to limit the upper size of * rows;
					// if not, they can be whatever size makes sense for the content
					var limitStarRowHeights = !double.IsInfinity(_gridHeightConstraint);
					ExpandStarDefinitions(_rows, targetSize.Height - _padding.VerticalThickness, GridMinimumHeight() - _padding.VerticalThickness,
						_rowSpacing, _rowStarCount, limitStarRowHeights);
				}

				if (expandStarColumns)
				{
					// If the grid is constrained horizontally, we will need to limit the upper size of * columns;
					// if not, they can be whatever size makes sense for the content
					var limitStarRowWidths = !double.IsInfinity(_gridWidthConstraint);
					ExpandStarDefinitions(_columns, targetSize.Width - _padding.HorizontalThickness, GridMinimumWidth() - _padding.HorizontalThickness,
						_columnSpacing, _columnStarCount, limitStarRowWidths);
				}

				ResetOffsets();
			}

			static void MinimizeStars(Definition[] defs)
			{
				for (int n = 0; n < defs.Length; n++)
				{
					ref var def = ref defs[n];

					if (def.IsStar)
					{
						def.Size = def.MinimumSize;
					}
				}
			}

			static void ExpandStarDefinitions(Definition[] definitions, double targetSize, double currentSize, double spacing, double starCount, bool limitStarSizes)
			{
				// Figure out what the star value should be at this size
				var starSize = ComputeStarSizeForTarget(targetSize, definitions, spacing, starCount);

				if (limitStarSizes)
				{
					// Before we expand the star values, we need to ensure that the size and minimum size of
					// each star row/column do not exceed the value for starSize at the arranged size 
					// (which may be smaller than the measured size)
					EnsureSizeLimit(definitions, starSize);
					currentSize = SumDefinitions(definitions, spacing, minimize: true);
				}

				// Inflate the stars so that we fill up the space at this size
				ExpandStars(targetSize, currentSize, definitions, starSize, starCount);
			}

			static void EnsureSizeLimit(Definition[] definitions, double starSize)
			{
				for (int n = 0; n < definitions.Length; n++)
				{
					ref var def = ref definitions[n];
					if (!def.IsStar)
					{
						continue;
					}

					var maxSize = starSize * def.GridLength.Value;
					def.Size = Math.Min(maxSize, def.Size);
					def.MinimumSize = Math.Min(maxSize, def.MinimumSize);
				}
			}

			static double ComputeStarSizeForTarget(double targetSize, Definition[] defs, double spacing, double starCount)
			{
				var sum = SumDefinitions(defs, spacing, true);

				// Remove all the star defintions from the current size
				foreach (var def in defs)
				{
					if (def.IsStar)
					{
						sum -= def.MinimumSize;
					}
				}

				return (targetSize - sum) / starCount;
			}

			static void ExpandStars(double targetSize, double currentSize, Definition[] defs, double targetStarSize, double starCount)
			{
				Debug.Assert(starCount > 0, "Assume that the caller has already checked for the existence of star rows/columns before using this.");

				var availableSpace = targetSize - currentSize;

				if (availableSpace <= 0)
				{
					return;
				}

				// Figure out which is the biggest star definition in this dimension (absolute value and star scale)
				var maxCurrentSize = 0.0;
				var maxCurrentStarSize = 0.0;
				foreach (var definition in defs)
				{
					if (definition.IsStar)
					{
						double definitionSize = definition.MinimumSize;
						maxCurrentSize = Math.Max(maxCurrentSize, definitionSize);
						maxCurrentStarSize = Math.Max(maxCurrentStarSize, definitionSize / definition.GridLength.Value);
					}
				}

				// The targetStarSize is the size that star values would have to have in order for all
				// the star rows/columns to fit in the targetSize. 

				if (maxCurrentStarSize <= targetStarSize)
				{
					// If the biggest current star size we have in the definitions is less than the
					// targetStarSize, that means we have enough room to expand all of our star rows/columns
					// to their full size.

					for (int n = 0; n < defs.Length; n++)
					{
						ref var definition = ref defs[n];

						if (definition.IsStar)
						{
							definition.Size = targetStarSize * definition.GridLength.Value;
						}
					}

					return;
				}

				// We don't have enough room for all the star rows/columns to expand to their full size.
				// But we still need to fill up the rest of the space, so we'll expand them proportionally.

				// Work out the total difference in size between the full star size targets and the 
				// minimum sizes for all definitions where the minimum is less than the full star size
				// target; we'll need that later to distribute available space.
				double totaldiff = 0;
				foreach (var definition in defs)
				{
					if (definition.IsStar)
					{
						double fullTargetSize = targetStarSize * definition.GridLength.Value;
						if (definition.MinimumSize < fullTargetSize)
							totaldiff += fullTargetSize - definition.MinimumSize;
					}
				}

				for (int n = 0; n < defs.Length; n++)
				{
					ref var definition = ref defs[n];

					if (definition.IsStar)
					{
						// Skip the star rows/columns whose minimums are at or higher than the target sizes
						double fullTargetSize = targetStarSize * definition.GridLength.Value;

						if (definition.MinimumSize < fullTargetSize)
						{
							// Figure out how small this definition is relative to the total difference,
							// and use that to determine how much of the available space this definition gets

							// The goal is to have the definitions expand proportionate to their deficit from
							// their full target sizes

							var scale = (fullTargetSize - definition.MinimumSize) / totaldiff;
							var portion = scale * availableSpace;
							definition.Size = definition.MinimumSize + portion;
						}
					}
				}
			}

			static bool AnyAuto(Definition[] definitions)
			{
				foreach (var definition in definitions)
				{
					if (definition.IsAuto)
					{
						return true;
					}
				}

				return false;
			}

			bool IsStarWidthPrecomputable()
			{
				if (double.IsInfinity(_gridWidthConstraint))
				{
					return false;
				}

				return !AnyAuto(_columns);
			}

			bool IsStarHeightPrecomputable()
			{
				if (double.IsInfinity(_gridHeightConstraint))
				{
					return false;
				}

				return !AnyAuto(_rows);
			}

			void UpdateKnownMeasureWidth(ref Cell cell)
			{
				double measureWidth = 0;
				for (int column = cell.Column; column < cell.Column + cell.ColumnSpan; column++)
				{
					measureWidth += _columns[column].Size;

					if (column > cell.Column)
					{
						measureWidth += _columnSpacing;
					}
				}

				cell.MeasureWidth = measureWidth;
			}

			void UpdateKnownMeasureHeight(ref Cell cell)
			{
				double measureHeight = 0;
				for (int row = cell.Row; row < cell.Row + cell.RowSpan; row++)
				{
					measureHeight += _rows[row].Size;

					if (row > cell.Row)
					{
						measureHeight += _rowSpacing;
					}
				}

				cell.MeasureHeight = measureHeight;
			}

			void DetermineCellMeasureWidth(ref Cell cell)
			{
				if (cell.ColumnGridLengthType == GridLengthType.Absolute)
				{
					UpdateKnownMeasureWidth(ref cell);
				}
				else if (TreatCellWidthAsAuto(cell))
				{
					cell.MeasureWidth = double.PositiveInfinity;
				}

				// For all other situations, we'll have to wait until we've measured the Auto columns
			}

			void DetermineCellMeasureHeight(ref Cell cell)
			{
				if (cell.RowGridLengthType == GridLengthType.Absolute)
				{
					UpdateKnownMeasureHeight(ref cell);
				}
				else if (TreatCellHeightAsAuto(cell))
				{
					cell.MeasureHeight = double.PositiveInfinity;
				}

				// For all other situations, we'll have to wait until we've measured the Auto rows
			}

			bool TreatCellWidthAsAuto(in Cell cell)
			{
				if (cell.IsColumnSpanStar)
				{
					// Because the Grid isn't horizontally constrained, we treat * columns as Auto 
					return double.IsInfinity(_gridWidthConstraint);
				}

				return cell.IsColumnSpanAuto;
			}

			bool TreatCellHeightAsAuto(in Cell cell)
			{
				if (cell.IsRowSpanStar)
				{
					// Because the Grid isn't vertically constrained, we treat * rows  as Auto 
					return double.IsInfinity(_gridHeightConstraint);
				}

				return cell.IsRowSpanAuto;
			}

			static double CountStars(Definition[] definitions)
			{
				// Count up the total weight of star values (e.g., "*, 3*, *" == 5)
				var starCount = 0.0;

				foreach (var definition in definitions)
				{
					if (definition.IsStar)
					{
						starCount += definition.GridLength.Value;
					}
				}

				return starCount;
			}
		}

		// Dictionary key for tracking a Span; the dictionary value is the requested size of the span
		readonly record struct SpanKey(int Start, int Length, bool IsColumn);

		struct Cell
		{
			// Group fields by size to reduce padding in the per-child array.
			public double MeasureWidth { get; set; }
			public double MeasureHeight { get; set; }
			public int ViewIndex { get; }
			public int Row { get; }
			public int Column { get; }
			public int RowSpan { get; }
			public int ColumnSpan { get; }

			/// <summary>
			/// A combination of all the measurement types in the columns this cell spans
			/// </summary>
			public GridLengthType ColumnGridLengthType { get; }

			/// <summary>
			/// A combination of all the measurement types in the rows this cell spans
			/// </summary>
			public GridLengthType RowGridLengthType { get; }

			public bool NeedsSecondPass { get; set; }

			public Cell(int viewIndex, int row, int column, int rowSpan, int columnSpan,
				GridLengthType columnGridLengthType, GridLengthType rowGridLengthType)
			{
				ViewIndex = viewIndex;
				Row = row;
				Column = column;
				RowSpan = rowSpan;
				ColumnSpan = columnSpan;
				ColumnGridLengthType = columnGridLengthType;
				RowGridLengthType = rowGridLengthType;
				MeasureWidth = double.NaN;
				MeasureHeight = double.NaN;
				NeedsSecondPass = false;
			}

			public readonly bool IsColumnSpanAuto => HasFlag(ColumnGridLengthType, GridLengthType.Auto);
			public readonly bool IsRowSpanAuto => HasFlag(RowGridLengthType, GridLengthType.Auto);
			public readonly bool IsColumnSpanStar => HasFlag(ColumnGridLengthType, GridLengthType.Star);
			public readonly bool IsRowSpanStar => HasFlag(RowGridLengthType, GridLengthType.Star);

			static bool HasFlag(GridLengthType a, GridLengthType b)
			{
				// Avoiding Enum.HasFlag here for performance reasons; we don't need the type check
				return (a & b) == b;
			}
		}

		[Flags]
		enum GridLengthType
		{
			None = 0,
			Absolute = 1,
			Auto = 2,
			Star = 4
		}

		static GridLengthType ToGridLengthType(GridUnitType gridUnitType)
		{
			return gridUnitType switch
			{
				GridUnitType.Absolute => GridLengthType.Absolute,
				GridUnitType.Star => GridLengthType.Star,
				GridUnitType.Auto => GridLengthType.Auto,
				_ => GridLengthType.None,
			};
		}

		// Definitions and cells are structs stored in arrays and mutated in place (via the array element or a ref local)
		// to avoid allocating an object per row, column and child on every measure pass.
		struct Definition
		{
			readonly GridLength _gridLength;
			private double _size;
			public double Offset;

			public bool HasContent { get; set; }

			/// <summary>
			/// The current size of this definition
			/// </summary>
			public double Size
			{
				readonly get => _size;
				set
				{
					_size = value;
					if (!IsStar)
					{
						MinimumSize = value;
					}
				}
			}

			/// <summary>
			/// The minimum size of this definition
			/// For absolute and auto definitions, this is the same as Size
			/// For star definitions, this is the minimum size which can contain the contents of the row/column
			/// </summary>
			public double MinimumSize { get; set; }

			public void Update(double size)
			{
				if (size > Size)
				{
					Size = size;
				}
			}

			public readonly bool IsAuto => _gridLength.IsAuto;
			public readonly bool IsStar => _gridLength.IsStar;
			public readonly bool IsAbsolute => _gridLength.IsAbsolute;

			public readonly GridLength GridLength => _gridLength;

			public Definition(GridLength gridLength)
			{
				_gridLength = gridLength;
				_size = 0;
				Offset = 0;
				MinimumSize = 0;

				if (gridLength.IsAbsolute)
				{
					Size = gridLength.Value;
				}
			}
		}
	}
}
