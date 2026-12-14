using System;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	/// <summary>
	/// Reuses every NavigationPageTests fact/theory under NavigationViewHandler instead of the
	/// base class's NavigationRenderer. Same pattern as ShellHandlerSubclasses.Android.cs.
	/// TabbedPage stays on TabbedRenderer here; its handler migration is out of scope.
	/// </summary>
	[Category(TestCategory.NavigationPage)]
	[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
	[Trait(RendererHandlerVariant.NavigationViewVariantTraitName, RendererHandlerVariant.NavigationViewHandler)] // See RendererHandlerVariant.cs
	public class NavigationPageNavigationHandlerTests : NavigationPageTests
	{
		protected override void RegisterNavigationPageHandlers(IMauiHandlersCollection handlers)
		{
			handlers.AddHandler(typeof(Toolbar), typeof(ToolbarHandler));
			handlers.AddHandler(typeof(NavigationPage), typeof(NavigationViewHandler));
			handlers.AddHandler(typeof(TabbedPage), typeof(TabbedRenderer));
		}

		[Fact]
		public async Task RemovingRootDuringNativePopKeepsRemainingPage()
		{
			SetupBuilder();
			var root = new ContentPage();
			var detail = new ContentPage();
			var navPage = new NavigationPage(root);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				await OnNavigatedToAsync(root);
				await navPage.PushAsync(detail).WaitAsync(TimeSpan.FromSeconds(5));
				var navController = (UINavigationController)((IPlatformViewHandler)navPage.Handler).ViewController;
				var rootController = navController.ViewControllers[0];
				var rootHandler = root.Handler;
				var navDelegate = navController.Delegate;

				// Deliver DidShow explicitly after the managed request to model the transition boundary.
				navController.Delegate = null!;
				try
				{
					Assert.NotNull(navController.PopViewController(animated: false));
					Assert.Same(detail, navPage.CurrentPage);
					navPage.Navigation.RemovePage(root);
					navDelegate.DidShowViewController(navController, rootController, false);

					Assert.Null(navPage.CurrentNavigationTask);
					Assert.Same(root, Assert.Single(navPage.Navigation.NavigationStack));
					Assert.Same(root, navPage.CurrentPage);
					Assert.Same(root, navPage.RootPage);
					Assert.Same(rootController, Assert.Single(navController.ViewControllers));
					Assert.NotNull(rootHandler);
					Assert.Same(rootHandler, root.Handler);
					Assert.Null(detail.Parent);
				}
				finally
				{
					navController.Delegate = navDelegate;
				}
			});
		}
	}
}
