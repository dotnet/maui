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

	[Fact]
	public void CenterClipBoundsClipsClearBlendCoverage()
	{
		const int frameY = 60;
		const int frameHeight = 40;
		var pixels = RenderWindows(canvas =>
		{
			canvas.BlendMode = BlendMode.Clear;
			canvas.DrawString("14", 0, frameY, Width, frameHeight, HorizontalAlignment.Center, VerticalAlignment.Center);
		});

		var clearedInside = false;
		for (var y = 0; y < Height; y++)
		{
			for (var x = 0; x < Width; x++)
			{
				var alpha = pixels[(y * Width + x) * 4 + 3];
				if (y >= frameY && y < frameY + frameHeight)
					clearedInside |= alpha == 0;
				else if (alpha != 255)
					Assert.Fail($"Clear changed the alpha outside the caller's rectangle at ({x}, {y}): {alpha}");
			}
		}

		Assert.True(clearedInside, "Clear did not remove any pixels inside the caller's rectangle.");
	}

	[Fact]
	public void CenterClipBoundsLetsShadowExtendOutsideCallersRectangle()
	{
		const int frameY = 30;
		const int frameHeight = 40;
		const int shadowOffset = 100;
		var pixels = RenderWindows(canvas =>
		{
			canvas.SetShadow(new SizeF(0, shadowOffset), 3, Colors.Red);
			canvas.DrawString("14", 0, frameY, Width, frameHeight, HorizontalAlignment.Center, VerticalAlignment.Center);
		});

		var shadowTop = Height;
		var shadowBottom = -1;
		for (var y = 0; y < Height; y++)
		{
			for (var x = 0; x < Width; x++)
			{
				var i = (y * Width + x) * 4;
				if (pixels[i + 2] > 200 && pixels[i + 1] < 128)
				{
					shadowTop = Math.Min(shadowTop, y);
					shadowBottom = y;
				}
			}
		}

		Assert.True(shadowBottom >= shadowTop, "No red shadow was drawn.");
		Assert.True(shadowTop >= frameY + shadowOffset - 3, $"Shadow contains ink clipped from the top of the rectangle: {shadowTop}");
		Assert.True(shadowBottom < frameY + shadowOffset + frameHeight + 3, $"Shadow contains ink clipped from the bottom of the rectangle: {shadowBottom}");
	}

	static byte[] RenderWindows(Action<ICanvas> draw)
	{
		using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), Width, Height, 96);
		using (var session = target.CreateDrawingSession())
		{
			using var canvas = new W2DCanvas { Session = session, CanvasSize = new global::Windows.Foundation.Size(Width, Height) };
			canvas.FillColor = Colors.White;
			canvas.FillRectangle(0, 0, Width, Height);
			canvas.Font = Microsoft.Maui.Graphics.Font.Default;
			canvas.FontSize = FontSize;
			canvas.FontColor = Colors.Black;
			draw(canvas);
		}

		return target.GetPixelBytes();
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
		var pixels = RenderWindows(draw);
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
