using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class PathTests
	{
		async Task AssertOverflowPixel(LayoutHandler layoutHandler, PathHandler pathHandler, Color color, int x, int y)
		{
			var wrapper = (WrapperView)pathHandler.ContainerView;
			await AssertEventually(() =>
			{
				if (pathHandler.PlatformView.Window is null)
					return false;

				layoutHandler.PlatformView.LayoutIfNeeded();
				wrapper.LayoutIfNeeded();
				var bounds = pathHandler.PlatformView.RenderingBounds!.Value;
				var nativeBounds = pathHandler.PlatformView.Bounds;
				return (double)nativeBounds.Width == bounds.Width && (double)nativeBounds.Height == bounds.Height;
			});
			pathHandler.PlatformView.Layer.DisplayIfNeeded();
			using var bitmap = await layoutHandler.PlatformView.ToBitmap(MauiContext);
			bitmap.AssertColorAtPoint(color.ToPlatform(),
				(int)Math.Round((double)wrapper.Frame.Left + x), (int)Math.Round((double)wrapper.Frame.Top + y));
		}

		[Theory]
		[InlineData(false, false, false, false)]
		[InlineData(true, false, false, false)]
		[InlineData(false, true, false, false)]
		[InlineData(true, true, false, true)]
		[InlineData(false, false, false, true)]
		[InlineData(false, false, true, false)]
		[InlineData(true, false, true, false)]
		public Task RenderTransformDrawsOutsideLayoutBounds(bool rotate, bool rightToLeft, bool clip, bool parentRightToLeft) => WithOverflowSwitch(true, async () =>
		{
			SetupBuilder();
			var path = new Path
			{
				Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString("M0,0 L100,0 100,100 0,100 Z"),
				Fill = Brush.Red,
				Stroke = null,
				FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
				Clip = clip ? new RectangleGeometry { Rect = new Rect(0, 0, 100, 100) } : null,
				RenderTransform = rotate
					? new RotateTransform { Angle = 45, CenterX = 50, CenterY = 50 }
					: new TranslateTransform { X = 50 },
			};
			var layout = new AbsoluteLayout
			{
				WidthRequest = 300, HeightRequest = 300, BackgroundColor = Colors.White,
				FlowDirection = parentRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight
			};
			layout.Add(path);
			AbsoluteLayout.SetLayoutBounds(path, new Rect(100, 100, 100, 100));

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				await AssertEventually(() => path.Handler is PathHandler { PlatformView: { Window: not null } });
				var pathHandler = (PathHandler)path.Handler;
				handler.PlatformView.LayoutIfNeeded();
				pathHandler.PlatformView.Layer.DisplayIfNeeded();
				var wrapper = (UIView)pathHandler.ContainerView ?? pathHandler.PlatformView;
				var originalLeft = (double)wrapper.Frame.Left;
				var localX = rotate ? 110 : 125;
				var x = (int)Math.Round(originalLeft + (rightToLeft ? 100 - localX : localX));
				var y = (int)Math.Round((double)wrapper.Frame.Top + 50);
				using var bitmap = await handler.PlatformView.ToBitmap(MauiContext);
				bitmap.AssertColorAtPoint(clip ? UIColor.White : UIColor.Red, x, y);
				if (clip)
				{
					bitmap.AssertColorAtPoint(UIColor.Red, (int)Math.Round(originalLeft + 90), y);
					if (rotate)
						bitmap.AssertColorAtPoint(UIColor.White, (int)Math.Round(originalLeft - 10), y);
				}
				Assert.Equal(100, ((IView)path).Frame.Width);
				Assert.Equal(100, ((IView)path).Frame.Height);

				path.RenderTransform = null;
				handler.PlatformView.LayoutIfNeeded();
				pathHandler.PlatformView.Layer.DisplayIfNeeded();
				using var clearedBitmap = await handler.PlatformView.ToBitmap(MauiContext);
				clearedBitmap.AssertColorAtPoint(UIColor.White, x, y);
				clearedBitmap.AssertColorAtPoint(UIColor.Red, (int)Math.Round(originalLeft + 25), y);
			});
		});
	}
}
