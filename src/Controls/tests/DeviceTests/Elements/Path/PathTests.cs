#if ANDROID || IOS || MACCATALYST
using System;
using System.Threading.Tasks;
#endif
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
#if ANDROID || IOS || MACCATALYST
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
#endif

namespace Microsoft.Maui.DeviceTests
{
#if ANDROID || IOS || MACCATALYST
	[CollectionDefinition(nameof(PathTests), DisableParallelization = true)]
	public class PathTestsCollection { }

	[Collection(nameof(PathTests))]
#endif
	[Category(TestCategory.Path)]
	public partial class PathTests : ControlsHandlerTestBase
	{
#if ANDROID || IOS || MACCATALYST
		static async Task WithOverflowSwitch(bool enabled, Func<Task> test)
		{
			AppContext.TryGetSwitch(PathHandler.RenderTransformOverflowSwitch, out var previous);
			AppContext.SetSwitch(PathHandler.RenderTransformOverflowSwitch, enabled);
			try
			{
				await test();
			}
			finally
			{
				AppContext.SetSwitch(PathHandler.RenderTransformOverflowSwitch, previous);
			}
		}

		[Fact]
		public Task RenderTransformKeepsNativeShapeViewWithoutOptIn() => WithOverflowSwitch(false, async () =>
		{
			SetupBuilder();
			var path = new Path { RenderTransform = new TranslateTransform { X = 10 } };
			await CreateHandlerAndAddToWindow<PathHandler>(path, handler =>
			{
				Assert.False(handler.HasContainer);
				Assert.Same(handler.PlatformView, handler.ToPlatform());
				return Task.CompletedTask;
			});
		});

		[Fact]
		public Task IdentityRenderTransformKeepsNativeShapeViewWithOptIn() => WithOverflowSwitch(true, async () =>
		{
			SetupBuilder();
			var path = new Path { RenderTransform = new MatrixTransform { Matrix = Matrix.Identity } };
			await CreateHandlerAndAddToWindow<PathHandler>(path, handler =>
			{
				Assert.False(handler.HasContainer);
				Assert.Same(handler.PlatformView, handler.ToPlatform());
				return Task.CompletedTask;
			});
		});

		[Fact]
		public Task RenderTransformContainerChangesPreserveOpacity() => WithOverflowSwitch(true, async () =>
		{
			SetupBuilder();
			var transform = new TranslateTransform { X = 50 };
			var path = new Path
			{
				Data = new RectangleGeometry { Rect = new Rect(0, 0, 100, 100) },
				Fill = Brush.Red,
				RenderTransform = transform,
			};
			await CreateHandlerAndAddToWindow<LayoutHandler>(CreateOverflowLayout(path), _ =>
			{
				var pathHandler = Assert.IsType<PathHandler>(path.Handler);
				Assert.True(pathHandler.HasContainer);

				path.Opacity = 0.5;
				Assert.NotNull(pathHandler.ContainerView);
				Assert.Equal(0.5, (double)pathHandler.ContainerView.Alpha);
				Assert.Equal(1d, (double)pathHandler.PlatformView.Alpha);

				path.RenderTransform = null;
				Assert.False(pathHandler.HasContainer);
				Assert.Equal(0.5, (double)pathHandler.PlatformView.Alpha);

				path.RenderTransform = transform;
				Assert.True(pathHandler.HasContainer);
				Assert.NotNull(pathHandler.ContainerView);
				Assert.Equal(0.5, (double)pathHandler.ContainerView.Alpha);
				Assert.Equal(1d, (double)pathHandler.PlatformView.Alpha);
				return Task.CompletedTask;
			});
		});

