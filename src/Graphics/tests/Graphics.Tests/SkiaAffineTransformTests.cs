using System.Numerics;
using Microsoft.Maui.Graphics.Skia;
using SkiaSharp;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class SkiaAffineTransformTests
{
	[Theory]
	[InlineData(1, 0, 0, 1, 10, 20)]
	[InlineData(2, 0, 0, 3, 0, 0)]
	[InlineData(0, 1, -1, 0, 40, 0)]
	[InlineData(1, 0.5f, 0.25f, 1, 10, 15)]
	[InlineData(-1, 0, 0, 1, 40, 0)]
	[InlineData(1, 0, 0, 1, 0, 0)]
	public void ConcatenationTransformsPixelsAndRestoresState(float m11, float m12, float m21, float m22, float m31, float m32)
	{
		var transform = new Matrix3x2(m11, m12, m21, m22, m31, m32);
		using var actual = new SKBitmap(100, 100);
		using var expected = new SKBitmap(100, 100);
		actual.Erase(SKColors.Transparent);
		expected.Erase(SKColors.Transparent);
		using var native = new SKCanvas(actual);
		using var canvas = new SkiaCanvas { Canvas = native };
		canvas.Antialias = true;
		canvas.Translate(3, 4);
		canvas.SaveState();
		canvas.ConcatenateTransform(transform);
		canvas.FillColor = Colors.Red;
		canvas.FillRectangle(10, 10, 8, 6);
		canvas.RestoreState();
		canvas.FillColor = Colors.Blue;
		canvas.FillRectangle(60, 60, 5, 5);

		using var expectedCanvas = new SKCanvas(expected);
		using var paint = new SKPaint { Color = SKColors.Red, IsAntialias = true };
		expectedCanvas.Translate(3, 4);
		expectedCanvas.Save();
		// Specify the native matrix independently of MAUI's conversion helper.
		expectedCanvas.Concat(new SKMatrix(m11, m21, m31, m12, m22, m32, 0, 0, 1));
		expectedCanvas.DrawRect(10, 10, 8, 6, paint);
		expectedCanvas.Restore();
		paint.Color = SKColors.Blue;
		expectedCanvas.DrawRect(60, 60, 5, 5, paint);

		Assert.Equal(expected.Pixels, actual.Pixels);
	}
}
