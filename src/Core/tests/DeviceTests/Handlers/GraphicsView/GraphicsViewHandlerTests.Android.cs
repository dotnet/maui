using System;
using System.Threading.Tasks;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Handlers;
using Xunit;
using AColor = Android.Graphics.Color;
using ALayoutDirection = Android.Views.LayoutDirection;

namespace Microsoft.Maui.DeviceTests
{
	public partial class GraphicsViewHandlerTests
	{
		[Fact]
		public Task RightToLeftDrawingKeepsPhysicalCoordinates() =>
			InvokeOnMainThreadAsync(() => AssertDrawing(ALayoutDirection.Rtl, AColor.Red, AColor.Blue));

		[Fact]
		public Task LegacyMirroringSwitchOnlyMirrorsRightToLeftDrawing() =>
			InvokeOnMainThreadAsync(() =>
			{
				const string switchName = "Microsoft.Maui.Platform.Android.GraphicsView.UseLegacyRtlMirroring";
				bool wasEnabled = AppContext.TryGetSwitch(switchName, out var enabled) && enabled;
				AppContext.SetSwitch(switchName, true);
				try
				{
					AssertDrawing(ALayoutDirection.Rtl, AColor.Blue, AColor.Red);
					AssertDrawing(ALayoutDirection.Ltr, AColor.Red, AColor.Blue);
				}
				finally
				{
					AppContext.SetSwitch(switchName, wasEnabled);
				}
			});

		void AssertDrawing(ALayoutDirection direction, AColor left, AColor right)
		{
			using var view = new Microsoft.Maui.Platform.PlatformTouchGraphicsView(MauiContext.Context!);
			view.Drawable = new CoordinateDrawable();
			view.LayoutDirection = direction;
			view.Layout(0, 0, 200, 100);
			using var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(200, 100, global::Android.Graphics.Bitmap.Config.Argb8888);
			using var canvas = new global::Android.Graphics.Canvas(bitmap);
			view.Draw(canvas);

			Assert.Equal(left, new AColor(bitmap.GetPixel(25, 50)));
			Assert.Equal(right, new AColor(bitmap.GetPixel(175, 50)));
		}

		sealed class CoordinateDrawable : IDrawable
		{
			public void Draw(ICanvas canvas, RectF bounds)
			{
				canvas.FillColor = Colors.Red;
				canvas.FillRectangle(0, 0, bounds.Width / 2, bounds.Height);
				canvas.FillColor = Colors.Blue;
				canvas.FillRectangle(bounds.Width / 2, 0, bounds.Width / 2, bounds.Height);
			}
		}

		PlatformGraphicsView GetPlatformGraphicsView(GraphicsViewHandler graphicsViewHandler) =>
			graphicsViewHandler.PlatformView;
	}
}
