using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests.Shapes;

public class PathMeasureTests : BaseTestFixture
{
	// Circle with bounds 192x192 (x: 160..352, y: 0..192), from https://github.com/dotnet/maui/issues/7118
	const string CircleData = "M256 192a96 96 0 1 1 96-96 96 96 0 0 1-96 96z";
	const string WideRectangleData = "M0,0 L100,0 L100,50 L0,50 Z";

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

	[Fact]
	public void UniformPathWithStrokeThickerThanHeightRequestDoesNotMeasureNegative()
	{
		var path = new Path
		{
			Aspect = Stretch.Uniform,
			Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(WideRectangleData),
			Stroke = new SolidColorBrush(Colors.Red),
			StrokeThickness = 8,
			HeightRequest = 2,
		};

		var size = ((IView)path).Measure(400, double.PositiveInfinity);

		// The width is the stroke inset, and the frame keeps the requested height.
		Assert.Equal(new Size(8, 2), size);
	}

	[Fact]
	public void UniformToFillPathWithHeightRequestInUnboundedHeightScalesToAvailableWidth()
	{
		var path = new Path
		{
			Aspect = Stretch.UniformToFill,
			Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(WideRectangleData),
			HeightRequest = 200,
		};

		var size = ((IView)path).Measure(100, double.PositiveInfinity);

		Assert.Equal(new Size(100, 50), size);
	}

	[Fact]
	public void UniformPathPreservesHeightRequestWhenWidthLimitsScale()
	{
		var path = new Path
		{
			Aspect = Stretch.Uniform,
			Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(WideRectangleData),
			HeightRequest = 40,
		};

		var size = ((IView)path).Measure(65, double.PositiveInfinity);

		// The drawing shrinks to 65 x 32.5, but the frame keeps the requested height so it can be centered.
		Assert.Equal(new Size(65, 40), size);
	}

	[Fact]
	public void UniformPolygonFallbackReservesMarginsOutsideRequestedHeight()
	{
		var handler = Substitute.For<IViewHandler>();
		handler.GetDesiredSize(45, double.PositiveInfinity).Returns(new Size(0, 40));
		var polygon = new Polygon(new PointCollection { new(0, 0), new(100, 0), new(100, 50), new(0, 50) })
		{
			Aspect = Stretch.Uniform,
			HeightRequest = 40,
			Margin = new Thickness(10),
			HorizontalOptions = LayoutOptions.Start,
			Handler = handler,
		};

		IView view = polygon;
		var size = view.Measure(65, double.PositiveInfinity);
		var frame = view.ComputeFrame(new Rect(0, 0, 65, size.Height));

		Assert.Equal(new Size(65, 60), size);
		Assert.Equal(new Rect(10, 10, 45, 40), frame);
	}
}
