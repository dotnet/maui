using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Benchmarks
{
	/// <summary>
	/// Grid, AbsoluteLayout and FlexLayout keep per-child info only for non-BindableObject children,
	/// so creating them and adding or removing ordinary (bindable) children shouldn't pay for it.
	/// </summary>
	[MemoryDiagnoser]
	public class LayoutViewInfoAllocBenchmarker
	{
		Grid _grid;
		AbsoluteLayout _absoluteLayout;
		FlexLayout _flexLayout;
		BoxView _child;

		[GlobalSetup]
		public void Setup()
		{
			_grid = new Grid();
			_absoluteLayout = new AbsoluteLayout();
			_flexLayout = new FlexLayout();
			_child = new BoxView();
		}

		[Benchmark]
		public Grid CreateGrid() => new Grid();

		[Benchmark]
		public AbsoluteLayout CreateAbsoluteLayout() => new AbsoluteLayout();

		[Benchmark]
		public FlexLayout CreateFlexLayout() => new FlexLayout();

		[Benchmark]
		public void GridAddRemoveBindableChild()
		{
			_grid.Add(_child);
			_grid.Remove(_child);
		}

		[Benchmark]
		public void AbsoluteLayoutAddRemoveBindableChild()
		{
			_absoluteLayout.Add(_child);
			_absoluteLayout.Remove(_child);
		}

		[Benchmark]
		public void FlexLayoutAddRemoveBindableChild()
		{
			_flexLayout.Add(_child);
			_flexLayout.Remove(_child);
		}
	}
}
