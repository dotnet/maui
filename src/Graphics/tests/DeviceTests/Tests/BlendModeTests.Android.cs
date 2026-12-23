#if ANDROID
using System;
using System.Threading.Tasks;
using Android.Graphics;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Graphics.Platform;
using Xunit;
using AColor = Android.Graphics.Color;
using APaint = Android.Graphics.Paint;

namespace Microsoft.Maui.Graphics.DeviceTests;

public class BlendModeTests
{
	[Theory]
	[InlineData(BlendMode.Multiply)]
	[InlineData(BlendMode.PlusDarker)]
	public void BitmapExportBlendsOnlyOnApi29OrLater(BlendMode mode)
	{
		using var context = new PlatformBitmapExportContext(12, 12);
		var canvas = context.Canvas;
		canvas.FillColor = Colors.Red;
		canvas.FillRectangle(0, 0, 12, 12);
		canvas.BlendMode = mode;
		canvas.FillColor = Colors.Blue;
		canvas.FillRectangle(4, 4, 4, 4);

		var expected = OperatingSystem.IsAndroidVersionAtLeast(29) ? AColor.Black : AColor.Blue;
		Assert.Equal(expected, new AColor(context.Bitmap.GetPixel(5, 5)));
		Assert.Equal(AColor.Red, new AColor(context.Bitmap.GetPixel(1, 1)));
	}

