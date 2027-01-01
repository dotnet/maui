using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Xunit;
using ABitmap = Android.Graphics.Bitmap;
using ACanvas = Android.Graphics.Canvas;
using AColor = Android.Graphics.Color;

namespace Microsoft.Maui.DeviceTests
{
	public partial class BorderTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task SingleStopGradientStrokeRendersUniformly(bool radial) =>
			InvokeOnMainThreadAsync(() =>
			{
				var stops = new GradientStopCollection { new GradientStop(Colors.Blue, 0.4f) };
				var border = new Border
				{
					Stroke = radial ? new RadialGradientBrush(stops) : new LinearGradientBrush(stops),
					StrokeShape = new RoundRectangle(),
					StrokeThickness = 8,
				};
				var handler = CreateHandler<BorderHandler>(border);
				var drawable = Assert.IsType<MauiDrawable>(handler.PlatformView.Background);
				drawable.SetBounds(0, 0, 100, 100);

				using var bitmap = ABitmap.CreateBitmap(100, 100, ABitmap.Config.Argb8888!);
				using var canvas = new ACanvas(bitmap);
				drawable.Draw(canvas);

				Assert.Equal(AColor.Blue.ToArgb(), bitmap.GetPixel(25, 2));
				Assert.Equal(AColor.Blue.ToArgb(), bitmap.GetPixel(75, 2));
				Assert.Equal(0, bitmap.GetPixel(50, 50));
			});
	}
}
