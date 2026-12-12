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

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public void NormalShadowAndFollowingDrawPreserveNativeBackground(bool win2D, bool setSizeAfterDrawing)
	{
		var pixels = Draw(win2D, WColors.Blue, canvas =>
		{
			canvas.SetShadow(new SizeF(1, 1), 1, Colors.Black);
			canvas.FillColor = Colors.Red;
			canvas.FillRectangle(2, 2, 3, 3);
			canvas.SetShadow(SizeF.Zero, 0, Colors.Black);
			canvas.FillColor = Colors.Lime;
			canvas.FillRectangle(7, 7, 3, 3);
			if (setSizeAfterDrawing)
			{
				canvas.BlendMode = BlendMode.Multiply;
				canvas.FillColor = Colors.Blue;
				canvas.FillRectangle(0, 0, 1, 1);
			}
		}, setSizeAfterDrawing);

		AssertPixel(pixels, 3, 3, 255, 0, 0, 255);
		AssertPixel(pixels, 8, 8, 0, 255, 0, 255);
		AssertPixel(pixels, 11, 0, 0, 0, 255, 255);
		if (setSizeAfterDrawing)
			AssertPixel(pixels, 0, 0, 0, 0, 0, 255);
	}

	[Theory]
	[InlineData(false, 255, 129, 255)]
	[InlineData(true, 255, 129, 255)]
	[InlineData(false, 102, 154, 204)]
	[InlineData(true, 102, 154, 204)]
	public void PlusDarkerUsesAdditiveAlpha(bool win2D, int inputAlpha, int expectedPremultipliedGray, int expectedAlpha)
	{
		var pixels = Draw(win2D, WColors.Transparent, canvas =>
		{
			canvas.FillColor = Color.FromRgba(192, 192, 192, inputAlpha);
			canvas.FillRectangle(0, 0, 12, 12);
			canvas.BlendMode = BlendMode.PlusDarker;
			canvas.FillRectangle(4, 4, 4, 4);
		});

		AssertGrayPixel(pixels, 5, 5, expectedPremultipliedGray, expectedAlpha);
	}

	[Theory]
	[InlineData(false, 192)]
	[InlineData(true, 192)]
	[InlineData(false, 96)]
	[InlineData(true, 96)]
	public void PlusDarkerKeepsShadowOpacitySeparateFromCoverage(bool win2D, int backgroundGray)
	{
		const int shadowAlpha = 128;
		const int x = 10;
		const int y = 6;

		var reference = Draw(win2D, WColors.Transparent, canvas => DrawShadow(canvas, Colors.White));
		var coverageAlpha = reference[(y * 12 + x) * 4 + 3];
		Assert.InRange((int)coverageAlpha, 64, 239);

		var pixels = Draw(win2D, WColors.Transparent, canvas =>
		{
			canvas.FillColor = Color.FromRgb(backgroundGray, backgroundGray, backgroundGray);
			canvas.FillRectangle(0, 0, 12, 12);
			canvas.BlendMode = BlendMode.PlusDarker;
			DrawShadow(canvas, Color.FromRgba(0, 0, 0, shadowAlpha));
		});

		var coverage = coverageAlpha / 255f;
		var expectedGray = (int)MathF.Round(Math.Max(0, backgroundGray - shadowAlpha) * coverage + backgroundGray * (1 - coverage));
		AssertGrayPixel(pixels, x, y, expectedGray, 255);

		static void DrawShadow(ICanvas canvas, Color shadowColor)
		{
			canvas.SetShadow(new SizeF(6, 0), 3, shadowColor);
			canvas.FillColor = Colors.Black;
			canvas.FillRectangle(1, 2, 4, 8);
		}
	}

	static void AssertGrayPixel(byte[] pixels, int x, int y, int gray, int alpha)
	{
		int offset = (y * 12 + x) * 4;
		for (int i = 0; i < 3; i++)
			Assert.InRange((int)pixels[offset + i], gray - 2, gray + 2);
		Assert.InRange((int)pixels[offset + 3], alpha - 1, alpha + 1);
	}

	static byte[] Draw(bool win2D, global::Windows.UI.Color background, Action<ICanvas> draw, bool setSizeAfterDrawing = false)
	{
		using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 12, 12, 96);
		using (var session = target.CreateDrawingSession())
		{
			session.Clear(background);
			if (win2D)
			{
				using var canvas = new W2DCanvas { Session = session };
				DrawBeforeSizing(canvas);
				canvas.CanvasSize = new WSize(12, 12);
				draw(canvas);
			}
			else
			{
				using var canvas = new PlatformCanvas { Session = session };
				DrawBeforeSizing(canvas);
				canvas.CanvasSize = new WSize(12, 12);
				draw(canvas);
			}
		}
		return target.GetPixelBytes();

		void DrawBeforeSizing(ICanvas canvas)
		{
			if (!setSizeAfterDrawing)
				return;

			canvas.FillColor = Colors.Red;
			canvas.FillRectangle(0, 0, 1, 1);
		}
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
