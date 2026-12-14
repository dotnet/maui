using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Layouts.Flex;

namespace Microsoft.Maui.Benchmarks
{
	[MemoryDiagnoser]
	public class CoreLayoutAllocBenchmarker
	{
		Item _wrapped;
		Item _ordered;
		GridLayoutManager _gridWithCollapsed;

		[GlobalSetup]
		public void Setup()
		{
			_wrapped = new Item(1000, 100) { Wrap = Wrap.Wrap, AlignContent = AlignContent.Center };
			for (int i = 0; i < 40; i++)
			{
				_wrapped.Add(new Item(50, 20));
			}

			_ordered = new Item(1000, 100);
			for (int i = 0; i < 40; i++)
			{
				_ordered.Add(new Item(20, 20) { Order = (i * 7) % 5 });
			}

			var grid = new Grid();
			for (int i = 0; i < 20; i++)
			{
				grid.Add(new BoxView { IsVisible = i % 4 != 0 });
			}

			_gridWithCollapsed = new GridLayoutManager(grid);
		}

		[Benchmark]
		public void FlexWrapWithAlignContent() => _wrapped.Layout(false);

		[Benchmark]
		public void FlexOrderedChildren() => _ordered.Layout(false);

		[Benchmark]
		public Size GridWithCollapsedChildren() => _gridWithCollapsed.Measure(500, 500);
	}
}
