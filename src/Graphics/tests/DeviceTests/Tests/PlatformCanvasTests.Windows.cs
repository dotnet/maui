#if WINDOWS
using System;
using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Graphics.Win2D;
using Xunit;

namespace Microsoft.Maui.Graphics.DeviceTests;

public class PlatformCanvasWindowsTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ResetTransformPreservesEachAttachedSessionTransform(bool win2D)
	{
		using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 100, 100, 96);
		ICanvas canvas = win2D ? new W2DCanvas() : new PlatformCanvas();
		using var ownedCanvas = (IDisposable)canvas;

		for (int offset = 40; offset <= 60; offset += 20)
		{
			using var session = target.CreateDrawingSession();
			var start = Matrix3x2.CreateScale(2) * Matrix3x2.CreateTranslation(offset, 10);
			session.Transform = start;

			if (canvas is W2DCanvas w2d)
				w2d.Session = session;
			else if (canvas is PlatformCanvas platform)
				platform.Session = session;

			var replacement = new Matrix3x2(0, 2, -3, 0, 5, 0);
			canvas.SaveState();
			canvas.SetTransform(replacement);
			Assert.Equal(new Matrix3x2(0, 4, -6, 0, offset + 10, 10), session.Transform);
			Assert.True(canvas.RestoreState());
			Assert.Equal(start, session.Transform);

			canvas.SetTransform(replacement);
			canvas.ResetTransform();
			Assert.Equal(start, session.Transform);
		}
	}
}
#endif
