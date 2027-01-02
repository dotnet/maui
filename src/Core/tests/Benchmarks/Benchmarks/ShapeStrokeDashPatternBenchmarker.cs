using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	[MemoryDiagnoser]
	public class ShapeStrokeDashPatternBenchmarker
	{
		Rectangle _solid;
		Rectangle _dashed;
		double _dashLength = 1;

		[GlobalSetup]
		public void Setup()
		{
			_solid = new Rectangle();
			_dashed = new Rectangle { StrokeDashArray = new DoubleCollection { 1, 2, 3, 4 } };
			_ = _solid.StrokeDashPattern;
			_ = _dashed.StrokeDashPattern;
		}

		[Benchmark]
		public float[] ReadSolidPattern() => _solid.StrokeDashPattern;

		[Benchmark]
		public float[] ReadDashedPattern() => _dashed.StrokeDashPattern;

		[Benchmark]
		public float[] CreateAndReadSolidPattern() => new Rectangle().StrokeDashPattern;

		[Benchmark]
		public float[] CreateAndReadDashedPattern()
			=> new Rectangle { StrokeDashArray = new DoubleCollection { 1, 2, 3, 4 } }.StrokeDashPattern;

		[Benchmark]
		public float[] ChangeAndReadPattern()
		{
			_dashLength = _dashLength == 1 ? 2 : 1;
			_dashed.StrokeDashArray[0] = _dashLength;
			return _dashed.StrokeDashPattern;
		}
	}
}
