using Xunit;

namespace Microsoft.Maui.Graphics.Tests
{
	public class PathRoundedRegressionTests
	{
		[Fact]
		public void ReversedBoundsProduceTheSameRoundedRectangle()
		{
			var normal = new PathF();
			normal.AppendRoundedRectangle(new RectF(10, 20, 40, 30), 8, 5);
			var reversed = new PathF();
			reversed.AppendRoundedRectangle(new RectF(50, 50, -40, -30), 8, 5);
			Assert.Equal(normal, reversed);
			Assert.True(reversed.Closed);
		}
	}
}