		[Fact]
		public Task ChangingAspectResizesAndCachesTransformedRenderingSurface() => WithOverflowSwitch(true, async () =>
		{
			SetupBuilder();
			var geometry = new CountingGeometry();
			var path = new Path
			{
				Data = geometry,
				Aspect = Stretch.None,
				Fill = Brush.Red,
				Stroke = null,
				RenderTransform = new TranslateTransform { Y = 50 },
			};
			var layout = new AbsoluteLayout { WidthRequest = 300, HeightRequest = 300 };
			layout.Add(path);
			AbsoluteLayout.SetLayoutBounds(path, new Rect(100, 100, 100, 100));

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				await AssertEventually(() => path.Handler?.PlatformView is MauiShapeView { RenderingBounds: { Bottom: 100 } });
				var pathHandler = (PathHandler)path.Handler;
				var frame = ((IView)path).Frame;
				var priorCount = geometry.AppendCount;
				path.Aspect = Stretch.Fill;
				Assert.True(pathHandler.PlatformView.RenderingBounds is { Bottom: 150 });
				Assert.Equal(priorCount + 1, geometry.AppendCount);

				pathHandler.PlatformArrange(frame);
				pathHandler.PlatformArrange(frame);
				Assert.Equal(priorCount + 1, geometry.AppendCount);
			});
		});

		[Fact]
		public Task ChangingAttachedRenderTransformResizesAndRedrawsRenderingSurface() => WithOverflowSwitch(true, async () =>
		{
			SetupBuilder();
			var transform = new TranslateTransform { X = 50 };
			var path = new Path
			{
				Data = new RectangleGeometry { Rect = new Rect(0, 0, 100, 100) },
				Aspect = Stretch.None,
				Fill = Brush.Red,
				Stroke = null,
				RenderTransform = transform,
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(CreateOverflowLayout(path), async handler =>
			{
				await AssertEventually(() => path.Handler?.PlatformView is MauiShapeView { RenderingBounds: { Right: 150 } });
				var pathHandler = (PathHandler)path.Handler;
				await AssertOverflowPixel(handler, pathHandler, Colors.Red, 75, 50);
				await AssertOverflowPixel(handler, pathHandler, Colors.White, 175, 50);
				Assert.Equal(OverflowLayoutBounds, ((IView)path).Frame);

				transform.X = 100;
				await AssertEventually(() => pathHandler.PlatformView.RenderingBounds is { Right: 200 });
				await AssertOverflowPixel(handler, pathHandler, Colors.Red, 175, 50);
				await AssertOverflowPixel(handler, pathHandler, Colors.White, 75, 50);
				Assert.Equal(OverflowLayoutBounds, ((IView)path).Frame);

				path.RenderTransform = new TranslateTransform { X = 25 };
				await AssertEventually(() => pathHandler.PlatformView.RenderingBounds is { Right: 125 });
				await AssertOverflowPixel(handler, pathHandler, Colors.White, 175, 50);
				await AssertOverflowPixel(handler, pathHandler, Colors.Red, 75, 50);
				Assert.Equal(OverflowLayoutBounds, ((IView)path).Frame);
			});
		});

		[Fact]
		public Task ChangingDataResizesAndRedrawsTransformedRenderingSurface() => WithOverflowSwitch(true, async () =>
		{
			SetupBuilder();
			var transform = new TranslateTransform { X = 50 };
			var path = new Path
			{
				Data = new RectangleGeometry { Rect = new Rect(0, 0, 60, 60) },
				Aspect = Stretch.None,
				Fill = Brush.Red,
				Stroke = null,
				RenderTransform = transform,
			};
			var layout = CreateOverflowLayout(path);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				await AssertEventually(() => path.Handler?.PlatformView is MauiShapeView { RenderingBounds: { Right: 110 } });
				var pathHandler = (PathHandler)path.Handler;
				await AssertOverflowPixel(handler, pathHandler, Colors.White, 125, 30);
				Assert.Equal(OverflowLayoutBounds, ((IView)path).Frame);

				var topRight = new LineSegment { Point = new Point(90, 0) };
				var bottomRight = new LineSegment { Point = new Point(90, 60) };
				path.Data = new PathGeometry(new PathFigureCollection
				{
					new PathFigure
					{
						IsClosed = true,
						Segments = new PathSegmentCollection
						{
							topRight, bottomRight, new LineSegment { Point = new Point(0, 60) }
						}
					}
				});
				await AssertEventually(() => pathHandler.PlatformView.RenderingBounds is { Right: 140 });
				Assert.Equal(OverflowLayoutBounds, ((IView)path).Frame);
				Assert.Equal(Stretch.None, path.Aspect);
				Assert.Same(transform, path.RenderTransform);
				await AssertOverflowPixel(handler, pathHandler, Colors.Red, 125, 30);
				await AssertOverflowPixel(handler, pathHandler, Colors.White, 145, 30);

				topRight.Point = new Point(100, 0);
				bottomRight.Point = new Point(100, 60);
				await AssertEventually(() => pathHandler.PlatformView.RenderingBounds is { Right: 150 });
				await AssertOverflowPixel(handler, pathHandler, Colors.Red, 145, 30);
				Assert.Equal(OverflowLayoutBounds, ((IView)path).Frame);
				Assert.Equal(Stretch.None, path.Aspect);
				Assert.Same(transform, path.RenderTransform);
			});
		});

		[Fact]
		public Task ChangingStrokeResizesAndRedrawsTransformedRenderingSurface() => WithOverflowSwitch(true, async () =>
		{
			SetupBuilder();
			var path = new Path
			{
				Data = new RectangleGeometry { Rect = new Rect(0, 20, 70, 40) },
				Aspect = Stretch.None,
				Fill = Brush.Red,
				Stroke = Brush.Blue,
				StrokeThickness = 4,
				StrokeLineJoin = PenLineJoin.Miter,
				StrokeMiterLimit = 1,
				RenderTransform = new TranslateTransform { X = 50 },
			};
			var layout = CreateOverflowLayout(path);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				await AssertEventually(() => path.Handler?.PlatformView is MauiShapeView { RenderingBounds: { Right: 126 } });
				var pathHandler = (PathHandler)path.Handler;
				await AssertOverflowPixel(handler, pathHandler, Colors.White, 133, 40);
				Assert.Equal(OverflowLayoutBounds, ((IView)path).Frame);

				path.StrokeThickness = 16;
				await AssertEventually(() => pathHandler.PlatformView.RenderingBounds is { Right: 144 });
				await AssertOverflowPixel(handler, pathHandler, Colors.Blue, 133, 40);
				// This pixel is inside the miter corner but outside the bevel.
				await AssertOverflowPixel(handler, pathHandler, Colors.White, 134, 14);

				path.StrokeMiterLimit = 3;
				await AssertEventually(() => pathHandler.PlatformView.RenderingBounds is { Right: 176, Top: -28 });
				await AssertOverflowPixel(handler, pathHandler, Colors.Blue, 134, 14);
				Assert.Equal(OverflowLayoutBounds, ((IView)path).Frame);
			});
		});

		static readonly Rect OverflowLayoutBounds = new Rect(100, 100, 100, 100);

		static AbsoluteLayout CreateOverflowLayout(Path path)
		{
			var layout = new AbsoluteLayout
			{
				WidthRequest = 300,
				HeightRequest = 300,
				BackgroundColor = Colors.White,
				SafeAreaEdges = SafeAreaEdges.None,
			};
			layout.Add(path);
			AbsoluteLayout.SetLayoutBounds(path, OverflowLayoutBounds);
			return layout;
		}

		sealed class CountingGeometry : Geometry
		{
			public int AppendCount { get; private set; }

			public override void AppendPath(PathF path)
			{
				AppendCount++;
				path.AppendRectangle(new RectF(0, 0, 100, 50));
			}
		}
#endif

		void SetupBuilder()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<StackLayout, LayoutHandler>();
					handlers.AddHandler<AbsoluteLayout, LayoutHandler>();
					handlers.AddHandler<Button, ButtonHandler>();
					handlers.AddHandler<Path, PathHandler>();
				});
			});
		}
	}
}