using System;
using System.Threading.Tasks;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Win2D;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class GraphicsViewHandlerTests
	{
		PlatformTouchGraphicsView GetPlatformGraphicsView(GraphicsViewHandler graphicsViewHandler) =>
			graphicsViewHandler.PlatformView;

		[Fact(DisplayName = "GraphicsView releases Win2D drawing sessions after repeated drawing")]
		public async Task GraphicsViewReleasesWin2DDrawingSessionsAfterRepeatedDrawing()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var drawable = new CapturingDrawable();
				var graphicsView = new W2DGraphicsView
				{
					Width = 100,
					Height = 100,
					Drawable = drawable,
				};

				await graphicsView.AttachAndRun(
					async () =>
					{
						var canvas = await drawable.NextDraw.WaitAsync(TimeSpan.FromSeconds(5));
						Assert.Null(canvas.Session);

						for (int i = 0; i < 100; i++)
						{
							var nextDraw = drawable.PrepareNextDraw();
							graphicsView.Invalidate();
							canvas = await nextDraw.WaitAsync(TimeSpan.FromSeconds(5));

							Assert.Null(canvas.Session);
						}
					},
					MauiContext);
			});
		}

		[Fact(DisplayName = "GraphicsView removed while loading does not leak")]
		public async Task GraphicsViewRemovedWhileLoadingDoesNotLeak()
		{
			var references = await InvokeOnMainThreadAsync(async () =>
			{
				var host = new UI.Xaml.Controls.StackPanel();

				return await host.AttachAndRun(async window =>
				{
					var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					var references = AddViewsRemovedOnLoaded(host, 20, loaded);

					await loaded.Task.WaitAsync(TimeSpan.FromSeconds(5));
					// Let the late Loaded/Unloaded events of the removed views and their canvases run.
					await Task.Delay(500);

					return references;
				}, MauiContext);
			});

			await AssertionExtensions.WaitForGC(references);
		}

		static WeakReference[] AddViewsRemovedOnLoaded(UI.Xaml.Controls.Panel host, int count, TaskCompletionSource allLoaded)
		{
			var references = new WeakReference[count];
			var remaining = count;

			for (int i = 0; i < count; i++)
			{
				var graphicsView = new W2DGraphicsView { Width = 50, Height = 50 };
				graphicsView.Loaded += (sender, _) =>
				{
					host.Children.Remove((W2DGraphicsView)sender);

					if (--remaining == 0)
						allLoaded.TrySetResult();
				};

				references[i] = new WeakReference(graphicsView);
				host.Children.Add(graphicsView);
			}

			return references;
		}

		[Fact]
		public async Task GraphicsViewDrawsAgainAfterReattachment()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var host = new UI.Xaml.Controls.Grid();
				await host.AttachAndRun(async () =>
				{
					var drawable = new CapturingDrawable();
					var graphicsView = new W2DGraphicsView { Width = 100, Height = 100, Drawable = drawable };
					for (int i = 0; i < 5; i++)
					{
						var draw = drawable.PrepareNextDraw();
						var unloaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
						void OnUnloaded(object sender, UI.Xaml.RoutedEventArgs args) => unloaded.TrySetResult();
						graphicsView.Unloaded += OnUnloaded;
						host.Children.Add(graphicsView);
						await draw.WaitAsync(TimeSpan.FromSeconds(5));

						var nextDraw = drawable.PrepareNextDraw();
						graphicsView.Invalidate();
						await nextDraw.WaitAsync(TimeSpan.FromSeconds(5));

						host.Children.Remove(graphicsView);
						await unloaded.Task.WaitAsync(TimeSpan.FromSeconds(5));
						graphicsView.Unloaded -= OnUnloaded;
						Assert.False(graphicsView.IsLoaded);
					}
				}, MauiContext);
			});
		}

		sealed class CapturingDrawable : IDrawable
		{
			TaskCompletionSource<W2DCanvas> _nextDraw = CreateCompletionSource();

			public Task<W2DCanvas> NextDraw => _nextDraw.Task;

			public Task<W2DCanvas> PrepareNextDraw()
			{
				_nextDraw = CreateCompletionSource();
				return _nextDraw.Task;
			}

			public void Draw(ICanvas canvas, RectF dirtyRect)
			{
				_nextDraw.TrySetResult(Assert.IsType<W2DCanvas>(canvas));
			}

			static TaskCompletionSource<W2DCanvas> CreateCompletionSource() =>
				new(TaskCreationOptions.RunContinuationsAsynchronously);
		}
	}
}