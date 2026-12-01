using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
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
		public async Task NavigatedToRedirectKeepsNonAnimatedPushOrder()
		{
			SetupBuilder();
			var root = new ContentPage();
			var first = new ContentPage();
			var second = new ContentPage();
			var navigation = new NavigationPage(root);
			var timeout = TimeSpan.FromSeconds(5);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async _ =>
			{
				await OnNavigatedToAsync(root, timeout);

				Task redirect = null;
				var events = new List<string>();
				var pushedPages = new List<Page>();
				first.Loaded += (_, _) => events.Add("Loaded");
				first.NavigatedTo += (_, _) =>
				{
					events.Add("NavigatedTo");
					redirect = navigation.PushAsync(second, false);
				};
				navigation.Pushed += (_, args) => pushedPages.Add(args.Page);

				await navigation.PushAsync(first, false).WaitAsync(timeout);
				Assert.NotNull(redirect);
				await redirect.WaitAsync(timeout);

				Assert.Equal(new[] { "Loaded", "NavigatedTo" }, events);
				Assert.Equal(new Page[] { second, first }, pushedPages);
				Assert.Same(second, navigation.CurrentPage);
			});
		}

	}
}
