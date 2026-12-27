using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	/// <summary>
	/// Builds the paths that shapes, clips and borders create per draw.
	/// </summary>
	[MemoryDiagnoser]
	public class PathFBenchmarker
	{
		Rectangle _rectangle;
		Ellipse _ellipse;
		PathF _roundedRectangle;

		[GlobalSetup]
		public void Setup()
		{
			_rectangle = new Rectangle { WidthRequest = 100, HeightRequest = 50 };
			_ellipse = new Ellipse { WidthRequest = 100, HeightRequest = 50 };
			_roundedRectangle = new PathF();
			_roundedRectangle.AppendRoundedRectangle(0, 0, 100, 50, 8);
		}

		[Benchmark]
		public PathF RectangleGetPath() => _rectangle.GetPath();

		[Benchmark]
		public PathF EllipseGetPath() => _ellipse.GetPath();

		[Benchmark]
		public PathF AppendRoundedRectangle()
		{
			var path = new PathF();
			path.AppendRoundedRectangle(0, 0, 100, 50, 8);
			return path;
		}

		[Benchmark]
		public PathF CopyRoundedRectangle() => new PathF(_roundedRectangle);

		[Benchmark]
		public PathF AddArc()
		{
			var path = new PathF();
			path.AddArc(0, 0, 100, 50, 0, 90, true);
			return path;
		}
	}
}
