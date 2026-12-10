using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Benchmarks
{
	/// <summary>
	/// Measures the z-index bookkeeping a layout handler performs while a layout is populated
	/// child by child (LayoutHandler.Add calls GetLayoutHandlerIndex for every new child) and
	/// when a handler is attached to a populated layout (SetVirtualView calls OrderByZIndex).
	/// The *_Baseline benchmarks run a verbatim copy of the previous algorithms in the same process.
	/// </summary>
	[MemoryDiagnoser]
	[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
	[CategoriesColumn]
	public class LayoutHandlerIndexBenchmarker
	{
		public enum ZIndexPattern
		{
			AllZero,
			Mixed,
			Descending,
		}

		[Params(10, 100, 1_000, 10_000)]
		public int Count { get; set; }

		[Params(ZIndexPattern.AllZero, ZIndexPattern.Mixed, ZIndexPattern.Descending)]
		public ZIndexPattern Pattern { get; set; }

		VerticalStackLayout _populated;

		[GlobalSetup]
		public void Setup()
		{
			_populated = new VerticalStackLayout();
			foreach (var child in CreateChildren())
			{
				_populated.Add(child);
			}
		}

		BoxView[] CreateChildren()
		{
			var children = new BoxView[Count];
			for (int i = 0; i < children.Length; i++)
			{
				children[i] = new BoxView();
				var zIndex = Pattern switch
				{
					ZIndexPattern.Mixed => i % 3,
					ZIndexPattern.Descending => Count - i,
					_ => 0,
				};

				if (zIndex != 0)
				{
					children[i].ZIndex = zIndex;
				}
			}

			return children;
		}

		// Mirrors LayoutHandler.Add on every platform: the child is appended, then the handler
		// computes the platform index for it.
		[Benchmark(Baseline = true), BenchmarkCategory("PopulateByAdd")]
		public int PopulateByAdd_Baseline()
		{
			var layout = new VerticalStackLayout();
			var sum = 0;
			foreach (var child in CreateChildren())
			{
				layout.Add(child);
				sum += BaselineGetLayoutHandlerIndex(layout, child);
			}

			return sum;
		}

		[Benchmark, BenchmarkCategory("PopulateByAdd")]
		public int PopulateByAdd()
		{
			var layout = new VerticalStackLayout();
			var sum = 0;
			foreach (var child in CreateChildren())
			{
				layout.Add(child);
				sum += layout.GetLayoutHandlerIndex(child);
			}

			return sum;
		}

		// The cost of creating and adding the children without any handler index computation.
		[Benchmark, BenchmarkCategory("PopulateByAdd")]
		public int PopulateByAdd_NoHandlerIndex()
		{
			var layout = new VerticalStackLayout();
			foreach (var child in CreateChildren())
			{
				layout.Add(child);
			}

			return layout.Count;
		}

		[Benchmark(Baseline = true), BenchmarkCategory("OrderByZIndex")]
		public int OrderByZIndex_Baseline() => BaselineOrderByZIndex(_populated).Length;

		[Benchmark, BenchmarkCategory("OrderByZIndex")]
		public int OrderByZIndex() => _populated.OrderByZIndex().Length;

		static IView[] BaselineOrderByZIndex(ILayout layout)
		{
			var count = layout.Count;
			var views = new IView[count];
			for (int i = 0; i < count; i++)
			{
				var view = layout[i];
				var zIndex = view.ZIndex;
				var j = i - 1;
				while (j >= 0 && views[j].ZIndex > zIndex)
				{
					views[j + 1] = views[j];
					j--;
				}
				views[j + 1] = view;
			}

			return views;
		}

		static int BaselineGetLayoutHandlerIndex(ILayout layout, IView view)
		{
			var count = layout.Count;
			switch (count)
			{
				case 0:
					return -1;
				case 1:
					return view == layout[0] ? 0 : -1;
				default:
					var found = false;
					var zIndex = view.ZIndex;
					var lowerViews = 0;

					for (int i = 0; i < count; i++)
					{
						var child = layout[i];
						var childZIndex = child.ZIndex;

						if (child == view)
						{
							found = true;
						}

						if (childZIndex < zIndex || !found && childZIndex == zIndex)
						{
							++lowerViews;
						}
					}

					return found ? lowerViews : -1;
			}
		}
	}
}
