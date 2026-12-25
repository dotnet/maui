using System.Threading.Tasks;
using AndroidX.Fragment.App;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using AView = Android.Views.View;
using MeasureSpecMode = Android.Views.MeasureSpecMode;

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

				Assert.True(page.Width > 0);
				Assert.True(page.Height > 0);
				Assert.Equal(scale, platformView.ScaleX, 5);
				Assert.Equal(scale, platformView.ScaleY, 5);
				Assert.Equal(page.AnchorX * platformView.Width, platformView.PivotX, 3);
				Assert.Equal(page.AnchorY * platformView.Height, platformView.PivotY, 3);

				page.Scale = 1;

				Assert.Equal(1f, platformView.ScaleX);
				Assert.Equal(1f, platformView.ScaleY);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task InitialScaleUsesFullPageBoundsWithNativePadding(bool clipped) =>
			InvokeOnMainThreadAsync(() =>
			{
				var page = new ContentPage
				{
					Scale = 0.5,
					AnchorX = 0.25,
					AnchorY = 0.75,
					Clip = clipped ? new RectangleGeometry { Rect = new Rect(0, 0, 100, 100) } : null
				};
				var handler = CreateHandler<PageHandler>(page);
				var platformView = handler.PlatformView;
				AView transformView = clipped ? Assert.IsType<WrapperView>(handler.ContainerView) : platformView;

				platformView.SetPadding(16, 0, 0, 32);
				const int width = 201;
				const int height = 301;
				transformView.Measure(
					AView.MeasureSpec.MakeMeasureSpec(width, MeasureSpecMode.Exactly),
					AView.MeasureSpec.MakeMeasureSpec(height, MeasureSpecMode.Exactly));
				transformView.Layout(0, 0, width, height);

				Assert.Equal(platformView.FromPixels(width - 16), page.Width, 3);
				Assert.Equal(platformView.FromPixels(height - 32), page.Height, 3);
				Assert.Equal(0.5f, transformView.ScaleX);
				Assert.Equal(0.5f, transformView.ScaleY);
				Assert.Equal(page.AnchorX * width, transformView.PivotX, 3);
				Assert.Equal(page.AnchorY * height, transformView.PivotY, 3);
			});

		//src/Compatibility/Core/tests/Android/EmbeddingTests.cs
		[Fact(DisplayName = "Can Create Platform View From ContentPage")]
		public async Task CanCreatePlatformViewFromContentPage()
		{

			var contentPage = new ContentPage { Title = "Embedded Page" };
			var handler = CreateHandler<PageHandler>(contentPage);
			var mauiContext = handler.MauiContext;

			await contentPage.Dispatcher.DispatchAsync(() =>
			{

				AView platformView = contentPage.ToPlatform(mauiContext);
				if (platformView is FragmentContainerView containerView)
				{
					var activity = mauiContext.Context as AndroidX.Fragment.App.FragmentActivity;
					var fragmentManager = activity.SupportFragmentManager;
					var fragment = fragmentManager.FindFragmentById(containerView.Id);
					Assert.NotNull(fragment);
				}
			});
		}
	}
}