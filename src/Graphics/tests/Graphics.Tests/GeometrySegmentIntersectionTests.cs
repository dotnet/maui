using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class GeometrySegmentIntersectionTests
{
	[Theory]
	[InlineData(0, 0, 1, 1, 2, 2, 3, 3, false)]
	[InlineData(0, 0, 1, -1, 2, -2, 3, -3, false)]
	[InlineData(0, 0, 1, 0, 2, 0, 3, 0, false)]
	[InlineData(0, 0, 0, 1, 0, 2, 0, 3, false)]
	[InlineData(0, 0, 0, 0, 1, 1, 1, 1, false)]
	[InlineData(0, 0, 1, 1, 2, 2, 2, 2, false)]
	[InlineData(0, 0, 1, 1, 1, 1, 2, 2, true)]
	[InlineData(0, 0, 2, 2, 1, 1, 3, 3, true)]
	[InlineData(0, 0, 3, 3, 1, 1, 2, 2, true)]
	[InlineData(0, 0, 2, 0, 1, 0, 3, 0, true)]
	[InlineData(0, 0, 0, 2, 0, 1, 0, 3, true)]
	[InlineData(0, 0, 2, 2, 0, 2, 2, 0, true)]
	[InlineData(0, 0, 1, 1, 0, 1, 1, 2, false)]
	[InlineData(0, 0, 0, 0, 0, 0, 0, 0, true)]
	[InlineData(0, 0, 2, 2, 1, 1, 1, 1, true)]
	public void SegmentIntersectionRespectsFiniteBounds(float x0, float y0, float x1, float y1,
		float x2, float y2, float x3, float y3, bool expected)
	{
		Assert.Equal(expected, GeometryUtil.IsLineIntersectingLine(x0, y0, x1, y1, x2, y2, x3, y3));
		Assert.Equal(expected, GeometryUtil.IsLineIntersectingLine(x1, y1, x0, y0, x2, y2, x3, y3));
		Assert.Equal(expected, GeometryUtil.IsLineIntersectingLine(x0, y0, x1, y1, x3, y3, x2, y2));
		Assert.Equal(expected, GeometryUtil.IsLineIntersectingLine(x2, y2, x3, y3, x0, y0, x1, y1));
	}
}
