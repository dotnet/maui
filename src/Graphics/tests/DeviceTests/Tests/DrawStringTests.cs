using System;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using Xunit;

#if WINDOWS
using Microsoft.Graphics.Canvas;
using Microsoft.Maui.Graphics.Win2D;
#endif

namespace Microsoft.Maui.Graphics.DeviceTests;

public class DrawStringTests
{
	const int Width = 240;
	const int Height = 240;
	const float FontSize = 96;

	[Fact]
	public void CenterAlignmentCentersInk()
	{
		var (top, bottom) = RenderAndGetInkBounds(canvas =>
			canvas.DrawString("14", 0, 0, Width, Height, HorizontalAlignment.Center, VerticalAlignment.Center));

		var inkCenter = (top + bottom) / 2f;
		Assert.InRange(inkCenter, Height / 2f - 4, Height / 2f + 4);
	}

	[Fact]
	public void BottomAlignmentLeavesOnlyOneDescentAboveFrameBottom()
	{
		var (_, bottom) = RenderAndGetInkBounds(canvas =>
			canvas.DrawString("14", 0, 0, Width, Height, HorizontalAlignment.Center, VerticalAlignment.Bottom));

		var gap = Height - bottom;
		Assert.InRange(gap, 0, 35);
	}

#if WINDOWS
	[Fact]
	public void CenterClipBoundsStaysAtCallersRectangle()
	{
		const int frameY = 60;
		const int frameHeight = 60;

		var (top, bottom) = RenderAndGetInkBounds(canvas =>
			canvas.DrawString("14", 0, frameY, Width, frameHeight, HorizontalAlignment.Center, VerticalAlignment.Center, TextFlow.ClipBounds));

		Assert.True(top >= frameY, $"Ink was drawn above the caller's rectangle: {top}");
		Assert.True(bottom <= frameY + frameHeight - 1, $"Ink was drawn below the caller's rectangle: {bottom}");
		Assert.True(bottom >= frameY + frameHeight - 2, $"Ink was clipped inside the caller's rectangle: {bottom}");
	}
#endif

	static (float Top, float Bottom) RenderAndGetInkBounds(Action<ICanvas> draw)
	{
		var top = Height;
		var bottom = -1;

#if IOS || MACCATALYST || ANDROID
		using var context = new PlatformBitmapExportContext(Width, Height, 1);
		var canvas = context.Canvas;
		canvas.FillColor = Colors.White;
		canvas.FillRectangle(0, 0, Width, Height);
		canvas.Font = Microsoft.Maui.Graphics.Font.Default;
		canvas.FontSize = FontSize;
		canvas.FontColor = Colors.Black;
		draw(canvas);

#if IOS || MACCATALYST
		using var image = ((PlatformBitmapExportContext)context).CGImage;
		using var data = image.DataProvider.CopyData();
		var bytes = data.ToArray();
		var bytesPerRow = (int)image.BytesPerRow;

		for (var y = 0; y < Height; y++)
		{
			for (var x = 0; x < Width; x++)
			{
				var i = y * bytesPerRow + x * 4;
				if (bytes[i] < 200 || bytes[i + 1] < 200 || bytes[i + 2] < 200)
				{
					top = Math.Min(top, y);
					bottom = Math.Max(bottom, y);
				}
			}
		}
#elif ANDROID
		var bitmap = ((PlatformBitmapExportContext)context).Bitmap;
		var pixels = new int[Width * Height];
		bitmap.GetPixels(pixels, 0, Width, 0, 0, Width, Height);

		for (var y = 0; y < Height; y++)
		{
			for (var x = 0; x < Width; x++)
			{
				var pixel = pixels[y * Width + x];
				var red = (pixel >> 16) & 0xFF;
				var green = (pixel >> 8) & 0xFF;
				var blue = pixel & 0xFF;
				if (red < 200 || green < 200 || blue < 200)
				{
					top = Math.Min(top, y);
					bottom = Math.Max(bottom, y);
				}
			}
		}
#endif
#elif WINDOWS
		var device = CanvasDevice.GetSharedDevice();
		using var target = new CanvasRenderTarget(device, Width, Height, 96);
		using (var session = target.CreateDrawingSession())
		{
			var canvas = new W2DCanvas { Session = session };
			canvas.FillColor = Colors.White;
			canvas.FillRectangle(0, 0, Width, Height);
			canvas.Font = Microsoft.Maui.Graphics.Font.Default;
			canvas.FontSize = FontSize;
			canvas.FontColor = Colors.Black;
			draw(canvas);
		}

		var pixels = target.GetPixelBytes();
		for (var y = 0; y < Height; y++)
		{
			for (var x = 0; x < Width; x++)
			{
				var i = (y * Width + x) * 4;
				if (pixels[i] < 200 || pixels[i + 1] < 200 || pixels[i + 2] < 200)
				{
					top = Math.Min(top, y);
					bottom = Math.Max(bottom, y);
				}
			}
		}
#endif
		Assert.True(bottom >= top, "No ink was drawn.");
		return (top, bottom);
	}
}
