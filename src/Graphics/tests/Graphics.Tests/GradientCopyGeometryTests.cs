using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class GradientCopyGeometryTests
{
	[Fact]
	public void CrossTypeCopiesUseDefaultGeometryAndCopyStops()
	{
		var linear = new LinearGradientPaint { StartColor = Colors.Red, EndColor = Colors.Blue };
		var radialCopy = new RadialGradientPaint(linear);
		Assert.Equal(new Point(0.5, 0.5), radialCopy.Center);
		Assert.Equal(0.5, radialCopy.Radius);
		Assert.Equal(Colors.Red, radialCopy.StartColor);
		var linearCopy = new LinearGradientPaint(radialCopy);
		Assert.Equal(new Point(0, 0), linearCopy.StartPoint);
		Assert.Equal(new Point(1, 1), linearCopy.EndPoint);
		Assert.Equal(Colors.Blue, linearCopy.EndColor);
	}

	[Fact]
	public void LinearCopyPreservesDirectionAndIndependentStops()
	{
		var source = new LinearGradientPaint(new[] { new PaintGradientStop(0, Colors.Red), new PaintGradientStop(1, Colors.Blue) }, new Point(0.25, 0.75), new Point(1, 0.5));
		var copy = new LinearGradientPaint(source);
		Assert.Equal(source.StartPoint, copy.StartPoint);
		Assert.Equal(source.EndPoint, copy.EndPoint);
		copy.GradientStops[0].Color = Colors.Green;
		Assert.Equal(Colors.Red, source.GradientStops[0].Color);
	}

	[Fact]
	public void RadialCopyPreservesCenterRadiusAndIndependentStops()
	{
		var source = new RadialGradientPaint(new[] { new PaintGradientStop(0, Colors.Red), new PaintGradientStop(1, Colors.Blue) }, new Point(0.25, 0.75), 0.8);
		var copy = new RadialGradientPaint(source);
		Assert.Equal(source.Center, copy.Center);
		Assert.Equal(source.Radius, copy.Radius);
		copy.GradientStops[0].Color = Colors.Green;
		Assert.Equal(Colors.Red, source.GradientStops[0].Color);
	}
}
