using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests.Shapes
{
	public class ShapePathTests : BaseTestFixture
	{
		static readonly Rect Bounds = new(0, 0, 40, 30);

		[Fact]
		public void RectangleUpdatesForBoundsStrokeAndRadiusWithoutExposingTheCachedPath()
		{
			var rectangle = new Rectangle { Stroke = new SolidColorBrush(Colors.Black), StrokeThickness = 2 };
			var shape = (IShapeWithReusablePath)rectangle;
			_ = shape.GetReusablePathForBounds(Bounds);

			rectangle.GetPath().LineTo(100, 100);
			shape.PathForBounds(Bounds).LineTo(100, 100);
			Assert.Equal(new RectF(1, 1, 38, 28), shape.GetReusablePathForBounds(Bounds).GetBoundsByFlattening(1));

			rectangle.StrokeThickness = 4;
			Assert.Equal(new RectF(2, 2, 36, 26), shape.GetReusablePathForBounds(Bounds).GetBoundsByFlattening(1));
			rectangle.Stroke = null;
			Assert.Equal(new RectF(0, 0, 20, 10), shape.GetReusablePathForBounds(new Rect(0, 0, 20, 10)).GetBoundsByFlattening(1));

			rectangle.RadiusY = 3;
			Assert.Contains(PathOperation.Cubic, shape.GetReusablePathForBounds(Bounds).SegmentTypes);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void PointBasedShapeUpdatesForEditsAndReplacement(bool closed)
		{
			var points = new PointCollection { new(0, 0), new(10, 5) };
			var shape = (IShapeWithReusablePath)(closed ? (Shape)new Polygon { Points = points } : new Polyline { Points = points });
			Assert.Equal(new PointF(10, 5), shape.GetReusablePathForBounds(Bounds)[1]);

			points[1] = new(20, 8);
			Assert.Equal(new PointF(20, 8), shape.GetReusablePathForBounds(Bounds)[1]);

			var replacement = new PointCollection { new(0, 0), new(10, 5) };
			replacement[1] = new(30, 12);
			if (shape is Polygon polygon)
				polygon.Points = replacement;
			else if (shape is Polyline polyline)
				polyline.Points = replacement;
			Assert.Equal(new PointF(30, 12), shape.GetReusablePathForBounds(Bounds)[1]);
		}

		[Fact]
		public void PathUpdatesForSegmentChangesAndNestedPointEdits()
		{
			var segment = new LineSegment { Point = new(10, 5) };
			var figure = new PathFigure { Segments = { segment } };
			var geometry = new PathGeometry { Figures = { figure } };
			var shape = (IShapeWithReusablePath)new Path(geometry);
			Assert.Equal(new PointF(10, 5), shape.GetReusablePathForBounds(Bounds)[1]);

			segment.Point = new(20, 8);
			Assert.Equal(new PointF(20, 8), shape.GetReusablePathForBounds(Bounds)[1]);

			var points = new PointCollection { new(25, 10) };
			figure.Segments.Add(new PolyLineSegment(points));
			Assert.Equal(new PointF(25, 10), shape.GetReusablePathForBounds(Bounds)[2]);
			points[0] = new(30, 12);
			Assert.Equal(new PointF(30, 12), shape.GetReusablePathForBounds(Bounds)[2]);
		}

		[Fact]
		public void RepeatedSegmentStillInvalidatesAfterOneOccurrenceIsRemoved()
		{
			var segment = new LineSegment { Point = new(10, 5) };
			var figure = new PathFigure { Segments = { segment, segment } };
			var shape = (IShapeWithReusablePath)new Path(new PathGeometry { Figures = { figure } });
			AssertMatchesFreshPath(shape);

			figure.Segments.RemoveAt(1);
			AssertMatchesFreshPath(shape);

			segment.Point = new(20, 8);
			AssertMatchesFreshPath(shape);
		}

		[Fact]
		public void PathUpdatesForFigureChangesAndDataReplacement()
		{
			var figure = new PathFigure { Segments = { new LineSegment { Point = new(10, 5) } } };
			var geometry = new PathGeometry { Figures = { figure } };
			var path = new Path(geometry);
			AssertMatchesFreshPath(path);

			figure.StartPoint = new(4, 2);
			figure.IsClosed = true;
			AssertMatchesFreshPath(path);

			geometry.Figures.Clear();
			AssertMatchesFreshPath(path);

			var replacement = new LineGeometry { EndPoint = new(30, 12) };
			path.Data = replacement;
			AssertMatchesFreshPath(path);

			replacement.EndPoint = new(35, 18);
			AssertMatchesFreshPath(path);
		}

		[Fact]
		public void MeasureUsesCurrentGeometryAfterADraw()
		{
			var shape = new Line { X2 = 10, Y2 = 5 };
			_ = ((IShapeWithReusablePath)shape).GetReusablePathForBounds(Bounds);
			Assert.Equal(new Size(10, 5), ((IView)shape).Measure(40, 30));

			shape.X2 = 20;
			shape.Y2 = 8;
			Assert.Equal(new PointF(20, 8), ((IShapeWithReusablePath)shape).GetReusablePathForBounds(Bounds)[1]);
			Assert.Equal(new Size(20, 8), ((IView)shape).Measure(80, 60));
		}

		[Fact]
		public void PathUsingCustomSegmentCanChangeWithoutNotifications()
		{
			var segment = new CustomLineSegment { Point = new(10, 5) };
			var figure = new PathFigure { Segments = { segment } };
			var shape = new Path(new PathGeometry { Figures = { figure } });
			AssertMatchesFreshPath(shape);

			segment.Point = new(20, 8);
			AssertMatchesFreshPath(shape);
		}

		[Fact]
		public void PathUsingCustomGeometryCanChangeWithoutNotifications()
		{
			var geometry = new CustomGeometry();
			var shape = (IShapeWithReusablePath)new Path(geometry);
			Assert.Equal(new PointF(10, 0), shape.GetReusablePathForBounds(Bounds)[1]);

			geometry.End = 20;
			Assert.Equal(new PointF(20, 0), shape.GetReusablePathForBounds(Bounds)[1]);
		}

		static void AssertMatchesFreshPath(IShapeWithReusablePath shape)
		{
			var cached = shape.GetReusablePathForBounds(Bounds);
			Assert.Equal(shape.PathForBounds(Bounds), cached);
		}

		sealed class CustomLineSegment : LineSegment
		{
			protected override void OnPropertyChanged(string propertyName = null)
			{
			}
		}

		sealed class CustomGeometry : Geometry
		{
			public float End = 10;

			public override void AppendPath(PathF path)
			{
				path.MoveTo(0, 0);
				path.LineTo(End, 0);
			}
		}
	}
}
