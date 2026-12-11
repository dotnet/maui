using System;
using System.Threading.Tasks;
using Android.Graphics;
using Android.Views;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using AView = Android.Views.View;
using Rect = Android.Graphics.Rect;

namespace Microsoft.Maui.DeviceTests
{
	public partial class BorderTests
	{
		[Theory(DisplayName = "Rounded Border clips transformed or elevated content on the render thread")]
		[InlineData("none", false)]
		[InlineData("scale", false)]
		[InlineData("rotate", false)]
		[InlineData("translate", false)]
		[InlineData("elevation", false)]
		[InlineData("none", true)]
		[InlineData("scale", true)]
		[InlineData("rotate", true)]
		[InlineData("translate", true)]
		[InlineData("elevation", true)]
		public async Task RoundedBorderClipsTransformedContent(string transform, bool stroked)
		{
			SetupBuilder();

			var content = new Grid { BackgroundColor = Colors.Red };
			switch (transform)
			{
				case "scale":
					content.Scale = 1.5;
					break;
				case "rotate":
					content.Rotation = 45;
					content.Scale = 1.5;
					break;
				case "translate":
					content.TranslationX = -20;
					content.TranslationY = -20;
					break;
			}

			var border = new Border
			{
				WidthRequest = 200,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				StrokeShape = new RoundRectangle { CornerRadius = 60 },
				Stroke = stroked ? Colors.Green : null,
				StrokeThickness = stroked ? 4 : 0,
				Content = content,
			};

			var page = new ContentPage
			{
				BackgroundColor = Colors.Blue,
				Content = new Grid { border },
			};

			await CreateHandlerAndAddToWindow<IWindowHandler>(page, async _ =>
			{
				var platformBorder = (AView)border.Handler.PlatformView;
				if (transform == "elevation")
				{
					var platformContent = (AView)content.Handler.PlatformView;
					platformContent.Elevation = 20;
					platformContent.TranslationZ = 20;
				}

				var bitmap = await CaptureFromWindow(platformBorder);

				// Well outside the rounded corner (radius 60) but inside the Border's bounds
				var density = platformBorder.Context.GetDisplayDensity();
				int inset = (int)(6 * density);
				foreach (var (x, y) in new[] {
					(inset, inset),
					(bitmap.Width - 1 - inset, inset),
					(inset, bitmap.Height - 1 - inset),
					(bitmap.Width - 1 - inset, bitmap.Height - 1 - inset) })
				{
					var color = new global::Android.Graphics.Color(bitmap.GetPixel(x, y));
					Assert.True(color.R < 128 && color.B > 128,
						$"Expected the page background at ({x},{y}) outside the rounded corner, but got R={color.R} G={color.G} B={color.B}");
				}
			});
		}

		[Theory(DisplayName = "Border keeps an app-set LayerType when its clip changes")]
		[InlineData(LayerType.Software)]
		[InlineData(LayerType.Hardware)]
		public async Task BorderKeepsAppSetLayerType(LayerType layerType)
		{
			SetupBuilder();

			var border = new Border
			{
				WidthRequest = 100,
				HeightRequest = 100,
				StrokeShape = new RoundRectangle { CornerRadius = 10 },
				Background = Colors.Red,
				Content = new Label { Text = "LayerType" },
			};

			await CreateHandlerAndAddToWindow<IWindowHandler>(border, async _ =>
			{
				var platformBorder = (AView)border.Handler.PlatformView;
				platformBorder.SetLayerType(layerType, null);

				// Mixed corner radii build the clip path in .NET, then uniform radii go back to the native shape
				border.StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(10, 20, 30, 40) };
				await Task.Yield();
				Assert.Equal(layerType, platformBorder.LayerType);

				border.StrokeShape = new RoundRectangle { CornerRadius = 10 };
				await Task.Yield();
				Assert.Equal(layerType, platformBorder.LayerType);

				// A translucent shadow wrapper groups the Border into a layer, then releases it
				border.Shadow = new Shadow { Brush = Colors.Black, Radius = 4, Offset = new Microsoft.Maui.Graphics.Point(2, 2) };
				border.Opacity = 0.5;
				await Task.Yield();
				Assert.Equal(layerType, platformBorder.LayerType);

				border.Opacity = 1;
				await Task.Yield();
				Assert.Equal(layerType, platformBorder.LayerType);
			});
		}

		static async Task<Bitmap> CaptureFromWindow(AView view)
		{
			// Let the view draw on the render thread; a software canvas (view.Draw) would always use the clip path
			for (int i = 0; i < 10 && (!view.IsLaidOut || view.Width == 0); i++)
				await Task.Delay(50);
			await Task.Delay(500);

			var activity = view.Context.GetActivity();
			var location = new int[2];
			view.GetLocationInWindow(location);
			var bitmap = Bitmap.CreateBitmap(view.Width, view.Height, Bitmap.Config.Argb8888);
			var listener = new PixelCopyListener();
			PixelCopy.Request(activity.Window, new Rect(location[0], location[1], location[0] + view.Width, location[1] + view.Height),
				bitmap, listener, new global::Android.OS.Handler(global::Android.OS.Looper.MainLooper));
			var result = await listener.Result.Task;
			Assert.True(result == (int)PixelCopyResult.Success, $"PixelCopy failed: {result}");
			return bitmap;
		}

		sealed class PixelCopyListener : Java.Lang.Object, PixelCopy.IOnPixelCopyFinishedListener
		{
			public TaskCompletionSource<int> Result { get; } = new();

			public void OnPixelCopyFinished(int copyResult) => Result.TrySetResult(copyResult);
		}
	}
}
