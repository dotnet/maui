using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class TabbedPageTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ChangingTabbedPageDisplayModeDefersLayout(bool compatibility)
		{
			if (!OperatingSystem.IsMacCatalystVersionAtLeast(18) &&
				(!OperatingSystem.IsIOSVersionAtLeast(18) || UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Pad))
				return;

			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (compatibility)
					handlers.AddHandler<TabbedPage, TabbedRenderer>();
				else
					handlers.AddHandler<TabbedPage, TabbedViewHandler>();
			}));
			var page = CreateBasicTabbedPage();
			page.TabBarDisplayMode = TabBarDisplayMode.TabBar;

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(page), _ =>
			{
				var controller = Assert.IsAssignableFrom<UITabBarController>(
					Assert.IsAssignableFrom<IPlatformViewHandler>(page.Handler).ViewController);
				Assert.NotNull(controller.View.Window);
				Assert.Equal(UITabBarControllerMode.TabBar, controller.Mode);
				using var probe = new LayoutCountingView();
				controller.View.AddSubview(probe);
				try
				{
					controller.View.LayoutIfNeeded();
					var layoutCount = probe.LayoutCount;
					probe.SetNeedsLayout();

					page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;

					Assert.Equal(UITabBarControllerMode.TabSidebar, controller.Mode);
					Assert.Equal(layoutCount, probe.LayoutCount);
					controller.View.LayoutIfNeeded();
					Assert.True(probe.LayoutCount > layoutCount);
				}
				finally
				{
					probe.RemoveFromSuperview();
				}
				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task PreconfiguredSidebarRetainsCompatibilityMapperOverride()
		{
			if (!OperatingSystem.IsMacCatalystVersionAtLeast(18) &&
				(!OperatingSystem.IsIOSVersionAtLeast(18) || UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Pad))
				return;

			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<SidebarOverrideTabbedPage, TabbedRenderer>()));
			var page = new SidebarOverrideTabbedPage
			{
				TabBarDisplayMode = TabBarDisplayMode.Sidebar,
				Children = { new ContentPage(), new ContentPage() },
			};
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(page), _ =>
			{
				var renderer = Assert.IsType<TabbedRenderer>(page.Handler);
				Assert.True(renderer.Sidebar.Hidden);
				return Task.CompletedTask;
			});
		}

		sealed class SidebarOverrideTabbedPage : TabbedPage, IPropertyMapperView
		{
			PropertyMapper IPropertyMapperView.GetPropertyMapperOverrides()
			{
				var mapper = new PropertyMapper<TabbedPage, TabbedRenderer>(TabbedRenderer.Mapper);
				mapper.AppendToMapping(nameof(TabBarDisplayMode), (renderer, _) =>
				{
					if (OperatingSystem.IsIOSVersionAtLeast(18) || OperatingSystem.IsMacCatalystVersionAtLeast(18))
						renderer.Sidebar.Hidden = true;
				});
				return mapper;
			}
		}

		[Fact]
		public Task CompatibilityRendererCanBeDisposedDuringDisplayModeChange() =>
			InvokeOnMainThreadAsync(() =>
			{
				if (!OperatingSystem.IsIOSVersionAtLeast(18) && !OperatingSystem.IsMacCatalystVersionAtLeast(18))
					return;

				var page = new TabbedPage();
				using var renderer = new TabbedRenderer();
				page.PropertyChanged += (_, args) =>
				{
					if (args.PropertyName == nameof(TabbedPage.TabBarDisplayMode))
						renderer.Dispose();
				};
				((IElementHandler)renderer).SetMauiContext(MauiContext);
				renderer.SetElement(page);

				page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;

				Assert.Equal(IntPtr.Zero, (IntPtr)renderer.Handle);
			});

		[Fact]
		public async Task DisplayModeMappingCanDisconnectModernTabbedHandler()
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(18) && !OperatingSystem.IsMacCatalystVersionAtLeast(18))
				return;

			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.PrependToMapping(nameof(TabbedPage.TabBarDisplayMode), (handler, view) =>
					{
						if (view is TabbedPage { TabBarDisplayMode: TabBarDisplayMode.Sidebar })
							handler.DisconnectHandler();
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var page = CreateBasicTabbedPage();
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(page), _ =>
			{
				Assert.IsType<TabbedViewHandler>(page.Handler);
				page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				Assert.Null(page.Handler);
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(TabBarDisplayMode.Automatic)]
		[InlineData(TabBarDisplayMode.TabBar)]
		[InlineData(TabBarDisplayMode.Sidebar)]
		public async Task PreconfiguredTabDisplayModePreservesSelection(TabBarDisplayMode mode)
		{
			SetupBuilder();
			var page = CreateBasicTabbedPage(pages: new[] { new ContentPage { Title = "First" }, new ContentPage { Title = "Second" } });
			page.TabBarDisplayMode = mode;

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(page), _ =>
			{
				var controller = Assert.IsAssignableFrom<UITabBarController>(
					Assert.IsAssignableFrom<IPlatformViewHandler>(page.Handler).ViewController);

				if (OperatingSystem.IsIOSVersionAtLeast(18) || OperatingSystem.IsMacCatalystVersionAtLeast(18))
				{
					Assert.Equal(mode == TabBarDisplayMode.TabBar ? UITabBarControllerMode.TabBar : UITabBarControllerMode.TabSidebar, controller.Mode);
					Assert.False(controller.TraitOverrides.ContainsTrait<UITraitHorizontalSizeClass>());
					if (mode == TabBarDisplayMode.Sidebar)
						controller.Sidebar.Hidden = true;
				}

				page.CurrentPage = page.Children[1];
				Assert.Same(Assert.IsAssignableFrom<IPlatformViewHandler>(page.CurrentPage.Handler).ViewController,
					controller.SelectedViewController);
				if ((OperatingSystem.IsIOSVersionAtLeast(18) || OperatingSystem.IsMacCatalystVersionAtLeast(18))
					&& mode == TabBarDisplayMode.Sidebar)
				{
					controller.View.LayoutIfNeeded();
					Assert.True(controller.Sidebar.Hidden);
				}
				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task DefaultDisplayModeRestoresCustomizedHorizontalSizeClass()
		{
			if (!OperatingSystem.IsMacCatalystVersionAtLeast(18) &&
				(!OperatingSystem.IsIOSVersionAtLeast(18) || UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Pad))
				return;

			SetupBuilder();
			var page = CreateBasicTabbedPage();
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(page), _ =>
			{
				var controller = Assert.IsAssignableFrom<UITabBarController>(
					Assert.IsAssignableFrom<IPlatformViewHandler>(page.Handler).ViewController);
				var legacyMode = controller.Mode;
				controller.TraitOverrides.HorizontalSizeClass = UIUserInterfaceSizeClass.Regular;

				page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				Assert.False(controller.TraitOverrides.ContainsTrait<UITraitHorizontalSizeClass>());
				page.TabBarDisplayMode = TabBarDisplayMode.TabBar;
				page.TabBarDisplayMode = TabBarDisplayMode.Default;

				Assert.Equal(legacyMode, controller.Mode);
				Assert.True(controller.TraitOverrides.ContainsTrait<UITraitHorizontalSizeClass>());
				Assert.Equal(UIUserInterfaceSizeClass.Regular, controller.TraitOverrides.HorizontalSizeClass);

				controller.TraitOverrides.RemoveTrait<UITraitHorizontalSizeClass>();
				page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				page.TabBarDisplayMode = TabBarDisplayMode.Default;
				Assert.False(controller.TraitOverrides.ContainsTrait<UITraitHorizontalSizeClass>());
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task DefaultDisplayModeRestoresCustomizedNativeControllerMode(bool compatibility, bool openSidebar)
		{
			if (!OperatingSystem.IsMacCatalystVersionAtLeast(18))
				return;

			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (compatibility)
					handlers.AddHandler<TabbedPage, TabbedRenderer>();
				else
					handlers.AddHandler<TabbedPage, TabbedViewHandler>();
			}));
			var page = CreateBasicTabbedPage();
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(page), _ =>
			{
				if (compatibility)
					Assert.IsType<TabbedRenderer>(page.Handler);
				else
					Assert.IsType<TabbedViewHandler>(page.Handler);

				var controller = Assert.IsAssignableFrom<UITabBarController>(
					Assert.IsAssignableFrom<IPlatformViewHandler>(page.Handler).ViewController);
				var nativeMode = openSidebar ? UITabBarControllerMode.TabSidebar : UITabBarControllerMode.TabBar;
				controller.Mode = nativeMode;
				if (openSidebar)
				{
					controller.TraitOverrides.HorizontalSizeClass = UIUserInterfaceSizeClass.Regular;
					controller.Sidebar.Hidden = false;
					Assert.False(controller.Sidebar.Hidden);
				}

				page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				Assert.Equal(UITabBarControllerMode.TabSidebar, controller.Mode);
				page.TabBarDisplayMode = TabBarDisplayMode.Automatic;
				page.TabBarDisplayMode = TabBarDisplayMode.Default;

				Assert.Equal(nativeMode, controller.Mode);
				if (openSidebar)
				{
					Assert.Equal(UIUserInterfaceSizeClass.Regular, controller.TraitOverrides.HorizontalSizeClass);
					Assert.False(controller.Sidebar.Hidden);
				}
				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task TabDisplayModeRuntimeChangesPreserveControllersAndRestoreLegacyTraits()
		{
			SetupBuilder();
			var page = CreateBasicTabbedPage();

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(page), _ =>
			{
				var controller = Assert.IsAssignableFrom<UITabBarController>(
					Assert.IsAssignableFrom<IPlatformViewHandler>(page.Handler).ViewController);
				var selected = controller.SelectedViewController;
				var modern = OperatingSystem.IsIOSVersionAtLeast(18) || OperatingSystem.IsMacCatalystVersionAtLeast(18);
				var legacyMode = modern ? controller.Mode : default;
				var hadOverride = modern && controller.TraitOverrides.ContainsTrait<UITraitHorizontalSizeClass>();

				page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				page.Children.Add(new ContentPage { Title = "Added tab" });
				Assert.Equal(page.Children.Count, controller.ViewControllers.Length);
				Assert.Same(selected, controller.SelectedViewController);

				page.TabBarDisplayMode = TabBarDisplayMode.TabBar;
				controller.SelectedViewController = controller.ViewControllers[1];
				Assert.Same(page.Children[1], page.CurrentPage);
				page.Children.RemoveAt(page.Children.Count - 1);
				Assert.Equal(page.Children.Count, controller.ViewControllers.Length);

				page.TabBarDisplayMode = TabBarDisplayMode.Automatic;
				page.TabBarDisplayMode = TabBarDisplayMode.Default;
				if (modern)
				{
					Assert.Equal(legacyMode, controller.Mode);
					Assert.Equal(hadOverride, controller.TraitOverrides.ContainsTrait<UITraitHorizontalSizeClass>());
				}

				Assert.Same(Assert.IsAssignableFrom<IPlatformViewHandler>(page.CurrentPage.Handler).ViewController,
					controller.SelectedViewController);
				return Task.CompletedTask;
			});
		}
	}
}
