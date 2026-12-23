using System.Threading.Tasks;
using Android.Content;
using Android.Views;
using Google.Android.Material.AppBar;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Xunit;
using AToolbar = AndroidX.AppCompat.Widget.Toolbar;
using AView = Android.Views.View;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Shell)]
	[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
	[Trait(RendererHandlerVariant.TraitName, RendererHandlerVariant.AndroidShellRenderer)]
	public class ShellToolbarTrackerTests : ControlsHandlerTestBase
	{
		[Fact]
		public async Task AssigningCurrentPageRefreshesStaleToolbarState()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				SetupShellHandlers(handlers);
				handlers.AddHandler<Shell, ShellRenderer>();
			}));

			var page = new ContentPage();
			var shell = await InvokeOnMainThreadAsync(() =>
			{
				Shell.SetNavBarIsVisible(page, false);
				return new Shell { FlyoutBehavior = FlyoutBehavior.Disabled, Items = { page } };
			});
			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(page);
				var shellContext = Assert.IsAssignableFrom<IShellContext>(shell.Handler);
				var toolbar = new Toolbar(page);
				ShellToolbarTracker.ApplyToolbarChanges(shell.Toolbar, toolbar);
				var handler = new ToolbarHandler();
				handler.SetMauiContext(shell.Handler.MauiContext);
				handler.SetVirtualView(toolbar);

				var nativeToolbar = handler.PlatformView;
				using var appBar = new AppBarLayout(shellContext.AndroidContext);
				appBar.AddView(nativeToolbar);
				using var tracker = new ShellToolbarTracker(shellContext, nativeToolbar, shellContext.CurrentDrawerLayout);
				((IShellToolbarTracker)tracker).SetToolbar(toolbar);

				Assert.False(toolbar.IsVisible);
				Assert.Equal(0, nativeToolbar.LayoutParameters.Height);

				var gradient = new LinearGradientBrush(
					new GradientStopCollection { new GradientStop(Colors.Yellow, 0), new GradientStop(Colors.Green, 1) },
					new Point(0, 0),
					new Point(1, 1));
				page.Title = "Gradient Shell";
				Shell.SetBackground(page, gradient);
				page.ClearValue(Shell.NavBarIsVisibleProperty);
				Assert.True(shell.Toolbar.IsVisible);
				Assert.Equal(page.Title, shell.Toolbar.Title);
				Assert.Same(gradient, shell.Toolbar.BarBackground);
				Assert.False(toolbar.IsVisible);

				tracker.Page = page;

				Assert.True(toolbar.IsVisible);
				Assert.Same(gradient, toolbar.BarBackground);
				Assert.True(nativeToolbar.LayoutParameters.Height > 0);
				Assert.Equal(page.Title, nativeToolbar.Title);
			});
		}

		[Fact]
		public async Task RetainedToolbarShowsShellActionAddedOnPushedPage()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				SetupShellHandlers(handlers);
				handlers.AddHandler<Shell, ShellRenderer>();
			}));

			var page = new ContentPage { Title = "Same title" };
			var shell = await InvokeOnMainThreadAsync(() =>
			{
				var shell = new Shell { FlyoutBehavior = FlyoutBehavior.Disabled, Items = { page } };
				Shell.SetBackground(shell, new SolidColorBrush(Colors.Blue));
				return shell;
			});
			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(page);
				var nextPage = new ContentPage { Title = page.Title };
				Shell.SetBackButtonBehavior(nextPage, new BackButtonBehavior { IsVisible = false });

				var rootToolbar = GetPlatformToolbar(shell.Handler);
				Assert.NotNull(rootToolbar);
				Assert.Equal(0, rootToolbar.Menu.Size());
				await shell.Navigation.PushAsync(nextPage, animated: false);
				await OnNavigatedToAsync(nextPage);
				var pushedToolbar = GetPlatformToolbar(shell.Handler);
				Assert.NotNull(pushedToolbar);
				Assert.NotSame(rootToolbar, pushedToolbar);

				var action = new ToolbarItem { Text = "Added while pushed" };
				shell.ToolbarItems.Add(action);
				Assert.Equal(1, pushedToolbar.Menu.Size());
				Assert.Equal(0, rootToolbar.Menu.Size());

				await shell.Navigation.PopAsync(animated: false);
				await OnNavigatedToAsync(page);
				Assert.Same(rootToolbar, GetPlatformToolbar(shell.Handler));
				Assert.Equal(1, rootToolbar.Menu.Size());
				Assert.Equal(action.Text, $"{rootToolbar.Menu.GetItem(0).TitleFormatted}");
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task RetainedToolbarReflectsShellTitleViewChangedOnPushedPage(bool clearTitleView)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				SetupShellHandlers(handlers);
				handlers.AddHandler<Shell, ShellRenderer>();
			}));

			var page = new ContentPage { Title = "Same title" };
			var originalTitleView = new Label { Text = "Original title" };
			var shell = await InvokeOnMainThreadAsync(() =>
			{
				var shell = new Shell { FlyoutBehavior = FlyoutBehavior.Disabled, Items = { page } };
				Shell.SetBackground(shell, new SolidColorBrush(Colors.Blue));
				Shell.SetTitleView(shell, originalTitleView);
				return shell;
			});
			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(page);
				var rootToolbar = GetPlatformToolbar(shell.Handler);
				Assert.NotNull(rootToolbar);
				Assert.Equal(Assert.IsAssignableFrom<AView>(originalTitleView.Handler?.PlatformView), GetTitleView(shell.Handler));

				var nextPage = new ContentPage { Title = page.Title };
				Shell.SetBackButtonBehavior(nextPage, new BackButtonBehavior { IsVisible = false });
				await shell.Navigation.PushAsync(nextPage, animated: false);
				await OnNavigatedToAsync(nextPage);
				var pushedToolbar = GetPlatformToolbar(shell.Handler);
				Assert.NotNull(pushedToolbar);
				Assert.NotSame(rootToolbar, pushedToolbar);
				Assert.Equal(Assert.IsAssignableFrom<AView>(originalTitleView.Handler?.PlatformView), GetTitleView(shell.Handler));

				var titleView = clearTitleView ? null : new Label { Text = "Replacement title" };
				if (clearTitleView)
					shell.ClearValue(Shell.TitleViewProperty);
				else
					Shell.SetTitleView(shell, titleView);

				var expectedTitleView = clearTitleView ? null : Assert.IsAssignableFrom<AView>(titleView.Handler?.PlatformView);
				Assert.Equal(expectedTitleView, GetTitleView(shell.Handler));
				var expectedTitle = clearTitleView ? page.Title : string.Empty;
				Assert.Equal(expectedTitle, pushedToolbar.Title ?? string.Empty);

				await shell.Navigation.PopAsync(animated: false);
				await OnNavigatedToAsync(page);
				Assert.Same(rootToolbar, GetPlatformToolbar(shell.Handler));
				Assert.Equal(
					clearTitleView ? null : Assert.IsAssignableFrom<AView>(titleView.Handler?.PlatformView),
					GetTitleView(shell.Handler));
				Assert.Equal(expectedTitle, rootToolbar.Title ?? string.Empty);
			});
		}

		[Fact]
		public async Task MenuItemDisplaysFontIconWithoutCloneableDrawableState()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				SetupShellHandlers(handlers);
				handlers.AddHandler<Shell, ShellRenderer>();
			}));

			var page = new ContentPage();
			var shell = await InvokeOnMainThreadAsync(() => new Shell { Items = { page } });
			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(page);
				var shellContext = Assert.IsAssignableFrom<IShellContext>(shell.Handler);
				using var appBar = new AppBarLayout(shellContext.AndroidContext);
				using var toolbar = new AToolbar(shellContext.AndroidContext);
				appBar.AddView(toolbar);
				using var tracker = new MenuIconTracker(shellContext, toolbar);
				var item = toolbar.Menu.Add("Action");

				tracker.LoadMenuIcon(item, new ToolbarItem
				{
					IconImageSource = new FontImageSource { Glyph = "M", Size = 24 }
				});

				await AssertionExtensions.AssertEventually(() => item.Icon is { IntrinsicWidth: > 0 });
			});
		}

		[Fact]
		public async Task MissingTitleViewOnlyRemapsWhenToolbarHasTitleView()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				SetupShellHandlers(handlers);
				handlers.AddHandler<Shell, ShellRenderer>();
			}));

			var page = new ContentPage();
			var shell = await InvokeOnMainThreadAsync(() => new Shell { Items = { page } });
			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(page);
				var shellContext = Assert.IsAssignableFrom<IShellContext>(shell.Handler);
				// Watch one toolbar across navigation, excluding initialization of the pushed fragments' toolbars.
				var toolbar = new Toolbar(page);
				int mappings = 0;
				VisualElement mappedTitleView = null;
				var mapper = new PropertyMapper<IToolbar, IToolbarHandler>(ToolbarHandler.Mapper);
				mapper.AppendToMapping<IToolbar, IToolbarHandler>(
					nameof(Toolbar.TitleView),
					(_, view) =>
					{
						mappings++;
						mappedTitleView = ((Toolbar)view).TitleView;
					});
				var handler = new ToolbarHandler(mapper);
				handler.SetMauiContext(shell.Handler.MauiContext);
				handler.SetVirtualView(toolbar);

				using var nativeToolbar = handler.PlatformView;
				using var appBar = new AppBarLayout(shellContext.AndroidContext);
				appBar.AddView(nativeToolbar);
				using var tracker = new TitleViewTracker(shellContext, nativeToolbar);
				((IShellToolbarTracker)tracker).SetToolbar(toolbar);
				tracker.Page = page;

				int initialMappings = mappings;
				for (int i = 0; i < 2; i++)
				{
					var nextPage = new ContentPage();
					await shell.Navigation.PushAsync(nextPage, animated: false);
					await OnNavigatedToAsync(nextPage);

					int requestsBeforePop = tracker.TitleViewRequests;
					await shell.Navigation.PopAsync(animated: false);
					await OnNavigatedToAsync(page);

					Assert.True(tracker.TitleViewRequests > requestsBeforePop, "Returning to the root page should request a title-view update.");
					Assert.Null(toolbar.TitleView);
					Assert.Equal(initialMappings, mappings);
				}

				var titleView = new Label { Text = "Existing title" };
				toolbar.TitleView = titleView;
				initialMappings = mappings;

				tracker.RequestMissingTitleView(nativeToolbar);

				Assert.Equal(initialMappings + 1, mappings);
				Assert.Same(titleView, mappedTitleView);
			});
		}

		sealed class MenuIconTracker(IShellContext shellContext, AToolbar toolbar)
			: ShellToolbarTracker(shellContext, toolbar, shellContext.CurrentDrawerLayout)
		{
			public void LoadMenuIcon(IMenuItem item, ToolbarItem toolbarItem) =>
				UpdateMenuItemIcon(ShellContext.AndroidContext, item, toolbarItem);
		}

		sealed class TitleViewTracker : ShellToolbarTracker
		{
			public TitleViewTracker(IShellContext shellContext, AToolbar toolbar)
				: base(shellContext, toolbar, shellContext.CurrentDrawerLayout)
			{
			}

			public int TitleViewRequests { get; private set; }

			public void RequestMissingTitleView(AToolbar toolbar) =>
				UpdateTitleView(ShellContext.AndroidContext, toolbar, null);

			protected override void UpdateTitleView(Context context, AToolbar toolbar, Controls.View titleView)
			{
				TitleViewRequests++;
				base.UpdateTitleView(context, toolbar, titleView);
			}
		}
	}
}
