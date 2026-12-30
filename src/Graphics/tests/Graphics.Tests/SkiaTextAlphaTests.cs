using Xunit;
using Microsoft.Maui.Graphics.Skia;
using SkiaSharp;

namespace Microsoft.Maui.Graphics.Tests
{
	public class SkiaTextAlphaTests
	{
		[Fact]
		public void TransparentCanvasDoesNotDrawText()
		{
			using var bitmap = new SKBitmap(80, 40);
			using var native = new SKCanvas(bitmap);
			using var canvas = new SkiaCanvas { Canvas = native, FontColor = Colors.Red, FontSize = 22, Alpha = 0 };
			canvas.DrawString("Text", 0, 25, HorizontalAlignment.Left);
			Assert.All(bitmap.Pixels, pixel => Assert.Equal(0, pixel.Alpha));
		}
	}
}
