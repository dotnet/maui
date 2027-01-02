using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Android.Graphics.Drawables;
using AndroidX.AppCompat.Graphics.Drawable;
using AndroidX.CoordinatorLayout.Widget;
using AndroidX.Core.View;
using AndroidX.DrawerLayout.Widget;
using AndroidX.RecyclerView.Widget;
using Google.Android.Material.AppBar;
using Google.Android.Material.Shape;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using AView = Android.Views.View;
using AViewStates = Android.Views.ViewStates;
using ImportantForAccessibility = Android.Views.ImportantForAccessibility;
using NativeShellHandler = Microsoft.Maui.Controls.Handlers.ShellHandler;

namespace Microsoft.Maui.DeviceTests
{
	public class StartupTrackingShellHandler : NativeShellHandler
	{
		public int TabLayoutAppearanceTrackerCreationCount { get; private set; }

		public int BottomNavAppearanceTrackerCreationCount { get; private set; }

		protected override IShellTabLayoutAppearanceTracker CreateTabLayoutAppearanceTracker(ShellSection shellSection)
		{
			TabLayoutAppearanceTrackerCreationCount++;
			return base.CreateTabLayoutAppearanceTracker(shellSection);
		}

		protected override IShellBottomNavViewAppearanceTracker CreateBottomNavViewAppearanceTracker(ShellItem shellItem)
		{
			BottomNavAppearanceTrackerCreationCount++;
			return base.CreateBottomNavViewAppearanceTracker(shellItem);
		}
	}

