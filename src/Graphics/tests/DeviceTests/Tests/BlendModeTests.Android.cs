#if ANDROID
using System;
using System.Threading.Tasks;
using Android.Graphics;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Graphics.Platform;
using Xunit;
using AColor = Android.Graphics.Color;

namespace Microsoft.Maui.Graphics.DeviceTests;

public class BlendModeTests
{
	[Theory]
	[InlineData(BlendMode.Multiply)]
	[InlineData(BlendMode.PlusDarker)]
	public void BitmapExportBlendsOnlyOnApi29OrLater(BlendMode mode)
	{
		using var context = new PlatformBitmapExportContext(12, 12);
		var canvas = context.Canvas;
		canvas.FillColor = Colors.Red;
		canvas.FillRectangle(0, 0, 12, 12);
		canvas.BlendMode = mode;
		canvas.FillColor = Colors.Blue;
		canvas.FillRectangle(4, 4, 4, 4);

		var expected = OperatingSystem.IsAndroidVersionAtLeast(29) ? AColor.Black : AColor.Blue;
		Assert.Equal(expected, new AColor(context.Bitmap.GetPixel(5, 5)));
		Assert.Equal(AColor.Red, new AColor(context.Bitmap.GetPixel(1, 1)));
	}

	[Fact]
	public Task ViewReplaysEarlierDrawsAndClipsSoftwareBlend() => MainThread.InvokeOnMainThreadAsync(() =>
	{
		using var bitmap = Bitmap.CreateBitmap(12, 12, Bitmap.Config.Argb8888);
		using var nativeCanvas = new Canvas(bitmap);
		using var view = new PlatformGraphicsView(global::Android.App.Application.Context, new ClippedBlendDrawable());
		view.Layout(0, 0, 12, 12);
		view.Draw(nativeCanvas);

		var expected = OperatingSystem.IsAndroidVersionAtLeast(29) ? AColor.Black : AColor.Blue;
		Assert.Equal(expected, new AColor(bitmap.GetPixel(9, 2)));
		Assert.Equal(AColor.Red, new AColor(bitmap.GetPixel(2, 2)));
	});

	sealed class ClippedBlendDrawable : IDrawable
	{
		public void Draw(ICanvas canvas, RectF bounds)
		{
			canvas.FillColor = Colors.Red;
			canvas.FillRectangle(bounds);
			canvas.ClipRectangle(bounds.Width / 2, 0, bounds.Width / 2, bounds.Height);
			canvas.BlendMode = BlendMode.PlusDarker;
			canvas.FillColor = Colors.Blue;
			canvas.FillRectangle(bounds);
		}
	}
	#endif
}
