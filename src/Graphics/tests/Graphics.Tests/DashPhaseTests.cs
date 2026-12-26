using Microsoft.Maui.Graphics.Skia;
using SkiaSharp;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class DashPhaseTests
{
	[Theory]
	[InlineData(1, 2)]
	[InlineData(3, 2)]
	[InlineData(2, -1)]
	[InlineData(2, 0)]
	public void ChangingOffsetMovesDashesWithoutReplacingPattern(float width, float phase)
	{
		using var actual = new SKBitmap(80, 20);
		using var expected = new SKBitmap(80, 20);
		actual.Erase(SKColors.Transparent);
		expected.Erase(SKColors.Transparent);
		using var native = new SKCanvas(actual);
		using var canvas = new SkiaCanvas { Canvas = native };
		canvas.StrokeSize = width;
		canvas.StrokeColor = Colors.Red;
		canvas.StrokeDashPattern = new float[] { 4, 2 };
		canvas.StrokeDashOffset = 0;
		canvas.DrawLine(2, 5, 75, 5);
		canvas.StrokeDashOffset = phase;
		canvas.DrawLine(2, 15, 75, 15);
		using var reference = new SKCanvas(expected);
		using var paint = new SKPaint { Color = SKColors.Red, StrokeWidth = width, IsStroke = true, IsAntialias = true };
		using var initial = SKPathEffect.CreateDash(new[] { 4 * width, 2 * width }, 0);
		paint.PathEffect = initial;
		reference.DrawLine(2, 5, 75, 5, paint);
		using var shifted = SKPathEffect.CreateDash(new[] { 4 * width, 2 * width }, phase * width);
		paint.PathEffect = shifted;
		reference.DrawLine(2, 15, 75, 15, paint);
		Assert.Equal(expected.Pixels, actual.Pixels);
	}
}
