using System;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ShapeViewHandlerTests
	{
		[Fact(DisplayName = "Shape Redraws When Resized By Its Frame")]
		public async Task ShapeRedrawsWhenResizedByItsFrame()
		{
			var shapeView = new ShapeViewStub
			{
				Shape = new RectangleShapeStub(),
				Background = new SolidPaintStub(Colors.Blue)
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				using var platformView = new MauiShapeView();
				platformView.UpdateShape(shapeView);

				await platformView.AttachAndRun(async () =>
				{
					platformView.Frame = new CGRect(0, 0, 100, 100);
					await Task.Delay(100);

					var bitmap = await platformView.ToBitmap(MauiContext);
					bitmap.AssertColorAtPoint(Colors.Blue.ToPlatform(), 50, 50);
				});
			});
		}

		MauiShapeView GetPlatformShapeView(ShapeViewHandler shapeViewHandler) =>
			shapeViewHandler.PlatformView;

		Task ValidateNativeFill(IShapeView shapeView, Color color)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				return GetPlatformShapeView(CreateHandler(shapeView)).AssertContainsColor(color, MauiContext);
			});
		}
	}
}