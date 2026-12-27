#if ANDROID
using System;
using System.Numerics;
using System.Threading.Tasks;
using Android.Graphics;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Graphics.Platform;
using Xunit;

namespace Microsoft.Maui.Graphics.DeviceTests;

public class PlatformCanvasTests
{
	const int Transparent = 0;
	const int Red = unchecked((int)0xFFFF0000);
	const int Blue = unchecked((int)0xFF0000FF);
	const int White = unchecked((int)0xFFFFFFFF);
	const int Black = unchecked((int)0xFF000000);

	// A new state's font paint keeps TextPaint's default size until a font size is set.
	static readonly float DefaultTextSize = new global::Android.Text.TextPaint().TextSize;

	[Fact]
	public Task RoundedBoxDirectDrawMatchesRecording() => MainThread.InvokeOnMainThreadAsync(() =>
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(29))
			return;

		const int size = 40;
		var context = global::Android.App.Application.Context;
		var box = new Controls.BoxView { Color = new Color(1f, 0f, 0f, 0.5f), CornerRadius = 20 };
		var shape = new ShapeDrawable(box);
		using var direct = new PlatformGraphicsView(context, shape);
		using var recorded = new PlatformGraphicsView(context, new RecordingDrawable(shape));
		var directPixels = Render(direct);
		var recordedPixels = Render(recorded);

		Assert.Equal(recordedPixels, directPixels);
		Assert.Equal(Blue, directPixels[0]);
		Assert.NotEqual(Blue, directPixels[size * (size / 2) + size / 2]);
		GC.KeepAlive(box);

