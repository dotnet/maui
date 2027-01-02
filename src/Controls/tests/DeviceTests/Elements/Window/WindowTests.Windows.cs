using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Win2D;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Microsoft.UI.Windowing;
using Windows.UI;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using WPanel = Microsoft.UI.Xaml.Controls.Panel;

namespace Microsoft.Maui.DeviceTests
{
	public partial class WindowTests : ControlsHandlerTestBase
	{
		[Fact]
		public async Task NativeTitleBarDoesNotReserveACustomTitleBarRow()
		{
			SetupBuilder();
			await CreateHandlerAndAddToWindow<IWindowHandler>(new NavigationPage(new ContentPage()), async handler =>
			{
				var appWindow = handler.PlatformView.GetAppWindow();
				var root = GetWindowRootView(handler);
				Assert.True(root.AppTitleBarActualHeight > 0);
				appWindow.TitleBar.ExtendsContentIntoTitleBar = false;
				await AssertEventually(() => root.WindowTitleBarContentControlVisibility == Microsoft.UI.Xaml.Visibility.Collapsed &&
					root.WindowTitleBarContentControlMinHeight == 0 && GetPlatformToolbar(handler).GetLocationOnScreen()?.Y == 0,
					message: "The native title bar must not leave a second custom title bar row.");
				appWindow.TitleBar.ExtendsContentIntoTitleBar = true;
				await AssertEventually(() => root.AppTitleBarActualHeight > 0,
					message: "Returning to a custom title bar must restore its row.");
			});
		}

