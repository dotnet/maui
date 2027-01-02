using Xunit;

namespace Microsoft.Maui.Graphics.Tests
{
	public class GeometryExponentTests
	{
		[Fact]
		public void GeometryParsersAcceptInvariantScientificNotation()
		{
			Assert.True(Point.TryParse("1E-05, -2E+05", out var point));
			Assert.Equal(new Point(1e-5, -2e5), point);
			Assert.True(PointF.TryParse("1E-05, -2E+05", out _));
			Assert.True(Size.TryParse("1E-05, 2E+05", out _));
			Assert.True(SizeF.TryParse("1E-05, 2E+05", out _));
			Assert.True(Rect.TryParse("1E-05, 0, 1E-05, 2E+05", out _));
			Assert.True(RectF.TryParse("1E-05, 0, 1E-05, 2E+05", out _));
		}
	}
}
