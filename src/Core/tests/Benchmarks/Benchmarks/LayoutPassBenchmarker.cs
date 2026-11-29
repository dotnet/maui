using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Benchmarks
{
	/// <summary>
	/// Measures full Measure + Arrange passes over real Controls layouts whose leaves report a fixed size,
	/// so the numbers reflect the layout managers and frame computation rather than mocking overhead.
	/// </summary>
	[MemoryDiagnoser]
	public class LayoutPassBenchmarker
	{
		IView _mixedGrid;
		IView _autoGrid;
		IView _stack;
		IView _nested;
		IView _emptyGrid;
		IView _collapsedGrid;

		[GlobalSetup]
		public void Setup()
		{
			_mixedGrid = CreateGrid("Auto, *, 100, *", "*, Auto, 2*", withSpans: true);
			_autoGrid = CreateGrid("Auto, Auto, Auto, Auto", "Auto, *, Auto", withSpans: false);
			_emptyGrid = new BenchGrid();

			var collapsedGrid = new BenchGrid();
			for (int i = 0; i < 30; i++)
			{
				collapsedGrid.Add(new FixedSizeView(100, 40) { IsVisible = false });
			}
			_collapsedGrid = collapsedGrid;

			var stack = new BenchVerticalStack { Spacing = 4, Padding = new Thickness(8) };
			for (int i = 0; i < 30; i++)
			{
				stack.Add(new FixedSizeView(100, 40) { Margin = new Thickness(2) });
			}
			_stack = stack;

			var outer = new BenchVerticalStack { Spacing = 2 };
			for (int i = 0; i < 10; i++)
			{
				var row = new BenchHorizontalStack { Spacing = 6 };
				row.Add(new FixedSizeView(40, 40));
				row.Add(CreateGrid("Auto, Auto", "Auto, *", withSpans: false));
				row.Add(new FixedSizeView(60, 20) { HorizontalOptions = LayoutOptions.End });
				outer.Add(row);
			}
			_nested = outer;
		}

		static BenchGrid CreateGrid(string rows, string columns, bool withSpans)
		{
			var grid = new BenchGrid
			{
				RowDefinitions = (RowDefinitionCollection)new RowDefinitionCollectionTypeConverter().ConvertFromInvariantString(rows),
				ColumnDefinitions = (ColumnDefinitionCollection)new ColumnDefinitionCollectionTypeConverter().ConvertFromInvariantString(columns),
				RowSpacing = 2,
				ColumnSpacing = 3,
				Padding = new Thickness(4),
			};

			for (int r = 0; r < grid.RowDefinitions.Count; r++)
			{
				for (int c = 0; c < grid.ColumnDefinitions.Count; c++)
				{
					grid.Add(new FixedSizeView(30 + c * 5, 20 + r * 3) { Margin = new Thickness(1) }, c, r);
				}
			}

			if (withSpans)
			{
				var spanning = new FixedSizeView(200, 50);
				grid.Add(spanning, 0, 0);
				Grid.SetColumnSpan(spanning, 2);
				Grid.SetRowSpan(spanning, 2);
			}

			return grid;
		}

		static void Layout(IView view, double width, double height)
		{
			var size = view.Measure(width, height);
			view.Arrange(new Rect(0, 0, size.Width, size.Height));
		}

		[Benchmark]
		public void MixedGrid() => Layout(_mixedGrid, 400, 800);

		[Benchmark]
		public void AutoGridUnconstrained() => Layout(_autoGrid, double.PositiveInfinity, double.PositiveInfinity);

		[Benchmark]
		public void EmptyGrid() => Layout(_emptyGrid, 400, 800);

		[Benchmark]
		public void CollapsedGrid() => Layout(_collapsedGrid, 400, 800);

		[Benchmark]
		public void VerticalStack() => Layout(_stack, 400, double.PositiveInfinity);

		[Benchmark]
		public void NestedStacksAndGrids() => Layout(_nested, 400, double.PositiveInfinity);

		// Route Measure/Arrange through the cross-platform layout like the platform layout handlers do.
		class BenchGrid : Grid
		{
			protected override Size MeasureOverride(double widthConstraint, double heightConstraint) => CrossPlatformMeasure(widthConstraint, heightConstraint);
			protected override Size ArrangeOverride(Rect bounds) => ArrangeLayout(this, bounds);
		}

		class BenchVerticalStack : VerticalStackLayout
		{
			protected override Size MeasureOverride(double widthConstraint, double heightConstraint) => CrossPlatformMeasure(widthConstraint, heightConstraint);
			protected override Size ArrangeOverride(Rect bounds) => ArrangeLayout(this, bounds);
		}

		class BenchHorizontalStack : HorizontalStackLayout
		{
			protected override Size MeasureOverride(double widthConstraint, double heightConstraint) => CrossPlatformMeasure(widthConstraint, heightConstraint);
			protected override Size ArrangeOverride(Rect bounds) => ArrangeLayout(this, bounds);
		}

		static Size ArrangeLayout(Microsoft.Maui.Controls.Layout layout, Rect bounds)
		{
			var frame = Microsoft.Maui.Layouts.LayoutExtensions.ComputeFrame(layout, bounds);
			layout.CrossPlatformArrange(new Rect(0, 0, frame.Width, frame.Height));
			return frame.Size;
		}

		class FixedSizeView : View
		{
			readonly Size _size;

			public FixedSizeView(double width, double height) => _size = new Size(width, height);

			protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
			{
				var margin = Margin;
				return new Size(_size.Width + margin.HorizontalThickness, _size.Height + margin.VerticalThickness);
			}
		}
	}
}
