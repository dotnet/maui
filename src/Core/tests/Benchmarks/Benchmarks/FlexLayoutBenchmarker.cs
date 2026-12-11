using System;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;

namespace Microsoft.Maui.Benchmarks
{
	[MemoryDiagnoser]
	public class FlexLayoutBenchmarker
	{
		readonly Border[] _views =
		[
			new Border(), new Border(), new Border(), new Border(), new Border(), new Border(), new Border(),
			new Border(), new Border(), new Border(), new Border(), new Border(), new Border(), new Border()
		];

		const int Iterations = 100;

		[GlobalSetup]
		public void Setup()
		{
			foreach (var view in _views)
			{
				view.WidthRequest = 100 * Random.Shared.NextDouble();
				view.HeightRequest = 100 * Random.Shared.NextDouble();
			}
		}

		[Benchmark]
		public void LayoutLotsOfItemsWithWrap()
		{
			var layout = new FlexLayout { Wrap = FlexWrap.Wrap };

			LayoutLotsOfItems(layout);
		}

		[Benchmark]
		public void LayoutLotsOfItemsNoWrap()
		{
			var layout = new FlexLayout { Wrap = FlexWrap.NoWrap };

			LayoutLotsOfItems(layout);
		}

		private void LayoutLotsOfItems(FlexLayout layout)
		{
			var parent = new Grid();

			layout.Parent = parent;

			for (int x = 0; x < Iterations; x++)
			{
				foreach (var view in _views)
				{
					layout.Add(view);

					// Vary the size of the layout and the views
					double layoutWidth = x * 10 * Random.Shared.NextDouble();
					double layoutHeight = x * 10 * Random.Shared.NextDouble();
					layout.WidthRequest = layoutWidth;
					layout.HeightRequest = layoutHeight;
					view.WidthRequest = x * Random.Shared.NextDouble();
					view.HeightRequest = x * Random.Shared.NextDouble();

					// Vary the properties of the views
					FlexLayout.SetBasis(view, (x % 2 == 0) ? FlexBasis.Auto : new FlexBasis(1, true));
					FlexLayout.SetOrder(view, x % 5);
					FlexLayout.SetGrow(view, x % 3);
					FlexLayout.SetShrink(view, x % 4);

					layout.Arrange(new Rect(0, 0, layoutWidth, layoutHeight));

					// Remove every 10th view
					if (x % 10 == 0)
					{
						layout.Remove(view);
					}
				}

			}
		}
	}

	[MemoryDiagnoser]
	public class FlexLayoutComparisonBenchmarker
	{
		FlexLayout _layout;
		BenchmarkView _updatedChild;
		BenchmarkView _extraChild;
		bool _toggle;

		[Params(10, 100, 1000)]
		public int ChildCount { get; set; }

		[Params(false, true)]
		public bool UseFlexLayout2 { get; set; }

		[GlobalSetup]
		public void Setup()
		{
			const string switchName = "Microsoft.Maui.RuntimeFeature.IsFlexLayout2Enabled";
			bool previous = AppContext.TryGetSwitch(switchName, out bool enabled) && enabled;
			AppContext.SetSwitch(switchName, UseFlexLayout2);
			try
			{
				_layout = new FlexLayout();
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
			_layout.Wrap = FlexWrap.Wrap;
			_layout.AlignContent = FlexAlignContent.Start;
			_layout.AlignItems = FlexAlignItems.Start;
			new Grid().Add(_layout);
			for (int i = 0; i < ChildCount; i++)
				_layout.Add(new BenchmarkView { WidthRequest = 20, HeightRequest = 20 });
			_updatedChild = (BenchmarkView)_layout[ChildCount / 2];
			_extraChild = new BenchmarkView { WidthRequest = 20, HeightRequest = 20 };
		}

		[Benchmark]
		public Size MeasureAndArrange() => PerformLayout();

		[Benchmark]
		public Size UpdateChildAndLayout()
		{
			_toggle = !_toggle;
			_updatedChild.WidthRequest = _toggle ? 18 : 22;
			return PerformLayout();
		}

		[Benchmark]
		public Size AddRemoveChildAndLayout()
		{
			_layout.Add(_extraChild);
			var size = PerformLayout();
			_layout.Remove(_extraChild);
			return size;
		}

		Size PerformLayout()
		{
			var layout = (IFlexLayout)_layout;
			var size = layout.CrossPlatformMeasure(320, double.PositiveInfinity);
			layout.CrossPlatformArrange(new Rect(0, 0, 320, size.Height));
			return size;
		}

		class BenchmarkView : View
		{
			protected override Size MeasureOverride(double widthConstraint, double heightConstraint) =>
				new Size(WidthRequest, HeightRequest);
		}
	}
}
