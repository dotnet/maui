using Xunit;

namespace Microsoft.Maui.Graphics.Tests
{
	public class SvgAfterCloseTests
	{
		[Fact]
		public void RelativeLineAfterCloseBeginsAtPreviousOrigin()
		{
			var path = PathBuilder.Build("M3 4 L9 9 Z l2 1");
			Assert.Equal(2, path.SubPathCount);
			Assert.Equal(PathOperation.Move, path.GetSegmentType(3));
			Assert.Equal(new PointF(3, 4), path[2]);
			Assert.Equal(new PointF(5, 5), path.LastPoint);
		}
	}
}
