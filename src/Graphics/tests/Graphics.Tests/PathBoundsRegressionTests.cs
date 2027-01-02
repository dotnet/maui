using Xunit;

namespace Microsoft.Maui.Graphics.Tests
{
	public class PathBoundsRegressionTests
	{
		[Fact]
		public void FlatteningToleranceDoesNotChangeLaterBounds()
		{
			var path = new PathF(0, 0);
			path.CurveTo(0, 100, 100, 100, 100, 0);
			var expected = new PathF(path).GetBoundsByFlattening();
			var expectedBounds = new PathF(path).Bounds;
			var coarse = path.GetBoundsByFlattening(1000);
			Assert.NotEqual(expected, coarse);
			Assert.Equal(expected, path.GetBoundsByFlattening());
			Assert.Equal(expectedBounds, path.Bounds);
			Assert.Equal(coarse, path.GetBoundsByFlattening(1000));
		}
	}
}
