using Xunit;

namespace Microsoft.Maui.Graphics.Tests
{
	public class GradientSingleStopTests
	{
		[Fact]
		public void SingleStopIsUsedForFallbackColor()
		{
			var color = Colors.Red.WithAlpha(0.3f);
			var paint = new LinearGradientPaint(new[] { new PaintGradientStop(0.4f, color) });
			Assert.Equal(color, paint.BlendStartAndEndColors());
		}
	}
}
