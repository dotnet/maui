using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

[Category(TestCategory.Graphics)]
public class SingleStopGradientTests : TestBase
{
	[Fact]
	public void SingleStopRadialBackgroundWithZeroRadiusFillsBorderDrawable()
	{
		var paint = new RadialGradientPaint(new[] { new PaintGradientStop(0.4f, Colors.Red) }, new Point(0.5, 0.5), 0);
		using var drawable = new BorderDrawable(null);
		drawable.SetBackground(paint);
		drawable.SetBounds(0, 0, 20, 20);

		using var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(20, 20, global::Android.Graphics.Bitmap.Config.Argb8888!);
		using var canvas = new global::Android.Graphics.Canvas(bitmap);
		drawable.Draw(canvas);

		Assert.Equal(unchecked((int)0xffff0000), bitmap.GetPixel(5, 5));
		Assert.Equal(bitmap.GetPixel(5, 5), bitmap.GetPixel(15, 15));
	}

	[Theory]
	[InlineData(null)]
	[InlineData(0.5)]
	[InlineData(0.0)]
	public void SingleStopProducesUniformShader(double? radialRadius)
	{
		var stops = new[] { new PaintGradientStop(0.4f, Colors.Red) };
		GradientPaint paint = radialRadius is double radius
			? new RadialGradientPaint(stops, new Point(0.5, 0.5), radius)
			: new LinearGradientPaint(stops, new Point(0, 0), new Point(1, 0));
		using var native = new global::Android.Graphics.Paint();
		paint.ApplyTo(native, 20, 20);

		using var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(20, 20, global::Android.Graphics.Bitmap.Config.Argb8888!);
		using var canvas = new global::Android.Graphics.Canvas(bitmap);
		canvas.DrawRect(0, 0, 20, 20, native);
		Assert.Equal(unchecked((int)0xffff0000), bitmap.GetPixel(0, 0));
		Assert.Equal(bitmap.GetPixel(0, 0), bitmap.GetPixel(10, 10));
		Assert.Equal(bitmap.GetPixel(0, 0), bitmap.GetPixel(19, 19));
	}

	[Fact]
	public void SingleStopGradientDrawableRendersColor()
	{
		var paint = new LinearGradientPaint(new[] { new PaintGradientStop(0.25f, Colors.Blue) }, new Point(0, 0), new Point(1, 0));
		using var drawable = new global::Android.Graphics.Drawables.GradientDrawable();
		paint.ApplyTo(drawable, 20, 20);
		drawable.SetBounds(0, 0, 20, 20);
		using var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(20, 20, global::Android.Graphics.Bitmap.Config.Argb8888!);
		using var canvas = new global::Android.Graphics.Canvas(bitmap);
		drawable.Draw(canvas);
		Assert.Equal(unchecked((int)0xff0000ff), bitmap.GetPixel(10, 10));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void SingleStopFillsCanvas(bool radial)
	{
		var stops = new[] { new PaintGradientStop(0.25f, Colors.Blue) };
		GradientPaint paint = radial ? new RadialGradientPaint(stops) : new LinearGradientPaint(stops);
		using var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(20, 20, global::Android.Graphics.Bitmap.Config.Argb8888!);
		using var native = new global::Android.Graphics.Canvas(bitmap);
		using var canvas = new PlatformCanvas { Canvas = native };
		canvas.SetFillPaint(paint, new RectF(0, 0, 20, 20));
		canvas.FillRectangle(0, 0, 20, 20);
		Assert.Equal(unchecked((int)0xff0000ff), bitmap.GetPixel(10, 10));
	}
}
