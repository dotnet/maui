using Xunit;

namespace Microsoft.Maui.Graphics.Tests
{
	public class PathArcindexRegressionTests
	{
		[Theory]
		[InlineData(-1)]
		[InlineData(int.MinValue)]
		[InlineData(int.MaxValue)]
		public void InvalidArcIndicesAreIgnored(int index)
		{
			var path = new PathF();
			path.AddArc(0, 0, 20, 20, 30, 90, true);
			Assert.Equal(0, path.GetArcAngle(index));
			Assert.False(path.GetArcClockwise(index));
			path.SetArcAngle(index, 45);
			path.SetArcClockwise(index, false);
			Assert.Equal(30, path.GetArcAngle(0));
			Assert.True(path.GetArcClockwise(0));
		}
	}
}
