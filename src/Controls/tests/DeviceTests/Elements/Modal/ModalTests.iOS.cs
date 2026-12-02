using System.Collections.Generic;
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

		[Fact]
		public async Task ModalCanBecomeWindowRootWhileHandlerIsCreated()
		{
			SetupBuilder();
			var root = new ContentPage();
			var promoted = new ContentPage();
			var window = new Window(root);
			promoted.HandlerChanged += (_, _) =>
			{
				if (promoted.Handler is not null && window.Page != promoted)
					window.Page = promoted;
			};

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				await root.Navigation.PushModalAsync(promoted, false);
				await OnLoadedAsync(promoted);

				Assert.Empty(window.Navigation.ModalStack);
				Assert.Same(promoted, Assert.Single(((IElementController)window).LogicalChildren));
				Assert.IsNotType<ControlsModalWrapper>(((IPlatformViewHandler)promoted.Handler).ViewController.ParentViewController);

				var nextModal = new ContentPage();
				await promoted.Navigation.PushModalAsync(nextModal, false);
				await OnLoadedAsync(nextModal);
				await promoted.Navigation.PopModalAsync(false);
				Assert.Empty(window.Navigation.ModalStack);
			});
		}

		[Fact]
		public async Task ModalCanBecomeWindowRootWhilePresenting()
		{
			SetupBuilder();
			var root = new ContentPage();
			var promoted = new ContentPage();
			var window = new Window(root);
			var pushedModals = new List<Page>();
			window.ModalPushed += (_, e) => pushedModals.Add(e.Modal);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				var pushTask = root.Navigation.PushModalAsync(promoted, true);
				window.Page = promoted;
				await pushTask;
				await OnLoadedAsync(promoted);

				Assert.Empty(pushedModals);
				Assert.Empty(window.Navigation.ModalStack);
				Assert.Same(promoted, Assert.Single(((IElementController)window).LogicalChildren));
				Assert.IsNotType<ControlsModalWrapper>(((IPlatformViewHandler)promoted.Handler).ViewController.ParentViewController);

				var nextModal = new ContentPage();
				await promoted.Navigation.PushModalAsync(nextModal, false);
				await OnLoadedAsync(nextModal);
				await promoted.Navigation.PopModalAsync(false);
				Assert.Empty(window.Navigation.ModalStack);
			});
		}

		[Fact]
		public async Task QueuedModalsAreDetachedWhenOneBecomesWindowRoot()
		{
			SetupBuilder();
			var root = new ContentPage();
			var lowerModal = new ContentPage();
			var promoted = new ContentPage();
			var upperModal = new ContentPage();
			var window = new Window(root);

			// The window has no handler yet, so these pushes stay queued.
			await root.Navigation.PushModalAsync(lowerModal, false);
			await root.Navigation.PushModalAsync(promoted, false);
			await root.Navigation.PushModalAsync(upperModal, false);
			window.Page = promoted;

			Assert.Empty(window.Navigation.ModalStack);
			Assert.Null(lowerModal.Parent);
			Assert.Null(upperModal.Parent);
			Assert.Same(promoted, Assert.Single(((IElementController)window).LogicalChildren));

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(promoted);
				Assert.Empty(window.Navigation.ModalStack);
				Assert.Null(lowerModal.Handler);
				Assert.Null(upperModal.Handler);
			});
		}

		[Fact]
		public async Task UpperModalDisappearsWhenLowerModalBecomesWindowRoot()
		{
			SetupBuilder();
			var root = new ContentPage();
			var promoted = new ContentPage();
			var upperModal = new ContentPage();
			var window = new Window(root);
			int appearing = 0, disappearing = 0;
			upperModal.Appearing += (_, _) => appearing++;
			upperModal.Disappearing += (_, _) => disappearing++;

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				await root.Navigation.PushModalAsync(promoted, false);
				await OnLoadedAsync(promoted);
				await root.Navigation.PushModalAsync(upperModal, false);
				await OnLoadedAsync(upperModal);
				Assert.Equal(1, appearing);

				window.Page = promoted;
				Assert.Equal(1, disappearing);

				await promoted.Navigation.PushModalAsync(upperModal, false);
				await OnLoadedAsync(upperModal);
				Assert.Equal(2, appearing);
				await promoted.Navigation.PopModalAsync(false);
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
