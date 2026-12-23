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
		expectedCanvas.Save();
		// The existing translation is applied before the affine transform.
		expectedCanvas.SetMatrix(new SKMatrix(m11, m21, 3 * m11 + 4 * m21 + m31, m12, m22, 3 * m12 + 4 * m22 + m32, 0, 0, 1));
		expectedCanvas.DrawRect(10, 10, 8, 6, paint);
		expectedCanvas.Restore();
		expectedCanvas.Translate(3, 4);
		paint.Color = SKColors.Blue;
		expectedCanvas.DrawRect(60, 60, 5, 5, paint);

		Assert.Equal(expected.Pixels, actual.Pixels);
	}

	[Fact]
	public void BitmapExportConcatenationScalesGeometryOnce()
	{
		using var context = new SkiaBitmapExportContext(80, 60, 1);
		var canvas = context.Canvas;
		canvas.Antialias = false;
		canvas.FillColor = Colors.Red;
		canvas.ConcatenateTransform(Matrix3x2.CreateScale(2));
		canvas.FillRectangle(0, 0, 10, 10);

		Assert.Equal(SKColors.Red, context.Bitmap.GetPixel(19, 19));
		Assert.Equal(0, context.Bitmap.GetPixel(20, 19).Alpha);
		Assert.Equal(0, context.Bitmap.GetPixel(19, 20).Alpha);
	}

	[Theory]
	[InlineData(1, null, 10, 5, 4, 4)]
	[InlineData(2, null, 20, 10, 8, 8)]
	[InlineData(2, 2f, 20, 10, 8, 8)]
	[InlineData(2, 3f, 20, 15, 8, 12)]
	public void PatternBitmapScalesRecordedAffineTranslation(float scaleX, float? scaleY, int left, int top, int width, int height)
	{
		using var recording = new PictureCanvas(0, 0, 30, 20);
		recording.ConcatenateTransform(Matrix3x2.CreateTranslation(10, 5));
		recording.Antialias = false;
		recording.FillColor = Colors.Red;
		recording.FillRectangle(0, 0, 4, 4);
		var paint = new PatternPaint { Pattern = new PicturePattern(recording.Picture) };

		using var bitmap = scaleY is float y
			? paint.GetPatternBitmap(scaleX, y, currentFigure: null)
			: paint.GetPatternBitmap(scaleX);

		Assert.Equal(SKColors.Red, bitmap.GetPixel(left, top));
		Assert.Equal(SKColors.Red, bitmap.GetPixel(left + width - 1, top + height - 1));
		Assert.Equal(0, bitmap.GetPixel(left - 1, top).Alpha);
		Assert.Equal(0, bitmap.GetPixel(left, top - 1).Alpha);
		Assert.Equal(0, bitmap.GetPixel(left + width, top).Alpha);
		Assert.Equal(0, bitmap.GetPixel(left, top + height).Alpha);
	}

	[Theory]
	[InlineData(1, 0, 21, 65, 21, 56)]
	[InlineData(0, 1, 44, 31, 55, 31)]
	public void PatternBitmapScalesRecordedShearAcrossAxes(float m12, float m21, int insideX, int insideY, int outsideX, int outsideY)
	{
		using var recording = new PictureCanvas(0, 0, 30, 30);
		recording.ConcatenateTransform(new Matrix3x2(1, m12, m21, 1, 0, 0));
		recording.Antialias = false;
		recording.FillColor = Colors.Red;
		recording.FillRectangle(10, 10, 4, 4);
		var paint = new PatternPaint { Pattern = new PicturePattern(recording.Picture) };

		using var bitmap = paint.GetPatternBitmap(2, 3, currentFigure: null);

		Assert.Equal(SKColors.Red, bitmap.GetPixel(insideX, insideY));
		Assert.Equal(0, bitmap.GetPixel(outsideX, outsideY).Alpha);
	}

	[Theory]
	[InlineData(1, 10)]
	[InlineData(2, 20)]
	public void ConcatenatedTranslationUsesDisplayScaleInsteadOfDrawableZoom(float zoom, int expectedWidth)
	{
		using var bitmap = new SKBitmap(80, 60);
		bitmap.Erase(SKColors.Transparent);
		using var native = new SKCanvas(bitmap);
		using var skia = new SkiaCanvas { Canvas = native, DisplayTransformScale = (2, 2) };
		var canvas = new ScalingCanvas(skia);
		canvas.Scale(2, 2);
		canvas.Scale(zoom, zoom);
		canvas.ConcatenateTransform(Matrix3x2.CreateTranslation(10, 5));
		canvas.Antialias = false;
		canvas.FillColor = Colors.Red;
		canvas.FillRectangle(0, 0, 5, 5);

		Assert.Equal(0, bitmap.GetPixel(19, 10).Alpha);
		Assert.Equal(0, bitmap.GetPixel(20, 9).Alpha);
		Assert.Equal(SKColors.Red, bitmap.GetPixel(20, 10));
		Assert.Equal(SKColors.Red, bitmap.GetPixel(19 + expectedWidth, 10));
		Assert.Equal(0, bitmap.GetPixel(20 + expectedWidth, 10).Alpha);
	}
}
