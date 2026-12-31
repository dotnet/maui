using Xunit;

namespace Microsoft.Maui.Graphics.Tests
{
	public class PathInsertEmptyTests
	{
		[Fact]
		public void InsertingFirstLineStartsAPath()
		{
			var path = new PathF();
			path.InsertLineTo(new PointF(4, 5), 0);
			Assert.Equal(1, path.SubPathCount);
			Assert.Equal(PathOperation.Move, path.GetSegmentType(0));
			Assert.Equal(new PointF(4, 5), path.FirstPoint);
		}
	}
}
