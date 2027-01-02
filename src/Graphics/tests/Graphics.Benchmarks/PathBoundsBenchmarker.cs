using System;
using BenchmarkDotNet.Attributes;

namespace Microsoft.Maui.Graphics.Benchmarks
{
	[MemoryDiagnoser]
	public class PathBoundsBenchmarker
	{
		private PathF _path;

		[Params("Lines", "Quadratic", "Cubic", "Doughnut", "RoundedRectangle")]
		public string Shape { get; set; }

		[GlobalSetup]
		public void Setup() => _path = CreatePath(Shape);

		[Benchmark(Baseline = true)]
		public RectF Materialized()
		{
			_path.Invalidate();
			using var flattened = _path.GetFlattenedPath(0.001f, true);
			var bounds = new PathF.BoundsAccumulator();
			for (var i = 0; i < flattened.Count; i++)
				bounds.Add(flattened[i]);
			return bounds.Bounds;
		}

		[Benchmark]
		public RectF Streaming()
		{
			_path.Invalidate();
			return _path.GetBoundsByFlattening();
		}

		[Benchmark]
		public RectF Analytical()
		{
			_path.Invalidate();
			return _path.GetBoundsByExtrema();
		}

		internal static PathF CreatePath(string shape)
		{
			var path = new PathF();
			switch (shape)
			{
				case "Lines":
					path.AppendRectangle(10, 20, 200, 100);
					break;
				case "Quadratic":
					path.MoveTo(0, 0).QuadTo(100, 200, 200, 0);
					break;
				case "Cubic":
					path.MoveTo(0, 0).CurveTo(100, 200, 200, -200, 300, 0);
					break;
				case "Doughnut":
					path.AddArc(0, 0, 200, 200, 25, 300, false);
					path.AddArc(40, 40, 160, 160, 300, 25, true);
					path.Close();
					break;
				case "RoundedRectangle":
					path.AppendRoundedRectangle(10, 20, 200, 100, 20);
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(shape));
			}
			return path;
		}

		internal static void PrintComparison()
		{
			Console.WriteLine("Shape,Materialized,Streaming,Analytical,MaxEdgeDifference");
			foreach (var shape in new[] { "Lines", "Quadratic", "Cubic", "Doughnut", "RoundedRectangle" })
			{
				var benchmark = new PathBoundsBenchmarker { Shape = shape };
				benchmark.Setup();
				var materialized = benchmark.Materialized();
				var streaming = benchmark.Streaming();
				var analytical = benchmark.Analytical();
				var difference = Math.Max(Math.Max(Math.Abs(streaming.Left - analytical.Left), Math.Abs(streaming.Top - analytical.Top)),
					Math.Max(Math.Abs(streaming.Right - analytical.Right), Math.Abs(streaming.Bottom - analytical.Bottom)));
				Console.WriteLine(FormattableString.Invariant($"{shape},\"{materialized}\",\"{streaming}\",\"{analytical}\",{difference:R}"));
			}
		}
	}
}
