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
		protected override void RegisterNavigationPageHandler(IMauiHandlersCollection handlers) =>
			handlers.AddHandler(typeof(NavigationPage), typeof(NavigationViewHandler));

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
			});
		}
	}
}
