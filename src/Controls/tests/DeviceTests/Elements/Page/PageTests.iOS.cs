using System;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.PlatformConfiguration;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Page)]
	public partial class PageTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(0.5)]
		[InlineData(1.5)]
		public async Task InitialScaleUsesPageAnchor(double scale)
		{
			var page = new ContentPage
			{
				Scale = scale,
				AnchorX = 0.25,
				AnchorY = 0.75
			};

			await CreateHandlerAndAddToWindow<PageHandler>(page, handler =>
			{
				var platformView = handler.PlatformView;
				var layer = platformView.Layer;

				Assert.True(page.Width > 0);
				Assert.True(page.Height > 0);
				Assert.Equal(scale, (double)layer.Transform.M11, 5);
				Assert.Equal(scale, (double)layer.Transform.M22, 5);
				Assert.Equal(page.AnchorX, (double)layer.AnchorPoint.X, 5);
				Assert.Equal(page.AnchorY, (double)layer.AnchorPoint.Y, 5);

				var controller = Assert.IsType<PageViewController>(handler.ViewController);
				var originalBounds = platformView.Bounds;
				controller.View!.Bounds = new CGRect(0, 0, 320, 480);
				controller.ViewDidLayoutSubviews();
				platformView.LayoutIfNeeded();

				Assert.Equal(new CGRect(originalBounds.X, originalBounds.Y, 320, 480), platformView.Bounds);
				Assert.Equal(new CGPoint(160, 240), platformView.Center);
				Assert.Equal(scale, (double)layer.Transform.M11, 5);
				Assert.Equal(scale, (double)layer.Transform.M22, 5);

				page.Scale = 1;

				Assert.Equal(1, (double)layer.Transform.M11);
				Assert.Equal(1, (double)layer.Transform.M22);
			});
		}

		[Fact]
		public async Task PageWithSafeAreaAndOffCenterAnchorReturnsToOriginalPositionWhenScaleResets()
		{
			var page = new ContentPage
			{
				Scale = 0.5,
				AnchorX = 0.25,
				AnchorY = 0.75,
				SafeAreaEdges = SafeAreaEdges.None
			};

			await CreateHandlerAndAddToWindow<PageHandler>(page, handler =>
			{
				const double verticalInset = 40;
				var platformView = handler.PlatformView;
				var parent = Assert.IsAssignableFrom<UIView>(platformView.Superview);

				// Use only the injected insets, regardless of the window's native safe area.
				platformView.CellSafeAreaOverride = new SafeAreaPadding(0, 0, verticalInset, verticalInset);
				platformView.SetNeedsLayout();
				platformView.LayoutIfNeeded();
				Assert.Equal((double)platformView.Bounds.Height - 2 * verticalInset, page.Height, tolerance: 0.5);

				page.Scale = 1;

				var rendered = platformView.ConvertRectToView(platformView.Bounds, parent);
				var expected = parent.Bounds;
				Assert.Equal((double)expected.X, (double)rendered.X, tolerance: 0.5);
				Assert.Equal((double)expected.Y, (double)rendered.Y, tolerance: 0.5);
				Assert.Equal((double)expected.Width, (double)rendered.Width, tolerance: 0.5);
				Assert.Equal((double)expected.Height, (double)rendered.Height, tolerance: 0.5);
			});
		}

		void SetupBuilder()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					SetupShellHandlers(handlers);
				});
			});
		}

		[Fact("SafeAreaInset Property is Set")]
		public async Task SafeAreaInsetIsSet()
		{
			SetupBuilder();

			var page = new ContentPage { Background = Colors.Blue };

			var shell = new Shell() { CurrentItem = page };

			await CreateHandlerAndAddToWindow<IWindowHandler>(shell, async (handler) =>
			{
				var window = Assert.IsType<Window>(handler.VirtualView);
				var shellPage = Assert.IsType<Shell>(window.Page);
				await AssertEventually(() => shellPage.CurrentPage.On<iOS>().SafeAreaInsets() != Thickness.Zero,
					message: "The current page did not receive its initial safe-area insets");
				Assert.NotEqual(shellPage.CurrentPage.On<iOS>().SafeAreaInsets(), Thickness.Zero);
			});
		}

		[Theory("SafeArea behavior works with both old and new APIs")]
		[InlineData(true)] // Use new SafeArea API
		[InlineData(false)] // Use old UseSafeArea API
		public async Task SafeAreaBehaviorConsistency(bool useNewApi)
		{
			SetupBuilder();

			var page = new ContentPage { Background = Colors.Blue };

			if (useNewApi)
			{
				page.SafeAreaEdges = SafeAreaEdges.All;
			}
			else
			{
#pragma warning disable CS0618 // Type or member is obsolete
				page.On<iOS>().SetUseSafeArea(true);
#pragma warning restore CS0618 // Type or member is obsolete
			}

			var shell = new Shell() { CurrentItem = page };

			await CreateHandlerAndAddToWindow<IWindowHandler>(shell, async (handler) =>
			{
				var window = Assert.IsType<Window>(handler.VirtualView);
				var shellPage = Assert.IsType<Shell>(window.Page);
				await AssertEventually(() => shellPage.CurrentPage.On<iOS>().SafeAreaInsets() != Thickness.Zero,
					message: "The current page did not receive its initial safe-area insets");
				Assert.NotEqual(shellPage.CurrentPage.On<iOS>().SafeAreaInsets(), Thickness.Zero);
			});
		}

		//src/Compatibility/Core/tests/iOS/EmbeddingTests.cs
		[Fact(DisplayName = "Can Create Platform View From ContentPage")]
		public async Task CanCreateViewControllerFromContentPage()
		{
			var contentPage = new ContentPage { Title = "Embedded Page" };
			await contentPage.Dispatcher.DispatchAsync(async () =>
			{
				var handler = CreateHandler<PageHandler>(contentPage);
				var mauiContext = handler.MauiContext;

				await contentPage.Dispatcher.DispatchAsync(() =>
				{
					UIViewController viewController = contentPage.ToUIViewController(mauiContext);
					Assert.NotNull(viewController);
				});
			});
		}
	}
}
