using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	// Forces every FlyoutPageTests test method to exercise NavigationViewHandler instead of the
	// default NavigationRenderer, so all FlyoutPage tests run against both the NavigationPage
	// renderer and handler on iOS/MacCatalyst. See RendererHandlerVariant.cs.
	[Category(TestCategory.FlyoutPage)]
	[Trait(RendererHandlerVariant.NavigationViewVariantTraitName, RendererHandlerVariant.NavigationViewHandler)] // See RendererHandlerVariant.cs
	public class FlyoutPageNavigationHandlerTests : FlyoutPageTests
	{
		readonly DelayedFlyoutImageService _imageService = new();

		protected override MauiAppBuilder ConfigureBuilder(MauiAppBuilder builder) =>
			base.ConfigureBuilder(builder).ConfigureImageSources(services =>
				services.AddService<DelayedFlyoutImageSource>(_ => _imageService));

		protected override void RegisterNavigationPageHandler(IMauiHandlersCollection handlers) =>
			handlers.AddHandler(typeof(NavigationPage), typeof(NavigationViewHandler));

		[Fact]
		public async Task PendingFlyoutIconDoesNotReplaceBackButtonAfterRootInsertion()
		{
			SetupBuilder();
			var page = new ContentPage { Title = "Detail" };
			var navigation = new NavigationPage(page);
			var flyout = new FlyoutPage
			{
				Detail = navigation,
				Flyout = new ContentPage { Title = "Flyout", IconImageSource = new DelayedFlyoutImageSource() },
				FlyoutLayoutBehavior = FlyoutLayoutBehavior.Popover
			};

			await CreateHandlerAndAddToWindow<IElementHandler>(flyout, async _ =>
			{
				var controller = Assert.IsAssignableFrom<UINavigationController>(
					Assert.IsAssignableFrom<IPlatformViewHandler>(navigation.Handler).ViewController);
				await _imageService.Started.WaitAsync(TimeSpan.FromSeconds(5));
				var top = Assert.IsAssignableFrom<UIViewController>(controller.TopViewController);

				navigation.Navigation.InsertPageBefore(new ContentPage(), page);
				await AssertHelpers.AssertEventually(() => controller.ViewControllers.Length == 2);
				Assert.Same(top, controller.TopViewController);
				Assert.Null(top.NavigationItem.LeftBarButtonItem);

				_imageService.Complete();
				// Give any posted LoadImage continuation a turn on the UI thread.
				await Task.Yield();
				Assert.Null(top.NavigationItem.LeftBarButtonItem);
			});
		}

		sealed class DelayedFlyoutImageSource : ImageSource
		{
		}

		sealed class DelayedFlyoutImageService : IImageSourceService<DelayedFlyoutImageSource>
		{
			readonly TaskCompletionSource<bool> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
			readonly TaskCompletionSource<IImageSourceServiceResult<UIImage>> _result = new();

			public Task Started => _started.Task;

			public Task<IImageSourceServiceResult<UIImage>> GetImageAsync(
				IImageSource imageSource, float scale = 1, CancellationToken cancellationToken = default)
			{
				_started.TrySetResult(true);
				return _result.Task;
			}

			public void Complete() => _result.SetResult(null);
		}

		[Fact]
		public async Task FlyoutToolbarButtonUsesSemanticProperties()
		{
			SetupBuilder();
			var navigation = new NavigationPage(new ContentPage { Title = "Detail" });
			var flyout = new FlyoutPage
			{
				Detail = navigation,
				Flyout = new ContentPage { Title = "Flyout" },
				FlyoutLayoutBehavior = FlyoutLayoutBehavior.Popover
			};
			SemanticProperties.SetDescription(flyout, "Open menu");
			SemanticProperties.SetHint(flyout, "Shows available pages");

			await CreateHandlerAndAddToWindow<IElementHandler>(flyout, async _ =>
			{
				var controller = Assert.IsAssignableFrom<UINavigationController>(
					Assert.IsAssignableFrom<IPlatformViewHandler>(navigation.Handler).ViewController);
				await AssertHelpers.AssertEventually(() => controller.TopViewController?.NavigationItem.LeftBarButtonItem is not null);
				var button = Assert.IsType<UIBarButtonItem>(controller.TopViewController?.NavigationItem.LeftBarButtonItem);
				Assert.Equal("Open menu", button.AccessibilityLabel);
				Assert.Equal("Shows available pages", button.AccessibilityHint);

				flyout.SetValue(AutomationProperties.LegacyNameProperty, "Legacy menu");
				flyout.SetValue(AutomationProperties.LegacyHelpTextProperty, "Legacy hint");
				Assert.Equal("Legacy menu", button.AccessibilityLabel);
				Assert.Equal("Legacy hint", button.AccessibilityHint);

				SemanticProperties.SetDescription(flyout, "Updated menu");
				SemanticProperties.SetHint(flyout, "Updated hint");
				flyout.ClearValue(AutomationProperties.LegacyNameProperty);
				flyout.ClearValue(AutomationProperties.LegacyHelpTextProperty);
				Assert.Equal("Updated menu", button.AccessibilityLabel);
				Assert.Equal("Updated hint", button.AccessibilityHint);

				flyout.ClearValue(SemanticProperties.DescriptionProperty);
				flyout.ClearValue(SemanticProperties.HintProperty);
				Assert.NotEqual("Updated menu", button.AccessibilityLabel);
				Assert.NotEqual("Updated hint", button.AccessibilityHint);

				button.AccessibilityHint = "Replacement actions";
				await Task.Run(() => flyout.SetValue(AutomationProperties.LegacyNameProperty, "Account menu"));
				await AssertHelpers.AssertEventually(() => button.AccessibilityLabel == "Account menu");
				Assert.Equal("Replacement actions", button.AccessibilityHint);
			});
		}
	}
}
