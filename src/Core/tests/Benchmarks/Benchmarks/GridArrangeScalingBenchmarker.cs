using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	[MemoryDiagnoser]
	public class GridArrangeScalingBenchmarker
	{
		GridLayoutManager _manager;
		Grid _grid;
		Rect _bounds;

		[Params(10, 100, 1000, 10000)]
		public int Count { get; set; }

		[GlobalSetup]
		public void Setup()
		{
			_grid = new Grid { RowSpacing = 1, Padding = new Thickness(2, 3, 4, 5) };
			_grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
			for (int i = 0; i < Count; i++)
			{
				_grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(20) });
				var view = new BoxView();
				_grid.Add(view);
				Grid.SetRow(view, i);
			}

			_bounds = new Rect(3, 5, 120, Count * 21 + 7);
			_manager = new GridLayoutManager(_grid);
			_manager.Measure(_bounds.Width, _bounds.Height);
			_manager.ArrangeChildren(_bounds);
		}

		[Benchmark]
		public Size Arrange() => _manager.ArrangeChildren(_bounds);

		[Benchmark]
		public Size MeasureAndArrangeNewManager()
		{
			var manager = new GridLayoutManager(_grid);
			manager.Measure(_bounds.Width, _bounds.Height);
			return manager.ArrangeChildren(_bounds);
		}
	}
}
