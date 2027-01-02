using Xunit;

namespace Microsoft.Maui.Graphics.Tests
{
	public class SvgOpenFigureTests
	{
		[Fact]
		public void ReturningToStartDoesNotCloseAnotherFigure()
		{
			var path = PathBuilder.Build("M0 0 L5 0 L0 0 M10 10 L20 20");
			Assert.Equal(2, path.SubPathCount);
			Assert.False(path.Closed);
			Assert.Equal(PathOperation.Line, path.GetSegmentType(path.OperationCount - 1));
		}
	}
}
