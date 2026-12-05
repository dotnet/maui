using System;
using System.Numerics;
using Microsoft.Maui.Graphics;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.UnitTests
{
	[Category(TestCategory.Core)]
	public class ShapeDrawableTests
	{
		[Fact]
		public void DrawsReusablePathOfShape()
		{
			var shape = new ReusablePathShape();
			var shapeView = CreateShapeView(shape);
			var drawable = new ShapeDrawable(shapeView);
			var canvas = Substitute.For<ICanvas>();

			drawable.Draw(canvas, new RectF(0, 0, 20, 10));
			drawable.Draw(canvas, new RectF(0, 0, 20, 10));

			Assert.Equal(0, shape.PathForBoundsCalls);
			canvas.Received(2).ClipPath(shape.ReusablePath, WindingMode.NonZero);
			canvas.Received(2).FillPath(shape.ReusablePath, WindingMode.NonZero);
			GC.KeepAlive(shapeView);
		}

		[Fact]
		public void RenderTransformIsNotAppliedToReusablePath()
		{
			var shape = new ReusablePathShape();
			var shapeView = CreateShapeView(shape);
			var drawable = new ShapeDrawable(shapeView);
			drawable.UpdateRenderTransform(Matrix3x2.CreateTranslation(5, 0));

			drawable.Draw(Substitute.For<ICanvas>(), new RectF(0, 0, 20, 10));

			Assert.Equal(1, shape.PathForBoundsCalls);
			Assert.Equal(new PointF(0, 0), shape.ReusablePath[0]);
			GC.KeepAlive(shapeView);
		}

		static IShapeView CreateShapeView(IShape shape)
		{
			var shapeView = Substitute.For<IShapeView>();
			shapeView.Shape.Returns(shape);
			return shapeView;
		}

		class ReusablePathShape : IShapeWithReusablePath
		{
			public PathF ReusablePath { get; } = CreatePath();

			public int PathForBoundsCalls { get; private set; }

			public PathF PathForBounds(Rect bounds)
			{
				PathForBoundsCalls++;
				return CreatePath();
			}

			public PathF GetReusablePathForBounds(Rect bounds) => ReusablePath;

			static PathF CreatePath()
			{
				var path = new PathF();
				path.AppendRectangle(0, 0, 20, 10);
				return path;
			}
		}
	}
}
