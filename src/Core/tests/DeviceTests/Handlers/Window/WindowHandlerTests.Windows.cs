using System;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.DeviceTests.Stubs;
using Windows.Graphics;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using WVisibility = Microsoft.UI.Xaml.Visibility;

namespace Microsoft.Maui.DeviceTests
{
	public partial class WindowHandlerTests : CoreHandlerTestBase
	{
		[Fact(DisplayName = "Back Button Not Visible With No Navigation Page")]
		public async Task BackButtonNotVisibleWithBasicView()
		{
			var window = new WindowStub()
			{
				Content = new ButtonStub()
			};

			await RunWindowStubTest(window, handler =>
			{
				var navView = GetRootNavigationView(handler);
				Assert.Equal(UI.Xaml.Controls.NavigationViewBackButtonVisible.Collapsed, navView.IsBackButtonVisible);
			});
		}

		[Fact(DisplayName = "MauiToolbar titleIcon Visibility Toggle")]
		public async Task MauiToolbarTitleIconVisibilityToggle()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				MauiToolbar mauiToolbar = new MauiToolbar();
				var toolbarContent = (UI.Xaml.DependencyObject)mauiToolbar.Content;
				var control = toolbarContent.GetDescendantByName<UI.Xaml.UIElement>("titleIcon");

				Assert.Equal(WVisibility.Collapsed, control.Visibility);

				var tcs = new TaskCompletionSource<bool>();
				var fileImageSource = new FileImageSource() { File = "black.png" };
				fileImageSource.LoadImage(MauiContext, (result) =>
				{
					mauiToolbar.TitleIconImageSource = result.Value;
					tcs.SetResult(true);
				});
				await tcs.Task;

				Assert.Equal(WVisibility.Visible, control.Visibility);

				mauiToolbar.TitleIconImageSource = null;

