using Xunit;
using Microsoft.Maui.Graphics.Skia;
using SkiaSharp;

namespace Microsoft.Maui.Graphics.Tests
{
	public class PictureStateResetTests
	{
		[Fact]
		public void ResetRestoresDrawingStateDuringReplay()
		{
			using var recording = new PictureCanvas(0, 0, 40, 20);
			recording.SaveState();
			recording.Translate(20, 0);
			recording.ResetState();
			recording.FillColor = Colors.Red;
			recording.FillRectangle(0, 0, 10, 10);
			using var bitmap = new SKBitmap(40, 20);
			using var native = new SKCanvas(bitmap);
			using var canvas = new SkiaCanvas { Canvas = native };
			recording.Picture.Draw(canvas);
			Assert.Equal(SKColors.Red, bitmap.GetPixel(5, 5));
			Assert.Equal(0, bitmap.GetPixel(25, 5).Alpha);
		}
	}
}
