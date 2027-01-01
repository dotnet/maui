using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

[Category(TestCategory.Graphics)]
public class StrokeDashTests : TestBase
{
	[Theory]
	[InlineData(1, 1)]
	[InlineData(1, 2)]
	[InlineData(3, 1)]
	[InlineData(3, 2)]
	public void OddDashPatternRepeatsEntireSequence(int count, int width)
	{
		using var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(100, 16, global::Android.Graphics.Bitmap.Config.Argb8888!);
		using var native = new global::Android.Graphics.Canvas(bitmap);
		using var canvas = new PlatformCanvas { Canvas = native, StrokeColor = Colors.Black, StrokeSize = width };
		canvas.Antialias = false;
		canvas.StrokeLineCap = LineCap.Butt;
		canvas.StrokeDashOffset = 0;
		canvas.StrokeDashPattern = count == 1 ? new float[] { 4 } : new float[] { 4, 2, 2 };
		canvas.DrawLine(0, 8, 100, 8);

		Assert.Equal(255, bitmap.GetPixel(2 * width, 8) >>> 24);
		Assert.Equal(0, bitmap.GetPixel(5 * width, 8) >>> 24);
		Assert.Equal(count == 1 ? 0 : 255, bitmap.GetPixel(7 * width, 8) >>> 24);
		Assert.Equal(count == 1 ? 255 : 0, bitmap.GetPixel(9 * width, 8) >>> 24);
	}

	[Fact]
	public void BorderAcceptsSingleDashLength()
	{
		using var drawable = new MauiDrawable(global::Android.App.Application.Context);
		drawable.SetBorderWidth(2);
		drawable.SetBorderDash(new float[] { 4 }, 0);
		Assert.IsType<global::Android.Graphics.DashPathEffect>(drawable.BorderPathEffect);
		drawable.SetBorderDash(null, 0);
		Assert.Null(drawable.BorderPathEffect);
	}
}