	[Category(TestCategory.Shell)]
	[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
	[Trait(RendererHandlerVariant.TraitName, RendererHandlerVariant.AndroidShellHandler)] // See RendererHandlerVariant.cs
	public partial class ShellHandlerTests_Shell : ShellTests
	{
		[Fact]
		public Task AppearanceChangeAfterDrawerDisposalDoesNotThrow() =>
			InvokeOnMainThreadAsync(() =>
			{
				SetupBuilder();
				var page = new ContentPage();
				var shell = new Shell { Items = { page } };
				Assert.Same(shell, page.FindParentOfType<Shell>());
				// Keep the drawer unattached and avoid the generic test helper's initial measurement.
				var handler = new NativeShellHandler();
				handler.SetMauiContext(MauiContext);
				handler.SetVirtualView(shell);
				var drawer = handler.PlatformView;

				try
				{
					drawer.Dispose();
					Assert.Equal(IntPtr.Zero, drawer.Handle);
					Assert.Same(handler, shell.Handler);

					((IShellController)shell).AppearanceChanged(page, false);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public async Task AppearanceChangeWithDisposedTopTabsDoesNotThrow()
		{
			SetupBuilder();

			var firstPage = new ContentPage { Title = "First" };
			var section = new ShellSection
			{
				Items =
				{
					new ShellContent { Title = "First", Content = firstPage },
					new ShellContent { Title = "Second", Content = new ContentPage { Title = "Second" } }
				}
			};
			var shell = await CreateShellAsync(shell =>
			{
				// A non-null appearance routes through SetAppearance, matching the theme-change crash.
				Shell.SetTitleColor(shell, Colors.Red);
				shell.CurrentItem = new FlyoutItem { Items = { section } };
			});

			await CreateHandlerAndAddToWindow<IWindowHandler>(shell, async handler =>
			{
				await AssertEventually(() => section.Handler is ShellSectionHandler { ContentTabLayout: not null });
				var sectionHandler = Assert.IsType<ShellSectionHandler>(section.Handler);
				var tabLayoutField = typeof(ShellSectionHandler).GetField("_contentTabLayout",
					System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
				Assert.NotNull(tabLayoutField);
				var liveTabLayout = sectionHandler.ContentTabLayout;

				// Dispose a stand-in rather than the attached TabLayout so handler cleanup still sees a live view.
				var staleTabLayout = new Google.Android.Material.Tabs.TabLayout(liveTabLayout.Context);
				staleTabLayout.Dispose();
				Assert.Equal(IntPtr.Zero, staleTabLayout.Handle);

				tabLayoutField.SetValue(sectionHandler, staleTabLayout);
				try
				{
					((IShellController)shell).AppearanceChanged(firstPage, false);
				}
				finally
				{
					tabLayoutField.SetValue(sectionHandler, liveTabLayout);
				}
			});
		}

		[Fact]
		public async Task ReattachingTopTabsPreservesShellBackgroundBrush()
		{
			if (!RuntimeFeature.UseMauiAndroidSystemBarBackgrounds || OperatingSystem.IsAndroidVersionAtLeast(35))
				return;

			SetupBuilder();

			var firstContent = new ShellContent { Content = new ContentPage { Title = "First" } };
			var secondContent = new ShellContent { Content = new ContentPage { Title = "Second" } };
			var section = new ShellSection { Items = { firstContent, secondContent } };
			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem { Items = { section } };
			});

			await CreateHandlerAndAddToWindow<IWindowHandler>(shell, async handler =>
			{
				var window = handler.PlatformView.Window;
				Assert.NotNull(window);
				await AssertEventually(() => section.Handler is ShellSectionHandler { ContentTabLayout: { IsShown: true } });
				var sectionHandler = Assert.IsType<ShellSectionHandler>(section.Handler);
				var toolbar = GetPlatformToolbar(handler);
				Assert.NotNull(toolbar);
				var appBar = toolbar.Parent.GetParentOfType<AppBarLayout>();
				Assert.NotNull(appBar);

				var blue = Colors.Blue.ToPlatform().ToArgb();
				int? AppBarColor() => ViewCompat.GetBackgroundTintList(appBar)?.DefaultColor
					?? (appBar.Background as MaterialShapeDrawable)?.FillColor?.DefaultColor;

#pragma warning disable CA1422 // Exercise the status bar API used by Android 14 and earlier.
				var originalColor = window.StatusBarColor;
				try
				{
					section.Items.Remove(secondContent);
					await AssertEventually(() => sectionHandler.ContentTabLayout is { Parent: null, IsAttachedToWindow: false });

					Shell.SetBackgroundColor(shell, Colors.Orange);
					Shell.SetBackground(shell, new SolidColorBrush(Colors.Blue));
					await AssertEventually(() => toolbar.IsShown && toolbar.Height > 0 &&
						AppBarColor() == blue && window.StatusBarColor == blue,
						message: "The visible toolbar did not apply the Shell background brush.");

					section.Items.Add(secondContent);
					await AssertEventually(() => sectionHandler.ContentTabLayout is { IsShown: true, Height: > 0 });

					Assert.Same(firstContent, section.CurrentItem);
					Assert.Equal(blue, AppBarColor());
					Assert.Equal(blue, window.StatusBarColor);
				}
				finally
				{
					window.SetStatusBarColor(new global::Android.Graphics.Color(originalColor));
				}
#pragma warning restore CA1422
			});
		}

		[Fact]
		public async Task SinglePageShellCreatesTabInfrastructureOnlyWhenNeeded()
		{
			SetupBuilder();

			var firstPage = new ContentPage();
			var firstContent = new ShellContent { Content = firstPage };
			var expectedBadgeText = "7";
			var section = new ShellSection
			{
				BadgeText = expectedBadgeText,
				Items = { firstContent }
			};
			var item = new FlyoutItem { Items = { section } };
			var secondSection = new ShellSection
			{
				Title = "Second section",
				Items = { new ShellContent { Content = new ContentPage() } }
			};
			var secondContent = new ShellContent
			{
				Title = "Second content",
				Content = new ContentPage()
			};
			var expectedTabBackground = Colors.Red;
			var shell = await CreateShellAsync(shell =>
			{
				Shell.SetBackgroundColor(shell, expectedTabBackground);
				shell.Items.Add(item);
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnLoadedAsync(firstPage);

				var shellHandler = Assert.IsType<StartupTrackingShellHandler>(shell.Handler);
				var itemHandler = Assert.IsType<ShellItemHandler>(item.Handler);
				var sectionHandler = Assert.IsType<ShellSectionHandler>(section.Handler);
				var sectionPager = sectionHandler.ViewPager;
				Assert.NotNull(sectionPager);
				Assert.True(sectionPager.IsAttachedToWindow);
				Assert.Equal(ImportantForAccessibility.No, sectionPager.ImportantForAccessibility);

				Assert.Null(itemHandler._tabbedViewManager);
				Assert.Null(itemHandler._shellItemAdapter);
				Assert.Null(itemHandler.BottomNavigationView);
				Assert.Null(sectionHandler.ContentTabLayout);
				Assert.Equal(0, shellHandler.BottomNavAppearanceTrackerCreationCount);
				Assert.Equal(0, shellHandler.TabLayoutAppearanceTrackerCreationCount);
				var topTabsContainer = shellHandler.PlatformView.FindViewById(Resource.Id.navigationlayout_toptabs);
				Assert.NotNull(topTabsContainer);
				Assert.Equal(AViewStates.Gone, topTabsContainer.Visibility);

				item.Items.Add(secondSection);
				section.Items.Add(secondContent);

				Assert.Same(sectionPager, sectionHandler.ViewPager);
				Assert.Equal(ImportantForAccessibility.Yes, sectionPager.ImportantForAccessibility);
				Assert.NotNull(itemHandler._tabbedViewManager);
				Assert.NotNull(sectionHandler.ContentTabLayout);
				var bottomBackground = Assert.IsType<ColorChangeRevealDrawable>(itemHandler.BottomNavigationView.Background);
				Assert.Equal(expectedTabBackground.ToPlatform(), bottomBackground.EndColor);
				var badge = itemHandler.BottomNavigationView.GetBadge(0);
				Assert.NotNull(badge);
				Assert.Equal(expectedBadgeText, badge.Text);
				var background = Assert.IsType<ColorDrawable>(sectionHandler.ContentTabLayout.Background);
				Assert.Equal(expectedTabBackground.ToPlatform(), background.Color);
				Assert.Equal(1, shellHandler.BottomNavAppearanceTrackerCreationCount);
				Assert.Equal(1, shellHandler.TabLayoutAppearanceTrackerCreationCount);

				var tabbedViewManager = itemHandler._tabbedViewManager;
				var shellItemAdapter = itemHandler._shellItemAdapter;
				var bottomNavigationView = itemHandler.BottomNavigationView;
				var contentTabLayout = sectionHandler.ContentTabLayout;

				item.Items.Remove(secondSection);
				section.Items.Remove(secondContent);
				Assert.Same(sectionPager, sectionHandler.ViewPager);
				Assert.Equal(ImportantForAccessibility.No, sectionPager.ImportantForAccessibility);
				Assert.Equal(AViewStates.Gone, topTabsContainer.Visibility);
				item.Items.Add(secondSection);
				section.Items.Add(secondContent);

				Assert.Same(tabbedViewManager, itemHandler._tabbedViewManager);
				Assert.Same(shellItemAdapter, itemHandler._shellItemAdapter);
				Assert.Same(bottomNavigationView, itemHandler.BottomNavigationView);
				Assert.Same(contentTabLayout, sectionHandler.ContentTabLayout);
				Assert.Equal(1, shellHandler.BottomNavAppearanceTrackerCreationCount);
				Assert.Equal(1, shellHandler.TabLayoutAppearanceTrackerCreationCount);
			});
		}

		[Fact]
		public async Task SwitchingShellItemsCreatesBottomTabsOnlyWhenNeeded()
		{
			SetupBuilder();

			var firstPage = new ContentPage();
			var firstItem = new FlyoutItem
			{
				Title = "First item",
				Items =
				{
					new ShellSection
					{
						Items = { new ShellContent { Content = firstPage } }
					}
				}
			};
			var secondPage = new ContentPage();
			var secondItem = new FlyoutItem
			{
				Title = "Second item",
				Items =
				{
					new ShellSection
					{
						Title = "First section",
						Items = { new ShellContent { Content = secondPage } }
					},
					new ShellSection
					{
						Title = "Second section",
						Items = { new ShellContent { Content = new ContentPage() } }
					}
				}
			};
			var expectedTabBackground = Colors.Blue;
			var shell = await CreateShellAsync(shell =>
			{
				Shell.SetTabBarBackgroundColor(secondItem, expectedTabBackground);
				shell.Items.Add(firstItem);
				shell.Items.Add(secondItem);
				shell.CurrentItem = firstItem;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnLoadedAsync(firstPage);

				var shellHandler = Assert.IsType<StartupTrackingShellHandler>(shell.Handler);
				Assert.Equal(0, shellHandler.BottomNavAppearanceTrackerCreationCount);

				shell.CurrentItem = secondItem;
				await OnLoadedAsync(secondPage);

				var itemHandler = Assert.IsType<ShellItemHandler>(secondItem.Handler);
				Assert.Equal(1, shellHandler.BottomNavAppearanceTrackerCreationCount);
				Assert.NotNull(itemHandler._tabbedViewManager);
				var background = Assert.IsType<ColorChangeRevealDrawable>(itemHandler.BottomNavigationView.Background);
				Assert.Equal(expectedTabBackground.ToPlatform(), background.EndColor);

				shell.CurrentItem = firstItem;
				await OnLoadedAsync(firstPage);

				itemHandler = Assert.IsType<ShellItemHandler>(firstItem.Handler);
				Assert.Equal(1, shellHandler.BottomNavAppearanceTrackerCreationCount);
				Assert.Null(itemHandler._tabbedViewManager);
				Assert.Null(itemHandler.BottomNavigationView);

				shell.CurrentItem = secondItem;
				await OnLoadedAsync(secondPage);

				itemHandler = Assert.IsType<ShellItemHandler>(secondItem.Handler);
				Assert.Equal(2, shellHandler.BottomNavAppearanceTrackerCreationCount);
				Assert.NotNull(itemHandler._tabbedViewManager);
			});
		}

		[Fact]
		public async Task SwitchingShellItemsRecreatesBottomNavAppearanceTracker()
		{
			SetupBuilder();

			var firstPage = new ContentPage();
			var firstItem = new FlyoutItem
			{
				Title = "First item",
				Items =
				{
					new ShellSection
					{
						Title = "First section",
						Items = { new ShellContent { Content = firstPage } }
					},
					new ShellSection
					{
						Title = "Second section",
						Items = { new ShellContent { Content = new ContentPage() } }
					}
				}
			};
			var secondPage = new ContentPage();
			var secondItem = new FlyoutItem
			{
				Title = "Second item",
				Items =
				{
					new ShellSection
					{
						Title = "First section",
						Items = { new ShellContent { Content = secondPage } }
					},
					new ShellSection
					{
						Title = "Second section",
						Items = { new ShellContent { Content = new ContentPage() } }
					}
				}
			};
			var expectedTabBackground = Colors.Blue;
			var shell = await CreateShellAsync(shell =>
			{
				Shell.SetTabBarBackgroundColor(firstItem, Colors.Red);
				Shell.SetTabBarBackgroundColor(secondItem, expectedTabBackground);
				shell.Items.Add(firstItem);
				shell.Items.Add(secondItem);
				shell.CurrentItem = firstItem;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnLoadedAsync(firstPage);

				var shellHandler = Assert.IsType<StartupTrackingShellHandler>(shell.Handler);
				Assert.Equal(1, shellHandler.BottomNavAppearanceTrackerCreationCount);

				shell.CurrentItem = secondItem;
				await OnLoadedAsync(secondPage);

				var itemHandler = Assert.IsType<ShellItemHandler>(secondItem.Handler);
				Assert.Equal(2, shellHandler.BottomNavAppearanceTrackerCreationCount);
				var background = Assert.IsType<ColorChangeRevealDrawable>(itemHandler.BottomNavigationView.Background);
				Assert.Equal(expectedTabBackground.ToPlatform(), background.EndColor);
			});
		}

		[Fact]
		public async Task ShellContainersDoNotGroupPageContentForTalkBack()
		{
			SetupBuilder();

			var label = new Label { Text = "First" };
			var tapLayout = new VerticalStackLayout { new Label { Text = "Tap" } };
			tapLayout.GestureRecognizers.Add(new TapGestureRecognizer());
			var describedLayout = new VerticalStackLayout { new Label { Text = "Described" } };
			SemanticProperties.SetDescription(describedLayout, "Group");
			var page = new ContentPage
			{
				Content = new VerticalStackLayout
				{
					new VerticalStackLayout { label, new Label { Text = "Second" } },
					tapLayout,
					describedLayout
				}
			};
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ShellContent { Content = page }));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnLoadedAsync(page);

				// TalkBack sees the navigation layout as a ScrollView and reads each of its important
				// children as one item, so an important Shell container would swallow every Label (#36304).
				var importantContainers = new List<string>();
				for (var parent = ((AView)label.Handler.PlatformView).Parent as AView;
					parent is not null && parent.Id != Resource.Id.navigation_layout;
					parent = parent.Parent as AView)
				{
					if (parent.IsImportantForAccessibility)
						importantContainers.Add(parent.GetType().Name);
				}

				Assert.Empty(importantContainers);

				// Layouts with a gesture or a description stay a single TalkBack item.
				Assert.True(((AView)tapLayout.Handler.PlatformView).IsImportantForAccessibility);
				Assert.True(((AView)describedLayout.Handler.PlatformView).IsImportantForAccessibility);
			});
		}

