#if ANDROID
using System;
using System.Numerics;
using System.Threading.Tasks;
using Android.Content.Res;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Graphics.Platform;
using Xunit;
using ABitmap = Android.Graphics.Bitmap;
using ACanvas = Android.Graphics.Canvas;
using AColor = Android.Graphics.Color;
using ALayoutDirection = Android.Views.LayoutDirection;

namespace Microsoft.Maui.Graphics.DeviceTests;

public class PlatformCanvasTests
{
	[Theory]
	[InlineData(90, 0)]
	[InlineData(0, 90)]
	[InlineData(50, 20)]
	[InlineData(-40, 0)]
	[InlineData(0, -40)]
	public void ConcatenateTransformTranslatesAlongCorrectAxes(int tx, int ty)
	{
		using var context = new PlatformBitmapExportContext(200, 200);
		var canvas = context.Canvas;
		canvas.FillColor = Colors.Red;
		canvas.ConcatenateTransform(Matrix3x2.CreateTranslation(tx, ty));
		canvas.FillRectangle(60, 60, 20, 20);

		Assert.Equal(AColor.Red, context.Bitmap.GetPixel(70 + tx, 70 + ty));
		Assert.Equal(AColor.Transparent, context.Bitmap.GetPixel(70 + ty, 70 + tx));
		Assert.Equal(AColor.Transparent, context.Bitmap.GetPixel(70, 70));
	}

	[Theory]
	[InlineData(1f, true, 220, 40, 130)]
	[InlineData(1f, false, 220, 40, 130)]
	[InlineData(0.5f, true, 200, 20, 110)]
	[InlineData(0.5f, false, 110, 20, 200)]
	public Task TranslationAtDisplayDensityPreservesCompositionOrder(float nativeScale, bool concatenate, int expectedX, int expectedY, int incorrectX) =>
		MainThread.InvokeOnMainThreadAsync(() =>
		{
			using var bitmap = ABitmap.CreateBitmap(260, 100, ABitmap.Config.Argb8888);
			DrawGraphicsView(bitmap, displayScale: 2, nativeScale, canvas =>
			{
				const int offsetX = 90;

				canvas.FillColor = Colors.Red;
				// Concatenation applies the pixel offset after the native scale; Translate applies it before.
				if (concatenate)
					canvas.ConcatenateTransform(Matrix3x2.CreateTranslation(offsetX, 0));
				else
					canvas.Translate(offsetX, 0);

				canvas.FillRectangle(10, 10, 20, 20);
			});

			Assert.Equal(AColor.Red, bitmap.GetPixel(expectedX, expectedY));
			Assert.Equal(AColor.Transparent, bitmap.GetPixel(incorrectX, expectedY));
		});

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public Task ConcatenateTranslationAfterZoomUsesOnlyDisplayScale(int displayScale) =>
		MainThread.InvokeOnMainThreadAsync(() =>
		{
			using var bitmap = ABitmap.CreateBitmap(220, 100, ABitmap.Config.Argb8888);
			DrawGraphicsView(bitmap, displayScale, nativeScale: 1, canvas =>
			{
				canvas.Scale(2, 2);
				canvas.ConcatenateTransform(Matrix3x2.CreateTranslation(40, 0));
				canvas.FillColor = Colors.Red;
				canvas.FillRectangle(0, 10, 10, 10);
			});

			Assert.Equal(AColor.Red, bitmap.GetPixel(50 * displayScale, 30 * displayScale));
			Assert.Equal(AColor.Transparent, bitmap.GetPixel(90 * displayScale, 30 * displayScale));
		});

	[Fact]
	public void ConcatenateTranslationAfterRotationPreservesCompositionOrder()
	{
		using var context = new PlatformBitmapExportContext(180, 180);
		var canvas = context.Canvas;
		canvas.FillColor = Colors.Red;
		canvas.Rotate(90, 100, 100);
		canvas.ConcatenateTransform(Matrix3x2.CreateTranslation(40, 0));
		canvas.FillRectangle(96, 96, 8, 8);

		Assert.Equal(AColor.Red, context.Bitmap.GetPixel(140, 100));
		Assert.Equal(AColor.Transparent, context.Bitmap.GetPixel(100, 140));
	}

	[Theory]
	[InlineData(1, 0, 90, 50)]
	[InlineData(1, 10, 100, 60)]
	[InlineData(2, 10, 215, 120)]
	public Task ConcatenateTransformWithScalePreservesCompositionOrder(int displayScale, int offsetX, int expectedX, int incorrectX) =>
		MainThread.InvokeOnMainThreadAsync(() =>
		{
			using var bitmap = ABitmap.CreateBitmap(230, 40, ABitmap.Config.Argb8888);
			DrawGraphicsView(bitmap, displayScale, nativeScale: 1, canvas =>
			{
				canvas.FillColor = Colors.Red;
				canvas.Translate(40, 0);
				var transform = Matrix3x2.CreateScale(2);
				transform.M31 = offsetX;
				canvas.ConcatenateTransform(transform);
				canvas.FillRectangle(0, 0, 5, 5);
			});

			Assert.Equal(AColor.Red, bitmap.GetPixel(expectedX, 10));
			Assert.Equal(AColor.Transparent, bitmap.GetPixel(incorrectX, 10));
		});

