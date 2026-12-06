#if WINDOWS
using System;
using Microsoft.Graphics.Canvas;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Graphics.Win2D;
using Xunit;
using WColors = Microsoft.UI.Colors;
using WSize = Windows.Foundation.Size;

namespace Microsoft.Maui.Graphics.DeviceTests;

public class BlendModeTests
{
	[Theory]
	[InlineData(false, BlendMode.Multiply, 255)]
	[InlineData(true, BlendMode.Multiply, 255)]
	[InlineData(false, BlendMode.PlusDarker, 255)]
	[InlineData(false, BlendMode.Clear, 0)]
	[InlineData(true, BlendMode.Clear, 0)]
	public void BlendPreservesPixelsOutsideTheClippedShape(bool win2D, BlendMode mode, int alpha)
	{
		var pixels = Draw(win2D, WColors.Transparent, canvas =>
		{
			canvas.FillColor = Colors.Red;
			canvas.FillRectangle(0, 0, 12, 12);
			canvas.SaveState();
			canvas.ClipRectangle(4, 4, 4, 4);
			canvas.BlendMode = mode;
			canvas.FillColor = mode == BlendMode.Clear ? Colors.Transparent : Colors.Blue;
			canvas.FillRectangle(0, 0, 12, 12);
			canvas.RestoreState();
			canvas.FillColor = Colors.Lime;
			canvas.FillRectangle(8, 8, 4, 4);
		});

		AssertPixel(pixels, 5, 5, 0, 0, 0, alpha);
		AssertPixel(pixels, 1, 1, 255, 0, 0, 255);
		AssertPixel(pixels, 9, 9, 0, 255, 0, 255);
	}

	[Fact]
	public void NormalShadowAndFollowingDrawPreserveNativeBackground()
	{
		var pixels = Draw(false, WColors.Blue, canvas =>
		{
			canvas.SetShadow(new SizeF(1, 1), 1, Colors.Black);
			canvas.FillColor = Colors.Red;
			canvas.FillRectangle(2, 2, 3, 3);
			canvas.SetShadow(SizeF.Zero, 0, Colors.Black);
			canvas.FillColor = Colors.Lime;
			canvas.FillRectangle(7, 7, 3, 3);
		});

		AssertPixel(pixels, 3, 3, 255, 0, 0, 255);
		AssertPixel(pixels, 8, 8, 0, 255, 0, 255);
		AssertPixel(pixels, 11, 0, 0, 0, 255, 255);
	}

	static byte[] Draw(bool win2D, global::Windows.UI.Color background, Action<ICanvas> draw)
	{
		using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 12, 12, 96);
		using (var session = target.CreateDrawingSession())
		{
			session.Clear(background);
			if (win2D)
			{
				using var canvas = new W2DCanvas { Session = session, CanvasSize = new WSize(12, 12) };
				draw(canvas);
			}
			else
			{
				using var canvas = new PlatformCanvas { Session = session, CanvasSize = new WSize(12, 12) };
				draw(canvas);
			}
		}
		return target.GetPixelBytes();
	}

	static void AssertPixel(byte[] pixels, int x, int y, int red, int green, int blue, int alpha)
	{
		int offset = (y * 12 + x) * 4;
		Assert.Equal(blue, pixels[offset]);
		Assert.Equal(green, pixels[offset + 1]);
		Assert.Equal(red, pixels[offset + 2]);
		Assert.Equal(alpha, pixels[offset + 3]);
	}
}
#endif