		[Fact]
		public async Task SwitchingShellItemsDoesNotAnimateSectionPager()
		{
			SetupBuilder();

			var firstPage = new ContentPage();
			var secondPage = new ContentPage();
			var firstItem = new FlyoutItem { Items = { new ShellContent { Content = firstPage } } };
			var secondItem = new FlyoutItem { Items = { new ShellContent { Content = secondPage } } };
			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(firstItem);
				shell.Items.Add(secondItem);
				shell.CurrentItem = firstItem;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnLoadedAsync(firstPage);

				shell.CurrentItem = secondItem;
				await OnLoadedAsync(secondPage);

				// A fade-out/fade-in between the old and new section shows the window background (#39831).
				var itemHandler = Assert.IsType<ShellItemHandler>(secondItem.Handler);
				var recyclerView = Assert.IsAssignableFrom<RecyclerView>(itemHandler._viewPager.GetChildAt(0));
				Assert.False(recyclerView.IsAnimating, "The section pager animated the ShellItem switch");
				Assert.Null(recyclerView.GetItemAnimator());
			});
		}

		[Fact]
		public async Task ResumingFragmentOfRemovedShellSectionDoesNotThrow()
		{
			SetupBuilder();

			var firstPage = new ContentPage();
			var removedSection = new ShellSection
			{
				Items = { new ShellContent { Content = new ContentPage() } }
			};
			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new ShellContent { Content = firstPage });
				shell.Items.Add(new FlyoutItem { Items = { removedSection } });
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnLoadedAsync(firstPage);

				// Removing a section disposes its renderer (see ShellItemHandler.UpdateSections).
				var renderer = ((IShellContext)shell.Handler).CreateShellSectionRenderer(removedSection);
				var fragment = Assert.IsType<ShellSectionWrapperFragment>(renderer.Fragment);
				renderer.Dispose();

				Assert.Null(Record.Exception(fragment.OnResume));
			});
		}

		protected override void SetupBuilder()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					// Register all standard handlers first (Layout, Image, Label, Page, Toolbar, MenuBar, etc.)
					SetupShellHandlers(handlers);
					// Override Shell with the new NativeShellHandler
					handlers.AddHandler(typeof(Controls.Shell), typeof(StartupTrackingShellHandler));
					handlers.AddHandler(typeof(ShellItem), typeof(ShellItemHandler));
					handlers.AddHandler(typeof(ShellSection), typeof(ShellSectionHandler));
					handlers.AddHandler(typeof(NavigationPage), typeof(NavigationViewHandler));
					handlers.AddHandler(typeof(Button), typeof(ButtonHandler));
					handlers.AddHandler(typeof(Entry), typeof(EntryHandler));
					handlers.AddHandler(typeof(Controls.ContentView), typeof(ContentViewHandler));
					handlers.AddHandler(typeof(ScrollView), typeof(ScrollViewHandler));
					handlers.AddHandler(typeof(CollectionView), typeof(CollectionViewHandler));
					handlers.AddHandler(typeof(TabbedPage), typeof(TabbedViewHandler));
					handlers.AddHandler(typeof(FlyoutPage), typeof(FlyoutViewHandler));
				});
			});
		}

		protected override void SetupShellTabColorsTest(Shell shell)
		{
			Shell.SetTabBarIsVisible(shell, true);
		}

		// NativeShellHandler uses MauiDrawerLayout (not ShellFlyoutRenderer), so cast to MauiDrawerLayout.
		protected override DrawerLayout GetDrawerLayout(IShellContext shellContext)
		{
			return (MauiDrawerLayout)shellContext.CurrentDrawerLayout;
		}

		// The base IsBackButtonVisible uses GetPlatformToolbar which has no NativeShellHandler branch.
		// NativeShellHandler nests the toolbar inside an outer CoordinatorLayout — walk up to find it.
		protected override bool IsBackButtonVisible(IElementHandler handler)
		{
			if (GetShellToolbar(handler)?.NavigationIcon is DrawerArrowDrawable drawerArrow)
				return drawerArrow.Progress == 1;

			return false;
		}

		protected override MaterialToolbar GetShellToolbar(IElementHandler handler)
		{
			// Direct NativeShellHandler: toolbar lives in nested CoordinatorLayout of shell.CurrentPage.
			if (handler is NativeShellHandler nativeShell)
			{
				var shell = nativeShell.VirtualView as Shell;
				var currentPage = shell?.CurrentPage;

				if (currentPage?.Handler?.PlatformView is AView pagePlatformView)
				{
					// Walk up CoordinatorLayouts — handler has nested coordinators;
					// the toolbar lives in the outer one (navigationlayout.axml).
					var coordinator = pagePlatformView.GetParentOfType<CoordinatorLayout>();
					while (coordinator is not null)
					{
						var toolbar = coordinator.GetFirstChildOfType<MaterialToolbar>();
						if (toolbar is not null)
							return toolbar;

						coordinator = (coordinator.Parent as AView)?.GetParentOfType<CoordinatorLayout>();
					}
				}

				return null;
			}

			// For page/navigation handlers (NavigationViewHandler, PageHandler, etc.):
			// use the handler's own MauiContext directly so modal pages find their own toolbar,
			// not the Shell's toolbar via the window content handler.
			return GetPlatformToolbar(handler.MauiContext);
		}
	}

	[Category(TestCategory.Modal)]
	[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
	[Trait(RendererHandlerVariant.TraitName, RendererHandlerVariant.AndroidShellHandler)] // See RendererHandlerVariant.cs
	public partial class ModalHandlerTests : ModalTests
	{
		protected override void SetupBuilder()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					// Register all standard handlers first
					SetupShellHandlers(handlers);
					handlers.AddHandler(typeof(NavigationPage), typeof(NavigationViewHandler));
					handlers.AddHandler(typeof(FlyoutPage), typeof(FlyoutViewHandler));
					handlers.AddHandler(typeof(TabbedPage), typeof(TabbedViewHandler));
					handlers.AddHandler<Window, WindowHandlerStub>();
					handlers.AddHandler<Entry, EntryHandler>();
					handlers.AddHandler(typeof(Controls.Shell), typeof(NativeShellHandler));
					handlers.AddHandler(typeof(ShellItem), typeof(ShellItemHandler));
					handlers.AddHandler(typeof(ShellSection), typeof(ShellSectionHandler));
					handlers.AddHandler(typeof(ScrollView), typeof(ScrollViewHandler));
				});
			});
		}

		// Modal pages pushed over Shell need platform-view traversal to find the modal's own toolbar.
		// GetPlatformToolbar(MauiContext) resolves to the Shell's NavigationRootManager and finds
		// the wrong toolbar (Shell nav toolbar with back button from secondPage).
		protected override bool IsBackButtonVisible(IElementHandler handler)
		{
			// For NavigationPage handlers, check its current page's view hierarchy.
			VisualElement visualElement = handler.VirtualView as VisualElement;
			if (visualElement is NavigationPage navPage)
				visualElement = navPage.CurrentPage;

			if (visualElement?.Handler?.PlatformView is AView platformView)
			{
				// Walk up CoordinatorLayouts starting from the page's platform view.
				// This stays within the modal's view hierarchy, not the Shell's.
				var coordinator = platformView.GetParentOfType<CoordinatorLayout>();
				while (coordinator is not null)
				{
					var toolbar = coordinator.GetFirstChildOfType<MaterialToolbar>();
					if (toolbar?.NavigationIcon is DrawerArrowDrawable drawerArrow)
						return drawerArrow.Progress == 1;

					coordinator = (coordinator.Parent as AView)?.GetParentOfType<CoordinatorLayout>();
				}
			}

			return false;
		}
	}

	[Category(TestCategory.Window)]
	[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
	[Trait(RendererHandlerVariant.TraitName, RendererHandlerVariant.AndroidShellHandler)] // See RendererHandlerVariant.cs
	public partial class WindowHandlerTests : WindowTests
	{
		protected override void SetupBuilder()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					// Register all standard handlers first
					SetupShellHandlers(handlers);
					handlers.AddHandler(typeof(Controls.Shell), typeof(NativeShellHandler));
					handlers.AddHandler(typeof(ShellItem), typeof(ShellItemHandler));
					handlers.AddHandler(typeof(ShellSection), typeof(ShellSectionHandler));
					handlers.AddHandler(typeof(NavigationPage), typeof(NavigationViewHandler));
					handlers.AddHandler(typeof(TabbedPage), typeof(TabbedViewHandler));
					handlers.AddHandler(typeof(FlyoutPage), typeof(FlyoutViewHandler));
					handlers.AddHandler(typeof(ReentrantFlyoutPage), typeof(ReentrantFlyoutViewHandler));
					handlers.AddHandler(typeof(Controls.ContentView), typeof(ContentViewHandler));
					handlers.AddHandler(typeof(ScrollView), typeof(ScrollViewHandler));
				});
			});
		}
	}
}
