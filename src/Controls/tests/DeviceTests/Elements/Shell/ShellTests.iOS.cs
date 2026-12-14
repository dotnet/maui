using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Microsoft.Maui.Controls.PlatformConfiguration;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using ObjCRuntime;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using Page = Microsoft.Maui.Controls.Page;
using ShellHandler = Microsoft.Maui.Controls.Handlers.Compatibility.ShellRenderer;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Shell)]
	public partial class ShellTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NavigatingToModalOnAnotherTabWithRegularPageSelectsDestinationTab(bool retainPrefix)
		{
			SetupBuilder();
			var route = nameof(NavigatingToModalOnAnotherTabWithRegularPageSelectsDestinationTab);
			var regularRoute = $"{route}Regular";
			var keepRoute = $"{route}Keep";
			Routing.RegisterRoute(route, typeof(ModalShellPage));
			Routing.RegisterRoute(regularRoute, typeof(ContentPage));
			Routing.RegisterRoute(keepRoute, typeof(ContentPage));

			try
			{
				var homeRoot = new ContentPage { Title = "Home" };
				var tab2Root = new ContentPage { Title = "Tab 2" };
				var tab3Root = new ContentPage { Title = "Tab 3" };
				var shell = await CreateShellAsync(shell =>
				{
					shell.Items.Add(new TabBar
					{
						Route = "Issue11430TabBar",
						Items =
						{
							new ShellContent { Route = "Issue11430Home", Content = homeRoot },
							new ShellContent { Route = "Issue11430Tab2", Content = tab2Root },
							new ShellContent { Route = "Issue11430Tab3", Content = tab3Root }
						}
					});
				});

				await CreateHandlerAndAddToWindow<ShellRenderer>(shell, async handler =>
				{
					await OnLoadedAsync(homeRoot);
					await shell.GoToAsync("//Issue11430TabBar/Issue11430Tab3").WaitAsync(TimeSpan.FromSeconds(5));
					await OnLoadedAsync(tab3Root);
					var targetSection = shell.CurrentItem.CurrentItem;
					var itemRenderer = Assert.IsType<ShellItemRenderer>(((IShellContext)handler).CurrentShellItemRenderer);
					var targetRenderer = Assert.IsType<ShellSectionRenderer>(itemRenderer.CurrentRenderer);

					if (retainPrefix)
					{
						await shell.GoToAsync(keepRoute).WaitAsync(TimeSpan.FromSeconds(5));
						await OnLoadedAsync(shell.CurrentPage).WaitAsync(TimeSpan.FromSeconds(5));
						Assert.Equal(2, targetSection.Navigation.NavigationStack.Count);
						Assert.Same(((IPlatformViewHandler)shell.CurrentPage.Handler).ViewController,
							targetRenderer.TopViewController);
					}

					// Capture the existing prefix, including KeepPage's controller, before adding the obsolete page.
					var expectedStack = targetSection.Navigation.NavigationStack.ToArray();
					var expectedControllers = targetRenderer.ViewControllers.ToArray();
					var expectedPage = shell.CurrentPage;
					Assert.Equal(retainPrefix ? 2 : 1, expectedStack.Length);
					Assert.Equal(expectedStack.Length, expectedControllers.Length);

					await shell.GoToAsync(regularRoute).WaitAsync(TimeSpan.FromSeconds(5));
					var obsoletePage = shell.CurrentPage;
					var obsoleteController = ((IPlatformViewHandler)obsoletePage.Handler).ViewController;
					await shell.GoToAsync("//Issue11430TabBar/Issue11430Tab2").WaitAsync(TimeSpan.FromSeconds(5));
					await OnLoadedAsync(tab2Root);
					Assert.Equal(expectedStack.Length + 1, targetSection.Navigation.NavigationStack.Count);
					Assert.NotSame(targetRenderer, itemRenderer.SelectedViewController);

					void AssertDestinationStack()
					{
						var stack = targetSection.Navigation.NavigationStack;
						var controllers = targetRenderer.ViewControllers;
						Assert.Equal(expectedStack.Length, stack.Count);
						Assert.Equal(expectedControllers.Length, controllers.Length);
						for (int i = 0; i < expectedStack.Length; i++)
						{
							Assert.Same(expectedStack[i], stack[i]);
							Assert.Same(expectedControllers[i], controllers[i]);
						}
						Assert.DoesNotContain(obsoletePage, stack);
						Assert.DoesNotContain(obsoleteController, controllers);
						Assert.Same(expectedControllers[expectedControllers.Length - 1], targetRenderer.TopViewController);
					}

					int modalPushes = 0;
					int modalPops = 0;
					EventHandler<ModalPushedEventArgs> modalPushed = (_, _) => modalPushes++;
					EventHandler<ModalPoppedEventArgs> modalPopped = (_, _) => modalPops++;
					shell.Window.ModalPushed += modalPushed;
					shell.Window.ModalPopped += modalPopped;
					try
					{
						var destinationRoute = retainPrefix ? $"{keepRoute}/{route}" : route;
						await shell.GoToAsync($"//Issue11430TabBar/Issue11430Tab3/{destinationRoute}").WaitAsync(TimeSpan.FromSeconds(5));
					}
					finally
					{
						shell.Window.ModalPushed -= modalPushed;
						shell.Window.ModalPopped -= modalPopped;
					}

					Assert.Equal(1, modalPushes);
					Assert.Equal(0, modalPops);
					var modalPage = Assert.IsType<ModalShellPage>(shell.CurrentPage);
					await OnLoadedAsync(modalPage).WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Same(targetSection, shell.CurrentItem.CurrentItem);
					Assert.Same(targetRenderer, itemRenderer.SelectedViewController);
					Assert.Same(modalPage, Assert.Single(shell.Navigation.ModalStack));
					Assert.NotNull(GetModalWrapper(modalPage).PresentingViewController);
					await AssertEventually(() => targetRenderer.ViewControllers.Length == expectedControllers.Length);
					AssertDestinationStack();

					await shell.GoToAsync("..", false).WaitAsync(TimeSpan.FromSeconds(5));

					Assert.Same(expectedPage, shell.CurrentPage);
					Assert.Same(targetRenderer, itemRenderer.SelectedViewController);
					await AssertEventually(() => targetRenderer.ViewControllers.Length == expectedControllers.Length);
					AssertDestinationStack();
					Assert.Empty(shell.Navigation.ModalStack);
				});
			}
			finally
			{
				Routing.UnRegisterRoute(route);
				Routing.UnRegisterRoute(regularRoute);
				Routing.UnRegisterRoute(keepRoute);
			}
		}

		protected async Task OpenFlyout(ShellRenderer shellRenderer, TimeSpan? timeOut = null)
		{
			var flyoutView = GetFlyoutPlatformView(shellRenderer);
			shellRenderer.Shell.FlyoutIsPresented = true;

			await AssertEventually(() => flyoutView.Frame.X == 0, timeOut?.Milliseconds ?? 1000);

			return;
		}

		protected UIView GetFlyoutPlatformView(ShellRenderer shellRenderer)
		{
			var vcs = shellRenderer.ViewController;
			var flyoutContent = vcs.ChildViewControllers.OfType<ShellFlyoutContentRenderer>().First();
			return flyoutContent.View;
		}