		static int[] Render(PlatformGraphicsView view)
		{
			using var bitmap = Bitmap.CreateBitmap(size, size, Bitmap.Config.Argb8888);
			using var canvas = new Canvas(bitmap);
			view.Layout(0, 0, size, size);
			bitmap.EraseColor(global::Android.Graphics.Color.Blue);
			view.Draw(canvas);

			var pixels = new int[size * size];
			bitmap.GetPixels(pixels, 0, size, 0, 0, size, size);
			return pixels;
		}
	});

	sealed class RecordingDrawable(ShapeDrawable shape) : IDrawable
	{
		public void Draw(ICanvas canvas, RectF dirtyRect) => shape.Draw(canvas, dirtyRect);
	}

	[Fact]
	public void RepeatedDrawStringReusesTextLayouts()
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(28))
			return;

		using var canvas = new PlatformCanvas { FontSize = 18 };

		var layout = canvas.GetTextLayout("100", 90, global::Android.Text.Layout.Alignment.AlignNormal, out bool ownedByCaller);
		Assert.False(ownedByCaller);
		Assert.Same(layout, canvas.GetTextLayout("100", 90, global::Android.Text.Layout.Alignment.AlignNormal, out _));
		Assert.NotSame(layout, canvas.GetTextLayout("200", 90, global::Android.Text.Layout.Alignment.AlignNormal, out _));
		Assert.NotSame(layout, canvas.GetTextLayout("100", 80, global::Android.Text.Layout.Alignment.AlignNormal, out _));
		Assert.NotSame(layout, canvas.GetTextLayout("100", 90, global::Android.Text.Layout.Alignment.AlignOpposite, out _));
		Assert.Same(layout, canvas.GetTextLayout("100", 90, global::Android.Text.Layout.Alignment.AlignNormal, out _));

		canvas.FontSize = 19;
		Assert.NotSame(layout, canvas.GetTextLayout("100", 90, global::Android.Text.Layout.Alignment.AlignNormal, out _));
	}

	[Fact]
	public void CachedTextLayoutUsesCurrentFontColorSizeAndWidth()
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(28))
			return;

		const int size = 160;
		using var bitmap = Bitmap.CreateBitmap(size, size, Bitmap.Config.Argb8888);
		using var nativeCanvas = new Canvas(bitmap);
		using var uncached = new StateExposingCanvas();
		using var cached = new PlatformCanvas();

		Compare(14, Colors.Red, 75);
		Compare(14, Colors.Blue, 75);
		Compare(14, Colors.Blue, 55);
		Compare(23, Colors.Blue, 75);
		Compare(14, Colors.Red, 75);
		Compare(12.01f, Colors.Red, 75);
		Compare(12.99f, Colors.Red, 75);
		Compare(14, Colors.Red, 75, Font.DefaultBold);
		Compare(14, Colors.Red, 75);

		void Compare(float fontSize, Color color, float width, IFont font = null)
		{
			var expected = Render(uncached, fontSize, color, width, font);
			Assert.Contains(expected, pixel => pixel != Transparent);
			Assert.Equal(expected, Render(cached, fontSize, color, width, font));
		}

		int[] Render(PlatformCanvas canvas, float fontSize, Color color, float width, IFont font)
		{
			bitmap.EraseColor(global::Android.Graphics.Color.Transparent);
			canvas.Canvas = nativeCanvas;
			canvas.Font = font ?? Font.Default;
			canvas.FontSize = fontSize;
			canvas.FontColor = color;
			canvas.DrawString("Text\nעברית", 6, 8, width, 90, HorizontalAlignment.Right, VerticalAlignment.Center);
			canvas.DrawString("Centered", 80, 125, HorizontalAlignment.Center);
			canvas.DrawString("Right", 154, 150, HorizontalAlignment.Right);
			canvas.Canvas = null;

			var pixels = new int[size * size];
			bitmap.GetPixels(pixels, 0, size, 0, 0, size, size);
			return pixels;
		}
	}

	[Fact]
	public void ReusedGradientPaintReflectsChangedStopsAndBounds()
	{
		using var bitmap = Bitmap.CreateBitmap(8, 8, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var canvas = new PlatformCanvas();
		var paint = new LinearGradientPaint(new[] { new PaintGradientStop(0, Colors.Red), new PaintGradientStop(1, Colors.Red) }, new Point(0, 0), new Point(1, 0));

		Fill(new RectF(0, 0, 8, 8));
		Assert.Equal(Red, bitmap.GetPixel(4, 4));

		// The same stop objects are changed in place.
		paint.GradientStops[0].Color = Colors.Blue;
		paint.GradientStops[1].Color = Colors.Blue;
		Fill(new RectF(0, 0, 8, 8));
		Assert.Equal(Blue, bitmap.GetPixel(4, 4));

		// A red-to-blue gradient over the left half clamps to blue on the right half.
		paint.GradientStops[0].Color = Colors.Red;
		Fill(new RectF(0, 0, 4, 8));
		Assert.Equal(Blue, bitmap.GetPixel(6, 4));
		Fill(new RectF(0, 0, 8, 8));
		Assert.NotEqual(Blue, bitmap.GetPixel(4, 4));

		void Fill(RectF bounds)
		{
			canvas.Canvas = androidCanvas;
			canvas.SetFillPaint(paint, bounds);
			canvas.FillRectangle(0, 0, 8, 8);
			canvas.Canvas = null;
		}
	}

	[Fact]
	public void ConcatenatingTranslationMovesTheDrawingRight()
	{
		using var bitmap = Bitmap.CreateBitmap(8, 8, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var canvas = new PlatformCanvas { Canvas = androidCanvas };

		canvas.ConcatenateTransform(Matrix3x2.CreateTranslation(4, 0));
		canvas.FillColor = Colors.Red;
		canvas.FillRectangle(1, 1, 2, 2);

		Assert.Equal(Red, bitmap.GetPixel(5, 1));
		Assert.Equal(Transparent, bitmap.GetPixel(1, 5));
	}

	[Fact]
	public void SettingAndResettingTransformPreservesClipStylesAndSavedTransform()
	{
		using var bitmap = Bitmap.CreateBitmap(30, 24, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		androidCanvas.Translate(2, 1);
		using var platformCanvas = new StateExposingCanvas { Canvas = androidCanvas };
		var canvas = new ScalingCanvas(platformCanvas);
		canvas.Scale(2, 2);
		platformCanvas.CaptureBaseTransform();
		canvas.CaptureBaseTransform();

		canvas.ClipRectangle(0, 0, 9, 10);
		canvas.FillColor = Colors.Red;
		canvas.StrokeColor = Colors.Blue;
		canvas.StrokeSize = 2;
		canvas.FontSize = 12;

		canvas.Translate(5, 0);
		canvas.Scale(2, 2);
		canvas.SaveState();
		canvas.SetTransform(Matrix3x2.CreateTranslation(3, 1));
		canvas.FillRectangle(0, 0, 10, 1);
		Assert.Equal(4f, platformCanvas.State.StrokePaintWithAlpha.StrokeWidth);
		Assert.Equal(24f, platformCanvas.State.FontPaint.TextSize);

		canvas.Scale(2, 2);
		canvas.ResetTransform();
		canvas.FillRectangle(0, 3, 10, 1);
		canvas.DrawLine(2, 8, 6, 8);
		Assert.Equal(24f, platformCanvas.State.FontPaint.TextSize);

		Assert.True(canvas.RestoreState());
		Assert.Equal(8f, platformCanvas.State.StrokePaintWithAlpha.StrokeWidth);
		Assert.Equal(48f, platformCanvas.State.FontPaint.TextSize);
		canvas.FillRectangle(0, 3, 1, 1);

		Assert.Equal(Red, bitmap.GetPixel(9, 4));
		Assert.Equal(Transparent, bitmap.GetPixel(7, 4));
		Assert.Equal(Transparent, bitmap.GetPixel(20, 4));
		Assert.Equal(Red, bitmap.GetPixel(3, 8));
		Assert.Equal(Transparent, bitmap.GetPixel(20, 8));
		Assert.Equal(Blue, bitmap.GetPixel(10, 16));
		Assert.Equal(Transparent, bitmap.GetPixel(10, 14));
		Assert.Equal(Red, bitmap.GetPixel(13, 14));
		Assert.Equal(Transparent, bitmap.GetPixel(3, 14));
	}

	[Fact]
	public void DrawPathUsesStrokeColorAfterRestoringSolidFill()
	{
		using var bitmap = Bitmap.CreateBitmap(20, 12, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var canvas = new PlatformCanvas { Canvas = androidCanvas };
		var path = new PathF();
		path.AppendRectangle(2, 2, 16, 8);
		canvas.StrokeSize = 2;
		canvas.StrokeColor = Colors.Black;
		canvas.SetFillPaint(Colors.White.AsPaint(), path.Bounds);
		canvas.SaveState();
		var gradient = new LinearGradientPaint(new Point(0, 0), new Point(1, 0))
		{
			StartColor = Colors.Red,
			EndColor = Colors.Blue,
		};
		canvas.SetFillPaint(gradient, path.Bounds);
		Assert.True(canvas.RestoreState());
		canvas.DrawPath(path);

		Assert.Equal(Black, bitmap.GetPixel(3, 2));
		Assert.Equal(Transparent, bitmap.GetPixel(10, 6));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void DrawPathUsesActiveGradientStroke(bool radial)
	{
		using var bitmap = Bitmap.CreateBitmap(20, 12, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var canvas = new PlatformCanvas { Canvas = androidCanvas };
		var bounds = new RectF(2, 2, 16, 8);
		var path = new PathF();
		path.AppendRectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height);
		GradientPaint gradient = radial
			? new RadialGradientPaint(new Point(0, 0), 1)
			: new LinearGradientPaint(new Point(0, 0), new Point(1, 0));
		gradient.StartColor = Colors.Red;
		gradient.EndColor = Colors.Blue;
		canvas.StrokeSize = 2;
		canvas.StrokeColor = Colors.Black;
		canvas.SetFillPaint(gradient, path.Bounds);
		canvas.SaveState();
		canvas.SetFillPaint(Colors.White.AsPaint(), path.Bounds);
		Assert.True(canvas.RestoreState());
		canvas.DrawPath(path);

		int start = bitmap.GetPixel(3, 2);
		int end = bitmap.GetPixel(16, 2);
		Assert.NotEqual(Black, start);
		Assert.NotEqual(Black, end);
		Assert.NotEqual(start, end);
		Assert.Equal(Transparent, bitmap.GetPixel(10, 6));
	}

	[Theory]
	[InlineData(false, 1)]
	[InlineData(true, 1)]
	[InlineData(false, 0)]
	[InlineData(true, 0)]
	public void AbsoluteTransformRestoresGradientBoundsCollapsedByZeroScale(bool reset, int scaleY)
	{
		using var bitmap = Bitmap.CreateBitmap(20, 10, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var platformCanvas = new PlatformCanvas { Canvas = androidCanvas };
		var canvas = new ScalingCanvas(platformCanvas);
		var gradient = new RadialGradientPaint(new Point(0.5, 0.5), 1)
		{
			StartColor = Colors.Red,
			EndColor = Colors.Blue,
		};
		var bounds = new RectF(0, 0, 10, 10);

		canvas.ConcatenateTransform(Matrix3x2.CreateScale(0, scaleY));
		canvas.SetFillPaint(gradient, bounds);
		if (reset)
			canvas.ResetTransform();
		else
			canvas.SetTransform(Matrix3x2.Identity);
		canvas.FillRectangle(bounds);

		canvas.Translate(10, 0);
		canvas.SetFillPaint(gradient, bounds);
		canvas.FillRectangle(bounds);

		Assert.NotEqual(Transparent, bitmap.GetPixel(15, 5));
		Assert.NotEqual(bitmap.GetPixel(15, 5), bitmap.GetPixel(10, 0));
		Assert.Equal(bitmap.GetPixel(15, 5), bitmap.GetPixel(5, 5));
		Assert.Equal(bitmap.GetPixel(10, 0), bitmap.GetPixel(0, 0));
	}

	[Fact]
	public void ReplacingCollapsedRadialGradientDoesNotRestoreItOnReset()
	{
		using var bitmap = Bitmap.CreateBitmap(10, 10, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var platformCanvas = new PlatformCanvas { Canvas = androidCanvas };
		var canvas = new ScalingCanvas(platformCanvas);
		var bounds = new RectF(0, 0, 10, 10);
		var gradient = new RadialGradientPaint(new Point(0.5, 0.5), 1)
		{
			StartColor = Colors.Red,
			EndColor = Colors.Blue,
		};

		canvas.ConcatenateTransform(Matrix3x2.CreateScale(0));
		canvas.SetFillPaint(gradient, bounds);
		canvas.SetFillPaint(Colors.White.AsPaint(), bounds);
		canvas.ResetTransform();
		canvas.FillRectangle(bounds);

		Assert.Equal(White, bitmap.GetPixel(5, 5));
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void AbsoluteTransformPreservesFillColorWhenRecoveringCollapsedGradient(bool reset, bool transparentFill)
	{
		using var bitmap = Bitmap.CreateBitmap(20, 10, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var platformCanvas = new PlatformCanvas { Canvas = androidCanvas };
		var canvas = new ScalingCanvas(platformCanvas);
		var bounds = new RectF(0, 0, 10, 10);
		var gradient = new RadialGradientPaint(new Point(0.5, 0.5), 1)
		{
			StartColor = Colors.Red.WithAlpha(0.5f),
			EndColor = Colors.Blue.WithAlpha(0.5f),
		};

		canvas.ConcatenateTransform(Matrix3x2.CreateScale(0));
		canvas.SetFillPaint(gradient, bounds);
		if (transparentFill)
			canvas.FillColor = Colors.Transparent;
		canvas.SaveState();
		if (reset)
			canvas.ResetTransform();
		else
			canvas.SetTransform(Matrix3x2.Identity);
		canvas.FillRectangle(bounds);

		canvas.Translate(10, 0);
		canvas.SetFillPaint(gradient, bounds);
		canvas.FillRectangle(bounds);
		int referencePixel = bitmap.GetPixel(15, 5);
		Assert.NotEqual(Transparent, referencePixel);
		Assert.Equal(transparentFill ? Transparent : referencePixel, bitmap.GetPixel(5, 5));
		Assert.True(canvas.RestoreState());
	}

	[Theory]
	[InlineData(false, false, false)]
	[InlineData(false, true, false)]
	[InlineData(true, false, false)]
	[InlineData(true, true, false)]
	[InlineData(false, false, true)]
	[InlineData(false, true, true)]
	[InlineData(true, false, true)]
	[InlineData(true, true, true)]
	public void AbsoluteTransformRescalesActiveGradientWithoutChangingSavedGradient(bool radial, bool reset, bool concatenate)
	{
		using var bitmap = Bitmap.CreateBitmap(72, 72, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var platformCanvas = new PlatformCanvas { Canvas = androidCanvas };
		var canvas = new ScalingCanvas(platformCanvas);
		using var referenceBitmap = Bitmap.CreateBitmap(72, 72, Bitmap.Config.Argb8888);
		using var referenceAndroidCanvas = new Canvas(referenceBitmap);
		using var referencePlatformCanvas = new PlatformCanvas { Canvas = referenceAndroidCanvas };
		var reference = new ScalingCanvas(referencePlatformCanvas);
		GradientPaint gradient = radial
			? new RadialGradientPaint(new Point(0, 0.5), 1)
			: new LinearGradientPaint(new Point(0, 0), new Point(1, 0));
		gradient.StartColor = Colors.Red;
		gradient.EndColor = Colors.Blue;
		var bounds = new RectF(2, 2, 6, 6);

		canvas.Scale(2, 1);
		platformCanvas.CaptureBaseTransform();
		canvas.CaptureBaseTransform();
		Zoom(canvas, concatenate);
		canvas.SetFillPaint(gradient, bounds);
		canvas.SaveState();
		if (reset)
			canvas.ResetTransform();
		else
			canvas.SetTransform(Matrix3x2.Identity);
		canvas.FillRectangle(bounds);

		reference.Scale(2, 1);
		reference.SetFillPaint(gradient, bounds);
		reference.FillRectangle(bounds);
		Assert.Equal(referenceBitmap.GetPixel(13, 5), bitmap.GetPixel(13, 5));

		Assert.True(canvas.RestoreState());
		canvas.FillRectangle(bounds);

		Zoom(reference, concatenate);
		reference.SetFillPaint(gradient, bounds);
		reference.FillRectangle(bounds);
		int x = concatenate ? 52 : 26;
		int y = concatenate ? 45 : 15;
		int expected = referenceBitmap.GetPixel(x, y);
		Assert.NotEqual(Transparent, expected);
		Assert.Equal(expected, bitmap.GetPixel(x, y));

		static void Zoom(ScalingCanvas canvas, bool concatenate)
		{
			if (concatenate)
				canvas.ConcatenateTransform(Matrix3x2.CreateScale(2, 3));
			else
				canvas.Scale(2, 3);
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	[InlineData(false, true)]
	public void AbsoluteTransformRescalesBitmapFill(bool pattern, bool reset)
	{
		using var bitmap = Bitmap.CreateBitmap(32, 12, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var platformCanvas = new PlatformCanvas { Canvas = androidCanvas, DisplayScale = 1 };
		var canvas = new ScalingCanvas(platformCanvas);
		var tile = Bitmap.CreateBitmap(4, 4, Bitmap.Config.Argb8888);
		using var image = new PlatformImage(tile);
		using (var tileCanvas = new Canvas(tile))
		using (var tilePaint = new global::Android.Graphics.Paint())
		{
			tileCanvas.DrawColor(new global::Android.Graphics.Color(Red));
			tilePaint.Color = new global::Android.Graphics.Color(Blue);
			tileCanvas.DrawRect(2, 0, 4, 4, tilePaint);
		}

		Paint paint = pattern
			? new PatternPaint { Pattern = new TwoColorPattern() }
			: new ImagePaint { Image = image };
		canvas.Scale(2, 1);
		platformCanvas.CaptureBaseTransform();
		canvas.CaptureBaseTransform();
		canvas.Scale(2, 3);
		var bounds = new RectF(0, 0, 8, 2);
		canvas.SetFillPaint(paint, bounds);
		canvas.SaveState();
		image.Dispose();

		if (reset)
			canvas.ResetTransform();
		else
			canvas.SetTransform(Matrix3x2.Identity);
		canvas.FillRectangle(bounds);
		Assert.Equal(Blue, bitmap.GetPixel(5, 0));

		Assert.True(canvas.RestoreState());
		canvas.FillRectangle(0, 2, 8, 2);
		Assert.Equal(Red, bitmap.GetPixel(5, 7));
		Assert.Equal(Blue, bitmap.GetPixel(12, 7));
	}

	sealed class TwoColorPattern : IPattern
	{
		public float Width => 4;
		public float Height => 4;
		public float StepX => Width;
		public float StepY => Height;

		public void Draw(ICanvas canvas)
		{
			canvas.FillColor = Colors.Red;
			canvas.FillRectangle(0, 0, 4, 4);
			canvas.FillColor = Colors.Blue;
			canvas.FillRectangle(2, 0, 2, 4);
		}
	}

	[Fact]
	public void DeferredSetAndResetTransformApplyLinearReplacementAndTargetTranslation()
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(29))
			return;

		using var bitmap = Bitmap.CreateBitmap(24, 16, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		androidCanvas.Translate(7, 3);
		using var canvas = new PlatformCanvas();
		canvas.BeginDraw(androidCanvas, 16, 12);

		canvas.Translate(2, 0);
		canvas.SetTransform(new Matrix3x2(2, 0, 0, 2, 4, 2));
		canvas.FillColor = Colors.Red;
		canvas.FillRectangle(1, 1, 2, 2);
		canvas.ResetTransform();
		canvas.FillColor = Colors.Blue;
		canvas.FillRectangle(1, 1, 2, 2);

		Assert.Equal(Transparent, bitmap.GetPixel(15, 8));
		Assert.Equal(Transparent, bitmap.GetPixel(8, 4));
		canvas.Canvas = null;

		Assert.Equal(Red, bitmap.GetPixel(15, 8));
		Assert.Equal(Red, bitmap.GetPixel(15, 7));
		Assert.Equal(Blue, bitmap.GetPixel(8, 4));
		Assert.Equal(Transparent, bitmap.GetPixel(12, 6));
		Assert.Equal(Transparent, bitmap.GetPixel(20, 10));
	}

	[Fact]
	public void ReattachingCanvasClearsCapturedBaseTransform()
	{
		using var firstBitmap = Bitmap.CreateBitmap(24, 16, Bitmap.Config.Argb8888);
		using var first = new Canvas(firstBitmap);
		using var secondBitmap = Bitmap.CreateBitmap(24, 16, Bitmap.Config.Argb8888);
		using var second = new Canvas(secondBitmap);
		using var canvas = new PlatformCanvas { Canvas = first };

		canvas.Translate(8, 0);
		canvas.CaptureBaseTransform();
		canvas.ResetTransform();
		canvas.FillColor = Colors.Red;
		canvas.FillRectangle(0, 0, 4, 4);
		Assert.Equal(Red, firstBitmap.GetPixel(9, 1));

		second.Translate(3, 2);
		canvas.Canvas = second;
		canvas.ResetTransform();
		canvas.FillColor = Colors.Blue;
		canvas.FillRectangle(0, 0, 4, 4);
		Assert.Equal(Blue, secondBitmap.GetPixel(4, 3));
		Assert.Equal(Transparent, secondBitmap.GetPixel(12, 3));
	}

	[Fact]
	public void ReusedStatesStartFromTheirPrototype()
	{
		using var bitmap = Bitmap.CreateBitmap(6, 2, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var canvas = new PlatformCanvas { Canvas = androidCanvas };

		// A copy of the blue state reuses the state that RestoreState released.
		canvas.FillColor = Colors.Blue;
		canvas.SaveState();
		ChangeFill(canvas);
		canvas.RestoreState();
		canvas.SaveState();
		canvas.FillRectangle(0, 0, 1, 1);
		canvas.RestoreState();

		// A new default state reuses the state that ResetState released.
		ChangeFill(canvas);
		canvas.ResetState();
		canvas.FillRectangle(3, 0, 1, 1);

		Assert.Equal(Blue, bitmap.GetPixel(0, 0));
		Assert.Equal(Transparent, bitmap.GetPixel(1, 1));
		Assert.Equal(White, bitmap.GetPixel(3, 0));
		Assert.Equal(Transparent, bitmap.GetPixel(4, 1));

		static void ChangeFill(PlatformCanvas canvas)
		{
			canvas.FillColor = Colors.Red;
			canvas.Alpha = 0.5f;
			canvas.SetFillPaint(new LinearGradientPaint { StartColor = Colors.Red, EndColor = Colors.Green }, new RectF(0, 0, 6, 2));
			canvas.SetShadow(new SizeF(1, 1), 1, Colors.Black);
		}
	}

	[Fact]
	public void ChangedPathIsFilledWithItsChanges()
	{
		using var bitmap = Bitmap.CreateBitmap(2, 1, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var canvas = new PlatformCanvas { Canvas = androidCanvas };
		var path = new PathF();
		path.AppendRectangle(0, 0, 1, 1);

		canvas.FillColor = Colors.Red;
		canvas.FillPath(path, WindingMode.NonZero);
		path.Move(1, 0);
		canvas.FillColor = Colors.Blue;
		canvas.FillPath(path, WindingMode.NonZero);

		Assert.Equal(Red, bitmap.GetPixel(0, 0));
		Assert.Equal(Blue, bitmap.GetPixel(1, 0));
	}

	[Fact]
	public void PathIsFilledWithTheWindingModeOfEachFill()
	{
		using var bitmap = Bitmap.CreateBitmap(9, 3, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var canvas = new PlatformCanvas { Canvas = androidCanvas };
		// Two squares in the same direction: the even-odd rule leaves the inner one empty.
		var path = new PathF();
		path.AppendRectangle(0, 0, 3, 3);
		path.AppendRectangle(1, 1, 1, 1);
		canvas.FillColor = Colors.Red;

		canvas.FillPath(path, WindingMode.EvenOdd);
		canvas.Translate(3, 0);
		canvas.FillPath(path, WindingMode.NonZero);
		canvas.Translate(3, 0);
		canvas.FillPath(path, WindingMode.EvenOdd);

		Assert.Equal(Red, bitmap.GetPixel(0, 0));
		Assert.Equal(Transparent, bitmap.GetPixel(1, 1));
		Assert.Equal(Red, bitmap.GetPixel(4, 1));
		Assert.Equal(Red, bitmap.GetPixel(6, 0));
		Assert.Equal(Transparent, bitmap.GetPixel(7, 1));
	}

	[Fact]
	public void ScalingCanvasClipsToAndFillsScaledPaths()
	{
		using var bitmap = Bitmap.CreateBitmap(4, 2, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var platformCanvas = new PlatformCanvas { Canvas = androidCanvas };
		var canvas = new ScalingCanvas(platformCanvas);
		var path = new PathF();
		path.AppendRectangle(1, 0, 1, 1);

		canvas.SaveState();
		canvas.Scale(2, 2);
		canvas.ClipPath(path);
		canvas.FillColor = Colors.Red;
		canvas.FillRectangle(0, 0, 2, 1);
		canvas.RestoreState();

		canvas.FillColor = Colors.Blue;
		canvas.FillPath(path);

		Assert.Equal(Transparent, bitmap.GetPixel(0, 0));
		Assert.Equal(Blue, bitmap.GetPixel(1, 0));
		Assert.Equal(Transparent, bitmap.GetPixel(1, 1));
		Assert.Equal(Red, bitmap.GetPixel(2, 0));
		Assert.Equal(Red, bitmap.GetPixel(3, 1));
	}

	[Fact]
	public void ScalingCanvasPassesScaledPathsToSubclasses()
	{
		using var platformCanvas = new PathRecordingCanvas();
		var canvas = new ScalingCanvas(platformCanvas);
		canvas.Scale(2, 2);
		var path = new PathF();
		path.AppendRectangle(1, 0, 1, 1);

		canvas.FillPath(path);

		Assert.Equal(new PointF(2, 0), platformCanvas.FilledPath[0]);
		Assert.Equal(new PointF(4, 2), platformCanvas.FilledPath[2]);
	}

	[Fact]
	public void StatesCreateOnlyThePaintsTheyUse()
	{
		using var bitmap = Bitmap.CreateBitmap(2, 1, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var canvas = new StateExposingCanvas { Canvas = androidCanvas };

		canvas.FontSize = 20;
		canvas.StrokeSize = 3;
		canvas.FillColor = Colors.Red;
		Assert.Equal((false, false, false), canvas.State.HasPaints);

		canvas.FillRectangle(0, 0, 1, 1);
		Assert.Equal((true, false, false), canvas.State.HasPaints);

		// A saved state copies only the paints that its prototype created.
		canvas.SaveState();
		Assert.Equal((true, false, false), canvas.State.HasPaints);
		canvas.FillColor = Colors.Blue;
		canvas.FillRectangle(1, 0, 1, 1);
		canvas.RestoreState();

		Assert.Equal(Red, bitmap.GetPixel(0, 0));
		Assert.Equal(Blue, bitmap.GetPixel(1, 0));
	}

	[Fact]
	public void PaintsCreatedLaterHaveTheValuesSetBefore()
	{
		using var bitmap = Bitmap.CreateBitmap(1, 1, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var canvas = new StateExposingCanvas { Canvas = androidCanvas };
		canvas.Scale(2, 2);
		canvas.StrokeSize = 3;
		canvas.FontSize = 10;
		canvas.FontColor = Colors.Blue;
		canvas.Font = Font.DefaultBold;
		canvas.SetShadow(new SizeF(1, 1), 2, Colors.Black);
		canvas.SetBlur(4);

		// The values are copied to a saved state, which creates the paints.
		canvas.SaveState();
		var saved = canvas.State;
		AssertPaints(saved);
		canvas.RestoreState();

		AssertPaints(canvas.State);

		static void AssertPaints(PlatformCanvasState state)
		{
			var stroke = state.StrokePaintWithAlpha;
			Assert.Equal(6, stroke.StrokeWidth);
			Assert.NotNull(stroke.MaskFilter);
			if (OperatingSystem.IsAndroidVersionAtLeast(29))
				Assert.True(stroke.ShadowLayerRadius > 0);

			var font = state.FontPaint;
			Assert.Equal(20, font.TextSize);
			Assert.Equal(Blue, font.Color.ToArgb());
			Assert.True(font.Typeface.IsBold);
			Assert.NotNull(font.MaskFilter);
			if (OperatingSystem.IsAndroidVersionAtLeast(29))
				Assert.True(font.ShadowLayerRadius > 0);
		}
	}

	[Fact]
	public void ReusedStatesDoNotKeepTheirPaintsValues()
	{
		using var service = new PlatformCanvasStateService();
		var state = service.CreateNew(null);
		state.PlatformStrokeSize = 5;
		state.FontSize = 30;
		state.FontColor = Colors.Red;
		state.Font = Font.DefaultBold;
		state.SetBlur(2);
		_ = state.StrokePaintWithAlpha;
		_ = state.FontPaint;
		service.ReleaseState(state);

		var reused = service.CreateNew(null);
		Assert.Same(state, reused);
		Assert.Equal((false, false, false), reused.HasPaints);
		Assert.Equal(1, reused.StrokePaintWithAlpha.StrokeWidth);
		Assert.Null(reused.StrokePaintWithAlpha.MaskFilter);
		Assert.Equal(DefaultTextSize, reused.FontPaint.TextSize);
		Assert.Equal(Black, reused.FontPaint.Color.ToArgb());
		Assert.False(reused.FontPaint.Typeface?.IsBold ?? false);
	}

	[Fact]
	public void ImagesAreDrawnWithTheStateAlpha()
	{
		using var image = Bitmap.CreateBitmap(1, 1, Bitmap.Config.Argb8888);
		image.EraseColor(Red);
		var platformImage = new PlatformImage(image);
		using var bitmap = Bitmap.CreateBitmap(2, 1, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var canvas = new PlatformCanvas { Canvas = androidCanvas };

		canvas.DrawImage(platformImage, 0, 0, 1, 1);
		canvas.Alpha = 0.5f;
		canvas.DrawImage(platformImage, 1, 0, 1, 1);
		canvas.Alpha = 1;
		canvas.DrawImage(platformImage, 0, 0, 1, 1);

		Assert.Equal(Red, bitmap.GetPixel(0, 0));
		var alpha = (bitmap.GetPixel(1, 0) >> 24) & 0xFF;
		Assert.InRange(alpha, 120, 135);
	}

	[Fact]
	public void MeasuringStringsDoesNotKeepTheFont()
	{
		var service = new PlatformStringSizeService();

		var regular = service.GetStringSize("Measure me", null, 20);
		var bold = service.GetStringSize("Measure me", Font.DefaultBold, 40);
		var regularAgain = service.GetStringSize("Measure me", null, 20);

		Assert.True(bold.Width > regular.Width);
		Assert.Equal(regular, regularAgain);
	}

	[Fact]
	public void FontPaintsUseTheCurrentLocale()
	{
		var originalLocale = Java.Util.Locale.Default;
		try
		{
			// Creates the shared default paints and a pooled font paint with the original locale.
			using (var warmUp = new StateExposingCanvas())
			{
				_ = warmUp.State.FontPaint;
				warmUp.ResetState();
			}

			Java.Util.Locale.Default = Java.Util.Locale.Japan;
			using var canvas = new StateExposingCanvas();
			Assert.Equal("ja_JP", canvas.State.FontPaint.TextLocale.ToString());

			var service = new PlatformCanvasStateService();
			var state = service.CreateNew(null);
			_ = state.FontPaint;
			service.ReleaseState(state);
			Java.Util.Locale.Default = Java.Util.Locale.Korea;
			var reused = service.CreateNew(null);
			Assert.Same(state, reused);
			Assert.Equal("ko_KR", reused.FontPaint.TextLocale.ToString());
		}
		finally
		{
			Java.Util.Locale.Default = originalLocale;
		}
	}

	[Fact]
	public void ClearedPaintsAreCreatedAgainWithTheDefaults()
	{
		using var canvas = new StateExposingCanvas();
		canvas.StrokeSize = 8;
		canvas.FontSize = 30;
		canvas.SetBlur(2);

		canvas.State.StrokePaint = null;
		canvas.State.FontPaint = null;

		Assert.Equal(1, canvas.State.StrokePaintWithAlpha.StrokeWidth);
		Assert.Null(canvas.State.StrokePaintWithAlpha.MaskFilter);
		Assert.Equal(DefaultTextSize, canvas.State.FontPaint.TextSize);
		Assert.Null(canvas.State.FontPaint.MaskFilter);
	}

	[Fact]
	public void RoundedShapesAndArcsAreDrawnInTheirBounds()
	{
		using var bitmap = Bitmap.CreateBitmap(40, 10, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var canvas = new PlatformCanvas { Canvas = androidCanvas };
		canvas.FillColor = Colors.Red;
		canvas.StrokeColor = Colors.Blue;
		canvas.StrokeSize = 2;

		canvas.FillEllipse(0, 0, 10, 10);
		canvas.FillRoundedRectangle(10, 0, 10, 10, 2);
		canvas.FillArc(20, 0, 10, 10, 0, 360, false);
		canvas.DrawEllipse(31, 1, 8, 8);

		Assert.Equal(Red, bitmap.GetPixel(5, 5));
		Assert.Equal(Transparent, bitmap.GetPixel(0, 0));
		Assert.Equal(Red, bitmap.GetPixel(15, 5));
		Assert.Equal(Red, bitmap.GetPixel(25, 5));
		Assert.Equal(Transparent, bitmap.GetPixel(20, 0));
		Assert.Equal(Blue, bitmap.GetPixel(31, 5));
		Assert.Equal(Transparent, bitmap.GetPixel(35, 5));
	}

	[Theory]
	[InlineData(false, false, false)]
	[InlineData(false, true, false)]
	[InlineData(true, false, false)]
	[InlineData(true, true, false)]
	[InlineData(false, true, true)]
	[InlineData(true, false, true)]
	public void ResetTransformKeepsStartingFontSize(bool materializePaint, bool zoom, bool scaleBeforeCapture)
	{
		using var bitmap = Bitmap.CreateBitmap(8, 8, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var canvas = new StateExposingCanvas { Canvas = androidCanvas };

		if (scaleBeforeCapture)
		{
			canvas.Scale(2, 2);
			canvas.CaptureBaseTransform();
		}

		// Relative scaling already applies MAUI's implicit 10-unit size on a scaled base.
		float startingTextSize = scaleBeforeCapture ? 20 : DefaultTextSize;
		if (materializePaint)
			Assert.Equal(startingTextSize, canvas.State.FontPaint.TextSize);
		if (zoom)
			canvas.Scale(2, 2);

		canvas.ResetTransform();

		Assert.Equal(materializePaint, canvas.State.HasPaints.Font);
		Assert.Equal(startingTextSize, canvas.State.FontPaint.TextSize);
	}

	class StateExposingCanvas : PlatformCanvas
	{
		public PlatformCanvasState State => CurrentState;
	}

	class PathRecordingCanvas : PlatformCanvas
	{
		public PathF FilledPath { get; private set; }

		public override void FillPath(PathF path, WindingMode windingMode) => FilledPath = path;
	}
}
#endif
