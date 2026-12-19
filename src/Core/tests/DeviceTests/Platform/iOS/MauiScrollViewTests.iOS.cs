using System;
using System.Reflection;
using System.Threading.Tasks;
using CoreGraphics;
using Foundation;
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
				using var scrollView = CreateScrollView(new SafeAreaLayoutStub(), null, 0);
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
			});

		[Theory]
		[InlineData(SafeAreaRegions.SoftInput, 0, 0, 0, 0)]
		[InlineData(SafeAreaRegions.All, 44, 36, 24, 34)]
		public Task SafeAreaEdgesApplyOnlyTheirConfiguredInsets(
			SafeAreaRegions region, int expectedLeft, int expectedTop, int expectedRight, int expectedBottom) =>
			InvokeOnMainThreadAsync(() =>
			{
				var layout = new SafeAreaLayoutStub
				{
					Edges = new SafeAreaEdges(region)
				};
				using var scrollView = CreateScrollView(layout, null, 0);
				scrollView.SafeAreaInsetsValue = new UIEdgeInsets(top: 36, left: 44, bottom: 34, right: 24);

				Arrange(scrollView);

				Assert.Equal(
					new Rect(expectedLeft, expectedTop, 240 - expectedLeft - expectedRight, 600 - expectedTop - expectedBottom),
					layout.ArrangedBounds);
			});

		[Theory]
		[InlineData(SafeAreaRegions.SoftInput, SafeAreaRegions.SoftInput, 20, 320, 320, 300)]
		[InlineData(SafeAreaRegions.SoftInput, SafeAreaRegions.SoftInput, 34, 340, 320, 306)]
		[InlineData(SafeAreaRegions.Container, SafeAreaRegions.SoftInput, 34, 340, 320, 306)]
		[InlineData(SafeAreaRegions.All, SafeAreaRegions.All, 34, 340, 286, 306)]
		public Task KeyboardInsetsRespectSoftInputOnlyBottomEdge(
			SafeAreaRegions top, SafeAreaRegions bottom, int safeAreaBottom, int scrollIndicatorInset, int expectedContent, int expectedScrollIndicator) =>
			InvokeOnMainThreadAsync(() =>
			{
				var layout = new SafeAreaLayoutStub { Edges = new SafeAreaEdges(bottom, top, bottom, bottom) };
				using var scrollView = CreateScrollView(layout, null, 0);
				scrollView.SafeAreaInsetsValue = new UIEdgeInsets(top: 0, left: 0, bottom: safeAreaBottom, right: 0);
				Arrange(scrollView);

				var insets = KeyboardAutoManagerScroll.AdjustKeyboardBottomInsets(scrollView, 320, scrollIndicatorInset);

				Assert.Equal(expectedContent, (double)insets.Content);
				Assert.Equal(expectedScrollIndicator, (double)insets.ScrollIndicator);
				GC.KeepAlive(layout);
			});

		[Theory]
		[InlineData(false, false, false, false, false)]
		[InlineData(false, true, false, false, false)]
		[InlineData(false, true, true, false, false)]
		[InlineData(false, true, false, true, false)]
		[InlineData(true, false, false, false, false)]
		[InlineData(false, true, false, false, true)]
		public Task ChangingBottomSafeAreaEdgeRefreshesActiveKeyboardInsets(
			bool disconnect, bool nested, bool focusLeavesAndReturns, bool innerHasTargetInset, bool dismissAfterChangingScrollView) =>
			InvokeOnMainThreadAsync(async () =>
			{
				var layout = new SafeAreaLayoutStub { Edges = SafeAreaEdges.All };
				using var scrollView = CreateScrollView(layout, null, 0);
				using var innerScrollView = nested ? new UIScrollView(new CGRect(0, 0, 240, 450)) : null;
				using var entry = new UITextField(new CGRect(0, 0, 200, 40));
				using var outsideEntry = focusLeavesAndReturns || dismissAfterChangingScrollView ? new UITextField() : null;
				if (innerScrollView is not null)
					scrollView.AddSubview(innerScrollView);
				(innerScrollView ?? scrollView).AddSubview(entry);
				scrollView.SafeAreaInsetsValue = new UIEdgeInsets(0, 0, 34, 0);

				await scrollView.AttachAndRun(() =>
				{
					Arrange(scrollView);
					Assert.False(KeyboardAutoManagerScroll.IsKeyboardShowing);
					var container = scrollView.Superview;
					var frame = container.ConvertRectToView(scrollView.Frame, null);
					var originalKeyboardFrame = KeyboardAutoManagerScroll.KeyboardFrame;
					const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Static;
					var lastScrollViewField = typeof(KeyboardAutoManagerScroll).GetField("LastScrollView", Flags);
					var scrolledViewField = typeof(KeyboardAutoManagerScroll).GetField("ScrolledView", Flags);
					var entryField = typeof(KeyboardAutoManagerScroll).GetField("View", Flags);
					var containerField = typeof(KeyboardAutoManagerScroll).GetField("ContainerView", Flags);
					var observerField = typeof(KeyboardAutoManagerScroll).GetField("TextFieldToken", Flags);
					var applyContentInset = typeof(KeyboardAutoManagerScroll).GetMethod("ApplyContentInset", Flags);
					var restoreLastScrollView = typeof(KeyboardAutoManagerScroll).GetMethod("RestoreLastScrollView", Flags);
					var refreshFocusedInsets = typeof(KeyboardAutoManagerScroll).GetMethod("RefreshKeyboardInsetsForFocusedView", Flags);
					Assert.NotNull(lastScrollViewField);
					Assert.NotNull(scrolledViewField);
					Assert.NotNull(entryField);
					Assert.NotNull(containerField);
					Assert.NotNull(observerField);
					Assert.NotNull(applyContentInset);
					Assert.NotNull(restoreLastScrollView);
					Assert.NotNull(refreshFocusedInsets);
					var originalScrollView = lastScrollViewField.GetValue(null);
					var originalScrolledView = scrolledViewField.GetValue(null);
					var originalEntry = entryField.GetValue(null);
					var originalContainer = containerField.GetValue(null);
					var wasConnected = observerField.GetValue(null) is not null;
					var originalDisconnectLifecycle = KeyboardAutoManagerScroll.ShouldDisconnectLifecycle;
					var originalHandling = KeyboardAutoManagerScroll.IsKeyboardAutoScrollHandling;
					var startingOffsetField = typeof(KeyboardAutoManagerScroll).GetField("StartingContentOffset", Flags);
					var startingContentInsetsField = typeof(KeyboardAutoManagerScroll).GetField("StartingContentInsets", Flags);
					var startingIndicatorInsetsField = typeof(KeyboardAutoManagerScroll).GetField("StartingScrollIndicatorInsets", Flags);
					Assert.NotNull(startingOffsetField);
					Assert.NotNull(startingContentInsetsField);
					Assert.NotNull(startingIndicatorInsetsField);
					var originalStartingOffset = startingOffsetField.GetValue(null);
					var originalStartingContentInsets = startingContentInsetsField.GetValue(null);
					var originalStartingIndicatorInsets = startingIndicatorInsetsField.GetValue(null);

					void SetBottomEdge(SafeAreaRegions bottom)
					{
						layout.Edges = new SafeAreaEdges(SafeAreaRegions.All, SafeAreaRegions.All, SafeAreaRegions.All, bottom);
						scrollView.InvalidateSafeArea();
						scrollView.LayoutSubviews();
					}

					try
					{
						KeyboardAutoManagerScroll.Connect();
						startingOffsetField.SetValue(null, new CGPoint(0, 0));
						startingContentInsetsField.SetValue(null, UIEdgeInsets.Zero);
						startingIndicatorInsetsField.SetValue(null, UIEdgeInsets.Zero);

						// Simulate an already-managed keyboard overlapping the last 100 points of the view.
						lastScrollViewField.SetValue(null, innerScrollView ?? scrollView);
						entryField.SetValue(null, entry);
						containerField.SetValue(null, container);
						KeyboardAutoManagerScroll.KeyboardFrame = new CGRect(frame.X, frame.Bottom - 100, frame.Width, 100);
						KeyboardAutoManagerScroll.IsKeyboardShowing = true;
						var outerContentInsets = new UIEdgeInsets(0, 0, 18, 0);
						var outerIndicatorInsets = new UIEdgeInsets(0, 0, 27, 0);
						if (dismissAfterChangingScrollView)
						{
							scrollView.ContentInset = outerContentInsets;
							scrollView.VerticalScrollIndicatorInsets = outerIndicatorInsets;
							scrolledViewField.SetValue(null, scrollView);
						}

						if (innerHasTargetInset)
						{
							Assert.NotNull(innerScrollView);
							innerScrollView.ContentInset = new UIEdgeInsets(0, 0, 86, 0);
							Assert.Equal(0, (double)scrollView.ContentInset.Bottom);
						}

						applyContentInset.Invoke(null, new object[] { scrollView, nested, false });
						Assert.Equal(86, (double)scrollView.ContentInset.Bottom);
						Assert.Equal(86, (double)scrollView.VerticalScrollIndicatorInsets.Bottom);

						if (focusLeavesAndReturns)
						{
							Assert.NotNull(innerScrollView);
							Assert.NotNull(outsideEntry);
							entryField.SetValue(null, outsideEntry);
							restoreLastScrollView.Invoke(null, new object[] { innerScrollView });
							Assert.Null(lastScrollViewField.GetValue(null));
							SetBottomEdge(SafeAreaRegions.SoftInput);
							Assert.Equal(86, (double)scrollView.ContentInset.Bottom);
							Assert.Equal(86, (double)scrollView.VerticalScrollIndicatorInsets.Bottom);

							entryField.SetValue(null, entry);
							lastScrollViewField.SetValue(null, innerScrollView);
							applyContentInset.Invoke(null, new object[] { innerScrollView, false, false });
							refreshFocusedInsets.Invoke(null, null);
						}

						// Refresh compares against the receiver, not the inner view.
						var innerInsets = new UIEdgeInsets(0, 0, 120, 0);
						if (innerScrollView is not null)
							innerScrollView.ContentInset = innerInsets;

						if (disconnect)
						{
							KeyboardAutoManagerScroll.Disconnect();
							var appInsets = new UIEdgeInsets(0, 0, 42, 0);
							scrollView.ContentInset = appInsets;
							scrollView.VerticalScrollIndicatorInsets = appInsets;
						}

						if (!focusLeavesAndReturns)
							SetBottomEdge(SafeAreaRegions.SoftInput);
						var expectedSoftInputInset = disconnect ? 42 : 120;
						Assert.Equal(expectedSoftInputInset, (double)scrollView.ContentInset.Bottom);
						Assert.Equal(disconnect ? 42 : 86, (double)scrollView.VerticalScrollIndicatorInsets.Bottom);

						if (dismissAfterChangingScrollView)
						{
							Assert.NotNull(innerScrollView);
							Assert.NotNull(outsideEntry);
							entryField.SetValue(null, outsideEntry);
							restoreLastScrollView.Invoke(null, new object[] { innerScrollView });
							Assert.Null(lastScrollViewField.GetValue(null));

							using var nextScrollView = new UIScrollView(scrollView.Frame);
							using var nextEntry = new UITextField(new CGRect(0, 560, 200, 40));
							var nextContentInsets = new UIEdgeInsets(0, 0, 13, 0);
							var nextIndicatorInsets = new UIEdgeInsets(0, 0, 29, 0);
							container.AddSubview(nextScrollView);
							try
							{
								nextScrollView.ContentInset = nextContentInsets;
								nextScrollView.VerticalScrollIndicatorInsets = nextIndicatorInsets;
								nextScrollView.AddSubview(nextEntry);
								entryField.SetValue(null, nextEntry);
								lastScrollViewField.SetValue(null, nextScrollView);
								scrolledViewField.SetValue(null, nextScrollView);
								startingContentInsetsField.SetValue(null, nextContentInsets);
								startingIndicatorInsetsField.SetValue(null, nextIndicatorInsets);
								applyContentInset.Invoke(null, new object[] { nextScrollView, true, false });
								Assert.True(nextScrollView.ContentInset.Bottom > nextContentInsets.Bottom);
								Assert.True(nextScrollView.VerticalScrollIndicatorInsets.Bottom > nextIndicatorInsets.Bottom);

								var willHideKeyboard = typeof(KeyboardAutoManagerScroll).GetMethod("WillHideKeyboard", Flags);
								Assert.NotNull(willHideKeyboard);
								using var notification = NSNotification.FromName(UIKeyboard.WillHideNotification, nextEntry, null);
								willHideKeyboard.Invoke(null, new object[] { notification });

								Assert.Equal(outerContentInsets, scrollView.ContentInset);
								Assert.Equal(outerIndicatorInsets, scrollView.VerticalScrollIndicatorInsets);
								Assert.Equal(nextContentInsets, nextScrollView.ContentInset);
								Assert.Equal(nextIndicatorInsets, nextScrollView.VerticalScrollIndicatorInsets);
							}
							finally
							{
								nextScrollView.RemoveFromSuperview();
							}

							return;
						}

						SetBottomEdge(SafeAreaRegions.All);
						var expectedAllInset = disconnect ? 42 : 86;
						Assert.Equal(expectedAllInset, (double)scrollView.ContentInset.Bottom);
						Assert.Equal(expectedAllInset, (double)scrollView.VerticalScrollIndicatorInsets.Bottom);
						if (innerScrollView is not null)
							Assert.Equal(innerInsets, innerScrollView.ContentInset);
					}
					finally
					{
						KeyboardAutoManagerScroll.Disconnect();
						KeyboardAutoManagerScroll.IsKeyboardShowing = false;
						KeyboardAutoManagerScroll.KeyboardFrame = originalKeyboardFrame;
						containerField.SetValue(null, originalContainer);
						entryField.SetValue(null, originalEntry);
						lastScrollViewField.SetValue(null, originalScrollView);
						scrolledViewField.SetValue(null, originalScrolledView);
						startingOffsetField.SetValue(null, originalStartingOffset);
						startingContentInsetsField.SetValue(null, originalStartingContentInsets);
						startingIndicatorInsetsField.SetValue(null, originalStartingIndicatorInsets);
						if (wasConnected)
							KeyboardAutoManagerScroll.Connect();
						KeyboardAutoManagerScroll.ShouldDisconnectLifecycle = originalDisconnectLifecycle;
						KeyboardAutoManagerScroll.IsKeyboardAutoScrollHandling = originalHandling;
						GC.KeepAlive(layout);
					}
				});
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
			return scrollView;
		}

		static void Arrange(MauiScrollView scrollView)
		{
			((IPlatformMeasureInvalidationController)scrollView).InvalidateMeasure(false);
			scrollView.LayoutSubviews();
		}

		class InsetScrollView : MauiScrollView
		{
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
			public SafeAreaEdges Edges { get; set; } = SafeAreaEdges.Default;
			public Rect ArrangedBounds { get; private set; }
			public bool HasExplicitSafeAreaEdges => Edges != SafeAreaEdges.Default;
			public Thickness SafeAreaInsets { private get; set; }
			public SafeAreaRegions GetSafeAreaRegionsForEdge(int edge) => edge switch
			{
				0 => Edges.Left,
				1 => Edges.Top,
				2 => Edges.Right,
				3 => Edges.Bottom,
				_ => SafeAreaRegions.None
			};
			public Size CrossPlatformMeasure(double widthConstraint, double heightConstraint) => new Size(240, 580);
			public Size CrossPlatformArrange(Rect bounds)
			{
				ArrangedBounds = bounds;
				return new Size(240, 580);
			}
		}
	}
}
