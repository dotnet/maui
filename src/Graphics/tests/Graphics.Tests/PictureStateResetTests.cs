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

		[Fact]
		public void ReplayResetsToEntryStateWithoutPoppingCallerSave()
		{
			using var recording = new PictureCanvas(0, 0, 60, 20);
			recording.ResetState();
			recording.Translate(30, 0);
			recording.ClipRectangle(0, 0, 1, 1);
			recording.SaveState();
			recording.SaveState();
			recording.ResetState();
			recording.RestoreState();
			recording.FillColor = Colors.Red;
			recording.FillRectangle(0, 0, 20, 10);
			recording.SaveState();
			recording.Translate(30, 0);
			var picture = recording.Picture;

			using var bitmap = new SKBitmap(60, 20);
			using var native = new SKCanvas(bitmap);
			native.Clear(SKColors.Transparent);
			using var canvas = new SkiaCanvas { Canvas = native };
			canvas.SaveState();
			canvas.Translate(10, 0);
			canvas.ClipRectangle(0, 0, 10, 20);

			picture.Draw(canvas);

			canvas.FillColor = Colors.Blue;
			canvas.FillRectangle(0, 10, 20, 10);
			Assert.True(canvas.RestoreState());
			Assert.Equal(SKColors.Red, bitmap.GetPixel(15, 5));
			Assert.Equal(SKColors.Blue, bitmap.GetPixel(15, 15));
			Assert.Equal(0, bitmap.GetPixel(5, 5).Alpha);
			Assert.Equal(0, bitmap.GetPixel(25, 5).Alpha);
			Assert.Equal(0, bitmap.GetPixel(25, 15).Alpha);
			Assert.Equal(1, native.SaveCount);
		}
	}
}
