using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Layouts.Flex;

namespace Microsoft.Maui.Benchmarks;

[MemoryDiagnoser]
public class FlexSelfSizingBenchmarker
{
	Item _root;

	[Params(12, 60)]
	public int ChildCount { get; set; }

	[GlobalSetup]
	public void Setup()
	{
		_root = new Item { Width = 1000, Height = 1000, AlignItems = AlignItems.Start };
		for (var i = 0; i < ChildCount; i++)
			_root.Add(new Item { Width = 10, Height = 10, SelfSizing = SizeChild });
	}

	[Benchmark]
	public void Measure() => _root.Layout(inMeasureMode: true);

	static void SizeChild(Item item, ref float width, ref float height, bool inMeasureMode)
	{
		width = 10;
		height = 10;
	}
}
