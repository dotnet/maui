using Xunit;
using Microsoft.Maui.Graphics.Skia;
using SkiaSharp;

namespace Microsoft.Maui.Graphics.Tests
{
	public class SkiaTextAlphaTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TransparentCanvasDoesNotDrawText(bool useBounds)
		{
			using var font = typeof(SkiaTextAlphaTests).Assembly.GetManifestResourceStream("OpenSans-Regular.ttf");
			Assert.NotNull(font);
			using var typeface = SKTypeface.FromStream(font);
			Assert.NotNull(typeface);
			using var bitmap = new SKBitmap(80, 40);
			using var native = new SKCanvas(bitmap);
			using var canvas = new TestSkiaCanvas { Canvas = native, FontColor = Colors.Red, FontSize = 22, Alpha = 1 };
			canvas.SetTypeface(typeface);

			native.Clear(SKColors.Transparent);
			DrawText();
			Assert.Contains(bitmap.Pixels, pixel => pixel.Alpha > 0);

			native.Clear(SKColors.Transparent);
			canvas.Alpha = 0;
			DrawText();
			Assert.DoesNotContain(bitmap.Pixels, pixel => pixel.Alpha > 0);

			void DrawText()
			{
				if (useBounds)
					canvas.DrawString("Text", 0, 0, bitmap.Width, bitmap.Height, HorizontalAlignment.Left, VerticalAlignment.Top);
				else
					canvas.DrawString("Text", 0, 25, HorizontalAlignment.Left);
			}
		}

		private sealed class TestSkiaCanvas : SkiaCanvas
		{
			public void SetTypeface(SKTypeface typeface) => CurrentState.FontFont.Typeface = typeface;
		}
	}
}
