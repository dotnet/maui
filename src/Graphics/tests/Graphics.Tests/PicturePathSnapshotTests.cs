using Xunit;
using Microsoft.Maui.Graphics.Skia;
using SkiaSharp;

namespace Microsoft.Maui.Graphics.Tests
{
	public class PicturePathSnapshotTests
	{
		[Fact]
		public void RecordedPathIsIndependentOfLaterEdits()
		{
			using var recording = new PictureCanvas(0, 0, 30, 30);
			var path = new PathF();
			path.AppendRectangle(0, 0, 10, 10);
			recording.FillColor = Colors.Red;
			recording.FillPath(path, WindingMode.NonZero);
			path.Move(15, 15);

			using var bitmap = new SKBitmap(30, 30);
			using var native = new SKCanvas(bitmap);
			using var canvas = new SkiaCanvas { Canvas = native };
			recording.Picture.Draw(canvas);
			Assert.Equal(SKColors.Red, bitmap.GetPixel(5, 5));
			Assert.Equal(0, bitmap.GetPixel(20, 20).Alpha);
		}
	}
}
