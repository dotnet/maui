using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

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
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task SelectingUnwrappedNavigationPageFromMoreUpdatesCurrentPage(
			bool useTabbedViewHandler, bool useNavigationViewHandler)
		{
			if (UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Phone)
				return;

			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<Page, PageHandler>();
				handlers.AddHandler<Toolbar, ToolbarHandler>();
				if (useNavigationViewHandler)
					handlers.AddHandler<NavigationPage, NavigationViewHandler>();
				else
					handlers.AddHandler<NavigationPage, NavigationRenderer>();
				if (useTabbedViewHandler)
					handlers.AddHandler<TabbedPage, TabbedViewHandler>();
				else
					handlers.AddHandler<TabbedPage, TabbedRenderer>();
			}));

			var navigationPage = new NavigationPage(new ContentPage()) { Title = "Overflow" };
			var tabbedPage = new TabbedPage();
			for (var i = 1; i <= 5; i++)
				tabbedPage.Children.Add(new ContentPage { Title = $"Tab {i}" });
			tabbedPage.Children.Add(navigationPage);
			var navigatedTo = 0;
			navigationPage.NavigatedTo += (_, _) => navigatedTo++;

			const string switchName = "Microsoft.Maui.RuntimeFeature.WrapiOSMoreNavigationPageControllers";
			var previous = RuntimeFeature.WrapiOSMoreNavigationPageControllers;
			try
			{
				AppContext.SetSwitch(switchName, false);
				await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabbedPage), async _ =>
				{
					var handler = Assert.IsAssignableFrom<IPlatformViewHandler>(tabbedPage.Handler);
					var tabBar = Assert.IsAssignableFrom<UITabBarController>(handler.ViewController);
					IPlatformViewHandler navigationHandler = useNavigationViewHandler
						? Assert.IsType<NavigationViewHandler>(navigationPage.Handler)
						: Assert.IsType<NavigationRenderer>(navigationPage.Handler);
					var navigation = Assert.IsAssignableFrom<UINavigationController>(navigationHandler.ViewController);

					Assert.Same(navigation, tabBar.ViewControllers[5]);
					Assert.Same(tabbedPage.Children[0], tabbedPage.CurrentPage);
					Assert.Equal(0, navigatedTo);

					await TabbedPageTests.SelectNativeMoreRowAsync(tabBar, 1);

					await AssertEventually(() => tabbedPage.CurrentPage == navigationPage && navigatedTo > 0,
						message: "The native More row did not select the overflow NavigationPage and raise NavigatedTo.");
					Assert.Equal(1, navigatedTo);
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}
	}
}