		[Fact]
		public async Task ResizingKeepsAnAppHiddenTitleBarHidden()
		{
			SetupBuilder();
			await CreateHandlerAndAddToWindow<IWindowHandler>(new NavigationPage(new ContentPage()), async handler =>
			{
				var appWindow = handler.PlatformView.GetAppWindow();
				if (appWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized } presenter)
					presenter.Restore();

				var root = GetWindowRootView(handler);
				var rootManager = handler.MauiContext.GetNavigationRootManager();
				rootManager.SetTitleBarVisibility(false);
				Assert.Equal(Microsoft.UI.Xaml.Visibility.Collapsed, root.WindowTitleBarContentControlVisibility);

				var resized = new TaskCompletionSource();
				void OnSizeChanged(object sender, Microsoft.UI.Xaml.WindowSizeChangedEventArgs e) => resized.TrySetResult();
				handler.PlatformView.SizeChanged += OnSizeChanged;
				var size = appWindow.Size;
				try
				{
					appWindow.Resize(new global::Windows.Graphics.SizeInt32(size.Width - 100, size.Height - 100));
					await resized.Task.WaitAsync(TimeSpan.FromSeconds(5));
					await Task.Yield();
					Assert.Equal(Microsoft.UI.Xaml.Visibility.Collapsed, root.WindowTitleBarContentControlVisibility);
				}
				finally
				{
					handler.PlatformView.SizeChanged -= OnSizeChanged;
					appWindow.Resize(size);
					rootManager.SetTitleBarVisibility(true);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NativeAttachmentDisposesItsWindowScope(bool actionThrows)
		{
			SetupBuilder();
			MauiContext windowContext = null;
			var page = new ContentPage();
			var navigationPage = new NavigationPage(page);
			var window = new Window(navigationPage);
			var destroyingRaised = false;
			var handlerConnectedDuringDestroying = false;
			var scopeAliveDuringDestroying = false;
			window.Destroying += (_, _) =>
			{
				destroyingRaised = true;
				handlerConnectedDuringDestroying = window.Handler is not null;
				scopeAliveDuringDestroying = windowContext is not null && !windowContext.IsWindowScopeDisposed;
			};
			var run = CreateHandlerAndAddToWindow<IWindowHandler>(window, handler =>
			{
				windowContext = Assert.IsType<MauiContext>(handler.MauiContext);
				Assert.False(windowContext.IsWindowScopeDisposed);
				Assert.NotNull(navigationPage.Handler);
				Assert.NotNull(page.Handler);
				if (actionThrows)
					throw new InvalidOperationException("Window attachment failure");
				return Task.CompletedTask;
			});

			if (actionThrows)
				await Assert.ThrowsAsync<InvalidOperationException>(() => run);
			else
				await run;

			Assert.True(windowContext.IsWindowScopeDisposed);
			Assert.True(destroyingRaised);
			Assert.True(handlerConnectedDuringDestroying);
			Assert.True(scopeAliveDuringDestroying);
			Assert.Null(navigationPage.Handler);
			Assert.Null(page.Handler);
		}

		[Fact(DisplayName = "Swapping MainPage doesn't Crash")]
		public async Task SwappingMainPageDoesntCrash()
		{
			SetupBuilder();

			var mainPage = new ContentPage
			{
				BackgroundColor = Colors.Red
			};

			var secondaryPage = new ContentPage
			{
				BackgroundColor = Colors.Green
			};

			await CreateHandlerAndAddToWindow<IWindowHandler>(mainPage, (handler) =>
			{
				var mainWindow = handler.VirtualView as Window;

				mainWindow.Page = secondaryPage;
				Assert.Equal(mainWindow.Page, secondaryPage);

				mainWindow.Page = mainPage;
				// Without exceptions, the test has passed.
				Assert.Equal(mainWindow.Page, mainPage);

				Assert.NotNull(mainWindow.Page);
			});
		}

#if TESTS_FAILS_ON_WINDOWS // For more information, see: https://github.com/dotnet/maui/issues/38055
		[Fact(DisplayName = "MauiWinUIWindow doesn't leak")]
		public async Task MauiWinUIWindowDoesntLeak()
		{
			List<WeakReference> weakReferences = new();

			SetupBuilder();

			var mainPage = new NavigationPage(new ContentPage());

			await CreateHandlerAndAddToWindow<IWindowHandler>(mainPage, async (handler) =>
			{
				for (int i = 0; i < 3; i++)
				{
					var window = new MauiWinUIWindow();
					weakReferences.Add(new WeakReference(window));

					window.Activate();
					await Task.Delay(100);
					window.Close();
				}

				// Use the standard WaitForGC pattern which tries up to 40 GC cycles with Task.Yield
				// This is the same approach used by all other memory leak tests in the repo
				await AssertionExtensions.WaitForGC(weakReferences.ToArray());
			});
		}
#endif

		[Fact]
		public async Task AdornerLayerAdded()
		{
			SetupBuilder();

			var mainPage = new NavigationPage(new ContentPage());

			await CreateHandlerAndAddToWindow<IWindowHandler>(mainPage, (handler) =>
			{
				var windowRootViewContainer = (WPanel)handler.PlatformView.Content;
				var overlayView =
					windowRootViewContainer
						.Children
						.OfType<W2DGraphicsView>()
						.SingleOrDefault();

				Assert.NotNull(overlayView);
				Assert.Equal(overlayView, windowRootViewContainer.Children.Last());
				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Swapping Root Page Removes Previous Page from WindowRootViewContainer")]
		public async Task SwappingRootPageRemovesPreviousPageFromWindowRootViewContainer()
		{
			SetupBuilder();

			var mainPage = new Shell() { CurrentItem = new ContentPage() };
			var swappedInMainPage = new NavigationPage(new ContentPage());

			await CreateHandlerAndAddToWindow<IWindowHandler>(mainPage, async (handler) =>
			{
				var windowRootViewContainer = (WPanel)handler.PlatformView.Content;
				var countBeforePageSwap = windowRootViewContainer.Children.Count;

				var mainPageRootView =
					mainPage.FindMauiContext().GetNavigationRootManager().RootView;

				(handler.VirtualView as Window).Page = swappedInMainPage;
				await OnNavigatedToAsync(swappedInMainPage.CurrentPage);
				await OnFrameSetToNotEmpty(swappedInMainPage.CurrentPage);

				var countAfterPageSwap = windowRootViewContainer.Children.Count;
				Assert.Equal(countBeforePageSwap, countAfterPageSwap);
			});
		}

		[Fact]
		public async Task HeaderCorrectlyOffsetFromAppTitleBar()
		{
			SetupBuilder();

			var mainPage = new NavigationPage(new ContentPage()
			{
				Title = "title",
				ToolbarItems =
				{
					new ToolbarItem()
					{
						Text = "Item"
					}
				}
			});

			await CreateHandlerAndAddToWindow<IWindowHandler>(mainPage, async (handler) =>
			{
				var mauiToolBar = GetPlatformToolbar(handler);

				Assert.NotNull(mauiToolBar);
				await AssertEventually(() => mauiToolBar.GetLocationOnScreen().Value.Y > 0);

				var position = mauiToolBar.GetLocationOnScreen();
				var appTitleBarHeight = GetWindowRootView(handler).AppTitleBarActualHeight;

				Assert.True(appTitleBarHeight > 0);
				Assert.True(Math.Abs(position.Value.Y - appTitleBarHeight) < 1);
			});
		}

		[Fact]
		public async Task WindowsBoundsWhenMaximized()
		{
			SetupBuilder();
			var mainPage = new NavigationPage(new ContentPage());

			await CreateHandlerAndAddToWindow<IWindowHandler>(mainPage, async (handler) =>
			{
				var appWindowPlatform = handler.PlatformView.GetAppWindow();
				Assert.NotNull(appWindowPlatform?.Presenter);
				var presenter = Assert.IsType<OverlappedPresenter>(appWindowPlatform.Presenter);

				// maximize window
				presenter.Maximize();
				var appWindow = handler.PlatformView.GetWindow();
				Assert.NotNull(appWindow);

				// Compute work-area reference values before polling so the same values
				// are used for both the wait predicate and the final assertions.
				// Compare against the monitor's work area. This correctly handles negative
				// coordinates when the window is on a monitor positioned left of or above
				// the primary display, and catches regressions beyond a simple > 0 check.
				var displayArea = DisplayArea.GetFromWindowId(appWindowPlatform.Id, DisplayAreaFallback.Nearest);
				var workArea = displayArea.WorkArea;
				var density = handler.PlatformView.GetDisplayDensity();

				// Wait until the MAUI frame reflects the maximized work-area bounds.
				// Waiting only for Height > 0 is insufficient: that condition is already true
				// before Maximize() is called, so on slow machines the assertions below would
				// execute against the pre-maximized frame and become flaky.
				await AssertEventually(() =>
					Math.Abs(appWindow.Width - workArea.Width / density) < 2 &&
					Math.Abs(appWindow.Height - workArea.Height / density) < 2);

				Assert.True(Math.Abs(appWindow.X - workArea.X / density) < 2,
					$"X should be near work area X ({workArea.X / density:F2}) but was {appWindow.X}");
				Assert.True(Math.Abs(appWindow.Y - workArea.Y / density) < 2,
					$"Y should be near work area Y ({workArea.Y / density:F2}) but was {appWindow.Y}");
				Assert.True(Math.Abs(appWindow.Width - workArea.Width / density) < 2,
					$"Width should match work area width ({workArea.Width / density:F2}) but was {appWindow.Width}");
				Assert.True(Math.Abs(appWindow.Height - workArea.Height / density) < 2,
					$"Height should match work area height ({workArea.Height / density:F2}) but was {appWindow.Height}");
			});
		}

		[Fact]
		public async Task WindowsYAndHeightCorrectWhenClosingMaximizedWindow()
		{
			SetupBuilder();
			var mainPage = new NavigationPage(new ContentPage());

			double destroyingY = double.NaN;
			double destroyingHeight = double.NaN;
			double expectedY = double.NaN;
			double expectedHeight = double.NaN;

			await CreateHandlerAndAddToWindow<IWindowHandler>(mainPage, async (handler) =>
			{
				var window = handler.VirtualView as Window;
				Assert.NotNull(window);

				var appWindowPlatform = handler.PlatformView.GetAppWindow();
				Assert.NotNull(appWindowPlatform?.Presenter);
				var presenter = Assert.IsType<OverlappedPresenter>(appWindowPlatform.Presenter);

				// Capture the frame values at destroy time so we can verify them after cleanup
				window.Destroying += (s, e) =>
				{
					destroyingY = window.Y;
					destroyingHeight = window.Height;
				};

				// Capture the expected work-area bounds before waiting for the maximized frame,
				// so the same reference values are used for both the wait predicate and the
				// post-cleanup assertions.
				var displayArea = DisplayArea.GetFromWindowId(appWindowPlatform.Id, DisplayAreaFallback.Nearest);
				var workArea = displayArea.WorkArea;
				var density = handler.PlatformView.GetDisplayDensity();
				expectedY = workArea.Y / density;
				expectedHeight = workArea.Height / density;

				// Maximize the window and wait until the MAUI frame reflects the maximized bounds.
				// Waiting only for Height > 0 is insufficient: that condition is already true
				// before Maximize() is called, so on slow machines the captured values at
				// Destroying time could come from the pre-maximized frame.
				// Do not assert window.Y == 0: on monitors positioned above the primary display
				// Y is legitimately negative.
				presenter.Maximize();
				await AssertEventually(() =>
					Math.Abs(window.Height - expectedHeight) < 2 &&
					Math.Abs(window.Y - expectedY) < 2);
			});

			// The window is destroyed during CreateHandlerAndAddToWindow cleanup.
			// Assert that the bounds reported at Destroying time match the monitor work area,
			// using the same < 2 tolerance as WindowsBoundsWhenMaximized.  This catches
			// regressions where Y or Height is off by ~8 pixels when closing a maximized window.
			Assert.False(double.IsNaN(destroyingHeight), "Window.Destroying event was not raised");
			Assert.True(Math.Abs(destroyingY - expectedY) < 2,
				$"Y should be near work area Y ({expectedY:F2}) when closing a maximized window, but was {destroyingY}");
			Assert.True(Math.Abs(destroyingHeight - expectedHeight) < 2,
				$"Height should match work area height ({expectedHeight:F2}) when closing a maximized window, but was {destroyingHeight}");
		}

		[Fact]
		public async Task ToggleFullscreenTitleBarWorks()
		{
			SetupBuilder();

			var mainPage = new NavigationPage(new ContentPage()
			{
				Title = "title",
				ToolbarItems =
				{
					new ToolbarItem()
					{
						Text = "Item"
					}
				}
			});

			await CreateHandlerAndAddToWindow<IWindowHandler>(mainPage, async (handler) =>
			{
				var mauiToolBar = GetPlatformToolbar(handler);
				var presenter = handler.PlatformView.GetAppWindow()?.Presenter as OverlappedPresenter;
				var rootView = GetWindowRootView(handler);
				var defaultTitleBarHeight = rootView.AppTitleBarActualHeight;
				Assert.True(defaultTitleBarHeight > 0);
				Assert.True(mauiToolBar.GetLocationOnScreen().Value.Y == 32);

				// Disable titlebar, maximize the window
				presenter.SetBorderAndTitleBar(false, false);
				presenter.Maximize();

				// Wait for maximize animation to finish
				await AssertEventually(() => mauiToolBar.GetLocationOnScreen().Value.Y == 0);

				// Now restore the window
				presenter.SetBorderAndTitleBar(true, true);
				presenter.Restore();

				await AssertEventually(() => mauiToolBar.GetLocationOnScreen().Value.Y == 32);
			});
		}

		[Theory]
		[ClassData(typeof(WindowPageSwapTestCases))]
		public async Task HeaderCorrectlyOffsetsWhenSwappingMainPage(WindowPageSwapTestCase swapOrder)
		{
			SetupBuilder();

			var firstRootPage = swapOrder.GetNextPageType();
			var window = new Window(firstRootPage);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async (handler) =>
			{
				await OnLoadedAsync(swapOrder.Page);
				while (!swapOrder.IsFinished())
				{
					var nextRootPage = swapOrder.GetNextPageType();
					window.Page = nextRootPage;

					try
					{
						await OnLoadedAsync(swapOrder.Page);

						if (nextRootPage is NavigationPage || nextRootPage is Shell)
						{
							var mauiToolBar = GetPlatformToolbar(handler);

							Assert.NotNull(mauiToolBar);
							await AssertEventually(() => mauiToolBar.GetLocationOnScreen().Value.Y > 0);

							var position = mauiToolBar.GetLocationOnScreen();
							var appTitleBarHeight = GetWindowRootView(handler).AppTitleBarActualHeight;

							Assert.True(appTitleBarHeight > 0);
							Assert.True(Math.Abs(position.Value.Y - appTitleBarHeight) < 1);
						}
					}
					catch (Exception exc)
					{
						throw new Exception($"Failed to swap to {nextRootPage}", exc);
					}
				}
			});
		}

		[Theory]
		[ClassData(typeof(WindowPageSwapTestCases))]
		public async Task TitlebarWorksWhenSwitchingPage(WindowPageSwapTestCase swapOrder)
		{
			SetupBuilder();

			var firstRootPage = swapOrder.GetNextPageType();
			var window = new Window(firstRootPage)
			{
				TitleBar = new TitleBar()
				{
					Title = "Hello World",
					BackgroundColor = Colors.CornflowerBlue
				}
			};

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async (handler) =>
			{
				await OnLoadedAsync(swapOrder.Page);
				while (!swapOrder.IsFinished())
				{
					var nextRootPage = swapOrder.GetNextPageType();
					window.Page = nextRootPage;

					try
					{
						await OnLoadedAsync(swapOrder.Page);

						var navView = GetWindowRootView(handler);
						Assert.NotNull(navView.TitleBar);
					}
					catch (Exception exc)
					{
						throw new Exception($"Failed to swap to {nextRootPage}", exc);
					}
				}
			});
		}

		[Fact]
		public async Task DefaultTitleBarTracksValuesAfterCustomTitleBarIsRemoved()
		{
			SetupBuilder();
			var window = new Window(new ContentPage());

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async handler =>
			{
				var root = GetWindowRootView(handler);
				await AssertDefaultTitleBar("Before custom", Microsoft.UI.Colors.Red, 12);

				var custom = new TitleBar { Title = "Custom" };
				window.TitleBar = custom;
				await AssertEventually(() => custom.Handler?.PlatformView is Microsoft.UI.Xaml.FrameworkElement { IsLoaded: true } native &&
					ReferenceEquals(root.AppTitleBarContentControl?.Content, native));
				window.TitleBar = null;
				await AssertDefaultTitleBar("After custom", Microsoft.UI.Colors.Blue, 24);

				async Task AssertDefaultTitleBar(string title, global::Windows.UI.Color color, double inset)
				{
					await AssertEventually(() => root.AppTitle is { IsLoaded: true } &&
						root.AppTitleBar is Microsoft.UI.Xaml.Controls.Grid { Name: "DefaultAppTitleBar" });
					var grid = Assert.IsType<Microsoft.UI.Xaml.Controls.Grid>(root.AppTitleBar);
					var text = Assert.IsType<Microsoft.UI.Xaml.Controls.TextBlock>(grid.FindName("AppTitle"));
					var margin = new Microsoft.UI.Xaml.Thickness(inset, 0, 0, 0);
					window.Title = title;
					root.WindowTitleForeground = new Microsoft.UI.Xaml.Media.SolidColorBrush(color);
					root.WindowTitleMargin = margin;
					await AssertEventually(() => text.Text == title &&
						text.Foreground is Microsoft.UI.Xaml.Media.SolidColorBrush brush && brush.Color == color &&
						grid.Margin.Equals(margin));
				}
			});
		}

		[Theory]
		[InlineData("CustomTitleBar", "MauiAppTitleBarContainerTemplateDefault", false)]
		[InlineData("DefaultAppTitleBar", "CustomTitleBarContainer", true)]
		public Task NativeTitleBarOnlyUpdatesFrameworkParts(string gridName, string containerTag, bool updatesGrid) =>
			InvokeOnMainThreadAsync(async () =>
			{
				SetupBuilder();
				var root = new WindowRootView
				{
					Template = (Microsoft.UI.Xaml.Controls.ControlTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load($"""
						<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
							xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
							xmlns:maui="using:Microsoft.Maui.Platform"
							TargetType="maui:WindowRootView">
							<Grid x:Name="AppTitleBarContainer">
								<ContentControl x:Name="AppTitleBarContentControl" Tag="{containerTag}" Content="Title">
									<ContentControl.ContentTemplate>
										<DataTemplate>
											<Grid x:Name="{gridName}">
												<Image x:Name="AppFontIcon" />
												<TextBlock x:Name="AppTitle" />
											</Grid>
										</DataTemplate>
									</ContentControl.ContentTemplate>
								</ContentControl>
							</Grid>
						</ControlTemplate>
						""")
				};

				await root.AttachAndRun(async () =>
				{
					await AssertEventually(() => root.AppTitle is { IsLoaded: true } &&
						root.AppTitleBar is Microsoft.UI.Xaml.Controls.Grid { IsLoaded: true });
					var grid = Assert.IsType<Microsoft.UI.Xaml.Controls.Grid>(root.AppTitleBar);
					var text = Assert.IsType<Microsoft.UI.Xaml.Controls.TextBlock>(grid.FindName("AppTitle"));
					var icon = Assert.IsType<Microsoft.UI.Xaml.Controls.Image>(grid.FindName("AppFontIcon"));
					var initialForeground = text.Foreground;
					var foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Blue);
					root.WindowTitleIconVisibility = Microsoft.UI.Xaml.Visibility.Visible;

					root.WindowTitle = "Updated title";
					root.WindowTitleForeground = foreground;
					root.WindowTitleMargin = new Microsoft.UI.Xaml.Thickness(7);
					root.WindowTitleBarContentControlMinHeight = 51;
					root.WindowTitleBarContentControlVisibility = Microsoft.UI.Xaml.Visibility.Collapsed;
					root.WindowTitleIconVisibility = Microsoft.UI.Xaml.Visibility.Collapsed;

					Assert.Equal(updatesGrid ? "Updated title" : string.Empty, text.Text);
					Assert.Same(updatesGrid ? foreground : initialForeground, text.Foreground);
					Assert.Equal(new Microsoft.UI.Xaml.Thickness(updatesGrid ? 7 : 0), grid.Margin);
					Assert.Equal(updatesGrid ? 0d : 51d, root.AppTitleBarContentControl.MinHeight);
					Assert.Equal(updatesGrid ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed,
						root.AppTitleBarContentControl.Visibility);
					Assert.Equal(updatesGrid ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible,
						icon.Visibility);
				}, MauiContext);
			});

		[Fact]
		public async Task UpdatingWindowTitleBarPreservesNativeLiterals()
		{
			SetupBuilder();
			var window = new Window(new ContentPage());
			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async handler =>
			{
				var root = GetWindowRootView(handler);
				await AssertEventually(() => root.AppTitle is { IsLoaded: true });
				var text = root.AppTitle;
				var foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Red);
				text.ClearValue(Microsoft.UI.Xaml.Controls.TextBlock.ForegroundProperty);
				text.Foreground = foreground;

				window.Title = "Updated title";

				Assert.Equal("Updated title", text.Text);
				Assert.Same(foreground, text.Foreground);

				text.ClearValue(Microsoft.UI.Xaml.Controls.TextBlock.TextProperty);
				text.Text = "Updated title";
				var mappedForeground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Blue);
				root.WindowTitleForeground = mappedForeground;
				window.Title = "Updated again";
				root.WindowTitleBarContentControlMinHeight = 51;
				Assert.Equal("Updated title", text.Text);
				Assert.Same(foreground, text.Foreground);
			});
		}

