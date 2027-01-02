#if IOS || MACCATALYST
using System;
using CoreGraphics;
using Microsoft.Maui.Graphics.Platform;
using Xunit;

namespace Microsoft.Maui.Graphics.DeviceTests;

public class PlatformCanvasTests
{
	[Fact]
	public void ResetStateRestoresNativeTransformForAllSavedStates()
	{
		using var colorSpace = CGColorSpace.CreateDeviceRGB();
		using var context = new CGBitmapContext(IntPtr.Zero, 40, 20, 8, 160, colorSpace, CGBitmapFlags.PremultipliedFirst);
		using var canvas = new PlatformCanvas(() => colorSpace) { Context = context };
		context.TranslateCTM(4, 0);
		var baseline = context.GetCTM();

		canvas.SaveState();
		canvas.Translate(10, 0);
		canvas.SaveState();
		canvas.Translate(20, 0);
		Assert.NotEqual(baseline, context.GetCTM());

		canvas.ResetState();

		Assert.Equal(baseline, context.GetCTM());
		Assert.False(canvas.RestoreState());
	}

	[Fact]
	public void PictureResetRestoresCallerTextColor()
	{
		using var colorSpace = CGColorSpace.CreateDeviceRGB();
		var actual = new byte[40 * 30 * 4];
		var expected = new byte[actual.Length];
		using var context = new CGBitmapContext(actual, 40, 30, 8, 160, colorSpace, CGImageAlphaInfo.PremultipliedLast);
		using var expectedContext = new CGBitmapContext(expected, 40, 30, 8, 160, colorSpace, CGImageAlphaInfo.PremultipliedLast);
		using var canvas = new PlatformCanvas(() => colorSpace) { Context = context, FontColor = Colors.Red };
		using var expectedCanvas = new PlatformCanvas(() => colorSpace) { Context = expectedContext, FontColor = Colors.Red };
		using var recording = new PictureCanvas(0, 0, 40, 30);
		recording.FontColor = Colors.Blue;
		recording.ResetState();
		recording.DrawString("M", 2, 18, HorizontalAlignment.Left);
		recording.FontColor = Colors.Blue;

		recording.Picture.Draw(canvas);
		canvas.DrawString("M", 20, 18, HorizontalAlignment.Left);

		expectedCanvas.DrawString("M", 2, 18, HorizontalAlignment.Left);
		expectedCanvas.DrawString("M", 20, 18, HorizontalAlignment.Left);
		Assert.Contains(expected, value => value > 0);
		Assert.Equal(expected, actual);
	}

	[Fact]
	public void PictureResetRestoresCallerGradient()
	{
		using var colorSpace = CGColorSpace.CreateDeviceRGB();
		var actual = new byte[40 * 20 * 4];
		var expected = new byte[actual.Length];
		using var context = new CGBitmapContext(actual, 40, 20, 8, 160, colorSpace, CGImageAlphaInfo.PremultipliedLast);
		using var expectedContext = new CGBitmapContext(expected, 40, 20, 8, 160, colorSpace, CGImageAlphaInfo.PremultipliedLast);
		using var canvas = new PlatformCanvas(() => colorSpace) { Context = context, FillColor = Colors.Green };
		using var expectedCanvas = new PlatformCanvas(() => colorSpace) { Context = expectedContext };
		var gradient = new LinearGradientPaint(
			[new PaintGradientStop(0, Colors.Red), new PaintGradientStop(1, Colors.Blue)],
			new Point(0, 0), new Point(1, 0));
		var bounds = new RectF(0, 0, 40, 20);
		canvas.SetFillPaint(gradient, bounds);
		using var recording = new PictureCanvas(0, 0, 40, 20);
		recording.FillColor = Colors.Black;
		recording.ResetState();
		recording.FillRectangle(0, 0, 20, 20);

		recording.Picture.Draw(canvas);
		canvas.FillRectangle(20, 0, 20, 20);

		// Fill the same two rectangles: Core Graphics can round the seam pixel differently for one wider fill.
		expectedCanvas.SetFillPaint(gradient, bounds);
		expectedCanvas.FillRectangle(0, 0, 20, 20);
		// A gradient paint is cleared after one fill, so set it again.
		expectedCanvas.SetFillPaint(gradient, bounds);
		expectedCanvas.FillRectangle(20, 0, 20, 20);
		Assert.Contains(expected, value => value > 0);
		Assert.Equal(expected, actual);
	}

	[Fact]
	public void ResetStateClearsNativeDashPatternAfterUnwindingSaves()
	{
		using var colorSpace = CGColorSpace.CreateDeviceRGB();
		var actual = new byte[40 * 20 * 4];
		var expected = new byte[actual.Length];
		using var context = new CGBitmapContext(actual, 40, 20, 8, 160, colorSpace, CGImageAlphaInfo.PremultipliedLast);
		using var expectedContext = new CGBitmapContext(expected, 40, 20, 8, 160, colorSpace, CGImageAlphaInfo.PremultipliedLast);
		using var canvas = new PlatformCanvas(() => colorSpace) { Context = context };
		using var expectedCanvas = new PlatformCanvas(() => colorSpace) { Context = expectedContext };
		var pattern = new float[] { 4, 4 };
		canvas.StrokeDashPattern = expectedCanvas.StrokeDashPattern = pattern;
		canvas.StrokeDashOffset = expectedCanvas.StrokeDashOffset = 0;
		canvas.DrawLine(0, 4, 40, 4);
		expectedCanvas.DrawLine(0, 4, 40, 4);
		canvas.SaveState();
		canvas.StrokeDashPattern = expectedCanvas.StrokeDashPattern = null;
		canvas.DrawLine(0, 10, 40, 10);
		expectedCanvas.DrawLine(0, 10, 40, 10);

		canvas.ResetState();
		canvas.StrokeDashPattern = null;
		canvas.DrawLine(0, 16, 40, 16);

		expectedCanvas.DrawLine(0, 16, 40, 16);
		Assert.Contains(expected, value => value > 0);
		Assert.Equal(expected, actual);
	}

	[Fact]
	public void ReplacingContextUnwindsOnlyTheOutgoingCanvasSaves()
	{
		using var colorSpace = CGColorSpace.CreateDeviceRGB();
		using var original = new CGBitmapContext(IntPtr.Zero, 40, 20, 8, 160, colorSpace, CGBitmapFlags.PremultipliedFirst);
		using var replacement = new CGBitmapContext(IntPtr.Zero, 40, 20, 8, 160, colorSpace, CGBitmapFlags.PremultipliedFirst);
		using var canvas = new PlatformCanvas(() => colorSpace) { Context = original };
		var baseline = original.GetCTM();
		canvas.SaveState();
		canvas.Translate(10, 0);
		replacement.SaveState();
		replacement.TranslateCTM(20, 0);
		var replacementTransform = replacement.GetCTM();

		canvas.Context = replacement;
		Assert.False(canvas.RestoreState());

		Assert.Equal(baseline, original.GetCTM());
		Assert.Equal(replacementTransform, replacement.GetCTM());
		replacement.RestoreState();
	}
}
#endif
