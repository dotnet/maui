using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Android.Content.Res;
using Android.Views;
using Android.Views.Inspectors;
using AndroidX.AppCompat.Widget;
using AndroidX.CoordinatorLayout.Widget;
using AndroidX.Core.View;
using AndroidX.Core.Widget;
using AndroidX.DrawerLayout.Widget;
using AndroidX.RecyclerView.Widget;
using AndroidX.ViewPager2.Widget;
using Google.Android.Material.AppBar;
using Google.Android.Material.BottomNavigation;
using Google.Android.Material.Shape;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.Controls.Platform.Compatibility.ShellFlyoutTemplatedContentRenderer;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using ATextView = Android.Widget.TextView;
using AView = Android.Views.View;
using System.IO;
using System.Threading;
using AndroidX.AppCompat.Graphics.Drawable;
using AndroidX.AppCompat.App;
using Microsoft.Extensions.DependencyInjection;
using AActivity = Android.App.Activity;
using AActivityAttribute = Android.App.ActivityAttribute;
using ABundle = Android.OS.Bundle;
using AFrameLayout = Android.Widget.FrameLayout;
using AIntent = Android.Content.Intent;
using ShellHandler = Microsoft.Maui.Controls.Handlers.ShellHandler;
using ShellItemHandler = Microsoft.Maui.Controls.Handlers.ShellItemHandler;
using ShellSectionHandler = Microsoft.Maui.Controls.Handlers.ShellSectionHandler;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Shell)]
	[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
	[Trait(RendererHandlerVariant.TraitName, RendererHandlerVariant.AndroidShellRenderer)]
	public class ShellRendererTransitionTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task NavigatingFromModalToShellItemPreservesContentPosition(bool useTabBar) =>
			VerifyModalNavigationAsync(useTabBar: useTabBar);

		[Fact]
		public Task CustomItemRendererPreservesContentPositionAfterModalNavigation() =>
			VerifyModalNavigationAsync(useCustomRenderer: true);

		[Fact]
		public Task ResumingShellItemRequestsInsetsWithoutAnotherTransition() =>
			VerifyModalNavigationAsync(resumeAgain: true);

		[Fact]
		public Task CenteredEdgeToEdgeContentRemainsCenteredAfterModalNavigation() =>
			VerifyModalNavigationAsync(centerContent: true);

		[Fact]
		public async Task ResumingUnrelatedFragmentDoesNotRequestInsets()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				SetupShellHandlers(handlers);
				handlers.AddHandler<Shell, TransitionProbeShellRenderer>();
			}));

			var page = new ContentPage { Content = new Label { Text = "Shell content" } };
			var shell = await InvokeOnMainThreadAsync(() => new Shell { Items = { page } });
			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnLoadedAsync(page);
				var renderer = Assert.IsType<TransitionProbeShellRenderer>(shell.Handler);
				var current = renderer.LatestItemRenderer.Fragment;
				await AssertEventually(() => current.IsResumed);
				var manager = current.ParentFragmentManager;
				var container = Assert.IsAssignableFrom<ViewGroup>(current.View.Parent);
				using var unrelated = new InsetsRecordingFragment();
				try
				{
					manager.BeginTransaction()
						.Add(container.Id, unrelated)
						.SetMaxLifecycle(unrelated, AndroidX.Lifecycle.Lifecycle.State.Started)
						.CommitNow();
					var view = Assert.IsType<InsetsRecordingView>(unrelated.View);
					Assert.True(view.IsAttachedToWindow);
					Assert.False(unrelated.IsResumed);
					var requests = view.InsetRequestCount;

					// Observe direct requests synchronously, not window-wide inset redispatches.
					manager.BeginTransaction()
						.SetMaxLifecycle(unrelated, AndroidX.Lifecycle.Lifecycle.State.Resumed)
						.CommitNow();

					Assert.True(unrelated.IsResumed);
					Assert.Same(current, renderer.LatestItemRenderer.Fragment);
					Assert.Equal(requests, view.InsetRequestCount);
				}
				finally
				{
					manager.BeginTransaction().Remove(unrelated).CommitNow();
				}
			});
		}

		async Task VerifyModalNavigationAsync(
			bool useTabBar = false, bool useCustomRenderer = false, bool resumeAgain = false, bool centerContent = false)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				SetupShellHandlers(handlers);
				handlers.AddHandler<Shell, TransitionProbeShellRenderer>();
			}));

			var label = new Label { Text = "First line\nSecond line", HorizontalOptions = LayoutOptions.Center };
			var contentLayout = new VerticalStackLayout
			{
				VerticalOptions = centerContent ? LayoutOptions.Center : LayoutOptions.Start,
				HorizontalOptions = LayoutOptions.Center,
				Children = { label }
			};
			if (centerContent)
				contentLayout.SafeAreaEdges = SafeAreaEdges.None;

			var targetPage = new ContentPage
			{
				Content = contentLayout
			};
			Shell.SetNavBarIsVisible(targetPage, false);
			ShellItem target = useTabBar ? new TabBar() : new ShellItem();
			target.Route = "TransitionProbeTarget";
			target.Items.Add(new ShellSection { Items = { new ShellContent { Content = targetPage } } });
			target.Items.Add(new ShellSection { Items = { new ShellContent { Content = new ContentPage() } } });
			target.Items.Add(new ShellSection { Items = { new ShellContent { Content = new ContentPage() } } });

			var homePage = new ContentPage { Content = new Label { Text = "Home" } };
			var shell = await InvokeOnMainThreadAsync(() =>
			{
				var shell = new Shell();
				shell.Items.Add(homePage);
				shell.Items.Add(target);
				return shell;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnLoadedAsync(homePage);
				var renderer = Assert.IsType<TransitionProbeShellRenderer>(shell.Handler);
				renderer.UseCustomItemRenderer = useCustomRenderer || resumeAgain;
				await shell.Navigation.PushModalAsync(new ContentPage { Content = new Label { Text = "Modal" } });
				await shell.GoToAsync("//TransitionProbeTarget");
				await AssertEventually(() => renderer.LatestItemRenderer?.Fragment.IsResumed == true);

				Assert.Same(target, renderer.LatestItemRenderer.ShellItem);
				Assert.Empty(homePage.Navigation.ModalStack);

				await OnLoadedAsync(label);
				var pageView = (AView)targetPage.Handler.PlatformView;
				var labelView = (AView)label.Handler.PlatformView;
				using var insets = ViewCompat.GetRootWindowInsets(pageView);
				Assert.NotNull(insets);
				var topInset = insets.GetInsets(WindowInsetsCompat.Type.StatusBars()).Top;
				Assert.True(topInset > 0);
				var fragment = renderer.LatestItemRenderer.Fragment;
				var root = fragment.View;

				if (resumeAgain)
				{
					await AssertEventually(() => root.ScaleX == 1 && root.ScaleY == 1 && root.Alpha == 1);
					var manager = fragment.ParentFragmentManager;
					manager.BeginTransaction()
						.SetMaxLifecycle(fragment, AndroidX.Lifecycle.Lifecycle.State.Started)
						.CommitNow();
					Assert.False(fragment.IsResumed);
					Assert.True(root.IsAttachedToWindow);
					var recordingView = Assert.IsType<InsetsRecordingView>(root);
					var requests = recordingView.InsetRequestCount;

					manager.BeginTransaction()
						.SetMaxLifecycle(fragment, AndroidX.Lifecycle.Lifecycle.State.Resumed)
						.CommitNow();
					Assert.True(fragment.IsResumed);
					Assert.Same(root, fragment.View);
					Assert.Equal(requests + 1, recordingView.InsetRequestCount);
				}

				var pageLocation = new int[2];
				var labelLocation = new int[2];
				var expectedY = 0;
				var positionMatches = await Wait(() =>
				{
					pageView.GetLocationOnScreen(pageLocation);
					labelView.GetLocationOnScreen(labelLocation);
					expectedY = centerContent
						? pageLocation[1] + (pageView.Height - labelView.Height) / 2
						: Math.Max(pageLocation[1], topInset);
					return pageView.Height > 0 && labelView.Height > 0 &&
						root.ScaleX == 1 && root.ScaleY == 1 && root.Alpha == 1 &&
						Math.Abs(labelLocation[1] - expectedY) <= 1;
				});
				Assert.True(positionMatches,
					$"Expected label Y={expectedY}, actual={labelLocation[1]}, page Y={pageLocation[1]}, " +
					$"page height={pageView.Height}, label height={labelView.Height}, status bar={topInset}, " +
					$"layout padding={((AView)contentLayout.Handler.PlatformView).PaddingTop}, page padding={pageView.PaddingTop}, " +
					$"root scale={root.ScaleY}, alpha={root.Alpha}");
			});
		}

		class TransitionProbeShellRenderer : ShellRenderer
		{
			public TransitionProbeShellRenderer()
			{
			}

			public IShellItemRenderer LatestItemRenderer { get; private set; }
			public bool UseCustomItemRenderer { get; set; }

			protected override IShellItemRenderer CreateShellItemRenderer(ShellItem shellItem)
			{
				return LatestItemRenderer = UseCustomItemRenderer
					? new CustomShellItemRenderer(this)
					: base.CreateShellItemRenderer(shellItem);
			}
		}

		class CustomShellItemRenderer : ShellItemRenderer
		{
			public CustomShellItemRenderer(IShellContext shellContext) : base(shellContext)
			{
			}

			public override AView OnCreateView(LayoutInflater inflater, ViewGroup container, global::Android.OS.Bundle savedInstanceState)
			{
				var view = new InsetsRecordingView(inflater.Context);
				view.AddView(base.OnCreateView(inflater, container, savedInstanceState),
					new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
				return view;
			}
		}

		class InsetsRecordingFragment : AndroidX.Fragment.App.Fragment
		{
			public override AView OnCreateView(LayoutInflater inflater, ViewGroup container, global::Android.OS.Bundle savedInstanceState) =>
				new InsetsRecordingView(inflater.Context);
		}

		class InsetsRecordingView : global::Android.Widget.FrameLayout
		{
			public InsetsRecordingView(global::Android.Content.Context context) : base(context)
			{
			}

			public int InsetRequestCount { get; private set; }

			public override void RequestApplyInsets()
			{
				InsetRequestCount++;
				base.RequestApplyInsets();
			}
		}
	}

	[Category(TestCategory.Shell)]
	public partial class ShellTests
	{
		void SetupLateFocusableLabelBuilder() =>
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				var mapper = new PropertyMapper<ILabel, ILabelHandler>(LabelHandler.Mapper);
				mapper.AppendToMapping(nameof(ILabel.Text), (handler, label) =>
				{
					var focusable = !string.IsNullOrEmpty(label.Text);
					handler.PlatformView.Focusable = focusable;
					handler.PlatformView.FocusableInTouchMode = focusable;
				});
				handlers.AddHandler<Label>(_ => new LabelHandler(mapper));
			}));

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task NativeFocusTracksShellTitleViewMadeFocusableByMapper(bool initiallyFocusable)
		{
			SetupLateFocusableLabelBuilder();

			var entry = new Entry();
			var page = new ContentPage { Content = entry };
			var titleView = new Label
			{
				Text = initiallyFocusable ? "Title" : string.Empty,
				IsTextSelectable = false
			};
			Shell.SetTitleView(page, titleView);

			var shell = await CreateShellAsync(shell => shell.Items.Add(new TabBar
			{
				Items = { new ShellContent { Content = page } }
			}));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await AssertEventually(() =>
					titleView.Handler is not null && titleView.ToPlatform().IsAttachedToWindow &&
					entry.Handler is not null && entry.ToPlatform().IsAttachedToWindow);

				var platformView = titleView.ToPlatform();
				Assert.Empty(titleView.GestureRecognizers);
				Assert.Equal(initiallyFocusable, platformView.Focusable);
				Assert.Equal(initiallyFocusable, platformView.FocusableInTouchMode);

				Assert.True(entry.ToPlatform().RequestFocus());
				await AssertEventually(() => entry.IsFocused && !titleView.IsFocused);

				var focusedCount = 0;
				titleView.Focused += (_, _) => focusedCount++;
				if (!initiallyFocusable)
					titleView.Text = "Title";

				Assert.True(platformView.Focusable);
				Assert.True(platformView.FocusableInTouchMode);
				Assert.True(platformView.RequestFocus());
				await AssertEventually(() => platformView.HasFocus && titleView.IsFocused && !entry.IsFocused);
				Assert.Equal(1, focusedCount);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NativeFocusTracksShellFlyoutHeaderAndFooter(bool footer)
		{
			SetupLateFocusableLabelBuilder();

			var entry = new Entry();
			var label = new Label { Text = string.Empty, IsTextSelectable = false, HeightRequest = 48 };
			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem { Items = { new ContentPage { Content = entry } }, Title = "Flyout item" };
				shell.FlyoutBehavior = FlyoutBehavior.Locked;
				if (footer)
					shell.FlyoutFooter = label;
				else
					shell.FlyoutHeader = label;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await AssertEventually(() =>
					entry.Handler is not null && entry.ToPlatform().IsAttachedToWindow &&
					label.Handler is not null && label.ToPlatform().IsAttachedToWindow);

				var nativeEntry = entry.ToPlatform();
				var nativeLabel = label.ToPlatform();
				Assert.False(nativeLabel.Focusable);
				Assert.True(nativeEntry.RequestFocus());
				await AssertEventually(() => nativeEntry.IsFocused && entry.IsFocused);

				var focusedCount = 0;
				var unfocusedCount = 0;
				label.Focused += (_, _) => focusedCount++;
				label.Unfocused += (_, _) => unfocusedCount++;
				label.Text = "Flyout decoration";

				Assert.True(nativeLabel.FocusableInTouchMode);
				Assert.True(nativeLabel.RequestFocus());
				await AssertEventually(() => nativeLabel.IsFocused && label.IsFocused && !entry.IsFocused);
				Assert.Equal(1, focusedCount);
				Assert.False(PlatformFocusTracker.IsRemembered(nativeLabel));
				Assert.Same(label, nativeLabel.GetVisualTreeElement(searchAncestors: false));

				Assert.True(nativeEntry.RequestFocus());
				await AssertEventually(() => nativeEntry.IsFocused && entry.IsFocused && !label.IsFocused);
				Assert.Equal(1, unfocusedCount);
			});
		}

		[Fact]
		public async Task NativeFocusTracksSelectableShellTitleView()
		{
			SetupBuilder();

			var page = new ContentPage();
			var titleView = new Label { Text = "Title", IsTextSelectable = true };
			Shell.SetTitleView(page, titleView);

			var shell = await CreateShellAsync(shell => shell.Items.Add(new TabBar
			{
				Items = { new ShellContent { Content = page } }
			}));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await AssertEventually(() =>
					titleView.Handler is not null && titleView.ToPlatform().IsAttachedToWindow);

				var platformView = titleView.ToPlatform();
				platformView.ClearFocus();
				await AssertEventually(() => !platformView.HasFocus && !titleView.IsFocused);
				Assert.True(platformView.RequestFocus());
				await AssertEventually(() => platformView.HasFocus);
				await AssertEventually(() => titleView.IsFocused);
			});
		}

		[Fact]
		public async Task NativeFocusTracksLateGestureShellTitleView()
		{
			SetupBuilder();

			var page = new ContentPage();
			var entry = new Entry();
			page.Content = entry;
			var titleView = new Label { Text = "Title" };
			Shell.SetTitleView(page, titleView);

			var shell = await CreateShellAsync(shell => shell.Items.Add(new TabBar
			{
				Items = { new ShellContent { Content = page } }
			}));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await AssertEventually(() =>
					titleView.Handler is not null && titleView.ToPlatform().IsAttachedToWindow &&
					entry.Handler is not null && entry.ToPlatform().IsAttachedToWindow);

				var platformView = titleView.ToPlatform();
				Assert.False(platformView.Focusable);
				Assert.False(PlatformFocusTracker.IsRemembered(platformView));
				platformView.ClearFocus();
				await AssertEventually(() => !platformView.HasFocus && !titleView.IsFocused);
				Assert.True(entry.ToPlatform().RequestFocus());
				await AssertEventually(() => entry.IsFocused);

				titleView.GestureRecognizers.Add(new LongPressGestureRecognizer());

				await AssertEventually(
					() => platformView.Focusable,
					message: "The late-added gesture did not make the title view focusable");
				Assert.True(PlatformFocusTracker.IsRemembered(platformView));
				platformView.FocusableInTouchMode = true;
				Assert.True(platformView.RequestFocus());
				await AssertEventually(
					() => platformView.HasFocus && titleView.IsFocused && !entry.IsFocused,
					message: "The focus tracker did not observe the title view's native focus");
			});
		}

		protected virtual MaterialToolbar GetShellToolbar(IElementHandler handler) =>
			GetPlatformToolbar(handler);

		[Theory]
		[InlineData(1)]
		[InlineData(2)]
		public async Task TabFocusSkipsShellPageContainers(int buttonCount)
		{
			SetupBuilder();

			var layout = new VerticalStackLayout();
			var buttons = Enumerable.Range(1, buttonCount).Select(i => new Button { Text = $"Button {i}" }).ToArray();
			foreach (var button in buttons)
				layout.Children.Add(button);

			var page = new ContentPage
			{
				Content = new ScrollView { Content = layout }
			};
			var shell = await CreateShellAsync(shell =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Disabled;
				shell.Items.Add(page);
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				foreach (var button in buttons)
				{
					await OnLoadedAsync(button);
					await OnFrameSetToNotEmpty(button);
				}
				var firstView = Assert.IsAssignableFrom<AView>(buttons[0].Handler.PlatformView);

				Assert.True(firstView.RequestFocusFromTouch());
				if (buttonCount == 1)
				{
					// When there is no next target, focus stays on the current button.
					Assert.Equal(firstView, firstView.FocusSearch(FocusSearchDirection.Forward) ?? firstView);
					Assert.Equal(firstView, firstView.FocusSearch(FocusSearchDirection.Backward) ?? firstView);
					return;
				}

				var lastView = Assert.IsAssignableFrom<AView>(buttons[^1].Handler.PlatformView);
				Assert.Equal(lastView, firstView.FocusSearch(FocusSearchDirection.Forward));
				Assert.Equal(lastView, firstView.FocusSearch(FocusSearchDirection.Backward));

				Assert.True(lastView.RequestFocus());
				Assert.Equal(firstView, lastView.FocusSearch(FocusSearchDirection.Forward));
				var focusables = firstView.RootView.GetFocusables(FocusSearchDirection.Forward);
				Assert.DoesNotContain(focusables, v => v is RecyclerView && v.Parent is ViewPager2);
			});
		}

		[Fact]
		public async Task TabFocusPreservesPagerFallbackAndReachesToolbarAction()
		{
			SetupBuilder();

			var label = new Label { Text = "Only a label" };
			var save = new ToolbarItem { Text = "Save", Order = ToolbarItemOrder.Primary };
			var page = new ContentPage
			{
				Content = label,
				ToolbarItems = { save }
			};
			var shell = await CreateShellAsync(shell =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Disabled;
				shell.Items.Add(page);
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnLoadedAsync(label);
				await OnFrameSetToNotEmpty(label);

				var labelView = Assert.IsAssignableFrom<AView>(label.Handler.PlatformView);
				var pager = Assert.IsAssignableFrom<RecyclerView>(labelView.GetParentOfType<RecyclerView>());
				Assert.IsAssignableFrom<ViewPager2>(pager.Parent);
				ATextView saveView = null;
				await AssertEventually(() =>
					(saveView = GetShellToolbar(shell.Handler)?.GetChildrenOfType<ATextView>()
						.FirstOrDefault(item => item.Text == save.Text)) is { IsShown: true });

				Assert.True(pager.RequestFocusFromTouch());
				Assert.True(pager.IsFocused);
				Assert.Same(saveView, pager.FocusSearch(FocusSearchDirection.Forward));
				Assert.Same(pager, saveView.FocusSearch(FocusSearchDirection.Backward));
			});
		}

		[Theory]
		[InlineData(FlowDirection.LeftToRight, FlowDirection.RightToLeft, false, false)]
		[InlineData(FlowDirection.RightToLeft, FlowDirection.LeftToRight, false, false)]
		[InlineData(FlowDirection.MatchParent, FlowDirection.LeftToRight, false, false)]
		[InlineData(FlowDirection.MatchParent, FlowDirection.RightToLeft, false, false)]
		[InlineData(FlowDirection.MatchParent, FlowDirection.LeftToRight, true, false)]
		[InlineData(FlowDirection.MatchParent, FlowDirection.RightToLeft, true, false)]
		[InlineData(FlowDirection.MatchParent, FlowDirection.LeftToRight, true, true)]
		[InlineData(FlowDirection.MatchParent, FlowDirection.RightToLeft, true, true)]
		public async Task ShellRouteSlidesSecondStepInsideModalNavigationPage(
			FlowDirection flowDirection, FlowDirection inheritedDirection, bool updateDirection, bool inheritFromShell)
		{
			SetupBuilder();
			const string flowRoute = "Issue21749Flow";
			const string nextStepRoute = "Issue21749NextStep";
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var window = shell.Window;
				var hadWindowFlowDirection = window.IsSet(Controls.Window.FlowDirectionProperty);
				var originalWindowFlowDirection = window.FlowDirection;
				var hadShellFlowDirection = shell.IsSet(VisualElement.FlowDirectionProperty);
				var originalShellFlowDirection = shell.FlowDirection;
				try
				{
					Routing.RegisterRoute(flowRoute, typeof(Issue21749ModalFlow));
					Routing.RegisterRoute(nextStepRoute, typeof(Issue21749FlowEndPage));
					if (inheritFromShell)
					{
						shell.FlowDirection = inheritedDirection;
						window.FlowDirection = FlowDirection.MatchParent;
					}
					else
						window.FlowDirection = inheritedDirection;

					await shell.GoToAsync(flowRoute, animate: true).WaitAsync(TimeSpan.FromSeconds(5));
					var flow = Assert.IsType<Issue21749ModalFlow>(Assert.Single(shell.Navigation.ModalStack));
					var startPage = flow.CurrentPage;
					if (flowDirection != FlowDirection.MatchParent)
						flow.FlowDirection = flowDirection;
					Assert.Equal(flowDirection, flow.FlowDirection);
					var manager = Assert.IsType<NavigationViewHandler>(flow.Handler).StackNavigationManager;
					manager.SetNavigationViewFragmentType(typeof(SlideProbeFragment));

					await VerifyPushAndPopAsync();
					if (updateDirection)
					{
						// Change direction while the same modal is open, rather than recreating it.
						inheritedDirection = inheritedDirection == FlowDirection.LeftToRight
							? FlowDirection.RightToLeft
							: FlowDirection.LeftToRight;
						if (inheritFromShell)
							shell.FlowDirection = inheritedDirection;
						else
							window.FlowDirection = inheritedDirection;
						await VerifyPushAndPopAsync();
					}

					async Task VerifyPushAndPopAsync()
					{
						if (inheritFromShell)
						{
							Assert.Equal(FlowDirection.MatchParent, window.FlowDirection);
							Assert.Equal(inheritedDirection, ((IWindow)window).FlowDirection);
						}
						var effectiveDirection = flowDirection == FlowDirection.MatchParent ? inheritedDirection : flowDirection;
						var nativeDirection = effectiveDirection == FlowDirection.RightToLeft ? LayoutDirection.Rtl : LayoutDirection.Ltr;
						await AssertEventually(() => ((AView)flow.Handler.PlatformView).LayoutDirection == nativeDirection,
							timeout: 5000, message: "The modal navigation view did not inherit the expected layout direction.");

						await shell.GoToAsync(nextStepRoute, animate: true).WaitAsync(TimeSpan.FromSeconds(5));

						Assert.Same(flow, Assert.Single(shell.Navigation.ModalStack));
						Assert.Collection(flow.Navigation.NavigationStack,
							page => Assert.Same(startPage, page),
							page => Assert.IsType<Issue21749FlowEndPage>(page));
						SlideProbeFragment fragment = null;
						await AssertEventually(() =>
							(fragment = manager.NavHost.ChildFragmentManager.PrimaryNavigationFragment as SlideProbeFragment)?.EnterAnimation != null &&
							fragment.View?.IsAttachedToWindow == true,
							timeout: 5000, message: "Step 2 did not create an enter animation on an attached fragment.");
						var enterAnimation = fragment.EnterAnimation;

						// Do not Reset/GetTransformation until Android itself has rendered the animation.
						// Otherwise a captured but never started animation could make this test pass.
						await AssertEventually(() => enterAnimation.HasStarted && enterAnimation.HasEnded,
							timeout: 5000, message: "Step 2's enter animation did not start and finish.");
						Assert.True(fragment.View.IsAttachedToWindow);

						await shell.GoToAsync("..", animate: true).WaitAsync(TimeSpan.FromSeconds(5));
						Assert.Same(startPage, flow.CurrentPage);
						Assert.Same(startPage, Assert.Single(flow.Navigation.NavigationStack));
						Assert.Same(flow, Assert.Single(shell.Navigation.ModalStack));
						await AssertEventually(() => fragment.ExitAnimation != null,
							timeout: 5000, message: "Step 2 did not create a back-navigation exit animation.");
						var exitAnimation = fragment.ExitAnimation;
						await AssertEventually(() => exitAnimation.HasStarted && exitAnimation.HasEnded,
							timeout: 5000, message: "Step 2's back-navigation exit animation did not start and finish.");
						await OnLoadedAsync(startPage).WaitAsync(TimeSpan.FromSeconds(5));

						var expectedOffsetSign = effectiveDirection == FlowDirection.RightToLeft ? -1 : 1;
						AssertSlideOffset(enterAnimation, expectedOffsetSign, "forward enter");
						AssertSlideOffset(exitAnimation, expectedOffsetSign, "back exit");
					}
				}
				finally
				{
					try
					{
						while (shell.Navigation.ModalStack.Count > 0)
							await shell.Navigation.PopModalAsync(animated: false).WaitAsync(TimeSpan.FromSeconds(5));
					}
					finally
					{
						if (hadShellFlowDirection)
							shell.FlowDirection = originalShellFlowDirection;
						else
							shell.ClearValue(VisualElement.FlowDirectionProperty);
						if (hadWindowFlowDirection)
							window.FlowDirection = originalWindowFlowDirection;
						else
							window.ClearValue(Controls.Window.FlowDirectionProperty);
						Routing.UnRegisterRoute(nextStepRoute);
						Routing.UnRegisterRoute(flowRoute);
					}
				}
			});
		}

		static void AssertSlideOffset(AAnimation animation, int expectedOffsetSign, string transition)
		{
			// Rendering has completed; sampling cannot interfere with Android's animation clock.
			const int size = 200;
			animation.Reset();
			animation.Initialize(size, size, size, size);
			animation.StartTime = 0;
			using var transformation = new Transformation();
			animation.GetTransformation(animation.ComputeDurationHint() / 2, transformation);
			var origin = new float[2];
			transformation.Matrix.MapPoints(origin);

			Assert.True(origin[0] * expectedOffsetSign > 0,
				$"Expected {transition} to have a {(expectedOffsetSign > 0 ? "positive" : "negative")} horizontal offset, but it was {origin[0]}.");
			Assert.InRange(transformation.Alpha, 0.01f, 0.99f);
		}

		public class SlideProbeFragment : NavigationViewFragment
		{
			internal AAnimation EnterAnimation { get; private set; }
			internal AAnimation ExitAnimation { get; private set; }

			public override AAnimation OnCreateAnimation(int transit, bool enter, int nextAnim)
			{
				var animation = base.OnCreateAnimation(transit, enter, nextAnim);
				if (enter)
					EnterAnimation = animation;
				else
					ExitAnimation = animation;

				return animation;
			}
		}

		class Issue21749ModalFlow : NavigationPage
		{
			public Issue21749ModalFlow() : base(new ContentPage { Title = "Step 1" })
			{
				Shell.SetPresentationMode(this, PresentationMode.ModalAnimated);
			}
		}

		class Issue21749FlowEndPage : ContentPage
		{
			public Issue21749FlowEndPage()
			{
				Title = "Step 2";
			}
		}

		[Fact]
		public async Task NestedShellRendersAfterReturningToItsShellContent()
		{
			SetupBuilder();

			var firstPage = new ContentPage { Content = new Label { Text = "First tab" } };
			var secondPage = new ContentPage { Content = new Label { Text = "Second tab" } };
			var firstTab = new Tab { Title = "First", Items = { new ShellContent { Content = firstPage } } };
			var secondTab = new Tab { Title = "Second", Items = { new ShellContent { Content = secondPage } } };
			var nestedShell = new Shell
			{
				FlyoutBehavior = FlyoutBehavior.Disabled,
				Items = { new TabBar { Items = { firstTab, secondTab } } }
			};
			var mainPage = new ContentPage();
			var shell = await CreateShellAsync(outer =>
			{
				outer.FlyoutBehavior = FlyoutBehavior.Disabled;
				outer.Items.Add(new FlyoutItem
				{
					Route = "MainPage",
					Items = { new ShellSection { Items = { new ShellContent { Content = mainPage } } } }
				});
				outer.Items.Add(new TabBar
				{
					Route = "Dashboard",
					Items = { new Tab { Items = { new ShellContent { ContentTemplate = new DataTemplate(() => nestedShell) } } } }
				});
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnLoadedAsync(mainPage);
				for (int i = 0; i < 3; i++)
				{
					await shell.GoToAsync("//Dashboard");
					await AssertEventually(() => nestedShell.CurrentPage == firstPage && IsRendered(firstPage) &&
						(nestedShell.Handler?.PlatformView as ViewGroup)?.GetFirstChildOfType<BottomNavigationView>() is { IsAttachedToWindow: true });

					nestedShell.CurrentItem.CurrentItem = secondTab;
					await AssertEventually(() => nestedShell.CurrentPage == secondPage && IsRendered(secondPage));
					nestedShell.CurrentItem.CurrentItem = firstTab;
					await AssertEventually(() => nestedShell.CurrentPage == firstPage && IsRendered(firstPage));

					await shell.GoToAsync("//MainPage");
					await AssertEventually(() => IsRendered(mainPage));
				}
			});

			static bool IsRendered(Page page) =>
				page.Handler?.PlatformView is AView { IsAttachedToWindow: true, Width: > 0, Height: > 0 };
		}

		[Fact]
		public async Task NestedShellWithManualDisconnectPolicyKeepsHandlerWhenHostViewIsDestroyed()
		{
			SetupBuilder();

			var mainPage = new ContentPage();
			var nestedPage = new ContentPage();
			var nestedShell = new Shell { FlyoutBehavior = FlyoutBehavior.Disabled, Items = { nestedPage } };
			HandlerProperties.SetDisconnectPolicy(nestedShell, HandlerDisconnectPolicy.Manual);

			var shell = await CreateShellAsync(outer =>
			{
				outer.FlyoutBehavior = FlyoutBehavior.Disabled;
				outer.Items.Add(new FlyoutItem
				{
					Route = "MainPage",
					Items = { new ShellSection { Items = { new ShellContent { Content = mainPage } } } }
				});
				outer.Items.Add(new TabBar
				{
					Route = "Dashboard",
					Items = { new Tab { Items = { new ShellContent { ContentTemplate = new DataTemplate(() => nestedShell) } } } }
				});
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				try
				{
					await OnLoadedAsync(mainPage);
					await shell.GoToAsync("//Dashboard");
					await AssertEventually(() => nestedShell.CurrentPage == nestedPage &&
						nestedPage.Handler?.PlatformView is AView { IsAttachedToWindow: true });

					var handler = Assert.IsAssignableFrom<IElementHandler>(nestedShell.Handler);
					var platformView = Assert.IsAssignableFrom<AView>(handler.PlatformView);
					var host = FindHostFragment(shell.Handler.MauiContext.GetFragmentManager(), platformView);
					Assert.NotNull(host);

					// Observe OnDestroyView completion, not just removal of the nested view from the window.
					var manager = host.ParentFragmentManager;
					using var observer = new HostViewDestructionObserver(host);
					manager.RegisterFragmentLifecycleCallbacks(observer, false);
					try
					{
						await shell.GoToAsync("//MainPage");
						await AssertEventually(() => observer.ViewDestroyed, timeout: 3000,
							message: "The Dashboard host fragment did not destroy its view.");

						Assert.Same(handler, nestedShell.Handler);
						Assert.Same(platformView, handler.PlatformView);
					}
					finally
					{
						manager.UnregisterFragmentLifecycleCallbacks(observer);
					}
				}
				finally
				{
					nestedShell.Handler?.DisconnectHandler();
				}

				Assert.Null(nestedShell.Handler);
			});

			static AFragment FindHostFragment(AFragmentManager manager, AView nestedView)
			{
				foreach (var fragment in manager.Fragments)
				{
					if (fragment.View is not { } fragmentView)
						continue;

					for (var view = nestedView; view is not null; view = view.Parent as AView)
					{
						if (view != fragmentView)
							continue;

						if (fragment is ShellFragmentContainer or Controls.Handlers.ShellContentNavigationFragment)
							return fragment;

						var host = FindHostFragment(fragment.ChildFragmentManager, nestedView);
						if (host is not null)
							return host;

						break;
					}
				}

				return null;
			}
		}

		sealed class HostViewDestructionObserver(AFragment host) : AFragmentManager.FragmentLifecycleCallbacks
		{
			public bool ViewDestroyed { get; private set; }

			public override void OnFragmentViewDestroyed(AFragmentManager manager, AFragment fragment)
			{
				if (fragment == host)
					ViewDestroyed = true;
			}
		}

		[Fact(DisplayName = "Collapsible SearchHandler Icon Uses ForegroundColor Set On Parent Shell Element")]
		public async Task CollapsibleSearchHandlerIconUsesForegroundColorSetOnParentShellElement()
		{
			SetupBuilder();

			var page = new ContentPage();
			Shell.SetSearchHandler(page, new SearchHandler { SearchBoxVisibility = SearchBoxVisibility.Collapsible });

			// The color is set on the TabBar, not on the page or on the Shell.
			var tabBar = new TabBar { Items = { new ShellContent { Content = page } } };
			Shell.SetBackgroundColor(tabBar, Colors.White);
			Shell.SetTitleColor(tabBar, Colors.Black);
			Shell.SetForegroundColor(tabBar, Colors.Red);

			var shell = await CreateShellAsync(shell => shell.Items.Add(tabBar));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnLoadedAsync(page);

				var toolbar = GetShellToolbar(shell.Handler);
				Assert.Equal(1, toolbar.Menu.Size());

				using (var bitmap = RenderSearchIcon(toolbar))
					await bitmap.AssertContainsColor(Colors.Red);

				Shell.SetForegroundColor(tabBar, Colors.Lime);

				using (var bitmap = RenderSearchIcon(toolbar))
				{
					await bitmap.AssertContainsColor(Colors.Lime);
					await bitmap.AssertDoesNotContainColor(Colors.Red);
				}
			});

			static global::Android.Graphics.Bitmap RenderSearchIcon(MaterialToolbar toolbar)
			{
				// The collapsible SearchHandler is the only menu item.
				var icon = toolbar.Menu.GetItem(0).Icon;
				var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(icon.IntrinsicWidth, icon.IntrinsicHeight, global::Android.Graphics.Bitmap.Config.Argb8888);
				using var canvas = new global::Android.Graphics.Canvas(bitmap);
				icon.SetBounds(0, 0, canvas.Width, canvas.Height);
				icon.Draw(canvas);
				return bitmap;
			}
		}

		[Fact(DisplayName = "No crash going back using 'Shell.Current.GoToAsync(\"..\")'")]
		public async Task GoingBackUsingGoToAsyncMethod()
		{
			SetupBuilder();

			var page1 = new ContentPage();

			var page2Content = new Label { Text = "Test" };
			var page2 = new ContentPage { Content = page2Content };

			var pointerGestureRecognizer = new PointerGestureRecognizer();
			pointerGestureRecognizer.PointerPressed += (sender, args) =>
			{
				Console.WriteLine("Page Content pressed");
			};

			page2Content.GestureRecognizers.Add(pointerGestureRecognizer);

			var shell = await CreateShellAsync((shell) =>
			{
				shell.Items.Add(new TabBar()
				{
					Items =
					{
						new ShellContent()
						{
							Route = "Item1",
							Content = page1
						},
						new ShellContent()
						{
							Route = "Item2",
							Content = page2
						},
					}
				});
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler;
				await OnLoadedAsync(page1);
				await shell.GoToAsync("//Item2");
				await shell.GoToAsync("..");

				await shell.GoToAsync("//Item1");
				await shell.GoToAsync("//Item2");
				await shell.Navigation.PopAsync();

				await shell.GoToAsync("//Item1");
				await shell.GoToAsync("//Item2");
				await shell.GoToAsync("..");
			});
		}

		[Fact(DisplayName = "Overlapping GoToAsync(\"..\") calls each pop one page")]
		public async Task OverlappingRelativePopsEachPopAPage()
		{
			SetupBuilder();

			Routing.RegisterRoute("overlapPopFirst", typeof(QueryTrackingPage));
			Routing.RegisterRoute("overlapPopSecond", typeof(ContentPage));
			Routing.RegisterRoute("overlapPopThird", typeof(ContentPage));

			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new ShellContent()
				{
					Route = "Item1",
					Content = new ContentPage()
				});
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await shell.GoToAsync($"overlapPopFirst?{nameof(QueryTrackingPage.TestValue)}=1");
				var firstPage = (QueryTrackingPage)shell.CurrentPage;
				await shell.GoToAsync("overlapPopSecond");
				await shell.GoToAsync("overlapPopThird");

				// Fire two relative pops without awaiting the first,
				// like a double tap on the hardware back button
				var pop1 = shell.GoToAsync("..");
				var pop2 = shell.GoToAsync("..");
				await Task.WhenAll(pop1, pop2);

				// Wait until the navigation stack stops changing before asserting
				int settledCount = -1;
				await AssertEventually(() =>
				{
					var count = shell.Navigation.NavigationStack.Count;
					if (count == settledCount)
						return true;

					settledCount = count;
					return false;
				}, timeout: 4000, interval: 500, message: "Navigation stack never settled");

				Assert.Equal(2, shell.Navigation.NavigationStack.Count);
				Assert.Same(firstPage, shell.CurrentPage);
				Assert.Equal("1", firstPage.TestValue);
			});
		}

		class QueryTrackingPage : ContentPage, IQueryAttributable
		{
			public string TestValue { get; private set; }

			public void ApplyQueryAttributes(System.Collections.Generic.IDictionary<string, object> query) =>
				TestValue = query.TryGetValue(nameof(TestValue), out var value) ? (string)value : null;
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task CanHideNavBarShadow(bool navBarHasShadow)
		{
			SetupBuilder();

			var contentPage = new ContentPage() { Title = "Flyout Item" };
			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem() { Items = { contentPage } };

				shell.FlyoutContent = new VerticalStackLayout()
				{
					new Label(){ Text = "Flyout Content"}
				};

				Shell.SetNavBarHasShadow(contentPage, navBarHasShadow);
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler;
				await Task.Delay(100);

				var platformToolbar = GetPlatformToolbar((IPlatformViewHandler)shell.Handler);
				var appBar = platformToolbar.Parent.GetParentOfType<AppBarLayout>();

				if (navBarHasShadow)
					Assert.True(appBar.Elevation > 0);
				else
					Assert.True(appBar.Elevation == 0);
			});
		}

		[Fact(DisplayName = "Back button IconOverride keeps its aspect ratio")]
		public async Task BackButtonIconOverrideKeepsItsAspectRatio()
		{
			SetupBuilder();

			var icon = new FontImageSource { Glyph = "\u2039" };
			var secondPage = new ContentPage();
			Shell.SetBackButtonBehavior(secondPage, new BackButtonBehavior { IconOverride = icon });

			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new ContentPage();
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await shell.Navigation.PushAsync(secondPage);
				await AssertEventually(() => GetShellToolbar(shell.Handler)?.NavigationIcon is not null);

				var backButton = GetShellToolbar(shell.Handler).GetChildrenOfType<AppCompatImageButton>().First();
				using var backButtonBitmap = await backButton.ToBitmap(MauiContext);

				var iconDrawable = (await icon.GetPlatformImageAsync(MauiContext)).Value;
				iconDrawable.SetBounds(0, 0, iconDrawable.IntrinsicWidth, iconDrawable.IntrinsicHeight);
				using var iconBitmap = global::Android.Graphics.Bitmap.CreateBitmap(iconDrawable.IntrinsicWidth, iconDrawable.IntrinsicHeight, global::Android.Graphics.Bitmap.Config.Argb8888);
				using (var canvas = new global::Android.Graphics.Canvas(iconBitmap))
				{
					iconDrawable.Draw(canvas);
				}

				var expected = GetDrawnBounds(iconBitmap);
				var actual = GetDrawnBounds(backButtonBitmap);
				Assert.Equal((double)expected.Width() / expected.Height(), (double)actual.Width() / actual.Height(), 0.15);
			});
		}

		[Fact(DisplayName = "Back button IconOverride with an extreme aspect ratio is still drawn")]
		public async Task BackButtonIconOverrideWithExtremeAspectRatioIsDrawn()
		{
			SetupBuilder();

			byte[] iconBytes;
			using (var iconBitmap = global::Android.Graphics.Bitmap.CreateBitmap(1000, 1, global::Android.Graphics.Bitmap.Config.Argb8888))
			using (var stream = new System.IO.MemoryStream())
			{
				iconBitmap.EraseColor(global::Android.Graphics.Color.White);
				iconBitmap.Compress(global::Android.Graphics.Bitmap.CompressFormat.Png, 100, stream);
				iconBytes = stream.ToArray();
			}

			var secondPage = new ContentPage();
			Shell.SetBackButtonBehavior(secondPage, new BackButtonBehavior { IconOverride = ImageSource.FromStream(() => new System.IO.MemoryStream(iconBytes)) });

			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new ContentPage();
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await shell.Navigation.PushAsync(secondPage);
				await AssertEventually(() => GetShellToolbar(shell.Handler)?.NavigationIcon is not null);

				var backButton = GetShellToolbar(shell.Handler).GetChildrenOfType<AppCompatImageButton>().First();
				using var backButtonBitmap = await backButton.ToBitmap(MauiContext);

				Assert.False(GetDrawnBounds(backButtonBitmap).IsEmpty);
			});
		}

		static global::Android.Graphics.Rect GetDrawnBounds(global::Android.Graphics.Bitmap bitmap)
		{
			var pixels = new int[bitmap.Width * bitmap.Height];
			bitmap.GetPixels(pixels, 0, bitmap.Width, 0, 0, bitmap.Width, bitmap.Height);

			int left = bitmap.Width, top = bitmap.Height, right = -1, bottom = -1;
			for (int i = 0; i < pixels.Length; i++)
			{
				if (global::Android.Graphics.Color.GetAlphaComponent(pixels[i]) > 127)
				{
					left = Math.Min(left, i % bitmap.Width);
					right = Math.Max(right, i % bitmap.Width);
					top = Math.Min(top, i / bitmap.Width);
					bottom = Math.Max(bottom, i / bitmap.Width);
				}
			}

			return new global::Android.Graphics.Rect(left, top, right + 1, bottom + 1);
		}

		[Theory(DisplayName = "Shell flyout default background follows app theme changes on Material 3")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task FlyoutDefaultBackgroundFollowsAppThemeChangesOnMaterial3(bool setFlyoutBackgroundColor)
		{
			if (!RuntimeFeature.IsMaterial3Enabled)
				return;

			SetupBuilder();

			// Shells left subscribed by other tests must not receive this theme change
			var previousApplication = Application.Current;
			var app = new Application();

			try
			{
				var shell = await CreateShellAsync(shell =>
				{
					shell.Items.Add(new FlyoutItem { Items = { new ShellContent { Content = new ContentPage() } } });
					if (setFlyoutBackgroundColor)
						shell.FlyoutBackgroundColor = Colors.Orange;
				});

				await CreateHandlerAndAddToWindow(shell, async () =>
				{
					var flyout = GetFlyoutPlatformView((IShellContext)shell.Handler);
					var background = Assert.IsType<global::Android.Graphics.Drawables.ColorDrawable>(flyout.Background);
					var expected = setFlyoutBackgroundColor ? global::Android.Graphics.Color.Magenta : background.Color;
					background.Color = global::Android.Graphics.Color.Magenta;

					app.UserAppTheme = app.RequestedTheme == ApplicationModel.AppTheme.Dark ? ApplicationModel.AppTheme.Light : ApplicationModel.AppTheme.Dark;

					Assert.Equal(expected, Assert.IsType<global::Android.Graphics.Drawables.ColorDrawable>(flyout.Background).Color);
					await Task.CompletedTask;
				});
			}
			finally
			{
				Application.Current = previousApplication;
			}
		}

		[Fact(DisplayName = "Shell BackgroundColor preserves Material 3 AppBar lift-on-scroll styling")]
		public async Task BackgroundColorPreservesMaterial3AppBarLiftOnScrollStyling()
		{
			if (!RuntimeFeature.UseMauiAndroidSystemBarBackgrounds || !RuntimeFeature.IsMaterial3Enabled)
				return;

			SetupBuilder();

			var backgroundColor = Colors.Orange;
			var contentPage = new ContentPage { Title = "Shell Content" };
			Shell.SetBackgroundColor(contentPage, backgroundColor);

			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem { Items = { contentPage } };
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnLoadedAsync(contentPage);

				var platformToolbar = GetPlatformToolbar((IPlatformViewHandler)shell.Handler);
				var appBar = platformToolbar.Parent.GetParentOfType<AppBarLayout>();
				Assert.NotNull(appBar);
				Assert.IsType<MaterialShapeDrawable>(appBar.Background);

				appBar.SetLifted(true);
				var liftedColor = new Color(
					backgroundColor.Red + ((1f - backgroundColor.Red) * 0.3f),
					backgroundColor.Green + ((1f - backgroundColor.Green) * 0.3f),
					backgroundColor.Blue + ((1f - backgroundColor.Blue) * 0.3f),
					backgroundColor.Alpha);

				await AssertEventually(() => GetAppBarBackgroundColor(appBar) == liftedColor.ToPlatform().ToArgb(),
					message: "Shell AppBar did not apply the Material 3 lifted background color after Shell.BackgroundColor was customized.");
			});
		}

		[Theory(DisplayName = "Hidden Shell navigation bar preserves the Android window status bar color")]
		[InlineData(true, false)]
		[InlineData(false, false)]
		[InlineData(false, true)]
		public async Task HiddenShellNavigationBarPreservesWindowStatusBarColor(bool transparent, bool appChangesColorWhileVisible)
		{
			// Newer Android versions can enforce transparency regardless of the requested color.
			if (!RuntimeFeature.UseMauiAndroidSystemBarBackgrounds || OperatingSystem.IsAndroidVersionAtLeast(35))
				return;

			SetupBuilder();

			var contentPage = new ContentPage { Title = "Shell Content" };
			Shell.SetNavBarIsVisible(contentPage, false);

			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem { Items = { contentPage } };
			});

			await CreateHandlerAndAddToWindow<IWindowHandler>(shell, async handler =>
			{
				var platformWindow = handler.PlatformView.Window;
				Assert.NotNull(platformWindow);
				await AssertEventually(() => GetPlatformToolbar(handler)?.LayoutParameters?.Height == 0);

#pragma warning disable CA1422 // Exercise the status bar API used by Android 14 and earlier.
				var originalColor = platformWindow.StatusBarColor;
				var appColor = transparent ? global::Android.Graphics.Color.Transparent : Colors.Purple.ToPlatform();
				try
				{
					// The app can enable edge-to-edge after MAUI initializes the window.
					platformWindow.SetStatusBarColor(appColor);
					Shell.SetBackgroundColor(contentPage, Colors.Orange);
					Assert.Equal(appColor.ToArgb(), platformWindow.StatusBarColor);

					Shell.SetNavBarIsVisible(contentPage, true);
					await AssertEventually(() =>
						GetPlatformToolbar(handler)?.LayoutParameters?.Height > 0 &&
						platformWindow.StatusBarColor == Colors.Orange.ToPlatform().ToArgb());

					var expectedColor = appColor;
					if (appChangesColorWhileVisible)
					{
						expectedColor = global::Android.Graphics.Color.Transparent;
						platformWindow.SetStatusBarColor(expectedColor);
					}

					Shell.SetNavBarIsVisible(contentPage, false);
					await AssertEventually(() =>
						GetPlatformToolbar(handler)?.LayoutParameters?.Height == 0 &&
						platformWindow.StatusBarColor == expectedColor.ToArgb(),
						message: "Hiding the Shell toolbar did not preserve the expected app status bar color.");
				}
				finally
				{
					platformWindow.SetStatusBarColor(new global::Android.Graphics.Color(originalColor));
				}
#pragma warning restore CA1422
			});
		}

		[Theory(DisplayName = "Removing and restoring Shell top tabs with hidden navigation bar updates the Android status bar color")]
		[InlineData(true)]
		[InlineData(false)]
		public async Task HiddenShellNavigationBarTopTabsChangesUpdateWindowStatusBarColor(bool transparent)
		{
			// Newer Android versions can enforce transparency regardless of the requested color.
			if (!RuntimeFeature.UseMauiAndroidSystemBarBackgrounds || OperatingSystem.IsAndroidVersionAtLeast(35))
				return;

			SetupBuilder();

			var firstPage = new ContentPage { Title = "First" };
			var secondPage = new ContentPage { Title = "Second" };
			Shell.SetNavBarIsVisible(firstPage, false);
			Shell.SetNavBarIsVisible(secondPage, false);

			var firstContent = new ShellContent { Title = "First", Content = firstPage };
			var secondContent = new ShellContent { Title = "Second", Content = secondPage };
			var section = new ShellSection
			{
				Items =
				{
					firstContent,
					secondContent
				}
			};

			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem { Items = { section } };
			});

			await CreateHandlerAndAddToWindow<IWindowHandler>(shell, async handler =>
			{
				var platformWindow = handler.PlatformView.Window;
				Assert.NotNull(platformWindow);
				await AssertEventually(() => GetPlatformToolbar(handler)?.LayoutParameters?.Height == 0);

				var appBar = GetPlatformToolbar(handler).Parent.GetParentOfType<AppBarLayout>();
				Assert.NotNull(appBar);
				bool TopTabsAreVisible() => appBar.GetChildrenOfType<Google.Android.Material.Tabs.TabLayout>().Any(t => t.IsShown && t.Height > 0);
				await AssertEventually(TopTabsAreVisible,
					message: "Shell top tabs were not shown for a section with two contents.");
				Assert.Same(firstContent, section.CurrentItem);

#pragma warning disable CA1422 // Exercise the status bar API used by Android 14 and earlier.
				var originalColor = platformWindow.StatusBarColor;
				var appColor = transparent ? global::Android.Graphics.Color.Transparent : Colors.Purple.ToPlatform();
				bool selectionChanged = false;
				System.ComponentModel.PropertyChangedEventHandler onSelectionChanged = (_, e) =>
					selectionChanged |= e.PropertyName == nameof(ShellSection.CurrentItem);
				section.PropertyChanged += onSelectionChanged;
				try
				{
					platformWindow.SetStatusBarColor(appColor);
					Shell.SetBackgroundColor(firstPage, Colors.Orange);

					// The visible top tabs are top chrome, so they own the status bar color.
					await AssertEventually(() => platformWindow.StatusBarColor == Colors.Orange.ToPlatform().ToArgb(),
						message: "Visible Shell top tabs did not apply the Shell background to the status bar.");

					// Neither the current page nor the toolbar visibility changes here; only the tab strip hides.
					section.Items.Remove(secondContent);

					await AssertEventually(() => !TopTabsAreVisible(),
						message: "Shell top tabs did not hide after removing the unselected content.");
					await AssertEventually(() => platformWindow.StatusBarColor == appColor.ToArgb(),
						message: "Status bar kept the Shell background after the top tab strip was hidden.");
					Assert.Same(firstContent, section.CurrentItem);
					Assert.Equal(0, GetPlatformToolbar(handler).LayoutParameters?.Height);

					var sectionHandler = section.Handler as Microsoft.Maui.Controls.Handlers.ShellSectionHandler;
					if (sectionHandler is not null)
					{
						// Hiding the strip is synchronous, but the handler removes its fragment asynchronously.
						await AssertEventually(() => sectionHandler.ContentTabLayout is { Parent: null, IsAttachedToWindow: false },
							message: "The Shell handler did not detach the hidden top tabs before restoring the second content.");
					}

					section.Items.Add(secondContent);

					await AssertEventually(TopTabsAreVisible,
						message: "Shell top tabs did not reappear after restoring the second content.");
					await AssertEventually(() => platformWindow.StatusBarColor == Colors.Orange.ToPlatform().ToArgb(),
						message: "Status bar did not reapply the Shell background after the top tab strip reappeared.");
					Assert.False(selectionChanged, "Changing the tab count should not change the selected content.");
					Assert.Same(firstContent, section.CurrentItem);
					Assert.Equal(0, GetPlatformToolbar(handler).LayoutParameters?.Height);
				}
				finally
				{
					section.PropertyChanged -= onSelectionChanged;
					platformWindow.SetStatusBarColor(new global::Android.Graphics.Color(originalColor));
				}
#pragma warning restore CA1422
			});
		}

		[Fact(DisplayName = "Hidden Shell navigation bar clears app bar inset padding")]
		public async Task HiddenShellNavigationBarClearsAppBarInsetPadding()
		{
			SetupBuilder();
			const int statusBarTopInset = 24;
			const int displayCutoutTopInset = 96;

			var contentPage = new ContentPage()
			{
				Title = "Test",
				Content = new Label { Text = "Content" }
			};

			var syntheticInsets = CreateTopCutoutInsets(statusBarTopInset, displayCutoutTopInset);

			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem() { Items = { contentPage } };
			});

			await CreateHandlerAndAddToWindow<IWindowHandler>(shell, async (handler) =>
			{
				await OnLoadedAsync(contentPage);
				await OnNavigatedToAsync(contentPage);

				MaterialToolbar platformToolbar = null;
				await AssertEventually(() =>
				{
					platformToolbar = GetPlatformToolbar(handler);
					return platformToolbar?.LayoutParameters?.Height > 0;
				},
					timeout: 2000,
					message: "Toolbar did not render before Shell.NavBarIsVisible was toggled.");

				Assert.NotNull(platformToolbar);
				var appBar = platformToolbar.Parent.GetParentOfType<AppBarLayout>();
				var rootCoordinator = appBar?.Parent.GetParentOfType<CoordinatorLayout>();
				Assert.NotNull(appBar);
				Assert.NotNull(rootCoordinator);
				var capturingListener = AttachCapturingWindowInsetsListener(rootCoordinator, platformToolbar);

				ViewCompat.DispatchApplyWindowInsets(rootCoordinator, syntheticInsets);

				await AssertEventually(() => capturingListener.InvocationCount > 0,
					timeout: 2000,
					message: "The Shell root did not receive the initial synthetic window insets dispatch.");

				await AssertEventually(() => appBar.PaddingTop == displayCutoutTopInset,
					timeout: 2000,
					message: "AppBar never received the synthetic display cutout top inset before the Shell navigation bar was hidden.");

				AssertTopInsets(capturingListener.LastAppliedInsets, expectedSystemBarsTop: 0, expectedDisplayCutoutTop: 0,
					message: "Visible Shell app bar should consume the synthetic top insets.");

				var visibleInsetsInvocationCount = capturingListener.InvocationCount;

				Shell.SetNavBarIsVisible(contentPage, false);

				await AssertEventually(() => platformToolbar.LayoutParameters?.Height == 0 && platformToolbar.Height == 0,
					timeout: 2000,
					message: "Toolbar did not fully collapse after Shell.NavBarIsVisible was set to false.");

				await AssertEventually(() => capturingListener.InvocationCount > visibleInsetsInvocationCount && appBar.PaddingTop == 0,
					timeout: 2000,
					message: "Shell.NavBarIsVisible did not trigger an inset redispatch that cleared the AppBar top padding.");

				// Re-dispatch the synthetic insets now that the nav bar is hidden so we can assert
				// with known values that the app bar no longer consumes the top insets.
				var hiddenInsetsInvocationCount = capturingListener.InvocationCount;
				ViewCompat.DispatchApplyWindowInsets(rootCoordinator, syntheticInsets);

				await AssertEventually(() => capturingListener.InvocationCount > hiddenInsetsInvocationCount,
					timeout: 2000,
					message: "Expected an additional inset dispatch after re-injecting synthetic insets post-nav-bar-hide.");

				AssertTopInsets(capturingListener.LastAppliedInsets,
					expectedSystemBarsTop: statusBarTopInset,
					expectedDisplayCutoutTop: displayCutoutTopInset,
					message: "Hidden Shell app bar should stop consuming the synthetic top insets.");
			});
		}

		protected virtual async Task CheckFlyoutState(IShellContext shellContext, bool desiredState)
		{
			var drawerLayout = GetDrawerLayout(shellContext);
			var flyout = drawerLayout.GetChildAt(1);

			if (drawerLayout.IsDrawerOpen(flyout) == desiredState)
			{
				Assert.Equal(desiredState, drawerLayout.IsDrawerOpen(flyout));
				return;
			}

			var taskCompletionSource = new TaskCompletionSource<bool>();
			flyout.LayoutChange += OnLayoutChanged;

			try
			{
				await taskCompletionSource.Task.WaitAsync(TimeSpan.FromSeconds(2));
			}
			catch (TimeoutException)
			{

			}

			flyout.LayoutChange -= OnLayoutChanged;
			Assert.Equal(desiredState, drawerLayout.IsDrawerOpen(flyout));

			return;

			void OnLayoutChanged(object sender, global::Android.Views.View.LayoutChangeEventArgs e)
			{
				if (drawerLayout.IsDrawerOpen(flyout) == desiredState)
				{
					taskCompletionSource.SetResult(true);
					flyout.LayoutChange -= OnLayoutChanged;
				}
			}
		}

		[Fact(DisplayName = "FlyoutItems Render When FlyoutBehavior Starts As Locked")]
		public async Task FlyoutItemsRendererWhenFlyoutBehaviorStartsAsLocked()
		{
			SetupBuilder();
			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem() { Items = { new ContentPage() }, Title = "Flyout Item" };
				shell.FlyoutBehavior = FlyoutBehavior.Locked;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler;
				await Task.Delay(100);
				var dl = GetDrawerLayout(shellContext);
				var flyoutContainer = GetFlyoutMenuReyclerView(shellContext);

				Assert.True(flyoutContainer.MeasuredWidth > 0);
				Assert.True(flyoutContainer.MeasuredHeight > 0);
			});
		}


		[Fact(DisplayName = "Shell with Flyout Disabled Doesn't Render Flyout")]
		public async Task ShellWithFlyoutDisabledDoesntRenderFlyout()
		{
			SetupBuilder();
			var shell = await CreateShellAsync((shell) =>
			{
				shell.Items.Add(new ContentPage());
			});

			shell.FlyoutBehavior = FlyoutBehavior.Disabled;

			await CreateHandlerAndAddToWindow(shell, () =>
			{
				var shellContext = (IShellContext)shell.Handler;
				var dl = GetDrawerLayout(shellContext);
				Assert.Equal(1, dl.ChildCount);
				shell.FlyoutBehavior = FlyoutBehavior.Flyout;
				Assert.Equal(2, dl.ChildCount);
				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "FooterTemplate Measures to Set Flyout Width When Flyout Locked")]
		public async Task FooterTemplateMeasuresToSetFlyoutWidth()
		{
			SetupBuilder();
			VerticalStackLayout footer = new VerticalStackLayout()
			{
				new Label(){ Text = "Hello there"}
			};

			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem() { Items = { new ContentPage() }, Title = "Flyout Item" };
				shell.FlyoutBehavior = FlyoutBehavior.Locked;
				shell.FlyoutWidth = 20;
				shell.FlyoutFooter = footer;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler;
				await OnFrameSetToNotEmpty(footer);
				Assert.True(Math.Abs(20 - footer.Frame.Width) < 1);
				Assert.True(footer.Frame.Height > 0);
			});
		}

		[Fact(DisplayName = "Flyout Footer and Default Flyout Items Render")]
		public async Task FlyoutFooterRenderersWithDefaultFlyoutItems()
		{
			SetupBuilder();
			VerticalStackLayout footer = new VerticalStackLayout()
			{
				new Label() { Text = "Hello there"}
			};

			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem() { Items = { new ContentPage() }, Title = "Flyout Item" };
				shell.FlyoutFooter = footer;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler;
				await Task.Delay(100);
				var dl = GetDrawerLayout(shellContext);
				await OpenFlyout(shellContext);

				var flyoutContainer = GetFlyoutMenuReyclerView(shellContext);

				Assert.True(flyoutContainer.MeasuredWidth > 0);
				Assert.True(flyoutContainer.MeasuredHeight > 0);
			});
		}

		[Fact]
		public async Task FlyoutItemsRenderWhenFlyoutHeaderIsSet()
		{
			SetupBuilder();
			VerticalStackLayout header = new VerticalStackLayout()
			{
				new Label() { Text = "Hello there"}
			};

			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem() { Items = { new ContentPage() }, Title = "Flyout Item" };
				shell.FlyoutHeader = header;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler;
				await Task.Delay(100);
				var dl = GetDrawerLayout(shellContext);
				await OpenFlyout(shellContext);

				var flyoutContainer = GetFlyoutMenuReyclerView(shellContext);

				Assert.True(flyoutContainer.MeasuredWidth > 0);
				Assert.True(flyoutContainer.MeasuredHeight > 0);
			});
		}

		[Fact]
		public async Task FlyoutHeaderRendersCorrectSizeWithFlyoutContentSet()
		{
			SetupBuilder();
			VerticalStackLayout header = new VerticalStackLayout()
			{
				new Label() { Text = "Flyout Header"}
			};

			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem() { Items = { new ContentPage() }, Title = "Flyout Item" };
				shell.FlyoutHeader = header;

				shell.FlyoutContent = new VerticalStackLayout()
				{
					new Label(){ Text = "Flyout Content"}
				};

				shell.FlyoutFooter = new VerticalStackLayout()
				{
					new Label(){ Text = "Flyout Footer"}
				};
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler;
				await Task.Delay(100);
				var headerPlatformView = header.ToPlatform();
				var appBar = headerPlatformView.GetParentOfType<AppBarLayout>();
				Assert.Equal(appBar.MeasuredHeight - appBar.PaddingTop, headerPlatformView.MeasuredHeight);
			});
		}

		[Fact]
		public async Task SwappingOutAndroidContextDoesntCrash()
		{
			SetupBuilder();

			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new FlyoutItem() { Route = "FlyoutItem1", Items = { new ContentPage() }, Title = "Flyout Item" });
				shell.Items.Add(new FlyoutItem() { Route = "FlyoutItem2", Items = { new ContentPage() }, Title = "Flyout Item" });
			});

			var window = new Controls.Window(shell);
			var mauiContextStub1 = ContextStub.CreateNew(MauiContext);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async (handler) =>
			{
				await OnLoadedAsync(shell.CurrentPage);
				await OnNavigatedToAsync(shell.CurrentPage);
				await Task.Delay(100);
				await shell.GoToAsync("//FlyoutItem2");
			}, mauiContextStub1);

			var mauiContextStub2 = ContextStub.CreateNew(MauiContext);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async (handler) =>
			{
				await OnLoadedAsync(shell.CurrentPage);
				await OnNavigatedToAsync(shell.CurrentPage);
				await Task.Delay(100);
				await shell.GoToAsync("//FlyoutItem1");
				await shell.GoToAsync("//FlyoutItem2");
			}, mauiContextStub2);
		}

		[Fact]
		public async Task ChangingBottomTabAttributesDoesntRecreateBottomTabs()
		{
			SetupBuilder();

			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new Tab() { Items = { new ContentPage() }, Title = "Tab 1", Icon = "red.png" });
				shell.Items.Add(new Tab() { Items = { new ContentPage() }, Title = "Tab 2", Icon = "red.png" });
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler;
				var menu = GetDrawerLayout(shellContext).GetFirstChildOfType<BottomNavigationView>().Menu;
				var menuItem1 = menu.GetItem(0);
				var menuItem2 = menu.GetItem(1);
				var icon1 = menuItem1.Icon;
				var icon2 = menuItem2.Icon;
				var title1 = menuItem1.TitleFormatted;
				var title2 = menuItem2.TitleFormatted;

				shell.CurrentItem.Items[0].Title = "new Title 1";
				shell.CurrentItem.Items[0].Icon = "blue.png";

				shell.CurrentItem.Items[1].Title = "new Title 2";
				shell.CurrentItem.Items[1].Icon = "blue.png";

				// let the icon and title propagate
				await AssertEventually(() => menuItem1.Icon != icon1);

				menu = GetDrawerLayout(shellContext).GetFirstChildOfType<BottomNavigationView>().Menu;
				Assert.Equal(menuItem1, menu.GetItem(0));
				Assert.Equal(menuItem2, menu.GetItem(1));

				menuItem1.Icon.AssertColorAtCenter(global::Android.Graphics.Color.Blue);
				menuItem2.Icon.AssertColorAtCenter(global::Android.Graphics.Color.Blue);

				Assert.NotEqual(icon1, menuItem1.Icon);
				Assert.NotEqual(icon2, menuItem2.Icon);
				Assert.NotEqual(title1, menuItem1.TitleFormatted);
				Assert.NotEqual(title2, menuItem2.TitleFormatted);
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task PageTabBarIsVisibleWinsOverTabBar(bool tabBarValue)
		{
			SetupBuilder();

			var page = new ContentPage();
			Shell.SetTabBarIsVisible(page, !tabBarValue);

			var tabBar = new TabBar();
			Shell.SetTabBarIsVisible(tabBar, tabBarValue);
			tabBar.Items.Add(new ShellContent { Title = "Tab 1", Icon = "red.png", Content = page });
			tabBar.Items.Add(new ShellContent { Title = "Tab 2", Icon = "red.png", Content = new ContentPage() });

			var shell = await CreateShellAsync(shell => shell.Items.Add(tabBar));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler;
				var drawer = GetDrawerLayout(shellContext);
				var tabBarShown = !tabBarValue;

				await AssertEventually(() =>
				{
					var bottomView = drawer.GetFirstChildOfType<BottomNavigationView>();
					var visible = bottomView is not null && bottomView.Visibility == ViewStates.Visible;
					return visible == tabBarShown;
				});
			});
		}

		[Fact]
		public async Task RemovingBottomTabDoesntRecreateMenu()
		{
			SetupBuilder();

			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new Tab() { Items = { new ContentPage() }, Title = "Tab 1", Icon = "red.png" });
				shell.Items.Add(new Tab() { Items = { new ContentPage() }, Title = "Tab 2", Icon = "red.png" });
				shell.Items.Add(new Tab() { Items = { new ContentPage() }, Title = "Tab 3", Icon = "red.png" });
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler;
				var bottomView = GetDrawerLayout(shellContext).GetFirstChildOfType<BottomNavigationView>();
				var menu = bottomView.Menu;
				var menuItem1 = menu.GetItem(0);
				var menuItem2 = menu.GetItem(1);

				shell.CurrentItem.Items.RemoveAt(2);

				// let the change propagate
				await AssertEventually(() => bottomView.Menu.Size() == 2);

				menu = bottomView.Menu;
				Assert.Equal(menuItem1, menu.GetItem(0));
				Assert.Equal(menuItem2, menu.GetItem(1));
			});
		}

		[Fact]
		public async Task AddingBottomTabDoesntRecreateMenu()
		{
			SetupBuilder();

			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new Tab() { Items = { new ContentPage() }, Title = "Tab 1", Icon = "red.png" });
				shell.Items.Add(new Tab() { Items = { new ContentPage() }, Title = "Tab 3", Icon = "red.png" });
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler;
				var bottomView = GetDrawerLayout(shellContext).GetFirstChildOfType<BottomNavigationView>();
				var menu = bottomView.Menu;
				var menuItem1 = menu.GetItem(0);
				var menuItem2 = menu.GetItem(1);
				var menuItem2Icon = menuItem2.Icon;

				shell.CurrentItem.Items.Insert(1, new Tab() { Items = { new ContentPage() }, Title = "Tab 2", Icon = "green.png" });

				// let the change propagate
				await AssertEventually(() => bottomView.Menu.GetItem(1).Icon != menuItem2Icon);

				menu = bottomView.Menu;
				Assert.Equal(menuItem1, menu.GetItem(0));
				Assert.Equal(menuItem2, menu.GetItem(1));

				menu.GetItem(1).Icon.AssertColorAtCenter(global::Android.Graphics.Color.Green);
				menu.GetItem(2).Icon.AssertColorAtCenter(global::Android.Graphics.Color.Red);
			});
		}

		[Fact]
		public async Task ReusedBottomTabReappliesEnabledState()
		{
			SetupBuilder();

			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new Tab() { Items = { new ContentPage() }, Title = "Tab 1", Icon = "red.png" });
				shell.Items.Add(new Tab() { Items = { new ContentPage() }, Title = "Tab 2", Icon = "red.png", IsEnabled = false });
				shell.Items.Add(new Tab() { Items = { new ContentPage() }, Title = "Tab 3", Icon = "red.png" });
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler;
				var bottomView = GetDrawerLayout(shellContext).GetFirstChildOfType<BottomNavigationView>();
				var menu = bottomView.Menu;
				var menuItem2 = menu.GetItem(1);

				Assert.False(menuItem2.IsEnabled);

				// Remove an unrelated tab so SetupMenu re-runs and this position-stable
				// item goes through the reused-item branch — it must reapply the
				// disabled state on reuse, not silently reset it to enabled.
				shell.CurrentItem.Items.RemoveAt(2);

				// let the change propagate
				await AssertEventually(() => bottomView.Menu.Size() == 2);

				menu = bottomView.Menu;
				Assert.Equal(menuItem2, menu.GetItem(1));
				Assert.False(menuItem2.IsEnabled);
			});
		}

		[Fact]
		public async Task MoreOverflowItemIsReusedNotRecreated()
		{
			SetupBuilder();

			var shell = await CreateShellAsync(shell =>
			{
				for (int i = 1; i <= 7; i++)
				{
					shell.Items.Add(new Tab() { Items = { new ContentPage() }, Title = $"Tab {i}", Icon = "red.png" });
				}
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler;
				var bottomView = GetDrawerLayout(shellContext).GetFirstChildOfType<BottomNavigationView>();
				var menu = bottomView.Menu;

				// 4 regular tabs + "More" overflow item covering the remaining 3
				Assert.Equal(5, menu.Size());
				var moreItem = menu.GetItem(4);
				Assert.Equal(BottomNavigationViewUtils.MoreTabId, moreItem.ItemId);

				// Remove one of the overflowed tabs while overflow is still active
				// (6 tabs remain, still over the 5-item max) — the "More" IMenuItem
				// must be reused, not recreated, since it's not structurally changing.
				shell.CurrentItem.Items.RemoveAt(6);

				// let the change propagate
				await AssertEventually(() => shell.CurrentItem.Items.Count == 6);

				menu = bottomView.Menu;
				Assert.Equal(5, menu.Size());
				Assert.Equal(moreItem, menu.GetItem(4));
				Assert.Equal(BottomNavigationViewUtils.MoreTabId, menu.GetItem(4).ItemId);
			});
		}

		[Fact]
		public async Task RebuildingBottomTabMenuDoesNotReselectCurrentTab()
		{
			SetupBuilder();
			var secondPage = new ContentPage();
			var tabs = new TabBar
			{
				Route = "bottomTabs",
				Items =
				{
					new Tab { Route = "first", Title = "First", Items = { new ShellContent { Route = "firstRoot", Content = new ContentPage() } } },
					new Tab { Route = "second", Title = "Second", Items = { new ShellContent { Route = "secondRoot", Content = secondPage } } }
				}
			};
			var shell = await CreateShellAsync(s => s.Items.Add(tabs));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await shell.GoToAsync("//bottomTabs/second/secondRoot", animate: false);
				await OnLoadedAsync(secondPage);
				var bottomView = GetDrawerLayout((IShellContext)shell.Handler).GetFirstChildOfType<BottomNavigationView>();
				var proposals = new List<ShellNavigatingEventArgs>();
				shell.Navigating += (_, args) => proposals.Add(args);

				tabs.Items.Add(new Tab
				{
					Title = "Third",
					Items = { new ShellContent { Content = new ContentPage() } }
				});
				await AssertEventually(() => bottomView.Menu.Size() == 3);

				Assert.Equal(1, bottomView.SelectedItemId);
				Assert.Same(secondPage, shell.CurrentPage);
				Assert.Empty(proposals);
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task MoreRowsReselectOnlyTheActiveShellSection(bool reselectionEnabled)
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(29))
				return;

			const string switchName = "Microsoft.Maui.RuntimeFeature.IsShellTabReselectionEnabled";
			var original = !AppContext.TryGetSwitch(switchName, out var enabled) || enabled;
			try
			{
				AppContext.SetSwitch(switchName, reselectionEnabled);
				SetupBuilder();
				var roots = Enumerable.Range(0, 6).Select(_ => new ContentPage()).ToArray();
				var tabBar = new MoreRowsTestTabBar { Route = "tabs" };
				for (var i = 0; i < roots.Length; i++)
				{
					tabBar.Items.Add(new Tab
					{
						Title = $"Overflow test tab {i}",
						Route = $"tab{i}",
						Items = { new ShellContent { Route = $"root{i}", Content = roots[i] } }
					});
				}
				var shell = await CreateShellAsync(s => s.Items.Add(tabBar));
				await CreateHandlerAndAddToWindow(shell, async () =>
				{
					await OnLoadedAsync(roots[0]);
					var bottomView = GetDrawerLayout((IShellContext)shell.Handler).GetFirstChildOfType<BottomNavigationView>();
					Assert.NotNull(bottomView);
					var probe = shell.Handler is ShellRenderer ? null : Assert.IsType<MoreRowsProbeItemHandler>(tabBar.Handler);

					async Task ClickOverflowRowAsync(int index)
					{
						var more = bottomView.FindViewById(BottomNavigationViewUtils.MoreTabId);
						Assert.NotNull(more);
						var previousWindows = WindowInspector.GlobalWindowViews.ToArray();
						Assert.True(more.PerformClick());
						AView row = null;
						await AssertEventually(() =>
						{
							row = WindowInspector.GlobalWindowViews.OfType<ViewGroup>()
								.Where(window => !previousWindows.Contains(window))
								.SelectMany(window => window.GetChildrenOfType<ATextView>())
								.Where(label => label.IsShown && label.Text == tabBar.Items[index].Title)
								.Select(label => label.Parent as AView)
								.FirstOrDefault(parent => parent is { Clickable: true });
							return row is not null;
						}, message: $"The More row for tab {index} did not appear.");
						Assert.True(row.PerformClick());
					}

					await ClickOverflowRowAsync(4);
					await AssertEventually(() => ReferenceEquals(roots[4], shell.CurrentPage));
					var first = new ContentPage();
					var second = new ContentPage();
					await shell.Navigation.PushAsync(first, animated: false);
					await shell.Navigation.PushAsync(second, animated: false);
					var deepTarget = shell.CurrentState.Location.OriginalString;
					Assert.Equal(new Page[] { null, first, second }, tabBar.Items[4].Stack);

					await ClickOverflowRowAsync(5);
					await AssertEventually(() => ReferenceEquals(roots[5], shell.CurrentPage));

					var proposals = new List<ShellNavigatingEventArgs>();
					var navigated = new List<ShellNavigationSource>();
					bool cancel = false;
					shell.Navigating += (_, args) =>
					{
						proposals.Add(args);
						if (cancel)
							args.Cancel();
					};
					shell.Navigated += (_, args) => navigated.Add(args.Source);

					await ClickOverflowRowAsync(4);
					await AssertEventually(() => ReferenceEquals(second, shell.CurrentPage) && navigated.Count > 0);
					var sectionChange = Assert.Single(proposals);
					Assert.Equal(ShellNavigationSource.ShellSectionChanged, sectionChange.Source);
					Assert.Equal(deepTarget, sectionChange.Target.Location.OriginalString);
					Assert.Equal(new Page[] { null, first, second }, shell.Navigation.NavigationStack);
					Assert.Equal(ShellNavigationSource.ShellSectionChanged, Assert.Single(navigated));
					if (probe is not null)
						Assert.Equal(0, probe.ReselectionCount);
					proposals.Clear();
					navigated.Clear();

					cancel = reselectionEnabled;
					await ClickOverflowRowAsync(4);
					if (probe is not null)
						Assert.Equal(reselectionEnabled ? 1 : 0, probe.ReselectionCount);
					if (reselectionEnabled)
					{
						var proposal = Assert.Single(proposals);
						Assert.Equal(ShellNavigationSource.ShellSectionChanged, proposal.Source);
						Assert.Equal(deepTarget, proposal.Current.Location.OriginalString);
						Assert.Equal("//tabs/tab4/root4", proposal.Target.Location.OriginalString);
					}
					else if (shell.Handler is ShellRenderer)
					{
						var proposal = Assert.Single(proposals);
						Assert.Equal(ShellNavigationSource.ShellSectionChanged, proposal.Source);
						Assert.Equal(deepTarget, proposal.Target.Location.OriginalString);
					}
					else
					{
						Assert.Empty(proposals);
					}
					Assert.Same(second, shell.CurrentPage);
					Assert.Equal(new Page[] { null, first, second }, shell.Navigation.NavigationStack);
					Assert.Empty(navigated);

					if (reselectionEnabled)
					{
						cancel = false;
						proposals.Clear();
						await ClickOverflowRowAsync(4);
						await AssertEventually(() => ReferenceEquals(roots[4], shell.CurrentPage) && navigated.Count > 0);
						var proposal = Assert.Single(proposals);
						Assert.Equal(ShellNavigationSource.ShellSectionChanged, proposal.Source);
						Assert.Equal(deepTarget, proposal.Current.Location.OriginalString);
						Assert.Equal("//tabs/tab4/root4", proposal.Target.Location.OriginalString);
						Assert.Single(shell.Navigation.NavigationStack);
						Assert.Equal(ShellNavigationSource.PopToRoot, Assert.Single(navigated));
						if (probe is not null)
							Assert.Equal(2, probe.ReselectionCount);
					}
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, original);
			}
		}

		protected sealed class MoreRowsTestTabBar : TabBar;

		protected sealed class MoreRowsProbeItemHandler : Controls.Handlers.ShellItemHandler
		{
			public int ReselectionCount { get; private set; }

			protected override void OnTabReselected(ShellSection shellSection)
			{
				ReselectionCount++;
				base.OnTabReselected(shellSection);
			}
		}

		//src/Compatibility/Core/tests/Android/ShellTests.cs
		[Fact(DisplayName = "Flyout Header Changes When Updated")]
		public async Task FlyoutHeaderReactsToChanges()
		{
			SetupBuilder();

			var initialHeader = new Label() { Text = "Hello" };
			var newHeader = new Label() { Text = "Hello Part 2" };

			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem() { Items = { new ContentPage() }, Title = "Flyout Item" };
				shell.FlyoutHeader = initialHeader;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler;
				var initialHeaderPlatformView = initialHeader.ToPlatform();
				Assert.NotNull(initialHeaderPlatformView);
				Assert.NotNull(initialHeader.Handler);

				shell.FlyoutHeader = newHeader;

				var newHeaderPlatformView = newHeader.ToPlatform();
				Assert.NotNull(newHeaderPlatformView);
				Assert.NotNull(newHeader.Handler);

				Assert.Null(initialHeader.Handler);

				await OpenFlyout(shellContext);

				var appBar = newHeaderPlatformView.GetParentOfType<AppBarLayout>();
				Assert.NotNull(appBar);
			});
		}

		//src/Compatibility/Core/tests/Android/ShellTests.cs
		[Fact(DisplayName = "Ensure Default Colors are White for BottomNavigationView")]
		public async Task ShellTabColorsDefaultToWhite()
		{
			SetupBuilder();

			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new Tab() { Items = { new ContentPage() }, Title = "Tab 1" });
				SetupShellTabColorsTest(shell);
			});

			await CreateHandlerAndAddToWindow(shell, () =>
			{
				var shellContext = (IShellContext)shell.Handler;
				var bottomNavigationView = GetDrawerLayout(shellContext).GetFirstChildOfType<BottomNavigationView>();
				Assert.NotNull(bottomNavigationView);

				var background = bottomNavigationView.Background;
				Assert.NotNull(background);

				if (background is ColorChangeRevealDrawable changeRevealDrawable)
				{
					Assert.Equal(global::Android.Graphics.Color.White, changeRevealDrawable.EndColor);
				}
			});
		}

		protected virtual void SetupShellTabColorsTest(Shell shell)
		{
		}

		[Fact(DisplayName = "ShellContentFragment.Destroy handles null _shellContext gracefully")]
		public async Task ShellContentFragmentDestroyHandlesNullShellContext()
		{
			SetupBuilder();

			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new TabBar()
				{
					Items =
					{
						new ShellContent()
						{
							Route = "Item1",
							Content = new ContentPage { Title = "Page 1" }
						},
						new ShellContent()
						{
							Route = "Item2",
							Content = new ContentPage { Title = "Page 2" }
						},
					}
				});
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var shellContext = (IShellContext)shell.Handler;
				await OnLoadedAsync(shell.CurrentPage);
				await OnNavigatedToAsync(shell.CurrentPage);

				// Navigate to trigger fragment creation
				await shell.GoToAsync("//Item2");
				await OnNavigatedToAsync(shell.CurrentPage);

				// Test normal destruction - should work without issues
				await shell.GoToAsync("//Item1");
				await OnNavigatedToAsync(shell.CurrentPage);

				// Test null context scenario
				var exception = Record.Exception(() =>
				{
					// Create fragment with null context - this should not throw
					Page page = new ContentPage();
					var fragment = new ShellContentFragment((IShellContext)null, page);

					// Dispose the fragment which calls Destroy internally
					// This validates the null-conditional operators in Destroy method
					fragment.Dispose();
				});

				// Verify no exception was thrown - validates (_shellContext?.Shell as IShellController)?.RemoveAppearanceObserver(this);
				Assert.Null(exception);
			});
		}

		protected virtual AView GetFlyoutPlatformView(IShellContext shellContext)
		{
			var drawerLayout = GetDrawerLayout(shellContext);
			return drawerLayout.GetChildrenOfType<ShellFlyoutLayout>().First();
		}

		internal virtual Graphics.Rect GetFlyoutFrame(IShellContext shellContext)
		{
			var platformView = GetFlyoutPlatformView(shellContext);
			var context = platformView.Context;

			return new Graphics.Rect(0, 0,
				context.FromPixels(platformView.MeasuredWidth - (platformView.PaddingLeft + platformView.PaddingRight)),
				context.FromPixels(platformView.MeasuredHeight - (platformView.PaddingTop + platformView.PaddingBottom)));
		}

		internal virtual Graphics.Rect GetFrameRelativeToFlyout(IShellContext shellContext, IView view)
		{
			var platformView = (view.Handler as IPlatformViewHandler).PlatformView;
			return platformView.GetFrameRelativeTo(GetFlyoutPlatformView(shellContext));
		}

		protected virtual async Task OpenFlyout(IShellContext shellContext, TimeSpan? timeOut = null)
		{
			var flyoutView = GetFlyoutPlatformView(shellContext);
			var drawerLayout = GetDrawerLayout(shellContext);

			// Opening the drawer before its first draw pass confuses DrawerLayout. The renderer raises no
			// event for that pass, so wait for the flag it sets once the flyout content has been drawn.
			if (drawerLayout is ShellFlyoutRenderer sfr)
			{
				await AssertEventually(() => sfr.FlyoutFirstDrawPassFinished, timeout: 2000, interval: 16,
					message: "The Shell flyout did not finish its first draw pass.");
			}

			var hamburger =
				GetPlatformToolbar((IPlatformViewHandler)shellContext).GetChildrenOfType<AppCompatImageButton>().FirstOrDefault() ??
				throw new InvalidOperationException("Unable to find Drawer Button");

			timeOut = timeOut ?? TimeSpan.FromSeconds(2);

			TaskCompletionSource<object> taskCompletionSource = new TaskCompletionSource<object>();
			drawerLayout.DrawerOpened += OnDrawerOpened;
			hamburger.PerformClick();

			await taskCompletionSource.Task.WaitAsync(timeOut.Value);

			void OnDrawerOpened(object sender, DrawerLayout.DrawerOpenedEventArgs e)
			{
				drawerLayout.DrawerOpened -= OnDrawerOpened;
				taskCompletionSource.SetResult(true);
			}
		}

		protected virtual async Task<double> ScrollFlyoutToBottom(IShellContext shellContext)
		{
			DrawerLayout dl = shellContext.CurrentDrawerLayout;
			var viewGroup = dl.GetChildAt(1) as ViewGroup;
			var scrollView = viewGroup?.GetChildAt(0);

			if (scrollView is RecyclerView rv)
			{
				return await ScrollRecyclerViewToBottom(rv);
			}
			else if (scrollView is MauiScrollView mauisv)
			{
				return await ScrollMauiScrollViewToBottom(mauisv);
			}
			else
			{
				throw new Exception("RecyclerView or MauiScrollView not found");
			}
		}

		async Task<double> ScrollRecyclerViewToBottom(RecyclerView flyoutItems)
		{
			TaskCompletionSource<object> result = new TaskCompletionSource<object>();
			flyoutItems.ScrollChange += OnFlyoutItemsScrollChange;
			flyoutItems.ScrollToPosition(flyoutItems.GetAdapter().ItemCount - 1);
			await result.Task.WaitAsync(TimeSpan.FromSeconds(2));
			await Task.Delay(10);

			void OnFlyoutItemsScrollChange(object sender, AView.ScrollChangeEventArgs e)
			{
				flyoutItems.ScrollChange -= OnFlyoutItemsScrollChange;
				result.TrySetResult(true);
			}

			// The appbar layout won't offset if you programmatically scroll the RecyclerView
			// I haven't found a way to match the exact behavior when you touch and scroll
			// I think we'd have to actually send touch events through adb

			var coordinatorLayout = flyoutItems.Parent.GetParentOfType<CoordinatorLayout>();
			var appbarLayout = coordinatorLayout.GetFirstChildOfType<AppBarLayout>();
			var clLayoutParams = appbarLayout.LayoutParameters as CoordinatorLayout.LayoutParams;
			var behavior = clLayoutParams.Behavior as AppBarLayout.Behavior;
			var headerContainer = appbarLayout.GetFirstChildOfType<HeaderContainer>();

			var verticalOffset = flyoutItems.ComputeVerticalScrollOffset();
			behavior.OnNestedPreScroll(coordinatorLayout, appbarLayout, flyoutItems, 0, verticalOffset, new int[2], ViewCompat.TypeTouch);
			await Task.Delay(10);

			return verticalOffset;
		}

		async Task<double> ScrollMauiScrollViewToBottom(MauiScrollView flyoutItems)
		{
			TaskCompletionSource<object> result = new TaskCompletionSource<object>();
			flyoutItems.ScrollChange += OnFlyoutItemsScrollChange;
			flyoutItems.ScrollTo(0, flyoutItems.Height);
			await result.Task.WaitAsync(TimeSpan.FromSeconds(2));
			await Task.Delay(10);

			void OnFlyoutItemsScrollChange(object sender, NestedScrollView.ScrollChangeEventArgs e)
			{
				flyoutItems.ScrollChange -= OnFlyoutItemsScrollChange;
				result.TrySetResult(true);
			}

			// The appbar layout won't offset if you programmatically scroll the RecyclerView
			// I haven't found a way to match the exact behavior when you touch and scroll
			// I think we'd have to actually send touch events through adb

			var coordinatorLayout = flyoutItems.Parent.GetParentOfType<CoordinatorLayout>();
			var appbarLayout = coordinatorLayout.GetFirstChildOfType<AppBarLayout>();
			var clLayoutParams = appbarLayout.LayoutParameters as CoordinatorLayout.LayoutParams;
			var behavior = clLayoutParams.Behavior as AppBarLayout.Behavior;
			var headerContainer = appbarLayout.GetFirstChildOfType<HeaderContainer>();

#pragma warning disable XAOBS001 // Obsolete
			var verticalOffset = flyoutItems.ComputeVerticalScrollOffset();
#pragma warning restore XAOBS001 // Obsolete
			behavior.OnNestedPreScroll(coordinatorLayout, appbarLayout, flyoutItems, 0, verticalOffset, new int[2], ViewCompat.TypeTouch);
			await Task.Delay(10);

			return verticalOffset;
		}

		protected virtual DrawerLayout GetDrawerLayout(IShellContext shellContext)
		{
			return shellContext.CurrentDrawerLayout;
		}

		static int GetAppBarBackgroundColor(AppBarLayout appBar)
		{
			var background = Assert.IsType<MaterialShapeDrawable>(appBar.Background);
			Assert.NotNull(background.FillColor);

			return background.FillColor.GetColorForState(
				appBar.GetDrawableState(),
				new global::Android.Graphics.Color(background.FillColor.DefaultColor));
		}

		protected virtual RecyclerView GetFlyoutMenuReyclerView(IShellContext shellContext)
		{
			DrawerLayout dl = shellContext.CurrentDrawerLayout;

			var flyout = dl.GetChildAt(0);
			RecyclerView flyoutContainer = null;

			var ViewGroup = dl.GetChildAt(1) as ViewGroup;
			var rc = ViewGroup.GetChildAt(0) as RecyclerView;

			if (dl.GetChildAt(1) is ViewGroup vg1 &&
				vg1.GetChildAt(0) is RecyclerView rvc)
			{
				flyoutContainer = rvc;
			}

			return flyoutContainer ?? throw new Exception("RecyclerView not found");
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
				.PlatformView.GetParentOfType<ViewPager2>();

			pagerParent.CurrentItem = shellSection.Items.IndexOf(shellContent);
			await OnNavigatedToAsync(page);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ThrowingNavigationIconStreamFallsBackToDefault(bool useBackButton)
		{
			SetupBuilder();

			var rootPage = new ContentPage();
			var customIcon = new FontImageSource { Glyph = "\u2039" };
			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem { Items = { rootPage } };
				shell.FlyoutBehavior = useBackButton ? FlyoutBehavior.Disabled : FlyoutBehavior.Flyout;
				if (!useBackButton)
					shell.FlyoutIcon = customIcon;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnLoadedAsync(rootPage);

				var backButton = new BackButtonBehavior { IconOverride = customIcon };
				if (useBackButton)
				{
					var detailPage = new ContentPage();
					Shell.SetBackButtonBehavior(detailPage, backButton);
					await shell.Navigation.PushAsync(detailPage);
				}

				// Start from a custom icon so the fallback check cannot pass on the initial default.
				await AssertEventually(() => GetShellToolbar(shell.Handler)?.NavigationIcon is DrawerArrowDrawable icon &&
					icon.GetType() != typeof(DrawerArrowDrawable));

				var streamRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var failingIcon = ImageSource.FromStream(_ =>
				{
					streamRequested.TrySetResult();
					return Task.FromException<Stream>(new IOException("Simulated navigation icon load failure."));
				});

				if (useBackButton)
					backButton.IconOverride = failingIcon;
				else
					shell.FlyoutIcon = failingIcon;

				await AssertEventually(() => streamRequested.Task.IsCompleted,
					message: "Shell did not request the failing icon stream.");
				await AssertEventually(() => GetShellToolbar(shell.Handler)?.NavigationIcon is DrawerArrowDrawable icon &&
					icon.GetType() == typeof(DrawerArrowDrawable) && icon.Progress == (useBackButton ? 1f : 0f),
					message: "Shell did not restore the default navigation icon after the stream failed.");
			});
		}

		[Fact]
		public async Task SupersededNavigationIconCancellationDoesNotReplaceNewIcon()
		{
			SetupBuilder();

			var page = new ContentPage();
			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem { Items = { page } };
				shell.FlyoutBehavior = FlyoutBehavior.Flyout;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnLoadedAsync(page);

				var firstRequestStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var firstRequestCanceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var replacementRequestServed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var iconBytes = CreateTestIconBytes();
				var requestCount = 0;
				var iconSource = ImageSource.FromStream(async cancellationToken =>
				{
					var request = Interlocked.Increment(ref requestCount);
					if (request == 1)
					{
						firstRequestStarted.TrySetResult();
						try
						{
							await Task.Delay(Timeout.Infinite, cancellationToken);
						}
						catch (OperationCanceledException)
						{
							firstRequestCanceled.TrySetResult();
							throw;
						}
					}

					replacementRequestServed.TrySetResult();
					return new MemoryStream(iconBytes);
				});

				shell.FlyoutIcon = iconSource;
				await AssertEventually(() => firstRequestStarted.Task.IsCompleted,
					message: "Shell did not start the first icon load.");

				Shell.SetForegroundColor(shell, Colors.Red);

				await AssertEventually(() => firstRequestCanceled.Task.IsCompleted,
					message: "The foreground-color update did not cancel the superseded icon load.");
				await AssertEventually(() => replacementRequestServed.Task.IsCompleted,
					message: "Shell did not serve the replacement icon request.");
				await AssertEventually(() => GetShellToolbar(shell.Handler)?.NavigationIcon is DrawerArrowDrawable icon &&
					icon.GetType() != typeof(DrawerArrowDrawable),
					message: "The replacement icon was not installed after the superseded load was canceled.");
			});
		}

		[Fact]
		public async Task CurrentNavigationIconCancellationFallsBackToDefault()
		{
			SetupBuilder();

			var page = new ContentPage();
			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new FlyoutItem { Items = { page } };
				shell.FlyoutBehavior = FlyoutBehavior.Flyout;
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnLoadedAsync(page);

				var streamRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				shell.FlyoutIcon = ImageSource.FromStream(_ =>
				{
					streamRequested.TrySetResult();
					return Task.FromException<Stream>(new OperationCanceledException("Simulated current icon-load cancellation."));
				});

				await AssertEventually(() => streamRequested.Task.IsCompleted,
					message: "Shell did not request the canceled icon stream.");
				await AssertEventually(() => GetShellToolbar(shell.Handler)?.NavigationIcon is DrawerArrowDrawable icon &&
					icon.GetType() == typeof(DrawerArrowDrawable) && icon.Progress == 0f,
					message: "Shell did not restore the default hamburger icon after the current load was canceled.");
			});
		}

		static byte[] CreateTestIconBytes()
		{
			using var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(1, 1, global::Android.Graphics.Bitmap.Config.Argb8888);
			bitmap.EraseColor(global::Android.Graphics.Color.Red);
			using var stream = new MemoryStream();
			bitmap.Compress(global::Android.Graphics.Bitmap.CompressFormat.Png, 100, stream);
			return stream.ToArray();
		}
	}

	[CollectionDefinition(nameof(Material3ShellFlyoutTests), DisableParallelization = true)]
	public sealed class Material3ShellFlyoutTestCollection
	{
	}

	[Category(TestCategory.Shell)]
	[Collection(nameof(Material3ShellFlyoutTests))]
	[Trait(RendererHandlerVariant.TraitName, RendererHandlerVariant.AndroidShellRenderer)]
	public class Material3ShellFlyoutTests : ControlsHandlerTestBase
	{
		const string Material3Switch = "Microsoft.Maui.RuntimeFeature." + nameof(RuntimeFeature.IsMaterial3Enabled);

		[Fact]
		public Task ThemeChangeWithDisposedDefaultFlyoutBackgroundDoesNotThrow() =>
			InvokeOnMainThreadAsync(async () =>
			{
				EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(SetupShellHandlers));

				var previousApplication = Application.Current;
				var wasMaterial3Enabled = RuntimeFeature.IsMaterial3Enabled;
				var app = new ApplicationStub();

				try
				{
					Application.Current = app;
					AppContext.SetSwitch(Material3Switch, true);

					var shell = new Shell { FlyoutBehavior = FlyoutBehavior.Flyout, Items = { new ContentPage() } };
					await CreateHandlerAndAddToWindow(shell, () =>
					{
						var context = (IShellContext)shell.Handler;
						var flyout = context.CurrentDrawerLayout.GetChildrenOfType<ShellFlyoutLayout>().Single();
						var background = Assert.IsType<AColorDrawable>(flyout.Background);
						var originalColor = background.Color;
						background.Color = originalColor == global::Android.Graphics.Color.Magenta
							? global::Android.Graphics.Color.Black
							: global::Android.Graphics.Color.Magenta;

						// Prove the renderer is subscribed before exercising the disposed peer.
						var firstTheme = app.RequestedTheme == ApplicationModel.AppTheme.Light
							? ApplicationModel.AppTheme.Dark
							: ApplicationModel.AppTheme.Light;
						app.UserAppTheme = firstTheme;
						Assert.Equal(originalColor, background.Color);

						// Detach from the native view without clearing the renderer's cached drawable.
						flyout.Background = null;
						background.Dispose();
						Assert.Equal(IntPtr.Zero, background.Handle);

						app.UserAppTheme = firstTheme == ApplicationModel.AppTheme.Light
							? ApplicationModel.AppTheme.Dark
							: ApplicationModel.AppTheme.Light;
					});
				}
				finally
				{
					AppContext.SetSwitch(Material3Switch, wasMaterial3Enabled);
					Application.Current = previousApplication;
				}
			});

		[Fact]
		public Task AppearanceChangeAfterFlyoutRendererDisposalDoesNotThrow() =>
			InvokeOnMainThreadAsync(async () =>
			{
				EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				{
					SetupShellHandlers(handlers);
					handlers.AddHandler<Shell, LateFlyoutCallbackShellRenderer>();
				}));

				var page = new ContentPage();
				var shell = new Shell { FlyoutBehavior = FlyoutBehavior.Flyout, Items = { page } };
				await CreateHandlerAndAddToWindow(shell, async () =>
				{
					await OnLoadedAsync(page);
					var renderer = Assert.IsType<LateFlyoutCallbackShellRenderer>(shell.Handler);
					var context = (IShellContext)renderer;
					using var content = new AView(context.AndroidContext);
					using var drawer = new ShellFlyoutRenderer(context, context.AndroidContext);
					renderer.UseRetainedFlyoutContent = true;
					((IShellFlyoutRenderer)drawer).AttachFlyout(context, content);
					Assert.Equal(2, drawer.ChildCount);
					drawer.Dispose();
					Assert.Equal(IntPtr.Zero, drawer.Handle);

					// Simulate a stale Shell that still holds the disposed drawer. A separate Shell avoids
					// List.Remove comparing live Java peers with the disposed one during cleanup.
					var stalePage = new ContentPage();
					var staleShell = new Shell { FlyoutBehavior = FlyoutBehavior.Flyout, Items = { stalePage } };
					Assert.Same(stalePage, staleShell.CurrentPage);
					var staleController = (IShellController)staleShell;
					staleController.AddFlyoutBehaviorObserver(drawer);
					staleController.AppearanceChanged(stalePage, false);
				});
			});

		public sealed class LateFlyoutCallbackShellRenderer : ShellRenderer
		{
			public bool UseRetainedFlyoutContent { get; set; }

			protected override IShellFlyoutContentRenderer CreateShellFlyoutContentRenderer() =>
				UseRetainedFlyoutContent
					? new RetainedFlyoutContent(new AView(AndroidContext))
					: base.CreateShellFlyoutContentRenderer();

			sealed class RetainedFlyoutContent(AView view) : IShellFlyoutContentRenderer
			{
				// Keep the wrapper available after disposal to exercise the drawer's native call.
				public AView AndroidView => view;

				public void Dispose() => view.Dispose();
			}
		}

		[Fact(DisplayName = "Open Shell flyout follows the native Android theme on Material 3")]
		public Task OpenFlyoutBackgroundFollowsNativeThemeOnMaterial3() =>
			InvokeOnMainThreadAsync(async () =>
			{
				EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(SetupShellHandlers));

				// The test window belongs to a stub; the host application has the handler that changes Android night mode.
				var app = Assert.IsAssignableFrom<Application>(IPlatformApplication.Current.Application);
				Assert.NotNull(app.Handler);
				var previousApplication = Application.Current;
				var wasMaterial3Enabled = RuntimeFeature.IsMaterial3Enabled;
				var activity = MauiContext.Context.GetActivity();
				using var previousActivityTheme = activity.Resources.NewTheme();
				previousActivityTheme.SetTo(activity.Theme);

				try
				{
					Application.Current = app;
					if (!wasMaterial3Enabled)
					{
						// Keep the temporary theme from seeding the process-wide action bar height cache.
						_ = activity.GetActionBarHeight();
						AppContext.SetSwitch(Material3Switch, true);
						activity.SetTheme(Resource.Style.Maui_Material3_Theme_NoActionBar);
					}

					var shell = new Shell
					{
						Items = { new FlyoutItem { Items = { new ShellContent { Content = new ContentPage() } } } }
					};

					await CreateHandlerAndAddToWindow(shell, async () =>
					{
						var shellContext = (IShellContext)shell.Handler;
						var drawer = shellContext.CurrentDrawerLayout;
						var flyout = drawer.GetChildrenOfType<ShellFlyoutLayout>().First();
						shell.FlyoutIsPresented = true;
						await AssertEventually(() => drawer.IsDrawerOpen(flyout));

						var context = shellContext.AndroidContext;
						var initialColor = Assert.IsType<AColorDrawable>(flyout.Background).Color.ToArgb();
						Assert.Equal(context.GetThemeAttrColor(Resource.Attribute.colorSurface), initialColor);
						var initialMode = context.Resources.Configuration.UiMode & UiMode.NightMask;
						var targetMode = initialMode == UiMode.NightYes ? UiMode.NightNo : UiMode.NightYes;
						var initialTheme = app.UserAppTheme;

						try
						{
							app.UserAppTheme = targetMode == UiMode.NightYes ? ApplicationModel.AppTheme.Dark : ApplicationModel.AppTheme.Light;
							await AssertEventually(() => (context.Resources.Configuration.UiMode & UiMode.NightMask) == targetMode,
								message: "Android did not apply the destination night mode.");

							var expectedColor = context.GetThemeAttrColor(Resource.Attribute.colorSurface);
							Assert.NotEqual(initialColor, expectedColor);
							await AssertEventually(() => (flyout.Background as AColorDrawable)?.Color.ToArgb() == expectedColor,
								message: "The open flyout did not adopt the destination colorSurface.");
							var currentDrawer = ((IShellContext)shell.Handler).CurrentDrawerLayout;
							Assert.Same(flyout, currentDrawer.GetChildrenOfType<ShellFlyoutLayout>().First());
							Assert.True(currentDrawer.IsDrawerOpen(flyout));
						}
						finally
						{
							app.UserAppTheme = initialTheme;
						}
					});
				}
				finally
				{
					Application.Current = previousApplication;
					if (!wasMaterial3Enabled)
					{
						AppContext.SetSwitch(Material3Switch, false);
						activity.SetTheme(Resource.Style.Maui_MainTheme_NoActionBar);
						activity.Theme.SetTo(previousActivityTheme);
					}
				}

				if (!wasMaterial3Enabled)
					Assert.Equal((int)activity.GetThemeAttributePixels(Resource.Attribute.actionBarSize), activity.GetActionBarHeight());
			});
	}

	[Category(TestCategory.Shell)]
	[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
	[Trait(RendererHandlerVariant.TraitName, RendererHandlerVariant.AndroidShellRenderer)]
	public class ShellRendererTopTabTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ChangedShellContentsReleaseRendererSubscriptions(bool hide)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				SetupShellHandlers(handlers);
				handlers.AddHandler<Shell, ShellRenderer>();
			}));

			var firstPage = new ContentPage();
			var retained = new ShellContent { Title = "Retained", Content = new ContentPage() };
			var tab = new Tab { Items = { new ShellContent { Content = firstPage }, retained } };
			var shell = new Shell { Items = { new TabBar { Items = { tab } } } };

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				await OnNavigatedToAsync(firstPage);
				Assert.Single(RendererSubscriptions(retained));

				if (hide)
					retained.IsVisible = false;
				else
					tab.Items.Remove(retained);

				Assert.Empty(RendererSubscriptions(retained));

				if (hide)
					retained.IsVisible = true;
				else
					tab.Items.Add(retained);

				Assert.Single(RendererSubscriptions(retained));
				tab.Items.Clear();
				Assert.Empty(RendererSubscriptions(retained));
			});
		}

		static Delegate[] RendererSubscriptions(ShellContent content) =>
			content.GetPropertyChangedInvocationList()
				.Where(handler => handler.Target is ShellSectionRenderer).ToArray();

		[Fact]
		public async Task ProgrammaticTopTabNavigationUpdatesToolbar()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				SetupShellHandlers(handlers);
				handlers.AddHandler<Shell, ShellRenderer>();
			}));

			var firstPage = new ContentPage();
			var secondPage = new ContentPage();
			var otherPage = new ContentPage();
			var firstTitle = new Label { Text = "First" };
			var secondTitle = new Label { Text = "Second" };
			var updatedTitle = new Label { Text = "Updated First" };
			Shell.SetTitleView(firstPage, firstTitle);
			Shell.SetTitleView(secondPage, secondTitle);
			Shell.SetBackgroundColor(firstPage, Colors.Green);
			Shell.SetBackgroundColor(secondPage, Colors.Red);

			var shell = await InvokeOnMainThreadAsync(() => new Shell
			{
				Items =
				{
					new TabBar
					{
						Items =
						{
							new Tab
							{
								Route = "TabA",
								Items =
								{
									new ShellContent { Route = "First", Title = "First", Content = firstPage },
									new ShellContent { Route = "Second", Title = "Second", Content = secondPage }
								}
							},
							new Tab
							{
								Route = "TabB",
								Items = { new ShellContent { Route = "Other", Content = otherPage } }
							}
						}
					}
				}
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				Assert.IsType<ShellRenderer>(shell.Handler);
				await OnNavigatedToAsync(firstPage);

				var pager = ((IPlatformViewHandler)firstPage.Handler).PlatformView.GetParentOfType<ViewPager2>();
				Assert.NotNull(pager);
				pager.CurrentItem = 1;
				await OnNavigatedToAsync(secondPage);
				await AssertTitleViewText(shell, "Second");

				await shell.GoToAsync("//TabB/Other");
				await OnNavigatedToAsync(otherPage);
				await shell.GoToAsync("//TabA/First");
				await OnNavigatedToAsync(firstPage);

				Assert.Same(firstPage, shell.CurrentPage);
				await AssertTitleViewText(shell, "First");

				Shell.SetTitleView(firstPage, updatedTitle);
				await AssertTitleViewText(shell, "Updated First");
			});
		}

		async Task AssertTitleViewText(Shell shell, string expected)
		{
			_ = await Wait(() => (GetTitleView(shell.Handler) as global::Android.Widget.TextView)?.Text == expected);
			Assert.Equal(expected, (GetTitleView(shell.Handler) as global::Android.Widget.TextView)?.Text);
		}
	}

	[Category(TestCategory.Shell)]
	[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
	[Trait(RendererHandlerVariant.TraitName, RendererHandlerVariant.AndroidShellHandler)]
	public class ShellStoppedStartupTests : ControlsHandlerTestBase
	{
		static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(15);

		[Fact]
		public Task FirstPageLoadsWhenShellAttachesWithFragmentStateSaved()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				SetupShellHandlers(handlers);
				handlers.AddHandler<Shell, ShellHandler>();
				handlers.AddHandler<ShellItem, ShellItemHandler>();
				handlers.AddHandler<ShellSection, ShellSectionHandler>();
				// The default test stub never calls SetContentView on the test activity.
				handlers.AddHandler<Controls.Window, WindowHandler>();
			}));

			return InvokeOnMainThreadAsync(async () =>
			{
				var activity = await ShellStoppedStartupActivity.LaunchAsync(MauiContext.Context.GetActivity());
				ShellStoppedStartupActivity cover = null;
				Controls.Window window = null;
				IServiceScope scope = null;
				try
				{
					await WaitForStartupStepAsync(activity.ContentHostAttached.Task, "The test activity's content host did not attach.");
					var manager = activity.SupportFragmentManager;
					Assert.Empty(manager.Fragments);

					var label = new Label { Text = "Shell content" };
					var page = new ContentPage { Content = label };
					var shell = new Shell { Items = { page } };
					window = new Controls.Window(shell);
					var context = MauiContext.MakeWindowScope(activity, out scope);
					activity.SetWindowHandler(window, context);

					Assert.Same(activity, Assert.IsType<WindowHandler>(window.Handler).PlatformView);
					var handler = Assert.IsType<ShellHandler>(shell.Handler);
					Assert.Empty(manager.Fragments);
					Assert.False(handler.PlatformView.IsAttachedToWindow);

					using var savedState = new ABundle();
					activity.SaveStateForTest(savedState);
					Assert.True(manager.IsStateSaved);
					activity.AttachHeldContent();
					Assert.True(handler.PlatformView.IsAttachedToWindow);
					Assert.True(manager.IsStateSaved);
					Assert.Empty(manager.Fragments);

					cover = await ShellStoppedStartupActivity.LaunchAsync(activity);
					cover.Finish();

					await WaitForStartupStepAsync(activity.ResumedAgain.Task, "The test activity did not resume after closing the covering activity.");
					Assert.False(manager.IsStateSaved);
					await OnLoadedAsync(label, StartupTimeout);
					Assert.True(((AView)label.Handler.PlatformView).IsAttachedToWindow);
					Assert.NotEmpty(manager.Fragments);
				}
				finally
				{
					cover?.Finish();
					window?.Handler?.DisconnectHandler();
					activity.Finish();
					scope?.Dispose();
				}
			});
		}

		static async Task WaitForStartupStepAsync(Task step, string message)
		{
			try
			{
				await step.WaitAsync(StartupTimeout);
			}
			catch (TimeoutException ex)
			{
				throw new TimeoutException(message, ex);
			}
		}
	}

	[AActivityAttribute(Theme = "@style/Maui.MainTheme.NoActionBar", Exported = false)]
	public class ShellStoppedStartupActivity : AppCompatActivity
	{
		static TaskCompletionSource<ShellStoppedStartupActivity> _launch;
		AFrameLayout _contentHost;
		AView _heldContent;
		bool _hasResumed;

		internal TaskCompletionSource ContentHostAttached { get; } =
			new(TaskCreationOptions.RunContinuationsAsynchronously);

		internal TaskCompletionSource ResumedAgain { get; } =
			new(TaskCreationOptions.RunContinuationsAsynchronously);

		internal static async Task<ShellStoppedStartupActivity> LaunchAsync(AActivity host)
		{
			var launch = new TaskCompletionSource<ShellStoppedStartupActivity>(TaskCreationOptions.RunContinuationsAsynchronously);
			_launch = launch;
			try
			{
				using var intent = new AIntent(host, typeof(ShellStoppedStartupActivity));
				host.StartActivity(intent);
				return await launch.Task.WaitAsync(TimeSpan.FromSeconds(15));
			}
			finally
			{
				_launch = null;
			}
		}

		protected override void OnCreate(ABundle savedInstanceState)
		{
			base.OnCreate(savedInstanceState);
			_contentHost = new AFrameLayout(this);
			_contentHost.OnLoaded(() => ContentHostAttached.TrySetResult());
			base.SetContentView(_contentHost);
		}

		protected override void OnPostResume()
		{
			base.OnPostResume();
			if (_hasResumed)
			{
				ResumedAgain.TrySetResult();
			}
			else
			{
				_hasResumed = true;
				_launch?.TrySetResult(this);
			}
		}

		public override void SetContentView(AView view) => _heldContent = view;

		// Save real AndroidX fragment state without depending on a covered window staying attached.
		internal void SaveStateForTest(ABundle state) => base.OnSaveInstanceState(state);

		internal void AttachHeldContent()
		{
			if (_heldContent is not { } view)
				throw new InvalidOperationException("The test activity did not receive a MAUI root view.");

			_heldContent = null;
			_contentHost.AddView(view);
		}
	}
}