				Assert.Equal(WVisibility.Collapsed, control.Visibility);
			});
		}

		[Fact(DisplayName = "MauiToolbar textBlockBorder Visibility Toggle")]
		public async Task MauiToolbarTextBlockBorderVisibilityToggle()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				MauiToolbar mauiToolbar = new MauiToolbar();
				var toolbarContent = (UI.Xaml.DependencyObject)mauiToolbar.Content;
				var control = toolbarContent.GetDescendantByName<UI.Xaml.UIElement>("textBlockBorder");

				Assert.Equal(WVisibility.Collapsed, control.Visibility);

				mauiToolbar.Title = "text";

				Assert.Equal(WVisibility.Visible, control.Visibility);

				mauiToolbar.Title = "";

				Assert.Equal(WVisibility.Collapsed, control.Visibility);
			});
		}

		[Fact(DisplayName = "MauiToolbar menuContent Visibility Toggle")]
		public async Task MauiToolbarMenuContentVisibilityToggle()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				MauiToolbar mauiToolbar = new MauiToolbar();
				var toolbarContent = (UI.Xaml.DependencyObject)mauiToolbar.Content;
				var control = toolbarContent.GetDescendantByName<UI.Xaml.UIElement>("menuContent");

				Assert.Equal(WVisibility.Collapsed, control.Visibility);

				mauiToolbar.SetMenuBar(new UI.Xaml.Controls.MenuBar() { Items = { new UI.Xaml.Controls.MenuBarItem() } });

				Assert.Equal(WVisibility.Visible, control.Visibility);

				mauiToolbar.SetMenuBar(new UI.Xaml.Controls.MenuBar());

				Assert.Equal(WVisibility.Collapsed, control.Visibility);

				mauiToolbar.SetMenuBar(new UI.Xaml.Controls.MenuBar() { Items = { new UI.Xaml.Controls.MenuBarItem() } });

				Assert.Equal(WVisibility.Visible, control.Visibility);

				mauiToolbar.SetMenuBar(null);

				Assert.Equal(WVisibility.Collapsed, control.Visibility);
			});
		}

		[Fact(DisplayName = "MauiToolbar titleView Visibility Toggle")]
		public async Task MauiToolbarTitleViewVisibilityToggle()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				MauiToolbar mauiToolbar = new MauiToolbar();
				var toolbarContent = (UI.Xaml.DependencyObject)mauiToolbar.Content;
				var control = toolbarContent.GetDescendantByName<UI.Xaml.UIElement>("titleView");

				Assert.Equal(WVisibility.Collapsed, control.Visibility);

				mauiToolbar.TitleView = "text";

				Assert.Equal(WVisibility.Visible, control.Visibility);

				mauiToolbar.TitleView = null;

				Assert.Equal(WVisibility.Collapsed, control.Visibility);
			});
		}

		[Fact]
		public async Task ContentIsSetInitially()
		{
			var window = new Window
			{
				Page = new ContentPage
				{
					Content = new Label { Text = "Yay!" }
				}
			};

			await RunWindowTest(window, handler =>
			{
				var navigation = GetRootNavigationView(handler);
				var page = Assert.IsType<ContentPanel>(navigation.Content);

				var btn = Assert.IsAssignableFrom<UI.Xaml.Controls.TextBlock>(page.Children[0]);

				Assert.Equal("Yay!", btn.Text);
			});
		}

		[Fact]
		public async Task WindowSupportsEmptyPage_Platform()
		{
			var window = new Window(new ContentPage());

			await RunWindowTest(window, handler =>
			{
				var navigation = GetRootNavigationView(handler);
				var page = Assert.IsType<ContentPanel>(navigation.Content);

				Assert.Null(page.Content);
				Assert.Empty(page.Children);
			});
		}

		[Theory]
		[InlineData(AppTheme.Light, AppTheme.Dark)]
		[InlineData(AppTheme.Dark, AppTheme.Light)]
		public async Task WindowTitleForegroundUpdatesWhenUserAppThemeChanges(AppTheme initialTheme, AppTheme changedTheme)
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var app = Application.Current;
				var originalTheme = app.UserAppTheme;
				try
				{
					app.UserAppTheme = initialTheme;
					var window = new Window(new ContentPage())
					{
						Title = "Issue 40066"
					};

					await RunWindowTest(window, async handler =>
					{
						var root = Assert.IsType<WindowRootView>(handler.MauiContext.GetNavigationRootManager().RootView);
						await AssertEventually(() => root.AppTitle is { IsLoaded: true },
							message: "The native window title did not load.");

						var title = root.AppTitle;
						Assert.Equal(window.Title, title.Text);
						Assert.Equal(WVisibility.Visible, title.Visibility);
						Assert.True(title.ActualWidth > 0 && title.ActualHeight > 0);

						// Check the displayed title's brush, not just the root's theme or foreground.
						await AssertForegroundForTheme(root, title, initialTheme, "initially");

						// A missed update depends on timing, so one round isn't enough to catch it.
						for (int round = 1; round <= 5; round++)
						{
							app.UserAppTheme = changedTheme;
							await AssertForegroundForTheme(root, title, changedTheme, $"after changing to it in round {round}");

							app.UserAppTheme = initialTheme;
							await AssertForegroundForTheme(root, title, initialTheme, $"after returning to it in round {round}");
						}
					});
				}
				finally
				{
					app.UserAppTheme = originalTheme;
				}
			});

			// Title text is black in the light theme and white in the dark theme. Only its opacity depends on whether
			// the window is active, which can change at any time during the test.
			static async Task AssertForegroundForTheme(WindowRootView root, UI.Xaml.Controls.TextBlock title, AppTheme theme, string step)
			{
				byte expected = theme == AppTheme.Dark ? byte.MaxValue : byte.MinValue;
				bool matches = await Wait(() => title.Foreground is UI.Xaml.Media.SolidColorBrush { Color: var color }
					&& color.R == expected && color.G == expected && color.B == expected);

				Assert.True(matches, $"Issue 40066: window title foreground does not match the {theme} theme {step}. " +
					$"Title={Describe(title.Foreground)}, Root={Describe(root.WindowTitleForeground)}, " +
					$"Container={Describe((root.AppTitleBarContainer as UI.Xaml.Controls.Control)?.Foreground)}, ActualTheme={root.ActualTheme}.");
			}

			static string Describe(UI.Xaml.Media.Brush brush) =>
				brush is UI.Xaml.Media.SolidColorBrush solid ? solid.Color.ToString() : brush?.GetType().Name ?? "null";
		}

		[Fact]
		public async Task UnloadedWindowRootViewCanBeCollected()
		{
			var reference = await InvokeOnMainThreadAsync(CreateAndUnloadWindowRootView);
			await AssertionExtensions.WaitForGC(reference);
		}

		static async Task<WeakReference> CreateAndUnloadWindowRootView()
		{
			var root = new WindowRootView();
			var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var unloaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			root.Loaded += (_, _) => loaded.TrySetResult();
			root.Unloaded += (_, _) => unloaded.TrySetResult();
			var window = new UI.Xaml.Window { Content = root };
			window.Closed += (_, _) => closed.TrySetResult();
			try
			{
				window.Activate();
				await loaded.Task.WaitAsync(TimeSpan.FromSeconds(5));
				Assert.True(root.IsLoaded);
				Assert.NotNull(root.AppTitleBarContainer);
				Assert.NotNull(root.AppTitleBarContentControl);

				window.Content = null;
				await unloaded.Task.WaitAsync(TimeSpan.FromSeconds(5));
				Assert.False(root.IsLoaded);
			}
			finally
			{
				window.Close();
			}

			await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
			var reference = new WeakReference(root);
			root = null;
			return reference;
		}

		void MovePlatformWindow(UI.Xaml.Window window, Rect rect)
		{
			var density = window.GetDisplayDensity();
			window.GetAppWindow().MoveAndResize(new RectInt32(
				(int)(rect.X * density),
				(int)(rect.Y * density),
				(int)(rect.Width * density),
				(int)(rect.Height * density)));
		}

		RootNavigationView GetRootNavigationView(IWindowHandler handler)
		{
			var rootContainer = handler.PlatformView.Content;

			Assert.NotNull(rootContainer);

			var container = Assert.IsType<WindowRootViewContainer>(rootContainer);

			Assert.NotEmpty(container.Children);

			var root = Assert.IsType<WindowRootView>(container.Children[0]);
			var navigation = Assert.IsType<RootNavigationView>(root.Content);

			return navigation;
		}

		RootNavigationView GetRootNavigationView(NavigationRootManager navigationRootManager)
		{
			return (navigationRootManager.RootView as WindowRootView).NavigationViewControl;
		}

		Task RunWindowStubTest(IWindow window, Func<NavigationRootManager, Task> action)
		{
			return InvokeOnMainThreadAsync(async () =>
			{
				var scopedContext = new MauiContext(MauiContext.Services);
				scopedContext.AddWeakSpecific(window);

				var mauiContext = scopedContext.MakeScoped(true);
				var windowManager = mauiContext.GetNavigationRootManager();

				windowManager.Connect(window.Content.ToPlatform(mauiContext));

				var frameworkElement = windowManager.RootView;

				await AssertionExtensions.AttachAndRun(frameworkElement, async () =>
				{
					frameworkElement.Unloaded += (_, _) =>
					{
						windowManager?.Disconnect();
						windowManager = null;
					};

					await action.Invoke(windowManager);
				}, MauiContext);

				return;
			});
		}

		Task RunWindowStubTest(IWindow window, Action<NavigationRootManager> action) =>
			RunWindowStubTest(window, handler =>
			{
				action(handler);
				return Task.CompletedTask;
			});
	}
}