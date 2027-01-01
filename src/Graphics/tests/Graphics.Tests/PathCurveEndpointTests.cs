using Xunit;

namespace Microsoft.Maui.Graphics.Tests
{
	public class PathCurveEndpointTests
	{
		[Fact]
		public void FlatteningPreservesCubicEndpointsAndMidpoint()
		{
			var path = new PathF(0, 0);
			path.CurveTo(0, 100, 100, 100, 100, 0);
			var flat = path.GetFlattenedPath(0.001f);
			Assert.Equal(new PointF(100, 0), flat.LastPoint);
			Assert.InRange(flat.Bounds.Bottom, 74.99f, 75.01f);
			Assert.InRange(flat.Bounds.Top, -0.01f, 0.01f);
		}
	}
}
