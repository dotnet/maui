using Xunit;

namespace Microsoft.Maui.Graphics.Tests
{
	public class PathArcstartRegressionTests
	{
		[Fact]
		public void FlattenedArcAfterCloseStartsNewFigure()
		{
			var path = new PathF(0, 0);
			path.LineTo(1, 1);
			path.Close();
			path.AddArc(20, 20, 40, 40, 0, 90, true);
			var flattened = path.GetFlattenedPath(0.1f, true);
			Assert.Equal(2, flattened.SubPathCount);
			Assert.Equal(PathOperation.Move, flattened.GetSegmentType(3));
		}
	}
}
