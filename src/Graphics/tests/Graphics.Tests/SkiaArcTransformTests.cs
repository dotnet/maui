using Microsoft.Maui.Graphics.Skia;
using SkiaSharp;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class SkiaArcTransformTests
{
	[Theory]
	[InlineData(0)]
	[InlineData(90)]
	[InlineData(37)]
	public void RotationAppliesToBothLinesAndArcs(float degrees)
	{
		var path = new PathF(1, 2).LineTo(3, 4).AddArc(2, 4, 12, 24, 0, 180, true);
		using var actual = path.AsRotatedAndroidPath(new PointF(3, 5), 2, 1.5f, degrees);
		using var expected = path.AsSkiaPath(3);
		var rotation = SKMatrix.CreateRotationDegrees(degrees, 9, 15);
		expected.Transform(in rotation);
		Assert.Equal(expected.Points, actual.Points);
	}

	[Theory]
	[InlineData(1, 0, 0, 1, 1)]
	[InlineData(2, 0, 0, 1, 1)]
	[InlineData(1, 10, 20, 1, 1)]
	[InlineData(2, 5, 8, 3, 0.5f)]
	public void ArcUsesSameTransformAsOtherSegments(float ppu, float ox, float oy, float fx, float fy)
	{
		var path = new PathF().AddArc(2, 4, 12, 24, 0, 180, true);
		using var actual = path.AsSkiaPath(ppu, ox, oy, fx, fy);
		using var expected = new PathF().AddArc(ox + 2 * ppu * fx, oy + 4 * ppu * fy,
			ox + 12 * ppu * fx, oy + 24 * ppu * fy, 0, 180, true).AsSkiaPath();
		Assert.Equal(expected.Bounds, actual.Bounds);
		Assert.Equal(expected.Points, actual.Points);
	}

	[Theory]
	[InlineData(1, 1)]
	[InlineData(2, 3)]
	public void SegmentConversionAppliesZoomAndPixelsPerUnit(float ppu, float zoom)
	{
		var path = new PathF().AddArc(2, 4, 12, 24, 0, 180, true);
		using var actual = path.AsSkiaPathFromSegment(0, ppu, zoom);
		using var expected = new PathF().AddArc(2 * ppu * zoom, 4 * ppu * zoom,
			12 * ppu * zoom, 24 * ppu * zoom, 0, 180, true).AsSkiaPath();
		Assert.Equal(expected.Points, actual.Points);
	}

	[Theory]
	[InlineData(-1, 1)]
	[InlineData(1, -1)]
	public void ReflectionPreservesPartialArc(float fx, float fy)
	{
		var path = new PathF(1, 2).LineTo(3, 4).AddArc(2, 4, 12, 24, 30, 120, true);
		using var actual = path.AsSkiaPath(2, 5, 8, fx, fy);
		using var expected = path.AsSkiaPath();
		var reflection = SKMatrix.CreateScale(2 * fx, 2 * fy);
		reflection.TransX = 5;
		reflection.TransY = 8;
		expected.Transform(in reflection);

		Assert.Equal(expected.Points, actual.Points);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void NegativeZoomPreservesPartialArc(bool rotate)
	{
		var path = new PathF().AddArc(2, 4, 12, 24, 30, 120, true);
		using var actual = rotate
			? path.AsRotatedAndroidPath(new PointF(3, 5), 2, -1, 90)
			: path.AsSkiaPathFromSegment(0, 2, -1);
		using var expected = path.AsSkiaPath();
		var scale = SKMatrix.CreateScale(-2, -2);
		expected.Transform(in scale);
		if (rotate)
		{
			var rotation = SKMatrix.CreateRotationDegrees(90, -6, -10);
			expected.Transform(in rotation);
		}

		Assert.Equal(expected.Points, actual.Points);
	}
}
