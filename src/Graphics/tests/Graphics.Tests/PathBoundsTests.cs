using System;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests
{
	public class PathBoundsTests
	{
		[Theory]
		[InlineData(0.001f)]
		[InlineData(0.1f)]
		[InlineData(2f)]
		public void StreamingBoundsMatchMaterializedBounds(float flatness)
		{
			foreach (var path in CreatePaths())
			{
				using (path)
				using (var flattened = path.GetFlattenedPath(flatness, true))
				{
					Assert.Equal(GetPointBounds(flattened), GetStreamingBounds(path, flatness));
				}
			}
		}

		[Fact]
		public void StreamingBoundsMatchMaterializedBoundsForRandomCurves()
		{
			var random = new Random(42);
			for (var i = 0; i < 200; i++)
			{
				using var path = new PathF(Next(), Next());
				path.QuadTo(Next(), Next(), Next(), Next());
				path.CurveTo(Next(), Next(), Next(), Next(), Next(), Next());
				using var flattened = path.GetFlattenedPath(0.001f, true);
				Assert.Equal(GetPointBounds(flattened), GetStreamingBounds(path, 0.001f));
			}

			float Next() => (float)(random.NextDouble() * 2000 - 1000);
		}

		[Fact]
		public void AnalyticalBoundsFindQuadraticExtrema()
		{
			using var path = new PathF(0, 0);
			path.QuadTo(100, 200, 200, 0);
			Assert.Equal(new RectF(0, 0, 200, 100), path.GetBoundsByExtrema());
			_ = path.GetBoundsByFlattening();
			Assert.Equal(new RectF(0, 0, 200, 100), path.Bounds);
		}

		[Fact]
		public void AnalyticalBoundsFindCubicExtrema()
		{
			using var path = new PathF(0, 0);
			path.CurveTo(100, 200, 200, -200, 300, 0);
			var bounds = path.GetBoundsByExtrema();
			Assert.Equal(0, bounds.Left);
			Assert.Equal(300, bounds.Right);
			Assert.InRange(Math.Abs(bounds.Top + 100 / Math.Sqrt(3)), 0, 0.00001);
			Assert.InRange(Math.Abs(bounds.Bottom - 100 / Math.Sqrt(3)), 0, 0.00001);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void AnalyticalBoundsContainRandomCurveSamples(bool cubic)
		{
			var random = new Random(17);
			for (var i = 0; i < 100; i++)
			{
				var start = Next();
				var control1 = Next();
				var control2 = Next();
				var end = Next();
				using var path = new PathF(start);
				if (cubic)
					path.CurveTo(control1, control2, end);
				else
					path.QuadTo(control1, end);
				var actual = path.GetBoundsByExtrema();

				for (var step = 0; step <= 1024; step++)
				{
					var t = step / 1024.0;
					var s = 1 - t;
					var x = cubic
						? s * s * s * start.X + 3 * s * s * t * control1.X + 3 * s * t * t * control2.X + t * t * t * end.X
						: s * s * start.X + 2 * s * t * control1.X + t * t * end.X;
					var y = cubic
						? s * s * s * start.Y + 3 * s * s * t * control1.Y + 3 * s * t * t * control2.Y + t * t * t * end.Y
						: s * s * start.Y + 2 * s * t * control1.Y + t * t * end.Y;
					Assert.InRange((float)x, actual.Left - 0.001f, actual.Right + 0.001f);
					Assert.InRange((float)y, actual.Top - 0.001f, actual.Bottom + 0.001f);
				}

				PointF Next() => new PointF((float)(random.NextDouble() * 2000 - 1000), (float)(random.NextDouble() * 2000 - 1000));
			}
		}

		[Theory]
		[InlineData(0, 90, false, 110, 20, 100, 50)]
		[InlineData(0, 90, true, 10, 20, 200, 100)]
		[InlineData(90, 0, true, 110, 20, 100, 50)]
		[InlineData(45, 405, false, 10, 20, 200, 100)]
		[InlineData(45, 405, true, 10, 20, 200, 100)]
		[InlineData(-45, -405, false, 10, 20, 200, 100)]
		[InlineData(-45, 45, false, 180.71068f, 34.64466f, 29.28932f, 70.71068f)]
		[InlineData(350, 370, false, 208.48077f, 61.31759f, 1.51923f, 17.36482f)]
		[InlineData(350, 10, false, 208.48077f, 61.31759f, 1.51923f, 17.36482f)]
		[InlineData(10, 350, true, 208.48077f, 61.31759f, 1.51923f, 17.36482f)]
		[InlineData(350, 10, true, 10, 20, 198.48077f, 100)]
		[InlineData(0, 0, true, 210, 70, 0, 0)]
		public void BoundsIncludeOnlyArcExtremaInSweep(float start, float end, bool clockwise, float x, float y, float width, float height)
		{
			using var path = new PathF();
			path.AddArc(10, 20, 210, 120, start, end, clockwise);
			var bounds = path.Bounds;
			Assert.InRange(Math.Abs(bounds.X - x), 0, 0.0001f);
			Assert.InRange(Math.Abs(bounds.Y - y), 0, 0.0001f);
			Assert.InRange(Math.Abs(bounds.Width - width), 0, 0.0001f);
			Assert.InRange(Math.Abs(bounds.Height - height), 0, 0.0001f);
		}

		[Theory]
		[InlineData(0, 100, 100, 0, 0, 75)]
		[InlineData(0, 0, 100, 100, 0, 100)]
		[InlineData(10, 10, 10, 10, 10, 10)]
		[InlineData(0, 100, 200, 300, 0, 300)]
		public void AnalyticalBoundsHandleDegenerateDerivatives(float p0, float p1, float p2, float p3, float min, float max)
		{
			using var path = new PathF(p0, p0);
			path.CurveTo(p1, p1, p2, p2, p3, p3);
			Assert.Equal(new RectF(min, min, max - min, max - min), path.GetBoundsByExtrema());
		}

		[Fact]
		public void BoundsCacheIsInvalidatedByMutations()
		{
			using var path = new PathF(0, 0);
			path.LineTo(10, 20);
			Assert.Equal(new RectF(0, 0, 10, 20), path.Bounds);
			path.SetPoint(1, 30, 40);
			Assert.Equal(new RectF(0, 0, 30, 40), path.Bounds);
			path.MoveTo(-20, -30).QuadTo(-40, -50, -60, -70);
			Assert.True(path.Bounds.Left <= -59);
			path.AddArc(-100, -100, 100, 100, 0, 90, false);
			_ = path.Bounds;
			path.SetArcAngle(1, 360);
			Assert.Equal(new RectF(-100, -100, 200, 200), path.Bounds);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void UncachedBoundsDoNotAllocate(bool analytical)
		{
			foreach (var path in CreatePaths())
			{
				using (path)
				{
					for (var i = 0; i < 100; i++)
						Calculate();

					var before = GC.GetAllocatedBytesForCurrentThread();
					for (var i = 0; i < 100; i++)
						Calculate();
					Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

					void Calculate()
					{
						path.Invalidate();
						if (analytical)
							_ = path.GetBoundsByExtrema();
						else
							_ = path.GetBoundsByFlattening();
					}
				}
			}
		}

		private static RectF GetStreamingBounds(PathF path, float flatness)
		{
			path.Invalidate();
			return path.GetBoundsByFlattening(flatness);
		}

		private static PathF[] CreatePaths()
		{
			var empty = new PathF();
			var point = new PathF(-10, -20);
			var lines = new PathF(-30, 20);
			lines.LineTo(100, -60);
			lines.Close();
			lines.MoveTo(200, 300).LineTo(250, -90);
			var curves = new PathF(0, 0);
			curves.QuadTo(100, 200, 200, 0).CurveTo(300, 400, -300, -400, 0, 0);
			var arc = new PathF();
			arc.AddArc(10, 20, 210, 120, 25, 300, false);
			arc.AddArc(40, 40, 160, 100, 300, 25, true);
			arc.Close();
			var rounded = new PathF();
			rounded.AppendRoundedRectangle(10, 20, 200, 100, 20);
			return new[] { empty, point, lines, curves, arc, rounded };
		}

		private static RectF GetPointBounds(PathF path)
		{
			if (path.Count == 0)
				return default;
			var left = path[0].X;
			var right = left;
			var top = path[0].Y;
			var bottom = top;
			for (var i = 1; i < path.Count; i++)
			{
				left = Math.Min(left, path[i].X);
				right = Math.Max(right, path[i].X);
				top = Math.Min(top, path[i].Y);
				bottom = Math.Max(bottom, path[i].Y);
			}
			return new RectF(left, top, right - left, bottom - top);
		}
	}
}
