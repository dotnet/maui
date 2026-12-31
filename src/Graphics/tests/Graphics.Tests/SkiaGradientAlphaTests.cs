using Xunit;
using Microsoft.Maui.Graphics.Skia;
using SkiaSharp;

namespace Microsoft.Maui.Graphics.Tests
{
	public class SkiaGradientAlphaTests
	{
		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void GradientUsesCanvasAlphaOnce(bool radial)
		{
			using var bitmap = new SKBitmap(20, 20);
			using var native = new SKCanvas(bitmap);
			using var canvas = new SkiaCanvas { Canvas = native, Alpha = 0.5f };
			var stops = new[] { new PaintGradientStop(0, Colors.Red), new PaintGradientStop(1, Colors.Blue) };
			GradientPaint paint = radial ? new RadialGradientPaint(stops) : new LinearGradientPaint(stops);
			canvas.SetFillPaint(paint, new RectF(0, 0, 20, 20));
			canvas.FillRectangle(0, 0, 20, 20);
			Assert.InRange(bitmap.GetPixel(5, 5).Alpha, 126, 129);
		}
	}
}
