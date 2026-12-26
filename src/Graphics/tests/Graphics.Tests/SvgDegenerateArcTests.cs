using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class SvgDegenerateArcTests
{
	[Theory]
	[InlineData("M1 2 A0 5 0 0 1 20 30")]
	[InlineData("M1 2 A5 0 0 1 1 20 30")]
	[InlineData("M1 2 a0 0 0 0 1 19 28")]
	public void ZeroRadiusProducesStraightSegment(string definition)
	{
		var path = PathBuilder.Build(definition);
		Assert.Equal(2, path.OperationCount);
		Assert.Equal(PathOperation.Line, path.GetSegmentType(1));
		Assert.Equal(new PointF(20, 30), path.LastPoint);
	}

	[Fact]
	public void CoincidentEndpointsDoNotCreateAnArc()
	{
		var path = PathBuilder.Build("M1 2 A5 5 0 0 1 1 2 l3 4");
		Assert.Equal(2, path.OperationCount);
		Assert.Equal(new PointF(4, 6), path.LastPoint);
	}
}
