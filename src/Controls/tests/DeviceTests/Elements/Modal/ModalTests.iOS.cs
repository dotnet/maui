using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ModalTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task PresentedModalCanBecomeWindowRoot(bool nested, bool navigationPage)
		{
			SetupBuilder();
			var root = new ContentPage();
			var lowerModal = new ContentPage();
			Page promoted = navigationPage
				? new NavigationPage(new ContentPage())
				: new ContentPage();
			var upperModal = new ContentPage();
			var window = new Window(root);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				if (nested)
					await root.Navigation.PushModalAsync(lowerModal, false);

				await root.Navigation.PushModalAsync(promoted, false);
				await OnLoadedAsync(promoted);
				if (nested)
					await root.Navigation.PushModalAsync(upperModal, false);

				var promotedHandler = promoted.Handler;
				window.Page = promoted;

				Assert.Empty(window.Navigation.ModalStack);
				Assert.Same(window, promoted.Parent);
				Assert.Same(promoted, Assert.Single(((IElementController)window).LogicalChildren));
				Assert.Same(promotedHandler, promoted.Handler);
				Assert.IsNotType<ControlsModalWrapper>(((IPlatformViewHandler)promoted.Handler).ViewController.ParentViewController);

				var nextModal = new ContentPage();
				await promoted.Navigation.PushModalAsync(nextModal, false);
				await OnLoadedAsync(nextModal);
				await promoted.Navigation.PopModalAsync(false);
				Assert.Same(promotedHandler, promoted.Handler);
				Assert.Empty(window.Navigation.ModalStack);
			});
		}

		[Fact]
		public async Task ModalCanBecomeWindowRootDuringAppearing()
		{
			SetupBuilder();
			var root = new ContentPage();
			var promoted = new ContentPage();
			var window = new Window(root);
			promoted.Appearing += (_, _) => window.Page = promoted;

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				await root.Navigation.PushModalAsync(promoted, false);
				await OnLoadedAsync(promoted);

				Assert.Empty(window.Navigation.ModalStack);
				Assert.Same(window, promoted.Parent);
				Assert.Same(promoted, Assert.Single(((IElementController)window).LogicalChildren));
				Assert.IsNotType<ControlsModalWrapper>(((IPlatformViewHandler)promoted.Handler).ViewController.ParentViewController);
			});
		}

		[Theory]
		[ClassData(typeof(PageTypes))]
		public async Task PushModalUsingTransparencies(Page rootPage, Page modalPage)
		{
			SetupBuilder();

			var expected = Colors.Red;

			rootPage.BackgroundColor = expected;
			modalPage.BackgroundColor = Colors.Transparent;

			await CreateHandlerAndAddToWindow<IWindowHandler>(rootPage,
				async (handler) =>
				{
					var currentPage = rootPage.GetCurrentPage();
					await currentPage.Navigation.PushModalAsync(modalPage);
					await OnLoadedAsync(modalPage);
					Assert.Single(currentPage.Navigation.ModalStack);

					var rootView = handler.PlatformView;
					Assert.NotNull(rootView);

					var currentView = currentPage.Handler.PlatformView as UIView;
					Assert.NotNull(currentView);
					Assert.NotNull(currentView.Window);
				});
		}
	}
}
