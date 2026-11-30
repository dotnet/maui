#if ANDROID
using System;
using Android.Graphics;
using Microsoft.Maui.Graphics.Platform;
using Xunit;

namespace Microsoft.Maui.Graphics.DeviceTests;

public class PlatformCanvasTests
{
	const int Transparent = 0;
	const int Red = unchecked((int)0xFFFF0000);
	const int Blue = unchecked((int)0xFF0000FF);
	const int White = unchecked((int)0xFFFFFFFF);

	[Fact]
	public void SavingRestoringAndResettingStatesReusesThem()
	{
		using var bitmap = Bitmap.CreateBitmap(1, 1, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var canvas = new PlatformCanvas { Canvas = androidCanvas };
		SaveRestoreAndReset(canvas);

		var allocatedBytes = GC.GetAllocatedBytesForCurrentThread();
		for (var i = 0; i < 10; i++)
			SaveRestoreAndReset(canvas);
		allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedBytes;

		// A new state, with the peers of its three Java paints, takes hundreds of bytes.
		Assert.True(allocatedBytes < 1000, $"Allocated {allocatedBytes} bytes.");

		static void SaveRestoreAndReset(PlatformCanvas canvas)
		{
			canvas.SaveState();
			canvas.FillColor = Colors.Red;
			canvas.RestoreState();
			canvas.ResetState();
		}
	}

	[Fact]
	public void ReusedStatesStartFromTheirPrototype()
	{
		using var bitmap = Bitmap.CreateBitmap(6, 2, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var canvas = new PlatformCanvas { Canvas = androidCanvas };

		// A copy of the blue state reuses the state that RestoreState released.
		canvas.FillColor = Colors.Blue;
		canvas.SaveState();
		ChangeFill(canvas);
		canvas.RestoreState();
		canvas.SaveState();
		canvas.FillRectangle(0, 0, 1, 1);
		canvas.RestoreState();

		// A new default state reuses the state that ResetState released.
		ChangeFill(canvas);
		canvas.ResetState();
		canvas.FillRectangle(3, 0, 1, 1);

		Assert.Equal(Blue, bitmap.GetPixel(0, 0));
		Assert.Equal(Transparent, bitmap.GetPixel(1, 1));
		Assert.Equal(White, bitmap.GetPixel(3, 0));
		Assert.Equal(Transparent, bitmap.GetPixel(4, 1));

		static void ChangeFill(PlatformCanvas canvas)
		{
			canvas.FillColor = Colors.Red;
			canvas.Alpha = 0.5f;
			canvas.SetFillPaint(new LinearGradientPaint { StartColor = Colors.Red, EndColor = Colors.Green }, new RectF(0, 0, 6, 2));
			canvas.SetShadow(new SizeF(1, 1), 1, Colors.Black);
		}
	}

	[Fact]
	public void ChangedPathIsFilledWithItsChanges()
	{
		using var bitmap = Bitmap.CreateBitmap(2, 1, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var canvas = new PlatformCanvas { Canvas = androidCanvas };
		var path = new PathF();
		path.AppendRectangle(0, 0, 1, 1);

		canvas.FillColor = Colors.Red;
		canvas.FillPath(path, WindingMode.NonZero);
		path.Move(1, 0);
		canvas.FillColor = Colors.Blue;
		canvas.FillPath(path, WindingMode.NonZero);

		Assert.Equal(Red, bitmap.GetPixel(0, 0));
		Assert.Equal(Blue, bitmap.GetPixel(1, 0));
	}

	[Fact]
	public void PathIsFilledWithTheWindingModeOfEachFill()
	{
		using var bitmap = Bitmap.CreateBitmap(9, 3, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var canvas = new PlatformCanvas { Canvas = androidCanvas };
		// Two squares in the same direction: the even-odd rule leaves the inner one empty.
		var path = new PathF();
		path.AppendRectangle(0, 0, 3, 3);
		path.AppendRectangle(1, 1, 1, 1);
		canvas.FillColor = Colors.Red;

		canvas.FillPath(path, WindingMode.EvenOdd);
		canvas.Translate(3, 0);
		canvas.FillPath(path, WindingMode.NonZero);
		canvas.Translate(3, 0);
		canvas.FillPath(path, WindingMode.EvenOdd);

		Assert.Equal(Red, bitmap.GetPixel(0, 0));
		Assert.Equal(Transparent, bitmap.GetPixel(1, 1));
		Assert.Equal(Red, bitmap.GetPixel(4, 1));
		Assert.Equal(Red, bitmap.GetPixel(6, 0));
		Assert.Equal(Transparent, bitmap.GetPixel(7, 1));
	}

	[Fact]
	public void ScalingCanvasClipsToAndFillsScaledPaths()
	{
		using var bitmap = Bitmap.CreateBitmap(4, 2, Bitmap.Config.Argb8888);
		using var androidCanvas = new Canvas(bitmap);
		using var platformCanvas = new PlatformCanvas { Canvas = androidCanvas };
		var canvas = new ScalingCanvas(platformCanvas);
		var path = new PathF();
		path.AppendRectangle(1, 0, 1, 1);

		canvas.SaveState();
		canvas.Scale(2, 2);
		canvas.ClipPath(path);
		canvas.FillColor = Colors.Red;
		canvas.FillRectangle(0, 0, 2, 1);
		canvas.RestoreState();

		canvas.FillColor = Colors.Blue;
		canvas.FillPath(path);

		Assert.Equal(Transparent, bitmap.GetPixel(0, 0));
		Assert.Equal(Blue, bitmap.GetPixel(1, 0));
		Assert.Equal(Transparent, bitmap.GetPixel(1, 1));
		Assert.Equal(Red, bitmap.GetPixel(2, 0));
		Assert.Equal(Red, bitmap.GetPixel(3, 1));
	}

	[Fact]
	public void ScalingCanvasPassesScaledPathsToSubclasses()
	{
		using var platformCanvas = new PathRecordingCanvas();
		var canvas = new ScalingCanvas(platformCanvas);
		canvas.Scale(2, 2);
		var path = new PathF();
		path.AppendRectangle(1, 0, 1, 1);

		canvas.FillPath(path);

		Assert.Equal(new PointF(2, 0), platformCanvas.FilledPath[0]);
		Assert.Equal(new PointF(4, 2), platformCanvas.FilledPath[2]);
	}

	class PathRecordingCanvas : PlatformCanvas
	{
		public PathF FilledPath { get; private set; }

		public override void FillPath(PathF path, WindingMode windingMode) => FilledPath = path;
	}
}
#endif
