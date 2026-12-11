using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Flex = Microsoft.Maui.Layouts.Flex;

namespace Microsoft.Maui.Benchmarks
{
	/// <summary>
	/// Lays out a wrapping row of fixed-size items (eight per line, default AlignContent.Stretch), both
	/// directly through the Flex engine and through a Controls FlexLayout measure + arrange pass.
	/// </summary>
	[MemoryDiagnoser]
	public class FlexWrapLinesBenchmarker
	{
		const int ItemsPerLine = 8;
		const float ItemSize = 50;
		const float LineWidth = ItemsPerLine * ItemSize;

		Flex.Item _root;
		FlexLayout _flexLayout;

		[Params(1, 2, 3, 25, 100)]
		public int Lines { get; set; }

		[GlobalSetup]
		public void Setup()
		{
			int itemCount = Lines * ItemsPerLine;

			_root = new Flex.Item(LineWidth, 2 * Lines * ItemSize)
			{
				Direction = Flex.Direction.Row,
				Wrap = Flex.Wrap.Wrap,
				AlignContent = Flex.AlignContent.Stretch,
			};

			_flexLayout = new FlexLayout { Wrap = FlexWrap.Wrap };
			_flexLayout.Parent = new ContentView();

			for (int i = 0; i < itemCount; i++)
			{
				_root.Add(new Flex.Item(ItemSize, ItemSize));
				_flexLayout.Add(new FixedSizeView(ItemSize, ItemSize));
			}
		}

		[Benchmark]
		public void FlexEngineLayout() => _root.Layout(false);

		[Benchmark]
		public Size FlexLayoutMeasureAndArrange()
		{
			var size = _flexLayout.CrossPlatformMeasure(LineWidth, double.PositiveInfinity);
			_flexLayout.CrossPlatformArrange(new Rect(0, 0, LineWidth, size.Height));
			return size;
		}

		class FixedSizeView : View
		{
			readonly Size _size;

			public FixedSizeView(double width, double height) => _size = new Size(width, height);

			protected override Size MeasureOverride(double widthConstraint, double heightConstraint) => _size;
		}
	}
}
