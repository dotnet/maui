using Xunit;

namespace Microsoft.Maui.Graphics.Tests
{
	public class PathWidthRegressionTests
	{
		[Fact]
		public void ChangingWidthRescalesExistingDashPattern()
		{
			using var bitmap = new SkiaSharp.SKBitmap(100, 30);
			using var native = new SkiaSharp.SKCanvas(bitmap);
			using var canvas = new Skia.SkiaCanvas { Canvas = native };
			canvas.StrokeColor = Colors.Black;
			canvas.StrokeDashPattern = new float[] { 4, 4 };
			canvas.StrokeSize = 1;
			canvas.DrawLine(0, 5, 100, 5);
			canvas.StrokeSize = 4;
			canvas.DrawLine(0, 20, 100, 20);

			Assert.Equal(0, bitmap.GetPixel(6, 5).Alpha);
			Assert.Equal(255, bitmap.GetPixel(6, 20).Alpha);
			Assert.Equal(0, bitmap.GetPixel(20, 20).Alpha);
		}
	}
}