	static void DrawGraphicsView(ABitmap bitmap, int displayScale, float nativeScale, Action<ICanvas> draw)
	{
		var applicationContext = global::Android.App.Application.Context;
		using var configuration = new Configuration(applicationContext.Resources.Configuration) { DensityDpi = 160 * displayScale };
		using var context = applicationContext.CreateConfigurationContext(configuration);
		using var view = new PlatformGraphicsView(context, drawable: new TestDrawable(draw)) { LayoutDirection = ALayoutDirection.Ltr };
		view.Layout(0, 0, (int)(bitmap.Width / nativeScale), (int)(bitmap.Height / nativeScale));

		using var canvas = new ACanvas(bitmap);
		canvas.Scale(nativeScale, nativeScale);
		view.Draw(canvas);
	}

	sealed class TestDrawable(Action<ICanvas> draw) : IDrawable
	{
		public void Draw(ICanvas canvas, RectF dirtyRect) => draw(canvas);
	}

	[Theory]
	[InlineData("Rectangle")]
	[InlineData("RoundedRectangle")]
	[InlineData("Ellipse")]
	[InlineData("Arc")]
	[InlineData("Path")]
	public void DrawPathUsesStrokeColorAfterGradientFill(string fill)
	{
		using var context = new PlatformBitmapExportContext(200, 100);
		var canvas = context.Canvas;
		canvas.StrokeColor = Colors.Red;
		canvas.StrokeSize = 10;
		canvas.SetFillPaint(CreateGradient(), new RectF(0, 0, 200, 100));

		switch (fill)
		{
			case "Rectangle":
				canvas.FillRectangle(0, 50, 200, 50);
				break;
			case "RoundedRectangle":
				canvas.FillRoundedRectangle(0, 50, 200, 50, 5);
				break;
			case "Ellipse":
				canvas.FillEllipse(0, 50, 200, 50);
				break;
			case "Arc":
				canvas.FillArc(0, 50, 200, 50, 0, 180, true);
				break;
			case "Path":
				var path = new PathF();
				path.MoveTo(0, 50);
				path.LineTo(200, 50);
				path.LineTo(200, 100);
				path.LineTo(0, 100);
				path.Close();
				canvas.FillPath(path);
				break;
		}

		Assert.Equal(AColor.Transparent, context.Bitmap.GetPixel(100, 30));
		canvas.DrawPath(CreateLine(30));
		canvas.DrawPath(CreateLine(40));

		Assert.Equal(AColor.Red, context.Bitmap.GetPixel(100, 30));
		Assert.Equal(AColor.Red, context.Bitmap.GetPixel(100, 40));
	}

	[Fact]
	public void GradientStrokeIsUsedOnceAndRemainsAvailableForFills()
	{
		using var context = new PlatformBitmapExportContext(200, 100);
		var canvas = context.Canvas;
		canvas.StrokeColor = Colors.Red;
		canvas.StrokeSize = 10;
		canvas.SetFillPaint(CreateGradient(), new RectF(0, 0, 200, 100));
		canvas.DrawPath(CreateLine(30));
		canvas.DrawPath(CreateLine(60));
		canvas.FillRectangle(0, 80, 200, 10);
		canvas.FillRectangle(0, 90, 200, 10);

		var gradientPixel = context.Bitmap.GetPixel(100, 85);
		Assert.NotEqual(AColor.Transparent, gradientPixel);
		Assert.NotEqual(AColor.Red, gradientPixel);
		Assert.Equal(gradientPixel, context.Bitmap.GetPixel(100, 30));
		Assert.Equal(AColor.Red, context.Bitmap.GetPixel(100, 60));
		Assert.Equal(gradientPixel, context.Bitmap.GetPixel(100, 95));

		canvas.SetFillPaint(CreateGradient(), new RectF(0, 0, 200, 100));
		canvas.DrawPath(CreateLine(60));
		Assert.Equal(gradientPixel, context.Bitmap.GetPixel(100, 60));
	}

	static LinearGradientPaint CreateGradient() =>
		new LinearGradientPaint(new Point(0, 0), new Point(1, 0))
		{
			StartColor = Colors.White,
			EndColor = Colors.Yellow
		};

	static PathF CreateLine(float y)
	{
		var path = new PathF();
		path.MoveTo(0, y);
		path.LineTo(200, y);
		return path;
	}
}
#endif
