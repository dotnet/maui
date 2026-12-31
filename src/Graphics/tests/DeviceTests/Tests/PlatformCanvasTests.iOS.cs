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
