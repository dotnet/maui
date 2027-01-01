using Xunit;
using Microsoft.Maui.Graphics.Skia;
using SkiaSharp;

namespace Microsoft.Maui.Graphics.Tests
{
	public class PictureDashSnapshotTests
	{
		[Fact]
		public void RecordedDashesAreIndependentOfArrayEdits()
		{
			using var recording = new PictureCanvas(0, 0, 40, 20);
			var pattern = new float[] { 4, 4 };
			recording.StrokeDashPattern = pattern;
			recording.StrokeDashOffset = 0;
			recording.StrokeColor = Colors.Black;
			recording.StrokeSize = 2;
			recording.DrawLine(0, 10, 40, 10);
			pattern[0] = 12;
			using var bitmap = new SKBitmap(40, 20);
			using var native = new SKCanvas(bitmap);
			using var canvas = new SkiaCanvas { Canvas = native };
			recording.Picture.Draw(canvas);
			Assert.Equal(255, bitmap.GetPixel(4, 10).Alpha);
			Assert.Equal(0, bitmap.GetPixel(12, 10).Alpha);
		}
	}
}
