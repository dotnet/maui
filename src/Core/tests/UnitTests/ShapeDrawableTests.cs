using System;
using Microsoft.Maui.Graphics;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.UnitTests
{
	public class ShapeDrawableTests
	{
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
