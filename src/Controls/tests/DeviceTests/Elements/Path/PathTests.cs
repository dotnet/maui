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