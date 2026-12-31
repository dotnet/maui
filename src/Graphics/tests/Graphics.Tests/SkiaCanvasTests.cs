using System.Linq;
using Microsoft.Maui.Graphics.Skia;
using SkiaSharp;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class SkiaCanvasTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AddingAnArcDoesNotStrokeAConnectionFromThePreviousSegment(bool appendToReversedPath)
	{
		var path = appendToReversedPath
			? new PathF().AddArc(0, 30, 20, 50, 0, 90, false).LineTo(10, 40).Reverse()
			: new PathF();
		path.MoveTo(0, 0).LineTo(20, 0).AddArc(100, 100, 120, 120, 0, 90, false);
		using var skiaPath = path.AsSkiaPath();
		using var bitmap = new SKBitmap(128, 128);
		using var canvas = new SKCanvas(bitmap);
		using var paint = new SKPaint { Color = SKColors.Red, IsStroke = true, StrokeWidth = 4 };

		canvas.Clear(SKColors.Transparent);
		canvas.DrawPath(skiaPath, paint);

		Assert.Equal(SKColors.Red, bitmap.GetPixel(10, 0));
		Assert.Equal(SKColors.Red, bitmap.GetPixel(117, 103));
		Assert.Equal(0, bitmap.GetPixel(70, 55).Alpha);
	}

	[Theory]
	[InlineData(false, false, 1)]
	[InlineData(true, false, 1)]
	[InlineData(false, true, 1)]
	[InlineData(true, true, 2)]
	public void ReversingDetachedArcPreservesSkiaStroke(bool closed, bool outgoingLine, float scale)
	{
		var path = new PathF(0, 10).LineTo(20, 10)
			.AddArc(100, 30, 120, 50, 0, 90, false);
		if (outgoingLine)
			path.LineTo(105, 45);
		if (closed)
			path.Close();

		var reversed = path.Reverse();
		foreach (var candidate in new[] { path, reversed, reversed.Reverse() })
		{
			using var skiaPath = candidate.AsSkiaPath(scale);
			using var bitmap = new SKBitmap(256, 128);
			using var canvas = new SKCanvas(bitmap);
			using var paint = new SKPaint { Color = SKColors.Red, IsStroke = true, StrokeWidth = 4 };

			canvas.Clear(SKColors.Transparent);
			canvas.DrawPath(skiaPath, paint);

			Assert.Equal(SKColors.Red, bitmap.GetPixel((int)(10 * scale), (int)(10 * scale)));
			Assert.Equal(SKColors.Red, bitmap.GetPixel((int)(117 * scale), (int)(33 * scale)));
			Assert.Equal(0, bitmap.GetPixel((int)(70 * scale), (int)(25 * scale)).Alpha);
			var closingEdgeY = outgoingLine ? 42 : 35;
			var closingEdgeX = outgoingLine ? 114 : 115;
			Assert.Equal(closed, bitmap.GetPixel((int)(closingEdgeX * scale), (int)(closingEdgeY * scale)).Alpha != 0);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ClosingAReversedPathWithDetachedArcsStrokesOnlyTheCorrectChord(bool appendAfterReversal)
	{
		var path = new PathF(0, 10).LineTo(20, 10)
			.AddArc(100, 30, 120, 50, 0, 90, false);
		if (appendAfterReversal)
		{
			path = path.Reverse();
			path.AddArc(50, 30, 70, 50, 0, 90, false).Close();
		}
		else
		{
			path.AddArc(50, 30, 70, 50, 0, 90, false).Close();
			path = path.Reverse();
		}

		using var skiaPath = path.AsSkiaPath();
		using var bitmap = new SKBitmap(128, 64);
		using var canvas = new SKCanvas(bitmap);
		using var paint = new SKPaint { Color = SKColors.Red, IsStroke = true, StrokeWidth = 2 };
		canvas.Clear(SKColors.Transparent);
		canvas.DrawPath(skiaPath, paint);

		Assert.Equal(SKColors.Red, bitmap.GetPixel(65, 35));
		Assert.Equal(0, bitmap.GetPixel(115, 35).Alpha);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void EditingReversedArcConnectorDoesNotHideAnExplicitLine(bool insert)
	{
		var reversed = new PathF(0, 10).LineTo(20, 10)
			.AddArc(100, 30, 120, 50, 0, 90, false).Reverse();
		if (insert)
			reversed.InsertLineTo(new PointF(120, 55), 1);
		else
		{
			reversed.RemoveAllSegmentsAfter(1);
			reversed.LineTo(120, 55);
		}

		using var skiaPath = reversed.AsSkiaPath();
		using var bitmap = new SKBitmap(128, 64);
		using var canvas = new SKCanvas(bitmap);
		using var paint = new SKPaint { Color = SKColors.Red, IsStroke = true, StrokeWidth = 4 };
		canvas.Clear(SKColors.Transparent);
		canvas.DrawPath(skiaPath, paint);
		Assert.Equal(SKColors.Red, bitmap.GetPixel(120, 48));
	}

	[Fact]
	public void ClosingAfterTruncatingAReversedArcConnectsTheNewLineToTheArcStart()
	{
		var reversed = new PathF(0, 10).LineTo(20, 10)
			.AddArc(100, 30, 120, 50, 0, 90, false).Reverse();
		reversed.RemoveAllSegmentsAfter(1);
		reversed.LineTo(135, 28).Close();

		using var skiaPath = reversed.AsSkiaPath();
		using var bitmap = new SKBitmap(144, 64);
		using var canvas = new SKCanvas(bitmap);
		using var paint = new SKPaint { Color = SKColors.Red, IsStroke = true, StrokeWidth = 2 };
		canvas.Clear(SKColors.Transparent);
		canvas.DrawPath(skiaPath, paint);

		Assert.Equal(SKColors.Red, bitmap.GetPixel(124, 29));
		Assert.Equal(0, bitmap.GetPixel(115, 35).Alpha);
	}

	[Theory]
	[InlineData(90, false)]
	[InlineData(360, true)]
	public void ReversingClosedArcAndLinePreservesSkiaFill(float endAngle, bool fillsLowerLeft)
	{
		var path = new PathF().AddArc(0, 0, 20, 20, 0, endAngle, false).LineTo(10, 10);
		path.Close();

		using var original = path.AsSkiaPath();
		using var reversed = path.Reverse().AsSkiaPath();
		Assert.True(original.Contains(12, 8));
		Assert.True(reversed.Contains(12, 8));
		Assert.Equal(fillsLowerLeft, original.Contains(8, 12));
		Assert.Equal(fillsLowerLeft, reversed.Contains(8, 12));
	}

	[Theory]
	[InlineData(25, 18, 30, 240, false, LineCap.Butt, -30, -210, true, false)]
	[InlineData(25, 18, 30, 240, false, LineCap.Butt, -30, -210, true, true)]
	[InlineData(25, 18, 30, 240, false, LineCap.Round, -30, -210, true, false)]
	[InlineData(25, 18, 30, 240, false, LineCap.Square, -30, -210, true, false)]
	[InlineData(25, 18, 30, 240, true, LineCap.Butt, -30, 150, true, false)]
	[InlineData(25, 18, 30, 240, true, LineCap.Round, -30, 150, true, false)]
	[InlineData(25, 18, 30, 240, true, LineCap.Square, -30, 150, true, false)]
	[InlineData(25, 18, 0, 360, false, LineCap.Butt, 0, -360, true, false)]
	[InlineData(25, 18, 0, 360, false, LineCap.Butt, 0, -360, true, true)]
	[InlineData(25, 18, 0, 360, false, LineCap.Round, 0, -360, true, false)]
	[InlineData(25, 18, 0, 360, false, LineCap.Square, 0, -360, true, false)]
	[InlineData(25, 18, 360, 0, true, LineCap.Butt, -360, 360, true, false)]
	[InlineData(25, 18, 360, 0, true, LineCap.Round, -360, 360, true, false)]
	[InlineData(25, 18, 360, 0, true, LineCap.Square, -360, 360, true, false)]
	// Empty non-cardinal full sweeps document a known deviation from other ICanvas implementations, not a desired contract.
	[InlineData(25, 18, 30, 390, false, LineCap.Butt, -30, -360, false, true)]
	[InlineData(25, 18, 30, 390, false, LineCap.Round, -30, -360, false, false)]
	[InlineData(25, 18, 30, 390, false, LineCap.Square, -30, -360, false, false)]
	[InlineData(0, 18, 30, 240, false, LineCap.Butt, -30, -210, false, false)]
	[InlineData(25, 0, 30, 240, false, LineCap.Butt, -30, -210, false, false)]
	public void DrawArcMatchesPathRendering(
		float width,
		float height,
		float startAngle,
		float endAngle,
		bool clockwise,
		LineCap lineCap,
		float expectedStartAngle,
		float expectedSweep,
		bool shouldDrawPixels,
		bool dashed)
	{
		float[] strokePattern = dashed ? [2, 1] : null;
		using var actual = CreateBitmap();
		using var expected = CreateBitmap();
		using var actualPlatformCanvas = new SKCanvas(actual);
		using var expectedPlatformCanvas = new SKCanvas(expected);
		using var canvas = new SkiaCanvas { Canvas = actualPlatformCanvas };
		using var paint = new SKPaint
		{
			Color = SKColors.Red,
			IsAntialias = true,
			IsStroke = true,
			StrokeCap = GetStrokeCap(lineCap),
			StrokeMiter = CanvasDefaults.DefaultMiterLimit,
			StrokeWidth = 3,
		};
		using var pathEffect = strokePattern is null
			? null
			: SKPathEffect.CreateDash(strokePattern.Select(interval => interval * paint.StrokeWidth).ToArray(), 0);
		paint.PathEffect = pathEffect;
		using var pathBuilder = new SKPathBuilder();

		canvas.StrokeColor = Colors.Red;
		canvas.StrokeLineCap = lineCap;
		canvas.StrokeSize = 3;
		canvas.StrokeDashPattern = strokePattern;
		canvas.DrawArc(5, 7, width, height, startAngle, endAngle, clockwise, false);

		pathBuilder.AddArc(new SKRect(5, 7, 5 + width, 7 + height), expectedStartAngle, expectedSweep);
		using var path = pathBuilder.Detach();
		expectedPlatformCanvas.DrawPath(path, paint);

		Assert.Equal(shouldDrawPixels, HasPixels(expected));
		Assert.Equal(shouldDrawPixels, HasPixels(actual));
		Assert.Equal(expected.Bytes, actual.Bytes);
	}

	[Theory]
	[InlineData(25, 18, 30, 240, false, -30, -210, true)]
	[InlineData(25, 18, 30, 240, true, -30, 150, true)]
	[InlineData(25, 18, 0, 360, false, 0, -360, true)]
	[InlineData(25, 18, 0, 360, true, 0, 0, false)]
	[InlineData(25, 18, 360, 0, false, -360, 0, false)]
	[InlineData(25, 18, 360, 0, true, -360, 360, true)]
	// This empty result preserves a known Skia deviation from other ICanvas implementations, not a desired contract.
	[InlineData(25, 18, 30, 390, false, -30, -360, false)]
	[InlineData(0, 18, 30, 240, false, -30, -210, false)]
	[InlineData(25, 0, 30, 240, false, -30, -210, false)]
	public void FillArcMatchesPathRendering(
		float width,
		float height,
		float startAngle,
		float endAngle,
		bool clockwise,
		float expectedStartAngle,
		float expectedSweep,
		bool shouldDrawPixels)
	{
		using var actual = CreateBitmap();
		using var expected = CreateBitmap();
		using var actualPlatformCanvas = new SKCanvas(actual);
		using var expectedPlatformCanvas = new SKCanvas(expected);
		using var canvas = new SkiaCanvas { Canvas = actualPlatformCanvas };
		using var paint = new SKPaint
		{
			Color = SKColors.Red,
			IsAntialias = true,
			IsStroke = false,
		};
		using var pathBuilder = new SKPathBuilder();

		canvas.FillColor = Colors.Red;
		canvas.FillArc(5, 7, width, height, startAngle, endAngle, clockwise);

		pathBuilder.AddArc(new SKRect(5, 7, 5 + width, 7 + height), expectedStartAngle, expectedSweep);
		using var path = pathBuilder.Detach();
		expectedPlatformCanvas.DrawPath(path, paint);

		Assert.Equal(shouldDrawPixels, HasPixels(expected));
		Assert.Equal(shouldDrawPixels, HasPixels(actual));
		Assert.Equal(expected.Bytes, actual.Bytes);
	}

	private static SKBitmap CreateBitmap()
	{
		var bitmap = new SKBitmap(
			new SKImageInfo(40, 40, SKColorType.Rgba8888, SKAlphaType.Premul));
		bitmap.Erase(SKColors.Transparent);
		return bitmap;
	}

	private static bool HasPixels(SKBitmap bitmap)
	{
		foreach (var value in bitmap.Bytes)
		{
			if (value != 0)
				return true;
		}

		return false;
	}

	private static SKStrokeCap GetStrokeCap(LineCap lineCap) =>
		lineCap switch
		{
			LineCap.Round => SKStrokeCap.Round,
			LineCap.Square => SKStrokeCap.Square,
			_ => SKStrokeCap.Butt,
		};
}
