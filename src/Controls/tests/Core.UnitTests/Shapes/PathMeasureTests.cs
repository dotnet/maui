using Microsoft.Maui.Controls.Shapes;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests.Shapes;

public class PathMeasureTests : BaseTestFixture
{
	// Circle with bounds 192x192 (x: 160..352, y: 0..192), from https://github.com/dotnet/maui/issues/7118
	const string CircleData = "M256 192a96 96 0 1 1 96-96 96 96 0 0 1-96 96z";

	static Path CreatePath(Stretch aspect) => new Path
	{
		Aspect = aspect,
		Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(CircleData),
	};

	[Fact]
	public void UniformPathWithHeightRequestInUnboundedHeightIsSizedFromHeightRequest()
	{
		var path = CreatePath(Stretch.Uniform);
		path.HeightRequest = 40;

		var size = ((IView)path).Measure(400, double.PositiveInfinity);

		Assert.Equal(40, size.Height, 0);
		Assert.Equal(40, size.Width, 0);
	}

	[Fact]
	public void UniformPathWithWidthRequestInUnboundedWidthIsSizedFromWidthRequest()
	{
		var path = CreatePath(Stretch.Uniform);
		path.WidthRequest = 50;

		var size = ((IView)path).Measure(double.PositiveInfinity, 400);

		Assert.Equal(50, size.Width, 0);
		Assert.Equal(50, size.Height, 0);
	}

	[Fact]
	public void UniformPathInUnboundedHeightScalesToAvailableWidth()
	{
		var path = CreatePath(Stretch.Uniform);

		var size = ((IView)path).Measure(96, double.PositiveInfinity);

		Assert.Equal(96, size.Width, 0);
		Assert.Equal(96, size.Height, 0);
	}
}
