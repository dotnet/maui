using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Reflection;
using System.Threading.Tasks;
using Android.Views;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Gesture)]
	public class GestureTests : ControlsHandlerTestBase
	{
		[Fact]
		public async Task SwipeOnScrollViewChildRaisesParentSwipeWithoutInterruptingScroll()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Grid, LayoutHandler>();
					handlers.AddHandler<ScrollView, ScrollViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var scrollView = new ScrollView
			{
				WidthRequest = 200,
				HorizontalOptions = LayoutOptions.Start,
				Content = new Label { Text = "Scroll content", HeightRequest = 1000 },
			};
			var layout = new Grid { WidthRequest = 300, HeightRequest = 300, Children = { scrollView } };
			var swipeCount = 0;
			var childSwipeCount = 0;
			var swipe = new SwipeGestureRecognizer { Direction = SwipeDirection.Up };
			swipe.Swiped += (_, _) => swipeCount++;
			layout.GestureRecognizers.Add(swipe);
			var childSwipe = new SwipeGestureRecognizer { Direction = SwipeDirection.Up };
			childSwipe.Swiped += (_, _) => childSwipeCount++;

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var (platformLayout, x, y) = await GetDispatchTarget(layout);
				var nativeLayout = Assert.IsType<LayoutViewGroup>(platformLayout);
				Assert.NotNull(nativeLayout.ChildTouch);
				var endY = y - platformLayout.Context.ToPixels(125);
				long downTime = global::Android.OS.SystemClock.UptimeMillis();
				DispatchTouchEvent(platformLayout, downTime, downTime, MotionEventActions.Down, x, y);
				DispatchTouchEvent(platformLayout, downTime, downTime + 40, MotionEventActions.Move, x, endY);
				DispatchTouchEvent(platformLayout, downTime, downTime + 80, MotionEventActions.Up, x, endY);

				Assert.Equal(1, swipeCount);
				Assert.True(scrollView.ScrollY > 0);

				scrollView.GestureRecognizers.Add(childSwipe);
				downTime = global::Android.OS.SystemClock.UptimeMillis();
				DispatchTouchEvent(platformLayout, downTime, downTime, MotionEventActions.Down, x, y);
				DispatchTouchEvent(platformLayout, downTime, downTime + 40, MotionEventActions.Move, x, endY);
				DispatchTouchEvent(platformLayout, downTime, downTime + 80, MotionEventActions.Up, x, endY);
				Assert.Equal(1, swipeCount);
				Assert.Equal(1, childSwipeCount);

				var parentX = platformLayout.Width - 10f;
				downTime = global::Android.OS.SystemClock.UptimeMillis();
				DispatchTouchEvent(platformLayout, downTime, downTime, MotionEventActions.Down, parentX, y);
				DispatchTouchEvent(platformLayout, downTime, downTime + 40, MotionEventActions.Move, parentX, endY);
				DispatchTouchEvent(platformLayout, downTime, downTime + 80, MotionEventActions.Up, parentX, endY);
				Assert.Equal(2, swipeCount);
				Assert.Equal(1, childSwipeCount);

				layout.GestureRecognizers.Remove(swipe);
				Assert.Null(nativeLayout.ChildTouch);
			});
		}

		[Fact]
		public async Task SwipeOnScrollViewChildDoesNotCarryOverToParentPan()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Grid, LayoutHandler>();
					handlers.AddHandler<ScrollView, ScrollViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var scrollView = new ScrollView
			{
				WidthRequest = 120,
				HorizontalOptions = LayoutOptions.Start,
				Content = new Label { Text = "Scroll content", HeightRequest = 1000 },
			};
			var layout = new Grid { WidthRequest = 300, HeightRequest = 300, Children = { scrollView } };
			var swipeCount = 0;
			var swipe = new SwipeGestureRecognizer { Direction = SwipeDirection.Up, Threshold = 40 };
			swipe.Swiped += (_, _) => swipeCount++;
			layout.GestureRecognizers.Add(swipe);
			var panCompleted = false;
			var pan = new PanGestureRecognizer();
			pan.PanUpdated += (_, e) => panCompleted |= e.StatusType == GestureStatus.Completed;
			layout.GestureRecognizers.Add(pan);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var (platformLayout, x, y) = await GetDispatchTarget(layout);
				var distance = platformLayout.Context.ToPixels(70);
				var downTime = global::Android.OS.SystemClock.UptimeMillis();
				DispatchTouchEvent(platformLayout, downTime, downTime, MotionEventActions.Down, x, y);
				DispatchTouchEvent(platformLayout, downTime, downTime + 40, MotionEventActions.Move, x, y - distance);
				DispatchTouchEvent(platformLayout, downTime, downTime + 80, MotionEventActions.Up, x, y - distance);

				Assert.True(scrollView.ScrollY > 0);
				Assert.Equal(1, swipeCount);
				Assert.False(panCompleted);

				var parentX = platformLayout.Width - platformLayout.Context.ToPixels(20);
				downTime += 100;
				DispatchTouchEvent(platformLayout, downTime, downTime, MotionEventActions.Down, parentX, y);
				DispatchTouchEvent(platformLayout, downTime, downTime + 40, MotionEventActions.Move, parentX - distance, y);
				DispatchTouchEvent(platformLayout, downTime, downTime + 80, MotionEventActions.Up, parentX - distance, y);

				Assert.True(panCompleted);
				Assert.Equal(1, swipeCount);

				panCompleted = false;
				downTime += 100;
				DispatchTouchEvent(platformLayout, downTime, downTime, MotionEventActions.Down, parentX, y);
				DispatchTouchEvent(platformLayout, downTime, downTime + 40, MotionEventActions.Move, parentX, y - distance);
				DispatchTouchEvent(platformLayout, downTime, downTime + 80, MotionEventActions.Up, parentX, y - distance);

				Assert.True(panCompleted);
				Assert.Equal(1, swipeCount);
			});
		}

		[Fact]
		public async Task SwipeRaisesOnlyTheInnermostMatchingRecognizer()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Grid, LayoutHandler>();
					handlers.AddHandler<Image, ImageHandler>();
				});
			});

			var child = new Image();
			var inner = new Grid { Children = { child } };
			var outer = new Grid { WidthRequest = 250, HeightRequest = 150, Children = { inner } };
			int childSwipes = 0, innerSwipes = 0, outerSwipes = 0;
			var childSwipe = new SwipeGestureRecognizer { Direction = SwipeDirection.Right, Threshold = 30 };
			var innerSwipe = new SwipeGestureRecognizer { Direction = SwipeDirection.Right, Threshold = 30 };
			var outerSwipe = new SwipeGestureRecognizer { Direction = SwipeDirection.Right, Threshold = 30 };
			childSwipe.Swiped += (_, _) => childSwipes++;
			innerSwipe.Swiped += (_, _) => innerSwipes++;
			outerSwipe.Swiped += (_, _) => outerSwipes++;
			child.GestureRecognizers.Add(childSwipe);
			inner.GestureRecognizers.Add(innerSwipe);
			outer.GestureRecognizers.Add(outerSwipe);

			await CreateHandlerAndAddToWindow<LayoutHandler>(outer, async handler =>
			{
				var (platformLayout, x, y) = await GetDispatchTarget(outer);
				var endX = x + platformLayout.Context.ToPixels(60);
				long downTime = global::Android.OS.SystemClock.UptimeMillis();

				DispatchTouchEvent(platformLayout, downTime, downTime, MotionEventActions.Down, x, y);
				DispatchTouchEvent(platformLayout, downTime, downTime + 40, MotionEventActions.Move, endX, y);
				DispatchTouchEvent(platformLayout, downTime, downTime + 80, MotionEventActions.Up, endX, y);
				Assert.Equal((1, 0, 0), (childSwipes, innerSwipes, outerSwipes));

				childSwipe.Direction = SwipeDirection.Left;
				downTime += 100;
				DispatchTouchEvent(platformLayout, downTime, downTime, MotionEventActions.Down, x, y);
				DispatchTouchEvent(platformLayout, downTime, downTime + 40, MotionEventActions.Move, endX, y);
				DispatchTouchEvent(platformLayout, downTime, downTime + 80, MotionEventActions.Up, endX, y);
				Assert.Equal((1, 1, 0), (childSwipes, innerSwipes, outerSwipes));
			});
		}

		[Fact]
		public async Task TwoStationaryFingersOnScrollViewDoNotRaiseParentSwipe()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Grid, LayoutHandler>();
					handlers.AddHandler<ScrollView, ScrollViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var scrollView = new ScrollView { Content = new Label { Text = "Touch target", HeightRequest = 1000 } };
			var layout = new Grid { WidthRequest = 300, HeightRequest = 300, Children = { scrollView } };
			var swipeCount = 0;
			var swipe = new SwipeGestureRecognizer { Direction = SwipeDirection.Right };
			swipe.Swiped += (_, _) => swipeCount++;
			layout.GestureRecognizers.Add(swipe);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var (platformLayout, x, y) = await GetDispatchTarget(layout);
				var childTouch = Assert.IsType<LayoutViewGroup>(platformLayout).ChildTouch;
				Assert.NotNull(childTouch);
				var halfDistance = platformLayout.Context.ToPixels(65);
				var secondX = x + halfDistance;
				x -= halfDistance;
				var downTime = global::Android.OS.SystemClock.UptimeMillis();

				using (var down = MotionEvent.Obtain(downTime, downTime, MotionEventActions.Down, x, y, 0))
					childTouch(down);
				using (var pointerDown = CreateMultiPointerEvent(downTime, downTime + 20,
					(MotionEventActions)((int)MotionEventActions.PointerDown | (1 << 8)), x, secondX, y))
					childTouch(pointerDown);
				using (var pointerUp = CreateMultiPointerEvent(downTime, downTime + 40,
					MotionEventActions.PointerUp, x, secondX, y))
					childTouch(pointerUp);
				using (var up = MotionEvent.Obtain(downTime, downTime + 60, MotionEventActions.Up, secondX, y, 0))
					childTouch(up);

				Assert.Equal(0, swipeCount);

				downTime += 100;
				using (var down = MotionEvent.Obtain(downTime, downTime, MotionEventActions.Down, x, y, 0))
					childTouch(down);
				using (var move = MotionEvent.Obtain(downTime, downTime + 20, MotionEventActions.Move, secondX, y, 0))
					childTouch(move);
				using (var up = MotionEvent.Obtain(downTime, downTime + 40, MotionEventActions.Up, secondX, y, 0))
					childTouch(up);
				Assert.Equal(1, swipeCount);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task ReplacingParentSwipeRecognizerRequiresNewTouchSequence(bool addAfterAttach, bool removeAndAdd)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Grid, LayoutHandler>();
					handlers.AddHandler<ScrollView, ScrollViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var scrollView = new ScrollView { Content = new Label { Text = "Touch target", HeightRequest = 1000 } };
			var layout = new Grid { WidthRequest = 300, HeightRequest = 300, Children = { scrollView } };
			var initial = new SwipeGestureRecognizer { Direction = SwipeDirection.Up, Threshold = 10 };
			if (!addAfterAttach)
				layout.GestureRecognizers.Add(initial);

			var replacement = new SwipeGestureRecognizer { Direction = SwipeDirection.Up, Threshold = 10 };
			var swipeCount = 0;
			replacement.Swiped += (_, _) => swipeCount++;

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var (platformLayout, x, y) = await GetDispatchTarget(layout);
				var endY = y - platformLayout.Context.ToPixels(50);
				if (addAfterAttach)
					layout.GestureRecognizers.Add(initial);

				long downTime = global::Android.OS.SystemClock.UptimeMillis();
				DispatchTouchEvent(platformLayout, downTime, downTime, MotionEventActions.Down, x, y);
				DispatchTouchEvent(platformLayout, downTime, downTime + 40, MotionEventActions.Move, x, endY);
				if (removeAndAdd)
				{
					layout.GestureRecognizers.Remove(initial);
					layout.GestureRecognizers.Add(replacement);
				}
				else
				{
					layout.GestureRecognizers[0] = replacement;
				}
				DispatchTouchEvent(platformLayout, downTime, downTime + 80, MotionEventActions.Up, x, endY);
				Assert.Equal(0, swipeCount);

				downTime += 100;
				DispatchTouchEvent(platformLayout, downTime, downTime, MotionEventActions.Down, x, y);
				DispatchTouchEvent(platformLayout, downTime, downTime + 40, MotionEventActions.Move, x, endY);
				DispatchTouchEvent(platformLayout, downTime, downTime + 80, MotionEventActions.Up, x, endY);
				Assert.Equal(1, swipeCount);
			});
		}

		[Fact(DisplayName = "Removing The View When A Pan Starts Does Not Throw")]
		public async Task RemovingViewWhenPanStartsDoesNotThrow()
		{
			// https://github.com/dotnet/maui/issues/38065
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<BoxView, BoxViewHandler>();
					handlers.AddHandler<Grid, LayoutHandler>();
				});
			});

			var boxView = new BoxView { WidthRequest = 100, HeightRequest = 100, Color = Colors.Red };
			var layout = new Grid { boxView };
			var statuses = new List<GestureStatus>();

			var panGesture = new PanGestureRecognizer();
			panGesture.PanUpdated += (sender, e) =>
			{
				statuses.Add(e.StatusType);

				// Removing the view disconnects its gestures while the pan is being handled
				if (e.StatusType == GestureStatus.Started)
					layout.Remove(boxView);
			};
			boxView.GestureRecognizers.Add(panGesture);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var platformView = boxView.ToPlatform();
				await platformView.WaitForLayoutOrNonZeroSize();

				// Drag further than the touch slop so the pan starts
				long downTime = global::Android.OS.SystemClock.UptimeMillis();
				DispatchTouchEvent(platformView, downTime, downTime, MotionEventActions.Down, 50, 50);
				DispatchTouchEvent(platformView, downTime, downTime + 16, MotionEventActions.Move, 50, 250);
				DispatchTouchEvent(platformView, downTime, downTime + 32, MotionEventActions.Up, 50, 250);

				Assert.Contains(GestureStatus.Started, statuses);
				Assert.Null(boxView.Parent);
			});
		}

		[Fact]
		public async Task InputTransparentLayoutPassesTapsToParent()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<Grid, LayoutHandler>());
			});

			var child = new Grid { InputTransparent = true };
			var layout = new Grid { WidthRequest = 100, HeightRequest = 100, Children = { child } };
			var parentTaps = 0;
			var childTaps = 0;
			layout.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => parentTaps++) });
			child.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => childTaps++) });

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var platformChild = child.ToPlatform();

				// Tap counts alone do not exercise Android's native clickable fallback.
				Assert.False(platformChild.ContextClickable);
				await AssertTapCounts(1, 0);

				child.InputTransparent = false;
				Assert.True(platformChild.ContextClickable);
				await AssertTapCounts(1, 1);

				child.InputTransparent = true;
				Assert.False(platformChild.ContextClickable);
				await AssertTapCounts(2, 1);

				async Task AssertTapCounts(int expectedParentTaps, int expectedChildTaps)
				{
					var (platformLayout, x, y) = await GetDispatchTarget(layout);
					long downTime = global::Android.OS.SystemClock.UptimeMillis();
					DispatchTouchEvent(platformLayout, downTime, downTime, MotionEventActions.Down, x, y);
					DispatchTouchEvent(platformLayout, downTime, downTime + 50, MotionEventActions.Up, x, y);

					Assert.Equal(expectedParentTaps, parentTaps);
					Assert.Equal(expectedChildTaps, childTaps);
				}
			});
		}

		[Fact(DisplayName = "Quick Tap Does Not Raise LongPressed When It Is The Only Gesture")]
		public async Task QuickTapDoesNotRaiseLongPressedWhenItIsTheOnlyGesture()
		{
			// https://github.com/dotnet/maui/issues/40180
			var (layout, longPressedCounts) = CreateLongPressOnlyLayout();

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var (platformLayout, x, y) = await GetDispatchTarget(layout);

				// Dispatch through the parent so touch target selection works like a real tap:
				// if the child does not consume ACTION_DOWN, it never receives ACTION_UP and the
				// GestureDetector's pending LONG_PRESS message is never cancelled
				long downTime = global::Android.OS.SystemClock.UptimeMillis();
				DispatchTouchEvent(platformLayout, downTime, downTime, MotionEventActions.Down, x, y);
				DispatchTouchEvent(platformLayout, downTime, downTime + 50, MotionEventActions.Up, x, y);

				// Give the pending LONG_PRESS message time to fire if it was not cancelled
				await Task.Delay(ViewConfiguration.LongPressTimeout + 500);

				Assert.Equal(0, longPressedCounts[0]);
			});
		}

		[Fact(DisplayName = "Holding Past The Timeout Raises LongPressed When It Is The Only Gesture")]
		public async Task HoldingPastTimeoutRaisesLongPressedWhenItIsTheOnlyGesture()
		{
			var (layout, longPressedCounts) = CreateLongPressOnlyLayout();

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var (platformLayout, x, y) = await GetDispatchTarget(layout);

				long downTime = global::Android.OS.SystemClock.UptimeMillis();
				DispatchTouchEvent(platformLayout, downTime, downTime, MotionEventActions.Down, x, y);

				await Task.Delay(ViewConfiguration.LongPressTimeout + 500);

				DispatchTouchEvent(platformLayout, downTime, global::Android.OS.SystemClock.UptimeMillis(), MotionEventActions.Up, x, y);

				Assert.Equal(1, longPressedCounts[0]);
			});
		}

		[Fact(DisplayName = "Quick Tap On A Button Raises Clicked When A Long Press Is The Only Gesture")]
		public async Task QuickTapOnButtonRaisesClickedWhenLongPressIsTheOnlyGesture()
		{
			var (layout, longPressedCounts, clickedCounts) = CreateLongPressOnlyButtonLayout();

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var (platformLayout, x, y) = await GetDispatchTarget(layout);

				long downTime = global::Android.OS.SystemClock.UptimeMillis();
				DispatchTouchEvent(platformLayout, downTime, downTime, MotionEventActions.Down, x, y);
				DispatchTouchEvent(platformLayout, downTime, downTime + 50, MotionEventActions.Up, x, y);

				// The native click can be posted to the UI thread, and a LONG_PRESS message
				// that was not cancelled would fire within this delay
				await Task.Delay(ViewConfiguration.LongPressTimeout + 500);

				Assert.Equal(1, clickedCounts[0]);
				Assert.Equal(0, longPressedCounts[0]);
			});
		}

		[Fact(DisplayName = "Holding A Button Past The Timeout Raises LongPressed")]
		public async Task HoldingButtonPastTimeoutRaisesLongPressed()
		{
			var (layout, longPressedCounts, _) = CreateLongPressOnlyButtonLayout();

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var (platformLayout, x, y) = await GetDispatchTarget(layout);

				long downTime = global::Android.OS.SystemClock.UptimeMillis();
				DispatchTouchEvent(platformLayout, downTime, downTime, MotionEventActions.Down, x, y);

				await Task.Delay(ViewConfiguration.LongPressTimeout + 500);

				DispatchTouchEvent(platformLayout, downTime, global::Android.OS.SystemClock.UptimeMillis(), MotionEventActions.Up, x, y);

				Assert.Equal(1, longPressedCounts[0]);
			});
		}

		[Theory]
		[InlineData(false, 0)]
		[InlineData(true, 1)]
		public async Task DisabledButtonTouchFollowsCompatibilitySwitch(bool passThrough, int expectedParentTaps)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Button, ButtonHandler>();
					handlers.AddHandler<Grid, LayoutHandler>();
				});
			});

			bool canExecute = true;
			int commandCount = 0;
			int clickedCount = 0;
			int parentTapCount = 0;
			var button = new Button
			{
				Text = "child",
				WidthRequest = 150,
				HeightRequest = 100,
				HorizontalOptions = LayoutOptions.Start
			};
			var command = new Command(() =>
			{
				commandCount++;
				canExecute = false;
				((Command)button.Command).ChangeCanExecute();
			}, () => canExecute);
			button.Command = command;
			button.Clicked += (sender, e) => clickedCount++;

			var layout = new Grid { HeightRequest = 200, BackgroundColor = Colors.Purple, Children = { button } };
			var parentTap = new TapGestureRecognizer();
			parentTap.Tapped += (sender, e) => parentTapCount++;
			layout.GestureRecognizers.Add(parentTap);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var (platformLayout, x, y) = await GetDispatchTarget(layout);
				var platformButton = button.ToPlatform();
				Assert.True(platformButton.Width > 0 && platformButton.Height > 0);
				Assert.True(platformButton.Enabled);

				await TapChild();
				Assert.Equal(1, commandCount);
				Assert.Equal(1, clickedCount);
				Assert.Equal(0, parentTapCount);

				Assert.False(button.IsEnabled);
				Assert.False(platformButton.Enabled);

				await TapChild();
				Assert.Equal(expectedParentTaps, parentTapCount);
				Assert.Equal(1, commandCount);
				Assert.Equal(1, clickedCount);

				canExecute = true;
				command.ChangeCanExecute();
				Assert.True(button.IsEnabled);
				Assert.True(platformButton.Enabled);

				await TapChild();
				Assert.Equal(2, commandCount);
				Assert.Equal(2, clickedCount);
				Assert.Equal(expectedParentTaps, parentTapCount);

				canExecute = true;
				command.ChangeCanExecute();
				button.IsEnabled = false;
				Assert.False(platformButton.Enabled);

				await TapChild();
				Assert.Equal(2 * expectedParentTaps, parentTapCount);
				Assert.Equal(2, commandCount);
				Assert.Equal(2, clickedCount);

				async Task TapChild()
				{
					const string switchName = MauiMaterialButton.PassDisabledTouchesToParentSwitch;
					AppContext.TryGetSwitch(switchName, out var previousValue);
					AppContext.SetSwitch(switchName, passThrough);
					try
					{
						long downTime = global::Android.OS.SystemClock.UptimeMillis();
						DispatchTouchEvent(platformLayout, downTime, downTime, MotionEventActions.Down, x, y);
						DispatchTouchEvent(platformLayout, downTime, downTime + 50, MotionEventActions.Up, x, y);
					}
					finally
					{
						// Restore the process-wide switch before yielding the UI thread.
						AppContext.SetSwitch(switchName, previousValue);
					}

					// Allow posted native clicks to run and separate successive taps.
					await Task.Delay(ViewConfiguration.LongPressTimeout + 500);
				}
			});
		}

		[Theory(DisplayName = "A Long Press Suppresses Only The Click From Its Release")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LongPressSuppressesOnlyReleaseClick(bool removeRecognizerBeforeRelease)
		{
			var (layout, longPressedCounts, clickedCounts) = CreateLongPressOnlyButtonLayout();

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var (platformLayout, x, y) = await GetDispatchTarget(layout);

				long downTime = global::Android.OS.SystemClock.UptimeMillis();
				DispatchTouchEvent(platformLayout, downTime, downTime, MotionEventActions.Down, x, y);

				await Task.Delay(ViewConfiguration.LongPressTimeout + 500);

				Assert.Equal(1, longPressedCounts[0]);

				if (removeRecognizerBeforeRelease)
				{
					Assert.IsType<Button>(layout[0]).GestureRecognizers.Clear();
				}

				DispatchTouchEvent(platformLayout, downTime, global::Android.OS.SystemClock.UptimeMillis(), MotionEventActions.Up, x, y);

				// The native Button can post its click callback instead of invoking it during ACTION_UP.
				await Task.Yield();

				Assert.Equal(0, clickedCounts[0]);

				long tapDownTime = global::Android.OS.SystemClock.UptimeMillis();
				DispatchTouchEvent(platformLayout, tapDownTime, tapDownTime, MotionEventActions.Down, x, y);
				DispatchTouchEvent(platformLayout, tapDownTime, tapDownTime + 50, MotionEventActions.Up, x, y);

				await Task.Yield();

				Assert.Equal(1, clickedCounts[0]);
			});
		}

		(Grid Layout, int[] LongPressedCounts, int[] ClickedCounts) CreateLongPressOnlyButtonLayout()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Button, ButtonHandler>();
					handlers.AddHandler<Grid, LayoutHandler>();
				});
			});

			var button = new Button { Text = "tap or hold", WidthRequest = 100, HeightRequest = 100 };
			var layout = new Grid { button };
			var longPressedCounts = new int[1];
			var clickedCounts = new int[1];

			var longPress = new LongPressGestureRecognizer();
			longPress.LongPressed += (sender, e) => longPressedCounts[0]++;
			button.GestureRecognizers.Add(longPress);
			button.Clicked += (sender, e) => clickedCounts[0]++;

			return (layout, longPressedCounts, clickedCounts);
		}

		(Grid Layout, int[] LongPressedCounts) CreateLongPressOnlyLayout()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Label, LabelHandler>();
					handlers.AddHandler<Grid, LayoutHandler>();
				});
			});

			var label = new Label { Text = "tap or hold", WidthRequest = 100, HeightRequest = 100 };
			var layout = new Grid { label };
			var longPressedCounts = new int[1];

			var longPress = new LongPressGestureRecognizer();
			longPress.LongPressed += (sender, e) => longPressedCounts[0]++;
			label.GestureRecognizers.Add(longPress);

			return (layout, longPressedCounts);
		}

		[Fact(DisplayName = "Attached Views Only Create The Gesture Handlers They Need")]
		public async Task AttachedViewsOnlyCreateNeededGestureHandlers()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<BoxView, BoxViewHandler>();
					handlers.AddHandler<Grid, LayoutHandler>();
				});
			});

			var plainView = new BoxView();
			var tapView = new BoxView { GestureRecognizers = { new TapGestureRecognizer() } };
			var layout = new Grid { plainView, tapView };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, handler =>
			{
				Assert.True(plainView.ToPlatform().IsAttachedToWindow);
				Assert.True(tapView.ToPlatform().IsAttachedToWindow);

				var gestureManagerField = typeof(Controls.View).GetField("_gestureManager", BindingFlags.Instance | BindingFlags.NonPublic);
				Assert.NotNull(gestureManagerField);
				var plainGestures = (GestureManager)gestureManagerField.GetValue(plainView);
				Assert.Null(plainGestures?.GesturePlatformManager);

				var tapGestures = Assert.IsType<GestureManager>(gestureManagerField.GetValue(tapView));
				var platformManager = Assert.IsType<GesturePlatformManager>(tapGestures.GesturePlatformManager);
				var dropHandlerField = typeof(GesturePlatformManager).GetField("_dragAndDropGestureHandler", BindingFlags.Instance | BindingFlags.NonPublic);
				var pointerHandlerField = typeof(GesturePlatformManager).GetField("_pointerGestureHandler", BindingFlags.Instance | BindingFlags.NonPublic);

				Assert.False(Assert.IsType<Lazy<DragAndDropGestureHandler>>(dropHandlerField?.GetValue(platformManager)).IsValueCreated);
				Assert.False(Assert.IsType<Lazy<PointerGestureHandler>>(pointerHandlerField?.GetValue(platformManager)).IsValueCreated);
			});
		}

		[Fact(DisplayName = "Tap Gesture Added After The Handler Connects Is Handled")]
		public async Task TapGestureAddedAfterConnectIsHandled()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<BoxView, BoxViewHandler>();
					handlers.AddHandler<Grid, LayoutHandler>();
				});
			});

			var boxView = new BoxView { WidthRequest = 100, HeightRequest = 100, Color = Colors.Red };
			var layout = new Grid { boxView };
			var taps = 0;

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var platformView = boxView.ToPlatform();
				await platformView.WaitForLayoutOrNonZeroSize();

				var tapGesture = new TapGestureRecognizer();
				tapGesture.Tapped += (sender, e) => taps++;
				var composite = (INotifyCollectionChanged)((IGestureController)boxView).CompositeGestureRecognizers;
				platformView.ContextClickable = false;
				bool? contextClickableOnRemoval = null;
				composite.CollectionChanged += (_, args) =>
				{
					if (args.Action == NotifyCollectionChangedAction.Remove)
						contextClickableOnRemoval = platformView.ContextClickable;
				};
				boxView.GestureRecognizers.Add(tapGesture);

				Assert.True(platformView.Focusable);
				Assert.True(platformView.ContextClickable);

				long downTime = global::Android.OS.SystemClock.UptimeMillis();
				DispatchTouchEvent(platformView, downTime, downTime, MotionEventActions.Down, 50, 50);
				DispatchTouchEvent(platformView, downTime, downTime + 50, MotionEventActions.Up, 50, 50);

				await AssertHelpers.AssertEventually(() => taps == 1);

				boxView.GestureRecognizers.Remove(tapGesture);
				Assert.Equal(false, contextClickableOnRemoval);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task GraphicsViewGesturesDoNotSuppressInteractions(bool withShadow, bool laterTouchSubscriberDeclines)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<GraphicsView, GraphicsViewHandler>()));

			var graphicsView = new GraphicsView
			{
				WidthRequest = 160,
				HeightRequest = 160,
				Shadow = withShadow ? new Shadow { Brush = Brush.Black } : null,
			};
			var interactions = new List<string>();
			var tapPositions = new List<Point?>();
			var pointerMoves = 0;
			var tap = new TapGestureRecognizer();
			var pointer = new PointerGestureRecognizer();
			tap.Tapped += (_, e) => tapPositions.Add(e.GetPosition(graphicsView));
			pointer.PointerMoved += (_, _) => pointerMoves++;
			graphicsView.GestureRecognizers.Add(tap);
			graphicsView.GestureRecognizers.Add(pointer);
			graphicsView.StartInteraction += (_, _) => interactions.Add("Start");
			graphicsView.DragInteraction += (_, _) => interactions.Add("Drag");
			graphicsView.EndInteraction += (_, _) => interactions.Add("End");

			await CreateHandlerAndAddToWindow<GraphicsViewHandler>(graphicsView, async handler =>
			{
				var target = graphicsView.ToPlatform();
				await handler.PlatformView.WaitForLayoutOrNonZeroSize();
				if (laterTouchSubscriberDeclines)
					handler.PlatformView.Touch += (_, e) => e.Handled = false;

				float x = target.Width / 4f;
				float y = target.Height / 2f;
				float dragEndX = target.Width * 3 / 4f;
				long downTime = global::Android.OS.SystemClock.UptimeMillis();

				DispatchTouchEvent(target, downTime, downTime, MotionEventActions.Down, x, y);
				DispatchTouchEvent(target, downTime, downTime + 50, MotionEventActions.Up, x, y);
				Assert.Equal(new[] { "Start", "End" }, interactions);
				await AssertHelpers.AssertEventually(() => tapPositions.Count == 1);
				Assert.NotNull(tapPositions[0]);

				interactions.Clear();
				downTime = global::Android.OS.SystemClock.UptimeMillis();
				DispatchTouchEvent(target, downTime, downTime, MotionEventActions.Down, x, y);
				DispatchTouchEvent(target, downTime, downTime + 40, MotionEventActions.Move, dragEndX, y);
				DispatchTouchEvent(target, downTime, downTime + 80, MotionEventActions.Up, dragEndX, y);

				Assert.Equal(new[] { "Start", "Drag", "End" }, interactions);
				Assert.Equal(1, pointerMoves);
				Assert.Single(tapPositions);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GraphicsViewInteractionEndsWhenTapDisablesView(bool withShadow)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<GraphicsView, GraphicsViewHandler>()));

			var tap = new TapGestureRecognizer();
			var graphicsView = new GraphicsView
			{
				WidthRequest = 160,
				HeightRequest = 160,
				Shadow = withShadow ? new Shadow { Brush = Brush.Black } : null,
				GestureRecognizers = { tap },
			};
			var interactions = new List<string>();
			graphicsView.StartInteraction += (_, _) => interactions.Add("Start");
			graphicsView.EndInteraction += (_, _) => interactions.Add("End");
			tap.Tapped += (_, _) => graphicsView.IsEnabled = false;

			await CreateHandlerAndAddToWindow<GraphicsViewHandler>(graphicsView, async handler =>
			{
				var target = graphicsView.ToPlatform();
				await handler.PlatformView.WaitForLayoutOrNonZeroSize();
				float x = target.Width / 2f;
				float y = target.Height / 2f;
				long downTime = global::Android.OS.SystemClock.UptimeMillis();

				DispatchTouchEvent(target, downTime, downTime, MotionEventActions.Down, x, y);
				DispatchTouchEvent(target, downTime, downTime + 50, MotionEventActions.Up, x, y);

				Assert.False(graphicsView.IsEnabled);
				Assert.Equal(new[] { "Start", "End" }, interactions);

				downTime += 500;
				DispatchTouchEvent(target, downTime, downTime, MotionEventActions.Down, x, y);
				DispatchTouchEvent(target, downTime, downTime + 50, MotionEventActions.Up, x, y);
				Assert.Equal(new[] { "Start", "End" }, interactions);
			});
		}

		[Theory]
		[InlineData(MotionEventActions.Up)]
		[InlineData(MotionEventActions.Cancel)]
		public async Task GraphicsViewIgnoresTerminalTouchWhenDisabledBeforeDispatch(MotionEventActions terminalAction)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<GraphicsView, GraphicsViewHandler>()));

			var graphicsView = new GraphicsView { WidthRequest = 160, HeightRequest = 160 };
			var interactions = new List<string>();
			graphicsView.StartInteraction += (_, _) => interactions.Add("Start");
			graphicsView.EndInteraction += (_, _) => interactions.Add("End");
			graphicsView.CancelInteraction += (_, _) => interactions.Add("Cancel");

			await CreateHandlerAndAddToWindow<GraphicsViewHandler>(graphicsView, async handler =>
			{
				var target = handler.PlatformView;
				await target.WaitForLayoutOrNonZeroSize();
				float x = target.Width / 2f;
				float y = target.Height / 2f;
				long downTime = global::Android.OS.SystemClock.UptimeMillis();

				DispatchTouchEvent(target, downTime, downTime, MotionEventActions.Down, x, y);
				graphicsView.IsEnabled = false;
				Assert.False(target.Enabled);
				DispatchTouchEvent(target, downTime, downTime + 50, terminalAction, x, y);

				Assert.Equal(new[] { "Start" }, interactions);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GraphicsViewIgnoresReleaseWhenNativeTouchListenerDisablesView(bool withTapRecognizer)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<GraphicsView, GraphicsViewHandler>()));

			var graphicsView = new GraphicsView { WidthRequest = 160, HeightRequest = 160 };
			if (withTapRecognizer)
				graphicsView.GestureRecognizers.Add(new TapGestureRecognizer());

			var interactions = new List<string>();
			graphicsView.StartInteraction += (_, _) => interactions.Add("Start");
			graphicsView.EndInteraction += (_, _) => interactions.Add("End");
			graphicsView.CancelInteraction += (_, _) => interactions.Add("Cancel");

			await CreateHandlerAndAddToWindow<GraphicsViewHandler>(graphicsView, async handler =>
			{
				var target = handler.PlatformView;
				await target.WaitForLayoutOrNonZeroSize();
				float x = target.Width / 2f;
				float y = target.Height / 2f;
				long downTime = global::Android.OS.SystemClock.UptimeMillis();

				target.Touch += DisableOnUp;
				try
				{
					DispatchTouchEvent(target, downTime, downTime, MotionEventActions.Down, x, y);
					DispatchTouchEvent(target, downTime, downTime + 50, MotionEventActions.Up, x, y);
				}
				finally
				{
					target.Touch -= DisableOnUp;
				}

				Assert.False(graphicsView.IsEnabled);
				Assert.Equal(new[] { "Start" }, interactions);
			});

			void DisableOnUp(object sender, global::Android.Views.View.TouchEventArgs e)
			{
				if (e.Event?.ActionMasked == MotionEventActions.Up)
					graphicsView.IsEnabled = false;
				e.Handled = false;
			}
		}

		[Theory]
		[InlineData(false, null)]
		[InlineData(true, null)]
		[InlineData(false, MotionEventActions.Up)]
		[InlineData(false, MotionEventActions.Move)]
		public async Task GraphicsViewDisconnectOutsideGestureDoesNotCancelInteraction(bool disableBeforeDisconnect, MotionEventActions? disconnectDuringTouch)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<GraphicsView, GraphicsViewHandler>()));

			var graphicsView = new GraphicsView { WidthRequest = 160, HeightRequest = 160 };
			var interactions = new List<string>();
			graphicsView.StartInteraction += (_, _) => interactions.Add("Start");
			graphicsView.EndInteraction += (_, _) => interactions.Add("End");
			graphicsView.CancelInteraction += (_, _) => interactions.Add("Cancel");

			await CreateHandlerAndAddToWindow<GraphicsViewHandler>(graphicsView, async handler =>
			{
				var target = handler.PlatformView;
				await target.WaitForLayoutOrNonZeroSize();
				float x = target.Width / 2f;
				float y = target.Height / 2f;
				long downTime = global::Android.OS.SystemClock.UptimeMillis();

				DispatchTouchEvent(target, downTime, downTime, MotionEventActions.Down, x, y);
				if (disableBeforeDisconnect)
					graphicsView.IsEnabled = false;

				if (disconnectDuringTouch is MotionEventActions action)
				{
					EventHandler<global::Android.Views.View.TouchEventArgs> disconnectOnTouch = (_, e) =>
					{
						if (e.Event?.ActionMasked == action)
							((IElementHandler)handler).DisconnectHandler();
					};
					target.Touch += disconnectOnTouch;
					try
					{
						DispatchTouchEvent(target, downTime, downTime + 50, action, x, y);
					}
					finally
					{
						target.Touch -= disconnectOnTouch;
					}
				}
				else
				{
					((IElementHandler)handler).DisconnectHandler();
				}

				Assert.Null(((IElementHandler)handler).PlatformView);
				Assert.Equal(new[] { "Start" }, interactions);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GraphicsViewInteractionCancelsWhenTapDisconnectsHandler(bool withShadow)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<GraphicsView, GraphicsViewHandler>()));

			var tap = new TapGestureRecognizer();
			var graphicsView = new GraphicsView
			{
				WidthRequest = 160,
				HeightRequest = 160,
				Shadow = withShadow ? new Shadow { Brush = Brush.Black } : null,
				GestureRecognizers = { tap },
			};
			var interactions = new List<string>();
			graphicsView.StartInteraction += (_, _) => interactions.Add("Start");
			graphicsView.EndInteraction += (_, _) => interactions.Add("End");
			graphicsView.CancelInteraction += (_, _) => interactions.Add("Cancel");

			await CreateHandlerAndAddToWindow<GraphicsViewHandler>(graphicsView, async handler =>
			{
				var target = graphicsView.ToPlatform();
				await handler.PlatformView.WaitForLayoutOrNonZeroSize();
				tap.Tapped += (_, _) => ((IElementHandler)handler).DisconnectHandler();

				float x = target.Width / 2f;
				float y = target.Height / 2f;
				long downTime = global::Android.OS.SystemClock.UptimeMillis();
				DispatchTouchEvent(target, downTime, downTime, MotionEventActions.Down, x, y);
				DispatchTouchEvent(target, downTime, downTime + 50, MotionEventActions.Up, x, y);

				Assert.Equal(new[] { "Start", "Cancel" }, interactions);
			});
		}

		[Fact]
		public async Task GraphicsViewInteractionCancelsWhenPanDisconnectsHandler()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<GraphicsView, GraphicsViewHandler>()));

			var pan = new PanGestureRecognizer();
			var graphicsView = new GraphicsView
			{
				WidthRequest = 160,
				HeightRequest = 160,
				GestureRecognizers = { pan },
			};
			var interactions = new List<string>();
			graphicsView.StartInteraction += (_, _) => interactions.Add("Start");
			graphicsView.DragInteraction += (_, _) => interactions.Add("Drag");
			graphicsView.EndInteraction += (_, _) => interactions.Add("End");
			graphicsView.CancelInteraction += (_, _) => interactions.Add("Cancel");

			await CreateHandlerAndAddToWindow<GraphicsViewHandler>(graphicsView, async handler =>
			{
				var target = handler.PlatformView;
				await target.WaitForLayoutOrNonZeroSize();
				pan.PanUpdated += (_, e) =>
				{
					if (e.StatusType == GestureStatus.Started)
						((IElementHandler)handler).DisconnectHandler();
				};

				float x = target.Width / 4f;
				float y = target.Height / 2f;
				float dragEndX = target.Width * 3 / 4f;
				long downTime = global::Android.OS.SystemClock.UptimeMillis();
				DispatchTouchEvent(target, downTime, downTime, MotionEventActions.Down, x, y);
				Assert.Equal(new[] { "Start" }, interactions);

				DispatchTouchEvent(target, downTime, downTime + 40, MotionEventActions.Move, dragEndX, y);
				Assert.Null(((IElementHandler)handler).PlatformView);
				Assert.Equal(new[] { "Start", "Cancel" }, interactions);

				DispatchTouchEvent(target, downTime, downTime + 80, MotionEventActions.Up, dragEndX, y);
				Assert.Equal(new[] { "Start", "Cancel" }, interactions);
			});
		}

		[Fact]
		public async Task GraphicsViewTapCompletesWhenNativeViewDeclinesTouch()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<Grid, LayoutHandler>();
				handlers.AddHandler<GraphicsView, NonHandlingGraphicsViewHandler>();
			}));

			var taps = 0;
			var graphicsView = new GraphicsView
			{
				WidthRequest = 160,
				HeightRequest = 160,
				GestureRecognizers = { new TapGestureRecognizer { Command = new Command(() => taps++) } },
			};
			var layout = new Grid { graphicsView };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var (target, x, y) = await GetDispatchTarget(layout);
				long downTime = global::Android.OS.SystemClock.UptimeMillis();
				DispatchTouchEvent(target, downTime, downTime, MotionEventActions.Down, x, y);
				DispatchTouchEvent(target, downTime, downTime + 50, MotionEventActions.Up, x, y);

				Assert.Equal(1, taps);
			});
		}

		class NonHandlingGraphicsViewHandler : GraphicsViewHandler
		{
			protected override PlatformTouchGraphicsView CreatePlatformView() => new NonHandlingGraphicsView(Context);
		}

		class NonHandlingGraphicsView(global::Android.Content.Context context) : PlatformTouchGraphicsView(context)
		{
			public override bool OnTouchEvent(MotionEvent e) => false;
		}

		static async Task<(global::Android.Views.View PlatformLayout, float X, float Y)> GetDispatchTarget(Grid layout)
		{
			var platformLayout = layout.ToPlatform();
			var platformChild = layout[0].ToPlatform();
			await platformChild.WaitForLayoutOrNonZeroSize();

			var layoutLocation = new int[2];
			platformLayout.GetLocationInWindow(layoutLocation);
			var childLocation = new int[2];
			platformChild.GetLocationInWindow(childLocation);

			float x = childLocation[0] - layoutLocation[0] + (platformChild.Width / 2f);
			float y = childLocation[1] - layoutLocation[1] + (platformChild.Height / 2f);

			return (platformLayout, x, y);
		}

		static void DispatchTouchEvent(global::Android.Views.View view, long downTime, long eventTime, MotionEventActions action, float x, float y)
		{
			var motionEvent = MotionEvent.Obtain(downTime, eventTime, action, x, y, 0);
			view.DispatchTouchEvent(motionEvent);
			motionEvent.Recycle();
		}

		static MotionEvent CreateMultiPointerEvent(long downTime, long eventTime, MotionEventActions action, float firstX, float secondX, float y)
		{
			var properties = new[]
			{
				new MotionEvent.PointerProperties { Id = 0, ToolType = MotionEventToolType.Finger },
				new MotionEvent.PointerProperties { Id = 1, ToolType = MotionEventToolType.Finger }
			};
			var coordinates = new[]
			{
				new MotionEvent.PointerCoords { X = firstX, Y = y, Pressure = 1, Size = 1 },
				new MotionEvent.PointerCoords { X = secondX, Y = y, Pressure = 1, Size = 1 }
			};
			return MotionEvent.Obtain(downTime, eventTime, action, 2, properties, coordinates,
				MetaKeyStates.None, (MotionEventButtonState)0, 1, 1, 0, (Edge)0,
				InputSourceType.Touchscreen, MotionEventFlags.None)!;
		}
	}
}
