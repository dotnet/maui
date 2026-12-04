using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.DeviceTests.Memory;

[Category(TestCategory.WindowOverlay)]
public class WindowOverlayTests : ControlsHandlerTestBase
{
#if WINDOWS
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task OverlayLoadsOnlyWhenItHasElements(bool addBeforeInitialize)
	{
		var window = new Window(new ContentPage());
		await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async _ =>
		{
			var diagnostics = Assert.IsAssignableFrom<WindowOverlay>(window.VisualDiagnosticsOverlay);
			var diagnosticsView = Assert.IsType<Microsoft.Maui.Graphics.Win2D.W2DGraphicsView>(diagnostics.GraphicsView);
			Assert.Null(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(diagnosticsView));
			Assert.Null(diagnosticsView.Content);

			var overlay = new WindowOverlay(window);
			var element = new OverlayElement();
			if (addBeforeInitialize)
				overlay.AddWindowElement(element);

			window.AddOverlay(overlay);
			try
			{
				var graphicsView = Assert.IsType<Microsoft.Maui.Graphics.Win2D.W2DGraphicsView>(overlay.GraphicsView);
				if (!addBeforeInitialize)
				{
					Assert.Null(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(graphicsView));
					Assert.Null(graphicsView.Content);
					overlay.AddWindowElement(element);
				}

				await AssertHelpers.AssertEventually(() => element.DrawCount > 0);
				Assert.True(graphicsView.IsLoaded);
				Assert.Equal(Microsoft.UI.Xaml.Visibility.Visible, graphicsView.Visibility);

				overlay.RemoveWindowElement(element);
				Assert.Equal(Microsoft.UI.Xaml.Visibility.Collapsed, graphicsView.Visibility);
			}
			finally
			{
				window.RemoveOverlay(overlay);
			}
		});
	}

	sealed class OverlayElement : IWindowOverlayElement
	{
		public int DrawCount { get; private set; }
		public bool Contains(Microsoft.Maui.Graphics.Point point) => false;
		public void Draw(ICanvas canvas, RectF dirtyRect) => DrawCount++;
	}
#endif

	[Fact("Does Not Leak")]
	public async Task DoesNotLeak()
	{
		WeakReference viewReference = null;

		{
			var window = new Window(new ContentPage());

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, _ =>
			{
				var overlay = new WindowOverlay(window);
				viewReference = new(overlay);
				window.AddOverlay(overlay);
#if WINDOWS
				var graphicsView = Assert.IsType<Microsoft.Maui.Graphics.Win2D.W2DGraphicsView>(overlay.GraphicsView);
				Assert.Same(overlay, graphicsView.Drawable);
#endif
				window.RemoveOverlay(overlay);
#if WINDOWS
				Assert.Null(graphicsView.Drawable);
#endif
			});
		}

		await AssertionExtensions.WaitForGC(viewReference);
	}
}
