#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Animations;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ShellTests
	{
		[Fact]
		public async Task ChangingDisplayModeRetainsVisibilityMapperOverride()
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(18) && !OperatingSystem.IsMacCatalystVersionAtLeast(18))
				return;

			SetupShellHandlerHierarchy();
			var tabs = new HiddenNativeTabBar
			{
				Items = { new ShellContent { Content = new ContentPage() }, new ShellContent { Content = new ContentPage() } },
			};
			var shell = await CreateShellAsync(shell => shell.Items.Add(tabs));
			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(shell.CurrentPage);
				var controller = Assert.IsAssignableFrom<UITabBarController>(GetTabControllerBackingView(shell).NextResponder);
				Assert.Equal(1, tabs.InitialVisibilityMappings);
				Shell.SetTabBarDisplayMode(tabs, TabBarDisplayMode.TabBar);
				Assert.Equal(UITabBarControllerMode.TabBar, controller.Mode);
				Assert.NotNull(controller.View.Window);

				using var probe = new LayoutCountingView();
				controller.View.AddSubview(probe);
				try
				{
					controller.View.LayoutIfNeeded();
					var layoutCount = probe.LayoutCount;
					var visibilityMappings = tabs.VisibilityMappings;
					probe.SetNeedsLayout();

					Shell.SetTabBarDisplayMode(tabs, TabBarDisplayMode.Sidebar);

					Assert.Equal(UITabBarControllerMode.TabSidebar, controller.Mode);
					Assert.Equal(layoutCount, probe.LayoutCount);
					Assert.Equal(visibilityMappings, tabs.VisibilityMappings);

					controller.View.LayoutIfNeeded();

					Assert.True(probe.LayoutCount > layoutCount);
					Assert.Equal(visibilityMappings + 1, tabs.VisibilityMappings);

					// Compact iPhone can reject TabBarHidden = true in TabSidebar mode.
					Assert.NotNull(tabs.TabBarHiddenAfterOverride);
					if (UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Phone)
						Assert.True(tabs.TabBarHiddenAfterOverride, "UIKit must honor the visibility override on iPad and Mac Catalyst.");
					Assert.Equal(tabs.TabBarHiddenAfterOverride, (bool?)controller.TabBarHidden);

					visibilityMappings = tabs.VisibilityMappings;
					Shell.SetTabBarDisplayMode(tabs, TabBarDisplayMode.TabBar);
					Shell.SetTabBarDisplayMode(tabs, TabBarDisplayMode.Sidebar);
					Assert.Equal(visibilityMappings, tabs.VisibilityMappings);
					controller.View.LayoutIfNeeded();
					Assert.Equal(visibilityMappings + 2, tabs.VisibilityMappings);
				}
				finally
				{
					probe.RemoveFromSuperview();
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReturningToDefaultCorrectsCatalystTabBarImmediately(bool useShellHandlerHierarchy)
		{
			if (!OperatingSystem.IsMacCatalystVersionAtLeast(18))
				return;

			if (useShellHandlerHierarchy)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			var first = new ContentPage();
			var shell = await CreateTwoTabShellAsync(first, new ContentPage());
			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(first);
				var controller = Assert.IsAssignableFrom<UITabBarController>(GetTabControllerBackingView(shell).NextResponder);
				Assert.Equal(UITabBarControllerMode.TabSidebar, controller.Mode);
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.TabBar);
				controller.View.LayoutIfNeeded();
				Assert.Equal(UITabBarControllerMode.TabBar, controller.Mode);

				controller.TabBar.Hidden = true;
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Default);

				Assert.Equal(UITabBarControllerMode.TabSidebar, controller.Mode);
				Assert.False(controller.TabBar.Hidden);
			});
		}

		[Fact]
		public async Task TransferredBackActionDoesNotRetainRemovedSectionHandler()
		{
			if (!OperatingSystem.IsMacCatalystVersionAtLeast(18) &&
				(!OperatingSystem.IsIOSVersionAtLeast(18) || UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Pad))
				return;

			SetupShellHandlerHierarchy();
			var shell = await CreateShellAsync(shell =>
			{
				var tabs = new TabBar();
				for (int i = 0; i < 7; i++)
					tabs.Items.Add(new Tab { Title = $"Tab {i}", Items = { new ShellContent { Content = new ContentPage() } } });
				shell.Items.Add(tabs);
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var (handler, action) = await TransferStackAndRemoveSection(shell);
				await AssertionExtensions.WaitForGC(handler);
				GC.KeepAlive(action);
				GC.KeepAlive(shell);
			});

			async Task<(WeakReference Handler, UIAction Action)> TransferStackAndRemoveSection(Shell shell)
			{
				await OnNavigatedToAsync(shell.CurrentPage);
				var controller = Assert.IsAssignableFrom<UITabBarController>(GetTabControllerBackingView(shell).NextResponder);
				controller.TraitOverrides.HorizontalSizeClass = UIUserInterfaceSizeClass.Regular;
				await AssertEventually(() => controller.TraitCollection.HorizontalSizeClass == UIUserInterfaceSizeClass.Regular);

				var tabs = shell.CurrentItem;
				var overflow = tabs.Items[6];
				var root = Assert.IsType<ContentPage>(overflow.Items[0].Content);
				tabs.CurrentItem = overflow;
				await OnNavigatedToAsync(root);
				var sectionNavigation = Assert.IsAssignableFrom<UINavigationController>(controller.SelectedViewController);
				var detail = new ContentPage();
				await root.Navigation.PushAsync(detail, false);
				var nativeDetail = Assert.IsAssignableFrom<IPlatformViewHandler>(detail.Handler).ViewController;
				Assert.Same(nativeDetail, sectionNavigation.TopViewController);

				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Default);
				await AssertEventually(() => controller.MoreNavigationController.TopViewController == nativeDetail);
				var action = Assert.IsType<UIAction>(nativeDetail.NavigationItem.BackAction);
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
				controller.TraitOverrides.HorizontalSizeClass = UIUserInterfaceSizeClass.Regular;
				await AssertEventually(() => sectionNavigation.TopViewController == nativeDetail);
				tabs.CurrentItem = tabs.Items[0];
				await OnNavigatedToAsync(shell.CurrentPage);
				Assert.Same(detail, overflow.Stack[^1]);
				return (RemoveSection(tabs, overflow), action);
			}

			[MethodImpl(MethodImplOptions.NoInlining)]
			static WeakReference RemoveSection(ShellItem tabs, ShellSection section)
			{
				var handler = new WeakReference(Assert.IsAssignableFrom<ShellSectionHandler>(section.Handler));
				Assert.True(tabs.Items.Remove(section));
				Assert.Null(section.Handler);
				return handler;
			}
		}

		sealed class HiddenNativeTabBar : TabBar, IPropertyMapperView
		{
			public int InitialVisibilityMappings { get; private set; }
			public int VisibilityMappings { get; private set; }
			public bool? TabBarHiddenAfterOverride { get; private set; }

			PropertyMapper IPropertyMapperView.GetPropertyMapperOverrides()
			{
				var mapper = new PropertyMapper<ShellItem, ShellItemHandler>(ShellItemHandler.Mapper);
				mapper.AppendToMapping(Shell.TabBarIsVisibleProperty.PropertyName, (handler, _) =>
				{
					VisibilityMappings++;
					if (ReferenceEquals(PropertyMapperPassScope.Current?.Handler, handler))
						InitialVisibilityMappings++;
					if ((OperatingSystem.IsIOSVersionAtLeast(18) || OperatingSystem.IsMacCatalystVersionAtLeast(18)) &&
						handler.PlatformView.NextResponder is UITabBarController controller)
					{
						controller.TabBarHidden = true;
						TabBarHiddenAfterOverride = controller.TabBarHidden;
					}
				});
				return mapper;
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TransferredMoreStackReturnsToSectionWhenItStopsOverflowing(bool useShellHandlerHierarchy)
		{
			if (!OperatingSystem.IsMacCatalystVersionAtLeast(18) &&
				(!OperatingSystem.IsIOSVersionAtLeast(18) || UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Pad))
				return;

			if (useShellHandlerHierarchy)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			var shell = await CreateShellAsync(shell =>
			{
				var tabs = new TabBar();
				for (int i = 0; i < 7; i++)
					tabs.Items.Add(new Tab { Title = $"Tab {i}", Items = { new ShellContent { Content = new ContentPage() } } });
				shell.Items.Add(tabs);
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(shell.CurrentPage);
				var controller = Assert.IsAssignableFrom<UITabBarController>(GetTabControllerBackingView(shell).NextResponder);
				controller.TraitOverrides.HorizontalSizeClass = UIUserInterfaceSizeClass.Regular;
				await AssertEventually(() => controller.TraitCollection.HorizontalSizeClass == UIUserInterfaceSizeClass.Regular);

				var tabs = shell.CurrentItem;
				var overflow = tabs.Items[6];
				var root = Assert.IsType<ContentPage>(overflow.Items[0].Content);
				tabs.CurrentItem = overflow;
				await OnNavigatedToAsync(root);
				var navigation = Assert.IsAssignableFrom<UINavigationController>(controller.SelectedViewController);
				var detail = new ContentPage();
				await root.Navigation.PushAsync(detail, false);
				var nativeDetail = Assert.IsAssignableFrom<IPlatformViewHandler>(detail.Handler).ViewController;
				Assert.Same(nativeDetail, navigation.TopViewController);

				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Default);
				await AssertEventually(() => controller.MoreNavigationController.TopViewController == nativeDetail);
				tabs.Items.RemoveAt(0);
				tabs.Items.RemoveAt(0);

				await AssertEventually(() => navigation.TopViewController == nativeDetail);
				Assert.Same(overflow, tabs.CurrentItem);
				var inserted = new ContentPage();
				detail.Navigation.InsertPageBefore(inserted, detail);
				await AssertEventually(() => inserted.Handler is IPlatformViewHandler { ViewController: { } nativeInserted } &&
					navigation.ViewControllers is { Length: 3 } stack && stack[1] == nativeInserted);

				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
				Assert.Same(nativeDetail, navigation.TopViewController);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SidebarSynchronizesDisabledOverflowTab(bool useShellHandlerHierarchy)
		{
			if (!OperatingSystem.IsMacCatalystVersionAtLeast(18) &&
				(!OperatingSystem.IsIOSVersionAtLeast(18) || UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Pad))
				return;

			if (useShellHandlerHierarchy)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();
			var shell = await CreateShellAsync(shell =>
			{
				var tabs = new TabBar();
				for (int i = 0; i < 7; i++)
					tabs.Items.Add(new Tab { Title = $"Tab {i}", Items = { new ShellContent { Content = new ContentPage() } } });
				shell.Items.Add(tabs);
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(shell.CurrentPage);
				var controller = Assert.IsAssignableFrom<UITabBarController>(GetTabControllerBackingView(shell).NextResponder);
				var overflow = shell.CurrentItem.Items[6];
				Assert.True(controller.ViewControllers[6].TabBarItem.Enabled);
				Assert.True(controller.TabBar.Items.Length < controller.ViewControllers.Length);
				overflow.IsEnabled = false;

				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
				controller.TraitOverrides.HorizontalSizeClass = UIUserInterfaceSizeClass.Regular;
				await AssertEventually(() => controller.TraitCollection.HorizontalSizeClass == UIUserInterfaceSizeClass.Regular);
				Assert.Equal(UITabBarControllerMode.TabSidebar, controller.Mode);
				var disabledItem = controller.ViewControllers[6].TabBarItem;
				Assert.False(disabledItem.Enabled);
				overflow.Title = "Renamed disabled destination";
				await AssertEventually(() => controller.ViewControllers[6].TabBarItem is { } replacement &&
					replacement != disabledItem && replacement.Title == overflow.Title);
				Assert.False(controller.ViewControllers[6].TabBarItem.Enabled);

				var renamedItem = controller.ViewControllers[6].TabBarItem;
				overflow.Icon = new FontImageSource { Glyph = "7" };
				await AssertEventually(() => controller.ViewControllers[6].TabBarItem is { Image: not null } replacement &&
					replacement != renamedItem);
				Assert.False(controller.ViewControllers[6].TabBarItem.Enabled);

				overflow.IsEnabled = true;
				Assert.True(controller.ViewControllers[6].TabBarItem.Enabled);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ShowingTabsInTabBarModeDefersLayout(bool useShellHandlerHierarchy)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(18) && !OperatingSystem.IsMacCatalystVersionAtLeast(18))
				return;

			if (useShellHandlerHierarchy)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			var first = new ContentPage();
			var shell = await CreateTwoTabShellAsync(first, new ContentPage());
			Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.TabBar);
			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(first);
				var controller = Assert.IsAssignableFrom<UITabBarController>(GetTabControllerBackingView(shell).NextResponder);
				Assert.NotNull(controller.View.Window);
				Assert.Equal(UITabBarControllerMode.TabBar, controller.Mode);
				Shell.SetTabBarIsVisible(first, false);
				controller.View.LayoutIfNeeded();
				Assert.True(controller.TabBarHidden);

				using var probe = new LayoutCountingView();
				controller.View.AddSubview(probe);
				try
				{
					controller.View.LayoutIfNeeded();
					var layoutCount = probe.LayoutCount;
					probe.SetNeedsLayout();

					Shell.SetTabBarIsVisible(first, true);

					Assert.Equal(layoutCount, probe.LayoutCount);
					controller.View.LayoutIfNeeded();
					Assert.True(probe.LayoutCount > layoutCount);
					Assert.False(controller.TabBarHidden);
				}
				finally
				{
					probe.RemoveFromSuperview();
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task AutomaticSidebarRemembersVisibilityAcrossTabBarHideAndShow(bool useShellHandlerHierarchy, bool initiallyOpen)
		{
			if (!OperatingSystem.IsMacCatalystVersionAtLeast(18) &&
				(!OperatingSystem.IsIOSVersionAtLeast(18) || UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Pad))
				return;

			if (useShellHandlerHierarchy)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			var first = new ContentPage();
			var shell = await CreateTwoTabShellAsync(first, new ContentPage());
			Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Automatic);
			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(first);
				var controller = Assert.IsAssignableFrom<UITabBarController>(GetTabControllerBackingView(shell).NextResponder);
				controller.TraitOverrides.HorizontalSizeClass = UIUserInterfaceSizeClass.Regular;
				await AssertEventually(() => controller.TraitCollection.HorizontalSizeClass == UIUserInterfaceSizeClass.Regular);
				Assert.Equal(UITabBarControllerMode.TabSidebar, controller.Mode);
				controller.View.LayoutIfNeeded();
				controller.Sidebar.Hidden = !initiallyOpen;
				AssertVisibility("initial", hidden: false, sidebarHidden: !initiallyOpen);

				Shell.SetTabBarIsVisible(first, false);
				AssertVisibility("hidden", hidden: true, sidebarHidden: true);

				Shell.SetTabBarIsVisible(first, true);
				AssertVisibility("shown again", hidden: false, sidebarHidden: !initiallyOpen);

				// A second hide can interrupt the sidebar restore before the next layout.
				Shell.SetTabBarIsVisible(first, false);
				Shell.SetTabBarIsVisible(first, true);
				Shell.SetTabBarIsVisible(first, false);
				Shell.SetTabBarIsVisible(first, true);
				AssertVisibility("shown after an interrupted restore", hidden: false, sidebarHidden: !initiallyOpen);

				if (OperatingSystem.IsMacCatalyst())
				{
					Shell.SetTabBarIsVisible(first, false);
					AssertVisibility("hidden before selecting Sidebar", hidden: true, sidebarHidden: true);
					Shell.SetTabBarIsVisible(first, true);
					Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
					AssertVisibility("Sidebar selected during restore", hidden: false, sidebarHidden: false);
				}

				void AssertVisibility(string step, bool hidden, bool sidebarHidden)
				{
					var sidebarHiddenBeforeLayout = controller.Sidebar.Hidden;
					for (int i = 0; i < 2; i++)
					{
						controller.View.SetNeedsLayout();
						controller.View.LayoutIfNeeded();
						Assert.True(hidden == controller.TabBarHidden,
							$"{step}: expected TabBarHidden={hidden}, actual {controller.TabBarHidden}.");
						if (sidebarHidden != controller.Sidebar.Hidden)
						{
							var actual = controller.Sidebar.Hidden;
							// Distinguish a sidebar state the product never requested from one UIKit refuses.
							controller.Sidebar.Hidden = sidebarHidden;
							Assert.Fail($"{step} (layout pass {i}): expected Sidebar.Hidden={sidebarHidden}, actual {actual}; " +
								$"before layout {sidebarHiddenBeforeLayout}, mode {controller.Mode}, " +
								$"size class {controller.TraitCollection.HorizontalSizeClass}, TabBar.Hidden {controller.TabBar?.Hidden}, " +
								$"setting it directly keeps {controller.Sidebar.Hidden}.");
						}
					}
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task ReturningToDefaultWhileHiddenRestoresNativeSidebarWhenShown(bool useShellHandlerHierarchy, bool initiallyOpen)
		{
			if (!OperatingSystem.IsMacCatalystVersionAtLeast(18) &&
				(!OperatingSystem.IsIOSVersionAtLeast(18) || UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Pad))
				return;

			if (useShellHandlerHierarchy)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			var first = new ContentPage();
			var shell = await CreateTwoTabShellAsync(first, new ContentPage());
			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(first);
				var controller = Assert.IsAssignableFrom<UITabBarController>(GetTabControllerBackingView(shell).NextResponder);
				controller.Mode = UITabBarControllerMode.TabSidebar;
				controller.TraitOverrides.HorizontalSizeClass = UIUserInterfaceSizeClass.Regular;
				await AssertEventually(() => controller.TraitCollection.HorizontalSizeClass == UIUserInterfaceSizeClass.Regular);
				controller.Sidebar.Hidden = !initiallyOpen;
				Assert.Equal(!initiallyOpen, controller.Sidebar.Hidden);

				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
				Shell.SetTabBarIsVisible(first, false);
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Default);
				controller.View.LayoutIfNeeded();
				Assert.True(controller.TabBarHidden);
				Assert.True(controller.Sidebar.Hidden);

				Shell.SetTabBarIsVisible(first, true);
				controller.View.LayoutIfNeeded();
				Assert.False(controller.TabBarHidden);
				Assert.Equal(!initiallyOpen, controller.Sidebar.Hidden);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task ChangingOverflowTabModeFromAppearingKeepsPopDestination(bool useShellHandlerHierarchy, bool rootDestination)
		{
			// Default only overflows into More where Shell forces compact tabs (iPad and Mac Catalyst). With the
			// Regular trait this test forces on an iPhone, UIKit shows all seven tabs and selects the section directly.
			if (!OperatingSystem.IsMacCatalystVersionAtLeast(18) &&
				(!OperatingSystem.IsIOSVersionAtLeast(18) || UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Pad))
				return;

			if (useShellHandlerHierarchy)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			var shell = await CreateShellAsync(shell =>
			{
				var tabs = new TabBar();
				for (int i = 0; i < 7; i++)
				{
					var page = new ContentPage { Title = $"Page {i}" };
					tabs.Items.Add(new Tab { Title = page.Title, Items = { new ShellContent { Content = page } } });
				}
				shell.Items.Add(tabs);
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(shell.CurrentPage);
				var controller = Assert.IsAssignableFrom<UITabBarController>(GetTabControllerBackingView(shell).NextResponder);
				controller.TraitOverrides.HorizontalSizeClass = UIUserInterfaceSizeClass.Regular;
				await AssertEventually(() => controller.TraitCollection.HorizontalSizeClass == UIUserInterfaceSizeClass.Regular);

				var section = shell.CurrentItem.Items[6];
				var root = Assert.IsType<ContentPage>(section.Items[0].Content);
				shell.CurrentItem.CurrentItem = section;
				await OnNavigatedToAsync(root);
				var navigation = Assert.IsAssignableFrom<UINavigationController>(controller.SelectedViewController);
				var destination = rootDestination ? root : new ContentPage { Title = "Destination" };
				var popped = new ContentPage { Title = "Popped" };
				if (!rootDestination)
					await root.Navigation.PushAsync(destination, false);
				await root.Navigation.PushAsync(popped, false);
				var nativeRoot = GetSectionRootController(root);
				var nativeDestination = rootDestination
					? nativeRoot
					: Assert.IsAssignableFrom<IPlatformViewHandler>(destination.Handler).ViewController;
				var nativePopped = Assert.IsAssignableFrom<IPlatformViewHandler>(popped.Handler).ViewController;
				Assert.Same(nativePopped, navigation.TopViewController);

				bool appeared = false;
				destination.Appearing += OnDestinationAppearing;
				try
				{
					Assert.Same(popped, await popped.Navigation.PopAsync(false).WaitAsync(TimeSpan.FromSeconds(10)));
				}
				finally
				{
					destination.Appearing -= OnDestinationAppearing;
				}
				Assert.True(appeared);
				Assert.Same(destination, shell.CurrentPage);
				Assert.Equal(rootDestination ? 1 : 2, section.Stack.Count);
				if (!rootDestination)
					Assert.Same(destination, section.Stack[1]);
				var more = controller.MoreNavigationController;
				// UIKit can report the registered tab as selected while it displays the page in More.
				await AssertEventuallyWithState(() => (controller.SelectedViewController == navigation || controller.SelectedViewController == more) &&
					more.TopViewController == nativeDestination, "The destination must be shown in More.", DescribeState);
				Assert.True(Array.IndexOf(more.ViewControllers, nativePopped) < 0, $"More must not retain the popped page. {DescribeState()}");
				Assert.True(Array.IndexOf(navigation.ViewControllers, nativePopped) < 0, $"The section must not retain the popped page. {DescribeState()}");

				string DescribeState()
				{
					var known = new (string, UIViewController?)[]
					{
						("root", nativeRoot), ("destination", nativeDestination), ("popped", nativePopped),
						("section", navigation), ("more", more)
					};
					var selected = controller.SelectedViewController;
					var selectedName = ReferenceEquals(selected, navigation) ? "section" : ReferenceEquals(selected, more) ? "more" : selected?.GetType().Name;
					return $"Selected {selectedName}, mode {controller.Mode}, size class {controller.TraitCollection.HorizontalSizeClass}, " +
						$"more {DescribeStack(more, known)}, section {DescribeStack(navigation, known)}, Shell stack {section.Stack.Count}.";
				}

				void OnDestinationAppearing(object? sender, EventArgs e)
				{
					appeared = true;
					Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Default);
					if (rootDestination)
					{
						// Check routing before deferred reconciliation can repair the native stack.
						Assert.False(controller.UsesMoreNavigationForStack(navigation, section, isMoreTabIndex: true, root: nativeRoot));
					}
				}
			});
		}

		[Fact]
		public async Task DeferredDisplayModeRetainsSidebarMapperOverride()
		{
			if (!OperatingSystem.IsMacCatalystVersionAtLeast(18) &&
				(!OperatingSystem.IsIOSVersionAtLeast(18) || UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Pad))
				return;

			SetupShellHandlerHierarchy();
			var root = new ContentPage();
			var tabs = new ClosedNativeSidebarTabBar
			{
				Items = { new ShellContent { Content = root }, new ShellContent { Content = new ContentPage() } },
			};
			var shell = await CreateShellAsync(shell => shell.Items.Add(tabs));
			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(root);
				var controller = Assert.IsAssignableFrom<UITabBarController>(GetTabControllerBackingView(shell).NextResponder);
				controller.TraitOverrides.HorizontalSizeClass = UIUserInterfaceSizeClass.Regular;
				await AssertEventually(() => controller.TraitCollection.HorizontalSizeClass == UIUserInterfaceSizeClass.Regular);
				var detail = new ContentPage();
				await root.Navigation.PushAsync(detail, false);
				root.Appearing += OnRootAppearing;
				try
				{
					Assert.Same(detail, await detail.Navigation.PopAsync(false));
				}
				finally
				{
					root.Appearing -= OnRootAppearing;
				}

				await AssertEventually(() => tabs.AppliedSidebarOverrides > 0);
				Assert.True(controller.Sidebar.Hidden);

				void OnRootAppearing(object? sender, EventArgs e) => Shell.SetTabBarDisplayMode(tabs, TabBarDisplayMode.Sidebar);
			});
		}

		sealed class ClosedNativeSidebarTabBar : TabBar, IPropertyMapperView
		{
			public int AppliedSidebarOverrides { get; private set; }

			PropertyMapper IPropertyMapperView.GetPropertyMapperOverrides()
			{
				var mapper = new PropertyMapper<ShellItem, ShellItemHandler>(ShellItemHandler.Mapper);
				mapper.AppendToMapping(Shell.TabBarDisplayModeProperty.PropertyName, (handler, _) =>
				{
					if ((OperatingSystem.IsIOSVersionAtLeast(18) || OperatingSystem.IsMacCatalystVersionAtLeast(18)) &&
						CurrentItem is { IsManagedPopPending: false } &&
						Shell.GetEffectiveTabBarDisplayMode(this) == TabBarDisplayMode.Sidebar &&
						handler.PlatformView.NextResponder is UITabBarController { Mode: UITabBarControllerMode.TabSidebar } controller)
					{
						AppliedSidebarOverrides++;
						controller.Sidebar.Hidden = true;
					}
				});
				return mapper;
			}
		}

		[Theory]
		[InlineData(false, false, false, false, false)]
		[InlineData(true, false, false, false, false)]
		[InlineData(false, true, false, false, false)]
		[InlineData(true, true, false, false, false)]
		[InlineData(false, false, true, false, false)]
		[InlineData(true, false, true, false, false)]
		[InlineData(false, true, true, false, false)]
		[InlineData(true, true, true, false, false)]
		[InlineData(false, false, false, true, false)]
		[InlineData(true, false, false, true, false)]
		[InlineData(true, false, false, true, true)]
		[InlineData(true, true, false, true, true)]
		public async Task AdaptiveSidebarOverflowSectionKeepsOwnNavigationStack(bool useShellHandlerHierarchy, bool resizeAutomatic, bool returnWithRootOnly, bool popToMoreList, bool disconnectDuringPop)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(18) && !OperatingSystem.IsMacCatalystVersionAtLeast(18))
				return;

			if (useShellHandlerHierarchy)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			var shell = await CreateShellAsync(shell =>
			{
				var tabs = new TabBar();
				for (int i = 0; i < 7; i++)
				{
					var page = new ContentPage { Title = $"Page {i}" };
					Shell.SetNavBarIsVisible(page, false);
					tabs.Items.Add(new Tab { Title = page.Title, Items = { new ShellContent { Content = page } } });
				}
				shell.Items.Add(tabs);
				Shell.SetTabBarDisplayMode(shell, resizeAutomatic ? TabBarDisplayMode.Automatic : TabBarDisplayMode.Sidebar);
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(shell.CurrentPage);
				var controller = Assert.IsAssignableFrom<UITabBarController>(
					GetTabControllerBackingView(shell).NextResponder);
				if (controller.TraitCollection.HorizontalSizeClass != UIUserInterfaceSizeClass.Regular)
					return;

				var section = shell.CurrentItem.Items[6];
				var root = Assert.IsType<ContentPage>(section.Items[0].Content);
				shell.CurrentItem.CurrentItem = section;
				await OnNavigatedToAsync(root);
				var navigation = Assert.IsAssignableFrom<UINavigationController>(controller.SelectedViewController);
				var nativeRoot = GetSectionRootController(root);
				var detail = new ContentPage { Title = "Detail" };
				await root.Navigation.PushAsync(detail, false);

				Assert.Same(Assert.IsAssignableFrom<IPlatformViewHandler>(detail.Handler).ViewController,
					navigation.TopViewController);
				if (resizeAutomatic)
					controller.TraitOverrides.HorizontalSizeClass = UIUserInterfaceSizeClass.Compact;
				else
					Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Default);

				var more = controller.MoreNavigationController;
				var nativeDetail = Assert.IsAssignableFrom<IPlatformViewHandler>(detail.Handler).ViewController;
				// UIKit defers (and returns null from) navigation calls made while a transition is running.
				await AssertEventually(() => more.TopViewController == nativeDetail &&
					more.GetTransitionCoordinator() is null && controller.GetTransitionCoordinator() is null,
					timeout: 5000, message: "The pushed detail must move to More when the section overflows.");
				var list = more.ViewControllers[0];
				if (popToMoreList)
				{
					Assert.NotSame(nativeRoot, list);
					if (disconnectDuringPop)
					{
						var itemHandler = Assert.IsType<ShellItemHandler>(shell.CurrentItem.Handler);
						var shellHandler = Assert.IsAssignableFrom<IElementHandler>(shell.Handler);
						var moreDelegate = more.WeakDelegate;
						shell.PropertyChanged += DisconnectOnCurrentStateChange;
						try
						{
							// Leave the pop unreported until the item handler reconciles it.
							more.WeakDelegate = null;
							Assert.Contains(nativeDetail, more.PopToRootViewController(false));
							Assert.Same(detail, shell.CurrentPage);
							if (resizeAutomatic)
								itemHandler.OnTraitCollectionDidChange(previousTraitCollection: null);
							else
								((Microsoft.Maui.Platform.ITabBarManagerDelegate)itemHandler).OnViewDidLayoutSubviews();
							Assert.Null(((IElementHandler)itemHandler).VirtualView);
							Assert.Equal(IntPtr.Zero, (IntPtr)controller.Handle);
						}
						finally
						{
							if (((IElementHandler)itemHandler).VirtualView is not null)
								more.WeakDelegate = moreDelegate;
							shell.PropertyChanged -= DisconnectOnCurrentStateChange;
						}
						return;

						void DisconnectOnCurrentStateChange(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
						{
							if (args.PropertyName == nameof(Shell.CurrentState))
							{
								shell.PropertyChanged -= DisconnectOnCurrentStateChange;
								shellHandler.DisconnectHandler();
							}
						}
					}
					Assert.Contains(nativeDetail, PopMoreToList());
					await AssertEventuallyWithState(() => section.Stack.Count == 1 && more.ViewControllers.Length == 1,
						"Popping More to its list must pop the section to its root.", DescribeOverflowState, timeout: 5000);
					controller.View.SetNeedsLayout();
					controller.View.LayoutIfNeeded();
					Assert.Same(list, Assert.Single(more.ViewControllers));
					return;
				}

				using var backSender = new UIButton();
				backSender.SendAction(Assert.IsType<UIAction>(nativeDetail.NavigationItem.BackAction));
				await AssertEventuallyWithState(() => shell.CurrentPage == root && section.Stack.Count == 1 &&
					more.TopViewController == nativeRoot,
					"The More back action must pop the section to its root.", DescribeOverflowState, timeout: 5000);

				if (returnWithRootOnly)
				{
					if (resizeAutomatic)
						controller.TraitOverrides.RemoveTrait<UITraitHorizontalSizeClass>();
					else
						Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);

					await AssertEventually(() => navigation.TopViewController == nativeRoot,
						message: "The root must return to the section when it stops overflowing.");
					Assert.Same(navigation, controller.SelectedViewController);
					Assert.DoesNotContain(nativeRoot, more.ViewControllers);
					return;
				}

				var nextDetail = new ContentPage { Title = "Next detail" };
				int backCalls = 0;
				Shell.SetBackButtonBehavior(nextDetail, new BackButtonBehavior { Command = new Command(() => backCalls++) });
				await root.Navigation.PushAsync(nextDetail, false);
				var nextNativeDetail = Assert.IsAssignableFrom<IPlatformViewHandler>(nextDetail.Handler).ViewController;
				var retainedAction = Assert.IsType<UIAction>(nextNativeDetail.NavigationItem.BackAction);
				if (resizeAutomatic)
					controller.TraitOverrides.RemoveTrait<UITraitHorizontalSizeClass>();
				else
					Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);

				await AssertEventually(() => navigation.TopViewController == nextNativeDetail,
					message: "The detail stack must return to the section when it stops overflowing.");
				Assert.Same(navigation, controller.SelectedViewController);
				backSender.SendAction(retainedAction);
				await AssertEventually(() => backCalls == 1,
					message: "The retained back action must invoke the back button command.");
				Assert.Same(nextDetail, shell.CurrentPage);
				Assert.Same(nextNativeDetail, navigation.TopViewController);

				Shell.SetBackButtonBehavior(nextDetail, null);
				backSender.SendAction(retainedAction);
				await AssertEventually(() => shell.CurrentPage == root && section.Stack.Count == 1 &&
					navigation.TopViewController == nativeRoot, timeout: 5000,
					message: "The retained back action must pop the returned section.");

				string DescribeOverflowState()
				{
					var known = new (string, UIViewController?)[]
					{
						("list", list), ("root", nativeRoot), ("detail", nativeDetail), ("section", navigation), ("more", more)
					};
					var selected = controller.SelectedViewController;
					var selectedName = ReferenceEquals(selected, navigation) ? "section" : ReferenceEquals(selected, more) ? "more" : selected?.GetType().Name;
					return $"Selected {selectedName}, mode {controller.Mode}, size class {controller.TraitCollection.HorizontalSizeClass}, " +
						$"more {DescribeStack(more, known)}, section {DescribeStack(navigation, known)}, Shell stack {section.Stack.Count}, " +
						$"current page {shell.CurrentPage?.Title}, more transition {more.GetTransitionCoordinator() is not null}.";
				}

				UIViewController[] PopMoreToList()
				{
					var before = more.ViewControllers;
					Assert.True(before.Length > 1, $"More has nothing to pop. {DescribeOverflowState()}");

					// UIKit returns null when it queues the pop behind pending navigation work. The callers
					// still wait for More to reach its list, so a pop that never happens fails there.
					return more.PopToRootViewController(true) ?? before[1..];
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task AdaptiveSidebarTransfersExistingMoreNavigationStack(bool useShellHandlerHierarchy, bool resizeAutomatic)
		{
			if ((!OperatingSystem.IsIOSVersionAtLeast(18) && !OperatingSystem.IsMacCatalystVersionAtLeast(18)) ||
				(!OperatingSystem.IsMacCatalyst() && UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Pad))
				return;

			if (useShellHandlerHierarchy)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			var root = new ContentPage { Title = "Overflow" };
			var shell = await CreateShellAsync(shell =>
			{
				var tabs = new TabBar();
				for (int i = 0; i < 6; i++)
					tabs.Items.Add(new Tab { Title = $"Tab {i}", Items = { new ShellContent { Content = new ContentPage() } } });
				tabs.Items.Add(new Tab { Title = root.Title, Items = { new ShellContent { Content = root } } });
				shell.Items.Add(tabs);
				if (resizeAutomatic)
					Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Automatic);
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(shell.CurrentPage);
				var controller = Assert.IsAssignableFrom<UITabBarController>(GetTabControllerBackingView(shell).NextResponder);
				if (resizeAutomatic)
				{
					if (controller.TraitCollection.HorizontalSizeClass != UIUserInterfaceSizeClass.Regular)
						return;
					controller.TraitOverrides.HorizontalSizeClass = UIUserInterfaceSizeClass.Compact;
					await AssertEventually(() => controller.TraitCollection.HorizontalSizeClass == UIUserInterfaceSizeClass.Compact);
				}

				var overflow = shell.CurrentItem.Items[6];
				shell.CurrentItem.CurrentItem = overflow;
				await OnNavigatedToAsync(root);
				var detail = new ContentPage { Title = "Detail" };
				await root.Navigation.PushAsync(detail, false);
				var nativeDetail = Assert.IsAssignableFrom<IPlatformViewHandler>(detail.Handler).ViewController;
				Assert.Same(nativeDetail, controller.MoreNavigationController.TopViewController);

				if (resizeAutomatic)
				{
					controller.TraitOverrides.RemoveTrait<UITraitHorizontalSizeClass>();
					await AssertEventually(() => controller.TraitCollection.HorizontalSizeClass == UIUserInterfaceSizeClass.Regular);
				}
				else
					Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
				if (controller.TraitCollection.HorizontalSizeClass != UIUserInterfaceSizeClass.Regular)
					return;

				await AssertEventually(() => controller.SelectedViewController is UINavigationController selected &&
					selected != controller.MoreNavigationController && selected.TopViewController == nativeDetail);
				var navigation = Assert.IsAssignableFrom<UINavigationController>(controller.SelectedViewController);
				Assert.NotSame(controller.MoreNavigationController, navigation);
				Assert.Same(nativeDetail, navigation.TopViewController);
				var moreController = controller.MoreNavigationController;
				var nativeRoot = GetSectionRootController(root);
				Assert.False(ReconcileUnchangedStack());
				long before = GC.GetAllocatedBytesForCurrentThread();
				bool transferred = false;
				for (int i = 0; i < 64; i++)
					transferred |= ReconcileUnchangedStack();
				long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
				GC.KeepAlive(moreController);
				Assert.False(transferred);
				Assert.Equal(0L, allocated);

				bool ReconcileUnchangedStack() =>
					Controls.Platform.TabBarDisplayModeExtensions.ReconcileMoreNavigationStack(
						controller, navigation, nativeRoot, overflow.Stack, useMore: false);

				var inserted = new ContentPage { Title = "Inserted" };
				detail.Navigation.InsertPageBefore(inserted, detail);
				await AssertEventually(() => inserted.Handler is IPlatformViewHandler { ViewController: { } nativeInserted } &&
					navigation.ViewControllers is { Length: 3 } stack && stack[1] == nativeInserted);

				if (resizeAutomatic)
					controller.TraitOverrides.HorizontalSizeClass = UIUserInterfaceSizeClass.Compact;
				else
					Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Default);

				var more = controller.MoreNavigationController;
				await AssertEventually(() => more.TopViewController == nativeDetail);
				Assert.Same(detail, await detail.Navigation.PopAsync(false));
				Assert.Same(inserted, shell.CurrentPage);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CompactAutomaticOverflowSectionUsesMoreNavigationStack(bool useShellHandlerHierarchy)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(18) || UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Phone)
				return;

			if (useShellHandlerHierarchy)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			var root = new ContentPage { Title = "Overflow" };
			var shell = await CreateShellAsync(shell =>
			{
				var tabs = new TabBar();
				for (int i = 0; i < 5; i++)
					tabs.Items.Add(new Tab { Title = $"Tab {i}", Items = { new ShellContent { Content = new ContentPage() } } });

				var overflow = new Tab { Title = root.Title, Items = { new ShellContent { Content = root } } };
				tabs.Items.Add(overflow);
				shell.Items.Add(tabs);
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Automatic);
				shell.CurrentItem = overflow;
			});

			await CreateHandlerAndAddToWindow<IWindowHandler>(new Window(shell), async _ =>
			{
				await OnNavigatedToAsync(root);
				var controller = Assert.IsAssignableFrom<UITabBarController>(GetTabControllerBackingView(shell).NextResponder);
				Assert.Equal(UIUserInterfaceSizeClass.Compact, controller.TraitCollection.HorizontalSizeClass);

				var more = controller.MoreNavigationController;
				var nativeRoot = GetSectionRootController(root);
				await AssertEventuallyWithState(() => more.TopViewController == nativeRoot,
					"The overflow root must be shown in More.", DescribeState);
				var detail = new ContentPage { Title = "Detail" };
				var inserted = new ContentPage { Title = "Inserted" };
				await root.Navigation.PushAsync(detail, false);
				await AssertEventuallyWithState(() => detail.Handler is IPlatformViewHandler { ViewController: { } detailController } &&
					more.TopViewController == detailController, "The pushed detail must be shown in More.", DescribeState);

				detail.Navigation.InsertPageBefore(inserted, detail);
				await AssertEventuallyWithState(() => inserted.Handler is IPlatformViewHandler { ViewController: { } insertedController } &&
					more.ViewControllers is { Length: >= 2 } stack && stack[^2] == insertedController,
					"The inserted page must precede the detail in More.", DescribeState);

				detail.Navigation.RemovePage(detail);
				await AssertEventuallyWithState(() => shell.CurrentPage == inserted &&
					inserted.Handler is IPlatformViewHandler { ViewController: { } insertedController } &&
					more.TopViewController == insertedController, "Removing the detail must show the inserted page.", DescribeState);
				await inserted.Navigation.PopToRootAsync(false);
				await AssertEventuallyWithState(() => shell.CurrentPage == root && more.TopViewController == nativeRoot,
					"PopToRoot must show the overflow root in More.", DescribeState);

				var destination = new ContentPage();
				var intermediate = new ContentPage();
				var top = new ContentPage();
				await root.Navigation.PushAsync(destination, false);
				await root.Navigation.PushAsync(intermediate, false);
				await root.Navigation.PushAsync(top, false);
				var nativeDestination = Assert.IsAssignableFrom<IPlatformViewHandler>(destination.Handler).ViewController;
				var nativeTop = Assert.IsAssignableFrom<IPlatformViewHandler>(top.Handler).ViewController;
				await AssertEventuallyWithState(() => more.TopViewController == nativeTop && nativeTop.View.Window is not null,
					"The top page must be shown in More.", DescribeState);
				var retainedStack = more.ViewControllers[..^2];
				Assert.Contains(nativeTop, more.PopToViewController(nativeDestination, false));
				var stackAfterPop = DescribeStack(more, ("root", nativeRoot), ("destination", nativeDestination), ("top", nativeTop));

				var section = shell.CurrentItem.CurrentItem;
				await AssertEventuallyWithState(() => section.Stack.Count == 2 && section.Stack[1] == destination,
					"The native pop must sync the Shell stack.", () => $"{DescribeState()} More right after the pop: {stackAfterPop}.");
				controller.View.SetNeedsLayout();
				controller.View.LayoutIfNeeded();
				Assert.Equal(retainedStack, more.ViewControllers);
				Assert.Same(destination, shell.CurrentPage);
				Assert.Null(intermediate.Handler);
				Assert.Null(top.Handler);

				string DescribeState()
				{
					var selected = controller.SelectedViewController;
					var selectedName = ReferenceEquals(selected, more) ? "more" : selected?.GetType().Name;
					return $"Selected {selectedName}, mode {controller.Mode}, size class {controller.TraitCollection.HorizontalSizeClass}, " +
						$"more {DescribeStack(more, ("root", nativeRoot))}, current page {shell.CurrentPage?.Title}, " +
						$"Shell stack {shell.CurrentItem.CurrentItem.Stack.Count}, more delegate {more.WeakDelegate?.GetType().Name ?? "<none>"}.";
				}
			});
		}

		static async Task AssertEventuallyWithState(Func<bool> assertion, string message, Func<string> describe, int timeout = 1000)
		{
			try
			{
				await AssertEventually(assertion, timeout: timeout, message: message);
			}
			catch (Xunit.Sdk.XunitException)
			{
				// Describe the state when the wait gives up, not when it starts.
				throw new Xunit.Sdk.XunitException($"{message} {describe()}");
			}
		}

		static string DescribeStack(UINavigationController? navigation, params (string Name, UIViewController? Controller)[] known)
		{
			if (navigation?.ViewControllers is not { } stack)
				return "<none>";

			var names = new string[stack.Length];
			for (int i = 0; i < stack.Length; i++)
			{
				names[i] = stack[i].GetType().Name;
				foreach (var (name, controller) in known)
				{
					if (controller is not null && ReferenceEquals(controller, stack[i]))
						names[i] = name;
				}
			}

			return $"[{string.Join(", ", names)}]";
		}

		static UIViewController GetSectionRootController(ContentPage page)
		{
			var content = Assert.IsAssignableFrom<IPlatformViewHandler>(page.Handler).ViewController;
			return Assert.IsAssignableFrom<IShellSectionRootRenderer>(content.ParentViewController).ViewController;
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(false, false, true)]
		[InlineData(true, false, true)]
		public async Task AdaptiveSidebarSynchronizesCompletedIntermediateNativePop(bool useShellHandlerHierarchy, bool popOnePage, bool mismatchedPrefix)
		{
			if (!OperatingSystem.IsMacCatalystVersionAtLeast(18) &&
				(!OperatingSystem.IsIOSVersionAtLeast(18) || UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Pad))
				return;

			if (useShellHandlerHierarchy)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			var root = new ContentPage { Title = "Overflow" };
			Shell.SetNavBarIsVisible(root, false);
			var shell = await CreateShellAsync(shell =>
			{
				var tabs = new TabBar();
				for (int i = 0; i < 6; i++)
					tabs.Items.Add(new Tab { Title = $"Tab {i}", Items = { new ShellContent { Content = new ContentPage() } } });
				var overflow = new Tab { Title = root.Title, Items = { new ShellContent { Content = root } } };
				tabs.Items.Add(overflow);
				shell.Items.Add(tabs);
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(shell.CurrentPage);
				var controller = Assert.IsAssignableFrom<UITabBarController>(GetTabControllerBackingView(shell).NextResponder);
				controller.TraitOverrides.HorizontalSizeClass = UIUserInterfaceSizeClass.Regular;
				await AssertEventually(() => controller.TraitCollection.HorizontalSizeClass == UIUserInterfaceSizeClass.Regular);

				var section = shell.CurrentItem.Items[6];
				shell.CurrentItem.CurrentItem = section;
				await OnNavigatedToAsync(root);
				var navigation = Assert.IsAssignableFrom<UINavigationController>(controller.ViewControllers[6]);
				Assert.Same(navigation, controller.SelectedViewController);
				var nativeRoot = GetSectionRootController(root);
				await AssertEventually(() => navigation.TopViewController == nativeRoot && nativeRoot.View.Window is not null);
				var destination = new ContentPage();
				var removed = new ContentPage();
				var detail = new ContentPage();
				Shell.SetNavBarIsVisible(destination, false);
				Shell.SetNavBarIsVisible(removed, false);
				Shell.SetNavBarIsVisible(detail, false);
				await root.Navigation.PushAsync(destination, false);
				await root.Navigation.PushAsync(removed, false);
				var temporary = new ContentPage();
				Shell.SetNavBarIsVisible(temporary, false);
				await root.Navigation.PushAsync(temporary, false);
				Assert.Same(temporary, await root.Navigation.PopAsync(false));
				await root.Navigation.PushAsync(detail, false);
				var target = popOnePage ? removed : destination;
				var nativeDestination = Assert.IsAssignableFrom<IPlatformViewHandler>(target.Handler).ViewController;
				var nativeDetail = Assert.IsAssignableFrom<IPlatformViewHandler>(detail.Handler).ViewController;
				Assert.Equal(4, navigation.ViewControllers.Length);
				Assert.Same(nativeDetail, navigation.TopViewController);
				if (mismatchedPrefix)
				{
					var original = navigation.ViewControllers;
					var navigationDelegate = navigation.Delegate;
					Assert.NotNull(navigationDelegate);
					using var unrelated = new UIViewController();
					navigation.Delegate = null;
					try
					{
						navigation.SetViewControllers([nativeRoot, unrelated], false);
						Assert.Same(unrelated, navigation.TopViewController);
						Assert.Equal(-1, navigation.GetNativePopDestinationIndex(unrelated, nativeRoot, section.Stack));
						navigationDelegate.DidShowViewController(navigation, unrelated, false);

						// The handler hierarchy retains its legacy single-pop fallback; neither path may pop to destination.
						Assert.Equal(useShellHandlerHierarchy ? 3 : 4, section.Stack.Count);
						Assert.Same(removed, section.Stack[2]);
						Assert.NotNull(removed.Handler);
					}
					finally
					{
						navigation.SetViewControllers(original[..section.Stack.Count], false);
						navigation.Delegate = navigationDelegate;
					}
					return;
				}
				int retainedCount = popOnePage ? 3 : 2;
				var retainedStack = navigation.ViewControllers[..retainedCount];
				Assert.Same(nativeRoot, retainedStack[0]);
				Assert.Same(nativeDestination, retainedStack[^1]);

				// Exercise the UIKit transition that delivers the native navigation delegate callback.
				Assert.Contains(nativeDetail, navigation.PopToViewController(nativeDestination, true));

				await AssertEventually(() => section.Stack.Count == retainedCount && ReferenceEquals(section.Stack[^1], target));
				controller.View.SetNeedsLayout();
				controller.View.LayoutIfNeeded();
				Assert.Equal(retainedStack, navigation.ViewControllers);
				Assert.Equal(retainedCount, section.Stack.Count);
				Assert.Same(target, section.Stack[^1]);
				Assert.Same(target, shell.CurrentPage);
				if (!popOnePage)
					Assert.Null(removed.Handler);
				Assert.Null(detail.Handler);
			});
		}

		[Theory]
		[InlineData(false, false, false, 0)]
		[InlineData(true, false, false, 0)]
		[InlineData(false, true, false, 0)]
		[InlineData(true, true, false, 0)]
		[InlineData(false, true, true, 0)]
		[InlineData(true, true, true, 0)]
		[InlineData(false, true, true, 1)]
		[InlineData(true, true, true, 1)]
		[InlineData(false, true, true, 2)]
		[InlineData(true, true, true, 2)]
		public async Task AdaptiveTabsRespectInteractivePopCompletion(bool useShellHandlerHierarchy, bool useMore, bool finish, int intermediatePages)
		{
			if (useMore
				? !OperatingSystem.IsIOSVersionAtLeast(18) || UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Phone
				: !OperatingSystem.IsMacCatalystVersionAtLeast(18) &&
				(!OperatingSystem.IsIOSVersionAtLeast(18) || UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Pad))
				return;

			if (useShellHandlerHierarchy)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			var root = new ContentPage { Title = "Overflow" };
			Shell.SetNavBarIsVisible(root, false);
			var shell = await CreateShellAsync(shell =>
			{
				var tabs = new TabBar();
				for (int i = 0; i < 6; i++)
					tabs.Items.Add(new Tab { Title = $"Tab {i}", Items = { new ShellContent { Content = new ContentPage() } } });
				var overflow = new Tab { Title = root.Title, Items = { new ShellContent { Content = root } } };
				tabs.Items.Add(overflow);
				shell.Items.Add(tabs);
				Shell.SetTabBarDisplayMode(shell, useMore ? TabBarDisplayMode.Automatic : TabBarDisplayMode.Sidebar);
				if (useMore)
					shell.CurrentItem = overflow;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(shell.CurrentPage);
				var controller = Assert.IsAssignableFrom<UITabBarController>(GetTabControllerBackingView(shell).NextResponder);
				if (!useMore && controller.TraitCollection.HorizontalSizeClass != UIUserInterfaceSizeClass.Regular)
					return;

				var section = shell.CurrentItem.Items[6];
				if (!useMore)
					shell.CurrentItem.CurrentItem = section;
				await OnNavigatedToAsync(root);
				var sectionNavigation = Assert.IsAssignableFrom<UINavigationController>(controller.ViewControllers[6]);
				var navigation = useMore ? controller.MoreNavigationController : sectionNavigation;
				if (useMore)
					Assert.Equal(UIUserInterfaceSizeClass.Compact, controller.TraitCollection.HorizontalSizeClass);
				else
					Assert.Same(navigation, controller.SelectedViewController);
				var nativeRoot = GetSectionRootController(root);
				await AssertEventually(() => navigation.TopViewController == nativeRoot &&
					nativeRoot.View.Window is not null);
				var destination = root;
				for (int i = 0; i < intermediatePages; i++)
				{
					var intermediate = new ContentPage();
					Shell.SetNavBarIsVisible(intermediate, false);
					await root.Navigation.PushAsync(intermediate, false);
					if (i == 0 && intermediatePages == 2)
						destination = intermediate;
				}
				var nativeDestination = destination == root ? nativeRoot :
					Assert.IsAssignableFrom<IPlatformViewHandler>(destination.Handler).ViewController;
				var stackBeforePop = navigation.ViewControllers;
				var destinationIndex = Array.IndexOf(stackBeforePop, nativeDestination);
				Assert.True(destinationIndex >= 0, "The pop destination must be on the native stack.");
				var retainedStack = stackBeforePop[..(destinationIndex + 1)];
				var detail = new ContentPage();
				Shell.SetNavBarIsVisible(detail, false);
				await root.Navigation.PushAsync(detail, false);
				var nativeDetail = Assert.IsAssignableFrom<IPlatformViewHandler>(detail.Handler).ViewController;
				Assert.Same(nativeDetail, navigation.TopViewController);

				using var interaction = new UIPercentDrivenInteractiveTransition();
				var transition = new FadeTransition();
				var request = new NavigationTransitionRequest(NavigationTransitionKind.Pop, detail, destination, transition,
					isInteractive: true, isBack: true, FlowDirection.LeftToRight);
				using var animator = new PageTransitionAnimator(request, transition, []);
				var previousDelegate = navigation.WeakDelegate;
				if (useMore)
				{
					if (useShellHandlerHierarchy)
						Assert.IsType<ShellItemHandler.MoreNavigationDelegate>(previousDelegate);
					else
						Assert.IsAssignableFrom<ShellItemRenderer>(previousDelegate);
				}
				using var driver = new PausedPopDelegate(animator, interaction, useMore ? previousDelegate : null);
				var removed = section.Stack.Count > 2 ? section.Stack[^2] : null;
				var destinations = new List<Page>();
				int detailDisappearing = 0;
				int removedAppearing = 0;
				shell.Navigated += OnNavigated;
				detail.Disappearing += OnDetailDisappearing;
				if (removed is not null)
					removed.Appearing += OnRemovedAppearing;
				navigation.WeakDelegate = driver;
				try
				{
					if (intermediatePages != 0)
						// UIKit can return null even when it starts the interactive pop.
						navigation.PopToViewController(nativeDestination, true);
					else
						Assert.Same(nativeDetail, navigation.PopViewController(true));
					await AssertEventually(() => navigation.GetTransitionCoordinator()?.IsInteractive == true);
					if (useMore)
						Assert.Null(sectionNavigation.GetTransitionCoordinator());
					Assert.Same(detail, section.Stack[^1]);
					Assert.Equal(retainedStack, navigation.ViewControllers);

					controller.View.SetNeedsLayout();
					controller.View.LayoutIfNeeded();
					Assert.False(Controls.Platform.TabBarDisplayModeExtensions.ReconcileMoreNavigationStack(
						controller, sectionNavigation, nativeRoot, section.Stack, useMore));
					Assert.Equal(retainedStack, navigation.ViewControllers);

					if (finish)
					{
						interaction.FinishInteractiveTransition();
						await AssertEventually(() => navigation.GetTransitionCoordinator() is null);
					}
				}
				finally
				{
					try
					{
						if (navigation.GetTransitionCoordinator()?.IsInteractive == true)
							interaction.CancelInteractiveTransition();
						await AssertEventually(() => navigation.GetTransitionCoordinator() is null);
					}
					finally
					{
						navigation.WeakDelegate = previousDelegate;
						shell.Navigated -= OnNavigated;
						detail.Disappearing -= OnDetailDisappearing;
						if (removed is not null)
							removed.Appearing -= OnRemovedAppearing;
					}
				}

				if (finish)
				{
					controller.View.SetNeedsLayout();
					controller.View.LayoutIfNeeded();
					Assert.Equal(retainedStack, navigation.ViewControllers);
					Assert.Equal(destination == root ? new Page[] { null } : new Page[] { null, destination }, section.Stack);
					Assert.Same(destination, shell.CurrentPage);
					if (intermediatePages == 2)
					{
						Assert.Same(destination, Assert.Single(destinations));
						Assert.Equal(1, detailDisappearing);
						Assert.Equal(0, removedAppearing);
						Assert.Null(detail.Handler);
						Assert.Null(removed.Handler);
					}
					return;
				}

				UIViewController[] expectedStack = [.. stackBeforePop, nativeDetail];
				Assert.Equal(expectedStack, navigation.ViewControllers);
				Assert.Same(navigation, nativeDetail.NavigationController);
				Assert.Equal(new Page[] { null, detail }, section.Stack);
				Assert.Same(detail, shell.CurrentPage);

				void OnNavigated(object sender, ShellNavigatedEventArgs args)
				{
					if (args.Source == ShellNavigationSource.Pop)
						destinations.Add(shell.CurrentPage);
				}
				void OnDetailDisappearing(object sender, EventArgs args) => detailDisappearing++;
				void OnRemovedAppearing(object sender, EventArgs args) => removedAppearing++;
			});
		}

		sealed class PausedPopDelegate(PageTransitionAnimator animator, UIPercentDrivenInteractiveTransition interaction, NSObject previous)
			: UINavigationControllerDelegate
		{
			[Export("navigationController:animationControllerForOperation:fromViewController:toViewController:")]
			public new IUIViewControllerAnimatedTransitioning GetAnimationControllerForOperation(
				UINavigationController controller, UINavigationControllerOperation operation,
				UIViewController from, UIViewController to)
			{
				if (previous is ShellItemHandler.MoreNavigationDelegate handler)
					handler.GetAnimationControllerForOperation(controller, operation, from, to);
				else if (previous is ShellItemRenderer renderer)
					renderer.MoreGetAnimationControllerForOperation(controller, operation, from, to);
				return animator;
			}

			[Export("navigationController:interactionControllerForAnimationController:")]
			public new IUIViewControllerInteractiveTransitioning GetInteractionControllerForAnimationController(
				UINavigationController controller, IUIViewControllerAnimatedTransitioning animationController) => interaction;

			public override void DidShowViewController(UINavigationController controller, [Transient] UIViewController shown, bool animated)
			{
				if (previous is ShellItemHandler.MoreNavigationDelegate handler)
					handler.DidShowViewController(controller, shown, animated);
				else if (previous is ShellItemRenderer renderer)
					renderer.DidShowViewController(controller, shown, animated);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TabDisplayModeTracksShellAndItemChanges(bool useShellHandlerHierarchy)
		{
			if (useShellHandlerHierarchy)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			var firstPage = new ContentPage();
			var secondPage = new ContentPage();
			Shell.SetNavBarIsVisible(firstPage, false);
			Shell.SetNavBarIsVisible(secondPage, false);
			var shell = await CreateTwoTabShellAsync(firstPage, secondPage);
			Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Automatic);

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnLoadedAsync(firstPage);
				await OnNavigatedToAsync(firstPage);
				var controller = Assert.IsAssignableFrom<UITabBarController>(
					GetTabControllerBackingView(shell).NextResponder);
				var item = shell.CurrentItem;
				var modern = OperatingSystem.IsIOSVersionAtLeast(18) || OperatingSystem.IsMacCatalystVersionAtLeast(18);

				if (!useShellHandlerHierarchy)
					Assert.Null(item.Handler);
				if (modern)
				{
					Assert.Equal(UITabBarControllerMode.TabSidebar, controller.Mode);
					Assert.False(controller.TraitOverrides.ContainsTrait<UITraitHorizontalSizeClass>());
				}

				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.TabBar);
				if (modern)
					Assert.Equal(UITabBarControllerMode.TabBar, controller.Mode);

				Shell.SetTabBarDisplayMode(item, TabBarDisplayMode.Default);
				if (modern && (OperatingSystem.IsMacCatalyst() || UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Pad))
					Assert.Equal(UIUserInterfaceSizeClass.Compact, controller.TraitCollection.HorizontalSizeClass);

				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
				if (modern && (OperatingSystem.IsMacCatalyst() || UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Pad))
					Assert.Equal(UIUserInterfaceSizeClass.Compact, controller.TraitCollection.HorizontalSizeClass);

				item.ClearValue(Shell.TabBarDisplayModeProperty);
				if (modern)
					Assert.Equal(UITabBarControllerMode.TabSidebar, controller.Mode);

				var added = new Tab { Title = "Added", Items = { new ShellContent { Content = new ContentPage() } } };
				item.Items.Add(added);
				Assert.Equal(3, controller.ViewControllers.Length);
				item.Items.Remove(added);
				Assert.Equal(2, controller.ViewControllers.Length);

				if (modern)
					controller.Sidebar.Hidden = true;
				item.CurrentItem = item.Items[1];
				await OnNavigatedToAsync(secondPage);
				Assert.Equal(1, (int)controller.SelectedIndex);
				if (modern)
				{
					controller.View.LayoutIfNeeded();
					Assert.True(controller.Sidebar.Hidden);
				}
				Shell.SetTabBarIsVisible(secondPage, false);
				if (modern)
				{
					Assert.True(controller.TabBarHidden);
					Assert.True(controller.Sidebar.Hidden);
					for (int i = 0; i < 2; i++)
					{
						controller.View.SetNeedsLayout();
						controller.View.LayoutIfNeeded();
						Assert.True(controller.TabBarHidden);
						Assert.True(controller.Sidebar.Hidden);
					}
				}
				Shell.SetTabBarIsVisible(secondPage, true);
				if (modern)
				{
					Assert.False(controller.TabBarHidden);
					Assert.False(controller.Sidebar.Hidden);
				}
			});
		}
	}
}