		[Fact]
		public async Task UpdatingWindowTitleBarLayoutPreservesNativeLiterals()
		{
			SetupBuilder();
			var window = new Window(new ContentPage());
			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async handler =>
			{
				var root = GetWindowRootView(handler);
				await AssertEventually(() => root.AppTitle is { IsLoaded: true } &&
					root.AppTitleBar is Microsoft.UI.Xaml.Controls.Grid { IsLoaded: true });
				var control = Assert.IsType<Microsoft.UI.Xaml.Controls.ContentControl>(root.AppTitleBarContentControl);
				var grid = Assert.IsType<Microsoft.UI.Xaml.Controls.Grid>(root.AppTitleBar);
				var icon = Assert.IsType<Microsoft.UI.Xaml.Controls.Image>(grid.FindName("AppFontIcon"));
				var visibilityProperty = Microsoft.UI.Xaml.UIElement.VisibilityProperty;
				var visible = Microsoft.UI.Xaml.Visibility.Visible;
				var collapsed = Microsoft.UI.Xaml.Visibility.Collapsed;
				var margin = new Microsoft.UI.Xaml.Thickness(3);

				root.UpdateAppTitleBar(32, true, default);
				root.WindowTitleIconVisibility = visible;
				await AssertEventually(() => control.MinHeight == 32 && control.Visibility == visible &&
					grid.Margin.Equals(default(Microsoft.UI.Xaml.Thickness)) && icon.Visibility == visible);

				control.ClearValue(Microsoft.UI.Xaml.FrameworkElement.MinHeightProperty);
				control.MinHeight = 60;
				control.ClearValue(visibilityProperty);
				control.Visibility = visible;
				grid.ClearValue(Microsoft.UI.Xaml.FrameworkElement.MarginProperty);
				grid.Margin = margin;
				icon.ClearValue(visibilityProperty);
				icon.Visibility = visible;

				root.UpdateAppTitleBar(0, false, new Microsoft.UI.Xaml.Thickness(7));
				root.WindowTitleIconVisibility = collapsed;
				AssertOverrides();
				root.UpdateAppTitleBar(32, true, default);
				AssertOverrides();

				void AssertOverrides()
				{
					Assert.Equal(60d, control.MinHeight);
					Assert.Equal(visible, control.Visibility);
					Assert.Equal(margin, grid.Margin);
					Assert.Equal(visible, icon.Visibility);
				}
			});
		}

