using System;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.ScrollView)]
	public class MauiScrollViewTests : TestBase
	{
		[Theory]
		[InlineData(UIModalPresentationStyle.PageSheet, false, 36, 601)]
		[InlineData(UIModalPresentationStyle.PageSheet, true, 36, 580)]
		[InlineData(UIModalPresentationStyle.PageSheet, true, 0, 580)]
		[InlineData(UIModalPresentationStyle.FullScreen, true, 36, 601)]
		[InlineData(UIModalPresentationStyle.FullScreen, false, 36, 601)]
		[InlineData(UIModalPresentationStyle.Automatic, false, 36, 601)]
		public Task AutomaticInsetStabilizationRequiresPresentedPageSheet(
			UIModalPresentationStyle style, bool presented, int adjustedTop, int expectedHeight) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var presenter = new UIViewController();
				using var controller = new PresentationControllerStub
				{
					ModalPresentationStyle = style,
					Presenter = presented ? presenter : null
				};
				var layout = new SafeAreaLayoutStub();
				using var scrollView = CreateScrollView(layout, controller, adjustedTop);

				Arrange(scrollView);

				Assert.Equal(expectedHeight, (double)scrollView.ContentSize.Height);
			});

		[Theory]
		[InlineData(UIModalPresentationStyle.FullScreen, 601)]
		[InlineData(UIModalPresentationStyle.PageSheet, 580)]
		public Task ChildControllerStyleDoesNotOverrideModalPresentation(
			UIModalPresentationStyle parentStyle, int expectedHeight) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var presenter = new UIViewController();
				using var parent = new PresentationControllerStub
				{
					ModalPresentationStyle = parentStyle,
					Presenter = presenter
				};
				using var child = new PresentationControllerStub
				{
					ModalPresentationStyle = UIModalPresentationStyle.PageSheet,
					Presenter = presenter
				};
				parent.AddChildViewController(child);
				var layout = new SafeAreaLayoutStub();
				using var scrollView = CreateScrollView(layout, child, 36);
				try
				{
					Arrange(scrollView);

					Assert.Equal(expectedHeight, (double)scrollView.ContentSize.Height);
				}
				finally
				{
					child.RemoveFromParentViewController();
				}
			});

		[Fact]
		public Task PresentationChangesAreNotCachedUntilMovedToWindow() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var presenter = new UIViewController();
				using var controller = new PresentationControllerStub
				{
					ModalPresentationStyle = UIModalPresentationStyle.PageSheet
				};
				var layout = new SafeAreaLayoutStub();
				using var scrollView = CreateScrollView(layout, controller, 36);

				Arrange(scrollView);
				Assert.Equal(601, (double)scrollView.ContentSize.Height);

				controller.Presenter = presenter;
				Arrange(scrollView);
				Assert.Equal(580, (double)scrollView.ContentSize.Height);

				controller.Presenter = null;
				Arrange(scrollView);
				Assert.Equal(601, (double)scrollView.ContentSize.Height);
			});

		[Theory]
		[InlineData(false, 88, 328, 88)]
		[InlineData(true, 0, 481, 329)]
		public Task RtlInitialOffsetAccountsForManualHorizontalSafeArea(
			bool nativeInsetsCoverAllEdges, int expectedManualHorizontalInset, int expectedContentWidth, int expectedOffset) =>
			InvokeOnMainThreadAsync(() =>
			{
				var rawInsets = new UIEdgeInsets(0, 44, 34, 44);
				// The native scroll view intentionally holds the layout weakly.
				var layout = new SafeAreaLayoutStub();
				using var scrollView = CreateScrollView(layout, null, 0);
				scrollView.ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Automatic;
				scrollView.SafeAreaInsetsValue = rawInsets;
				scrollView.SystemInset = nativeInsetsCoverAllEdges ? rawInsets : new UIEdgeInsets(0, 0, 34, 0);

				// Establish layout before RTL so the offset uses the updated safe-area bounds.
				Arrange(scrollView);
				scrollView.SemanticContentAttribute = UISemanticContentAttribute.ForceRightToLeft;
				Arrange(scrollView);

				Assert.Equal(UIUserInterfaceLayoutDirection.RightToLeft, scrollView.EffectiveUserInterfaceLayoutDirection);
				Assert.Equal(expectedManualHorizontalInset, scrollView.SafeAreaBakedIntoContent.HorizontalThickness);
				Assert.Equal(expectedContentWidth, (double)scrollView.ContentSize.Width);
				Assert.Equal(expectedOffset, (double)scrollView.ContentOffset.X);
				GC.KeepAlive(layout);
			});

		[Theory]
		[InlineData(UIModalPresentationStyle.PageSheet, 580)]
		[InlineData(UIModalPresentationStyle.FullScreen, 601)]
		public Task NativePresentationControlsInsetStabilization(UIModalPresentationStyle style, int expectedHeight) =>
			AssertNativePresentationControlsInsetStabilization(style, expectedHeight);

		[Fact]
		public async Task NativePageSheetPresentationAfterFullScreen()
		{
			await AssertNativePresentationControlsInsetStabilization(UIModalPresentationStyle.FullScreen, 601);
			await AssertNativePresentationControlsInsetStabilization(UIModalPresentationStyle.PageSheet, 580);
		}

		static Task AssertNativePresentationControlsInsetStabilization(UIModalPresentationStyle style, int expectedHeight) =>
			InvokeOnMainThreadAsync(async () =>
			{
				var window = UIApplication.SharedApplication.GetKeyWindow();
				Assert.NotNull(window);
				var presenter = window.RootViewController;
				Assert.NotNull(presenter);
				using var controller = new PresentationTrackingController { ModalPresentationStyle = style };
				try
				{
					Console.WriteLine($"NATIVE_PRESENTATION: style={style}, phase=present, application={UIApplication.SharedApplication.ApplicationState}, scene={window.WindowScene?.ActivationState}, key={window.IsKeyWindow}, hidden={window.Hidden}, attached={presenter.IsViewLoaded && presenter.View.Window is not null}, presenting={presenter.IsBeingPresented}, dismissing={presenter.IsBeingDismissed}, existing={presenter.PresentedViewController?.GetType().Name}");
					presenter.PresentViewController(controller, false, null);
					Console.WriteLine($"NATIVE_PRESENTATION: style={style}, phase=await presentation");
					await controller.Appeared.WaitAsync(TimeSpan.FromSeconds(30));
					Console.WriteLine($"NATIVE_PRESENTATION: style={style}, phase=presented, attached={controller.View.Window is not null}, presenter={controller.PresentingViewController?.GetType().Name}");
					Assert.NotNull(controller.PresentingViewController);
					var layout = new SafeAreaLayoutStub();
					using var scrollView = CreateScrollView(layout, null, 36);
					controller.View.AddSubview(scrollView);
					try
					{
						Arrange(scrollView);

						Assert.Equal(expectedHeight, (double)scrollView.ContentSize.Height);
					}
					finally
					{
						scrollView.RemoveFromSuperview();
						// The native scroll view intentionally holds the layout weakly.
						GC.KeepAlive(layout);
					}
				}
				finally
				{
					if (controller.PresentingViewController is not null)
					{
						Console.WriteLine($"NATIVE_PRESENTATION: style={style}, phase=dismiss, presenting={controller.IsBeingPresented}, dismissing={controller.IsBeingDismissed}");
						await controller.DismissViewControllerAsync(false).WaitAsync(TimeSpan.FromSeconds(30));
						Console.WriteLine($"NATIVE_PRESENTATION: style={style}, phase=dismissed");
					}
				}
			});

		const int InflatedHeight = 601;
		const int RealHeight = 580;

		[Fact]
		public Task LargeTitleTrackedScrollViewIsNotInflated() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var controller = new UIViewController();
				using var navigation = new UINavigationController(controller);
				navigation.NavigationBar.PrefersLargeTitles = true;
				using var scrollView = CreateScrollView(new SafeAreaLayoutStub(), null, 96);
				controller.View.AddSubview(scrollView);

				Arrange(scrollView);
				Assert.Equal(RealHeight, (double)scrollView.ContentSize.Height);

				scrollView.SystemInset = new UIEdgeInsets(44, 0, 0, 0);
				scrollView.AdjustedContentInsetDidChange();
				Arrange(scrollView);
				Assert.Equal(RealHeight, (double)scrollView.ContentSize.Height);

				scrollView.SystemInset = new UIEdgeInsets(96, 0, 0, 0);
				scrollView.AdjustedContentInsetDidChange();
				Arrange(scrollView);
				Assert.Equal(RealHeight, (double)scrollView.ContentSize.Height);
			});

		[Fact]
		public Task LargeTitleScrollViewSetAsControllerViewIsNotInflated() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var controller = new UIViewController();
				using var scrollView = CreateScrollView(new SafeAreaLayoutStub(), null, 96);
				controller.View = scrollView;
				using var navigation = new UINavigationController(controller);
				navigation.NavigationBar.PrefersLargeTitles = true;

				Arrange(scrollView);

				Assert.Equal(RealHeight, (double)scrollView.ContentSize.Height);
			});

		[Theory]
		[InlineData(false, UINavigationItemLargeTitleDisplayMode.Automatic)]
		[InlineData(true, UINavigationItemLargeTitleDisplayMode.Never)]
		public Task ScrollViewKeepsInflationWithoutLargeTitle(bool prefersLargeTitles, UINavigationItemLargeTitleDisplayMode mode) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var controller = new UIViewController();
				using var navigation = new UINavigationController(controller);
				navigation.NavigationBar.PrefersLargeTitles = prefersLargeTitles;
				controller.NavigationItem.LargeTitleDisplayMode = mode;
				using var scrollView = CreateScrollView(new SafeAreaLayoutStub(), null, 96);
				controller.View.AddSubview(scrollView);

				Arrange(scrollView);

				Assert.Equal(InflatedHeight, (double)scrollView.ContentSize.Height);
			});

		[Fact]
		public Task UntrackedScrollViewKeepsInflation() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var controller = new UIViewController();
				using var navigation = new UINavigationController(controller);
				navigation.NavigationBar.PrefersLargeTitles = true;
				using var tracked = new UIScrollView();
				using var scrollView = CreateScrollView(new SafeAreaLayoutStub(), null, 96);
				controller.View.AddSubview(tracked);
				controller.View.AddSubview(scrollView);

				Arrange(scrollView);

				Assert.Equal(InflatedHeight, (double)scrollView.ContentSize.Height);
			});

		[Fact]
		public Task TrackedScrollViewResultIsRefreshedWhenMovedInHierarchy() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var controller = new UIViewController();
				using var navigation = new UINavigationController(controller);
				navigation.NavigationBar.PrefersLargeTitles = true;
				using var other = new UIScrollView();
				using var scrollView = CreateScrollView(new SafeAreaLayoutStub(), null, 96);
				controller.View.AddSubview(other);
				controller.View.AddSubview(scrollView);

				Arrange(scrollView);
				Assert.Equal(InflatedHeight, (double)scrollView.ContentSize.Height);

				other.RemoveFromSuperview();
				scrollView.RemoveFromSuperview();
				controller.View.AddSubview(scrollView);

				Arrange(scrollView);
				Assert.Equal(RealHeight, (double)scrollView.ContentSize.Height);
			});

		[Fact]
		public Task TrackedScrollViewResultIsRefreshedWhenEarlierSiblingIsRemoved() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var controller = new UIViewController();
				using var navigation = new UINavigationController(controller);
				navigation.NavigationBar.PrefersLargeTitles = true;
				using var other = new UIScrollView();
				using var scrollView = CreateScrollView(new SafeAreaLayoutStub(), null, 96);
				controller.View.AddSubview(other);
				controller.View.AddSubview(scrollView);

				Arrange(scrollView);
				Assert.Equal(InflatedHeight, (double)scrollView.ContentSize.Height);

				other.RemoveFromSuperview();

				Arrange(scrollView);
				Assert.Equal(RealHeight, (double)scrollView.ContentSize.Height);
			});

		[Fact]
		public Task TrackedScrollViewResultIsRefreshedWhenScrollViewIsBroughtToFront() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var controller = new UIViewController();
				using var navigation = new UINavigationController(controller);
				navigation.NavigationBar.PrefersLargeTitles = true;
				using var other = new UIScrollView();
				using var scrollView = CreateScrollView(new SafeAreaLayoutStub(), null, 96);
				controller.View.AddSubview(scrollView);
				controller.View.AddSubview(other);

				Arrange(scrollView);
				Assert.Equal(RealHeight, (double)scrollView.ContentSize.Height);

				controller.View.BringSubviewToFront(scrollView);

				Arrange(scrollView);
				Assert.Equal(InflatedHeight, (double)scrollView.ContentSize.Height);
			});

		[Fact]
		public Task TrackedScrollViewResultIsRefreshedWhenScrollViewIsInsertedBefore() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var controller = new UIViewController();
				using var navigation = new UINavigationController(controller);
				navigation.NavigationBar.PrefersLargeTitles = true;
				using var container = new UIView();
				using var nested = new UIView();
				using var other = new UIScrollView();
				using var scrollView = CreateScrollView(new SafeAreaLayoutStub(), null, 96);
				controller.View.AddSubview(container);
				container.AddSubview(nested);
				nested.AddSubview(scrollView);

				Arrange(scrollView);
				Assert.Equal(RealHeight, (double)scrollView.ContentSize.Height);

				container.InsertSubview(other, 0);

				Arrange(scrollView);
				Assert.Equal(InflatedHeight, (double)scrollView.ContentSize.Height);
			});

		[Fact]
		public Task TrackedScrollViewKeepsContentHeightWhenTitleCollapsesAndExpands() =>
			InvokeOnMainThreadAsync(() =>
			{
				const int contentHeight = 524;
				using var controller = new UIViewController();
				using var navigation = new UINavigationController(controller);
				navigation.NavigationBar.PrefersLargeTitles = true;
				var layout = new SafeAreaLayoutStub { ContentHeight = contentHeight };
				using var scrollView = CreateScrollView(layout, null, 96);
				scrollView.SafeAreaInsetsValue = new UIEdgeInsets(96, 0, 0, 0);
				controller.View.AddSubview(scrollView);

				foreach (var top in new[] { 96, 44, 96 })
				{
					ChangeInset(scrollView, top);
					Arrange(scrollView);
					Assert.Equal(contentHeight, (double)scrollView.ContentSize.Height);
				}
			});

		[Fact]
		public Task UntrackedScrollViewInflationFollowsTitleCollapsingAndExpanding() =>
			InvokeOnMainThreadAsync(() =>
			{
				const int contentHeight = 524;
				using var controller = new UIViewController();
				using var navigation = new UINavigationController(controller);
				navigation.NavigationBar.PrefersLargeTitles = true;
				using var other = new UIScrollView();
				var layout = new SafeAreaLayoutStub { ContentHeight = contentHeight };
				using var scrollView = CreateScrollView(layout, null, 96);
				scrollView.SafeAreaInsetsValue = new UIEdgeInsets(96, 0, 0, 0);
				controller.View.AddSubview(other);
				controller.View.AddSubview(scrollView);

				ChangeInset(scrollView, 96);
				Arrange(scrollView);
				Assert.Equal(InflatedHeight, (double)scrollView.ContentSize.Height);

				ChangeInset(scrollView, 44);
				Arrange(scrollView);
				Assert.Equal(contentHeight, (double)scrollView.ContentSize.Height);

				ChangeInset(scrollView, 96);
				Arrange(scrollView);
				Assert.Equal(InflatedHeight, (double)scrollView.ContentSize.Height);
			});

		[Fact]
		public Task ScrollViewNestedInFirstChildChainIsTracked() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var controller = new UIViewController();
				using var navigation = new UINavigationController(controller);
				navigation.NavigationBar.PrefersLargeTitles = true;
				using var container = new UIView();
				using var nested = new UIView();
				using var scrollView = CreateScrollView(new SafeAreaLayoutStub(), null, 96);
				controller.View.AddSubview(container);
				container.AddSubview(nested);
				nested.AddSubview(scrollView);

				Arrange(scrollView);

				Assert.Equal(RealHeight, (double)scrollView.ContentSize.Height);
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ScrollViewNotInFirstChildChainIsNotTracked(bool nestedInSecondChild) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var controller = new UIViewController();
				using var navigation = new UINavigationController(controller);
				navigation.NavigationBar.PrefersLargeTitles = true;
				using var first = new UIView();
				using var container = new UIView();
				using var scrollView = CreateScrollView(new SafeAreaLayoutStub(), null, 96);
				if (nestedInSecondChild)
				{
					controller.View.AddSubview(container);
					container.AddSubview(first);
					container.AddSubview(scrollView);
				}
				else
				{
					controller.View.AddSubview(first);
					controller.View.AddSubview(scrollView);
				}

				Arrange(scrollView);

				Assert.Equal(InflatedHeight, (double)scrollView.ContentSize.Height);
			});

		[Fact]
		public Task ExplicitContentScrollViewIsTracked() =>
			InvokeOnMainThreadAsync(() =>
			{
				if (!OperatingSystem.IsIOSVersionAtLeast(15) && !OperatingSystem.IsMacCatalystVersionAtLeast(15))
				{
					return;
				}

				using var controller = new UIViewController();
				using var navigation = new UINavigationController(controller);
				navigation.NavigationBar.PrefersLargeTitles = true;
				using var other = new UIScrollView();
				using var scrollView = CreateScrollView(new SafeAreaLayoutStub(), null, 96);
				controller.View.AddSubview(other);
				controller.View.AddSubview(scrollView);
				controller.SetContentScrollView(scrollView, NSDirectionalRectEdge.Top);

				Arrange(scrollView);

				Assert.Equal(RealHeight, (double)scrollView.ContentSize.Height);
			});

		[Fact]
		public Task ExplicitContentScrollViewTakesPrecedenceOverFirstSubviewChain() =>
			InvokeOnMainThreadAsync(() =>
			{
				if (!OperatingSystem.IsIOSVersionAtLeast(15) && !OperatingSystem.IsMacCatalystVersionAtLeast(15))
				{
					return;
				}

				using var controller = new UIViewController();
				using var navigation = new UINavigationController(controller);
				navigation.NavigationBar.PrefersLargeTitles = true;
				using var other = new UIScrollView();
				using var scrollView = CreateScrollView(new SafeAreaLayoutStub(), null, 96);
				controller.View.AddSubview(scrollView);
				controller.View.AddSubview(other);
				controller.SetContentScrollView(other, NSDirectionalRectEdge.Top);

				Arrange(scrollView);

				Assert.Equal(InflatedHeight, (double)scrollView.ContentSize.Height);
			});

		[Theory]
		[InlineData(UINavigationItemLargeTitleDisplayMode.Never, UINavigationItemLargeTitleDisplayMode.Automatic, InflatedHeight)]
		[InlineData(UINavigationItemLargeTitleDisplayMode.Always, UINavigationItemLargeTitleDisplayMode.Never, RealHeight)]
		public Task LargeTitleDisplayModeIsReadFromTheNavigationControllerChild(
			UINavigationItemLargeTitleDisplayMode parentMode, UINavigationItemLargeTitleDisplayMode childMode, int expectedHeight) =>
			InvokeOnMainThreadAsync(() =>
			{
				using var parent = new UIViewController();
				using var child = new UIViewController();
				using var navigation = new UINavigationController(parent);
				navigation.NavigationBar.PrefersLargeTitles = true;
				parent.NavigationItem.LargeTitleDisplayMode = parentMode;
				child.NavigationItem.LargeTitleDisplayMode = childMode;
				parent.AddChildViewController(child);
				parent.View.AddSubview(child.View);
				child.DidMoveToParentViewController(parent);
				using var scrollView = CreateScrollView(new SafeAreaLayoutStub(), null, 96);
				child.View.AddSubview(scrollView);

				Arrange(scrollView);

				Assert.Equal(expectedHeight, (double)scrollView.ContentSize.Height);
			});

		static void ChangeInset(InsetScrollView scrollView, int top)
		{
			scrollView.SystemInset = new UIEdgeInsets(top, 0, 0, 0);
			scrollView.SafeAreaInsetsValue = new UIEdgeInsets(top, 0, 0, 0);
			scrollView.SafeAreaInsetsDidChange();
			scrollView.AdjustedContentInsetDidChange();
		}

		static InsetScrollView CreateScrollView(SafeAreaLayoutStub layout, UIResponder responder, int adjustedTop)
		{
			var scrollView = new InsetScrollView
			{
				Frame = new CGRect(0, 0, 240, 600),
				View = layout,
				Responder = responder,
				SystemInset = new UIEdgeInsets(adjustedTop, 0, 0, 0)
			};
			((ICrossPlatformLayoutBacking)scrollView).CrossPlatformLayout = layout;
			scrollView.Layout = layout;
			return scrollView;
		}

		static void Arrange(MauiScrollView scrollView)
		{
			((IPlatformMeasureInvalidationController)scrollView).InvalidateMeasure(false);
			scrollView.LayoutSubviews();
		}

		class InsetScrollView : MauiScrollView
		{
			// MauiScrollView holds its layout weakly, so a GC during a test could otherwise collect it.
			public SafeAreaLayoutStub Layout { get; set; }
			public UIResponder Responder { get; set; }
			public UIEdgeInsets SystemInset { get; set; }
			public UIEdgeInsets SafeAreaInsetsValue { get; set; } = new UIEdgeInsets(36, 0, 0, 0);
			public override UIResponder NextResponder => Responder ?? base.NextResponder;
			public override UIEdgeInsets SafeAreaInsets => SafeAreaInsetsValue;
			public override UIEdgeInsets AdjustedContentInset => SystemInset;
		}

		class PresentationControllerStub : UIViewController
		{
			public UIViewController Presenter { get; set; }
			public override UIViewController PresentingViewController => Presenter;
			public override UIResponder NextResponder => ParentViewController ?? base.NextResponder;
		}

		class PresentationTrackingController : UIViewController
		{
			readonly TaskCompletionSource _appeared = new(TaskCreationOptions.RunContinuationsAsynchronously);

			public Task Appeared => _appeared.Task;

			public override void ViewDidAppear(bool animated)
			{
				base.ViewDidAppear(animated);
				_appeared.TrySetResult();
			}
		}

		class SafeAreaLayoutStub : StubBase, ICrossPlatformLayout, ISafeAreaView2
		{
			public bool HasExplicitSafeAreaEdges => false;
			public Thickness SafeAreaInsets { private get; set; }
			public SafeAreaRegions GetSafeAreaRegionsForEdge(int edge) => SafeAreaRegions.Default;
			public double ContentHeight { get; set; } = 580;
			public Size CrossPlatformMeasure(double widthConstraint, double heightConstraint) => new Size(240, ContentHeight);
			public Size CrossPlatformArrange(Rect bounds) => new Size(240, ContentHeight);
		}
	}
}