#if !MACCATALYST
		[Fact(DisplayName = "Page Adjust When Top Tabs Are Present")]
		public async Task PageAdjustsWhenTopTabsArePresent()
		{
			SetupBuilder();
			var pageWithTopTabs = new ContentPage() { Content = new Label() { Text = "Page With Top Tabs" } };
			var pageWithoutTopTabs = new ContentPage() { Content = new Label() { Text = "Page With Bottom Tabs" } };

#pragma warning disable CS0618 // Type or member is obsolete
			pageWithTopTabs.On<iOS>().SetUseSafeArea(true);
			pageWithoutTopTabs.On<iOS>().SetUseSafeArea(true);
#pragma warning restore CS0618 // Type or member is obsolete

			var mainTab1 = new Tab()
			{
				Items =
				{
					new ShellContent() { Content = pageWithTopTabs, Title = "tab 1" },
					new ShellContent() { Content = new ContentPage(), Title = "tab 2" }
				}
			};

			var mainTab2 = new Tab()
			{
				Items =
				{
					new ShellContent() { Content = pageWithoutTopTabs, Title = "tab 3"  }
				}
			};

			var shell = new Shell()
			{
				Items = { mainTab1, mainTab2 }
			};

			await CreateHandlerAndAddToWindow<ShellRenderer>(shell, async (handler) =>
			{
				await OnFrameSetToNotEmpty(pageWithTopTabs.Content);
				var boundsWithTopTabs = pageWithTopTabs.Content.GetPlatformViewBounds();
				shell.CurrentItem = mainTab2;
				await OnFrameSetToNotEmpty(pageWithoutTopTabs.Content);
				var boundsWithoutTopTabs = pageWithoutTopTabs.Content.GetPlatformViewBounds();
				Assert.Equal(ShellSectionRootRenderer.HeaderHeight, (boundsWithTopTabs.Top - boundsWithoutTopTabs.Top), 1);

				shell.CurrentItem = mainTab1;
				await OnFrameSetToNotEmpty(pageWithTopTabs.Content);

				var boundsWithTopTabsNavigatedBack = pageWithTopTabs.Content.GetPlatformViewBounds();
				Assert.Equal(boundsWithTopTabsNavigatedBack, boundsWithTopTabs);
			});
		}

		[Theory(DisplayName = "SafeArea works with both old and new APIs")]
		[InlineData(true)] // Use new SafeArea API
		[InlineData(false)] // Use old UseSafeArea API
		public async Task SafeAreaBehaviorConsistency(bool useNewApi)
		{
			SetupBuilder();
			var pageWithTopTabs = new ContentPage() { Content = new Label() { Text = "Page With Top Tabs" } };
			var pageWithoutTopTabs = new ContentPage() { Content = new Label() { Text = "Page With Bottom Tabs" } };

			if (useNewApi)
			{
				pageWithTopTabs.SafeAreaEdges = SafeAreaEdges.Container;
				pageWithoutTopTabs.SafeAreaEdges = SafeAreaEdges.Container;
			}
			else
			{
#pragma warning disable CS0618 // Type or member is obsolete
				pageWithTopTabs.On<iOS>().SetUseSafeArea(true);
				pageWithoutTopTabs.On<iOS>().SetUseSafeArea(true);
#pragma warning restore CS0618 // Type or member is obsolete
			}

			var mainTab1 = new Tab()
			{
				Items =
				{
					new ShellContent() { Content = pageWithTopTabs, Title = "tab 1" },
					new ShellContent() { Content = new ContentPage(), Title = "tab 2" }
				}
			};

			var mainTab2 = new Tab()
			{
				Items =
				{
					new ShellContent() { Content = pageWithoutTopTabs, Title = "tab 3"  }
				}
			};

			var shell = new Shell()
			{
				Items = { mainTab1, mainTab2 }
			};

			await CreateHandlerAndAddToWindow<ShellRenderer>(shell, async (handler) =>
			{
				await OnFrameSetToNotEmpty(pageWithTopTabs.Content);
				var boundsWithTopTabs = pageWithTopTabs.Content.GetPlatformViewBounds();
				shell.CurrentItem = mainTab2;
				await OnFrameSetToNotEmpty(pageWithoutTopTabs.Content);
				var boundsWithoutTopTabs = pageWithoutTopTabs.Content.GetPlatformViewBounds();

				// Both APIs should produce consistent results
				Assert.Equal(ShellSectionRootRenderer.HeaderHeight, (boundsWithTopTabs.Top - boundsWithoutTopTabs.Top), 1);

				shell.CurrentItem = mainTab1;
				await OnFrameSetToNotEmpty(pageWithTopTabs.Content);

				var boundsWithTopTabsNavigatedBack = pageWithTopTabs.Content.GetPlatformViewBounds();
				Assert.Equal(boundsWithTopTabsNavigatedBack, boundsWithTopTabs);
			});
		}

		[Fact(DisplayName = "Swiping Away Modal Propagates to Shell")]
		public async Task SwipingAwayModalPropagatesToShell()
		{
			SetupBuilder();
			var shell = await CreateShellAsync((shell) =>
			{
				shell.Items.Add(new ContentPage());
			});

			await CreateHandlerAndAddToWindow<ShellRenderer>(shell, async (handler) =>
			{
				var modalPage = new ContentPage();
				modalPage.On<iOS>().SetModalPresentationStyle(Controls.PlatformConfiguration.iOSSpecific.UIModalPresentationStyle.FormSheet);
				var platformWindow = MauiContext.GetPlatformWindow().RootViewController;

				await shell.Navigation.PushModalAsync(modalPage);

				var modalVC = GetModalWrapper(modalPage);
				int navigatedFired = 0;
				ShellNavigationSource? shellNavigationSource = null;
				var finishedNavigation = new TaskCompletionSource<bool>();
				shell.Navigated += ShellNavigated;

				modalVC.DidDismiss(null);
				await finishedNavigation.Task.WaitAsync(TimeSpan.FromSeconds(2));
				Assert.Equal(1, navigatedFired);
				Assert.Equal(ShellNavigationSource.PopToRoot, shellNavigationSource.Value);

				Assert.Empty(shell.Navigation.ModalStack);

				void ShellNavigated(object sender, ShellNavigatedEventArgs e)
				{
					navigatedFired++;
					shellNavigationSource = e.Source;
					finishedNavigation.SetResult(true);
				}
			});
		}

		[Fact(DisplayName = "Swiping Away Modal Removes Entire Navigation Page")]
		public async Task SwipingAwayModalRemovesEntireNavigationPage()
		{
			Routing.RegisterRoute(nameof(SwipingAwayModalRemovesEntireNavigationPage), typeof(ModalShellPage));

			SetupBuilder();
			var shell = await CreateShellAsync((shell) =>
			{
				shell.Items.Add(new ContentPage());
			});

			await CreateHandlerAndAddToWindow<ShellRenderer>(shell, async (handler) =>
			{
				var modalPage = new Controls.NavigationPage(new ContentPage());
				modalPage.On<iOS>().SetModalPresentationStyle(Controls.PlatformConfiguration.iOSSpecific.UIModalPresentationStyle.FormSheet);
				var platformWindow = MauiContext.GetPlatformWindow().RootViewController;

				await shell.Navigation.PushModalAsync(modalPage);
				await shell.GoToAsync(nameof(SwipingAwayModalRemovesEntireNavigationPage));
				await shell.GoToAsync(nameof(SwipingAwayModalRemovesEntireNavigationPage));
				await shell.GoToAsync(nameof(SwipingAwayModalRemovesEntireNavigationPage));

				var modalVC = GetModalWrapper(modalPage);
				int navigatedFired = 0;
				ShellNavigationSource? shellNavigationSource = null;
				var finishedNavigation = new TaskCompletionSource<bool>();
				shell.Navigated += ShellNavigated;

				modalVC.DidDismiss(null);
				await finishedNavigation.Task.WaitAsync(TimeSpan.FromSeconds(2));
				Assert.Equal(1, navigatedFired);
				Assert.Equal(ShellNavigationSource.PopToRoot, shellNavigationSource.Value);
				Assert.Empty(shell.Navigation.ModalStack);

				void ShellNavigated(object sender, ShellNavigatedEventArgs e)
				{
					navigatedFired++;
					shellNavigationSource = e.Source;
					finishedNavigation.SetResult(true);
				}
			});
		}

		[Fact(DisplayName = "Clicking BackButton Fires Correct Navigation Events")]
		public async Task ShellWithFlyoutDisabledDoesntRenderFlyout()
		{
			SetupBuilder();
			var shell = await CreateShellAsync((shell) =>
			{
				shell.Items.Add(new ContentPage());
			});


			await CreateHandlerAndAddToWindow<ShellRenderer>(shell, async (handler) =>
			{
				var secondPage = new ContentPage();
				await shell.Navigation.PushAsync(new ContentPage())
					.WaitAsync(TimeSpan.FromSeconds(2));

				IShellContext shellContext = handler;
				var sectionRenderer = (shellContext.CurrentShellItemRenderer as ShellItemRenderer)
					.CurrentRenderer as ShellSectionRenderer;

				int navigatingFired = 0;
				int navigatedFired = 0;
				var finishedNavigation = new TaskCompletionSource<bool>();
				ShellNavigationSource? shellNavigationSource = null;

				shell.Navigating += ShellNavigating;
				shell.Navigated += ShellNavigated;
				sectionRenderer.SendPop();
				await finishedNavigation.Task.WaitAsync(TimeSpan.FromSeconds(2));
				Assert.Equal(1, navigatingFired);
				Assert.Equal(1, navigatedFired);
				Assert.Equal(ShellNavigationSource.PopToRoot, shellNavigationSource.Value);

				void ShellNavigated(object sender, ShellNavigatedEventArgs e)
				{
					navigatedFired++;
					shellNavigationSource = e.Source;
					finishedNavigation.SetResult(true);
				}

				void ShellNavigating(object sender, ShellNavigatingEventArgs e)
				{
					navigatingFired++;
				}
			});
		}

		[Fact(DisplayName = "Pushing While a Pop Is Animating Keeps the Pushed and Root Pages")]
		public async Task PushDuringPopKeepsPushedAndRootPages()
		{
			SetupBuilder();
			var rootPage = new ContentPage() { Content = new Label() { Text = "Root" } };
			var shell = await CreateShellAsync((shell) =>
			{
				shell.Items.Add(rootPage);
			});

			await CreateHandlerAndAddToWindow<ShellRenderer>(shell, async (handler) =>
			{
				var poppedPage = new ContentPage();
				var pushedPage = new ContentPage();
				await shell.Navigation.PushAsync(poppedPage).WaitAsync(TimeSpan.FromSeconds(2));

				var popTask = shell.Navigation.PopAsync();
				await AssertEventually(() => shell.Navigation.NavigationStack.Count == 1);
				Assert.False(popTask.IsCompleted);

				var pushTask = shell.Navigation.PushAsync(pushedPage);
				await Task.WhenAll(popTask, pushTask).WaitAsync(TimeSpan.FromSeconds(5));
				await OnLoadedAsync(pushedPage);
				await OnUnloadedAsync(rootPage.Content);

				Assert.Equal(new[] { null, pushedPage }, shell.Navigation.NavigationStack);
				Assert.NotNull(rootPage.Handler);

				await shell.Navigation.PopAsync().WaitAsync(TimeSpan.FromSeconds(5));
				await OnLoadedAsync(rootPage.Content);
			});
		}

		[Theory]
		[InlineData(true, true, false, false)]
		[InlineData(true, false, true, false)]
		[InlineData(true, false, false, true)]
		[InlineData(false, true, false, false)]
		[InlineData(false, false, true, false)]
		[InlineData(false, false, false, true)]
		public async Task InteractivePopGestureRespectsBackButtonPressed(bool navBarVisible, bool shellHandled, bool pageHandled, bool expectedShouldBegin)
		{
			SetupBuilder();
			var backPressOrder = new List<string>();
			var shell = new BackHandlingShell(shellHandled, () => backPressOrder.Add("Shell"))
			{
				CurrentItem = new ContentPage()
			};
			var backHandlingPage = new BackHandlingPage(pageHandled, () => backPressOrder.Add("Page"));
			Shell.SetNavBarIsVisible(backHandlingPage, navBarVisible);

			await CreateHandlerAndAddToWindow<ShellRenderer>(shell, async handler =>
			{
				await shell.Navigation.PushAsync(backHandlingPage).WaitAsync(TimeSpan.FromSeconds(2));

				IShellContext shellContext = handler;
				var sectionRenderer = Assert.IsType<ShellSectionRenderer>(
					Assert.IsType<ShellItemRenderer>(shellContext.CurrentShellItemRenderer).CurrentRenderer);
				var recognizer = sectionRenderer.InteractivePopGestureRecognizer;

				Assert.Equal(expectedShouldBegin, recognizer.Delegate.ShouldBegin(recognizer));
				Assert.Equal(shellHandled ? 0 : 1, backHandlingPage.BackButtonPressedCount);
				Assert.Equal(shellHandled ? new[] { "Shell" } : new[] { "Shell", "Page" }, backPressOrder);
			});
		}

		[Fact]
		public async Task InteractivePopGestureStateIsResetWhenRendererDisappears()
		{
			SetupBuilder();
			var backPressOrder = new List<string>();
			var shell = new BackHandlingShell(false, () => backPressOrder.Add("Shell"))
			{
				CurrentItem = new ContentPage()
			};
			var backHandlingPage = new BackHandlingPage(false, () => backPressOrder.Add("Page"));

			await CreateHandlerAndAddToWindow<ShellRenderer>(shell, async handler =>
			{
				await shell.Navigation.PushAsync(backHandlingPage).WaitAsync(TimeSpan.FromSeconds(2));

				IShellContext shellContext = handler;
				var sectionRenderer = Assert.IsType<ShellSectionRenderer>(
					Assert.IsType<ShellItemRenderer>(shellContext.CurrentShellItemRenderer).CurrentRenderer);
				var recognizer = sectionRenderer.InteractivePopGestureRecognizer;

				Assert.True(recognizer.Delegate.ShouldBegin(recognizer));
				backHandlingPage.BackHandled = true;
				sectionRenderer.BeginAppearanceTransition(false, false);
				sectionRenderer.EndAppearanceTransition();

				Assert.False(sectionRenderer.ShouldPopItem(sectionRenderer.NavigationBar, sectionRenderer.NavigationBar.TopItem));
				Assert.Equal(2, backHandlingPage.BackButtonPressedCount);
				Assert.Equal(new[] { "Shell", "Page", "Shell", "Page" }, backPressOrder);
			});
		}

		[Theory]
		[InlineData(false, true, true)]
		[InlineData(false, true, false)]
		[InlineData(true, true, true)]
		[InlineData(true, true, false)]
		[InlineData(true, false, true)]
		[InlineData(true, false, false)]
		public async Task ShellHandlerBackNavigationRespectsChildBackButtonPressed(bool useGesture, bool navBarVisible, bool pageHandled)
		{
			SetupShellHandlerHierarchy();

			var backPressOrder = new List<string>();
			var rootPage = new BackHandlingPage(false, () => backPressOrder.Add("Root")) { Title = "Root" };
			var childPage = new BackHandlingPage(pageHandled, () => backPressOrder.Add("Child")) { Title = "Child" };
			var shell = new BackHandlingShell(false, () => backPressOrder.Add("Shell"))
			{
				CurrentItem = rootPage
			};
			Shell.SetNavBarIsVisible(childPage, navBarVisible);

			await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, async handler =>
			{
				Assert.IsType<Controls.Handlers.ShellHandler>(shell.Handler);
				await OnLoadedAsync(rootPage);
				await shell.Navigation.PushAsync(childPage).WaitAsync(TimeSpan.FromSeconds(2));
				await OnNavigatedToAsync(childPage);

				var item = shell.CurrentItem;
				var section = item.CurrentItem;
				Assert.IsType<Controls.Handlers.ShellItemHandler>(item.Handler);
				var sectionHandler = Assert.IsType<Controls.Handlers.ShellSectionHandler>(section.Handler);
				Assert.IsType<Controls.Handlers.ShellContentHandler>(section.CurrentItem.Handler);
				var navController = sectionHandler._navigationController;
				var rootController = navController.ViewControllers[0];
				var childController = navController.TopViewController;

				// Shell represents its ShellContent root with a null navigation-stack entry.
				Assert.Same(rootPage, section.CurrentItem.Content);
				Assert.Equal(new Page[] { null, childPage }, shell.Navigation.NavigationStack);
				Assert.Equal(2, navController.ViewControllers.Length);

				if (useGesture)
				{
					var recognizer = navController.InteractivePopGestureRecognizer;
					Assert.Equal(!pageHandled, recognizer.Delegate.ShouldBegin(recognizer));
					Assert.Equal(1, childPage.BackButtonPressedCount);
					Assert.Equal(new Page[] { null, childPage }, shell.Navigation.NavigationStack);
					Assert.Equal(2, navController.ViewControllers.Length);
					Assert.Same(childPage, shell.CurrentPage);

					if (!pageHandled)
					{
						Assert.True(ShellHandlerNativeShouldPopItem(navController));
						Assert.Equal(1, childPage.BackButtonPressedCount);

						// Admission alone does not move UIKit's stack; complete the native pop.
						navController.PopViewController(animated: false);
					}
				}
				else
				{
					// Shell performs an allowed pop itself, so UIKit must not also pop the item.
					Assert.False(ShellHandlerNativeShouldPopItem(navController));
				}

				if (!pageHandled)
				{
					await AssertEventually(() =>
						shell.Navigation.NavigationStack.Count == 1 &&
						navController.ViewControllers.Length == 1);
				}

				Assert.Equal(pageHandled ? new Page[] { null, childPage } : new Page[] { null },
					shell.Navigation.NavigationStack);
				Assert.Equal(pageHandled ? 2 : 1, navController.ViewControllers.Length);
				Assert.Same(pageHandled ? childController : rootController, navController.TopViewController);
				Assert.Same(pageHandled ? childPage : rootPage, shell.CurrentPage);
				Assert.Equal(1, childPage.BackButtonPressedCount);
				Assert.Equal(0, rootPage.BackButtonPressedCount);
				Assert.Equal(new[] { "Shell", "Child" }, backPressOrder);
			});
		}

		[Fact]
		public async Task ShellHandlerCancelledInteractivePopRespectsSubsequentChildBackVeto()
		{
			SetupShellHandlerHierarchy();

			var backPressOrder = new List<string>();
			var rootPage = new BackHandlingPage(false, () => backPressOrder.Add("Root")) { Title = "Root" };
			var childPage = new BackHandlingPage(false, () => backPressOrder.Add("Child")) { Title = "Child" };
			var shell = new BackHandlingShell(false, () => backPressOrder.Add("Shell"))
			{
				CurrentItem = rootPage
			};

			await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, async handler =>
			{
				await OnLoadedAsync(rootPage);
				await shell.Navigation.PushAsync(childPage).WaitAsync(TimeSpan.FromSeconds(2));
				await OnNavigatedToAsync(childPage);

				var section = shell.CurrentItem.CurrentItem;
				var sectionHandler = Assert.IsType<Controls.Handlers.ShellSectionHandler>(section.Handler);
				var navController = sectionHandler._navigationController;
				var childController = navController.TopViewController;

				Assert.True(navController.InteractivePopGestureRecognizer.Delegate.ShouldBegin(
					navController.InteractivePopGestureRecognizer));
				Assert.Equal(1, childPage.BackButtonPressedCount);
				Assert.Equal(new Page[] { null, childPage }, shell.Navigation.NavigationStack);
				Assert.Equal(2, navController.ViewControllers.Length);
				Assert.Same(childController, navController.TopViewController);

				// UIKit reports the original top controller after canceling the interactive pop.
				navController.Delegate.DidShowViewController(navController, childController, false);
				childPage.BackHandled = true;

				Assert.False(ShellHandlerNativeShouldPopItem(navController));
				Assert.Equal(2, childPage.BackButtonPressedCount);
				Assert.Equal(0, rootPage.BackButtonPressedCount);
				Assert.Equal(new[] { "Shell", "Child", "Shell", "Child" }, backPressOrder);
				Assert.Equal(new Page[] { null, childPage }, shell.Navigation.NavigationStack);
				Assert.Equal(2, navController.ViewControllers.Length);
				Assert.Same(childController, navController.TopViewController);
			});
		}

		[Fact]
		public async Task ShellHandlerInteractivePopGestureReturnsFalseWhenChildDisconnectsSectionHandler()
		{
			SetupShellHandlerHierarchy();

			var backPressOrder = new List<string>();
			Controls.Handlers.ShellSectionHandler sectionHandler = null;
			var rootPage = new BackHandlingPage(false, () => backPressOrder.Add("Root")) { Title = "Root" };
			var childPage = new BackHandlingPage(false, () =>
			{
				backPressOrder.Add("Child");
				((IElementHandler)sectionHandler)?.DisconnectHandler();
			})
			{ Title = "Child" };
			var shell = new BackHandlingShell(false, () => backPressOrder.Add("Shell"))
			{
				CurrentItem = rootPage
			};

			await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, async handler =>
			{
				await OnLoadedAsync(rootPage);
				await shell.Navigation.PushAsync(childPage).WaitAsync(TimeSpan.FromSeconds(2));
				await OnNavigatedToAsync(childPage);

				var section = shell.CurrentItem.CurrentItem;
				sectionHandler = Assert.IsType<Controls.Handlers.ShellSectionHandler>(section.Handler);
				var recognizer = sectionHandler._navigationController.InteractivePopGestureRecognizer;

				Assert.False(recognizer.Delegate.ShouldBegin(recognizer));
				Assert.Null(section.Handler);
				Assert.Equal(1, childPage.BackButtonPressedCount);
				Assert.Equal(0, rootPage.BackButtonPressedCount);
				Assert.Equal(new[] { "Shell", "Child" }, backPressOrder);
			});
		}

		static bool ShellHandlerNativeShouldPopItem(UINavigationController controller) =>
			SendShellHandlerShouldPopItem(controller.Handle, Selector.GetHandle("navigationBar:shouldPopItem:"),
				controller.NavigationBar.Handle, controller.NavigationBar.TopItem.Handle);

		[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
		[return: MarshalAs(UnmanagedType.I1)]
		static extern bool SendShellHandlerShouldPopItem(IntPtr receiver, IntPtr selector, IntPtr navigationBar, IntPtr item);

		[Fact(DisplayName = "Cancel BackButton Navigation")]
		public async Task CancelBackButtonNavigation()
		{
			SetupBuilder();
			var shell = await CreateShellAsync((shell) =>
			{
				shell.Items.Add(new ContentPage());
			});


			await CreateHandlerAndAddToWindow<ShellRenderer>(shell, async (handler) =>
			{
				var secondPage = new ContentPage();
				await shell.Navigation.PushAsync(new ContentPage())
					.WaitAsync(TimeSpan.FromSeconds(2));

				IShellContext shellContext = handler;
				var sectionRenderer = (shellContext.CurrentShellItemRenderer as ShellItemRenderer)
					.CurrentRenderer as ShellSectionRenderer;

				int navigatingFired = 0;
				int navigatedFired = 0;
				ShellNavigationSource? shellNavigationSource = null;

				shell.Navigating += ShellNavigating;
				shell.Navigated += ShellNavigated;
				var finishedNavigation = new TaskCompletionSource<bool>();
				sectionRenderer.SendPop();

				// Give Navigated time to fire just in case
				await Task.Delay(100);
				Assert.Equal(1, navigatingFired);
				Assert.Equal(0, navigatedFired);
				Assert.False(shellNavigationSource.HasValue);

				void ShellNavigated(object sender, ShellNavigatedEventArgs e)
				{
					navigatedFired++;
				}

				void ShellNavigating(object sender, ShellNavigatingEventArgs e)
				{
					navigatingFired++;
					e.Cancel();
				}
			});
		}

		[Fact(DisplayName = "TitleView renders correctly")]
		public async Task TitleViewRendersCorrectly()
		{
			SetupBuilder();

			var expected = Colors.Red;

			var shellTitleView = new VerticalStackLayout { BackgroundColor = expected };
			var titleViewContent = new Label { Text = "TitleView" };
			shellTitleView.Children.Add(titleViewContent);

			var shell = await CreateShellAsync(shell =>
			{
				Shell.SetTitleView(shell, shellTitleView);

				shell.CurrentItem = new ContentPage();
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async (handler) =>
			{
				await Task.Delay(100);
				Assert.NotNull(shell.Handler);
				var platformShellTitleView = shellTitleView.ToPlatform();
				Assert.Equal(platformShellTitleView, GetTitleView(handler));
				Assert.NotEqual(platformShellTitleView.Frame, CGRect.Empty);
				Assert.Equal(platformShellTitleView.BackgroundColor.ToColor(), expected);
			});
		}

		[Fact(DisplayName = "TitleView can use constraints to expand area")]
		public async Task TitleViewConstraints()
		{
			// Skip on iOS 26+ due to UINavigationBar internal API changes
			// See: https://github.com/dotnet/maui/issues/33004
			if (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26))
				return;

			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					SetupShellHandlers(handlers);
					handlers.AddHandler(typeof(Shell), typeof(CustomShellHandler));
				});
			});

			var shellTitleView = new VerticalStackLayout { BackgroundColor = Colors.Green };
			var titleViewContent = new Label { Text = "Full Height TitleView" };
			shellTitleView.Children.Add(titleViewContent);

			var label = new Label { Text = "Page Content", Background = Colors.LightBlue };

			var shell = await CreateShellAsync(shell =>
			{
				Shell.SetTitleView(shell, shellTitleView);

				shell.CurrentItem = new ContentPage()
				{
					Content = new VerticalStackLayout
					{
						Background = Colors.Gray,
						Children = { label }
					}
				};
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async (handler) =>
			{
				await Task.Delay(50);
				var titleView = GetTitleView(handler) as UIView;
				var originalFrame = (handler as CustomShellHandler).PreviousFrame;
				var expandedFrame = titleView.Frame;
				var relativeTitleViewFrame = titleView.ConvertRectToView(titleView.Bounds, null);
				var uiLabel = label.ToPlatform();
				var relativeLabelFrame = uiLabel.ConvertRectToView(uiLabel.Bounds, null);

				// Make sure the titleView is touching the label. Happens by default on iPhone but not on iPad
				Assert.True(relativeTitleViewFrame.Bottom == relativeLabelFrame.Top);
				Assert.True(expandedFrame.Width > originalFrame.Width);
			});
		}

		class CustomShellHandler : ShellRenderer
		{
			protected override IShellNavBarAppearanceTracker CreateNavBarAppearanceTracker() => new CustomShellNavBarAppearanceTracker(this, base.CreateNavBarAppearanceTracker()) { handler = this };

			public CGRect PreviousFrame { get; set; }
		}

		class CustomShellNavBarAppearanceTracker : IShellNavBarAppearanceTracker
		{
			readonly IShellContext _context;
			readonly IShellNavBarAppearanceTracker _baseTracker;

			public CGRect previousFrame { get; set; } = CGRect.Empty;

			public CustomShellHandler handler { get; set; }

			public CustomShellNavBarAppearanceTracker(IShellContext context, IShellNavBarAppearanceTracker baseTracker)
			{
				_context = context;
				_baseTracker = baseTracker;
			}

			public void Dispose() => _baseTracker.Dispose();

			public void ResetAppearance(UINavigationController controller) => _baseTracker.ResetAppearance(controller);

			public void SetAppearance(UINavigationController controller, ShellAppearance appearance) => _baseTracker.SetAppearance(controller, appearance);

			public void SetHasShadow(UINavigationController controller, bool hasShadow) => _baseTracker.SetHasShadow(controller, hasShadow);

			public void UpdateLayout(UINavigationController controller)
			{
				UIView titleView = Shell.GetTitleView(_context.Shell.CurrentPage)?.Handler?.PlatformView as UIView ?? Shell.GetTitleView(_context.Shell)?.Handler?.PlatformView as UIView;

				UIView parentView = GetParentByType(titleView, typeof(UIKit.UIControl));

				if (parentView != null)
				{
					handler.PreviousFrame = parentView.Frame;

					// height constraint
					NSLayoutConstraint.Create(parentView, NSLayoutAttribute.Bottom, NSLayoutRelation.Equal, parentView.Superview, NSLayoutAttribute.Bottom, 1.0f, 0.0f).Active = true;
					NSLayoutConstraint.Create(parentView, NSLayoutAttribute.Top, NSLayoutRelation.Equal, parentView.Superview, NSLayoutAttribute.Top, 1.0f, 0.0f).Active = true;

					// width constraint
					NSLayoutConstraint.Create(parentView, NSLayoutAttribute.Leading, NSLayoutRelation.Equal, parentView.Superview, NSLayoutAttribute.Leading, 1.0f, 0.0f).Active = true;
					NSLayoutConstraint.Create(parentView, NSLayoutAttribute.Trailing, NSLayoutRelation.Equal, parentView.Superview, NSLayoutAttribute.Trailing, 1.0f, 0.0f).Active = true;
				}
				_baseTracker.UpdateLayout(controller);
			}

			static UIView GetParentByType(UIView view, Type type)
			{
				UIView currentView = view;

				while (currentView != null)
				{
					if (currentView.GetType().UnderlyingSystemType == type)
					{
						break;
					}

					currentView = currentView.Superview;
				}

				return currentView;
			}
		}

		internal Graphics.Rect GetFrameRelativeToFlyout(ShellRenderer shellRenderer, IView view)
		{
			var platformView = (view.Handler as IPlatformViewHandler).PlatformView;
			return platformView.GetFrameRelativeTo(GetFlyoutPlatformView(shellRenderer));
		}

		protected Task CheckFlyoutState(ShellRenderer renderer, bool result)
		{
			var platformView = GetFlyoutPlatformView(renderer);
			Assert.Equal(result, platformView.Frame.X == 0);
			return Task.CompletedTask;
		}

		internal Graphics.Rect GetFlyoutFrame(ShellRenderer shellRenderer)
		{
			var boundingbox = GetFlyoutPlatformView(shellRenderer).GetBoundingBox();

			return new Graphics.Rect(
				0,
				0,
				boundingbox.Width,
				boundingbox.Height);
		}


		protected async Task<double> ScrollFlyoutToBottom(ShellHandler shellHandler)
		{
			var platformView = GetFlyoutPlatformView(shellHandler);
			var scrollView = platformView.FindDescendantView<UIScrollView>();
			var bottomOffset = new CGPoint(0, scrollView.ContentSize.Height - scrollView.Bounds.Height + scrollView.ContentInset.Bottom);

			scrollView.SetContentOffset(bottomOffset, false);

			await Task.Delay(10);

			return bottomOffset.Y;
		}
#if IOS
		[Fact(DisplayName = "Back Button Text Has Correct Default")]
		public async Task BackButtonTextHasCorrectDefault()
		{
			// Skip on iOS 26+ due to UINavigationBar internal API changes
			// See: https://github.com/dotnet/maui/issues/33004
			if (OperatingSystem.IsIOSVersionAtLeast(26))
				return;

			SetupBuilder();
			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new ContentPage() { Title = "Page 1" };
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async (handler) =>
			{
				await OnLoadedAsync(shell.CurrentPage);
				await shell.Navigation.PushAsync(new ContentPage() { Title = "Page 2" });
				await OnNavigatedToAsync(shell.CurrentPage);

				await AssertEventually(() => GetBackButtonText(handler) == "Page 1");
			});
		}


		[Fact(DisplayName = "Back Button Behavior Text")]
		public async Task BackButtonBehaviorText()
		{
			// Skip on iOS 26+ due to UINavigationBar internal API changes
			// See: https://github.com/dotnet/maui/issues/33004
			if (OperatingSystem.IsIOSVersionAtLeast(26))
				return;

			SetupBuilder();
			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new ContentPage() { Title = "Page 1" };
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async (handler) =>
			{
				await OnLoadedAsync(shell.CurrentPage);

				var page2 = new ContentPage() { Title = "Page 2" };
				var page3 = new ContentPage() { Title = "Page 3" };

				Shell.SetBackButtonBehavior(page3, new BackButtonBehavior() { TextOverride = "Text Override" });
				await shell.Navigation.PushAsync(page2);
				await shell.Navigation.PushAsync(page3);

				await AssertEventually(() => GetBackButtonText(handler) == "Text Override");
				await shell.Navigation.PopAsync();
				await AssertEventually(() => GetBackButtonText(handler) == "Page 1");
			});
		}
#endif
#endif
		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task ShellHandlerInteractivePopPolicyIsCachedOnlyForTheSameTouch(bool initiallyHandled)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26) && !OperatingSystem.IsMacCatalystVersionAtLeast(26))
				return;

			SetupShellHandlerHierarchy();
			var backPressOrder = new List<string>();
			var rootPage = new BackHandlingPage(false, () => backPressOrder.Add("Root"));
			var childPage = new BackHandlingPage(initiallyHandled, () => backPressOrder.Add("Child"));
			var shell = new BackHandlingShell(false, () => backPressOrder.Add("Shell"))
			{
				CurrentItem = rootPage
			};

			await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, async handler =>
			{
				await OnLoadedAsync(rootPage);
				await shell.Navigation.PushAsync(childPage).WaitAsync(TimeSpan.FromSeconds(2));
				await OnNavigatedToAsync(childPage);

				Assert.IsType<Controls.Handlers.ShellHandler>(shell.Handler);
				Assert.IsType<Controls.Handlers.ShellItemHandler>(shell.CurrentItem.Handler);
				var section = shell.CurrentItem.CurrentItem;
				var sectionHandler = Assert.IsType<Controls.Handlers.ShellSectionHandler>(section.Handler);
				Assert.IsType<Controls.Handlers.ShellContentHandler>(section.CurrentItem.Handler);
				var navController = sectionHandler._navigationController;
				var edgeRecognizer = navController.InteractivePopGestureRecognizer;
				var contentRecognizer = navController.InteractiveContentPopGestureRecognizer;
				Assert.NotNull(edgeRecognizer);
				Assert.NotNull(contentRecognizer);
				var edgeDelegate = edgeRecognizer.Delegate;
				var contentDelegate = contentRecognizer.Delegate;
				Assert.NotNull(edgeDelegate);
				Assert.NotNull(contentDelegate);
				Assert.Same(edgeDelegate, contentDelegate);

				using var firstTouch = new TimestampedTouch(1);
				Assert.True(edgeDelegate.ShouldReceiveTouch(edgeRecognizer, firstTouch));
				Assert.Equal(!initiallyHandled, edgeDelegate.ShouldBegin(edgeRecognizer));
				Assert.Equal(1, childPage.BackButtonPressedCount);
				Assert.True(contentDelegate.ShouldReceiveTouch(contentRecognizer, firstTouch));
				Assert.Equal(!initiallyHandled, contentDelegate.ShouldBegin(contentRecognizer));
				Assert.Equal(1, childPage.BackButtonPressedCount);
				Assert.Equal(new[] { "Shell", "Child" }, backPressOrder);
				Assert.Equal(new Page[] { null, childPage }, shell.Navigation.NavigationStack);
				Assert.Equal(2, navController.ViewControllers.Length);

				childPage.BackHandled = !initiallyHandled;
				using var nextTouch = new TimestampedTouch(2);
				Assert.True(contentDelegate.ShouldReceiveTouch(contentRecognizer, nextTouch));
				Assert.Equal(initiallyHandled, contentDelegate.ShouldBegin(contentRecognizer));
				Assert.Equal(2, childPage.BackButtonPressedCount);
				Assert.True(edgeDelegate.ShouldReceiveTouch(edgeRecognizer, nextTouch));
				Assert.Equal(initiallyHandled, edgeDelegate.ShouldBegin(edgeRecognizer));
				Assert.Equal(2, childPage.BackButtonPressedCount);
				Assert.Equal(new[] { "Shell", "Child", "Shell", "Child" }, backPressOrder);
				Assert.Equal(0, rootPage.BackButtonPressedCount);
				Assert.Equal(new Page[] { null, childPage }, shell.Navigation.NavigationStack);
				Assert.Equal(2, navController.ViewControllers.Length);
				Assert.Same(rootPage, section.CurrentItem.Content);
				Assert.Same(childPage, shell.CurrentPage);
			});
		}

