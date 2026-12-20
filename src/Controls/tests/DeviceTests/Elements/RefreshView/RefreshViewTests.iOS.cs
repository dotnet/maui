using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	[CollectionDefinition(RefreshViewAppContextSwitchCollection.Name, DisableParallelization = true)]
	public class RefreshViewAppContextSwitchCollection
	{
		public const string Name = "RefreshView AppContext switch";
	}

	[Category(TestCategory.RefreshView)]
	[Collection(RefreshViewAppContextSwitchCollection.Name)]
	public class RefreshViewAppContextSwitchTests : ControlsHandlerTestBase
	{
		[Fact]
		public async Task LegacyControlReusePreservesCachedNativeControlAfterContentChanges()
		{
			const string switchName = "Microsoft.Maui.Platform.iOS.UseLegacyRefreshControlReuse";
			var previous = AppContext.TryGetSwitch(switchName, out var enabled) && enabled;

			try
			{
				AppContext.SetSwitch(switchName, true);
				await InvokeOnMainThreadAsync(async () =>
				{
					var refreshView = new RefreshView { Content = new ScrollView { Content = new Label { Text = "First" } } };
					await AttachAndRun<LayoutHandler>(new Grid { refreshView }, async _ =>
					{
						var platformView = (MauiRefreshView)refreshView.Handler.PlatformView;
						var firstScrollView = (UIScrollView)refreshView.Content.Handler.PlatformView;
						var cachedControl = platformView.RefreshControl;
						await AssertEventually(() => cachedControl.Superview == firstScrollView);

						refreshView.Content = new ScrollView { Content = new Label { Text = "Second" } };
						var secondScrollView = (UIScrollView)refreshView.Content.Handler.PlatformView;
						await AssertEventually(() => platformView.RefreshControl.Superview == secondScrollView);

						using var title = new Foundation.NSAttributedString("Updated after replacing content");
						cachedControl.AttributedTitle = title;
						Assert.Same(cachedControl, platformView.RefreshControl);
						Assert.True(platformView.RefreshControl.AttributedTitle?.IsEqual(title) == true);
					});
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}
	}

	public partial class RefreshViewTests
	{
		[Theory(DisplayName = "Changing Content to another scroll view keeps pull-to-refresh working")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ChangingContentToAnotherScrollViewMovesRefreshControl(bool withIndicator)
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(withIndicator);
				refreshView.RefreshColor = Colors.Red;
				var handler = CreateHandler<CustomRefreshViewHandler>(refreshView);
				if (withIndicator)
					handler.ReplacementTintColor = UIColor.Green;
				var layout = new Grid { refreshView };

				await AttachAndRun<LayoutHandler>(layout, async _ =>
				{
					Assert.Same(handler, refreshView.Handler);
					var platformView = handler.PlatformView;
					var firstScrollView = (UIScrollView)refreshView.Content.Handler.PlatformView;
					await AssertEventually(() => platformView.RefreshControl.Superview == firstScrollView);
					var firstControl = platformView.RefreshControl;
					var expectedTint = firstControl.TintColor;
					Assert.Equal(CustomRefreshViewHandler.RefreshControlIdentifier, firstControl.AccessibilityIdentifier);
					using var title = new Foundation.NSAttributedString("Pull to refresh", foregroundColor: UIColor.Red);
					firstControl.AttributedTitle = title;
					firstControl.BackgroundColor = UIColor.Blue;

					var secondContent = new ScrollView { Content = new VerticalStackLayout { new Label { Text = "Second" } } };
					refreshView.Content = secondContent;
					var secondScrollView = (UIScrollView)secondContent.Handler.PlatformView;
					await AssertEventually(() => platformView.RefreshControl.Superview == secondScrollView, message: "The refresh control was not attached to the new scroll view");

					var secondControl = platformView.RefreshControl;
					Assert.NotSame(firstControl, secondControl);
					Assert.Null(firstControl.Superview);
					Assert.NotSame(firstControl, firstScrollView.RefreshControl);
					Assert.Same(secondControl, secondScrollView.RefreshControl);
					Assert.Equal(CustomRefreshViewHandler.RefreshControlIdentifier, secondControl.AccessibilityIdentifier);
					Assert.Equal(handler.ReplacementTintColor ?? expectedTint, secondControl.TintColor);
					Assert.Equal(UIColor.Blue, secondControl.BackgroundColor);
					Assert.True(secondControl.AttributedTitle?.IsEqual(title) == true);
					Assert.True(secondControl.Enabled);

					if (withIndicator)
						Assert.Same(secondControl, platformView.IndicatorHost?.Superview);

					firstControl.SendActionForControlEvents(UIControlEvent.ValueChanged);
					Assert.False(refreshView.IsRefreshing);
					Assert.Equal(0, handler.NativeRefreshCount);

					secondControl.SendActionForControlEvents(UIControlEvent.ValueChanged);
					Assert.True(refreshView.IsRefreshing);
					Assert.Equal(1, handler.NativeRefreshCount);

					refreshView.IsRefreshing = false;
				});
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReplacingContentPreservesAutomaticAndExplicitNativeTint(bool explicitTint)
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(withIndicator: false);
				await AttachAndRun<LayoutHandler>(new Grid { refreshView }, async _ =>
				{
					var platformView = (MauiRefreshView)refreshView.Handler.PlatformView;
					var firstControl = platformView.RefreshControl;
					await AssertEventually(() => firstControl.Superview is UIScrollView);

					platformView.TintColor = UIColor.Red;
					firstControl.TintColor = UIColor.Red;
					if (!explicitTint)
						firstControl.TintColor = null;

					// UIRefreshControl reports null for automatic spinner tint, not the ancestor's tint.
					var expectedTint = explicitTint ? UIColor.Red : null;
					Assert.Equal(expectedTint, firstControl.TintColor);

					refreshView.Content = new ScrollView { Content = new Label { Text = "Replacement" } };
					var scrollView = (UIScrollView)refreshView.Content.Handler.PlatformView;
					var secondControl = platformView.RefreshControl;
					Assert.NotSame(firstControl, secondControl);
					await AssertEventually(() => secondControl.Superview == scrollView);
					Assert.Equal(expectedTint, Assert.IsType<MauiRefreshView.IndicatorRefreshControl>(secondControl).ExplicitTintColor);
					Assert.Equal(expectedTint, secondControl.TintColor);

					platformView.TintColor = UIColor.Blue;
					Assert.Equal(expectedTint, secondControl.TintColor);
				});
			});
		}

		sealed class CustomRefreshViewHandler : RefreshViewHandler
		{
			public const string RefreshControlIdentifier = "custom-refresh";

			public int NativeRefreshCount { get; private set; }

			public UIColor ReplacementTintColor { get; set; }

			protected override void ConnectHandler(MauiRefreshView platformView)
			{
				base.ConnectHandler(platformView);
				platformView.RefreshControl.AccessibilityIdentifier = RefreshControlIdentifier;
				platformView.RefreshControl.ValueChanged += OnNativeRefresh;
			}

			protected override void DisconnectHandler(MauiRefreshView platformView)
			{
				platformView.RefreshControl.ValueChanged -= OnNativeRefresh;
				base.DisconnectHandler(platformView);
			}

			protected override void OnRefreshControlReplaced(UIRefreshControl previous, UIRefreshControl current)
			{
				base.OnRefreshControlReplaced(previous, current);
				previous.ValueChanged -= OnNativeRefresh;
				current.ValueChanged += OnNativeRefresh;
				if (ReplacementTintColor is not null)
					current.TintColor = ReplacementTintColor;
			}

			void OnNativeRefresh(object sender, System.EventArgs e) => NativeRefreshCount++;
		}

		[Fact]
		public async Task IndicatorSyncArrangesOnlyWhenBoundsChangeOrMeasureIsInvalidated()
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var indicator = new ArrangeTrackingGrid { HeightRequest = 40 };
				// Keep UIKit's scroll view out of the fixture so it cannot reset the control's bounds.
				var bounds = new CoreGraphics.CGRect(0, 0, 200, 80);
				using var control = new MauiRefreshView.IndicatorRefreshControl { Frame = bounds };
				using var replacement = new MauiRefreshView.IndicatorRefreshControl();
				using var host = new MauiRefreshIndicatorHost(control);

				try
				{
					host.Attach(indicator, MauiContext, static (_, _, _) => { });
					var count = indicator.ArrangeCount;
					Assert.True(count > 0, "Attaching the indicator did not arrange it.");

					host.Sync();
					Assert.Equal(count, indicator.ArrangeCount);

					var resizedBounds = new CoreGraphics.CGRect(0, 0, bounds.Width, bounds.Height + 10);
					control.Bounds = resizedBounds;
					host.Sync();
					Assert.Equal(resizedBounds, host.Frame);
					Assert.True(indicator.ArrangeCount > count, "Changing the control height did not arrange the indicator.");

					count = indicator.ArrangeCount;
					var indicatorBounds = indicator.Bounds;
					host.InvalidateIndicatorMeasure();
					Assert.True(indicator.ArrangeCount > count, "Invalidating measure with unchanged bounds did not arrange the indicator.");
					Assert.Equal(indicatorBounds, indicator.Bounds);

					count = indicator.ArrangeCount;
					replacement.Frame = resizedBounds;
					Assert.Equal(control.Bounds, replacement.Bounds);
					host.SetRefreshControl(replacement);
					host.Sync();
					Assert.Same(replacement, host.Superview);
					Assert.True(indicator.ArrangeCount > count, "Moving to a replacement control with the same bounds did not arrange the indicator.");
					Assert.Equal(indicatorBounds, indicator.Bounds);
				}
				finally
				{
					host.Detach();
					indicator.Handler?.DisconnectHandler();
				}
			});
		}

		sealed class ArrangeTrackingGrid : Grid
		{
			public int ArrangeCount { get; private set; }

			protected override Size ArrangeOverride(Rect bounds)
			{
				ArrangeCount++;
				return base.ArrangeOverride(bounds);
			}
		}

		[Fact]
		public async Task IndicatorHidesNativeSubviewsAddedAfterAttachment()
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(withIndicator: true);
				await AttachAndRun<LayoutHandler>(new Grid { refreshView }, async _ =>
				{
					await AssertIndicatorShownAsync(refreshView, expected: true);
					var control = ((MauiRefreshView)refreshView.Handler.PlatformView).RefreshControl;
					using var visible = new UIView();
					using var hidden = new UIView { Hidden = true };
					control.AddSubview(visible);
					control.AddSubview(hidden);
					Assert.True(visible.Hidden);
					Assert.True(hidden.Hidden);

					visible.RemoveFromSuperview();
					Assert.False(visible.Hidden);
					control.AddSubview(visible);
					Assert.True(visible.Hidden);

					refreshView.IndicatorTemplate = null;
					Assert.False(visible.Hidden);
					Assert.True(hidden.Hidden);
				});
			});
		}

		[Fact(DisplayName = "Ending a refresh settles to Idle without reporting a pull")]
		public async Task EndingRefreshDoesNotReportPulling()
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(withIndicator: true);
				var layout = new Grid { refreshView };

				await AttachAndRun<LayoutHandler>(layout, async _ =>
				{
					await AssertIndicatorShownAsync(refreshView, expected: true);
					var context = refreshView.IndicatorContext;

					refreshView.IsRefreshing = true;
					await WaitForIndicatorState(refreshView, RefreshIndicatorState.Refreshing, "Refreshing was not reported");
					// Let UIKit finish revealing the refresh control so ending the refresh animates it away.
					await Task.Delay(500);

					var states = new List<RefreshIndicatorState>();
					void OnPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
					{
						if (e.PropertyName == nameof(RefreshIndicatorContext.State))
							states.Add(context.State);
					}

					context.PropertyChanged += OnPropertyChanged;
					try
					{
						refreshView.IsRefreshing = false;
						await WaitForIndicatorState(refreshView, RefreshIndicatorState.Idle, "Idle was not reported after refreshing stopped");
						// The settle animation keeps moving the content after Idle is first reported.
						await Task.Delay(1000);
					}
					finally
					{
						context.PropertyChanged -= OnPropertyChanged;
					}

					Assert.DoesNotContain(RefreshIndicatorState.Pulling, states);
					Assert.DoesNotContain(RefreshIndicatorState.Armed, states);
					Assert.DoesNotContain(RefreshIndicatorState.Completing, states);
					Assert.Equal(RefreshIndicatorState.Idle, context.State);
					Assert.Equal(0d, context.Progress);

					// A later pull is still reported once the content has settled. Set the offset through KVC: the managed
					// setter of a UIScrollView subclass bypasses the KVO notification that UIKit sends during a real pull.
					var scrollView = (UIKit.UIScrollView)((MauiRefreshView)refreshView.Handler.PlatformView).RefreshControl.Superview;
					scrollView.SetValueForKey(Foundation.NSValue.FromCGPoint(new CoreGraphics.CGPoint(0, -scrollView.AdjustedContentInset.Top - 40)), new Foundation.NSString("contentOffset"));
					await WaitForIndicatorState(refreshView, RefreshIndicatorState.Pulling, $"Pulling was not reported after settling: {GetPlatformDiagnostics(refreshView)}");
					Assert.True(context.Progress > 0);
					scrollView.SetValueForKey(Foundation.NSValue.FromCGPoint(new CoreGraphics.CGPoint(0, -scrollView.AdjustedContentInset.Top)), new Foundation.NSString("contentOffset"));
				});
			});
		}

		[Fact]
		public async Task AdjustedInsetChangeReportsProgressWithStationaryOffset()
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(withIndicator: true);
				var scrollHandler = CreateHandler<StationaryOffsetScrollViewHandler>(refreshView.Content);
				await AttachAndRun<LayoutHandler>(new Grid { refreshView }, async _ =>
				{
					await AssertIndicatorShownAsync(refreshView, expected: true);
					var platformView = (MauiRefreshView)refreshView.Handler.PlatformView;
					var scrollView = Assert.IsType<StationaryOffsetScrollView>(scrollHandler.PlatformView);
					Assert.Same(scrollView, platformView.RefreshControl.Superview);
					var context = refreshView.IndicatorContext;
					var originalOffset = scrollView.ContentOffset;
					var top = scrollView.AdjustedContentInset.Top;
					var pullOffset = new CoreGraphics.CGPoint(originalOffset.X, -top - 60);
					using var offsetKey = new Foundation.NSString("contentOffset");

					try
					{
						platformView.RefreshControl.Hidden = false;
						scrollView.SetValueForKey(Foundation.NSValue.FromCGPoint(pullOffset), offsetKey);
						await WaitForIndicatorState(refreshView, RefreshIndicatorState.Pulling, "The initial pull was not reported");
						var progress = context.Progress;

						scrollView.SetAdjustedTopInsetDelta(20);

						Assert.Equal(pullOffset, scrollView.ContentOffset);
						Assert.Equal((double)top + 20, (double)scrollView.AdjustedContentInset.Top, precision: 3);
						Assert.Equal(RefreshIndicatorState.Pulling, context.State);
						Assert.Equal(progress * 2 / 3, context.Progress, precision: 3);

						refreshView.IndicatorTemplate = null;
						Assert.Null(scrollView.RefreshIndicatorInsetObserver);
					}
					finally
					{
						scrollView.SetAdjustedTopInsetDelta(0);
						scrollView.SetValueForKey(Foundation.NSValue.FromCGPoint(originalOffset), offsetKey);
					}
				});
			});
		}

		sealed class StationaryOffsetScrollViewHandler : ScrollViewHandler
		{
			protected override UIScrollView CreatePlatformView() => new StationaryOffsetScrollView();
		}

		sealed class StationaryOffsetScrollView : MauiScrollView
		{
			int _adjustedTopInsetDelta;

			public override UIEdgeInsets AdjustedContentInset
			{
				get
				{
					var inset = base.AdjustedContentInset;
					return new UIEdgeInsets(inset.Top + _adjustedTopInsetDelta, inset.Left, inset.Bottom, inset.Right);
				}
			}

			internal void SetAdjustedTopInsetDelta(int delta)
			{
				// Changing ContentInset in UIKit also moves the offset. Simulate an inset-only notification.
				_adjustedTopInsetDelta = delta;
				AdjustedContentInsetDidChange();
			}
		}

		[Fact(DisplayName = "Changing Content while refresh is disabled attaches to the new scroll view on re-enable")]
		public async Task ChangingContentWhileDisabledAttachesToNewScrollView()
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(false);
				var layout = new Grid { refreshView };

				await AttachAndRun<LayoutHandler>(layout, async _ =>
				{
					var platformView = (MauiRefreshView)refreshView.Handler.PlatformView;
					var firstScrollView = (UIScrollView)refreshView.Content.Handler.PlatformView;
					await AssertEventually(() => platformView.RefreshControl.Superview == firstScrollView);

					refreshView.IsRefreshEnabled = false;
					Assert.Null(platformView.RefreshControl.Superview);
					Assert.Null(firstScrollView.RefreshControl);

					var secondContent = new ScrollView { Content = new VerticalStackLayout { new Label { Text = "Second" } } };
					refreshView.Content = secondContent;
					var secondScrollView = (UIScrollView)secondContent.Handler.PlatformView;

					refreshView.IsRefreshEnabled = true;
					await AssertEventually(() => platformView.RefreshControl.Superview == secondScrollView, message: "The refresh control was not attached to the new scroll view");
					Assert.Same(platformView.RefreshControl, secondScrollView.RefreshControl);
					Assert.Null(firstScrollView.RefreshControl);

					platformView.RefreshControl.SendActionForControlEvents(UIControlEvent.ValueChanged);
					Assert.True(refreshView.IsRefreshing);
					refreshView.IsRefreshing = false;
				});
			});
		}

		[Fact(DisplayName = "Changing Content while refresh is disabled keeps refresh controls RefreshView does not own")]
		public async Task ChangingContentWhileDisabledKeepsForeignRefreshControl()
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(false);
				var layout = new Grid { refreshView };

				await AttachAndRun<LayoutHandler>(layout, async _ =>
				{
					var platformView = (MauiRefreshView)refreshView.Handler.PlatformView;
					var firstScrollView = (UIScrollView)refreshView.Content.Handler.PlatformView;
					await AssertEventually(() => platformView.RefreshControl.Superview == firstScrollView);

					refreshView.IsRefreshEnabled = false;

					var secondContent = new ScrollView { Content = new VerticalStackLayout { new Label { Text = "Second" } } };
					refreshView.Content = secondContent;
					var secondScrollView = (UIScrollView)secondContent.Handler.PlatformView;
					var foreignControl = new UIRefreshControl();
					secondScrollView.RefreshControl = foreignControl;

					refreshView.Content = new ScrollView { Content = new VerticalStackLayout { new Label { Text = "Third" } } };

					Assert.Same(foreignControl, secondScrollView.RefreshControl);
				});
			});
		}
	}
}
