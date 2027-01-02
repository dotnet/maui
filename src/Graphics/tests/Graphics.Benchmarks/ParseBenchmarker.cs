using System.Collections.Generic;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Graphics.Text;
using Microsoft.Maui.Graphics.Text.Renderer;

namespace Microsoft.Maui.Graphics.Benchmarks
{
	[MemoryDiagnoser]
	public class ParseBenchmarker
	{
		[Benchmark]
		public bool ParsePoint() => Point.TryParse("12.5, 34.25", out _);

		[Benchmark]
		public bool ParsePointF() => PointF.TryParse("12.5, 34.25", out _);

		[Benchmark]
		public bool ParseSize() => Size.TryParse("100, 200.5", out _);

		[Benchmark]
		public bool ParseSizeF() => SizeF.TryParse("100, 200.5", out _);

		[Benchmark]
		public bool ParseRect() => Rect.TryParse("10, 20.5, 300, 400.75", out _);

		[Benchmark]
		public bool ParseRectF() => RectF.TryParse("10, 20.5, 300, 400.75", out _);

		[Benchmark]
		public Insets ParseInsets() => Insets.Parse("1.5,2,3.25,4");

		[Benchmark]
		public InsetsF ParseInsetsF() => InsetsF.Parse("1.5,2,3.25,4");

		[Benchmark]
		public float[] ParseTextColor() => "#FF8800CC".Parse();

		[Benchmark]
		public int[] ParseTextColorAsInts() => "#F80".ParseAsInts();

		[Benchmark]
		public Dictionary<string, string> ParseCss() => SimpleCssParser.Parse("color: #FF0000; background: #00FF00; font-weight: bold");
	}
}