#if !MACCATALYST
#nullable enable annotations
		[Fact]
		public Task MoreTabAbsoluteRoutePreparesDestinationBeforeSelectionWithoutShellHandler() =>
			InvokeOnMainThreadAsync(async () =>
			{
				const string detailRoute = "unattached-more-tab-detail";
				const string subRoute = "unattached-more-tab-sub";
				Routing.RegisterRoute(detailRoute, typeof(ContentPage));
				Routing.RegisterRoute(subRoute, typeof(MoreTabQueryPage));
				try
				{
					var shell = new Shell();
					AddMoreTabs(shell);
					Assert.Null(shell.Handler);
					var tabs = shell.CurrentItem;
					var moreTab = tabs.Items[5];
					Assert.Same(tabs.Items[0], tabs.CurrentItem);
					var selection = new List<(Page Page, string? QueryId)>();
					tabs.PropertyChanged += OnSelectionChanged;
					try
					{
						await shell.GoToAsync($"//MoreTabs/Tab6/{detailRoute}/{subRoute}?id=destination", false)
							.WaitAsync(TimeSpan.FromSeconds(5));

						var observed = Assert.Single(selection);
						Assert.Same(Assert.IsType<MoreTabQueryPage>(shell.CurrentPage), observed.Page);
						Assert.Equal("destination", observed.QueryId);
					}
					finally
					{
						tabs.PropertyChanged -= OnSelectionChanged;
					}

					void OnSelectionChanged(object sender, PropertyChangedEventArgs args)
					{
						if (args.PropertyName == nameof(ShellItem.CurrentItem) && tabs.CurrentItem == moreTab)
							selection.Add((shell.CurrentPage, (shell.CurrentPage as MoreTabQueryPage)?.QueryId));
					}
				}
				finally
				{
					Routing.UnRegisterRoute(subRoute);
					Routing.UnRegisterRoute(detailRoute);
				}
			});

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task MoreTabAbsoluteRouteExposesQueriedDestinationAtSelection(bool useShellHandler, bool makeDetailModal)
		{
			if (useShellHandler)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			const string detailRoute = "attached-more-tab-detail";
			const string subRoute = "attached-more-tab-sub";
			MoreTabQueryPage? detail = null;
			MoreTabQueryPage? sub = null;
			var detailFactory = new MoreTabQueryPageFactory(() => detail = new MoreTabQueryPage());
			var subFactory = new MoreTabQueryPageFactory(() => sub = new MoreTabQueryPage());
			if (makeDetailModal)
			{
				subFactory.OnQuery = () => Shell.SetPresentationMode(Assert.IsType<MoreTabQueryPage>(detail), PresentationMode.ModalNotAnimated);
				Routing.RegisterRoute(detailRoute, detailFactory);
				Routing.RegisterRoute(subRoute, subFactory);
			}
			else
			{
				Routing.RegisterRoute(detailRoute, typeof(ContentPage));
				Routing.RegisterRoute(subRoute, typeof(MoreTabQueryPage));
			}
			try
			{
				var shell = await CreateShellAsync(AddMoreTabs);
				if (useShellHandler)
					await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, handler => VerifyAsync(handler));
				else
					await CreateHandlerAndAddToWindow<ShellRenderer>(shell, handler => VerifyAsync(handler));

				async Task VerifyAsync(IShellContext context)
				{
					await OnLoadedAsync(shell.CurrentPage);
					var tabs = shell.CurrentItem;
					var destination = tabs.Items[5];
					var root = (Page)destination.CurrentItem.Content;
					Assert.Same(tabs.Items[0], tabs.CurrentItem);
					Assert.Single(destination.Stack);
					var selections = new List<(Page Page, string? QueryId, IElementHandler? Handler, bool HasPreparedModalRoute)>();
					tabs.PropertyChanged += OnSelectionChanged;
					try
					{
						await shell.GoToAsync($"//MoreTabs/Tab6/{detailRoute}/{subRoute}?id=destination", false)
							.WaitAsync(TimeSpan.FromSeconds(5));

						var selected = Assert.Single(selections);
						var page = Assert.IsType<MoreTabQueryPage>(shell.CurrentPage);
						Assert.Equal("destination", page.QueryId);
						Assert.Equal(1, page.QueryCount);
						var pageHandler = Assert.IsAssignableFrom<IPlatformViewHandler>(page.Handler);
						if (makeDetailModal)
						{
							Assert.True(selected.HasPreparedModalRoute);
							Assert.Same(root, selected.Page);
							Assert.Single(destination.Stack);
							Assert.Same(sub, page);
							var modal = Assert.IsType<MoreTabQueryPage>(detail);
							Assert.Equal(new Page[] { modal, page }, shell.Navigation.ModalStack);
							var modalHandler = Assert.IsAssignableFrom<IPlatformViewHandler>(modal.Handler);
							await AssertEventually(() =>
								modalHandler.ViewController.ParentViewController is ControlsModalWrapper { PresentingViewController: not null } &&
								pageHandler.ViewController.ParentViewController is ControlsModalWrapper { PresentingViewController: not null });
							return;
						}

						Assert.Same(page, selected.Page);
						Assert.Equal("destination", selected.QueryId);
						Assert.Null(selected.Handler);
						Assert.Equal(3, destination.Stack.Count);
						Assert.Same(page, destination.Stack[2]);
						var tabBar = Assert.IsAssignableFrom<UITabBarController>(context.CurrentShellItemRenderer.ViewController);
						await AssertEventually(() => tabBar.MoreNavigationController.TopViewController == pageHandler.ViewController);
					}
					finally
					{
						subFactory.OnQuery = null;
						tabs.PropertyChanged -= OnSelectionChanged;
						while (shell.Navigation.ModalStack.Count > 0)
							await shell.Navigation.PopModalAsync(false).WaitAsync(TimeSpan.FromSeconds(5));
					}

					void OnSelectionChanged(object? sender, PropertyChangedEventArgs args)
					{
						if (args.PropertyName == nameof(ShellItem.CurrentItem) && tabs.CurrentItem == destination)
						{
							var page = shell.CurrentPage;
							bool hasPreparedModalRoute = detail is not null && sub is not null &&
								Shell.GetPresentationMode(detail) == PresentationMode.ModalNotAnimated &&
								!ShellSection.IsModal(sub) &&
								destination.Stack.Count == 1 && shell.Navigation.ModalStack.Count == 0;
							selections.Add((page, (page as MoreTabQueryPage)?.QueryId, page.Handler, hasPreparedModalRoute));
						}
					}
				}
			}
			finally
			{
				Routing.UnRegisterRoute(subRoute);
				Routing.UnRegisterRoute(detailRoute);
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task MoreTabAbsoluteRouteDoesNotAppearTransientRoot(bool useShellHandler, bool modal)
		{
			if (useShellHandler)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			var route = $"{nameof(MoreTabAbsoluteRouteDoesNotAppearTransientRoot)}{modal}";
			Routing.RegisterRoute(route, modal ? typeof(MoreTabModalPage) : typeof(ContentPage));
			try
			{
				var shell = await CreateShellAsync(AddMoreTabs);
				if (useShellHandler)
					await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, _ => VerifyAsync());
				else
					await CreateHandlerAndAddToWindow<ShellRenderer>(shell, _ => VerifyAsync());

				async Task VerifyAsync()
				{
					await OnLoadedAsync(shell.CurrentPage);
					var tabs = shell.CurrentItem;
					var moreTab = tabs.Items[5];
					var root = (Page)moreTab.CurrentItem.Content;
					int rootAppearances = 0;
					EventHandler redirect = (_, _) =>
					{
						rootAppearances++;
						tabs.CurrentItem = tabs.Items[0];
					};

					root.Appearing += redirect;
					try
					{
						await shell.GoToAsync($"//MoreTabs/Tab6/{route}", false).WaitAsync(TimeSpan.FromSeconds(5));
						Assert.Same(moreTab, tabs.CurrentItem);
						Assert.Equal(0, rootAppearances);
						if (modal)
						{
							Assert.IsType<MoreTabModalPage>(Assert.Single(shell.Navigation.ModalStack));
							Assert.Single(moreTab.Stack);
						}
						else
						{
							Assert.Empty(shell.Navigation.ModalStack);
							Assert.Equal(2, moreTab.Stack.Count);
							Assert.Same(moreTab.Stack[1], shell.CurrentPage);
						}
					}
					finally
					{
						root.Appearing -= redirect;
					}

					if (modal)
						await shell.Navigation.PopModalAsync(false).WaitAsync(TimeSpan.FromSeconds(5));
				}
			}
			finally
			{
				Routing.UnRegisterRoute(route);
			}
		}

		sealed class MoreTabModalPage : MoreTabQueryPage
		{
			public MoreTabModalPage() => Shell.SetPresentationMode(this, PresentationMode.ModalNotAnimated);
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(false, false, true)]
		[InlineData(true, false, true)]
		public async Task MoreTabAbsoluteRoutePresentsFirstModalBeforeSelectingRetainedStack(bool useShellHandler, bool replaceSuffix, bool pruneMiddle)
		{
			if (useShellHandler)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			const string detailRoute = "more-tab-first-modal-prefix";
			const string subRoute = "more-tab-first-modal-suffix";
			const string modalRoute = "more-tab-first-modal";
			var factory = new MoreTabQueryPageFactory(static () => new MoreTabModalPage());
			Routing.RegisterRoute(detailRoute, typeof(MoreTabQueryPage));
			Routing.RegisterRoute(subRoute, typeof(ContentPage));
			Routing.RegisterRoute(modalRoute, factory);
			try
			{
				var shell = await CreateShellAsync(AddMoreTabs);
				if (useShellHandler)
					await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, handler => VerifyAsync(handler));
				else
					await CreateHandlerAndAddToWindow<ShellRenderer>(shell, handler => VerifyAsync(handler));

				async Task VerifyAsync(IShellContext context)
				{
					await OnLoadedAsync(shell.CurrentPage);
					var tabBar = Assert.IsAssignableFrom<UITabBarController>(context.CurrentShellItemRenderer.ViewController);
					await shell.GoToAsync($"//MoreTabs/Tab6/{detailRoute}", false).WaitAsync(TimeSpan.FromSeconds(5));
					var detail = Assert.IsType<MoreTabQueryPage>(shell.CurrentPage);
					Page? retainedTop = null;
					if (replaceSuffix || pruneMiddle)
					{
						var more = tabBar.MoreNavigationController;
						var detailController = ((IPlatformViewHandler)detail.Handler).ViewController;
						await AssertEventually(() => more.TopViewController == detailController && more.GetTransitionCoordinator() is null);
						if (pruneMiddle)
						{
							var middle = new ContentPage();
							await shell.Navigation.PushAsync(middle, false).WaitAsync(TimeSpan.FromSeconds(5));
							var middleController = ((IPlatformViewHandler)middle.Handler).ViewController;
							await AssertEventually(() => more.TopViewController == middleController && more.GetTransitionCoordinator() is null);
						}
						await shell.GoToAsync(subRoute, false).WaitAsync(TimeSpan.FromSeconds(5));
						if (pruneMiddle)
							retainedTop = shell.CurrentPage;
						var subController = ((IPlatformViewHandler)shell.CurrentPage.Handler).ViewController;
						await AssertEventually(() => more.TopViewController == subController && more.GetTransitionCoordinator() is null);
					}

					await shell.GoToAsync("//MoreTabs/Tab1", false).WaitAsync(TimeSpan.FromSeconds(5));
					await AssertEventually(() => tabBar.SelectedIndex == 0 && tabBar.GetTransitionCoordinator() is null);

					var tabs = shell.CurrentItem;
					var moreTab = tabs.Items[5];
					Page[]? stackAtFirstModalQuery = null;
					factory.OnQuery = () => stackAtFirstModalQuery ??= moreTab.Stack.ToArray();
					var selection = new List<(Page CurrentPage, int ModalCount, int StackCount, string? Id)>();
					tabs.PropertyChanged += OnSelectionChanged;
					try
					{
						var prefix = pruneMiddle ? $"{detailRoute}/{subRoute}" : detailRoute;
						await shell.GoToAsync($"//MoreTabs/Tab6/{prefix}/{modalRoute}?id=new", false).WaitAsync(TimeSpan.FromSeconds(5));

						var modal = Assert.IsType<MoreTabModalPage>(Assert.Single(shell.Navigation.ModalStack));
						var observed = Assert.Single(selection);
						Assert.Same(modal, observed.CurrentPage);
						Assert.Equal(1, observed.ModalCount);
						Assert.Equal(pruneMiddle ? 3 : 2, observed.StackCount);
						Assert.Equal("new", observed.Id);
						Assert.Same(detail, moreTab.Stack[1]);
						if (pruneMiddle)
						{
							Assert.Same(retainedTop, moreTab.Stack[2]);
							Assert.Equal(moreTab.Stack.ToArray(), stackAtFirstModalQuery);
						}
					}
					finally
					{
						factory.OnQuery = null;
						tabs.PropertyChanged -= OnSelectionChanged;
						if (shell.Navigation.ModalStack.Count > 0)
							await shell.Navigation.PopModalAsync(false).WaitAsync(TimeSpan.FromSeconds(5));
					}

					void OnSelectionChanged(object sender, PropertyChangedEventArgs args)
					{
						if (args.PropertyName == nameof(ShellItem.CurrentItem) && tabs.CurrentItem == moreTab)
							selection.Add((shell.CurrentPage, moreTab.Navigation.ModalStack.Count, moreTab.Stack.Count, (shell.CurrentPage as MoreTabModalPage)?.QueryId));
					}
				}
			}
			finally
			{
				Routing.UnRegisterRoute(modalRoute);
				Routing.UnRegisterRoute(subRoute);
				Routing.UnRegisterRoute(detailRoute);
			}
		}

		[Theory]
		[InlineData(false, false, false, false, false, false)]
		[InlineData(false, true, false, false, false, false)]
		[InlineData(true, false, false, false, false, false)]
		[InlineData(true, true, false, false, false, false)]
		[InlineData(false, true, true, false, false, false)]
		[InlineData(true, true, true, false, false, false)]
		[InlineData(false, false, false, true, false, false)]
		[InlineData(true, false, false, true, false, false)]
		[InlineData(false, false, true, true, false, false)]
		[InlineData(true, false, true, true, false, false)]
		[InlineData(false, false, false, true, true, false)]
		[InlineData(true, false, false, true, true, false)]
		[InlineData(false, false, true, true, true, false)]
		[InlineData(true, false, true, true, true, false)]
		[InlineData(false, true, false, true, true, false)]
		[InlineData(true, true, true, true, true, false)]
		[InlineData(false, false, false, false, true, false)]
		[InlineData(true, false, false, false, true, false)]
		[InlineData(false, true, false, true, true, true)]
		[InlineData(true, true, false, true, true, true)]
		[InlineData(false, true, false, false, true, true)]
		[InlineData(true, true, false, false, true, true)]
		public async Task MoreTabAbsoluteRoutePreparesModalBeforeSelection(bool useShellHandler, bool extendModalStack, bool retainNonModalPrefix, bool replaceModal, bool dropNonModalSuffix, bool matchDormantContinuation)
		{
			if (useShellHandler)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			const string route = "more-tab-retained-modal";
			const string secondRoute = "more-tab-additional-modal";
			const string continuationRoute = "more-tab-modal-continuation";
			const string detailRoute = "more-tab-modal-prefix";
			MoreTabQueryPage? replacement = null;
			int replacementCreations = 0;
			var secondFactory = new MoreTabQueryPageFactory(() =>
			{
				if (!replaceModal)
					return new MoreTabModalPage();

				replacementCreations++;
				return replacement = new MoreTabQueryPage();
			});
			Routing.RegisterRoute(route, typeof(MoreTabModalPage));
			Routing.RegisterRoute(secondRoute, secondFactory);
			Routing.RegisterRoute(continuationRoute, matchDormantContinuation ? typeof(MoreTabQueryPage) : typeof(MoreTabModalPage));
			Routing.RegisterRoute(detailRoute, typeof(MoreTabQueryPage));
			try
			{
				var shell = await CreateShellAsync(AddMoreTabs);
				if (useShellHandler)
					await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, _ => VerifyAsync());
				else
					await CreateHandlerAndAddToWindow<ShellRenderer>(shell, _ => VerifyAsync());

				async Task VerifyAsync()
				{
					await OnLoadedAsync(shell.CurrentPage);
					MoreTabQueryPage? detail = null;
					if (retainNonModalPrefix)
					{
						await shell.GoToAsync($"//MoreTabs/Tab6/{detailRoute}?id=old-detail", false).WaitAsync(TimeSpan.FromSeconds(5));
						detail = Assert.IsType<MoreTabQueryPage>(shell.CurrentPage);
						Assert.Equal("old-detail", detail.QueryId);
					}
					else if (dropNonModalSuffix)
					{
						await shell.GoToAsync("//MoreTabs/Tab6", false).WaitAsync(TimeSpan.FromSeconds(5));
					}

					if (dropNonModalSuffix)
					{
						var obsoletePage = new ContentPage();
						await shell.Navigation.PushAsync(obsoletePage, false).WaitAsync(TimeSpan.FromSeconds(5));
						Assert.Same(obsoletePage, shell.CurrentPage);
					}

					Page? dormantContinuation = null;
					if (matchDormantContinuation)
					{
						dormantContinuation = new MoreTabQueryPage();
						Routing.SetRoute(dormantContinuation, continuationRoute);
						await shell.Navigation.PushAsync(dormantContinuation, false).WaitAsync(TimeSpan.FromSeconds(5));
					}

					if (retainNonModalPrefix || dropNonModalSuffix)
						await shell.GoToAsync("//MoreTabs/Tab1", false).WaitAsync(TimeSpan.FromSeconds(5));

					await shell.GoToAsync($"//MoreTabs/Tab1/{route}?id=old", false).WaitAsync(TimeSpan.FromSeconds(5));
					var modal = Assert.IsType<MoreTabModalPage>(Assert.Single(shell.Navigation.ModalStack));
					Assert.Equal("old", modal.QueryId);
					int modalQueryCount = modal.QueryCount;
					modal.Title = "Unsaved edit";
					var tabs = shell.CurrentItem;
					var moreTab = tabs.Items[5];
					Assert.Same(modal, Assert.Single(moreTab.Navigation.ModalStack));
					Assert.Equal(1 + (retainNonModalPrefix ? 1 : 0) + (dropNonModalSuffix ? 1 : 0) + (matchDormantContinuation ? 1 : 0), moreTab.Stack.Count);
					int? firstQueryModalCount = null;
					if (replaceModal)
					{
						secondFactory.OnQuery = () =>
						{
							firstQueryModalCount ??= shell.Navigation.ModalStack.Count;
							Shell.SetPresentationMode(replacement!, PresentationMode.ModalNotAnimated);
						};
					}
					int? detailQueryCount = detail?.QueryCount;
					var selection = new List<(Page Page, string Id, int ModalCount, int NonModalCount, string? DetailId)>();
					void OnSelectionChanged(object sender, PropertyChangedEventArgs args)
					{
						if (args.PropertyName == nameof(ShellItem.CurrentItem) && tabs.CurrentItem == moreTab)
							selection.Add((shell.CurrentPage, (moreTab.Navigation.ModalStack.FirstOrDefault() as MoreTabQueryPage)?.QueryId ?? string.Empty,
								moreTab.Navigation.ModalStack.Count, moreTab.Stack.Count, detail?.QueryId));
					}
					tabs.PropertyChanged += OnSelectionChanged;

					try
					{
						var targetModalRoute = replaceModal ? secondRoute : route;
						var destination = retainNonModalPrefix ? $"//MoreTabs/Tab6/{detailRoute}/{targetModalRoute}" : $"//MoreTabs/Tab6/{targetModalRoute}";
						if (extendModalStack)
							destination += $"/{(replaceModal || matchDormantContinuation ? continuationRoute : secondRoute)}?{targetModalRoute}.id=new";
						else
							destination += "?id=new";
						if (retainNonModalPrefix)
							destination += $"&{detailRoute}.id=new-detail";

						await shell.GoToAsync(destination, false).WaitAsync(TimeSpan.FromSeconds(5));

						Assert.Same(moreTab, shell.CurrentItem.CurrentItem);
						Assert.Equal((shell.CurrentPage, "new", extendModalStack ? 2 : 1, retainNonModalPrefix ? 2 : 1, retainNonModalPrefix ? "new-detail" : null), Assert.Single(selection));
						Assert.Equal(extendModalStack ? 2 : 1, shell.Navigation.ModalStack.Count);
						if (dormantContinuation != null)
						{
							Assert.Equal(continuationRoute, Routing.GetRoute(shell.CurrentPage));
							Assert.NotSame(dormantContinuation, shell.CurrentPage);
						}
						if (replaceModal)
						{
							Assert.Equal(0, firstQueryModalCount);
							Assert.NotSame(modal, shell.Navigation.ModalStack[0]);
							Assert.Same(replacement, shell.Navigation.ModalStack[0]);
							Assert.Equal(1, replacementCreations);
							Assert.Equal(secondRoute, Routing.GetRoute(shell.Navigation.ModalStack[0]));
						}
						else if (matchDormantContinuation)
						{
							Assert.NotSame(modal, shell.Navigation.ModalStack[0]);
							Assert.Equal(route, Routing.GetRoute(shell.Navigation.ModalStack[0]));
						}
						else
						{
							Assert.Same(modal, shell.Navigation.ModalStack[0]);
							Assert.Equal("Unsaved edit", modal.Title);
							Assert.Equal(modalQueryCount + 1, modal.QueryCount);
						}
						if (retainNonModalPrefix)
						{
							Assert.Same(detail, moreTab.Stack[1]);
							Assert.Equal(detailQueryCount + 1, detail?.QueryCount);
						}
					}
					finally
					{
						secondFactory.OnQuery = null;
						tabs.PropertyChanged -= OnSelectionChanged;
						while (shell.Navigation.ModalStack.Count > 0)
							await shell.Navigation.PopModalAsync(false).WaitAsync(TimeSpan.FromSeconds(5));
					}
				}
			}
			finally
			{
				Routing.UnRegisterRoute(detailRoute);
				Routing.UnRegisterRoute(continuationRoute);
				Routing.UnRegisterRoute(secondRoute);
				Routing.UnRegisterRoute(route);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task MoreTabAbsoluteRouteReplacesMatchingNonModalSuffixWithModalBeforeSelection(bool useShellHandler)
		{
			if (useShellHandler)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			const string prefixRoute = "more-modal-middle-prefix";
			const string obsoleteRoute = "more-modal-middle-obsolete";
			const string editRoute = "more-modal-middle-edit";
			const string continuationRoute = "more-modal-middle-continuation";
			Routing.RegisterRoute(prefixRoute, typeof(ContentPage));
			Routing.RegisterRoute(obsoleteRoute, typeof(ContentPage));
			Routing.RegisterRoute(editRoute, typeof(MoreTabModalPage));
			Routing.RegisterRoute(continuationRoute, typeof(MoreTabQueryPage));
			try
			{
				var shell = await CreateShellAsync(AddMoreTabs);
				if (useShellHandler)
					await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, handler => VerifyAsync(handler));
				else
					await CreateHandlerAndAddToWindow<ShellRenderer>(shell, handler => VerifyAsync(handler));

				async Task VerifyAsync(IShellContext context)
				{
					await OnLoadedAsync(shell.CurrentPage);
					await shell.GoToAsync("//MoreTabs/Tab6", false).WaitAsync(TimeSpan.FromSeconds(5));
					await shell.GoToAsync(prefixRoute, false).WaitAsync(TimeSpan.FromSeconds(5));
					var prefix = shell.CurrentPage;
					await shell.GoToAsync(obsoleteRoute, false).WaitAsync(TimeSpan.FromSeconds(5));
					await shell.Navigation.PushAsync(new ContentPage(), false).WaitAsync(TimeSpan.FromSeconds(5));
					await shell.GoToAsync(continuationRoute, false).WaitAsync(TimeSpan.FromSeconds(5));
					var oldContinuation = shell.CurrentPage;
					var oldController = ((IPlatformViewHandler)oldContinuation.Handler).ViewController;
					var tabs = shell.CurrentItem;
					var moreTab = tabs.CurrentItem;
					var tabBar = Assert.IsAssignableFrom<UITabBarController>(context.CurrentShellItemRenderer.ViewController);
					var more = tabBar.MoreNavigationController;
					await AssertEventually(() => more.TopViewController == oldController && more.GetTransitionCoordinator() is null);
					await shell.GoToAsync("//MoreTabs/Tab1", false).WaitAsync(TimeSpan.FromSeconds(5));
					await AssertEventually(() => tabBar.SelectedIndex == 0 && tabBar.GetTransitionCoordinator() is null);

					var selections = new List<(Page Current, Page[] Modals, Page[] NonModals)>();
					tabs.PropertyChanged += OnSelection;
					try
					{
						await shell.GoToAsync($"//MoreTabs/Tab6/{prefixRoute}/{editRoute}/{continuationRoute}?{editRoute}.id=edit&id=new", false)
							.WaitAsync(TimeSpan.FromSeconds(5));

						var (current, modals, nonModals) = Assert.Single(selections);
						Assert.Same(shell.CurrentPage, current);
						Assert.NotSame(oldContinuation, current);
						Assert.Equal("new", Assert.IsType<MoreTabQueryPage>(current).QueryId);
						Assert.Collection(modals,
							edit => Assert.Equal("edit", Assert.IsType<MoreTabModalPage>(edit).QueryId),
							continuation => Assert.Same(current, continuation));
						Assert.Same(prefix, Assert.Single(nonModals));
						Assert.All(modals, page =>
							Assert.DoesNotContain(((IPlatformViewHandler)page.Handler).ViewController, more.ViewControllers));
					}
					finally
					{
						tabs.PropertyChanged -= OnSelection;
						while (shell.Navigation.ModalStack.Count > 0)
							await shell.Navigation.PopModalAsync(false).WaitAsync(TimeSpan.FromSeconds(5));
					}

					void OnSelection(object? sender, PropertyChangedEventArgs args)
					{
						if (args.PropertyName == nameof(ShellItem.CurrentItem) && tabs.CurrentItem == moreTab)
							selections.Add((shell.CurrentPage, moreTab.Navigation.ModalStack.ToArray(), moreTab.Stack.Skip(1).ToArray()));
					}
				}
			}
			finally
			{
				Routing.UnRegisterRoute(continuationRoute);
				Routing.UnRegisterRoute(editRoute);
				Routing.UnRegisterRoute(obsoleteRoute);
				Routing.UnRegisterRoute(prefixRoute);
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task MoreTabAbsoluteRouteDismissesModalBeforeSelectingRetainedPage(bool useShellHandler, bool trimNonModalSuffix)
		{
			if (useShellHandler)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			const string detailRoute = "more-tab-return-to-retained-detail";
			const string suffixRoute = "more-tab-return-to-trimmed-suffix";
			const string detailPath = "//MoreTabs/Tab6/" + detailRoute;
			Routing.RegisterRoute(detailRoute, typeof(MoreTabQueryPage));
			Routing.RegisterRoute(suffixRoute, typeof(ContentPage));
			try
			{
				var shell = await CreateShellAsync(AddMoreTabs);
				if (useShellHandler)
					await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, handler => VerifyAsync(handler));
				else
					await CreateHandlerAndAddToWindow<ShellRenderer>(shell, handler => VerifyAsync(handler));

				async Task VerifyAsync(IShellContext context)
				{
					await OnLoadedAsync(shell.CurrentPage);
					var tabs = shell.CurrentItem;
					var moreTab = tabs.Items[5];
					var tabBar = Assert.IsAssignableFrom<UITabBarController>(context.CurrentShellItemRenderer.ViewController);
					var more = tabBar.MoreNavigationController;
					await shell.GoToAsync($"{detailPath}?id=old", false).WaitAsync(TimeSpan.FromSeconds(5));
					var detail = Assert.IsType<MoreTabQueryPage>(shell.CurrentPage);
					Assert.Equal("old", detail.QueryId);
					var detailController = ((IPlatformViewHandler)detail.Handler).ViewController;
					await AssertEventually(() => more.TopViewController == detailController && more.GetTransitionCoordinator() is null);

					Page? suffix = null;
					if (trimNonModalSuffix)
					{
						await shell.GoToAsync(suffixRoute, false).WaitAsync(TimeSpan.FromSeconds(5));
						suffix = shell.CurrentPage;
						Assert.Equal(suffixRoute, Routing.GetRoute(suffix));
						var suffixController = ((IPlatformViewHandler)suffix.Handler).ViewController;
						await AssertEventually(() => more.TopViewController == suffixController && more.GetTransitionCoordinator() is null);
					}
					await shell.GoToAsync("//MoreTabs/Tab1", false).WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Same(tabs.Items[0], tabs.CurrentItem);
					await AssertEventually(() => tabBar.SelectedIndex == 0 && tabBar.GetTransitionCoordinator() is null);

					var modal = new MoreTabModalPage();
					await shell.Navigation.PushModalAsync(modal, false).WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Same(modal, shell.CurrentPage);
					Assert.Same(modal, Assert.Single(moreTab.Navigation.ModalStack));
					Assert.Equal(trimNonModalSuffix ? 3 : 2, moreTab.Stack.Count);
					Assert.Same(detail, moreTab.Stack[1]);
					if (trimNonModalSuffix)
						Assert.Same(suffix, moreTab.Stack[2]);
					int queryCount = detail.QueryCount;
					Page? modalAtQuery = null;
					Page[]? stackAtQuery = null;
					detail.Queried = () =>
					{
						modalAtQuery = shell.Navigation.ModalStack.LastOrDefault();
						stackAtQuery = moreTab.Stack.ToArray();
					};

					var selections = new List<(Page Page, string Id, int ModalCount, int StackCount)>();
					void OnSelectionChanged(object sender, PropertyChangedEventArgs args)
					{
						if (args.PropertyName == nameof(ShellItem.CurrentItem) && tabs.CurrentItem == moreTab)
							selections.Add((shell.CurrentPage, detail.QueryId, moreTab.Navigation.ModalStack.Count, moreTab.Stack.Count));
					}

					tabs.PropertyChanged += OnSelectionChanged;
					try
					{
						await shell.GoToAsync($"{detailPath}?id=new", false).WaitAsync(TimeSpan.FromSeconds(5));

						var selection = Assert.Single(selections);
						Assert.Same(detail, selection.Page);
						Assert.Equal("new", selection.Id);
						Assert.Equal(0, selection.ModalCount);
						Assert.Equal(2, selection.StackCount);
						Assert.Same(detail, shell.CurrentPage);
						Assert.Empty(shell.Navigation.ModalStack);
						Assert.Equal(queryCount + 1, detail.QueryCount);
						Assert.Same(modal, modalAtQuery);
						Assert.Equal(new Page[] { null!, detail }, stackAtQuery);
					}
					finally
					{
						detail.Queried = null;
						tabs.PropertyChanged -= OnSelectionChanged;
						while (shell.Navigation.ModalStack.Count > 0)
							await shell.Navigation.PopModalAsync(false).WaitAsync(TimeSpan.FromSeconds(5));
					}
				}
			}
			finally
			{
				Routing.UnRegisterRoute(suffixRoute);
				Routing.UnRegisterRoute(detailRoute);
			}
		}

		[Theory]
		[InlineData(false, false, 0, 0)]
		[InlineData(false, false, 0, 1)]
		[InlineData(true, false, 0, 0)]
		[InlineData(true, false, 0, 1)]
		[InlineData(false, true, 0, 1)]
		[InlineData(true, true, 0, 1)]
		[InlineData(false, false, 1, 1)]
		[InlineData(true, false, 1, 1)]
		[InlineData(false, false, 2, 1)]
		[InlineData(true, false, 2, 1)]
		[InlineData(false, false, 1, 2)]
		[InlineData(true, false, 1, 2)]
		public async Task MoreTabAbsoluteRouteAppearsOnlyPreparedDestination(bool useShellHandler, bool switchFromAnotherMoreTab, int oldSuffixCount, int newSuffixCount)
		{
			if (useShellHandler)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			const string detailRoute = "populated-more-detail";
			const string subRoute = "populated-more-sub";
			const string replacedRoute = "populated-more-old-sub";
			const string extraRoute = "populated-more-extra";
			const string detailPath = "//MoreTabs/Tab6/" + detailRoute;
			Routing.RegisterRoute(detailRoute, typeof(MoreTabQueryPage));
			Routing.RegisterRoute(subRoute, typeof(ContentPage));
			Routing.RegisterRoute(replacedRoute, typeof(ContentPage));
			Routing.RegisterRoute(extraRoute, typeof(ContentPage));
			try
			{
				var shell = await CreateShellAsync(AddMoreTabs);
				if (useShellHandler)
					await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, handler => VerifyAsync(handler));
				else
					await CreateHandlerAndAddToWindow<ShellRenderer>(shell, handler => VerifyAsync(handler));

				async Task VerifyAsync(IShellContext context)
				{
					await OnLoadedAsync(shell.CurrentPage);
					var tabs = shell.CurrentItem;
					var moreTab = tabs.Items[5];
					var tabBar = Assert.IsAssignableFrom<UITabBarController>(context.CurrentShellItemRenderer.ViewController);
					var more = tabBar.MoreNavigationController;

					await shell.GoToAsync($"{detailPath}?id=old", false).WaitAsync(TimeSpan.FromSeconds(5));
					var detail = Assert.IsType<MoreTabQueryPage>(shell.CurrentPage);
					var detailController = ((IPlatformViewHandler)detail.Handler).ViewController;
					await AssertEventually(() => more.TopViewController == detailController && detailController.View.Window is not null);
					Assert.Equal("old", detail.QueryId);

					for (int i = 0; i < oldSuffixCount; i++)
					{
						await shell.GoToAsync(i == 0 ? replacedRoute : extraRoute, false).WaitAsync(TimeSpan.FromSeconds(5));
						var replacedController = ((IPlatformViewHandler)shell.CurrentPage.Handler).ViewController;
						await AssertEventually(() => more.TopViewController == replacedController && more.GetTransitionCoordinator() is null);
					}

					var previousTab = tabs.Items[switchFromAnotherMoreTab ? 6 : 0];
					await shell.GoToAsync($"//MoreTabs/{previousTab.Route}", false).WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Same(previousTab, tabs.CurrentItem);
					if (switchFromAnotherMoreTab)
					{
						var previousDetail = new ContentPage();
						await shell.Navigation.PushAsync(previousDetail, false).WaitAsync(TimeSpan.FromSeconds(5));
						var previousController = ((IPlatformViewHandler)previousDetail.Handler).ViewController;
						await AssertEventually(() => more.TopViewController == previousController);
					}
					else
					{
						await AssertEventually(() => tabBar.SelectedIndex == 0);
					}
					Assert.Same(detail, moreTab.Stack[1]);
					int queryCountBeforeSelection = detail.QueryCount;

					var observedIds = new List<string>();
					var selections = new List<(string Id, Page[] Stack)>();
					var queryTops = new List<Page>();
					var previousMoreControllers = more.ViewControllers;
					detail.Queried = () => queryTops.Add(moreTab.Navigation.NavigationStack[^1]);
					tabs.PropertyChanging += BeforeSelection;
					PropertyChangedEventHandler onSelectionChanged = (_, args) =>
					{
						if (args.PropertyName == nameof(ShellItem.CurrentItem) && tabs.CurrentItem == moreTab)
							selections.Add((detail.QueryId, moreTab.Stack.ToArray()));
					};
					void BeforeSelection(object? sender, Controls.PropertyChangingEventArgs args)
					{
						if (switchFromAnotherMoreTab && args.PropertyName == nameof(ShellItem.CurrentItem) &&
							tabs.CurrentItem == previousTab)
							Assert.Equal(previousMoreControllers, more.ViewControllers);
					}
					EventHandler onDetailAppearing = (_, _) =>
					{
						observedIds.Add(detail.QueryId);
						if (newSuffixCount > 0)
							tabs.CurrentItem = tabs.Items[0];
					};

					detail.Appearing += onDetailAppearing;
					tabs.PropertyChanged += onSelectionChanged;
					try
					{
						var suffix = newSuffixCount == 2 ? $"/{extraRoute}/{subRoute}" : newSuffixCount == 1 ? $"/{subRoute}" : string.Empty;
						var destination = newSuffixCount > 0 ? $"{detailPath}{suffix}?{detailRoute}.id=new" : $"{detailPath}?id=new";
						await shell.GoToAsync(destination, false).WaitAsync(TimeSpan.FromSeconds(5));
						Assert.Same(moreTab, tabs.CurrentItem);
						Assert.Same(detail, moreTab.Stack[1]);
						var selection = Assert.Single(selections);
						Assert.Equal("new", selection.Id);
						Assert.Equal(moreTab.Stack.ToArray(), selection.Stack);
						Assert.Equal(queryCountBeforeSelection + 1, detail.QueryCount);
						Assert.Same(shell.CurrentPage, Assert.Single(queryTops));

						if (newSuffixCount > 0)
						{
							Assert.Equal(newSuffixCount + 2, moreTab.Stack.Count);
							Assert.Equal(newSuffixCount == 2 ? new[] { detailRoute, extraRoute, subRoute } : new[] { detailRoute, subRoute },
								moreTab.Stack.Skip(1).Select(Routing.GetRoute));
							Assert.Same(moreTab.Stack[^1], shell.CurrentPage);
							Assert.Equal(subRoute, Routing.GetRoute(shell.CurrentPage));
							var subController = ((IPlatformViewHandler)shell.CurrentPage.Handler).ViewController;
							await AssertEventually(() => more.TopViewController == subController && subController.View.Window is not null);
							Assert.Empty(observedIds);
						}
						else
						{
							Assert.Equal(2, moreTab.Stack.Count);
							Assert.Same(detail, shell.CurrentPage);
							await AssertEventually(() => more.TopViewController == detailController && detailController.View.Window is not null);
							Assert.Equal(new[] { "new" }, observedIds);
						}
					}
					finally
					{
						detail.Queried = null;
						detail.Appearing -= onDetailAppearing;
						tabs.PropertyChanging -= BeforeSelection;
						tabs.PropertyChanged -= onSelectionChanged;
					}
				}
			}
			finally
			{
				Routing.UnRegisterRoute(extraRoute);
				Routing.UnRegisterRoute(replacedRoute);
				Routing.UnRegisterRoute(subRoute);
				Routing.UnRegisterRoute(detailRoute);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task MoreTabAbsoluteRouteReplacesEveryPushedPageBeforeSelection(bool useShellHandler)
		{
			if (useShellHandler)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			const string oldRoute = "replace-all-more-old";
			const string newRoute = "replace-all-more-new";
			Routing.RegisterRoute(oldRoute, typeof(ContentPage));
			Routing.RegisterRoute(newRoute, typeof(MoreTabQueryPage));
			try
			{
				var shell = await CreateShellAsync(AddMoreTabs);
				if (useShellHandler)
					await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, handler => VerifyAsync(handler));
				else
					await CreateHandlerAndAddToWindow<ShellRenderer>(shell, handler => VerifyAsync(handler));

				async Task VerifyAsync(IShellContext context)
				{
					await OnLoadedAsync(shell.CurrentPage);
					var tabs = shell.CurrentItem;
					var moreTab = tabs.Items[5];
					var tabBar = Assert.IsAssignableFrom<UITabBarController>(context.CurrentShellItemRenderer.ViewController);
					var more = tabBar.MoreNavigationController;
					await shell.GoToAsync("//MoreTabs/Tab6", false).WaitAsync(TimeSpan.FromSeconds(5));
					await OnLoadedAsync(shell.CurrentPage);
					await AssertEventually(() => more.TopViewController?.ViewIfLoaded?.Window is not null &&
						more.GetTransitionCoordinator() is null);
					await shell.GoToAsync(oldRoute, false).WaitAsync(TimeSpan.FromSeconds(5));
					var oldPage = shell.CurrentPage;
					var oldController = ((IPlatformViewHandler)oldPage.Handler).ViewController;
					await AssertEventually(() => more.TopViewController == oldController && more.GetTransitionCoordinator() is null);

					await shell.GoToAsync("//MoreTabs/Tab1", false).WaitAsync(TimeSpan.FromSeconds(5));
					await AssertEventually(() => tabBar.SelectedIndex == 0 && tabBar.GetTransitionCoordinator() is null);
					Assert.Equal(new Page[] { null!, oldPage }, moreTab.Stack);
					Assert.Contains(oldController, more.ViewControllers);

					var selections = new List<(Page Page, string? QueryId, Page[] Stack)>();
					void OnSelectionChanged(object? sender, PropertyChangedEventArgs args)
					{
						if (args.PropertyName == nameof(ShellItem.CurrentItem) && tabs.CurrentItem == moreTab)
							selections.Add((shell.CurrentPage, (shell.CurrentPage as MoreTabQueryPage)?.QueryId, moreTab.Stack.ToArray()));
					}

					tabs.PropertyChanged += OnSelectionChanged;
					try
					{
						await shell.GoToAsync($"//MoreTabs/Tab6/{newRoute}?id=replacement", false).WaitAsync(TimeSpan.FromSeconds(5));
					}
					finally
					{
						tabs.PropertyChanged -= OnSelectionChanged;
					}

					var replacement = Assert.IsType<MoreTabQueryPage>(shell.CurrentPage);
					var selection = Assert.Single(selections);
					Assert.Same(replacement, selection.Page);
					Assert.Equal("replacement", selection.QueryId);
					Assert.Equal(new Page[] { null!, replacement }, selection.Stack);
					var replacementController = ((IPlatformViewHandler)replacement.Handler).ViewController;
					await AssertEventually(() => more.TopViewController == replacementController && replacementController.View.Window is not null);
					Assert.DoesNotContain(oldController, more.ViewControllers);
				}
			}
			finally
			{
				Routing.UnRegisterRoute(newRoute);
				Routing.UnRegisterRoute(oldRoute);
			}
		}

		class MoreTabQueryPage : ContentPage, IQueryAttributable
		{
			public string QueryId { get; private set; } = string.Empty;
			public int QueryCount { get; private set; }
			public Action? Queried { get; set; }

			public void ApplyQueryAttributes(IDictionary<string, object> query)
			{
				QueryCount++;
				if (query.TryGetValue("id", out var id))
					QueryId = (string)id;
				Queried?.Invoke();
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task MoreTabRouteQueryCanInvalidateRetainedPrefixBeforeSelection(bool useShellHandler)
		{
			if (useShellHandler)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			const string detailRoute = "more-tab-invalidated-detail";
			const string subRoute = "more-tab-invalidating-sub";
			const string detailPath = "//MoreTabs/Tab6/" + detailRoute;
			var factory = new MoreTabQueryPageFactory();
			Routing.RegisterRoute(detailRoute, typeof(ContentPage));
			Routing.RegisterRoute(subRoute, factory);
			try
			{
				var shell = await CreateShellAsync(AddMoreTabs);
				if (useShellHandler)
					await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, handler => VerifyAsync(handler));
				else
					await CreateHandlerAndAddToWindow<ShellRenderer>(shell, handler => VerifyAsync(handler));

				async Task VerifyAsync(IShellContext context)
				{
					await OnLoadedAsync(shell.CurrentPage);
					var tabs = shell.CurrentItem;
					var destination = tabs.Items[5];
					var previous = tabs.Items[6];
					var tabBar = Assert.IsAssignableFrom<UITabBarController>(context.CurrentShellItemRenderer.ViewController);
					var more = tabBar.MoreNavigationController;
					await shell.GoToAsync(detailPath, false).WaitAsync(TimeSpan.FromSeconds(5));
					var oldDetail = shell.CurrentPage;
					var oldController = ((IPlatformViewHandler)oldDetail.Handler).ViewController;
					await AssertEventually(() => more.TopViewController == oldController && more.GetTransitionCoordinator() is null);
					await shell.GoToAsync("//MoreTabs/Tab7", false).WaitAsync(TimeSpan.FromSeconds(5));
					var previousDetail = new ContentPage();
					await shell.Navigation.PushAsync(previousDetail, false).WaitAsync(TimeSpan.FromSeconds(5));
					var previousController = ((IPlatformViewHandler)previousDetail.Handler).ViewController;
					await AssertEventually(() => more.TopViewController == previousController && more.GetTransitionCoordinator() is null);

					bool removed = false;
					factory.OnQuery = () =>
					{
						if (removed)
							return;

						Assert.Same(previous, tabs.CurrentItem);
						removed = true;
						destination.Navigation.RemovePage(oldDetail);
						Assert.Single(destination.Stack);
						Assert.Same(previousController, more.TopViewController);
					};
					var stacksAtSelection = new List<Page[]>();
					tabs.PropertyChanged += OnSelectionChanged;
					try
					{
						await shell.GoToAsync($"{detailPath}/{subRoute}?id=new", false).WaitAsync(TimeSpan.FromSeconds(5));
						Assert.True(removed);
						Assert.Single(Assert.Single(stacksAtSelection));
						Assert.Equal(new[] { detailRoute, subRoute }, destination.Stack.Skip(1).Select(Routing.GetRoute));
						Assert.NotSame(oldDetail, destination.Stack[1]);
						Assert.Same(previousDetail, Assert.Single(previous.Stack.Skip(1)));
						var controller = ((IPlatformViewHandler)shell.CurrentPage.Handler).ViewController;
						await AssertEventually(() => more.TopViewController == controller && controller.View.Window is not null);
						var detailController = ((IPlatformViewHandler)destination.Stack[1].Handler).ViewController;
						Assert.Equal(new[] { detailController, controller }, more.ViewControllers.TakeLast(2));
						Assert.DoesNotContain(previousController, more.ViewControllers);
						tabs.CurrentItem = previous;
						await AssertEventually(() => more.TopViewController == previousController);
					}
					finally
					{
						tabs.PropertyChanged -= OnSelectionChanged;
					}

					void OnSelectionChanged(object? sender, PropertyChangedEventArgs args)
					{
						if (args.PropertyName == nameof(ShellItem.CurrentItem) && tabs.CurrentItem == destination)
							stacksAtSelection.Add(destination.Stack.ToArray());
					}
				}
			}
			finally
			{
				Routing.UnRegisterRoute(subRoute);
				Routing.UnRegisterRoute(detailRoute);
			}
		}

		sealed class MoreTabQueryPageFactory(Func<MoreTabQueryPage>? createPage = null) : RouteFactory
		{
			public Action? OnQuery { get; set; }

			public override Element GetOrCreate()
			{
				var page = createPage?.Invoke() ?? new MoreTabQueryPage();
				page.Queried = OnQuery;
				return page;
			}

			public override Element GetOrCreate(IServiceProvider services) => GetOrCreate();
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task MoreTabAbsoluteRouteQueriesAlignedPrefixAfterMiddleRemoval(bool useShellHandler, bool selectInQuery)
		{
			if (useShellHandler)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			const string firstRoute = "more-tab-aligned-first";
			const string removedRoute = "more-tab-aligned-removed";
			const string lastRoute = "more-tab-aligned-last";
			Routing.RegisterRoute(firstRoute, typeof(MoreTabQueryPage));
			Routing.RegisterRoute(removedRoute, typeof(ContentPage));
			Routing.RegisterRoute(lastRoute, typeof(MoreTabQueryPage));
			try
			{
				var shell = await CreateShellAsync(AddMoreTabs);
				if (useShellHandler)
					await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, handler => VerifyAsync(handler));
				else
					await CreateHandlerAndAddToWindow<ShellRenderer>(shell, handler => VerifyAsync(handler));

				async Task VerifyAsync(IShellContext context)
				{
					await OnLoadedAsync(shell.CurrentPage);
					await shell.GoToAsync("//MoreTabs/Tab6", false).WaitAsync(TimeSpan.FromSeconds(5));
					await shell.GoToAsync(firstRoute, false).WaitAsync(TimeSpan.FromSeconds(5));
					var first = Assert.IsType<MoreTabQueryPage>(shell.CurrentPage);
					await shell.GoToAsync(removedRoute, false).WaitAsync(TimeSpan.FromSeconds(5));
					await shell.GoToAsync(lastRoute, false).WaitAsync(TimeSpan.FromSeconds(5));
					var last = Assert.IsType<MoreTabQueryPage>(shell.CurrentPage);
					var lastController = ((IPlatformViewHandler)last.Handler).ViewController;
					var moreTab = shell.CurrentItem.CurrentItem;
					var tabBar = Assert.IsAssignableFrom<UITabBarController>(context.CurrentShellItemRenderer.ViewController);
					var more = tabBar.MoreNavigationController;
					await AssertEventually(() => more.TopViewController == lastController && more.GetTransitionCoordinator() is null);
					await shell.GoToAsync("//MoreTabs/Tab1", false).WaitAsync(TimeSpan.FromSeconds(5));
					await AssertEventually(() => tabBar.SelectedIndex == 0);

					var observedStacks = new List<Page[]>();
					int appearances = 0;
					int? appearancesAtSelectionState = null;
					bool selectedInQuery = false;
					last.Appearing += OnLastAppearing;
					shell.PropertyChanged += OnShellPropertyChanged;
					first.Queried = () => observedStacks.Add(moreTab.Navigation.NavigationStack.Skip(1).ToArray());
					if (selectInQuery)
					{
						last.Queried = () =>
						{
							Assert.NotSame(moreTab, shell.CurrentItem.CurrentItem);
							shell.CurrentItem.CurrentItem = moreTab;
							selectedInQuery = true;
						};
					}

					try
					{
						await shell.GoToAsync($"//MoreTabs/Tab6/{firstRoute}/{lastRoute}?{firstRoute}.id=new&id=destination", false)
							.WaitAsync(TimeSpan.FromSeconds(5));
						Assert.Equal(new Page[] { first, last }, Assert.Single(observedStacks));
						Assert.Same(last, shell.CurrentPage);
						Assert.Equal(selectInQuery, selectedInQuery);
						await AssertEventually(() => more.TopViewController == lastController && lastController.View.Window is not null);
						Assert.Equal(1, appearancesAtSelectionState);
						Assert.Equal(1, appearances);
					}
					finally
					{
						last.Queried = null;
						first.Queried = null;
						shell.PropertyChanged -= OnShellPropertyChanged;
						last.Appearing -= OnLastAppearing;
					}

					void OnLastAppearing(object? sender, EventArgs args) => appearances++;

					void OnShellPropertyChanged(object? sender, PropertyChangedEventArgs args)
					{
						if (args.PropertyName == nameof(Shell.CurrentState) && shell.CurrentItem.CurrentItem == moreTab)
							appearancesAtSelectionState ??= appearances;
					}
				}
			}
			finally
			{
				Routing.UnRegisterRoute(lastRoute);
				Routing.UnRegisterRoute(removedRoute);
				Routing.UnRegisterRoute(firstRoute);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ShortensRetainedMoreStackBeforeSelection(bool useShellHandler)
		{
			if (useShellHandler)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			const string detailRoute = "shorten-more-detail";
			const string subRoute = "shorten-more-sub";
			const string detailPath = "//MoreTabs/Tab6/" + detailRoute;
			Routing.RegisterRoute(detailRoute, typeof(ContentPage));
			Routing.RegisterRoute(subRoute, typeof(ContentPage));
			try
			{
				var shell = await CreateShellAsync(AddMoreTabs);
				if (useShellHandler)
					await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, handler => VerifyAsync(handler));
				else
					await CreateHandlerAndAddToWindow<ShellRenderer>(shell, handler => VerifyAsync(handler));

				async Task VerifyAsync(IShellContext context)
				{
					await OnLoadedAsync(shell.CurrentPage);
					await shell.GoToAsync("//MoreTabs/Tab6", false).WaitAsync(TimeSpan.FromSeconds(5));
					await shell.GoToAsync(detailRoute, false).WaitAsync(TimeSpan.FromSeconds(5));
					var detail = shell.CurrentPage;
					await shell.GoToAsync(subRoute, false).WaitAsync(TimeSpan.FromSeconds(5));
					var tabBar = Assert.IsAssignableFrom<UITabBarController>(context.CurrentShellItemRenderer.ViewController);
					var more = tabBar.MoreNavigationController;
					var subController = ((IPlatformViewHandler)shell.CurrentPage.Handler).ViewController;
					await AssertEventually(() => more.TopViewController == subController && more.GetTransitionCoordinator() is null);

					var tabs = shell.CurrentItem;
					var moreTab = tabs.CurrentItem;
					await shell.GoToAsync("//MoreTabs/Tab1", false).WaitAsync(TimeSpan.FromSeconds(5));
					await AssertEventually(() => tabBar.SelectedIndex == 0);
					int? countAtSelection = null;
					Page? pageAtSelection = null;
					tabs.PropertyChanged += OnSelectionChanged;
					try
					{
						await shell.GoToAsync(detailPath, false).WaitAsync(TimeSpan.FromSeconds(5));
						Assert.Equal(2, countAtSelection);
						Assert.Same(detail, pageAtSelection);
						Assert.Same(detail, shell.CurrentPage);
						var detailController = ((IPlatformViewHandler)detail.Handler).ViewController;
						await AssertEventually(() => more.TopViewController == detailController);
					}
					finally
					{
						tabs.PropertyChanged -= OnSelectionChanged;
					}

					void OnSelectionChanged(object? sender, PropertyChangedEventArgs args)
					{
						if (args.PropertyName == nameof(ShellItem.CurrentItem) && tabs.CurrentItem == moreTab)
						{
							countAtSelection = moreTab.Stack.Count;
							pageAtSelection = shell.CurrentPage;
						}
					}
				}
			}
			finally
			{
				Routing.UnRegisterRoute(subRoute);
				Routing.UnRegisterRoute(detailRoute);
			}
		}

		[Fact]
		public async Task ShellHandlerBacksThroughInsertedPageOnMoreStack()
		{
			SetupShellHandlerHierarchy();
			var shell = await CreateShellAsync(AddMoreTabs);

			await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, async handler =>
			{
				await OnLoadedAsync(shell.CurrentPage);
				await shell.GoToAsync("//MoreTabs/Tab6", false).WaitAsync(TimeSpan.FromSeconds(5));

				var section = shell.CurrentItem.CurrentItem;
				var context = (IShellContext)handler;
				var tabBar = Assert.IsAssignableFrom<UITabBarController>(context.CurrentShellItemRenderer.ViewController);
				var more = tabBar.MoreNavigationController;
				var root = shell.CurrentPage;
				var sectionHandler = Assert.IsType<Controls.Handlers.ShellSectionHandler>(section.Handler);
				var rootController = sectionHandler._navigationController.ViewControllers[0];
				await AssertEventually(() => more.TopViewController == rootController && more.GetTransitionCoordinator() is null);

				var pushed = new ContentPage();
				await shell.Navigation.PushAsync(pushed, false).WaitAsync(TimeSpan.FromSeconds(5));
				var pushedController = ((IPlatformViewHandler)pushed.Handler).ViewController;
				await AssertEventually(() => more.TopViewController == pushedController && more.GetTransitionCoordinator() is null);

				var inserted = new ContentPage();
				section.Navigation.InsertPageBefore(inserted, pushed);
				var insertedController = ((IPlatformViewHandler)inserted.Handler).ViewController;
				if (OperatingSystem.IsIOSVersionAtLeast(16))
					Assert.NotNull(insertedController.NavigationItem.BackAction);

				await shell.Navigation.PopAsync(false).WaitAsync(TimeSpan.FromSeconds(5));
				await AssertEventually(() => shell.CurrentPage == inserted &&
					more.TopViewController == insertedController && more.GetTransitionCoordinator() is null);

				Assert.False(sectionHandler.SendPop(insertedController));
				await AssertEventually(() => shell.CurrentPage == root &&
					more.TopViewController == rootController && more.GetTransitionCoordinator() is null);
				Assert.Single(section.Stack);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task MoreTabAbsoluteRouteRetainsLastPageWhenReplacingEarlierPage(bool useShellHandler, bool pruneMiddle)
		{
			if (useShellHandler)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			const string detail = "more-tab-original-detail";
			const string middle = "more-tab-pruned-middle";
			const string replacement = "more-tab-replacement-detail";
			const string sub = "more-tab-retained-sub";
			const string tab = "//MoreTabs/Tab6";
			Routing.RegisterRoute(detail, typeof(MoreTabQueryPage));
			Routing.RegisterRoute(middle, typeof(ContentPage));
			Routing.RegisterRoute(replacement, typeof(ContentPage));
			Routing.RegisterRoute(sub, typeof(MoreTabAppearancePage));
			try
			{
				var shell = await CreateShellAsync(AddMoreTabs);
				if (useShellHandler)
					await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, handler => VerifyAsync((IShellContext)handler));
				else
					await CreateHandlerAndAddToWindow<ShellRenderer>(shell, handler => VerifyAsync((IShellContext)handler));

				async Task VerifyAsync(IShellContext context)
				{
					await OnLoadedAsync(shell.CurrentPage);
					var tabBar = Assert.IsAssignableFrom<UITabBarController>(context.CurrentShellItemRenderer.ViewController);
					var more = tabBar.MoreNavigationController;
					var moreSection = Assert.IsAssignableFrom<UINavigationController>(tabBar.ViewControllers[5]);
					var rootController = moreSection.ViewControllers[0];
					await shell.GoToAsync(tab, false).WaitAsync(TimeSpan.FromSeconds(5));
					await AssertEventually(() => more.TopViewController == rootController && more.GetTransitionCoordinator() is null);
					var root = shell.CurrentPage;
					await shell.GoToAsync($"{detail}?id=old-detail", false).WaitAsync(TimeSpan.FromSeconds(5));
					if (pruneMiddle)
						await shell.GoToAsync(middle, false).WaitAsync(TimeSpan.FromSeconds(5));
					await shell.GoToAsync($"{sub}?id=old", false).WaitAsync(TimeSpan.FromSeconds(5));
					var original = Assert.IsType<MoreTabAppearancePage>(shell.CurrentPage);
					var originalController = ((IPlatformViewHandler)original.Handler).ViewController;
					await AssertEventually(() => more.TopViewController == originalController && more.GetTransitionCoordinator() is null);
					var tabs = shell.CurrentItem;
					var moreTab = tabs.CurrentItem;
					var discarded = Assert.IsType<MoreTabQueryPage>(moreTab.Stack[1]);
					await shell.GoToAsync("//MoreTabs/Tab1", false).WaitAsync(TimeSpan.FromSeconds(5));
					await AssertEventually(() => tabBar.SelectedIndex == 0 && tabBar.GetTransitionCoordinator() is null);
					Assert.Equal("old", original.QueryId);
					Assert.Equal("old-detail", discarded.QueryId);
					int previousQueryCount = original.QueryCount;
					int discardedQueryCount = discarded.QueryCount;
					Page? prefixAtQuery = null;
					original.Queried = () => prefixAtQuery = moreTab.Navigation.NavigationStack[1];

					var appeared = new List<Page>();
					var selection = new List<(Page Prefix, string Id)>();
					int? appearanceCountBeforeSelection = null;
					int? appearanceCountAtCurrentState = null;
					MoreTabAppearancePage.Appeared = appeared.Add;
					tabs.PropertyChanging += OnSelectionChanging;
					tabs.PropertyChanged += OnSelectionChanged;
					shell.PropertyChanged += OnShellPropertyChanged;
					try
					{
						await shell.GoToAsync($"{tab}/{replacement}/{sub}?{detail}.id=discarded&id=new", false).WaitAsync(TimeSpan.FromSeconds(5));
						Assert.Same(original, shell.CurrentPage);
						Assert.Equal(replacement, Routing.GetRoute(shell.CurrentItem.CurrentItem.Stack[1]));
						Assert.Same(original, Assert.Single(appeared));
						Assert.Equal(0, appearanceCountBeforeSelection);
						Assert.Equal(1, appearanceCountAtCurrentState);
						var selected = Assert.Single(selection);
						Assert.Same(moreTab.Navigation.NavigationStack[1], selected.Prefix);
						Assert.Same(selected.Prefix, prefixAtQuery);
						Assert.Equal(replacement, Routing.GetRoute(selected.Prefix));
						Assert.Equal("new", selected.Id);
						Assert.Equal(previousQueryCount + 1, original.QueryCount);
						Assert.Equal(discardedQueryCount, discarded.QueryCount);

						await AssertEventually(() => more.TopViewController == originalController && more.GetTransitionCoordinator() is null);
						var replacementController = ((IPlatformViewHandler)selected.Prefix.Handler).ViewController;
						await shell.Navigation.PopAsync(false).WaitAsync(TimeSpan.FromSeconds(5));
						Assert.Same(selected.Prefix, shell.CurrentPage);
						await AssertEventually(() => more.TopViewController == replacementController && more.GetTransitionCoordinator() is null);
						if (OperatingSystem.IsIOSVersionAtLeast(16))
							Assert.NotNull(replacementController.NavigationItem.BackAction);

						if (useShellHandler)
							Assert.IsType<Controls.Handlers.ShellSectionHandler>(moreTab.Handler).SendPop(replacementController);
						else
							Assert.IsAssignableFrom<ShellSectionRenderer>(moreSection).SendPop(replacementController);

						await AssertEventually(() => shell.CurrentPage == root && more.TopViewController == rootController);
					}
					finally
					{
						shell.PropertyChanged -= OnShellPropertyChanged;
						tabs.PropertyChanged -= OnSelectionChanged;
						tabs.PropertyChanging -= OnSelectionChanging;
						MoreTabAppearancePage.Appeared = null;
						original.Queried = null;
					}

					void OnShellPropertyChanged(object? sender, PropertyChangedEventArgs args)
					{
						if (args.PropertyName == nameof(Shell.CurrentState) && tabs.CurrentItem == moreTab)
							appearanceCountAtCurrentState ??= appeared.Count;
					}

					void OnSelectionChanging(object? sender, Controls.PropertyChangingEventArgs args)
					{
						if (args.PropertyName == nameof(ShellItem.CurrentItem) && tabs.CurrentItem != moreTab)
							appearanceCountBeforeSelection ??= appeared.Count;
					}

					void OnSelectionChanged(object? sender, PropertyChangedEventArgs args)
					{
						if (args.PropertyName == nameof(ShellItem.CurrentItem) && tabs.CurrentItem == moreTab)
							selection.Add((moreTab.Navigation.NavigationStack[1], original.QueryId));
					}
				}
			}
			finally
			{
				Routing.UnRegisterRoute(sub);
				Routing.UnRegisterRoute(replacement);
				Routing.UnRegisterRoute(middle);
				Routing.UnRegisterRoute(detail);
			}
		}

		sealed class MoreTabAppearancePage : MoreTabQueryPage
		{
			public static Action<Page>? Appeared { get; set; }

			protected override void OnAppearing()
			{
				base.OnAppearing();
				Appeared?.Invoke(this);
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task MoreTabPopToRootCompletesAndAllowsSubsequentNavigation(bool useShellHandler, bool animated)
		{
			if (useShellHandler)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
					handlers.AddHandler(typeof(Shell), typeof(HeldPopShellRenderer))));

			var shell = await CreateShellAsync(AddMoreTabs);

			if (useShellHandler)
				await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, handler => VerifyAsync(handler));
			else
				await CreateHandlerAndAddToWindow<HeldPopShellRenderer>(shell, handler => VerifyAsync(handler));

			async Task VerifyAsync(IShellContext context)
			{
				await OnLoadedAsync(shell.CurrentPage);
				await shell.GoToAsync("//MoreTabs/Tab6", false).WaitAsync(TimeSpan.FromSeconds(5));
				var rootPage = shell.CurrentPage;
				await OnLoadedAsync(rootPage).WaitAsync(TimeSpan.FromSeconds(5));
				var section = shell.CurrentItem.CurrentItem;
				var tabBar = Assert.IsAssignableFrom<UITabBarController>(context.CurrentShellItemRenderer.ViewController);
				var sectionController = Assert.IsAssignableFrom<UINavigationController>(tabBar.ViewControllers[5]);
				var root = sectionController.ViewControllers[0];
				var more = tabBar.MoreNavigationController;
				await AssertEventually(() => more.TopViewController == root);

				var first = new ContentPage();
				var second = new ContentPage();
				await shell.Navigation.PushAsync(first, false).WaitAsync(TimeSpan.FromSeconds(5));
				await AssertEventually(() => more.TopViewController == ((IPlatformViewHandler)first.Handler).ViewController);
				await shell.Navigation.PushAsync(second, false).WaitAsync(TimeSpan.FromSeconds(5));
				var secondController = ((IPlatformViewHandler)second.Handler).ViewController;
				await AssertEventually(() => more.TopViewController == secondController && secondController.View.Window is not null);

				Task? requestTask = null;
				bool requestCompletedSynchronously = false;
				var legacyRenderer = useShellHandler ? null : Assert.IsType<HeldPopSectionRenderer>(sectionController);
				int previousPopToRootCalls = legacyRenderer?.PopToRootCalls ?? 0;
				var controller = (IShellSectionController)section;
				controller.NavigationRequested += OnNavigationRequested;
				try
				{
					await shell.Navigation.PopToRootAsync(animated).WaitAsync(TimeSpan.FromSeconds(5));
				}
				finally
				{
					controller.NavigationRequested -= OnNavigationRequested;
				}

				Assert.NotNull(requestTask);
				if (useShellHandler)
					Assert.True(requestCompletedSynchronously);
				else
				{
					Assert.NotNull(legacyRenderer);
					Assert.Equal(previousPopToRootCalls + 1, legacyRenderer.PopToRootCalls);
				}

				Assert.Same(rootPage, shell.CurrentPage);
				await AssertEventually(() => more.TopViewController == root && more.GetTransitionCoordinator() is null);
				var next = new ContentPage();
				await shell.Navigation.PushAsync(next, false).WaitAsync(TimeSpan.FromSeconds(5));
				Assert.Same(next, shell.CurrentPage);
				Assert.Equal(new Page[] { null, next }, section.Navigation.NavigationStack);
				await AssertEventually(() => more.TopViewController == ((IPlatformViewHandler)next.Handler).ViewController);

				void OnNavigationRequested(object? sender, NavigationRequestedEventArgs args)
				{
					if (args.RequestType == NavigationRequestType.PopToRoot)
					{
						requestTask = args.Task;
						requestCompletedSynchronously = requestTask?.IsCompletedSuccessfully == true;
					}
				}
			}
		}

		[Fact]
		public async Task ShellHandlerInsertsPageIntoPreloadedInactiveMoreTab()
		{
			SetupShellHandlerHierarchy();
			var shell = await CreateShellAsync(AddMoreTabs);
			var tabs = shell.Items[0];
			var firstTab = tabs.Items[0];
			var moreTab = tabs.Items[5];
			var detail = new ContentPage();
			await InvokeOnMainThreadAsync(() => moreTab.Navigation.PushAsync(detail, false));

			await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, async handler =>
			{
				await OnLoadedAsync(shell.CurrentPage);
				Assert.Same(firstTab, tabs.CurrentItem);
				var tabBar = Assert.IsAssignableFrom<UITabBarController>(((IShellContext)handler).CurrentShellItemRenderer.ViewController);
				var more = tabBar.MoreNavigationController;
				var sectionHandler = Assert.IsType<Controls.Handlers.ShellSectionHandler>(moreTab.Handler);
				var sectionController = sectionHandler._navigationController;
				var controllers = sectionController.ViewControllers;
				var moreControllers = more.ViewControllers;
				var detailController = ((IPlatformViewHandler)detail.Handler).ViewController;

				Assert.True(sectionHandler.IsInMoreTab);
				Assert.Same(tabBar, sectionController.ParentViewController);
				Assert.DoesNotContain(controllers[0], moreControllers);
				Assert.Equal(new[] { controllers[0], detailController }, controllers);

				var inserted = new ContentPage();
				moreTab.Navigation.InsertPageBefore(inserted, detail);

				Assert.Same(firstTab, tabs.CurrentItem);
				Assert.Equal(new Page[] { null, inserted, detail }, moreTab.Navigation.NavigationStack);
				var insertedController = ((IPlatformViewHandler)inserted.Handler).ViewController;
				await AssertEventually(() => sectionController.ViewControllers.Length == 3);
				Assert.Equal(new[] { controllers[0], insertedController, detailController }, sectionController.ViewControllers);
				Assert.Equal(moreControllers, more.ViewControllers);
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, false, true)]
		[InlineData(false, true, false)]
		[InlineData(false, true, true)]
		[InlineData(true, false, false)]
		[InlineData(true, false, true)]
		[InlineData(true, true, false)]
		[InlineData(true, true, true)]
		public async Task MoreTabInsertionPreservesCustomBackActionOrInstallsDefault(
			bool useShellHandler, bool selectMoreTab, bool useCustomBackAction)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(16))
				return;

			if (useShellHandler)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			var shell = await CreateShellAsync(AddMoreTabs);
			var tabs = shell.CurrentItem;
			var section = tabs.Items[5];
			var detail = new ContentPage();
			if (!selectMoreTab)
				await InvokeOnMainThreadAsync(() => section.Navigation.PushAsync(detail, false));

			if (useShellHandler)
				await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, handler => VerifyAsync(handler));
			else
				await CreateHandlerAndAddToWindow<ShellRenderer>(shell, handler => VerifyAsync(handler));

			async Task VerifyAsync(IShellContext context)
			{
				await OnLoadedAsync(shell.CurrentPage);
				var tabBar = Assert.IsAssignableFrom<UITabBarController>(context.CurrentShellItemRenderer.ViewController);
				var sectionController = Assert.IsAssignableFrom<UINavigationController>(tabBar.ViewControllers[5]);
				var more = tabBar.MoreNavigationController;
				var root = sectionController.ViewControllers[0];
				var targetController = selectMoreTab ? more : sectionController;

				if (selectMoreTab)
				{
					await shell.GoToAsync("//MoreTabs/Tab6", false).WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Same(section, tabs.CurrentItem);
					await AssertEventually(() => more.TopViewController == root && more.GetTransitionCoordinator() is null);
					await section.Navigation.PushAsync(detail, false).WaitAsync(TimeSpan.FromSeconds(5));
				}
				else
				{
					Assert.Same(tabs.Items[0], tabs.CurrentItem);
					Assert.Same(tabBar, sectionController.ParentViewController);
					Assert.True(useShellHandler
						? Assert.IsType<Controls.Handlers.ShellSectionHandler>(section.Handler).IsInMoreTab
						: Assert.IsAssignableFrom<ShellSectionRenderer>(sectionController).IsInMoreTab);
					Assert.DoesNotContain(root, more.ViewControllers);
				}

				var detailController = ((IPlatformViewHandler)detail.Handler).ViewController;
				await AssertEventually(() => targetController.TopViewController == detailController &&
					targetController.GetTransitionCoordinator() is null);

				var inserted = new ContentPage();
				using var customAction = useCustomBackAction
					? UIAction.Create("Confirm", null, null, static _ => { })
					: null;
				if (useCustomBackAction)
					inserted.HandlerChanged += SetCustomAction;
				try
				{
					section.Navigation.InsertPageBefore(inserted, detail);
				}
				finally
				{
					inserted.HandlerChanged -= SetCustomAction;
				}

				var insertedController = ((IPlatformViewHandler)inserted.Handler).ViewController;
				await AssertEventually(() => targetController.ViewControllers.Contains(insertedController));
				if (selectMoreTab)
				{
					await section.Navigation.PopAsync(false).WaitAsync(TimeSpan.FromSeconds(5));
					await AssertEventually(() => more.TopViewController == insertedController &&
						more.GetTransitionCoordinator() is null);
				}

				var action = Assert.IsAssignableFrom<UIAction>(insertedController.NavigationItem.BackAction);
				if (useCustomBackAction)
					Assert.Equal(customAction.Title, action.Title);

				void SetCustomAction(object sender, EventArgs args) =>
					((IPlatformViewHandler)inserted.Handler).ViewController.NavigationItem.BackAction = customAction;
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ShellFallbackInsertionBackActionDoesNotRetainOwner(bool useShellHandler)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(16))
				return;

			if (useShellHandler)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			var shell = await CreateShellAsync(AddMoreTabs);
			var tabs = shell.CurrentItem;
			var section = tabs.Items[5];
			var detail = new ContentPage();
			await InvokeOnMainThreadAsync(() => section.Navigation.PushAsync(detail, false));

			if (useShellHandler)
				await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, handler => VerifyAsync(handler));
			else
				await CreateHandlerAndAddToWindow<ShellRenderer>(shell, handler => VerifyAsync(handler));

			async Task VerifyAsync(IShellContext context)
			{
				await OnLoadedAsync(shell.CurrentPage);
				var (owner, action) = RemoveMoreSectionWithInsertedPage(context, tabs, section, detail, useShellHandler);

				await AssertionExtensions.WaitForGC(owner);

				GC.KeepAlive(action);
				GC.KeepAlive(shell);
			}
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static (WeakReference Owner, UIAction Action) RemoveMoreSectionWithInsertedPage(
			IShellContext context, ShellItem tabs, ShellSection section, Page detail, bool useShellHandler)
		{
			var tabBar = Assert.IsAssignableFrom<UITabBarController>(context.CurrentShellItemRenderer.ViewController);
			var sectionController = Assert.IsAssignableFrom<UINavigationController>(tabBar.ViewControllers[5]);
			object owner = useShellHandler
				? Assert.IsType<Controls.Handlers.ShellSectionHandler>(section.Handler)
				: Assert.IsAssignableFrom<ShellSectionRenderer>(sectionController);
			Assert.Same(tabs.Items[0], tabs.CurrentItem);
			Assert.DoesNotContain(sectionController.ViewControllers[0], tabBar.MoreNavigationController.ViewControllers);

			var inserted = new ContentPage();
			section.Navigation.InsertPageBefore(inserted, detail);
			var controller = ((IPlatformViewHandler)inserted.Handler).ViewController;
			Assert.Contains(controller, sectionController.ViewControllers);
			var action = Assert.IsAssignableFrom<UIAction>(controller.NavigationItem.BackAction);
			var reference = new WeakReference(owner);

			Assert.True(tabs.Items.Remove(section));
			if (owner is IElementHandler handler)
				Assert.Null(handler.VirtualView);
			else
				Assert.Null(((ShellSectionRenderer)owner).ShellSection);
			return (reference, action);
		}

		[Fact]
		public async Task ShellHandlerCompletesInactiveMoreTabPopAfterDisconnectDuringRequest()
		{
			SetupShellHandlerHierarchy();
			var shell = await CreateShellAsync(AddMoreTabs);
			var moreTab = shell.CurrentItem.Items[5];
			var detail = new ContentPage();
			await InvokeOnMainThreadAsync(() => moreTab.Navigation.PushAsync(detail, false));

			var controller = (IShellSectionController)moreTab;
			IElementHandler? sectionHandler = null;
			controller.NavigationRequested += DisconnectOnPop;
			try
			{
				await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, async shellHandler =>
				{
					await OnLoadedAsync(shell.CurrentPage);
					var tabBar = Assert.IsAssignableFrom<UITabBarController>(((IShellContext)shellHandler).CurrentShellItemRenderer.ViewController);
					var more = tabBar.MoreNavigationController;
					var moreControllers = more.ViewControllers;
					var handler = Assert.IsType<Controls.Handlers.ShellSectionHandler>(moreTab.Handler);
					Assert.True(handler.IsInMoreTab);
					sectionHandler = handler;
					Assert.NotNull(detail.Handler);

					Assert.Same(detail, await moreTab.Navigation.PopAsync(false).WaitAsync(TimeSpan.FromSeconds(5)));

					Assert.Null(sectionHandler.VirtualView);
					Assert.Null(detail.Handler);
					Assert.Single(moreTab.Stack);
					Assert.Equal(moreControllers, more.ViewControllers);
				});
			}
			finally
			{
				controller.NavigationRequested -= DisconnectOnPop;
			}

			void DisconnectOnPop(object? sender, NavigationRequestedEventArgs e)
			{
				if (e.RequestType == NavigationRequestType.Pop)
					sectionHandler?.DisconnectHandler();
			}
		}

		[Fact]
		public async Task ShellHandlerPopsInactiveMoreTabWithoutChangingActiveMoreStack()
		{
			SetupShellHandlerHierarchy();
			var shell = await CreateShellAsync(AddMoreTabs);
			await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, async handler =>
			{
				await OnLoadedAsync(shell.CurrentPage);
				var tabs = shell.CurrentItem;
				var inactiveTab = tabs.Items[5];
				var activeTab = tabs.Items[6];
				var tabBar = Assert.IsAssignableFrom<UITabBarController>(((IShellContext)handler).CurrentShellItemRenderer.ViewController);
				var more = tabBar.MoreNavigationController;
				var inactiveDetail = new ContentPage { Title = "Tab 6 detail" };
				var activeDetail = new ContentPage { Title = "Tab 7 detail" };
				await shell.GoToAsync("//MoreTabs/Tab6", false).WaitAsync(TimeSpan.FromSeconds(5));
				await WaitForMoreRootAsync(inactiveTab);
				await inactiveTab.Navigation.PushAsync(inactiveDetail, false).WaitAsync(TimeSpan.FromSeconds(5));
				var inactiveController = ((IPlatformViewHandler)inactiveDetail.Handler).ViewController;
				await AssertEventually(() => more.TopViewController == inactiveController && more.GetTransitionCoordinator() is null);
				await shell.GoToAsync("//MoreTabs/Tab7", false).WaitAsync(TimeSpan.FromSeconds(5));
				await WaitForMoreRootAsync(activeTab);
				await activeTab.Navigation.PushAsync(activeDetail, false).WaitAsync(TimeSpan.FromSeconds(5));

				var activeController = ((IPlatformViewHandler)activeDetail.Handler).ViewController;
				await AssertEventually(() => more.TopViewController == activeController &&
					activeController.View.Window is not null && more.GetTransitionCoordinator() is null);
				var activeControllers = more.ViewControllers;
				Assert.Equal(new Page[] { null, inactiveDetail }, inactiveTab.Stack);
				Assert.Equal(new Page[] { null, activeDetail }, activeTab.Stack);
				Assert.Same(activeDetail, shell.CurrentPage);

				Assert.Same(inactiveDetail, await inactiveTab.Navigation.PopAsync(false).WaitAsync(TimeSpan.FromSeconds(5)));

				Assert.Single(inactiveTab.Stack);
				Assert.Same(activeTab, tabs.CurrentItem);
				Assert.Equal(new Page[] { null, activeDetail }, activeTab.Stack);
				Assert.Equal(activeControllers, more.ViewControllers);
				Assert.Same(activeController, more.TopViewController);
				Assert.Same(activeDetail, shell.CurrentPage);

				Task WaitForMoreRootAsync(ShellSection section)
				{
					var sectionHandler = Assert.IsType<Controls.Handlers.ShellSectionHandler>(section.Handler);
					var rootController = sectionHandler._navigationController.ViewControllers[0];
					return AssertEventually(() => more.TopViewController == rootController && more.GetTransitionCoordinator() is null);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CompatibilityRendererUsesPopOverrideInPreloadedInactiveMoreTab(bool handlePopWithoutBase)
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler(typeof(Shell), typeof(HeldPopShellRenderer))));
			var shell = await CreateShellAsync(AddMoreTabs);
			var tabs = shell.Items[0];
			var moreTab = tabs.Items[5];
			var detail = new ContentPage();
			await InvokeOnMainThreadAsync(() => moreTab.Navigation.PushAsync(detail, false));

			await CreateHandlerAndAddToWindow<HeldPopShellRenderer>(shell, async handler =>
			{
				await OnLoadedAsync(shell.CurrentPage);
				var tabBar = Assert.IsAssignableFrom<UITabBarController>(((IShellContext)handler).CurrentShellItemRenderer.ViewController);
				var section = Assert.IsType<HeldPopSectionRenderer>(tabBar.ViewControllers[5]);
				var more = tabBar.MoreNavigationController;
				var moreControllers = more.ViewControllers;
				var root = section.ViewControllers[0];
				var detailController = ((IPlatformViewHandler)detail.Handler).ViewController;
				Assert.Same(tabs.Items[0], tabs.CurrentItem);
				Assert.True(section.IsInMoreTab);
				Assert.Equal(new[] { root, detailController }, section.ViewControllers);
				int previousPopCalls = section.PopCalls;
				section.HandlePopWithoutBase = handlePopWithoutBase;

				Assert.Same(detail, await moreTab.Navigation.PopAsync(false).WaitAsync(TimeSpan.FromSeconds(5)));

				Assert.Equal(previousPopCalls + 1, section.PopCalls);
				Assert.Same(tabs.Items[0], tabs.CurrentItem);
				Assert.Single(moreTab.Stack);
				await AssertEventually(() => section.ViewControllers.Length == 1);
				Assert.Same(root, Assert.Single(section.ViewControllers));
				Assert.Equal(moreControllers, more.ViewControllers);
			});
		}

		[Fact]
		public async Task CompatibilityRendererPopsToRootInPreloadedInactiveMoreTab()
		{
			SetupBuilder();
			var shell = await CreateShellAsync(AddMoreTabs);
			var tabs = shell.Items[0];
			var firstTab = tabs.Items[0];
			var moreTab = tabs.Items[5];
			var detail = new ContentPage();
			await InvokeOnMainThreadAsync(() => moreTab.Navigation.PushAsync(detail, false));

			await CreateHandlerAndAddToWindow<ShellRenderer>(shell, async handler =>
			{
				await OnLoadedAsync(shell.CurrentPage);
				var tabBar = Assert.IsAssignableFrom<UITabBarController>(((IShellContext)handler).CurrentShellItemRenderer.ViewController);
				var section = Assert.IsAssignableFrom<ShellSectionRenderer>(tabBar.ViewControllers[5]);
				var more = tabBar.MoreNavigationController;
				var root = section.ViewControllers[0];
				var detailController = ((IPlatformViewHandler)detail.Handler).ViewController;
				var moreControllers = more.ViewControllers;
				Assert.Same(firstTab, tabs.CurrentItem);
				Assert.True(section.IsInMoreTab);
				Assert.DoesNotContain(root, moreControllers);
				Assert.Equal(new[] { root, detailController }, section.ViewControllers);

				await moreTab.Navigation.PopToRootAsync(false).WaitAsync(TimeSpan.FromSeconds(5));

				Assert.Same(firstTab, tabs.CurrentItem);
				Assert.Single(moreTab.Stack);
				Assert.Same(root, Assert.Single(section.ViewControllers));
				Assert.Equal(moreControllers, more.ViewControllers);
			});
		}

		[Fact]
		public async Task CompatibilityRendererIgnoresPopCapturedBeforeDisposal()
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler(typeof(Shell), typeof(HeldPopShellRenderer))));
			var shell = await CreateShellAsync(AddMoreTabs);
			var moreTab = shell.Items[0].Items[5];
			var detail = new ContentPage();
			await InvokeOnMainThreadAsync(() => moreTab.Navigation.PushAsync(detail, false));
			HeldPopSectionRenderer? renderer = null;
			var controller = (IShellSectionController)moreTab;
			controller.NavigationRequested += DisposeOnPop;
			try
			{
				await CreateHandlerAndAddToWindow<HeldPopShellRenderer>(shell, async handler =>
				{
					await OnLoadedAsync(shell.CurrentPage);
					var tabBar = Assert.IsAssignableFrom<UITabBarController>(((IShellContext)handler).CurrentShellItemRenderer.ViewController);
					renderer = Assert.IsType<HeldPopSectionRenderer>(tabBar.ViewControllers[5]);
					Assert.True(renderer.IsInMoreTab);
					var more = tabBar.MoreNavigationController;
					var moreControllers = more.ViewControllers;
					var detailHandler = detail.Handler;
					Assert.NotNull(detailHandler.PlatformView);
					var tracker = Assert.Single(handler.Trackers, tracker => ((IShellPageRendererTracker)tracker).Page == detail);
					var previousPopCalls = renderer.PopCalls;

					Assert.Same(detail, await moreTab.Navigation.PopAsync(false).WaitAsync(TimeSpan.FromSeconds(5)));

					Assert.Equal(previousPopCalls, renderer.PopCalls);
					Assert.Equal(moreControllers, more.ViewControllers);
					Assert.True(tracker.IsDisposed);
					Assert.Null(detailHandler.PlatformView);
				});
			}
			finally
			{
				controller.NavigationRequested -= DisposeOnPop;
			}

			void DisposeOnPop(object? sender, NavigationRequestedEventArgs e)
			{
				if (e.RequestType == NavigationRequestType.Pop)
					renderer?.Dispose();
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task AbsoluteRouteDoesNotPushAfterMoreTabSelectionIsRedirected(bool useShellHandler)
		{
			if (useShellHandler)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();

			const string detailRoute = "redirected-more-detail";
			const string subRoute = "redirected-more-sub";
			Routing.RegisterRoute(detailRoute, typeof(ContentPage));
			Routing.RegisterRoute(subRoute, typeof(ContentPage));
			try
			{
				var shell = await CreateShellAsync(AddMoreTabs);
				if (useShellHandler)
					await CreateHandlerAndAddToWindow<Controls.Handlers.ShellHandler>(shell, _ => VerifyAsync());
				else
					await CreateHandlerAndAddToWindow<ShellRenderer>(shell, _ => VerifyAsync());

				async Task VerifyAsync()
				{
					await OnLoadedAsync(shell.CurrentPage);
					var tabs = shell.CurrentItem;
					var moreTab = tabs.Items[5];
					var redirectTab = tabs.Items[0];
					bool redirected = false;
					tabs.PropertyChanged += RedirectOnSelection;
					try
					{
						await shell.GoToAsync($"//MoreTabs/Tab6/{detailRoute}/{subRoute}", false).WaitAsync(TimeSpan.FromSeconds(5));
						Assert.True(redirected);
						Assert.Same(redirectTab, tabs.CurrentItem);
						Assert.Single(redirectTab.Stack);
						Assert.Single(moreTab.Stack);
					}
					finally
					{
						tabs.PropertyChanged -= RedirectOnSelection;
					}

					void RedirectOnSelection(object sender, PropertyChangedEventArgs args)
					{
						if (!redirected && args.PropertyName == nameof(ShellItem.CurrentItem) && tabs.CurrentItem == moreTab)
						{
							redirected = true;
							tabs.CurrentItem = redirectTab;
						}
					}
				}
			}
			finally
			{
				Routing.UnRegisterRoute(detailRoute);
				Routing.UnRegisterRoute(subRoute);
			}
		}

		[Fact]
		public async Task DisposedMoreTabCompletesPopToRootAndDisposesRemovedPages()
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler(typeof(Shell), typeof(HeldPopShellRenderer))));
			var shell = await CreateShellAsync(AddMoreTabs);

			await CreateHandlerAndAddToWindow<HeldPopShellRenderer>(shell, async handler =>
			{
				await OnLoadedAsync(shell.CurrentPage);
				await shell.GoToAsync("//MoreTabs/Tab6", false).WaitAsync(TimeSpan.FromSeconds(5));
				var section = shell.CurrentItem.CurrentItem;
				var tabBar = Assert.IsAssignableFrom<UITabBarController>(((IShellContext)handler).CurrentShellItemRenderer.ViewController);
				var renderer = Assert.IsType<HeldPopSectionRenderer>(tabBar.ViewControllers[5]);
				var more = tabBar.MoreNavigationController;
				var root = renderer.ViewControllers[0];
				await AssertEventually(() => more.TopViewController == root);

				var first = new ContentPage();
				var second = new ContentPage();
				await shell.Navigation.PushAsync(first, false).WaitAsync(TimeSpan.FromSeconds(5));
				var firstHandler = Assert.IsAssignableFrom<IPlatformViewHandler>(first.Handler);
				await AssertEventually(() => more.TopViewController == firstHandler.ViewController);
				await shell.Navigation.PushAsync(second, false).WaitAsync(TimeSpan.FromSeconds(5));
				var secondHandler = Assert.IsAssignableFrom<IPlatformViewHandler>(second.Handler);
				await AssertEventually(() => more.TopViewController == secondHandler.ViewController);
				var firstTracker = Assert.Single(handler.Trackers, tracker => ((IShellPageRendererTracker)tracker).Page == first);
				var secondTracker = Assert.Single(handler.Trackers, tracker => ((IShellPageRendererTracker)tracker).Page == second);

				var transition = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				var requestStarted = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
				renderer.HeldPopToRootTransition = transition.Task;
				renderer.HeldPopToRootRequest = requestStarted;
				int popToRootCalls = renderer.PopToRootCalls;
				var popToRoot = shell.Navigation.PopToRootAsync(true);
				var request = await requestStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

				Assert.Equal(popToRootCalls + 1, renderer.PopToRootCalls);
				Assert.Same(more, renderer.HeldPopToRootNavigationController);
				Assert.Same(secondHandler.ViewController, more.TopViewController);
				Assert.Single(section.Stack);
				Assert.NotNull(request);
				Assert.False(request.IsCompleted);
				Assert.False(firstTracker.IsDisposed);
				Assert.False(secondTracker.IsDisposed);
				Assert.NotNull(firstHandler.PlatformView);
				Assert.NotNull(secondHandler.PlatformView);

				((IElementHandler)handler).DisconnectHandler();

				await popToRoot.WaitAsync(TimeSpan.FromSeconds(5));
				Assert.True(request.IsCompletedSuccessfully);
				Assert.False(transition.Task.IsCompleted);
				Assert.Null(renderer.ShellSection);
				Assert.True(firstTracker.IsDisposed);
				Assert.True(secondTracker.IsDisposed);
				Assert.Null(firstHandler.PlatformView);
				Assert.Null(secondHandler.PlatformView);
			});
		}

		static void AddMoreTabs(Shell shell)
		{
			var tabs = new TabBar { Route = "MoreTabs" };
			for (int i = 1; i <= 7; i++)
			{
				var title = $"Tab{i}";
				tabs.Items.Add(new Tab
				{
					Route = title,
					Title = title,
					Items = { new ShellContent { Content = new ContentPage { Title = title } } }
				});
			}

			shell.Items.Add(tabs);
		}
