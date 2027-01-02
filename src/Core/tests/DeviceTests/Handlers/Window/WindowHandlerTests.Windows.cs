using System;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Platform;
using Windows.Graphics;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using WVisibility = Microsoft.UI.Xaml.Visibility;

namespace Microsoft.Maui.DeviceTests
{
	public partial class WindowHandlerTests : CoreHandlerTestBase
	{
		[Theory]
		[InlineData("EqualLocal")]
		[InlineData("PreexistingBinding")]
		[InlineData("ReplacementBinding")]
		public async Task TitleBarPreservesNativeCaptionOverrideAcrossTitleChangesAndReload(string overrideKind)
		{
			var templateKey = "MauiAppTitleBarTemplateDefault";
			await InvokeOnMainThreadAsync(async () =>
			{
				var template = Assert.IsType<UI.Xaml.DataTemplate>(UI.Xaml.Application.Current.Resources[templateKey]);
				var titleBar = Assert.IsType<UI.Xaml.Controls.Grid>(template.LoadContent());
				var icon = Assert.IsType<UI.Xaml.Controls.Image>(
					titleBar.GetDescendantByName<UI.Xaml.Controls.Image>("AppFontIcon"));
				Assert.Equal(WVisibility.Collapsed, icon.Visibility);
				var root = new WindowRootView { WindowTitle = "Window title" };
				var title = Assert.IsType<UI.Xaml.Controls.TextBlock>(
					titleBar.GetDescendantByName<UI.Xaml.Controls.TextBlock>("AppTitle"));
				var caption = new UI.Xaml.Controls.TextBlock { Text = "Custom caption" };
				void BindCaption() => title.SetBinding(UI.Xaml.Controls.TextBlock.TextProperty, new UI.Xaml.Data.Binding
				{
					Source = caption,
					Path = new UI.Xaml.PropertyPath(nameof(caption.Text))
				});
				if (overrideKind == "PreexistingBinding")
					BindCaption();

				titleBar.DataContext = root;
				var host = new UI.Xaml.Controls.Border { Child = titleBar };
				await AssertionExtensions.AttachAndRun(host, async () =>
				{
					Assert.Equal(overrideKind == "PreexistingBinding" ? caption.Text : root.WindowTitle, title.Text);
					AssertionExtensions.InvokeStaleObserverUnload(typeof(WindowRootViewTitleBar), titleBar);
					root.WindowTitleIconVisibility = WVisibility.Visible;
					Assert.Equal(WVisibility.Visible, icon.Visibility);
					root.WindowTitle = "Updated title";
					Assert.Equal(overrideKind == "PreexistingBinding" ? caption.Text : root.WindowTitle, title.Text);
					if (overrideKind == "ReplacementBinding")
						BindCaption();
					else if (overrideKind == "EqualLocal")
					{
						caption.Text = title.Text;
						root.WindowTitle = null;
						Assert.Equal(string.Empty, title.Text);
						root.WindowTitle = caption.Text;
						Assert.Equal(caption.Text, title.Text);
						titleBar.DataContext = null;
						Assert.Null(title.GetBindingExpression(UI.Xaml.Controls.TextBlock.TextProperty));
						Assert.Equal(string.Empty, title.Text);
						titleBar.DataContext = root;
						Assert.Equal(root.WindowTitle, title.Text);
						title.Text = caption.Text;
					}

					Assert.Equal(caption.Text, title.Text);

					var foreground = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Red);
					root.WindowTitleForeground = foreground;

					Assert.Same(foreground, title.Foreground);
					root.WindowTitle = "Another window title";
					Assert.Equal(caption.Text, title.Text);

					titleBar.DataContext = null;
					Assert.Equal(WVisibility.Collapsed, icon.Visibility);
					Assert.Equal(caption.Text, title.Text);
					titleBar.DataContext = root;
					Assert.Equal(WVisibility.Visible, icon.Visibility);

					var unloaded = titleBar.OnUnloadedAsync();
					host.Child = null;
					await unloaded;
					root.WindowTitle = "Title changed while unloaded";
					var loaded = titleBar.OnLoadedAsync();
					host.Child = titleBar;
					await loaded;

					Assert.Equal(caption.Text, title.Text);
					if (overrideKind != "EqualLocal")
					{
						caption.Text = "Updated caption";
						Assert.NotNull(title.GetBindingExpression(UI.Xaml.Controls.TextBlock.TextProperty));
						Assert.Equal(caption.Text, title.Text);
					}
				}, MauiContext);
			});
		}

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