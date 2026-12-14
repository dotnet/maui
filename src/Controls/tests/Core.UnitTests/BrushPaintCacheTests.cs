using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class BrushPaintCacheTests : BaseTestFixture
	{
		[Fact]
		public void ShapeFillAndStrokeReuseTheirPaint()
		{
			var rectangle = new Rectangle
			{
				Fill = new SolidColorBrush(Colors.Red),
				Stroke = new LinearGradientBrush(new GradientStopCollection
				{
					new GradientStop(Colors.Red, 0),
					new GradientStop(Colors.Blue, 1),
				}),
			};
			IShapeView shapeView = rectangle;

			Assert.Same(shapeView.Fill, shapeView.Fill);
			Assert.Same(shapeView.Stroke, shapeView.Stroke);
		}

		[Fact]
		public void ShadowPaintIsReused()
		{
			IShadow shadow = new Shadow { Brush = new RadialGradientBrush(new GradientStopCollection { new GradientStop(Colors.Red, 0) }) };

			Assert.Same(shadow.Paint, shadow.Paint);
		}

		[Fact]
		public void SolidColorBrushColorChangeUpdatesPaint()
		{
			var brush = new SolidColorBrush(Colors.Red);
			IShapeView shapeView = new Rectangle { Fill = brush };
			var before = shapeView.Fill;

			brush.Color = Colors.Green;

			var after = Assert.IsType<SolidPaint>(shapeView.Fill);
			Assert.NotSame(before, after);
			Assert.Equal(Colors.Green, after.Color);
		}

		[Fact]
		public void GradientStopChangeUpdatesPaint()
		{
			var stop = new GradientStop(Colors.Red, 0);
			var brush = new LinearGradientBrush(new GradientStopCollection { stop });
			IStroke stroke = new Rectangle { Stroke = brush };
			var before = stroke.Stroke;

			stop.Color = Colors.Blue;
			var afterColorChange = Assert.IsType<LinearGradientPaint>(stroke.Stroke);
			Assert.NotSame(before, afterColorChange);
			Assert.Equal(Colors.Blue, afterColorChange.GradientStops[0].Color);

			brush.GradientStops.Add(new GradientStop(Colors.Green, 1));
			var afterAdd = Assert.IsType<LinearGradientPaint>(stroke.Stroke);
			Assert.Equal(2, afterAdd.GradientStops.Length);
		}

		[Fact]
		public void GradientGeometryChangeUpdatesPaint()
		{
			var linear = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Colors.Red, 0) });
			var radial = new RadialGradientBrush(new GradientStopCollection { new GradientStop(Colors.Red, 0) });
			IShapeView shapeView = new Rectangle { Fill = linear, Stroke = radial };
			_ = shapeView.Fill;
			_ = shapeView.Stroke;

			linear.EndPoint = new Point(0, 1);
			radial.Radius = 0.25;

			Assert.Equal(new Point(0, 1), Assert.IsType<LinearGradientPaint>(shapeView.Fill).EndPoint);
			Assert.Equal(0.25, Assert.IsType<RadialGradientPaint>(shapeView.Stroke).Radius);
		}
	}
}
