using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Xunit;
using ABitmap = Android.Graphics.Bitmap;
using ACanvas = Android.Graphics.Canvas;
using AColor = Android.Graphics.Color;
using ALayoutDirection = Android.Views.LayoutDirection;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.View)]
	public class GraphicsViewTests : ControlsHandlerTestBase
	{
		[Fact]
		public Task RtlContentMirrorsOnlyWhenOptedIn()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var graphicsView = new GraphicsView
				{
					Drawable = new LeftHalfDrawable(),
					FlowDirection = FlowDirection.RightToLeft
				};
				var handler = CreateHandler<GraphicsViewHandler>(graphicsView);
				var platformView = handler.PlatformView;
				const int size = 100;
				platformView.Layout(0, 0, size, size);
				Assert.Equal(ALayoutDirection.Rtl, platformView.LayoutDirection);

				AssertMarkerSide(mirrored: false);
				graphicsView.MirrorContentForRtl = true;
				AssertMarkerSide(mirrored: true);
				graphicsView.ClearValue(GraphicsView.MirrorContentForRtlProperty);
				AssertMarkerSide(mirrored: false);

				void AssertMarkerSide(bool mirrored)
				{
					using var bitmap = ABitmap.CreateBitmap(size, size, ABitmap.Config.Argb8888!)!;
					using var canvas = new ACanvas(bitmap);
					platformView.Draw(canvas);

					var redX = mirrored ? size * 3 / 4 : size / 4;
					Assert.Equal(AColor.Red.ToArgb(), bitmap.GetPixel(redX, size / 2));
					Assert.Equal(AColor.Transparent.ToArgb(), bitmap.GetPixel(size - redX, size / 2));
				}
			});
		}

		sealed class LeftHalfDrawable : IDrawable
		{
			public void Draw(ICanvas canvas, RectF dirtyRect)
			{
				canvas.FillColor = Colors.Red;
				canvas.FillRectangle(0, 0, dirtyRect.Width / 2, dirtyRect.Height);
			}
		}
	}
}
