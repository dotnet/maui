using System.Threading.Tasks;
using AndroidX.Fragment.App;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using AView = Android.Views.View;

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
				AnchorY = 0.75,
				Content = new Label { Text = "Scaled content" }
			};

			await CreateHandlerAndAddToWindow<PageHandler>(page, handler =>
			{
				var platformView = handler.PlatformView;

				Assert.True(page.Width > 0);
				Assert.True(page.Height > 0);
				Assert.Equal(scale, platformView.ScaleX, 5);
				Assert.Equal(scale, platformView.ScaleY, 5);
				Assert.Equal(platformView.ToPixels(page.AnchorX * page.Width), platformView.PivotX, 3);
				Assert.Equal(platformView.ToPixels(page.AnchorY * page.Height), platformView.PivotY, 3);

				page.Scale = 1;

				Assert.Equal(1f, platformView.ScaleX);
				Assert.Equal(1f, platformView.ScaleY);
			});
		}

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