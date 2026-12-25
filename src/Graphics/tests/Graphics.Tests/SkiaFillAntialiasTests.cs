using Microsoft.Maui.Graphics.Skia;
using SkiaSharp;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class SkiaFillAntialiasTests
{
	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void FilledGeometryHonorsAntialiasBeforeAndAfterPaintCreation(bool antialias, bool drawFirst)
	{
		using var actual = new SKBitmap(40, 40);
		actual.Erase(SKColors.Transparent);
		using var native = new SKCanvas(actual);
		using var canvas = new SkiaCanvas { Canvas = native };
		if (drawFirst)
		{
			canvas.FillRectangle(0, 0, 1, 1);
			native.Clear(SKColors.Transparent);
		}
		canvas.Antialias = antialias;
		canvas.FillColor = Colors.Red;
		canvas.FillEllipse(4.25f, 5.5f, 25.5f, 23.25f);

		using var expected = RenderEllipse(antialias);
		Assert.Equal(expected.Pixels, actual.Pixels);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RestoreStateRestoresFillAntialias(bool antialias)
	{
		using var actual = new SKBitmap(40, 40);
		actual.Erase(SKColors.Transparent);
		using var native = new SKCanvas(actual);
		using var canvas = new SkiaCanvas { Canvas = native };
		canvas.Antialias = antialias;
		canvas.SaveState();
		canvas.Antialias = !antialias;
		canvas.RestoreState();
		canvas.FillColor = Colors.Red;
		canvas.FillEllipse(4.25f, 5.5f, 25.5f, 23.25f);

		using var expected = RenderEllipse(antialias);
		Assert.Equal(expected.Pixels, actual.Pixels);
	}

	[Fact]
	public void ResetStateRestoresDefaultFillAntialias()
	{
		using var actual = new SKBitmap(40, 40);
		actual.Erase(SKColors.Transparent);
		using var native = new SKCanvas(actual);
		using var canvas = new SkiaCanvas { Canvas = native };
		canvas.Antialias = false;
		canvas.ResetState();
		canvas.FillColor = Colors.Red;
		canvas.FillEllipse(4.25f, 5.5f, 25.5f, 23.25f);

		using var expected = RenderEllipse(true);
		Assert.Equal(expected.Pixels, actual.Pixels);
	}

	static SKBitmap RenderEllipse(bool antialias)
	{
		var bitmap = new SKBitmap(40, 40);
		bitmap.Erase(SKColors.Transparent);
		using var canvas = new SKCanvas(bitmap);
		using var paint = new SKPaint { Color = SKColors.Red, IsAntialias = antialias };
		canvas.DrawOval(SKRect.Create(4.25f, 5.5f, 25.5f, 23.25f), paint);
		return bitmap;
	}
}
