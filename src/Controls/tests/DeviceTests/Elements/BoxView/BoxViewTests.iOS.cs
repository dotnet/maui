using System;
using System.ComponentModel;
using System.Reflection;
using System.Threading.Tasks;
using CoreAnimation;
using CoreGraphics;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class BoxViewTests
	{
		MauiShapeView GetNativeBoxView(ShapeViewHandler boxViewHandler) =>
			boxViewHandler.PlatformView;

		Task<float> GetPlatformOpacity(ShapeViewHandler handler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetNativeBoxView(handler);
				return (float)nativeView.Alpha;
			});
		}

		Task<bool> GetPlatformIsVisible(ShapeViewHandler boxViewHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetNativeBoxView(boxViewHandler);
				return !nativeView.Hidden;
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task BoxViewDrawsWhenInitiallyHiddenParentBecomesVisible(bool useBackground)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<BoxView, RecordingBoxViewHandler>();
				handlers.AddHandler<Grid, LayoutHandler>();
				handlers.AddHandler<VerticalStackLayout, LayoutHandler>();
			}));

			var boxView = new BoxView { WidthRequest = 100, HeightRequest = 50 };

			if (useBackground)
				boxView.Background = Brush.Red;
			else
				boxView.Color = Colors.Red;

			var parent = new Grid { IsVisible = false, Children = { boxView } };
			var layout = new VerticalStackLayout { WidthRequest = 200, HeightRequest = 200, Children = { parent } };

			await AttachAndRun<LayoutHandler>(layout, async _ =>
			{
				var platformView = (RecordingShapeView)GetNativeBoxView((ShapeViewHandler)boxView.Handler);

				CATransaction.Flush();
				await Task.Yield();

				parent.IsVisible = true;

				// Observe UIKit's draw pass before taking a snapshot, which can itself force drawing.
				await AssertHelpers.AssertEventually(() =>
					platformView.LastDrawBounds is CGRect bounds &&
					bounds.Width == 100 && bounds.Height == 50,
					message: $"BoxView did not draw after its parent became visible (background={useBackground}).");

				await platformView.AssertContainsColor(Colors.Red, MauiContext);
			});
		}

		[Theory]
		[InlineData(-1, true)]
		[InlineData(0, true)]
		[InlineData(1, true)]
		[InlineData(-1, false)]
		[InlineData(0, false)]
		[InlineData(1, false)]
		public async Task ChangingWidthRequestRedrawsBoxView(double initialWidth, bool useBackground)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<BoxView, RecordingBoxViewHandler>();
				handlers.AddHandler<VerticalStackLayout, LayoutHandler>();
			}));

			var boxView = new BoxView
			{
				HeightRequest = 5,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start
			};

			if (initialWidth >= 0)
				boxView.WidthRequest = initialWidth;

			if (useBackground)
				boxView.Background = Brush.Red;
			else
				boxView.Color = Colors.Red;

			var layout = new VerticalStackLayout { Children = { boxView } };

			await AttachAndRun<LayoutHandler>(layout, async _ =>
			{
				var handler = (ShapeViewHandler)boxView.Handler;
				var platformView = (RecordingShapeView)GetNativeBoxView(handler);
				await AssertHelpers.AssertEventually(() =>
					boxView.Width == Math.Max(0, initialWidth),
					message: $"BoxView did not reach initial width {initialWidth} (background={useBackground}).");

				foreach (var width in new[] { 100, 200, 100 })
				{
					var previousDrawCount = platformView.DrawCount;
					boxView.WidthRequest = width;

					await AssertHelpers.AssertEventually(() =>
						boxView.Width == width && platformView.Bounds.Width == width,
						message: $"BoxView did not reach width {width} (initial={initialWidth}, background={useBackground}).");

					// Observe UIKit's draw pass before taking a snapshot, which can itself force drawing.
					await AssertHelpers.AssertEventually(() =>
						platformView.DrawCount > previousDrawCount &&
						platformView.LastDrawBounds is CGRect bounds &&
						bounds.Width == width && bounds.Height == 5,
						message: $"BoxView did not redraw at width {width} (initial={initialWidth}, background={useBackground}).");

					await platformView.AssertContainsColor(Colors.Red, MauiContext);
				}
			});
		}

		[Theory]
		[InlineData(-1, true)]
		[InlineData(0, true)]
		[InlineData(1, true)]
		[InlineData(-1, false)]
		[InlineData(0, false)]
		[InlineData(1, false)]
		public async Task ChangingHeightRequestRedrawsBoxView(double initialHeight, bool useBackground)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<BoxView, RecordingBoxViewHandler>();
				handlers.AddHandler<VerticalStackLayout, LayoutHandler>();
			}));

			var boxView = new BoxView
			{
				WidthRequest = 5,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start
			};

			if (initialHeight >= 0)
				boxView.HeightRequest = initialHeight;

			if (useBackground)
				boxView.Background = Brush.Red;
			else
				boxView.Color = Colors.Red;

			var layout = new VerticalStackLayout { Children = { boxView } };

			await AttachAndRun<LayoutHandler>(layout, async _ =>
			{
				var handler = (ShapeViewHandler)boxView.Handler;
				var platformView = (RecordingShapeView)GetNativeBoxView(handler);
				await AssertHelpers.AssertEventually(() =>
					boxView.Height == Math.Max(0, initialHeight),
					message: $"BoxView did not reach initial height {initialHeight} (background={useBackground}).");

				foreach (var height in new[] { 100, 200, 100 })
				{
					var previousDrawCount = platformView.DrawCount;
					boxView.HeightRequest = height;

					await AssertHelpers.AssertEventually(() =>
						boxView.Height == height && platformView.Bounds.Height == height,
						message: $"BoxView did not reach height {height} (initial={initialHeight}, background={useBackground}).");

					// Observe UIKit's draw pass before taking a snapshot, which can itself force drawing.
					await AssertHelpers.AssertEventually(() =>
						platformView.DrawCount > previousDrawCount &&
						platformView.LastDrawBounds is CGRect bounds &&
						bounds.Width == 5 && bounds.Height == height,
						message: $"BoxView did not redraw at height {height} (initial={initialHeight}, background={useBackground}).");

					await platformView.AssertContainsColor(Colors.Red, MauiContext);
				}
			});
		}

		sealed class RecordingBoxViewHandler : BoxViewHandler
		{
			protected override MauiShapeView CreatePlatformView() => new RecordingShapeView();
		}

		sealed class RecordingShapeView : MauiShapeView
		{
			public CGRect? LastDrawBounds { get; private set; }
			public int DrawCount { get; private set; }

			public override void Draw(CGRect dirtyRect)
			{
				base.Draw(dirtyRect);
				LastDrawBounds = Bounds;
				DrawCount++;
			}
		}

		[Fact(DisplayName = "ShapeView Parts Keep Around")]
		public async Task ShapeViewPartsKeepAround()
		{
			var boxView = new BoxView()
			{
				HeightRequest = 100,
				WidthRequest = 200
			};

			await AttachAndRun<ShapeViewHandler>(boxView, async handler =>
			{
				var shapeView = GetNativeBoxView(handler);
				var renderer = (DirectRenderer)shapeView.Renderer;

				GC.Collect();
				GC.WaitForPendingFinalizers();
				await Task.Yield();

				GC.Collect();
				GC.WaitForPendingFinalizers();
				await Task.Yield();

				Assert.NotNull(shapeView.Renderer);
				Assert.NotNull(shapeView.Drawable);
				Assert.NotNull(renderer.Drawable);

				var flags = BindingFlags.NonPublic | BindingFlags.Instance;
				var graphicsView = renderer.GetType().GetField("_graphicsView", flags)?.GetValue(renderer) as PlatformGraphicsView;
				Assert.NotNull(graphicsView);
			});
		}
	}
}