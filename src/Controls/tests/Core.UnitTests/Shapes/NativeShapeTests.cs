using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests.Shapes
{
	public class NativeShapeTests : BaseTestFixture
	{
		[Fact]
		public void UniformRoundRectangleIsNative()
		{
			INativeShape shape = new RoundRectangle { CornerRadius = new CornerRadius(9), StrokeThickness = 2 };

			Assert.True(shape.TryGetNativeShape(out var kind, out var radius, out var stroke));
			Assert.Equal(NativeShapeKind.RoundRectangle, kind);
			Assert.Equal(9, radius);
			Assert.Equal(2, stroke);
		}

		[Fact]
		public void NonUniformRoundRectangleIsNotNative()
		{
			INativeShape shape = new RoundRectangle { CornerRadius = new CornerRadius(9, 9, 0, 0) };

			Assert.False(shape.TryGetNativeShape(out var kind, out _, out _));
			Assert.Equal(NativeShapeKind.None, kind);
		}

		[Fact]
		public void ChangingGeometryUpdatesShapeOnHandlerWithoutControlsMapper()
		{
			var line = new Line();
			var handler = new UpdateValueTrackingHandlerStub();
			line.Handler = handler;
			handler.UpdatedProperties.Clear();

			line.X2 = 10;

			Assert.Contains(nameof(IShapeView.Shape), handler.UpdatedProperties);
		}

		[Fact]
		public void EllipseIsNative()
		{
			INativeShape shape = new Ellipse();

			Assert.True(shape.TryGetNativeShape(out var kind, out _, out _));
			Assert.Equal(NativeShapeKind.Ellipse, kind);
		}

		[Fact]
		public void RectangleWithRadiusIsNotNative()
		{
			Assert.True(((INativeShape)new Rectangle()).TryGetNativeShape(out var kind, out _, out _));
			Assert.Equal(NativeShapeKind.Rectangle, kind);
			Assert.False(((INativeShape)new Rectangle { RadiusX = 4, RadiusY = 4 }).TryGetNativeShape(out _, out _, out _));
		}

		[Fact]
		public void ShapesWithNonFillAspectAreNotNative()
		{
			Assert.False(((INativeShape)new Ellipse { Aspect = Stretch.Uniform }).TryGetNativeShape(out _, out _, out _));
		}
	}
}
