using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class GradientSamplingTests
{
	[Theory]
	[InlineData(0.7f, 0.5f)]
	[InlineData(0.8f, 0.75f)]
	[InlineData(0.6f, 0.25f)]
	public void SamplingUsesTheClosestSurroundingStops(float offset, float expectedBlue)
	{
		var gradient = new LinearGradientPaint(new[]
		{
			new PaintGradientStop(0, Colors.Red),
			new PaintGradientStop(0.5f, Colors.Black),
			new PaintGradientStop(0.9f, Colors.Blue),
			new PaintGradientStop(1, Colors.White)
		});
		var actual = gradient.GetColorAt(offset);
		Assert.Equal(0, actual.Red, 5);
		Assert.Equal(0, actual.Green, 5);
		Assert.Equal(expectedBlue, actual.Blue, 5);
		Assert.Equal(1, actual.Alpha);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void SamplingDoesNotDependOnStopOrder(bool reverse)
	{
		var stops = new[] { new PaintGradientStop(0, Colors.Red), new PaintGradientStop(0.5f, Colors.Black), new PaintGradientStop(0.9f, Colors.Blue), new PaintGradientStop(1, Colors.White) };
		if (reverse)
			System.Array.Reverse(stops);
		var gradient = new LinearGradientPaint(stops);
		Assert.Equal(new Color(0f, 0f, 0.5f), gradient.GetColorAt(0.7f));
		Assert.Equal(Colors.Black, gradient.GetColorAt(0.5f));
		Assert.Equal(Colors.Red, gradient.GetColorAt(-0.1f));
		Assert.Equal(Colors.White, gradient.GetColorAt(1.1f));
	}

	[Theory]
	[InlineData(0.25f, 0.5f, 0f, 0f)]
	[InlineData(0.75f, 0.5f, 0.5f, 1f)]
	public void AddOffsetPreservesHardTransition(float offset, float red, float green, float blue)
	{
		var gradient = new LinearGradientPaint(new[]
		{
			new PaintGradientStop(0, Colors.Red),
			new PaintGradientStop(0.5f, Colors.Black),
			new PaintGradientStop(0.5f, Colors.White),
			new PaintGradientStop(1, Colors.Blue)
		});

		gradient.AddOffset(offset);

		Assert.Equal(new Color(red, green, blue), gradient.GradientStops[^1].Color);
	}
}
