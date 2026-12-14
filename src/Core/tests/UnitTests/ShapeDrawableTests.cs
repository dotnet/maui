using System;
using Microsoft.Maui.Graphics;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.UnitTests
{
	public class ShapeDrawableTests
	{
		[Fact]
		public void OverflowUsesLogicalBoundsToBuildPath()
		{
			var drawingBounds = new RectF(0, 0, 100, 100);
			var renderingBounds = new RectF(0, 0, 100, 125);
			var path = new PathF();
			path.AppendRectangle(new RectF(0, 25, 100, 50));
			var shape = Substitute.For<IShape>();
			shape.PathForBounds(Arg.Any<Rect>()).Returns(path);
			var view = Substitute.For<IShapeView>();
			view.Shape.Returns(shape);
			var drawable = new ShapeDrawable(view)
			{
				DrawingBounds = drawingBounds,
				RenderingBounds = renderingBounds,
			};

			drawable.Draw(Substitute.For<ICanvas>(), renderingBounds);

			shape.Received(1).PathForBounds(drawingBounds);
			GC.KeepAlive(view);
		}

		[Fact]
		public void OverflowOffsetReusesFillAndStrokeCanvasStates()
		{
			var path = new PathF();
			path.AppendRectangle(new RectF(0, 0, 40, 40));
			var shape = Substitute.For<IShape>();
			shape.PathForBounds(Arg.Any<Rect>()).Returns(path);
			var view = Substitute.For<IShapeView>();
			view.Shape.Returns(shape);
			view.Stroke.Returns(new SolidPaint(Colors.Blue));
			view.StrokeThickness.Returns(2d);
			var drawable = new ShapeDrawable(view) { RenderingBounds = new RectF(-10, -20, 50, 60) };
			var canvas = Substitute.For<ICanvas>();

			drawable.Draw(canvas, new RectF(0, 0, 50, 60));

			canvas.Received(2).SaveState();
			canvas.Received(2).RestoreState();
			Received.InOrder(() =>
			{
				canvas.SaveState();
				canvas.Translate(10, 20);
				canvas.FillPath(path, WindingMode.NonZero);
				canvas.RestoreState();
				canvas.SaveState();
				canvas.Translate(10, 20);
				canvas.DrawPath(path);
				canvas.RestoreState();
			});
			GC.KeepAlive(view);
		}
	}
}
