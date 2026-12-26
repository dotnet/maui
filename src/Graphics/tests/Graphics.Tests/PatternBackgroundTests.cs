using Microsoft.Maui.Graphics.Skia;
using SkiaSharp;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class PatternBackgroundTests
{
	[Theory]
	[InlineData(0)]
	[InlineData(128)]
	[InlineData(255)]
	public void PatternRendersBackgroundBehindTheMotif(int alpha)
	{
		var picture = new StandardPicture(0, 0, 10, 10, new DrawingCommand[] { c => c.FillRectangle(0, 0, 4, 4) });
		var paint = new PatternPaint
		{
			Pattern = new PicturePattern(picture),
			ForegroundColor = Colors.Red,
			BackgroundColor = Color.FromRgba(0, 0, 255, alpha)
		};
		using var bitmap = paint.GetPatternBitmap();
		Assert.Equal(SKColors.Red, bitmap.GetPixel(2, 2));
		var background = bitmap.GetPixel(8, 8);
		Assert.Equal(alpha, background.Alpha);
		if (alpha > 0)
			Assert.Equal(255, background.Blue);
	}
}
