using Xunit;

namespace Microsoft.Maui.Graphics.Tests
{
	public class GradientGeometryDefaultsTests
	{
		[Fact]
		public void StopsOnlyConstructorsUseDefaultGeometry()
		{
			var stops = new[] { new PaintGradientStop(0, Colors.Red), new PaintGradientStop(1, Colors.Blue) };
			var linear = new LinearGradientPaint(stops);
			var radial = new RadialGradientPaint(stops);
			Assert.Equal(new LinearGradientPaint().EndPoint, linear.EndPoint);
			Assert.Equal(new RadialGradientPaint().Center, radial.Center);
			Assert.Equal(new RadialGradientPaint().Radius, radial.Radius);
			Assert.Same(stops, linear.GradientStops);
			Assert.Same(stops, radial.GradientStops);
		}
	}
}
