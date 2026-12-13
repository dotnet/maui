using System;
using System.Threading.Tasks;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class GraphicsViewHandlerTests
	{
		[Fact]
		public async Task RightToLeftDrawingKeepsPhysicalCoordinates()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				using var view = new Microsoft.Maui.Platform.PlatformTouchGraphicsView(MauiContext.Context!);
				view.Drawable = new CoordinateDrawable();
				view.LayoutDirection = global::Android.Views.LayoutDirection.Rtl;
				view.Layout(0, 0, 200, 100);
				using var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(200, 100, global::Android.Graphics.Bitmap.Config.Argb8888);
				using var canvas = new global::Android.Graphics.Canvas(bitmap);
				view.Draw(canvas);

				Assert.Equal(global::Android.Graphics.Color.Red, new global::Android.Graphics.Color(bitmap.GetPixel(25, 50)));
				Assert.Equal(global::Android.Graphics.Color.Blue, new global::Android.Graphics.Color(bitmap.GetPixel(175, 50)));
			});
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
