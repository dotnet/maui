using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using Xunit;
using AGraphics = global::Android.Graphics;

namespace Microsoft.Maui.DeviceTests;

[Category(TestCategory.Graphics)]
public class BorderDrawableTests : TestBase
{
	[Fact]
	public Task GradientBackgroundReusesShaderUntilInputsChange() =>
		InvokeOnMainThreadAsync(() =>
		{
			using var bitmap = AGraphics.Bitmap.CreateBitmap(100, 40, AGraphics.Bitmap.Config.Argb8888!);
			using var canvas = new AGraphics.Canvas(bitmap);
			using var drawable = new BorderDrawable(null);
			var gradient = new LinearGradientPaintStub(Colors.Red, Colors.Blue)
			{
				StartPoint = new Point(0, 0),
				EndPoint = new Point(1, 0),
			};
			drawable.SetBounds(0, 0, 100, 40);
			drawable.SetBackground(gradient);

			var paint = Assert.IsAssignableFrom<AGraphics.Paint>(drawable.Paint);
			var initial = DrawShader();
			Assert.Same(initial, DrawShader());

			gradient.GradientStops[0].Color = Colors.Green;
			var afterColorChange = DrawShader();
			Assert.NotSame(initial, afterColorChange);
			using var otherPaint = new AGraphics.Paint();
			otherPaint.SetShader(initial);
			Assert.Same(initial, otherPaint.Shader);

			gradient.GradientStops[0].Offset = 0.25f;
			var afterOffsetChange = DrawShader();
			Assert.NotSame(afterColorChange, afterOffsetChange);

			gradient.EndPoint = new Point(0, 1);
			var afterGeometryChange = DrawShader();
			Assert.NotSame(afterOffsetChange, afterGeometryChange);

			drawable.SetBounds(0, 0, 80, 40);
			var afterResize = DrawShader();
			Assert.NotSame(afterGeometryChange, afterResize);
			Assert.Same(afterResize, DrawShader());

			drawable.SetBackground(new SolidPaint { Color = Colors.Gray });
			drawable.Draw(canvas);
			Assert.Null(paint.Shader);

			AGraphics.LinearGradient DrawShader()
			{
				drawable.Draw(canvas);
				return Assert.IsType<AGraphics.LinearGradient>(paint.Shader);
			}
		});

	[Fact]
	public Task SwitchingToSolidStrokeClearsGradient() =>
		InvokeOnMainThreadAsync(() =>
		{
			using var bitmap = AGraphics.Bitmap.CreateBitmap(100, 40, AGraphics.Bitmap.Config.Argb8888!);
			using var canvas = new AGraphics.Canvas(bitmap);
			using var drawable = new BorderDrawable(null);
			drawable.SetBounds(0, 0, 100, 40);
			drawable.SetBackground(new SolidPaint { Color = Colors.Black });
			drawable.SetBorderWidth(8);
			drawable.SetBorderBrush(new LinearGradientPaintStub(Colors.Red, Colors.Blue)
			{
				StartPoint = new Point(0, 0),
				EndPoint = new Point(1, 0),
			});

			drawable.Draw(canvas);
			Assert.NotEqual(bitmap.GetPixel(10, 4), bitmap.GetPixel(90, 4));

			drawable.SetBorderBrush(new SolidPaint { Color = Colors.Lime });
			drawable.Draw(canvas);
			Assert.Equal(AGraphics.Color.Green, bitmap.GetPixel(10, 4));
			Assert.Equal(AGraphics.Color.Green, bitmap.GetPixel(90, 4));
		});
}