#nullable restore annotations
#endif

		void SetupShellHandlerHierarchy() =>
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler(typeof(Shell), typeof(Controls.Handlers.ShellHandler));
				handlers.AddHandler(typeof(ShellItem), typeof(Controls.Handlers.ShellItemHandler));
				handlers.AddHandler(typeof(ShellSection), typeof(Controls.Handlers.ShellSectionHandler));
				handlers.AddHandler(typeof(ShellContent), typeof(Controls.Handlers.ShellContentHandler));
			}));

		sealed class TimestampedTouch : UITouch
		{
			public TimestampedTouch(double timestamp)
			{
				Timestamp = timestamp;
			}

			public override double Timestamp { get; }
		}

		[Fact(DisplayName = "Shell Section Delegates Do Not Retain Renderer")]
		public async Task ShellSectionDelegatesDoNotRetainRenderer()
		{
			var references = await InvokeOnMainThreadAsync(CreateShellSectionDelegateReferences);

			Assert.NotNull(references.NavigationDelegate);
			Assert.NotNull(references.GestureDelegate);
			await AssertionExtensions.WaitForGC(references.Renderer);
			GC.KeepAlive(references.NavigationDelegate);
			GC.KeepAlive(references.GestureDelegate);
		}

		[Fact(DisplayName = "Disposed Shell Section Root Ignores Late Layout")]
		public async Task DisposedShellSectionRootIgnoresLateLayout()
		{
			SetupBuilder();
			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new ContentPage());
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				await OnLoadedAsync(shell.CurrentPage);

				IShellContext shellContext = handler;
				var shellItemRenderer = Assert.IsType<ShellItemRenderer>(shellContext.CurrentShellItemRenderer);
				var sectionRenderer = Assert.IsType<ShellSectionRenderer>(shellItemRenderer.CurrentRenderer);
				var rootRenderer = Assert.IsType<ShellSectionRootRenderer>(sectionRenderer.ViewControllers[0]);

				rootRenderer.Dispose();
				rootRenderer.ViewDidLayoutSubviews();
			});
		}

		[Fact(DisplayName = "Disposed Shell Section Ignores Pending Pop")]
		public async Task DisposedShellSectionIgnoresPendingPop()
		{
			// https://github.com/dotnet/maui/issues/34087
			SetupBuilder();

			// Shell.OnBackButtonPressed pops the page itself; when an app overrides it and returns false,
			// SendPop queues the back navigation instead
			var shell = await InvokeOnMainThreadAsync(() =>
			{
				var value = new BackButtonNotHandledShell();
				value.Items.Add(new ContentPage());
				return value;
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				await shell.Navigation.PushAsync(new ContentPage())
					.WaitAsync(TimeSpan.FromSeconds(2));

				IShellContext shellContext = handler;
				var shellItemRenderer = Assert.IsType<ShellItemRenderer>(shellContext.CurrentShellItemRenderer);
				var sectionRenderer = Assert.IsType<ShellSectionRenderer>(shellItemRenderer.CurrentRenderer);

				// SendPop queues the back navigation on the main queue as an async void callback. Run that
				// callback with a context that collects what it throws instead of letting it crash the app.
				var originalContext = SynchronizationContext.Current;
				var context = new ExceptionCollectingSynchronizationContext(originalContext);
				var dispatched = new TaskCompletionSource();

				CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => SynchronizationContext.SetSynchronizationContext(context));

				try
				{
					sectionRenderer.SendPop();
					sectionRenderer.Dispose();
				}
				finally
				{
					CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() =>
					{
						SynchronizationContext.SetSynchronizationContext(originalContext);
						dispatched.SetResult();
					});
				}

				await dispatched.Task.WaitAsync(TimeSpan.FromSeconds(2));

				// Wait for anything the queued back navigation posted to the context
				var posted = new TaskCompletionSource();
				context.Post(_ => posted.SetResult(), null);
				await posted.Task.WaitAsync(TimeSpan.FromSeconds(2));

				Assert.Empty(context.Exceptions);
			});
		}

		[Fact]
		public async Task DisposedShellSectionCompletesPopAndDisposesRemovedPageTracker()
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler(typeof(Shell), typeof(HeldPopShellRenderer))));
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));

			await CreateHandlerAndAddToWindow<HeldPopShellRenderer>(shell, async handler =>
			{
				var section = shell.CurrentItem.CurrentItem;
				var itemRenderer = Assert.IsType<ShellItemRenderer>(((IShellContext)handler).CurrentShellItemRenderer);
				var renderer = Assert.IsType<HeldPopSectionRenderer>(itemRenderer.CurrentRenderer);
				var untrackedPage = new ContentPage();
				renderer.HandlePushWithoutBase = true;
				await shell.Navigation.PushAsync(untrackedPage, false).WaitAsync(TimeSpan.FromSeconds(5));
				renderer.HandlePushWithoutBase = false;
				var untrackedHandler = untrackedPage.Handler;
				Assert.NotNull(untrackedHandler.PlatformView);
				Assert.Contains(untrackedPage, section.Stack);
				Assert.DoesNotContain(handler.Trackers, tracker => ((IShellPageRendererTracker)tracker).Page == untrackedPage);

				var detail = new ContentPage();
				await shell.Navigation.PushAsync(detail, false).WaitAsync(TimeSpan.FromSeconds(5));
				var detailHandler = detail.Handler;
				Assert.NotNull(detailHandler.PlatformView);
				var tracker = Assert.Single(handler.Trackers, tracker => ((IShellPageRendererTracker)tracker).Page == detail);

				renderer.HoldPop = true;
				var pop = shell.Navigation.PopAsync(false);
				await renderer.PopRequested.WaitAsync(TimeSpan.FromSeconds(5));
				Assert.False(pop.IsCompleted);
				Assert.DoesNotContain(detail, section.Stack);
				Assert.False(tracker.IsDisposed);

				// The item renderer owns the section and must detach its appearance observer first.
				((IElementHandler)handler).DisconnectHandler();

				Assert.Null(renderer.ShellSection);
				Assert.Same(detail, await pop.WaitAsync(TimeSpan.FromSeconds(5)));
				Assert.True(tracker.IsDisposed);
				Assert.Null(detailHandler.PlatformView);
				Assert.Null(untrackedHandler.PlatformView);
			});
		}

		class HeldPopShellRenderer : ShellRenderer
		{
			public List<DisposalTrackingPageRendererTracker> Trackers { get; } = new();

			protected override IShellSectionRenderer CreateShellSectionRenderer(ShellSection section) =>
				new HeldPopSectionRenderer(this);

			protected override IShellPageRendererTracker CreatePageRendererTracker()
			{
				var tracker = new DisposalTrackingPageRendererTracker(this);
				Trackers.Add(tracker);
				return tracker;
			}
		}

		class HeldPopSectionRenderer(IShellContext context) : ShellSectionRenderer(context)
		{
			readonly TaskCompletionSource _popRequested = new(TaskCreationOptions.RunContinuationsAsynchronously);

			public bool HoldPop { get; set; }
			public bool HandlePopWithoutBase { get; set; }
			public bool HandlePushWithoutBase { get; set; }
			public Task PopRequested => _popRequested.Task;
#nullable enable annotations
			public Task<bool>? HeldPopToRootTransition { get; set; }
			public TaskCompletionSource<Task>? HeldPopToRootRequest { get; set; }
			public UINavigationController? HeldPopToRootNavigationController { get; private set; }
#nullable restore annotations
			public int PopToRootCalls { get; private set; }
			public int PopCalls { get; private set; }

			protected override void OnPushRequested(NavigationRequestedEventArgs e)
			{
				if (!HandlePushWithoutBase)
				{
					base.OnPushRequested(e);
					return;
				}

				var pageHandler = (IPlatformViewHandler)e.Page.ToHandler(ShellSection.FindMauiContext()!);
				PushViewController(pageHandler.ViewController, e.Animated);
				e.Task = Task.FromResult(true);
			}

			public override UIViewController[] PopToRootViewController(bool animated)
			{
				PopToRootCalls++;
				// Skip native navigation so Shell disposal owns completion of the held request.
				if (HeldPopToRootTransition is not null)
					return Array.Empty<UIViewController>();

				return base.PopToRootViewController(animated);
			}

			protected override void OnPopToRootRequested(NavigationRequestedEventArgs e)
			{
				base.OnPopToRootRequested(e);
				HeldPopToRootRequest?.TrySetResult(e.Task);
			}

			internal override Task<bool> WaitForNavigationTransitionAsync(UINavigationController navigationController, bool animated, bool hasPoppedViewControllers)
			{
				if (HeldPopToRootTransition is not { } transition)
					return base.WaitForNavigationTransitionAsync(navigationController, animated, hasPoppedViewControllers);

				HeldPopToRootNavigationController = navigationController;
				return transition;
			}

			public override UIViewController PopViewController(bool animated)
			{
				PopCalls++;
				if (HandlePopWithoutBase)
				{
					ViewControllers = ViewControllers[..^1];
					return null;
				}

				if (!HoldPop)
					return base.PopViewController(animated);

				// Do not start UIKit navigation, so disposal owns completion of the pending request.
				_popRequested.TrySetResult();
				return null;
			}
		}

		class DisposalTrackingPageRendererTracker(IShellContext context) : ShellPageRendererTracker(context)
		{
			public bool IsDisposed { get; private set; }

			protected override void Dispose(bool disposing)
			{
				IsDisposed |= disposing;
				base.Dispose(disposing);
			}
		}

		class BackButtonNotHandledShell : Shell
		{
			protected override bool OnBackButtonPressed() => false;
		}

		class ExceptionCollectingSynchronizationContext : SynchronizationContext
		{
			readonly SynchronizationContext _inner;

			public ExceptionCollectingSynchronizationContext(SynchronizationContext inner) =>
				_inner = inner ?? new SynchronizationContext();

			public List<Exception> Exceptions { get; } = new List<Exception>();

			public override void Post(SendOrPostCallback d, object state) =>
				_inner.Post(s =>
				{
					try
					{
						d(s);
					}
					catch (Exception ex)
					{
						Exceptions.Add(ex);
					}
				}, state);
		}

		[Fact(DisplayName = "Disposed Shell Flyout Content Ignores Late Lifecycle Callbacks")]
		public async Task DisposedShellFlyoutContentIgnoresLateLifecycleCallbacks()
		{
			SetupBuilder();
			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new ContentPage());
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, handler =>
			{
				var flyoutContent = handler.ViewController
					.ChildViewControllers
					.OfType<ShellFlyoutContentRenderer>()
					.First();

				flyoutContent.Dispose();
				flyoutContent.ViewDidLoad();
				flyoutContent.ViewWillAppear(false);
				flyoutContent.ViewWillLayoutSubviews();
				flyoutContent.ViewDidLayoutSubviews();
				flyoutContent.ViewWillDisappear(false);

				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Disposed Shell Flyout Content Disconnects Header And Footer Handlers")]
		public async Task DisposedShellFlyoutContentDisconnectsHeaderAndFooterHandlers()
		{
			SetupBuilder();
			var header = new Label { Text = "Header" };
			var footer = new Label { Text = "Footer" };
			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new ContentPage());
				shell.FlyoutHeader = header;
				shell.FlyoutFooter = footer;
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				var flyoutContent = handler.ViewController
					.ChildViewControllers
					.OfType<ShellFlyoutContentRenderer>()
					.First();
				var tableViewController = flyoutContent.ChildViewControllers
					.OfType<ShellTableViewController>()
					.First();
				var tableView = tableViewController.View;
				var headerPlatformView = header.ToPlatform();
				var footerPlatformView = footer.ToPlatform();

				await AssertEventually(() =>
					tableView.Superview is not null &&
					headerPlatformView.Superview is not null &&
					footerPlatformView.Superview is not null,
					message: "Shell flyout header and footer did not attach to their native parents");

				Assert.NotNull(header.Handler);
				Assert.NotNull(footer.Handler);
				Assert.NotNull(tableView.Superview);
				Assert.NotNull(headerPlatformView.Superview);
				Assert.NotNull(footerPlatformView.Superview);

				flyoutContent.Dispose();

				Assert.Null(header.Handler);
				Assert.Null(footer.Handler);
				Assert.Null(tableView.Superview);
				Assert.Null(headerPlatformView.Superview);
				Assert.Null(footerPlatformView.Superview);
			});
		}

		[Fact(DisplayName = "Disconnecting Reparented UI Container Preserves Shared Handler")]
		public Task DisconnectingReparentedUIContainerPreservesSharedHandler()
		{
			SetupBuilder();

			return InvokeOnMainThreadAsync(() =>
			{
				var titleView = new Label { Text = "Title View" };
				var handler = CreateHandler<LabelHandler>(titleView);
				using var firstContainer = new UIContainerView(titleView);
				using var secondContainer = new UIContainerView(titleView);
				var platformView = handler.PlatformView;

				Assert.Same(secondContainer, platformView.Superview);

				firstContainer.Disconnect();

				Assert.Same(handler, titleView.Handler);
				Assert.Same(secondContainer, platformView.Superview);

				((IElementHandler)handler).DisconnectHandler();
			});
		}

		[Fact(DisplayName = "Disposed Shell Table Source Clears Scrolled Subscribers")]
		public async Task DisposedShellTableSourceClearsScrolledSubscribers()
		{
			SetupBuilder();
			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new ContentPage());
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, handler =>
			{
				var flyoutContent = handler.ViewController
					.ChildViewControllers
					.OfType<ShellFlyoutContentRenderer>()
					.First();
				var tableViewController = flyoutContent.ChildViewControllers
					.OfType<ShellTableViewController>()
					.First();
				var source = Assert.IsType<ShellTableViewSource>(tableViewController.TableView.Source);
				var scrolled = false;
				source.ScrolledEvent += OnScrolled;

				flyoutContent.Dispose();

				using var nativeScrollView = new UIScrollView();
				source.Scrolled(nativeScrollView);
				Assert.False(scrolled);

				return Task.CompletedTask;

				void OnScrolled(object sender, UIScrollView view)
				{
					scrolled = true;
				}
			});
		}

		[Fact(DisplayName = "Shell Flyout Renderer Disposal Is Idempotent After Native Teardown")]
		public Task ShellFlyoutRendererDisposalIsIdempotentAfterNativeTeardown() =>
			InvokeOnMainThreadAsync(() =>
			{
				var renderer = new TestableShellFlyoutRenderer();

				renderer.DisposeForTest(false);
				renderer.DisposeForTest(true);
			});

		[Fact(DisplayName = "Unattached Shell Flyout Renderer Can Be Disposed")]
		public Task UnattachedShellFlyoutRendererCanBeDisposed() =>
			InvokeOnMainThreadAsync(() =>
			{
				var renderer = new TestableShellFlyoutRenderer();

				renderer.DisposeForTest(true);
				renderer.DisposeForTest(true);
			});

		[Fact(DisplayName = "Disconnect Shell During Current Item Change Does Not Recreate Renderer")]
		public async Task DisconnectShellDuringCurrentItemChangeDoesNotRecreateRenderer()
		{
			SetupBuilder(typeof(TestableShellRenderer));
			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new ContentPage());
				shell.Items.Add(new ContentPage());
			});

			await InvokeOnMainThreadAsync(async () =>
			{
				using var handler = (TestableShellRenderer)shell.ToHandler(MauiContext);
				var activeTransitionField = typeof(ShellHandler).GetField("_activeTransition", BindingFlags.Instance | BindingFlags.NonPublic);
				var currentRendererField = typeof(ShellHandler).GetField("_currentShellItemRenderer", BindingFlags.Instance | BindingFlags.NonPublic);
				var incomingRendererField = typeof(ShellHandler).GetField("_incomingRenderer", BindingFlags.Instance | BindingFlags.NonPublic);

				Assert.NotNull(activeTransitionField);
				Assert.NotNull(currentRendererField);
				Assert.NotNull(incomingRendererField);

				var transition = new TaskCompletionSource<bool>();
				activeTransitionField.SetValue(handler, transition.Task);

				shell.CurrentItem = shell.Items[1];
				var currentItemChanged = handler.CurrentItemChangedTask;
				Assert.False(currentItemChanged.IsCompleted);
				((IElementHandler)handler).DisconnectHandler();
				transition.SetResult(true);
				await currentItemChanged;

				Assert.Null(handler.Element);
				Assert.Null(shell.Handler);
				Assert.Null(currentRendererField.GetValue(handler));
				Assert.Null(incomingRendererField.GetValue(handler));
			});
		}

		[Fact(DisplayName = "Disconnect Shell Detaches Current Item Renderer Before Disposal")]
		public Task DisconnectShellDetachesCurrentItemRendererBeforeDisposal() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var handler = new TestableShellRenderer();
				using var parentViewController = new UIViewController();
				var currentRendererField = typeof(ShellHandler).GetField("_currentShellItemRenderer", BindingFlags.Instance | BindingFlags.NonPublic);
				Assert.NotNull(currentRendererField);

				var renderer = new TrackedShellItemRenderer();
				parentViewController.AddChildViewController(renderer.ViewController);
				parentViewController.View.AddSubview(renderer.ViewController.View);
				currentRendererField.SetValue(handler, renderer);

				((IElementHandler)handler).DisconnectHandler();

				Assert.Null(renderer.ParentAtDispose);
				Assert.Null(renderer.SuperviewAtDispose);
				Assert.Equal(1, renderer.DisconnectCount);
				Assert.Equal(1, renderer.DisposeCount);
			});

		[Fact(DisplayName = "Disconnect Shell Cancels Active Item Transition Before Disposal")]
		public Task DisconnectShellCancelsActiveItemTransitionBeforeDisposal() =>
			InvokeOnMainThreadAsync(async () =>
			{
				using var handler = new TestableShellRenderer();
				var currentRendererField = typeof(ShellHandler).GetField("_currentShellItemRenderer", BindingFlags.Instance | BindingFlags.NonPublic);
				var elementProperty = typeof(ShellHandler).GetProperty(nameof(ShellHandler.Element), BindingFlags.Instance | BindingFlags.Public);
				Assert.NotNull(currentRendererField);
				Assert.NotNull(elementProperty);

				var shell = new Shell();
				shell.Items.Add(new ContentPage());
				shell.Items.Add(new ContentPage());
				shell.CurrentItem = shell.Items[1];
				elementProperty.SetValue(handler, shell);

				var oldRenderer = new TrackedShellItemRenderer { ShellItem = shell.Items[0] };
				var newRenderer = new TrackedShellItemRenderer { ShellItem = shell.Items[1] };
				var transition = new ControlledShellItemTransition();
				handler.ShellItemTransition = transition;
				currentRendererField.SetValue(handler, oldRenderer);

				var setCurrentItem = handler.SetCurrentShellItemControllerForTestAsync(newRenderer);
				await transition.Started.Task.WaitAsync(TimeSpan.FromSeconds(1));
				Assert.NotEmpty(newRenderer.ViewController.View.Layer.AnimationKeys);

				((IElementHandler)handler).DisconnectHandler();

				var completedTask = await Task.WhenAny(setCurrentItem, Task.Delay(TimeSpan.FromSeconds(1)));
				transition.Complete();
				await setCurrentItem;

				Assert.Same(setCurrentItem, completedTask);
				Assert.False(newRenderer.HadAnimationsAtDispose);
				Assert.Equal(1, oldRenderer.DisconnectCount);
				Assert.Equal(1, oldRenderer.DisposeCount);
				Assert.Equal(1, newRenderer.DisconnectCount);
				Assert.Equal(1, newRenderer.DisposeCount);
			});

		[Fact(DisplayName = "Disconnect Shell Disposes All Pending Item Renderers")]
		public Task DisconnectShellDisposesAllPendingItemRenderers() =>
			InvokeOnMainThreadAsync(async () =>
			{
				using var handler = new TestableShellRenderer();
				var activeTransitionField = typeof(ShellHandler).GetField("_activeTransition", BindingFlags.Instance | BindingFlags.NonPublic);
				Assert.NotNull(activeTransitionField);

				var transition = new TaskCompletionSource<bool>();
				activeTransitionField.SetValue(handler, transition.Task);

				var firstRenderer = new TrackedShellItemRenderer();
				var secondRenderer = new TrackedShellItemRenderer();
				var firstTransition = handler.SetCurrentShellItemControllerForTestAsync(firstRenderer);
				var secondTransition = handler.SetCurrentShellItemControllerForTestAsync(secondRenderer);

				((IElementHandler)handler).DisconnectHandler();
				transition.SetResult(true);
				await Task.WhenAll(firstTransition, secondTransition);

				Assert.Equal(1, firstRenderer.DisconnectCount);
				Assert.Equal(1, firstRenderer.DisposeCount);
				Assert.Equal(1, secondRenderer.DisconnectCount);
				Assert.Equal(1, secondRenderer.DisposeCount);
			});

		[Fact(DisplayName = "Stale Shell Flyout Background Image Is Disposed")]
		public async Task StaleShellFlyoutBackgroundImageIsDisposed()
		{
			SetupBuilder();
			var imageSource = new DelayedImageSource();
			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new ContentPage());
				shell.FlyoutBackgroundImage = imageSource;
			});
			var imageSourceServiceProvider = MauiContext.Services.GetRequiredService<IImageSourceServiceProvider>();
			var imageSourceService = imageSourceServiceProvider.GetRequiredImageSourceService<DelayedImageSource>();
			var delayedImageSourceService = Assert.IsType<DelayedImageSourceService>(imageSourceService);

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async _ =>
			{
				try
				{
					Assert.True(await Task.Run(() => delayedImageSourceService.Starting.WaitOne(TimeSpan.FromSeconds(5))));
					shell.FlyoutBackgroundImage = null;
				}
				finally
				{
					delayedImageSourceService.DoWork.Set();
				}

				Assert.True(await Task.Run(() => delayedImageSourceService.Disposed.WaitOne(TimeSpan.FromSeconds(5))));
			});
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static ShellSectionDelegateReferences CreateShellSectionDelegateReferences()
		{
			var renderer = new ShellSectionRenderer(new TestShellContext());
			renderer.LoadViewIfNeeded();

			var references = new ShellSectionDelegateReferences(
				new WeakReference(renderer),
				renderer.Delegate,
				renderer.InteractivePopGestureRecognizer.Delegate);

			((IDisconnectable)renderer).Disconnect();
			return references;
		}

		readonly record struct ShellSectionDelegateReferences(
			WeakReference Renderer,
			object NavigationDelegate,
			object GestureDelegate);

		sealed class TestShellContext : IShellContext
		{
			public bool AllowFlyoutGesture => true;
			public IShellItemRenderer CurrentShellItemRenderer => null;
			public Shell Shell { get; } = new();
			public IMauiContext MauiContext => null;

			public IShellNavBarAppearanceTracker CreateNavBarAppearanceTracker() => null;
			public IShellPageRendererTracker CreatePageRendererTracker() => null;
			public IShellFlyoutContentRenderer CreateShellFlyoutContentRenderer() => null;
			public IShellSearchResultsRenderer CreateShellSearchResultsRenderer() => null;
			public IShellSectionRenderer CreateShellSectionRenderer(ShellSection shellSection) => null;
			public IShellTabBarAppearanceTracker CreateTabBarAppearanceTracker() => null;
		}

		sealed class TestableShellRenderer : ShellHandler
		{
			public Task CurrentItemChangedTask { get; private set; } = Task.CompletedTask;
			public IShellItemTransition ShellItemTransition { get; set; }

			public Task SetCurrentShellItemControllerForTestAsync(IShellItemRenderer renderer) =>
				SetCurrentShellItemControllerAsync(renderer);

			protected override IShellItemTransition CreateShellItemTransition() =>
				ShellItemTransition ?? base.CreateShellItemTransition();

			protected override void OnCurrentItemChanged()
			{
				CurrentItemChangedTask = OnCurrentItemChangedAsync();
			}
		}

		sealed class TrackedShellItemRenderer : IShellItemRenderer, IDisconnectable
		{
			public int DisconnectCount { get; private set; }
			public int DisposeCount { get; private set; }
			public bool HadAnimationsAtDispose { get; private set; }
			public UIViewController ParentAtDispose { get; private set; }
			public UIView SuperviewAtDispose { get; private set; }
			public ShellItem ShellItem { get; set; }
			public UIViewController ViewController { get; } = new UIViewController();

			public void Disconnect() => DisconnectCount++;

			public void Dispose()
			{
				HadAnimationsAtDispose = ViewController.ViewIfLoaded?.Layer.AnimationKeys?.Length > 0;
				ParentAtDispose = ViewController.ParentViewController;
				SuperviewAtDispose = ViewController.ViewIfLoaded?.Superview;
				DisposeCount++;
				ViewController.Dispose();
			}
		}

		sealed class ControlledShellItemTransition : IShellItemTransition
		{
			readonly TaskCompletionSource<bool> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

			public TaskCompletionSource<bool> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

			public Task Transition(IShellItemRenderer oldRenderer, IShellItemRenderer newRenderer)
			{
				using var animation = CABasicAnimation.FromKeyPath("opacity");
				animation.From = NSNumber.FromDouble(0);
				animation.To = NSNumber.FromDouble(1);
				animation.Duration = 60;
				newRenderer.ViewController.View.Layer.AddAnimation(animation, "active-shell-item-transition");
				Started.TrySetResult(true);
				return _completion.Task;
			}

			public void Complete() => _completion.TrySetResult(true);
		}

		sealed class TestableShellFlyoutRenderer : ShellFlyoutRenderer
		{
			public void DisposeForTest(bool disposing) => base.Dispose(disposing);
		}

		interface IDelayedImageSource : IImageSource
		{
		}

		sealed class DelayedImageSource : ImageSource, IDelayedImageSource
		{
		}

		sealed class DelayedImageSourceService : IImageSourceService<IDelayedImageSource>
		{
			public AutoResetEvent Starting { get; } = new(false);
			public AutoResetEvent DoWork { get; } = new(false);
			public AutoResetEvent Disposed { get; } = new(false);

			public Task<IImageSourceServiceResult<UIImage>> GetImageAsync(
				IImageSource imageSource,
				float scale = 1,
				CancellationToken cancellationToken = default) =>
				GetImageAsync((IDelayedImageSource)imageSource, scale, cancellationToken);

			public async Task<IImageSourceServiceResult<UIImage>> GetImageAsync(
				IDelayedImageSource imageSource,
				float scale = 1,
				CancellationToken cancellationToken = default)
			{
				Starting.Set();
				// The test needs the canceled load to produce a stale result, but the wait must remain bounded.
				if (!await Task.Run(() => DoWork.WaitOne(TimeSpan.FromSeconds(30))))
					throw new TimeoutException("Timed out waiting to continue the delayed image load.");

				var image = await Microsoft.Maui.ApplicationModel.MainThread.InvokeOnMainThreadAsync(() => new UIImage());
				return new ImageSourceServiceResult(image, () =>
				{
					image.Dispose();
					Disposed.Set();
				});
			}
		}

		async Task TapToSelect(ContentPage page)
		{
			var shellContent = page.Parent as ShellContent;
			var shellSection = shellContent.Parent as ShellSection;
			var shellItem = shellSection.Parent as ShellItem;
			var shell = shellItem.Parent as Shell;
			await OnNavigatedToAsync(shell.CurrentPage);

			if (shellItem != shell.CurrentItem)
				throw new NotImplementedException();

			if (shellSection != shell.CurrentItem.CurrentItem)
				throw new NotImplementedException();

			var pagerParent = (shell.CurrentPage.Handler as IPlatformViewHandler)
				.PlatformView.FindParent(x => x.NextResponder is UITabBarController);

			var tabController = pagerParent.NextResponder as ShellItemRenderer;

			var section = tabController.SelectedViewController as ShellSectionRenderer;

			var rootCV = section.ViewControllers[0] as
				ShellSectionRootRenderer;

			var rootHeader = rootCV.ChildViewControllers
				.OfType<ShellSectionRootHeader>()
				.First();

			var newIndex = shellSection.Items.IndexOf(shellContent);

			await Task.Delay(100);

			rootHeader.ItemSelected(rootHeader.CollectionView, NSIndexPath.FromItemSection((int)newIndex, 0));

			await OnNavigatedToAsync(page);
		}

		sealed class BackHandlingPage : ContentPage
		{
			readonly Action _onBackButtonPressed;

			public BackHandlingPage(bool backHandled, Action onBackButtonPressed)
			{
				BackHandled = backHandled;
				_onBackButtonPressed = onBackButtonPressed;
			}

			public bool BackHandled { get; set; }
			public int BackButtonPressedCount { get; private set; }

			protected override bool OnBackButtonPressed()
			{
				BackButtonPressedCount++;
				_onBackButtonPressed();
				return BackHandled;
			}
		}

		sealed class BackHandlingShell : Shell
		{
			readonly Action _onBackButtonPressed;
			readonly bool _backHandled;

			public BackHandlingShell(bool backHandled, Action onBackButtonPressed)
			{
				_backHandled = backHandled;
				_onBackButtonPressed = onBackButtonPressed;
			}

			protected override bool OnBackButtonPressed()
			{
				_onBackButtonPressed();
				return _backHandled || base.OnBackButtonPressed();
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task FlyoutContentDisconnectsWithOptionalHeaderAndFooter(bool includeHeader, bool includeFooter)
		{
			SetupBuilder();
			var header = includeHeader ? new Label() : null;
			var footer = includeFooter ? new Label() : null;
			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new ContentPage();
				shell.FlyoutHeader = header;
				shell.FlyoutFooter = footer;
			});

			await CreateHandlerAndAddToWindow<ShellRenderer>(shell, handler =>
			{
				var flyoutContent = handler.ViewController
					.ChildViewControllers
					.OfType<ShellFlyoutContentRenderer>()
					.First();

				flyoutContent.Disconnect();
				flyoutContent.Disconnect();

				Assert.Null(header?.Handler);
				Assert.Null(footer?.Handler);

				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(RejectedImageTarget.FlyoutBackground)]
		[InlineData(RejectedImageTarget.BackButton)]
		[InlineData(RejectedImageTarget.Tab)]
		public async Task RejectedImageResultIsDisposed(RejectedImageTarget target)
		{
			var imageService = new RejectedImageSourceService();
			SetupBuilder(builder => builder.ConfigureImageSources(
				services => services.AddService<RejectedImageSource>(_ => imageService)));

			var imageSource = new RejectedImageSource();
			var page = new ContentPage();
			var tab = new Tab
			{
				Items =
				{
					new ShellContent { Content = page }
				}
			};
			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new FlyoutItem { Items = { tab } });

				switch (target)
				{
					case RejectedImageTarget.FlyoutBackground:
						shell.FlyoutBackgroundImage = imageSource;
						break;
					case RejectedImageTarget.BackButton:
						Shell.SetBackButtonBehavior(page, new BackButtonBehavior { IconOverride = imageSource });
						break;
					case RejectedImageTarget.Tab:
						tab.Icon = imageSource;
						break;
				}
			});

			await CreateHandlerAndAddToWindow<ShellRenderer>(shell, async handler =>
			{
				await imageService.Started.WaitAsync(TimeSpan.FromSeconds(5));

				var window = shell.Window;
				Assert.NotNull(window);
				window.Page = new Microsoft.Maui.Controls.NavigationPage(new ContentPage());
				await AssertEventually(() => shell.Handler is null, timeout: 5000);

				imageService.Complete();

				await imageService.Disposed.WaitAsync(TimeSpan.FromSeconds(5));
				Assert.Equal(1, imageService.DisposeCount);
			});
		}

		[Fact(DisplayName = "Shell Flyout Table View Has ScrollsToTop Disabled")]
		public async Task ShellFlyoutTableViewScrollsToTopIsDisabled()
		{
			SetupBuilder();
			var shell = await CreateShellAsync((shell) =>
			{
				shell.Items.Add(new ContentPage() { Content = new Label() { Text = "Test Page" } });
			});

			await CreateHandlerAndAddToWindow<ShellRenderer>(shell, (handler) =>
			{
				var flyoutContent = handler.ViewController
					.ChildViewControllers
					.OfType<ShellFlyoutContentRenderer>()
					.First();

				var tableViewController = flyoutContent.ChildViewControllers
					.OfType<ShellTableViewController>()
					.FirstOrDefault();

				Assert.NotNull(tableViewController);
				Assert.False(tableViewController.TableView.ScrollsToTop,
					"Shell flyout's table view should have ScrollsToTop disabled to avoid conflicting with content scroll views");

				return Task.CompletedTask;
			});
		}

		public enum RejectedImageTarget
		{
			FlyoutBackground,
			BackButton,
			Tab
		}

		sealed class RejectedImageSource : ImageSource
		{
		}

		sealed class RejectedImageSourceService : IImageSourceService<RejectedImageSource>
		{
			readonly TaskCompletionSource<IImageSourceServiceResult<UIImage>> _result =
				new(TaskCreationOptions.RunContinuationsAsynchronously);
			readonly TaskCompletionSource<bool> _started =
				new(TaskCreationOptions.RunContinuationsAsynchronously);
			readonly TaskCompletionSource<bool> _disposed =
				new(TaskCreationOptions.RunContinuationsAsynchronously);
			int _disposeCount;

			public Task Started => _started.Task;

			public Task Disposed => _disposed.Task;

			public int DisposeCount => Volatile.Read(ref _disposeCount);

			public Task<IImageSourceServiceResult<UIImage>> GetImageAsync(
				IImageSource imageSource,
				float scale = 1,
				CancellationToken cancellationToken = default)
			{
				_started.TrySetResult(true);
				return _result.Task;
			}

			public void Complete()
			{
				using var renderer = new UIGraphicsImageRenderer(new CGSize(1, 1));
				var image = renderer.CreateImage(_ => { });
				_result.TrySetResult(new ImageSourceServiceResult(image, () =>
				{
					image.Dispose();
					Interlocked.Increment(ref _disposeCount);
					_disposed.TrySetResult(true);
				}));
			}
		}

		class ModalShellPage : ContentPage
		{
			public ModalShellPage()
			{
				Shell.SetPresentationMode(this, PresentationMode.ModalAnimated);
			}
		}
	}
}
