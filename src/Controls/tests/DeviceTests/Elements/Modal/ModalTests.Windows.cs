using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using WPanel = Microsoft.UI.Xaml.Controls.Panel;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ModalTests : ControlsHandlerTestBase
	{
		[Fact]
		public async Task RootPageCanRequestAlertWhileUnloadedBehindModal()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Window, WindowHandlerStub>();
					handlers.AddHandler<Toolbar, ToolbarHandler>();
				});
				builder.Services.AddKeyedSingleton<Func<Page, AlertArguments, Task<bool>>>(
					AlertManager.DisplayAlertServiceKey, static (_, _) => static (_, _) => Task.FromResult(true));
			});

			var root = new ContentPage();
			var window = new Window(root);
			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await OnLoadedAsync(root);
				var rootHandler = root.Handler;
				await window.Navigation.PushModalAsync(new ContentPage(), animated: false);
				try
				{
					await OnUnloadedAsync(root);
					Assert.False(root.IsLoaded);
					Assert.NotNull(rootHandler);
					Assert.Same(rootHandler, root.Handler);

					var alert = window.Page.DisplayAlertAsync("Confirm", "Close the modal?", "Yes", "No");
					Assert.True(alert.IsCompletedSuccessfully);
					Assert.True(await alert);
				}
				finally
				{
					await window.Navigation.PopModalAsync(animated: false);
				}
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task PushingPageWithBackgroundStacksAndUnStacksCorrectly(bool useColor)
		{
			SetupBuilder();

			var navPage = new NavigationPage(new ContentPage() { Content = new Label() { Text = "Root Page" } });

			await CreateHandlerAndAddToWindow<IWindowHandler>(new Window(navPage),
				async (handler) =>
				{
					var windowRootViewContainer = (WPanel)handler.PlatformView.Content;
					ContentPage backgroundColorContentPage = new ContentPage() { Content = new Label() { Text = "Modal Page" } };


					if (useColor)
						backgroundColorContentPage.BackgroundColor = Colors.Purple.WithAlpha(0.5f);
					else
						backgroundColorContentPage.Background = new SolidColorBrush(Colors.Purple.WithAlpha(0.5f));

					await navPage.CurrentPage.Navigation.PushModalAsync(backgroundColorContentPage);
					await OnLoadedAsync(backgroundColorContentPage);

					var modalRootView =
						backgroundColorContentPage.FindMauiContext().GetNavigationRootManager().RootView;
					var rootPageRootView =
						navPage.FindMauiContext().GetNavigationRootManager().RootView;

					Assert.Equal(1, windowRootViewContainer.Children.IndexOf(modalRootView));
					Assert.Equal(0, windowRootViewContainer.Children.IndexOf(rootPageRootView));

					await navPage.CurrentPage.Navigation.PopModalAsync();
					await OnUnloadedAsync(backgroundColorContentPage);

					Assert.Equal(0, windowRootViewContainer.Children.IndexOf(rootPageRootView));
					Assert.DoesNotContain(modalRootView, windowRootViewContainer.Children);
				});
		}

		[Fact]
		public async Task WindowTitleSetToModalTitleContainer()
		{
			SetupBuilder();

			var navPage = new NavigationPage(new ContentPage());
			var window = new Window(navPage) { Title = "Original Title" };

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async (handler) =>
				{
					var rootView = handler.PlatformView.Content;
					ContentPage modalPage = new ContentPage();

					var previousPageNavigationRootManager = navPage.CurrentPage
						.FindMauiContext()
						.GetNavigationRootManager();

					var previousWindowRootView = previousPageNavigationRootManager.RootView as WindowRootView;

					await navPage.CurrentPage.Navigation.PushModalAsync(modalPage);
					await OnLoadedAsync(modalPage);

					var modalNavigationRootManager = modalPage
						.FindMauiContext()
						.GetNavigationRootManager();

					var mauiWindow = (MauiWinUIWindow)handler.PlatformView;
					Assert.Equal("Original Title", mauiWindow.Title);
					Assert.Equal(modalNavigationRootManager.WindowTitle, mauiWindow.Title);

					// Ensure previous page has hidden its titlebar
					Assert.True(previousWindowRootView.AppTitleBarContainer.Visibility == UI.Xaml.Visibility.Collapsed);
					Assert.True(previousWindowRootView.NavigationViewControl?.ButtonHolderGrid.Visibility == UI.Xaml.Visibility.Collapsed);

					window.Title = "Update Title";
					Assert.Equal("Update Title", mauiWindow.Title);
					Assert.Equal(modalNavigationRootManager.WindowTitle, mauiWindow.Title);

					// Ensure titlebar is visible after popping modal
					var modalWindowRootView = modalNavigationRootManager.RootView as WindowRootView;
					Assert.True(modalWindowRootView.AppTitleBarContainer.Visibility == UI.Xaml.Visibility.Visible);
					Assert.True(modalWindowRootView.NavigationViewControl.ButtonHolderGrid.Visibility == UI.Xaml.Visibility.Visible);
				});
		}

		[Fact]
		public async Task WindowTitleIsCorrectAfterPushAndPop()
		{
			const string OriginalTitle = "Original Title";
			const string UpdatedTitle = "Updated Title";

			SetupBuilder();

			var navPage = new NavigationPage(new ContentPage());
			var window = new Window(navPage) { Title = OriginalTitle };

			await CreateHandlerAndAddToWindow(window,
				(Func<IWindowHandler, Task>)(async (handler) =>
				{
					var mauiWindow = handler.PlatformView;
					var currentPage = navPage.CurrentPage;
					var modalPage = new ContentPage();

					await currentPage.Navigation.PushModalAsync(modalPage);
					await OnLoadedAsync(modalPage);

					var currentNavigationRootManager = currentPage
						.FindMauiContext()
						.GetNavigationRootManager();
					var modalNavigationRootManager = modalPage
						.FindMauiContext()
						.GetNavigationRootManager();

					Assert.Equal(OriginalTitle, mauiWindow.Title);
					Assert.Equal(OriginalTitle, currentNavigationRootManager.WindowTitle);
					Assert.Equal(OriginalTitle, modalNavigationRootManager.WindowTitle);

					window.Title = UpdatedTitle;

					Assert.Equal(UpdatedTitle, mauiWindow.Title);
					Assert.Equal(UpdatedTitle, currentNavigationRootManager.WindowTitle);
					Assert.Equal(UpdatedTitle, modalNavigationRootManager.WindowTitle);

					await currentPage.Navigation.PopModalAsync();
					await OnUnloadedAsync(modalPage);

					Assert.Equal(UpdatedTitle, mauiWindow.Title);
					Assert.Equal(UpdatedTitle, currentNavigationRootManager.WindowTitle);
					Assert.Equal(UpdatedTitle, modalNavigationRootManager.WindowTitle);

					// Ensure titlebar is visible after popping modal
					var windowRootView = currentNavigationRootManager.RootView as WindowRootView;
					Assert.True(windowRootView.AppTitleBarContainer.Visibility == UI.Xaml.Visibility.Visible);
					Assert.True(windowRootView.NavigationViewControl.ButtonHolderGrid.Visibility == UI.Xaml.Visibility.Visible);
				}));
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task ModalPageDisablesHitTestOnUnderlyingPage(bool useColor)
		{
			SetupBuilder();

			var navPage = new NavigationPage(new ContentPage() { Content = new Label() { Text = "Root Page" } });

			await CreateHandlerAndAddToWindow<IWindowHandler>(new Window(navPage),
				async (handler) =>
				{
					ContentPage modalPage = new ContentPage() { Content = new Label() { Text = "Modal Page" } };

					if (useColor)
						modalPage.BackgroundColor = Colors.Purple.WithAlpha(0.5f);
					else
						modalPage.Background = new SolidColorBrush(Colors.Purple.WithAlpha(0.5f));

					var rootPageRootView = navPage.FindMauiContext().GetNavigationRootManager().RootView;

					await navPage.CurrentPage.Navigation.PushModalAsync(modalPage);
					await OnLoadedAsync(modalPage);

					var modalRootView = modalPage.FindMauiContext().GetNavigationRootManager().RootView;

					// The underlying page should have IsHitTestVisible disabled
					Assert.False(rootPageRootView.IsHitTestVisible,
						"Underlying page should have IsHitTestVisible=false when a modal is displayed");

					// The modal page should have IsHitTestVisible enabled
					Assert.True(modalRootView.IsHitTestVisible,
						"Modal page should have IsHitTestVisible=true");

					await navPage.CurrentPage.Navigation.PopModalAsync();
					await OnUnloadedAsync(modalPage);

					// After popping the modal, the underlying page should be interactive again
					Assert.True(rootPageRootView.IsHitTestVisible,
						"Underlying page should have IsHitTestVisible=true after modal is dismissed");
				});
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(2)]
		public async Task ModalAutomationTreeExposesOnlyTopPage(int backgroundKind)
		{
			SetupBuilder();

			int rootClicks = 0;
			int modalClicks = 0;
			var rootButton = new Button { Text = "Root automation button" };
			rootButton.Clicked += (_, _) => rootClicks++;
			var navPage = new NavigationPage(new ContentPage { Content = rootButton });
			var modalButton = new Button { Text = "First modal automation button" };
			modalButton.Clicked += (_, _) => modalClicks++;
			var modalPage = new ContentPage { Content = modalButton };
			if (backgroundKind == 1)
			{
				modalPage.BackgroundColor = Colors.Purple.WithAlpha(0.5f);
			}
			else if (backgroundKind == 2)
			{
				modalPage.Background = new SolidColorBrush(Colors.Purple.WithAlpha(0.5f));
			}

			var nestedPage = new ContentPage
			{
				BackgroundColor = Colors.Red.WithAlpha(0.5f),
				Content = new Button { Text = "Second modal automation button" }
			};

			await CreateHandlerAndAddToWindow<IWindowHandler>(new Window(navPage), async handler =>
			{
				var container = (WindowRootViewContainer)handler.PlatformView.Content;
				Microsoft.UI.Xaml.UIElement peer = container;

				var overlay = new Microsoft.UI.Xaml.Controls.Button { Content = "Overlay automation button" };
				container.AddOverlay(overlay);
				try
				{
					Assert.NotNull(FindControl(peer, rootButton.Text));
					Assert.NotNull(FindControl(peer, "Overlay automation button"));

					await navPage.CurrentPage.Navigation.PushModalAsync(modalPage);
					await OnLoadedAsync(modalPage);
					var rootView = navPage.FindMauiContext().GetNavigationRootManager().RootView;
					if (backgroundKind == 0)
					{
						Assert.DoesNotContain(rootView, container.CachedChildren);
					}
					else
					{
						Assert.Contains(rootView, container.CachedChildren);
					}
					Assert.True(FindControl(peer, rootButton.Text) is null,
						"The covered root button must not be reachable through the automation peer tree.");
					Assert.NotNull(FindControl(peer, modalButton.Text));
					Assert.NotNull(FindControl(peer, "Overlay automation button"));

					await navPage.CurrentPage.Navigation.PushModalAsync(nestedPage);
					await OnLoadedAsync(nestedPage);
					Assert.True(FindControl(peer, rootButton.Text) is null,
						"The root button must remain hidden while the nested modal is open.");
					Assert.True(FindControl(peer, modalButton.Text) is null,
						"The first modal button must not be reachable while the nested modal covers it.");
					Assert.NotNull(FindControl(peer, "Second modal automation button"));
					Assert.NotNull(FindControl(peer, "Overlay automation button"));

					await navPage.CurrentPage.Navigation.PopModalAsync();
					await OnUnloadedAsync(nestedPage);
					Assert.Null(FindControl(peer, rootButton.Text));
					var restoredModalButton = FindControl(peer, modalButton.Text);
					Assert.NotNull(restoredModalButton);
					Assert.Null(FindControl(peer, "Second modal automation button"));
					Assert.IsAssignableFrom<IInvokeProvider>(restoredModalButton.GetPattern(PatternInterface.Invoke)).Invoke();
					await AssertEventually(() => modalClicks == 1, message: "Restored modal button should be invokable");
					Assert.Equal(0, rootClicks);

					await navPage.CurrentPage.Navigation.PopModalAsync();
					await OnUnloadedAsync(modalPage);
					var restoredRootButton = FindControl(peer, rootButton.Text);
					Assert.NotNull(restoredRootButton);
					Assert.Null(FindControl(peer, modalButton.Text));
					Assert.IsAssignableFrom<IInvokeProvider>(restoredRootButton.GetPattern(PatternInterface.Invoke)).Invoke();
					await AssertEventually(() => rootClicks == 1, message: "Restored root button should be invokable");
				}
				finally
				{
					container.RemoveOverlay(overlay);
				}
			});
		}

		static AutomationPeer FindControl(Microsoft.UI.Xaml.UIElement element, string name)
		{
			var peer = FrameworkElementAutomationPeer.FromElement(element) ??
				FrameworkElementAutomationPeer.CreatePeerForElement(element);
			if (peer is not null)
			{
				return FindControl(peer, name);
			}

			for (int i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(element); i++)
			{
				if (Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(element, i) is Microsoft.UI.Xaml.UIElement child)
				{
					var result = FindControl(child, name);
					if (result is not null)
					{
						return result;
					}
				}
			}

			return null;
		}

		static AutomationPeer FindControl(AutomationPeer peer, string name)
		{
			if (peer.IsControlElement() && peer.GetName() == name)
			{
				return peer;
			}

			var children = peer.GetChildren();
			if (children is not null)
			{
				foreach (var child in children)
				{
					var result = FindControl(child, name);
					if (result is not null)
					{
						return result;
					}
				}
			}

			return null;
		}

		[Fact]
		public async Task ModalPageFocusTrapsAndRestoresCorrectly()
		{
			SetupBuilder();

			var button = new Button() { Text = "Test Button" };
			var rootPage = new ContentPage() { Content = button };
			var navPage = new NavigationPage(rootPage);

			await CreateHandlerAndAddToWindow<IWindowHandler>(new Window(navPage),
				async (handler) =>
				{
					var modalButton = new Button() { Text = "Modal Button" };
					var modalPage = new ContentPage()
					{
						Content = modalButton,
						BackgroundColor = Colors.Purple.WithAlpha(0.5f)
					};

					var container = (WindowRootViewContainer)handler.PlatformView.Content;

					// Push modal
					await navPage.CurrentPage.Navigation.PushModalAsync(modalPage);
					await OnLoadedAsync(modalPage);

					var rootPageRootView = navPage.FindMauiContext().GetNavigationRootManager().RootView;
					var modalRootView = modalPage.FindMauiContext().GetNavigationRootManager().RootView;

					// Underlying page should be non-interactive
					Assert.False(rootPageRootView.IsHitTestVisible);

					// Pop modal
					await navPage.CurrentPage.Navigation.PopModalAsync();
					await OnUnloadedAsync(modalPage);

					// After pop, the root page should be fully interactive
					Assert.True(rootPageRootView.IsHitTestVisible,
						"Root page should be hit-test visible after modal pop");

					// The root page should still be in the visual tree
					Assert.Contains(rootPageRootView, container.CachedChildren);

					// The modal should be removed
					Assert.DoesNotContain(modalRootView, container.CachedChildren);
				});
		}

		// In full-screen mode, the NavigationRootManager constructor unconditionally reserves 32px
		// for the title bar. ModalNavigationManager must suppress this for modal pages.
		[Fact]
		public async Task ModalPageInFullScreenModeHasNoTitleBarReservation()
		{
			SetupBuilder();

			var navPage = new NavigationPage(new ContentPage());
			var window = new Window(navPage);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async (handler) =>
				{
					var platformWindow = handler.PlatformView;
					var appWindow = platformWindow.GetAppWindow();

					appWindow.SetPresenter(AppWindowPresenterKind.FullScreen);

					try
					{
						var modalPage = new ContentPage { BackgroundColor = Colors.Red };
						await navPage.CurrentPage.Navigation.PushModalAsync(modalPage);
						await OnLoadedAsync(modalPage);

						var modalWindowRootView = modalPage
							.FindMauiContext()
							.GetNavigationRootManager()
							.RootView as WindowRootView;

						Assert.NotNull(modalWindowRootView);

						// In full-screen mode, the modal must NOT reserve any space for the title bar.
						// Before the fix this was 32px, causing both a visual gap and an unclickable area.
						Assert.Equal(0d, modalWindowRootView.WindowTitleBarContentControlMinHeight);

						await navPage.CurrentPage.Navigation.PopModalAsync();
						await OnUnloadedAsync(modalPage);
					}
					finally
					{
						// Restore windowed mode so subsequent tests are not affected.
						appWindow.SetPresenter(AppWindowPresenterKind.Default);
					}
				});
		}

		// The full-screen fix must not suppress the title bar reservation in windowed mode.
		[Fact]
		public async Task ModalPageInWindowedModeRetainsTitleBarState()
		{
			SetupBuilder();

			var navPage = new NavigationPage(new ContentPage());
			var window = new Window(navPage);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async (handler) =>
				{
					var modalPage = new ContentPage { BackgroundColor = Colors.Red };
					await navPage.CurrentPage.Navigation.PushModalAsync(modalPage);
					await OnLoadedAsync(modalPage);

					var modalWindowRootView = modalPage
						.FindMauiContext()
						.GetNavigationRootManager()
						.RootView as WindowRootView;

					Assert.NotNull(modalWindowRootView);

					// In windowed mode, the modal's title bar container must remain visible.
					// The fix must not affect this path.
					Assert.Equal(
						UI.Xaml.Visibility.Visible,
						modalWindowRootView.AppTitleBarContainer?.Visibility);

					await navPage.CurrentPage.Navigation.PopModalAsync();
					await OnUnloadedAsync(modalPage);
				});
		}

		// Verifies that the AppWindow.Changed subscription fires and updates the modal's
		// title bar reservation when the presenter changes while a modal is already visible.
		[Fact]
		public async Task ModalTitleBarUpdatesWhenPresenterChangesWhileModalIsVisible()
		{
			SetupBuilder();

			var navPage = new NavigationPage(new ContentPage());
			var window = new Window(navPage);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async (handler) =>
				{
					var platformWindow = handler.PlatformView;
					var appWindow = platformWindow.GetAppWindow();

					// Push a modal while the window is in windowed mode.
					var modalPage = new ContentPage { BackgroundColor = Colors.Red };
					await navPage.CurrentPage.Navigation.PushModalAsync(modalPage);
					await OnLoadedAsync(modalPage);

					var modalWindowRootView = modalPage
						.FindMauiContext()
						.GetNavigationRootManager()
						.RootView as WindowRootView;

					Assert.NotNull(modalWindowRootView);

					// In windowed mode the modal must reserve space for the title bar.
					Assert.True(
						modalWindowRootView.WindowTitleBarContentControlMinHeight > 0,
						"Modal should reserve title bar space in windowed mode");

					try
					{
						// Switch to full-screen while the modal is already visible.
						// This exercises the AppWindow.Changed subscription path added by the fix.
						appWindow.SetPresenter(AppWindowPresenterKind.FullScreen);

						// Wait deterministically for the AppWindow.Changed event to propagate and
						// the DispatcherQueue.TryEnqueue callback to update WindowTitleBarContentControlMinHeight.
						await AssertEventually(
							() => modalWindowRootView.WindowTitleBarContentControlMinHeight == 0d,
							timeout: 2000,
							message: "Modal should clear title bar space after switching to full-screen");

						// Restore windowed mode while the modal is still open.
						appWindow.SetPresenter(AppWindowPresenterKind.Default);

						// Wait deterministically for the AppWindow.Changed event to propagate and
						// the DispatcherQueue.TryEnqueue callback to restore WindowTitleBarContentControlMinHeight.
						await AssertEventually(
							() => modalWindowRootView.WindowTitleBarContentControlMinHeight > 0,
							timeout: 2000,
							message: "Modal should restore title bar space when returning to windowed mode");
					}
					finally
					{
						appWindow.SetPresenter(AppWindowPresenterKind.Default);
						await navPage.CurrentPage.Navigation.PopModalAsync();
						await OnUnloadedAsync(modalPage);
					}
				});
		}

		[Fact]
		public async Task NestedModalPagesMaintainHitTestVisibilityAndFocusTrap()
		{
			SetupBuilder();

			var button = new Button() { Text = "Root Button" };
			var rootPage = new ContentPage() { Content = button };
			var navPage = new NavigationPage(rootPage);

			await CreateHandlerAndAddToWindow<IWindowHandler>(new Window(navPage),
				async (handler) =>
				{
					var modalButtonA = new Button() { Text = "Modal A Button" };
					var modalPageA = new ContentPage()
					{
						Content = modalButtonA,
						BackgroundColor = Colors.Green.WithAlpha(0.5f)
					};

					var modalButtonB = new Button() { Text = "Modal B Button" };
					var modalPageB = new ContentPage()
					{
						Content = modalButtonB,
						BackgroundColor = Colors.Red.WithAlpha(0.5f)
					};

					var container = (WindowRootViewContainer)handler.PlatformView.Content;

					// Push first modal (A)
					await navPage.CurrentPage.Navigation.PushModalAsync(modalPageA);
					await OnLoadedAsync(modalPageA);

					var rootPageRootView = navPage.FindMauiContext().GetNavigationRootManager().RootView;
					var modalARootView = modalPageA.FindMauiContext().GetNavigationRootManager().RootView;

					// Underlying root page should be non-interactive while modal A is showing
					Assert.False(rootPageRootView.IsHitTestVisible);
					Assert.Contains(modalARootView, container.CachedChildren);

					// Push second modal (B) on top of A
					await navPage.CurrentPage.Navigation.PushModalAsync(modalPageB);
					await OnLoadedAsync(modalPageB);

					var modalBRootView = modalPageB.FindMauiContext().GetNavigationRootManager().RootView;

					// Root should still be non-interactive with topmost modal B showing
					Assert.False(rootPageRootView.IsHitTestVisible);
					Assert.Contains(modalBRootView, container.CachedChildren);

					// Pop topmost modal (B)
					await navPage.CurrentPage.Navigation.PopModalAsync();
					await OnUnloadedAsync(modalPageB);

					// After popping B, modal A is still visible, so the root page
					// should remain non-interactive (focus trap still active)
					Assert.False(rootPageRootView.IsHitTestVisible);
					Assert.Contains(modalARootView, container.CachedChildren);
					Assert.DoesNotContain(modalBRootView, container.CachedChildren);

					// Now pop modal A
					await navPage.CurrentPage.Navigation.PopModalAsync();
					await OnUnloadedAsync(modalPageA);

					// After popping the last modal, the root page should be interactive again
					Assert.True(rootPageRootView.IsHitTestVisible,
						"Root page should be hit-test visible after all modals are popped");

					// The root page should still be in the visual tree
					Assert.Contains(rootPageRootView, container.CachedChildren);

					// Modal A should now be removed from the visual tree
					Assert.DoesNotContain(modalARootView, container.CachedChildren);
				});
		}
	}
}