	[Fact]
	public Task ViewReplaysEarlierDrawsAndClipsSoftwareBlend() => MainThread.InvokeOnMainThreadAsync(() =>
	{
		using var bitmap = Bitmap.CreateBitmap(12, 12, Bitmap.Config.Argb8888);
		using var nativeCanvas = new Canvas(bitmap);
		using var view = new PlatformGraphicsView(global::Android.App.Application.Context, new ClippedBlendDrawable());
		view.Layout(0, 0, 12, 12);
		view.Draw(nativeCanvas);

		var expected = OperatingSystem.IsAndroidVersionAtLeast(29) ? AColor.Black : AColor.Blue;
		Assert.Equal(expected, new AColor(bitmap.GetPixel(9, 2)));
		Assert.Equal(AColor.Red, new AColor(bitmap.GetPixel(2, 2)));

		using var resizedBitmap = Bitmap.CreateBitmap(24, 12, Bitmap.Config.Argb8888);
		using var resizedCanvas = new Canvas(resizedBitmap);
		view.Layout(0, 0, 24, 12);
		view.Draw(resizedCanvas);

		Assert.Equal(AColor.Red, new AColor(resizedBitmap.GetPixel(9, 2)));
		Assert.Equal(expected, new AColor(resizedBitmap.GetPixel(21, 2)));
		Assert.Equal(expected, new AColor(bitmap.GetPixel(9, 2)));
	});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void NativePaintIsPreservedUntilBlendModeIsSet(bool stroke)
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(29))
			return;

		using var bitmap = Bitmap.CreateBitmap(12, 12, Bitmap.Config.Argb8888);
		using var nativeCanvas = new Canvas(bitmap);
		using var canvas = new CustomPaintCanvas { Canvas = nativeCanvas };
		using var erase = new PorterDuffXfermode(PorterDuff.Mode.DstOut);
		var paint = new APaint();
		paint.SetXfermode(erase);
		// Fill style makes the stroke paint path produce the same coverage as the fill path.
		canvas.SetNativePaint(paint, stroke);
		nativeCanvas.DrawColor(AColor.Red);
		canvas.FillColor = Colors.Blue;
		canvas.StrokeColor = Colors.Blue;

		Draw(0);
		canvas.SaveState();
		canvas.BlendMode = BlendMode.Normal;
		Draw(4);
		canvas.RestoreState();
		Draw(8);

		Assert.Equal(0, new AColor(bitmap.GetPixel(1, 1)).A);
		Assert.Equal(AColor.Blue, new AColor(bitmap.GetPixel(5, 1)));
		Assert.Equal(0, new AColor(bitmap.GetPixel(9, 1)).A);

		void Draw(float x)
		{
			if (stroke)
				canvas.DrawRectangle(x, 0, 4, 4);
			else
				canvas.FillRectangle(x, 0, 4, 4);
		}
	}

	[Fact]
	public void UnsetBlendModePreservesNativeFontPaint()
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(29))
			return;

		using var erase = new PorterDuffXfermode(PorterDuff.Mode.DstOut);
		using var state = new PlatformCanvasState();
		state.FontPaint.SetXfermode(erase);
		Assert.IsType<PorterDuffXfermode>(state.FontPaint.Xfermode);
	}

	[Fact]
	public void ClearAppliesToFirstTextDraw()
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(29))
			return;

		var reference = DrawText(BlendMode.Normal);
		var cleared = DrawText(BlendMode.Clear);
		int glyphPixel = Array.FindIndex(reference, pixel => new AColor(pixel) == AColor.Blue);
		Assert.True(glyphPixel >= 0, "The reference text must include an opaque blue glyph pixel.");
		Assert.Equal(0, new AColor(cleared[glyphPixel]).A);
		Assert.Equal(AColor.Red, new AColor(cleared[^1]));

		static int[] DrawText(BlendMode mode)
		{
			using var context = new PlatformBitmapExportContext(40, 40);
			var canvas = context.Canvas;
			canvas.FillColor = Colors.Red;
			canvas.FillRectangle(0, 0, 40, 40);
			canvas.FontSize = 24;
			canvas.FontColor = Colors.Blue;
			canvas.BlendMode = mode;
			canvas.DrawString("H", 4, 28, HorizontalAlignment.Left);

			var pixels = new int[40 * 40];
			context.Bitmap.GetPixels(pixels, 0, 40, 0, 0, 40, 40);
			return pixels;
		}
	}

	[Theory]
	[InlineData(255, 129, 255)]
	[InlineData(102, 192, 204)]
	public void PlusDarkerUsesAdditiveAlpha(int inputAlpha, int expectedGray, int expectedAlpha)
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(29))
			return;

		using var context = new PlatformBitmapExportContext(12, 12);
		var canvas = context.Canvas;
		canvas.FillColor = Color.FromRgba(192, 192, 192, inputAlpha);
		canvas.FillRectangle(0, 0, 12, 12);
		canvas.BlendMode = BlendMode.PlusDarker;
		canvas.FillRectangle(4, 4, 4, 4);

		AssertGrayPixel(new AColor(context.Bitmap.GetPixel(5, 5)), expectedGray, expectedAlpha);
	}

	[Theory]
	[InlineData(192)]
	[InlineData(96)]
	public void PlusDarkerKeepsShadowOpacitySeparateFromCoverage(int backgroundGray)
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(29))
			return;

		const int shadowAlpha = 128;
		const int x = 9;
		const int y = 6;

		using var reference = new PlatformBitmapExportContext(12, 12);
		DrawShadow(reference.Canvas, Colors.White);
		var coverageAlpha = new AColor(reference.Bitmap.GetPixel(x, y)).A;
		Assert.InRange((int)coverageAlpha, 64, 239);

		using var context = new PlatformBitmapExportContext(12, 12);
		var canvas = context.Canvas;
		canvas.FillColor = Color.FromRgb(backgroundGray, backgroundGray, backgroundGray);
		canvas.FillRectangle(0, 0, 12, 12);
		canvas.BlendMode = BlendMode.PlusDarker;
		DrawShadow(canvas, Color.FromRgba(0, 0, 0, shadowAlpha));

		// Blend at full coverage first; the darker background clamps to black before interpolation.
		var coverage = coverageAlpha / 255f;
		var expectedGray = (int)MathF.Round(Math.Max(0, backgroundGray - shadowAlpha) * coverage + backgroundGray * (1 - coverage));
		AssertGrayPixel(new AColor(context.Bitmap.GetPixel(x, y)), expectedGray, 255, tolerance: 4);

		static void DrawShadow(ICanvas canvas, Color shadowColor)
		{
			canvas.SetShadow(new SizeF(6, 0), 1, shadowColor);
			canvas.FillColor = Colors.Black;
			canvas.FillRectangle(1, 2, 4, 8);
		}
	}

	[Fact]
	public void PlusDarkerReplaysActivePathClipsButNotRestoredClips()
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(29))
			return;

		using var context = new PlatformBitmapExportContext(12, 12);
		var canvas = context.Canvas;
		canvas.FillColor = Color.FromRgb(192, 192, 192);
		canvas.FillRectangle(0, 0, 12, 12);

		using var path = new PathF();
		path.AppendRectangle(0, 0, 8, 12);
		canvas.SaveState();
		canvas.ClipPath(path);
		using var innerPath = new PathF();
		innerPath.AppendRectangle(0, 0, 4, 12);
		canvas.SaveState();
		canvas.ClipPath(innerPath);
		canvas.RestoreState();

		canvas.BlendMode = BlendMode.PlusDarker;
		canvas.FillRectangle(0, 0, 12, 12);
		canvas.RestoreState();

		AssertGrayPixel(new AColor(context.Bitmap.GetPixel(6, 6)), 129, 255);
		AssertGrayPixel(new AColor(context.Bitmap.GetPixel(10, 6)), 192, 255);
	}

	[Fact]
	public Task ViewDrawsUnblendedDrawablesDirectlyAndRecordsAgainOnceABlendModeIsUsed() => MainThread.InvokeOnMainThreadAsync(() =>
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(29))
			return;

		var context = global::Android.App.Application.Context;
		var drawable = new LateMultiplyDrawable();
		using var view = new PlatformGraphicsView(context, drawable);
		view.Layout(0, 0, 12, 12);

		// The first draw is recorded; the second draws the same drawable type without recording.
		var recorded = Render(view);
		Assert.Equal(recorded, Render(view));
		Assert.Equal(AColor.Red, new AColor(recorded[6 * 12 + 2]));
		Assert.Equal(AColor.Green, new AColor(recorded[6 * 12 + 9]));

		// An unrecorded draw can't isolate a late blend mode from the content behind the view,
		// so it draws blue with normal blending once, and the view records from then on.
		drawable.Multiply = true;
		var unrecorded = Render(view);
		Assert.Equal(AColor.Blue, new AColor(unrecorded[6 * 12 + 9]));

		using var fresh = new PlatformGraphicsView(context, drawable);
		fresh.Layout(0, 0, 12, 12);
		var expected = Render(fresh);
		Assert.Equal(AColor.Blue, new AColor(expected[6 * 12 + 9]));
		Assert.Equal(expected, Render(view));

		drawable.Multiply = false;
		Render(view);
		drawable.Multiply = true;
		Assert.Equal(expected, Render(view));

		// A destructive mode in an unrecorded draw must not clear the content behind the view.
		drawable.Multiply = false;
		using var clearing = new PlatformGraphicsView(context, drawable);
		clearing.Layout(0, 0, 12, 12);
		Render(clearing);
		drawable.Mode = BlendMode.Clear;
		drawable.Multiply = true;
		Assert.Equal(AColor.Blue, new AColor(Render(clearing)[6 * 12 + 9]));

		static int[] Render(PlatformGraphicsView view)
		{
			using var bitmap = Bitmap.CreateBitmap(12, 12, Bitmap.Config.Argb8888);
			using var canvas = new Canvas(bitmap);
			bitmap.EraseColor(AColor.Green);
			view.Draw(canvas);

			var pixels = new int[12 * 12];
			bitmap.GetPixels(pixels, 0, 12, 0, 0, 12, 12);
			return pixels;
		}
	});

	static void AssertGrayPixel(AColor pixel, int gray, int alpha, int tolerance = 2)
	{
		Assert.InRange((int)pixel.R, gray - tolerance, gray + tolerance);
		Assert.InRange((int)pixel.G, gray - tolerance, gray + tolerance);
		Assert.InRange((int)pixel.B, gray - tolerance, gray + tolerance);
		Assert.InRange((int)pixel.A, alpha - 1, alpha + 1);
	}

	sealed class CustomPaintCanvas : PlatformCanvas
	{
		public void SetNativePaint(APaint paint, bool stroke)
		{
			if (stroke)
				CurrentState.StrokePaint = paint;
			else
				CurrentState.FillPaint = paint;
		}
	}

	sealed class LateMultiplyDrawable : IDrawable
	{
		public bool Multiply { get; set; }

		public BlendMode Mode { get; set; } = BlendMode.Multiply;

		public void Draw(ICanvas canvas, RectF bounds)
		{
			canvas.FillColor = Colors.Red;
			canvas.FillRectangle(0, 0, bounds.Width / 2, bounds.Height);
			if (!Multiply)
				return;

			// Within the view's own content, multiplying onto transparent pixels keeps the source color.
			canvas.BlendMode = Mode;
			canvas.FillColor = Colors.Blue;
			canvas.FillRectangle(bounds.Width / 2, 0, bounds.Width / 2, bounds.Height);
		}
	}

	sealed class ClippedBlendDrawable : ShapeDrawable, IDrawable
	{
		void IDrawable.Draw(ICanvas canvas, RectF bounds)
		{
			canvas.FillColor = Colors.Red;
			canvas.FillRectangle(bounds);
			canvas.ClipRectangle(bounds.Width / 2, 0, bounds.Width / 2, bounds.Height);
			canvas.BlendMode = BlendMode.PlusDarker;
			canvas.FillColor = Colors.Blue;
			canvas.FillRectangle(bounds);
		}
	}
}
#endif
