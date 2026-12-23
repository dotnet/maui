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
		public void PathUsingCustomGeometryCanChangeWithoutNotifications()
		{
			var geometry = new CustomGeometry();
			var shape = (IShapeWithReusablePath)new Path(geometry);
			Assert.Equal(new PointF(10, 0), shape.GetReusablePathForBounds(Bounds)[1]);

			geometry.End = 20;
			Assert.Equal(new PointF(20, 0), shape.GetReusablePathForBounds(Bounds)[1]);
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
