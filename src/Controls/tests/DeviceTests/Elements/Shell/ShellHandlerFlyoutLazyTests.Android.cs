#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using Android.Views;
using AndroidX.DrawerLayout.Widget;
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using Xunit;
using AView = Android.Views.View;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ShellHandlerTests_Shell
	{
		[Fact]
		public async Task ClosedFlyoutIsBuiltOnlyWhenOpened()
		{
			SetupBuilder();
			var header = new Label { Text = "Header" };
			var footer = new Label { Text = "Footer" };
			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new FlyoutItem { Title = "Item 1", Items = { new ContentPage() } });
				shell.Items.Add(new FlyoutItem { Title = "Item 2", Items = { new ContentPage() } });
				shell.FlyoutHeader = header;
				shell.FlyoutFooter = footer;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler!;
				await OnNavigatedToAsync(shell.CurrentPage);
				var flyoutView = (ViewGroup)GetFlyoutPlatformView(shellContext);
				await WaitForLayoutPasses(flyoutView, 2);

				Assert.True(flyoutView.IsLaidOut);
				Assert.Null(header.Handler);
				Assert.Null(footer.Handler);
				Assert.Empty(flyoutView.GetChildrenOfType<RecyclerView>());

				await OpenFlyout(shellContext);

				Assert.NotNull(header.Handler);
				var items = GetFlyoutMenuReyclerView(shellContext);
				await AssertionExtensions.AssertEventually(() => items.ChildCount == 2 && footer.Handler is not null);
			});
		}

		[Fact]
		public async Task FlyoutContentIsReadyBeforeTheDrawerFirstSlides()
		{
			SetupBuilder();
			var header = new Label { Text = "Header" };
			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem { Title = "Item 1", Items = { new ContentPage() } };
				shell.FlyoutHeader = header;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler!;
				await OnNavigatedToAsync(shell.CurrentPage);
				var drawerLayout = GetDrawerLayout(shellContext);
				var flyoutView = (ViewGroup)GetFlyoutPlatformView(shellContext);
				await WaitForLayoutPasses(flyoutView, 2);
				Assert.Null(header.Handler);

				bool? builtAtFirstSlide = null;
				var opened = new TaskCompletionSource();
				drawerLayout.DrawerSlide += OnDrawerSlide;
				drawerLayout.DrawerOpened += OnDrawerOpened;

				try
				{
					// Opens the drawer directly, as a swipe or an accessibility action does,
					// without going through Shell.FlyoutIsPresented.
					drawerLayout.OpenDrawer(flyoutView);
					await opened.Task.WaitAsync(TimeSpan.FromSeconds(2));
				}
				finally
				{
					drawerLayout.DrawerSlide -= OnDrawerSlide;
					drawerLayout.DrawerOpened -= OnDrawerOpened;
				}

				Assert.True(builtAtFirstSlide);
				Assert.True(shell.FlyoutIsPresented);

				void OnDrawerSlide(object? sender, DrawerLayout.DrawerSlideEventArgs e) =>
					builtAtFirstSlide ??= header.Handler is not null && flyoutView.GetChildrenOfType<RecyclerView>().Any();

				void OnDrawerOpened(object? sender, DrawerLayout.DrawerOpenedEventArgs e) => opened.TrySetResult();
			});
		}

		[Fact]
		public async Task FlyoutPresentedAtStartupIsBuilt()
		{
			SetupBuilder();
			var header = new Label { Text = "Header" };
			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem { Title = "Item 1", Items = { new ContentPage() } };
				shell.FlyoutHeader = header;
				shell.FlyoutIsPresented = true;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler!;
				var drawerLayout = GetDrawerLayout(shellContext);
				var flyoutView = (ViewGroup)GetFlyoutPlatformView(shellContext);

				await AssertionExtensions.AssertEventually(() => drawerLayout.IsDrawerOpen(flyoutView));
				Assert.NotNull(header.Handler);
				await AssertionExtensions.AssertEventually(() => GetFlyoutMenuReyclerView(shellContext).ChildCount == 1);
			});
		}

		[Fact]
		public async Task FlyoutOpenedNativelyBeforeTheFirstLayoutIsBuilt()
		{
			SetupBuilder();
			var header = new Label { Text = "Header" };
			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem { Title = "Item 1", Items = { new ContentPage() } };
				shell.FlyoutHeader = header;
			});

			// Before the first layout, DrawerLayout.OpenDrawer marks the drawer open
			// without raising DrawerStateChanged or DrawerOpened.
			bool openedBeforeLayout = false;
			shell.HandlerChanged += OnHandlerChanged;

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler!;
				var drawerLayout = GetDrawerLayout(shellContext);
				var flyoutView = GetFlyoutPlatformView(shellContext);

				Assert.True(openedBeforeLayout, "The drawer was laid out before the test could open it.");
				await AssertionExtensions.AssertEventually(() => drawerLayout.IsDrawerOpen(flyoutView));
				await AssertionExtensions.AssertEventually(() =>
					header.Handler is not null && GetFlyoutMenuReyclerView(shellContext).ChildCount == 1);
			});

			void OnHandlerChanged(object? sender, EventArgs e)
			{
				shell.HandlerChanged -= OnHandlerChanged;
				var drawerLayout = (MauiDrawerLayout)((IShellContext)shell.Handler!).CurrentDrawerLayout;
				drawerLayout.ViewAttachedToWindow += OnAttached;

				void OnAttached(object? s, AView.ViewAttachedToWindowEventArgs args)
				{
					drawerLayout.ViewAttachedToWindow -= OnAttached;
					if (drawerLayout.IsLaidOut || drawerLayout.FlyoutView is not AView flyout)
						return;

					openedBeforeLayout = true;
					drawerLayout.OpenDrawer(flyout);
				}
			}
		}

		[Fact]
		public async Task ChangesBeforeTheFirstOpenAreShownWhenOpened()
		{
			SetupBuilder();
			var initialHeader = new Label { Text = "Initial header" };
			var newHeader = new Label { Text = "New header" };
			var newFooter = new Label { Text = "New footer" };
			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new FlyoutItem { Title = "Item 1", Items = { new ContentPage() } });
				shell.FlyoutHeader = initialHeader;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler!;
				await OnNavigatedToAsync(shell.CurrentPage);

				shell.FlyoutHeader = newHeader;
				shell.FlyoutFooter = newFooter;
				shell.FlyoutBackgroundColor = Colors.Red;
				shell.Items.Add(new FlyoutItem { Title = "Item 2", Items = { new ContentPage() } });
				shell.Items.Add(new FlyoutItem { Title = "Item 3", Items = { new ContentPage() } });

				await WaitForLayoutPasses(GetFlyoutPlatformView(shellContext), 1);
				Assert.Null(newHeader.Handler);
				Assert.Null(newFooter.Handler);

				await OpenFlyout(shellContext);

				Assert.Null(initialHeader.Handler);
				Assert.NotNull(newHeader.Handler);
				var flyoutView = (ViewGroup)GetFlyoutPlatformView(shellContext);
				var background = Assert.IsType<global::Android.Graphics.Drawables.ColorDrawable>(flyoutView.Background);
				Assert.Equal(Colors.Red.ToPlatform(), background.Color);
				await AssertionExtensions.AssertEventually(() =>
					GetFlyoutMenuReyclerView(shellContext).ChildCount == 3 && newFooter.Handler is not null);
			});
		}

		static async Task WaitForLayoutPasses(AView view, int count)
		{
			for (int i = 0; i < count; i++)
			{
				var layout = new TaskCompletionSource();
				void OnGlobalLayout(object? sender, EventArgs e) => layout.TrySetResult();
				view.ViewTreeObserver!.GlobalLayout += OnGlobalLayout;
				try
				{
					view.RequestLayout();
					await layout.Task.WaitAsync(TimeSpan.FromSeconds(2));
				}
				finally
				{
					view.ViewTreeObserver?.GlobalLayout -= OnGlobalLayout;
				}
			}
		}
	}
}
