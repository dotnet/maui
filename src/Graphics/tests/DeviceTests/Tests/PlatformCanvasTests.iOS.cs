#if IOS || MACCATALYST
using System;
using System.Numerics;
using CoreGraphics;
using Microsoft.Maui.Graphics.Platform;
using Xunit;

namespace Microsoft.Maui.Graphics.DeviceTests;

public class PlatformCanvasAppleTests
{
	[Fact]
	public void SetTransformRejectsSingularCurrentTransformWithoutChangingState()
	{
		using var colorSpace = CGColorSpace.CreateDeviceRGB();
		using var context = new CGBitmapContext(IntPtr.Zero, 16, 16, 8, 64, colorSpace, CGBitmapFlags.PremultipliedFirst);
		using var canvas = new StateExposingCanvas(() => colorSpace) { Context = context };
		canvas.Scale(0, 1);
		var nativeTransform = context.GetCTM();
		var logicalTransform = canvas.LogicalTransform;

		Assert.Throws<InvalidOperationException>(() => canvas.SetTransform(Matrix3x2.CreateTranslation(3, 5)));

		Assert.Equal(logicalTransform, canvas.LogicalTransform);
		Assert.Equal(nativeTransform, context.GetCTM());
	}

	[Fact]
	public void SetAndResetTransformPreserveFlippedStartingTransform()
	{
		using var colorSpace = CGColorSpace.CreateDeviceRGB();
		using var context = new CGBitmapContext(IntPtr.Zero, 16, 16, 8, 64, colorSpace, CGBitmapFlags.PremultipliedFirst);
		context.TranslateCTM(0, 16);
		context.ScaleCTM(1, -1);
		var start = context.GetCTM();
		using var canvas = new StateExposingCanvas(() => colorSpace) { Context = context };
		canvas.Translate(7, 2);
		var replacement = new Matrix3x2(0, 2, -3, 0, 3, 5);

		canvas.SetTransform(replacement);

		Assert.Equal(new CGAffineTransform(0, -2, -3, 0, 3, 11), context.GetCTM());
		Assert.Equal(replacement, canvas.LogicalTransform);

		canvas.ResetTransform();

		Assert.Equal(start, context.GetCTM());
		Assert.Equal(Matrix3x2.Identity, canvas.LogicalTransform);
	}

	sealed class StateExposingCanvas(Func<CGColorSpace> getColorSpace) : PlatformCanvas(getColorSpace)
	{
		public Matrix3x2 LogicalTransform => CurrentState.Transform;
	}
}
#endif