		[Fact]
		public async Task UpdatingWindowTitlePreservesNativeTextBinding()
		{
			SetupBuilder();
			var window = new Window(new ContentPage()) { Title = "Initial title" };
			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async handler =>
			{
				var root = GetWindowRootView(handler);
				await AssertEventually(() => root.AppTitle is { IsLoaded: true, Text: "Initial title" });
				var text = root.AppTitle;
				var source = new Microsoft.UI.Xaml.Controls.TextBlock { Text = "Brand title" };
				var textProperty = Microsoft.UI.Xaml.Controls.TextBlock.TextProperty;
				text.SetBinding(textProperty, new Microsoft.UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new Microsoft.UI.Xaml.PropertyPath(nameof(source.Text)),
					Mode = Microsoft.UI.Xaml.Data.BindingMode.OneWay
				});
				await AssertEventually(() => text.Text == "Brand title");

				window.Title = "Updated title";
				Assert.Equal("Updated title", root.WindowTitle);
				Assert.NotNull(text.GetBindingExpression(textProperty));
				Assert.Equal("Brand title", text.Text);

				source.Text = "Updated brand title";
				await AssertEventually(() => text.Text == "Updated brand title");
			});
		}

		[Fact]
		public async Task UpdatingWindowTitleForegroundPreservesNativeBinding()
		{
			SetupBuilder();
			var window = new Window(new ContentPage());
			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async handler =>
			{
				var root = GetWindowRootView(handler);
				await AssertEventually(() => root.AppTitle is { IsLoaded: true });
				var text = root.AppTitle;
				var brand = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Red);
				var source = new Microsoft.UI.Xaml.Controls.ContentControl { Foreground = brand };
				var foregroundProperty = Microsoft.UI.Xaml.Controls.TextBlock.ForegroundProperty;
				text.SetBinding(foregroundProperty, new Microsoft.UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new Microsoft.UI.Xaml.PropertyPath(nameof(source.Foreground)),
					Mode = Microsoft.UI.Xaml.Data.BindingMode.OneWay
				});
				await AssertEventually(() => ReferenceEquals(brand, text.Foreground));

				// Exercise the same dependency-property update as window activation.
				root.WindowTitleForeground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Blue);
				Assert.NotNull(text.GetBindingExpression(foregroundProperty));
				Assert.Same(brand, text.Foreground);

				var updatedBrand = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Green);
				source.Foreground = updatedBrand;
				await AssertEventually(() => ReferenceEquals(updatedBrand, text.Foreground));
			});
		}

		[Fact]
		public async Task UpdatingWindowTitleBarPreservesNativeBindings()
		{
			SetupBuilder();
			var window = new Window(new ContentPage());
			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async handler =>
			{
				var root = GetWindowRootView(handler);
				await AssertEventually(() => root.AppTitle is { IsLoaded: true } &&
					root.AppTitleBar is Microsoft.UI.Xaml.Controls.Grid { IsLoaded: true });
				var control = Assert.IsType<Microsoft.UI.Xaml.Controls.ContentControl>(root.AppTitleBarContentControl);
				var grid = Assert.IsType<Microsoft.UI.Xaml.Controls.Grid>(root.AppTitleBar);
				var icon = Assert.IsType<Microsoft.UI.Xaml.Controls.Image>(grid.FindName("AppFontIcon"));
				root.UpdateAppTitleBar(32, true, default);
				root.WindowTitleIconVisibility = Microsoft.UI.Xaml.Visibility.Visible;
				var source = new Microsoft.UI.Xaml.Controls.Border
				{
					MinHeight = 60,
					Margin = new Microsoft.UI.Xaml.Thickness(3)
				};
				var minHeight = Microsoft.UI.Xaml.FrameworkElement.MinHeightProperty;
				var margin = Microsoft.UI.Xaml.FrameworkElement.MarginProperty;
				var visibility = Microsoft.UI.Xaml.UIElement.VisibilityProperty;
				var visible = Microsoft.UI.Xaml.Visibility.Visible;
				var collapsed = Microsoft.UI.Xaml.Visibility.Collapsed;
				control.SetBinding(minHeight, CreateBinding(nameof(source.MinHeight)));
				control.SetBinding(visibility, CreateBinding(nameof(source.Visibility)));
				grid.SetBinding(margin, CreateBinding(nameof(source.Margin)));
				icon.SetBinding(visibility, CreateBinding(nameof(source.Visibility)));
				await AssertEventually(() => control.MinHeight == 60 &&
					control.Visibility == visible && grid.Margin.Equals(source.Margin) && icon.Visibility == visible);

				root.UpdateAppTitleBar(0, false, new Microsoft.UI.Xaml.Thickness(7));
				root.WindowTitleIconVisibility = collapsed;
				Assert.Equal(0d, root.WindowTitleBarContentControlMinHeight);
				Assert.Equal(collapsed, root.WindowTitleBarContentControlVisibility);
				AssertNativeBindings();

				root.UpdateAppTitleBar(32, true, default);
				Assert.Equal(32d, root.WindowTitleBarContentControlMinHeight);
				AssertNativeBindings();

				source.MinHeight = 72;
				source.Margin = new Microsoft.UI.Xaml.Thickness(9);
				source.Visibility = collapsed;
				await AssertEventually(() => control.MinHeight == 72 &&
					control.Visibility == collapsed && grid.Margin.Equals(source.Margin) && icon.Visibility == collapsed);

				Microsoft.UI.Xaml.Data.Binding CreateBinding(string path) => new()
				{
					Source = source,
					Path = new Microsoft.UI.Xaml.PropertyPath(path),
					Mode = Microsoft.UI.Xaml.Data.BindingMode.OneWay
				};

				void AssertNativeBindings()
				{
					Assert.NotNull(control.GetBindingExpression(minHeight));
					Assert.NotNull(control.GetBindingExpression(visibility));
					Assert.NotNull(grid.GetBindingExpression(margin));
					Assert.NotNull(icon.GetBindingExpression(visibility));
					Assert.Equal(60d, control.MinHeight);
					Assert.Equal(visible, control.Visibility);
					Assert.Equal(source.Margin, grid.Margin);
					Assert.Equal(visible, icon.Visibility);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReplacingNativeTitleBarContentTemplateUpdatesRestoredTitle(bool useSelector)
		{
			SetupBuilder();
			var window = new Window(new ContentPage()) { Title = "Initial title" };
			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async handler =>
			{
				var root = GetWindowRootView(handler);
				await AssertEventually(() => root.AppTitle is { IsLoaded: true, Text: "Initial title" });
				var oldTitle = Assert.IsType<Microsoft.UI.Xaml.Controls.TextBlock>(root.AppTitle);
				var control = Assert.IsType<Microsoft.UI.Xaml.Controls.ContentControl>(root.AppTitleBarContentControl);
				var stockSelector = control.ContentTemplateSelector;
				var customTemplate = (Microsoft.UI.Xaml.DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("""
					<DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
						xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
						<Grid x:Name="CustomNativeTitleBar">
							<TextBlock x:Name="AppTitle" Text="Custom title" Foreground="Red" />
						</Grid>
					</DataTemplate>
					""");
				if (useSelector)
				{
					Assert.NotNull(stockSelector);
					Assert.Null(control.ContentTemplate);
					control.ContentTemplateSelector = new TitleBarTemplateSelector(customTemplate);
				}
				else
				{
					control.ContentTemplate = customTemplate;
				}
				await AssertEventually(() => control.GetDescendantByName<Microsoft.UI.Xaml.Controls.Grid>("CustomNativeTitleBar")
					is { IsLoaded: true });
				var customGrid = control.GetDescendantByName<Microsoft.UI.Xaml.Controls.Grid>("CustomNativeTitleBar");
				var customTitle = Assert.IsType<Microsoft.UI.Xaml.Controls.TextBlock>(customGrid.FindName("AppTitle"));
				var customForeground = customTitle.Foreground;

				window.Title = "Title while custom";
				var foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Blue);
				root.WindowTitleForeground = foreground;
				Assert.Equal("Custom title", customTitle.Text);
				Assert.Same(customForeground, customTitle.Foreground);
				Assert.Equal("Initial title", oldTitle.Text);

				if (useSelector)
				{
					Assert.Null(control.ContentTemplate);
					control.ContentTemplateSelector = stockSelector;
				}
				else
				{
					control.ContentTemplate = (Microsoft.UI.Xaml.DataTemplate)Microsoft.UI.Xaml.Application.Current.Resources["MauiAppTitleBarTemplateDefault"];
				}
				await AssertEventually(() => root.AppTitle is { IsLoaded: true, Text: "Title while custom" } &&
					!ReferenceEquals(root.AppTitle, oldTitle) && ReferenceEquals(root.AppTitle.Foreground, foreground));

				if (!useSelector)
				{
					var restoredTitle = root.AppTitle;
					control.ContentTemplateSelector = new TitleBarTemplateSelector(customTemplate);
					Assert.Same(restoredTitle, root.AppTitle);
				}

				window.Title = "Title after restore";
				Assert.Equal("Title after restore", root.AppTitle.Text);
				Assert.Equal("Initial title", oldTitle.Text);
			});
		}

		sealed partial class TitleBarTemplateSelector(Microsoft.UI.Xaml.DataTemplate template) : Microsoft.UI.Xaml.Controls.DataTemplateSelector
		{
			protected override Microsoft.UI.Xaml.DataTemplate SelectTemplateCore(object item, Microsoft.UI.Xaml.DependencyObject container) => template;
		}

		[Fact]
		public Task ReapplyingWindowRootTemplateUpdatesReplacementTitle() =>
			InvokeOnMainThreadAsync(async () =>
			{
				SetupBuilder();
				var margin = new Microsoft.UI.Xaml.Thickness(7);
				var root = new WindowRootView
				{
					Template = CreateTemplate(),
					WindowTitle = "Before replacement",
					WindowTitleMargin = margin,
					WindowTitleBarContentControlMinHeight = 43
				};
				await root.AttachAndRun(async () =>
				{
					await AssertEventually(() => root.AppTitle is { IsLoaded: true, Text: "Before replacement" });
					var oldTitle = root.AppTitle;
					var oldControl = root.AppTitleBarContentControl;

					root.Template = CreateTemplate();
					root.ApplyTemplate();

					await AssertEventually(() => root.AppTitle is { IsLoaded: true, Text: "Before replacement" } &&
						!ReferenceEquals(root.AppTitle, oldTitle));
					Assert.NotSame(oldControl, root.AppTitleBarContentControl);
					Assert.Equal(43d, root.AppTitleBarContentControl.MinHeight);
					Assert.Equal(margin, root.AppTitleBar.Margin);

					root.WindowTitle = "After replacement";
					root.WindowTitleBarContentControlMinHeight = 51;
					Assert.Equal("After replacement", root.AppTitle.Text);
					Assert.Equal("Before replacement", oldTitle.Text);
					Assert.Equal(51d, root.AppTitleBarContentControl.MinHeight);
					Assert.Equal(43d, oldControl.MinHeight);
				}, MauiContext);

				static Microsoft.UI.Xaml.Controls.ControlTemplate CreateTemplate() =>
					(Microsoft.UI.Xaml.Controls.ControlTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("""
						<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
							xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
							xmlns:maui="using:Microsoft.Maui.Platform" TargetType="maui:WindowRootView">
							<Grid x:Name="AppTitleBarContainer">
								<ContentControl x:Name="AppTitleBarContentControl"
									Tag="MauiAppTitleBarContainerTemplateDefault" Content="Title">
									<ContentControl.ContentTemplate>
										<DataTemplate>
											<Grid x:Name="DefaultAppTitleBar">
												<TextBlock x:Name="AppTitle" />
											</Grid>
										</DataTemplate>
									</ContentControl.ContentTemplate>
								</ContentControl>
							</Grid>
						</ControlTemplate>
						""");
			});

		// MinimizeAndThenMaximizingWorks test moved to UI tests (Issue14142) because 
		// window activation events don't fire reliably on Helix VMs which run in 
		// non-interactive Windows sessions.
	}
}
