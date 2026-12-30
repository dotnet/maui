#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AndroidX.Core.View;
using AndroidX.Lifecycle;
using AndroidX.ViewPager2.Widget;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using AView = Android.Views.View;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Shell)]
	[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
	public class ShellLazyStartupTests : ControlsHandlerTestBase
	{
		void SetupBuilder()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				SetupShellHandlers(handlers);
				handlers.AddHandler<Shell, ShellHandler>();
				handlers.AddHandler<ShellItem, ShellItemHandler>();
				handlers.AddHandler<ShellSection, ShellSectionHandler>();
			}));
		}

		[Theory]
		[InlineData(0, 0)]
		[InlineData(2, 1)]
		[InlineData(4, 2)]
		public async Task StartupCreatesOnlyTheSelectedContent(int selectedSection, int selectedContent)
		{
			SetupBuilder();
			var (shell, tabs, contents) = await InvokeOnMainThreadAsync(() =>
				CreateShell(5, 3, selectedSection, selectedContent));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await WaitForFragments(tabs);
				var selected = contents[selectedSection][selectedContent];
				await WaitForPage(selected, selected.CreatedPage!);

				foreach (var content in contents.SelectMany(section => section))
				{
					Assert.Equal(content == selected ? 1 : 0, content.CreationCount);
					if (content != selected)
					{
						Assert.Null(content.CreatedPage);
						Assert.Empty(GetFragment(content).ChildFragmentManager.Fragments);
					}
				}

				Assert.Equal(1, selected.CreatedPage!.AppearingCount);
			});
		}

		[Fact]
		public async Task FirstSelectionCreatesOnceAndRevisitsRetainTabStacks()
		{
			SetupBuilder();
			var (shell, tabs, contents) = await InvokeOnMainThreadAsync(() => CreateShell(3, 1));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await WaitForFragments(tabs);
				var first = contents[0][0];
				var second = contents[1][0];
				var firstRoot = Assert.IsType<TrackingPage>(first.CreatedPage);
				var firstDetail = new ContentPage { Title = "First detail" };
				await shell.Navigation.PushAsync(firstDetail, false);
				await WaitForPage(first, firstDetail);
				var firstManager = GetNavigationManager(first);
				var firstHandler = firstRoot.Handler;

				Assert.Equal(0, second.CreationCount);
				tabs.CurrentItem = tabs.Items[1];
				await AssertEventually(() => second.CreatedPage is not null);
				var secondRoot = Assert.IsType<TrackingPage>(second.CreatedPage);
				await WaitForPage(second, secondRoot);
				var secondDetail = new ContentPage { Title = "Second detail" };
				await shell.Navigation.PushAsync(secondDetail, false);
				await WaitForPage(second, secondDetail);
				var secondManager = GetNavigationManager(second);

				for (int i = 0; i < 3; i++)
				{
					tabs.CurrentItem = tabs.Items[0];
					await WaitForPage(first, firstDetail);
					Assert.Same(firstDetail, shell.CurrentPage);
					Assert.Same(firstManager, GetNavigationManager(first));
					Assert.Equal(new IView[] { firstRoot, firstDetail }, firstManager.NavigationStack);
					Assert.Same(firstHandler, firstRoot.Handler);

					tabs.CurrentItem = tabs.Items[1];
					await WaitForPage(second, secondDetail);
					Assert.Same(secondDetail, shell.CurrentPage);
					Assert.Same(secondManager, GetNavigationManager(second));
					Assert.Equal(new IView[] { secondRoot, secondDetail }, secondManager.NavigationStack);
				}

				await shell.Navigation.PopAsync(false);
				await WaitForPage(second, secondRoot);
				Assert.Single(secondManager.NavigationStack);
				Assert.Equal(1, first.CreationCount);
				Assert.Equal(1, second.CreationCount);
				Assert.Equal(0, contents[2][0].CreationCount);
			});
		}

		[Theory(DisplayName = "42640: Cached Shell tabs receive current native window insets when visible")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task WindowInsetsDoNotReachOffscreenCachedTabPages(bool animatePastCachedTab)
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(30))
				return;

			SetupBuilder();
			var (shell, tabs, contents) = await InvokeOnMainThreadAsync(() =>
			{
				var result = CreateShell(animatePastCachedTab ? 5 : 3, 1);
				// Let the real status-bar insets reach the pages rather than the shared toolbar.
				Shell.SetNavBarIsVisible(result.Shell, false);
				return result;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await WaitForFragments(tabs);
				await WaitForPage(contents[0][0], contents[0][0].CreatedPage!);
				Assert.All(contents.Skip(1), section => Assert.Equal(0, section[0].CreationCount));

				for (int i = 1; i < tabs.Items.Count; i++)
				{
					tabs.CurrentItem = tabs.Items[i];
					var content = contents[i][0];
					await AssertEventually(() => content.CreatedPage is not null);
					await WaitForPage(content, content.CreatedPage!);
				}

				Assert.All(contents, section => Assert.Equal(1, section[0].CreationCount));
				foreach (var section in contents)
					section[0].CreatedPage!.SafeAreaEdges = SafeAreaEdges.Container;

				var pager = Assert.IsType<ShellItemHandler>(tabs.Handler)._viewPager!;
				var sectionRoots = tabs.Items.Select(section =>
					Assert.IsAssignableFrom<AView>(section.Handler!.PlatformView)).ToArray();
				var pageRoots = contents.Select(section =>
					Assert.IsAssignableFrom<AView>(section[0].CreatedPage!.Handler!.PlatformView)).ToArray();

				async Task WaitForSettledTab(int selectedIndex)
				{
					var content = contents[selectedIndex][0];
					await WaitForPage(content, content.CreatedPage!);
					await AssertEventually(() =>
					{
						if (pager.CurrentItem != selectedIndex || pager.ScrollState != ViewPager2.ScrollStateIdle)
							return false;

						using var visibleRect = new global::Android.Graphics.Rect();
						for (int i = 0; i < sectionRoots.Length; i++)
						{
							if (!sectionRoots[i].IsAttachedToWindow || !sectionRoots[i].IsLaidOut ||
								!pageRoots[i].IsAttachedToWindow || !pageRoots[i].IsLaidOut ||
								pageRoots[i].Width <= 0 || pageRoots[i].Height <= 0 ||
								sectionRoots[i].GetGlobalVisibleRect(visibleRect) != (i == selectedIndex))
								return false;
						}
						return true;
					}, message: "Cached Shell tabs did not settle with only the selected section visible.");
				}

				await WaitForSettledTab(tabs.Items.Count - 1);
				var window = pageRoots[0].Context!.GetActivity()!.Window!;
				var decorView = window.DecorView;
				var controller = WindowCompat.GetInsetsController(window, decorView);
				Assert.NotNull(controller);
				using var originalInsets = ViewCompat.GetRootWindowInsets(decorView);
				Assert.NotNull(originalInsets);
				var originallyVisible = originalInsets.IsVisible(WindowInsetsCompat.Type.StatusBars());
				// Observe above MAUI's animation callbacks without replacing their DispatchModeStop behavior.
				var animationRoot = Assert.IsType<FakeActivityRootView>(
					pageRoots[0].GetParentOfType<FakeActivityRootView>());
				using var animations = new StatusBarAnimationObserver();
				var listeners = pageRoots.Select(root =>
				{
					var originalListener = MauiWindowInsetListener.FindListenerForView(root);
					Assert.NotNull(originalListener);
					var listener = new ReceivingWindowInsetsListener(originalListener);
					ViewCompat.SetOnApplyWindowInsetsListener(root, listener);
					return listener;
				}).ToArray();
				ViewCompat.SetWindowInsetsAnimationCallback(animationRoot, animations);

				static bool HasSameInsets(WindowInsetsCompat? actual, WindowInsetsCompat expected) =>
					actual is not null &&
					object.Equals(actual.GetInsets(WindowInsetsCompat.Type.SystemBars()),
						expected.GetInsets(WindowInsetsCompat.Type.SystemBars())) &&
					object.Equals(actual.GetInsets(WindowInsetsCompat.Type.DisplayCutout()),
						expected.GetInsets(WindowInsetsCompat.Type.DisplayCutout())) &&
					actual.IsVisible(WindowInsetsCompat.Type.StatusBars()) ==
						expected.IsVisible(WindowInsetsCompat.Type.StatusBars());

				async Task<WindowInsetsCompat> SetStatusBarsVisible(bool visible)
				{
					using var before = ViewCompat.GetRootWindowInsets(decorView);
					Assert.NotNull(before);
					var visibilityChanged = before.IsVisible(WindowInsetsCompat.Type.StatusBars()) != visible;
					var completedAnimations = animations.CompletedCount;
					if (visibilityChanged)
					{
						if (visible)
							controller.Show(WindowInsetsCompat.Type.StatusBars());
						else
							controller.Hide(WindowInsetsCompat.Type.StatusBars());
					}

					await AssertEventually(() =>
					{
						using var current = ViewCompat.GetRootWindowInsets(decorView);
						return current is not null &&
							current.IsVisible(WindowInsetsCompat.Type.StatusBars()) == visible &&
							current.GetInsets(WindowInsetsCompat.Type.StatusBars()) is { } statusBarInsets &&
							(statusBarInsets.Top > 0) == visible &&
							!animations.IsRunning &&
							(!visibilityChanged || animations.CompletedCount > completedAnimations);
					}, timeout: 3000, message: $"The native status bar did not finish changing visibility to {visible}.");

					// Drain deferred post-animation traversals before changing tabs. These callbacks
					// only wait for frames; they never request or dispatch insets.
					for (int frame = 0; frame < 2; frame++)
					{
						var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
						using var callback = new Java.Lang.Runnable(() => animationRoot.Post(() => completed.TrySetResult(true)));
						animationRoot.PostOnAnimation(callback);
						await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					}

					var settledInsets = ViewCompat.GetRootWindowInsets(decorView);
					Assert.NotNull(settledInsets);
					Assert.Equal(visible, settledInsets.IsVisible(WindowInsetsCompat.Type.StatusBars()));
					return settledInsets;
				}

				try
				{
					// ViewPager2 jumps to tab 2 before animating from tab 1 to tab 5.
					var cachedIndex = animatePastCachedTab ? 1 : 0;
					var activeIndex = animatePastCachedTab ? 0 : 2;
					var destinationIndex = animatePastCachedTab ? 4 : cachedIndex;
					var cachedListener = listeners[cachedIndex];
					var activeListener = listeners[activeIndex];

					tabs.CurrentItem = tabs.Items[cachedIndex];
					await WaitForSettledTab(cachedIndex);
					using var hiddenInsets = await SetStatusBarsVisible(false);
					await AssertEventually(() => cachedListener.InvocationCount > 0 &&
						HasSameInsets(cachedListener.LastReceivedInsets, hiddenInsets),
						timeout: 3000, message: "The cached tab did not receive the native hidden-status-bar insets.");

					tabs.CurrentItem = tabs.Items[activeIndex];
					await WaitForSettledTab(activeIndex);
					var counts = listeners.Select(listener => listener.InvocationCount).ToArray();
					using var latestInsets = await SetStatusBarsVisible(true);
					var latestSystemBars = latestInsets.GetInsets(WindowInsetsCompat.Type.SystemBars());
					var hiddenSystemBars = hiddenInsets.GetInsets(WindowInsetsCompat.Type.SystemBars());
					Assert.NotNull(latestSystemBars);
					Assert.NotNull(hiddenSystemBars);
					Assert.True(latestSystemBars.Top > hiddenSystemBars.Top,
						"Showing the native status bar must change the actual top inset.");
					await AssertEventually(() => activeListener.InvocationCount > counts[activeIndex] &&
						HasSameInsets(activeListener.LastReceivedInsets, latestInsets),
						timeout: 3000, message: "The active tab did not receive the changed native window insets.");
					for (int i = 0; i < listeners.Length; i++)
					{
						if (i != activeIndex)
							Assert.Equal(counts[i], listeners[i].InvocationCount);
					}
					Assert.True(HasSameInsets(cachedListener.LastReceivedInsets, hiddenInsets),
						"The offscreen cached tab must retain its old insets until it becomes visible.");

					using var visibleRect = new global::Android.Graphics.Rect();
					bool? hadLatestInsetsAtFirstDraw = null;
					var drawObserver = pager.ViewTreeObserver;
					Assert.NotNull(drawObserver);

					void OnDraw(object? sender, EventArgs args)
					{
						if (hadLatestInsetsAtFirstDraw is null && pager.CurrentItem == destinationIndex &&
							sectionRoots[cachedIndex].GetGlobalVisibleRect(visibleRect))
						{
							hadLatestInsetsAtFirstDraw = HasSameInsets(cachedListener.LastReceivedInsets, latestInsets);
						}
					}

					if (animatePastCachedTab)
					{
						drawObserver.Draw += OnDraw;
					}

					// No test-driven inset request, dispatch, or window change during navigation.
					try
					{
						tabs.CurrentItem = tabs.Items[destinationIndex];
						await WaitForSettledTab(destinationIndex);
						if (animatePastCachedTab)
						{
							Assert.True(hadLatestInsetsAtFirstDraw.HasValue,
								"The long jump did not draw the intermediate cached tab.");
							Assert.True(hadLatestInsetsAtFirstDraw == true,
								"The intermediate cached tab drew its first visible frame with stale insets.");
						}
						else
						{
							await AssertEventually(() => cachedListener.InvocationCount > counts[cachedIndex] &&
								HasSameInsets(cachedListener.LastReceivedInsets, latestInsets), timeout: 3000,
								message: "The reactivated cached tab did not receive the latest native window insets.");
						}
					}
					finally
					{
						if (animatePastCachedTab)
						{
							drawObserver.Draw -= OnDraw;
						}
					}

					using var reactivatedInsets = ViewCompat.GetRootWindowInsets(decorView);
					Assert.NotNull(reactivatedInsets);
					Assert.True(HasSameInsets(reactivatedInsets, latestInsets),
						"The native window insets must remain unchanged during navigation.");
					Assert.All(contents, section => Assert.Equal(1, section[0].CreationCount));
				}
				finally
				{
					try
					{
						using var restoredInsets = await SetStatusBarsVisible(originallyVisible);
					}
					finally
					{
						ViewCompat.SetWindowInsetsAnimationCallback(animationRoot, null);
						for (int i = 0; i < pageRoots.Length; i++)
						{
							pageRoots[i].TrySetMauiWindowInsetListener(pageRoots[i].Context!);
							listeners[i].Dispose();
						}
					}
				}
			});
		}

		[Fact]
		public async Task TopTabSelectionIsLazyAndCancelledSelectionDoesNotCreateContent()
		{
			SetupBuilder();
			var (shell, tabs, contents) = await InvokeOnMainThreadAsync(() => CreateShell(1, 3, 0, 1));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await WaitForFragments(tabs);
				var section = tabs.Items[0];
				var handler = Assert.IsType<ShellSectionHandler>(section.Handler);
				var selected = contents[0][1];
				await WaitForPage(selected, selected.CreatedPage!);
				Assert.Equal(0, contents[0][2].CreationCount);

				void CancelNavigation(object? sender, ShellNavigatingEventArgs args) => args.Cancel();
				shell.Navigating += CancelNavigation;
				try
				{
					handler.ContentTabLayout!.GetTabAt(2)!.Select();
					await AssertEventually(() => handler.ViewPager!.CurrentItem == 1);
					Assert.Same(selected, section.CurrentItem);
					Assert.Equal(0, contents[0][2].CreationCount);
				}
				finally
				{
					shell.Navigating -= CancelNavigation;
				}

				handler.ContentTabLayout!.GetTabAt(2)!.Select();
				var next = contents[0][2];
				await AssertEventually(() => next.CreatedPage is not null);
				await WaitForPage(next, next.CreatedPage!);
				handler.ContentTabLayout.GetTabAt(1)!.Select();
				await WaitForPage(selected, selected.CreatedPage!);
				handler.ContentTabLayout.GetTabAt(2)!.Select();
				await WaitForPage(next, next.CreatedPage!);

				Assert.Equal(0, contents[0][0].CreationCount);
				Assert.Equal(1, selected.CreationCount);
				Assert.Equal(1, next.CreationCount);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task FirstSelectionInitializesContentBeforePagerAnimationSettles(bool topTab)
		{
			SetupBuilder();
			var (shell, tabs, contents) = await InvokeOnMainThreadAsync(() => CreateShell(2, 2));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await WaitForFragments(tabs);
				var selected = topTab ? contents[0][1] : contents[1][0];
				Assert.Equal(0, selected.CreationCount);

				if (topTab)
					tabs.Items[0].CurrentItem = selected;
				else
					tabs.CurrentItem = tabs.Items[1];

				// The destination must already have a host, not wait for VP2's resumed lifecycle.
				var host = Assert.IsType<MauiNavHostFragment>(
					Assert.Single(GetFragment(selected).ChildFragmentManager.Fragments));
				Assert.NotNull(host.StackNavigationManager);
				Assert.Equal(1, selected.CreationCount);
				await WaitForPage(selected, selected.CreatedPage!);
			});
		}

		[Fact]
		public async Task ChangingContentInAnInactiveSectionDoesNotInitializeItsPages()
		{
			SetupBuilder();
			var (shell, tabs, contents) = await InvokeOnMainThreadAsync(() => CreateShell(2, 2));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await WaitForFragments(tabs);
				var inactive = contents[1];
				Assert.All(inactive, content => Assert.Equal(0, content.CreationCount));
				tabs.Items[1].CurrentItem = inactive[1];
				await AssertEventually(() =>
					((ShellSectionHandler)tabs.Items[1].Handler!).ViewPager!.CurrentItem == 1);
				Assert.All(inactive, content =>
				{
					Assert.Equal(0, content.CreationCount);
					Assert.Empty(GetFragment(content).ChildFragmentManager.Fragments);
				});
			});
		}

		[Fact]
		public async Task NavigationBeforeFirstSelectionIsReconciledWithoutDuplicatePushes()
		{
			SetupBuilder();
			var (shell, tabs, contents) = await InvokeOnMainThreadAsync(() => CreateShell(2, 1));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await WaitForFragments(tabs);
				var second = contents[1][0];
				var firstDetail = new ContentPage { Title = "First queued detail" };
				var secondDetail = new ContentPage { Title = "Second queued detail" };
				await tabs.Items[1].Navigation.PushAsync(firstDetail, false);
				await tabs.Items[1].Navigation.PushAsync(secondDetail, false);
				Assert.Equal(0, second.CreationCount);

				tabs.CurrentItem = tabs.Items[1];
				await WaitForPage(second, secondDetail);
				var root = Assert.IsType<TrackingPage>(second.CreatedPage);
				Assert.Equal(new IView[] { root, firstDetail, secondDetail },
					GetNavigationManager(second).NavigationStack);

				await shell.Navigation.PopAsync(false);
				await WaitForPage(second, firstDetail);
				await shell.Navigation.PopAsync(false);
				await WaitForPage(second, root);
				Assert.Equal(1, second.CreationCount);
			});
		}

		[Fact]
		public async Task InactiveTabChangesAndOverflowDoNotCreatePages()
		{
			SetupBuilder();
			var (shell, tabs, contents) = await InvokeOnMainThreadAsync(() => CreateShell(5, 1));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await WaitForFragments(tabs);
				var inactive = tabs.Items[2];
				inactive.IsVisible = false;
				await WaitForFragments(tabs);
				inactive.IsVisible = true;
				var added = new LazyContent("Added");
				var addedTab = new Tab { Title = "Added tab", Route = "added", Items = { added } };
				tabs.Items.Insert(1, addedTab);
				var extraContent = new LazyContent("Extra");
				tabs.Items[3].Items.Add(extraContent);
				await WaitForFragments(tabs);

				inactive.Title = "Renamed inactive tab";
				inactive.BadgeText = "7";
				inactive.IsEnabled = false;
				var itemHandler = Assert.IsType<ShellItemHandler>(tabs.Handler);
				var bottomTabs = itemHandler.BottomNavigationView!;
				Assert.Equal(inactive.Title, bottomTabs.Menu.GetItem(3)!.TitleFormatted!.ToString());
				Assert.Equal("7", bottomTabs.GetBadge(3)!.Text);
				Assert.False(bottomTabs.Menu.GetItem(3)!.IsEnabled);
				inactive.IsEnabled = true;

				Assert.All(contents.Skip(1).SelectMany(section => section),
					content => Assert.Equal(0, content.CreationCount));
				Assert.Equal(0, added.CreationCount);
				Assert.Equal(0, extraContent.CreationCount);

				var overflow = contents[4][0];
				await shell.GoToAsync("//tabs/tab4/content4_0", false);
				await AssertEventually(() => overflow.CreatedPage is not null);
				await WaitForPage(overflow, overflow.CreatedPage!);
				Assert.Equal(1, overflow.CreationCount);

				tabs.Items.Remove(addedTab);
				tabs.Items[2].Items.Remove(extraContent);
				await WaitForFragments(tabs);
				Assert.Equal(0, added.CreationCount);
				Assert.Equal(0, extraContent.CreationCount);
				Assert.Same(overflow.CreatedPage, shell.CurrentPage);
			});
		}

		[Fact]
		public async Task InactiveViewRecreationAndActiveResumePreserveLazyInitialization()
		{
			SetupBuilder();
			var (shell, tabs, contents) = await InvokeOnMainThreadAsync(() => CreateShell(2, 1));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await WaitForFragments(tabs);
				var first = contents[0][0];
				var second = contents[1][0];
				Assert.Equal(0, second.CreationCount);
				await WaitForPage(first, first.CreatedPage!);
				var manager = GetNavigationManager(first);
				var activeFragment = GetFragment(first);
				activeFragment.ParentFragmentManager.BeginTransaction()
					.SetMaxLifecycle(activeFragment, Lifecycle.State.Started!)
					.CommitNow();
				activeFragment.ParentFragmentManager.BeginTransaction()
					.SetMaxLifecycle(activeFragment, Lifecycle.State.Resumed!)
					.CommitNow();
				await WaitForPage(first, first.CreatedPage!);
				Assert.Same(manager, GetNavigationManager(first));

				var inactiveFragment = GetFragment(second);
				second.IsVisible = false;
				await WaitForFragments(tabs);
				second.IsVisible = true;
				await WaitForFragments(tabs);
				var recreatedFragment = GetFragment(second);
				Assert.NotSame(inactiveFragment, recreatedFragment);
				Assert.Equal(0, second.CreationCount);
				Assert.Empty(recreatedFragment.ChildFragmentManager.Fragments);

				tabs.CurrentItem = tabs.Items[1];
				await AssertEventually(() => second.CreatedPage is not null);
				await WaitForPage(second, second.CreatedPage!);
				Assert.Equal(1, first.CreationCount);
				Assert.Equal(1, second.CreationCount);
			});
		}

		[Fact]
		public async Task RecreatingVisitedContentRetainsItsRootAndNavigationStack()
		{
			SetupBuilder();
			var (shell, tabs, contents) = await InvokeOnMainThreadAsync(() => CreateShell(2, 1));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await WaitForFragments(tabs);
				var first = contents[0][0];
				var second = contents[1][0];
				Assert.Equal(0, second.CreationCount);
				tabs.CurrentItem = tabs.Items[1];
				await AssertEventually(() => second.CreatedPage is not null);
				var root = second.CreatedPage!;
				await WaitForPage(second, root);
				var detail = new ContentPage { Title = "Retained detail" };
				await shell.Navigation.PushAsync(detail, false);
				await WaitForPage(second, detail);
				var manager = GetNavigationManager(second);

				tabs.CurrentItem = tabs.Items[0];
				await WaitForPage(first, first.CreatedPage!);
				var fragment = GetFragment(second);
				second.IsVisible = false;
				await WaitForFragments(tabs);
				second.IsVisible = true;
				await WaitForFragments(tabs);
				Assert.NotSame(fragment, GetFragment(second));

				tabs.CurrentItem = tabs.Items[1];
				await WaitForPage(second, detail);
				Assert.NotSame(manager, GetNavigationManager(second));
				Assert.Equal(new IView[] { root, detail }, GetNavigationManager(second).NavigationStack);
				Assert.Same(detail, shell.CurrentPage);
				Assert.Equal(1, second.CreationCount);

				await shell.Navigation.PopAsync(false);
				await WaitForPage(second, root);
			});
		}

		[Fact]
		public async Task ReconnectingShellPreservesStackWithoutCreatingInactiveContent()
		{
			SetupBuilder();
			var (shell, tabs, contents) = await InvokeOnMainThreadAsync(() => CreateShell(2, 1));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await WaitForFragments(tabs);
				var first = contents[0][0];
				var second = contents[1][0];
				Assert.Equal(0, second.CreationCount);
				var root = first.CreatedPage!;
				var detail = new ContentPage { Title = "Reconnected detail" };
				await shell.Navigation.PushAsync(detail, false);
				await WaitForPage(first, detail);

				var window = shell.Window!;
				var handler = shell.Handler!;
				var placeholder = new ContentPage { Content = new Label { Text = "Detached Shell" } };
				window.Page = placeholder;
				await OnLoadedAsync(placeholder);
				handler.DisconnectHandler();
				window.Page = shell;
				await WaitForFragments(tabs);
				await WaitForPage(first, detail);

				Assert.NotSame(handler, shell.Handler);
				Assert.Equal(new IView[] { root, detail }, GetNavigationManager(first).NavigationStack);
				Assert.Equal(1, first.CreationCount);
				Assert.Equal(0, second.CreationCount);

				tabs.CurrentItem = tabs.Items[1];
				await AssertEventually(() => second.CreatedPage is not null);
				await WaitForPage(second, second.CreatedPage!);
				Assert.Equal(1, second.CreationCount);
			});
		}

		static (Shell Shell, TabBar Tabs, LazyContent[][] Contents) CreateShell(
			int sectionCount, int contentCount, int selectedSection = 0, int selectedContent = 0)
		{
			var tabs = new TabBar { Route = "tabs" };
			var contents = new LazyContent[sectionCount][];
			for (int i = 0; i < sectionCount; i++)
			{
				var section = new Tab { Title = $"Tab {i}", Route = $"tab{i}" };
				contents[i] = new LazyContent[contentCount];
				for (int j = 0; j < contentCount; j++)
				{
					var content = new LazyContent($"content{i}_{j}");
					contents[i][j] = content;
					section.Items.Add(content);
				}
				tabs.Items.Add(section);
			}
			tabs.CurrentItem = tabs.Items[selectedSection];
			tabs.CurrentItem.CurrentItem = contents[selectedSection][selectedContent];
			return (new Shell { Items = { tabs } }, tabs, contents);
		}

		static Task WaitForFragments(TabBar tabs) => AssertEventually(() =>
		{
			var sections = ((IShellItemController)tabs).GetItems();
			if (tabs.Handler is not ShellItemHandler itemHandler || itemHandler._adapter is null)
				return false;

			for (int i = 0; i < sections.Count; i++)
			{
				if (itemHandler._adapter.GetRenderer(i) is not IShellObservableFragment renderer)
					return false;
				var expected = ((IShellSectionController)sections[i]).GetItems().Count;
				var fragments = renderer.Fragment.ChildFragmentManager.Fragments
					.OfType<ShellContentNavigationFragment>().ToList();
				if (fragments.Count(fragment => fragment.View is not null) != expected)
					return false;
				foreach (var fragment in fragments)
				{
					var host = fragment.ChildFragmentManager.Fragments.OfType<MauiNavHostFragment>().SingleOrDefault();
					if (host?.StackNavigationManager?.NavigationStack.LastOrDefault() is Page page && !page.IsLoaded)
						return false;
				}
			}
			return true;
		}, timeout: 3000, message: "Shell did not create its cached content fragment views.");

		static ShellContentNavigationFragment GetFragment(ShellContent content)
		{
			var section = Assert.IsAssignableFrom<ShellSection>(content.Parent);
			var item = Assert.IsAssignableFrom<ShellItem>(section.Parent);
			var itemHandler = Assert.IsType<ShellItemHandler>(item.Handler);
			var sectionIndex = ((IShellItemController)item).GetItems().IndexOf(section);
			var renderer = Assert.IsAssignableFrom<IShellObservableFragment>(
				itemHandler._adapter!.GetRenderer(sectionIndex));
			var sectionHandler = Assert.IsType<ShellSectionHandler>(section.Handler);
			var adapter = Assert.IsType<ShellContentFragmentAdapter>(sectionHandler.ViewPager!.Adapter);
			var contentIndex = ((IShellSectionController)section).GetItems().IndexOf(content);
			return Assert.IsType<ShellContentNavigationFragment>(
				renderer.Fragment.ChildFragmentManager.FindFragmentByTag($"f{adapter.GetItemId(contentIndex)}"));
		}

		static StackNavigationManager GetNavigationManager(ShellContent content) =>
			Assert.IsType<MauiNavHostFragment>(GetFragment(content).ChildFragmentManager.Fragments.Single())
				.StackNavigationManager!;

		async Task WaitForPage(ShellContent content, Page page)
		{
			await AssertEventually(() =>
			{
				var fragment = GetFragment(content);
				var host = fragment.ChildFragmentManager.Fragments.OfType<MauiNavHostFragment>().SingleOrDefault();
				var manager = host?.StackNavigationManager;
				return fragment.IsResumed && manager is not null && !manager.IsNavigating &&
					manager.NavigationStack.LastOrDefault() == page;
			}, timeout: 3000, message: "Selected Shell content did not finish native navigation.");
			await OnLoadedAsync(page);
			await OnFrameSetToNotEmpty(page);
		}

		sealed class ReceivingWindowInsetsListener : Java.Lang.Object, IOnApplyWindowInsetsListener
		{
			readonly MauiWindowInsetListener _innerListener;

			public ReceivingWindowInsetsListener(MauiWindowInsetListener innerListener)
			{
				_innerListener = innerListener;
			}

			public int InvocationCount { get; private set; }
			public WindowInsetsCompat? LastReceivedInsets { get; private set; }

			public WindowInsetsCompat? OnApplyWindowInsets(AView? view, WindowInsetsCompat? insets)
			{
				// Record delivery before the page consumes any safe-area insets.
				if (insets is not null)
				{
					LastReceivedInsets = insets;
					InvocationCount++;
				}
				return _innerListener.OnApplyWindowInsets(view, insets) ?? insets;
			}
		}

		sealed class StatusBarAnimationObserver : WindowInsetsAnimationCompat.Callback
		{
			readonly HashSet<WindowInsetsAnimationCompat> _runningAnimations = new();

			public StatusBarAnimationObserver() : base(DispatchModeContinueOnSubtree)
			{
			}

			public int CompletedCount { get; private set; }
			public bool IsRunning => _runningAnimations.Count > 0;

			public override void OnPrepare(WindowInsetsAnimationCompat? animation)
			{
				if (animation is not null && (animation.TypeMask & WindowInsetsCompat.Type.StatusBars()) != 0)
					_runningAnimations.Add(animation);
				base.OnPrepare(animation);
			}

			public override WindowInsetsCompat? OnProgress(
				WindowInsetsCompat? insets, IList<WindowInsetsAnimationCompat>? runningAnimations) => insets;

			public override void OnEnd(WindowInsetsAnimationCompat? animation)
			{
				if (animation is not null && _runningAnimations.Remove(animation))
					CompletedCount++;
				base.OnEnd(animation);
			}
		}

		sealed class LazyContent : ShellContent
		{
			public int CreationCount { get; private set; }
			public TrackingPage? CreatedPage { get; private set; }

			public LazyContent(string name)
			{
				Title = Route = name;
				ContentTemplate = new DataTemplate(() =>
				{
					CreationCount++;
					return CreatedPage = new TrackingPage(name);
				});
			}
		}

		sealed class TrackingPage : ContentPage
		{
			public int AppearingCount { get; private set; }

			public TrackingPage(string title)
			{
				Title = title;
				Content = new Label { Text = title };
			}

			protected override void OnAppearing()
			{
				base.OnAppearing();
				AppearingCount++;
			}
		}
	}
}
