using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[CollectionDefinition(nameof(TabbedPageMoreCompatibilityTests), DisableParallelization = true)]
	public sealed class TabbedPageMoreCompatibilityTestsCollection
	{
	}

	[Category(TestCategory.TabbedPage)]
	[Collection(nameof(TabbedPageMoreCompatibilityTests))]
	public class TabbedPageMoreCompatibilityTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task OverflowNavigationPageCanKeepItsNativeTabController(bool useTabbedViewHandler)
		{
			if (UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Phone)
				return;

			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<Page, PageHandler>();
				handlers.AddHandler<Toolbar, ToolbarHandler>();
				handlers.AddHandler<NavigationPage, NavigationRenderer>();
				if (useTabbedViewHandler)
					handlers.AddHandler<TabbedPage, TabbedViewHandler>();
				else
					handlers.AddHandler<TabbedPage, TabbedRenderer>();
			}));

			await InvokeOnMainThreadAsync(() =>
			{
				const string switchName = "Microsoft.Maui.RuntimeFeature.WrapiOSMoreNavigationPageControllers";
				var previous = RuntimeFeature.WrapiOSMoreNavigationPageControllers;
				var navigationPage = new NavigationPage(new ContentPage()) { Title = "Overflow" };
				var tabbedPage = new TabbedPage();
				for (var i = 1; i <= 5; i++)
					tabbedPage.Children.Add(new ContentPage { Title = $"Tab {i}" });
				tabbedPage.Children.Add(navigationPage);

				try
				{
					AppContext.SetSwitch(switchName, false);
					var handler = Assert.IsAssignableFrom<IPlatformViewHandler>(tabbedPage.ToHandler(MauiContext));
					var tabBar = Assert.IsAssignableFrom<UITabBarController>(handler.ViewController);
					var navigation = Assert.IsAssignableFrom<UINavigationController>(
						((IPlatformViewHandler)navigationPage.Handler).ViewController);

					Assert.Same(navigation, tabBar.ViewControllers[5]);
				}
				finally
				{
					AppContext.SetSwitch(switchName, previous);
					tabbedPage.DisconnectHandlers();
				}
			});
		}
	}
}
