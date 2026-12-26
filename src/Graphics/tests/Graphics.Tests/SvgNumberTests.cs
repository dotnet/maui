using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class SvgNumberTests
{
	[Theory]
	[InlineData("M1e2 2E1 L3e+1 4e-1", 100, 20, 30, 0.4f)]
	[InlineData("M1e-2 2E-1 L3 4", 0.01f, 0.2f, 3, 4)]
	[InlineData("M1 2 L3.5 4.5", 1, 2, 3.5f, 4.5f)]
	[InlineData("M1 2 L3 4 .5 .25", 1, 2, 0.5f, 0.25f)]
	[InlineData("M1 2 L3 4 +5 +6", 1, 2, 5, 6)]
	public void ParsesValidCoordinates(string definition, float x, float y, float endX, float endY)
	{
		var path = PathBuilder.Build(definition);
		Assert.Equal(new PointF(x, y), path.FirstPoint);
		Assert.Equal(new PointF(endX, endY), path.LastPoint);
	}

	[Theory]
	[InlineData("+1 2 M3 4")]
	[InlineData("X +1 2 M3 4")]
	public void SkipsOperandsWithoutAnActiveCommand(string definition)
	{
		var path = PathBuilder.Build(definition);
		Assert.Equal(new[] { PathOperation.Move }, path.SegmentTypes);
		Assert.Equal(new PointF(3, 4), path.LastPoint);
	}

	[Fact]
	public void SkipsOperandsAfterClose()
	{
		var path = PathBuilder.Build("M1 2 L2 3 Z +5 +6 M3 4");
		Assert.Equal(new[] { PathOperation.Move, PathOperation.Line, PathOperation.Close, PathOperation.Move }, path.SegmentTypes);
		Assert.Equal(new PointF(3, 4), path.LastPoint);
	}

	[Theory]
	[InlineData("M1 2 +3 +4 5 6", 3, 4, 5, 6)]
	[InlineData("m1 2 +3 +4 -5 .5", 4, 6, -1, 6.5f)]
	public void TreatsImplicitMoveCoordinatesAsLines(string definition, float lineX, float lineY, float endX, float endY)
	{
		var path = PathBuilder.Build(definition);
		Assert.Equal(new[] { PathOperation.Move, PathOperation.Line, PathOperation.Line }, path.SegmentTypes);
		Assert.Equal(new PointF(lineX, lineY), path[1]);
		Assert.Equal(new PointF(endX, endY), path.LastPoint);
	}
}
