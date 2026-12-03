using System;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Android.Views;
using AndroidX.Core.View;
using AndroidX.Core.View.Accessibility;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using ALinearLayoutCompat = AndroidX.AppCompat.Widget.LinearLayoutCompat;
using ATextView = Android.Widget.TextView;
using AView = Android.Views.View;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SwipeViewTests : ControlsHandlerTestBase
	{
		[Fact]
		// https://github.com/dotnet/maui/issues/37089
		public async Task SwipeKeepsTrackingWhenThePointerLeavesTheBounds()
		{
			SetupBuilder();

			var content = new Grid
			{
				WidthRequest = 300,
				HeightRequest = 60,
				Background = new SolidPaint(Colors.White)
			};

			var swipeView = new SwipeView()
			{
				WidthRequest = 300,
				HeightRequest = 60,
				RightItems = new SwipeItems { new SwipeItem { BackgroundColor = Colors.Red } },
				Content = content
			};

			await AttachAndRun(swipeView, async (handler) =>
			{
				var platformView = ((SwipeViewHandler)handler).PlatformView;
				var contentView = ((IView)content).ToPlatform();

				// The swipe open distance is clamped to the content size, so wait for the layout
				await AssertEventually(() => contentView.Width > 0, message: "SwipeView content was not laid out");

				var density = contentView.Context.Resources.DisplayMetrics.Density;
				var time = global::Android.OS.SystemClock.UptimeMillis();
				var x = platformView.Width / 2f;
				var y = platformView.Height / 2f;
				await InvokeOnMainThreadAsync(() =>
				{
					using (var down = MotionEvent.Obtain(time, time, MotionEventActions.Down, x, y, 0))
						platformView.DispatchTouchEvent(down);
					using (var move1 = MotionEvent.Obtain(time, time + 50, MotionEventActions.Move, x - 20 * density, y, 0))
						platformView.DispatchTouchEvent(move1);
				});

				// The translation is applied by an animator, so wait for it
				await AssertEventually(() => contentView.TranslationX < 0, message: "The swipe did not start");
				var insideTranslationX = contentView.TranslationX;

				// The pointer leaves the bounds vertically while the horizontal swipe continues
				await InvokeOnMainThreadAsync(() =>
				{
					using (var move2 = MotionEvent.Obtain(time, time + 100, MotionEventActions.Move, x - 40 * density, y + platformView.Height, 0))
						platformView.DispatchTouchEvent(move2);
				});

				await AssertEventually(() => contentView.TranslationX < insideTranslationX,
					message: $"The swipe stopped tracking when the pointer left the bounds (TranslationX {contentView.TranslationX}, was {insideTranslationX})");

				await InvokeOnMainThreadAsync(() =>
				{
					using (var cancel = MotionEvent.Obtain(time, time + 150, MotionEventActions.Cancel, x - 40 * density, y, 0))
						platformView.DispatchTouchEvent(cancel);
				});

				// Wait for the cancel reset to settle so no animation outlives the test
				await AssertEventually(() => contentView.TranslationX == 0, message: "SwipeView did not reset");
			});
		}

		[Fact]
		// https://github.com/dotnet/maui/issues/22153
		public async Task OpenWorksAgainAfterAPartialSwipe()
		{
			SetupBuilder();

			var content = new Grid
			{
				WidthRequest = 300,
				HeightRequest = 60,
				Background = new SolidPaint(Colors.White)
			};

			var swipeView = new SwipeView()
			{
				WidthRequest = 300,
				HeightRequest = 60,
				RightItems = new SwipeItems { new SwipeItem { BackgroundColor = Colors.Red } },
				Content = content
			};

			await AttachAndRun(swipeView, async (handler) =>
			{
				var platformView = ((SwipeViewHandler)handler).PlatformView;
				var contentView = ((IView)content).ToPlatform();

				// The swipe open distance is clamped to the content size, so wait for the layout
				await AssertEventually(() => contentView.Width > 0, message: "SwipeView content was not laid out");

				// Open programmatically once and remember the open position
				swipeView.Open(OpenSwipeItem.RightItems, false);
				await AssertEventually(() => contentView.TranslationX < 0, message: "SwipeView did not open");
				var openTranslationX = contentView.TranslationX;

				swipeView.Close(false);
				await AssertEventually(() => contentView.TranslationX == 0, message: "SwipeView did not close");

				// Start a partial swipe and leave it unfinished
				var time = global::Android.OS.SystemClock.UptimeMillis();
				var x = platformView.Width / 2f;
				var y = platformView.Height / 2f;
				await InvokeOnMainThreadAsync(() =>
				{
					using (var down = MotionEvent.Obtain(time, time, MotionEventActions.Down, x, y, 0))
						platformView.DispatchTouchEvent(down);
					using (var move1 = MotionEvent.Obtain(time, time + 50, MotionEventActions.Move, x - 20, y, 0))
						platformView.DispatchTouchEvent(move1);
					using (var move2 = MotionEvent.Obtain(time, time + 100, MotionEventActions.Move, x - 40, y, 0))
						platformView.DispatchTouchEvent(move2);
				});

				// Opening the same items while the partial swipe is still in progress has to work
				swipeView.Open(OpenSwipeItem.RightItems, false);

				await AssertEventually(() => contentView.TranslationX == openTranslationX,
					message: $"SwipeView did not reopen (TranslationX {contentView.TranslationX} instead of {openTranslationX})");

				// Finishing the interrupted gesture must not snap the view closed again
				await InvokeOnMainThreadAsync(() =>
				{
					using (var up = MotionEvent.Obtain(time, time + 150, MotionEventActions.Up, x - 40, y, 0))
						platformView.DispatchTouchEvent(up);
				});

				await Task.Delay(500);
				// The settle after the gesture recomputes the open position from dp, which
				// can land one pixel away from the first open
				Assert.True(Math.Abs(contentView.TranslationX - openTranslationX) <= 1.5f,
					$"SwipeView closed when the gesture ended (TranslationX {contentView.TranslationX} instead of {openTranslationX})");
				Assert.True(((ISwipeViewController)swipeView).IsOpen, "SwipeView.IsOpen is false while the swipe items are showing");
			});
		}

		[Fact]
		// https://github.com/dotnet/maui/issues/22153
		public async Task OpenFromSwipeChangingKeepsTheSwipeViewOpen()
		{
			SetupBuilder();

			var content = new Grid
			{
				WidthRequest = 300,
				HeightRequest = 60,
				Background = new SolidPaint(Colors.White)
			};

			var swipeView = new SwipeView()
			{
				WidthRequest = 300,
				HeightRequest = 60,
				RightItems = new SwipeItems { new SwipeItem { BackgroundColor = Colors.Red } },
				Content = content
			};

			// The scenario from the issue: complete the open programmatically once the
			// user has swiped far enough
			swipeView.SwipeChanging += (sender, e) =>
			{
				if (e.Offset <= -15)
					((SwipeView)sender).Open(OpenSwipeItem.RightItems, false);
			};

			await AttachAndRun(swipeView, async (handler) =>
			{
				var platformView = ((SwipeViewHandler)handler).PlatformView;
				var contentView = ((IView)content).ToPlatform();

				// The swipe open distance is clamped to the content size, so wait for the layout
				await AssertEventually(() => contentView.Width > 0, message: "SwipeView content was not laid out");

				var density = contentView.Context.Resources.DisplayMetrics.Density;
				var time = global::Android.OS.SystemClock.UptimeMillis();
				var x = platformView.Width / 2f;
				var y = platformView.Height / 2f;
				await InvokeOnMainThreadAsync(() =>
				{
					using (var down = MotionEvent.Obtain(time, time, MotionEventActions.Down, x, y, 0))
						platformView.DispatchTouchEvent(down);
					using (var move1 = MotionEvent.Obtain(time, time + 50, MotionEventActions.Move, x - 10 * density, y, 0))
						platformView.DispatchTouchEvent(move1);
					// The handler opens the SwipeView during this move
					using (var move2 = MotionEvent.Obtain(time, time + 100, MotionEventActions.Move, x - 20 * density, y, 0))
						platformView.DispatchTouchEvent(move2);
					using (var up = MotionEvent.Obtain(time, time + 150, MotionEventActions.Up, x - 20 * density, y, 0))
						platformView.DispatchTouchEvent(up);
				});

				await Task.Delay(500);
				Assert.True(contentView.TranslationX < 0,
					$"SwipeView closed when the gesture ended (TranslationX {contentView.TranslationX})");
				Assert.True(((ISwipeViewController)swipeView).IsOpen, "SwipeView.IsOpen is false while the swipe items are showing");
			});
		}

		[Fact]
		// https://github.com/dotnet/maui/issues/22153
		public async Task OpenTheOtherSideShowsItsItems()
		{
			SetupBuilder();

			var content = new Grid
			{
				WidthRequest = 300,
				HeightRequest = 60,
				Background = new SolidPaint(Colors.White)
			};

			var swipeView = new SwipeView()
			{
				WidthRequest = 300,
				HeightRequest = 60,
				LeftItems = new SwipeItems { new SwipeItem { BackgroundColor = Colors.Green } },
				RightItems = new SwipeItems { new SwipeItem { BackgroundColor = Colors.Red } },
				Content = content
			};

			await AttachAndRun(swipeView, async (handler) =>
			{
				var platformView = ((SwipeViewHandler)handler).PlatformView;
				var contentView = ((IView)content).ToPlatform();

				// The swipe open distance is clamped to the content size, so wait for the layout
				await AssertEventually(() => contentView.Width > 0, message: "SwipeView content was not laid out");

				swipeView.Open(OpenSwipeItem.LeftItems, false);
				await AssertEventually(() => contentView.TranslationX > 0, message: "SwipeView did not open the left items");

				// Switching sides closes the left items and shows the right ones
				swipeView.Open(OpenSwipeItem.RightItems, false);
				await AssertEventually(() => contentView.TranslationX < 0,
					message: $"SwipeView did not switch to the right items (TranslationX {contentView.TranslationX})");
				Assert.True(((ISwipeViewController)swipeView).IsOpen, "SwipeView.IsOpen is false while the swipe items are showing");
			});
		}

		[Fact]
		// https://github.com/dotnet/maui/issues/22153
		public async Task OpenAnEmptySideKeepsTheCurrentStateConsistent()
		{
			SetupBuilder();

			var content = new Grid
			{
				WidthRequest = 300,
				HeightRequest = 60,
				Background = new SolidPaint(Colors.White)
			};

			var swipeView = new SwipeView()
			{
				WidthRequest = 300,
				HeightRequest = 60,
				RightItems = new SwipeItems { new SwipeItem { BackgroundColor = Colors.Red } },
				Content = content
			};

			await AttachAndRun(swipeView, async (handler) =>
			{
				var platformView = ((SwipeViewHandler)handler).PlatformView;
				var contentView = ((IView)content).ToPlatform();

				// The swipe open distance is clamped to the content size, so wait for the layout
				await AssertEventually(() => contentView.Width > 0, message: "SwipeView content was not laid out");

				swipeView.Open(OpenSwipeItem.RightItems, false);
				await AssertEventually(() => contentView.TranslationX < 0, message: "SwipeView did not open");
				var openTranslationX = contentView.TranslationX;

				// There are no left items, so nothing can open; the request must not
				// leave IsOpen reporting an open state with a closed view
				swipeView.Open(OpenSwipeItem.LeftItems, false);
				await Task.Delay(500);

				Assert.True(contentView.TranslationX == openTranslationX,
					$"Opening an empty side changed the swipe state (TranslationX {contentView.TranslationX} instead of {openTranslationX})");
				Assert.True(((ISwipeViewController)swipeView).IsOpen, "SwipeView.IsOpen is false while the swipe items are showing");
			});
		}

		// Issue #23478: TalkBack's "double tap to activate" invokes View.PerformAccessibilityAction(ACTION_CLICK)
		// on the focused SwipeItem, a code path distinct from the manual touch hit-testing SwipeView normally
		// relies on to execute commands. This verifies the accessibility action reaches the bound Command.
		[Fact(DisplayName = "SwipeItem Command Executes Via Accessibility ACTION_CLICK")]
		public async Task SwipeItemCommandExecutesViaAccessibilityActionClick()
		{
			SetupBuilder();

			bool commandExecuted = false;
			ICommand command = new Command(() => commandExecuted = true);

			var content = new Grid
			{
				HeightRequest = 60,
				Background = new SolidPaint(Colors.White)
			};

			var swipeItem = new SwipeItem
			{
				BackgroundColor = Colors.Red,
				Command = command
			};

			var swipeItems = new SwipeItems
			{
				swipeItem
			};

			var swipeView = new SwipeView()
			{
				HeightRequest = 60,
				LeftItems = swipeItems,
				Content = content
			};

			await AttachAndRun(swipeView, async (handler) =>
			{
				var platformView = ((SwipeViewHandler)handler).PlatformView;

				swipeView.Open(OpenSwipeItem.LeftItems, false);

				// The SwipeView adds the action-item container as a child dynamically when opened.
				await AssertEventually(() => platformView.ChildCount > 1);

				var actionView = platformView.GetChildAt(1) as ViewGroup;
				Assert.NotNull(actionView);

				await AssertEventually(() => actionView.ChildCount > 0);

				var swipeItemView = actionView.GetChildAt(0);
				Assert.NotNull(swipeItemView);

				await InvokeOnMainThreadAsync(() =>
				{
					// A real accessibility service (TalkBack) only dispatches ACTION_CLICK to nodes
					// that actually advertise the action. Assert discoverability, not just dispatch,
					// so this test would fail if the node never exposed ACTION_CLICK in the first place.
					var nodeInfo = AccessibilityNodeInfoCompat.Wrap(swipeItemView.CreateAccessibilityNodeInfo());
					Assert.Contains(nodeInfo.ActionList, action => action.Id == AccessibilityNodeInfoCompat.AccessibilityActionCompat.ActionClick.Id);

					var actionClickId = AccessibilityNodeInfoCompat.AccessibilityActionCompat.ActionClick.Id;
#pragma warning disable CS0618 // ViewCompat.PerformAccessibilityAction is obsolete but is the correct API for simulating an accessibility-service action in a test
					ViewCompat.PerformAccessibilityAction(swipeItemView, actionClickId, null);
#pragma warning restore CS0618
				});

				await AssertEventually(() => commandExecuted);
				Assert.True(commandExecuted);
			});
		}

		// Issue #23478 (SwipeItemView variant): SwipeItemView's platform view is a plain ContentViewGroup,
		// which — unlike SwipeItem's AppCompatButton — is not inherently clickable. This verifies the
		// accessibility action still reaches the bound Command for custom-content swipe items.
		[Fact(DisplayName = "SwipeItemView Command Executes Via Accessibility ACTION_CLICK")]
		public async Task SwipeItemViewCommandExecutesViaAccessibilityActionClick()
		{
			SetupBuilder();

			bool commandExecuted = false;
			ICommand command = new Command(() => commandExecuted = true);

			var content = new Grid
			{
				HeightRequest = 60,
				Background = new SolidPaint(Colors.White)
			};

			var swipeItemContent = new Grid
			{
				BackgroundColor = Colors.Red,
				WidthRequest = 60,
			};

			var swipeItemView = new SwipeItemView
			{
				Content = swipeItemContent,
				Command = command
			};

			var swipeItems = new SwipeItems
			{
				swipeItemView
			};

			var swipeView = new SwipeView()
			{
				HeightRequest = 60,
				LeftItems = swipeItems,
				Content = content
			};

			await AttachAndRun(swipeView, async (handler) =>
			{
				var platformView = ((SwipeViewHandler)handler).PlatformView;

				swipeView.Open(OpenSwipeItem.LeftItems, false);

				// The SwipeView adds the action-item container as a child dynamically when opened.
				await AssertEventually(() => platformView.ChildCount > 1);

				var actionView = platformView.GetChildAt(1) as ViewGroup;
				Assert.NotNull(actionView);

				await AssertEventually(() => actionView.ChildCount > 0);

				var swipeItemPlatformView = actionView.GetChildAt(0);
				Assert.NotNull(swipeItemPlatformView);

				await InvokeOnMainThreadAsync(() =>
				{
					var nodeInfo = AccessibilityNodeInfoCompat.Wrap(swipeItemPlatformView.CreateAccessibilityNodeInfo());
					Assert.Contains(nodeInfo.ActionList, action => action.Id == AccessibilityNodeInfoCompat.AccessibilityActionCompat.ActionClick.Id);

					var actionClickId = AccessibilityNodeInfoCompat.AccessibilityActionCompat.ActionClick.Id;
#pragma warning disable CS0618 // ViewCompat.PerformAccessibilityAction is obsolete but is the correct API for simulating an accessibility-service action in a test
					ViewCompat.PerformAccessibilityAction(swipeItemPlatformView, actionClickId, null);
#pragma warning restore CS0618
				});

				await AssertEventually(() => commandExecuted);
				Assert.True(commandExecuted);
			});
		}

		[Fact]
		public async Task SwipeItemVisibilityRelayoutsOpenSwipeView()
		{
			SetupBuilder();

			var firstItem = new SwipeItem { Text = "First" };
			var secondItem = new SwipeItem { Text = "Second" };
			var content = new Grid { BackgroundColor = Colors.White };
			var swipeView = new SwipeView
			{
				WidthRequest = 300,
				HeightRequest = 80,
				RightItems = new SwipeItems { firstItem, secondItem },
				Content = content
			};

			await AttachAndRun(swipeView, async (_) =>
			{
				var platformContent = ((IView)content).ToPlatform();
				await AssertEventually(() => platformContent.Width > 0);

				swipeView.Open(OpenSwipeItem.RightItems, false);
				await AssertEventually(() => platformContent.TranslationX < 0);
				var twoItemOffset = platformContent.TranslationX;
				var firstButton = Assert.IsAssignableFrom<AView>(firstItem.Handler.PlatformView);
				Assert.Equal(ViewStates.Visible, firstButton.Visibility);

				firstItem.IsVisible = false;
				await AssertEventually(() =>
					firstButton.Visibility == ViewStates.Gone &&
					platformContent.TranslationX > twoItemOffset);
				Assert.True(platformContent.TranslationX < 0);

				firstItem.IsVisible = true;
				await AssertEventually(() =>
					firstButton.Visibility == ViewStates.Visible &&
					Math.Abs(platformContent.TranslationX - twoItemOffset) <= 1);
			});
		}

		[Fact(DisplayName = "SwipeItem Size Initializes Correctly")]
		public async Task SwipeItemSizeInitializesCorrectly()
		{
			SetupBuilder();

			var expectedColor = Colors.Red;

			var content = new VerticalStackLayout
			{
				HeightRequest = 60,
				Background = new SolidColorBrush(Colors.White)
			};

			var swipeItemContent = new Grid
			{
				BackgroundColor = expectedColor,
				WidthRequest = 60,
			};

			var swipeItem = new SwipeItemView
			{
				Content = swipeItemContent
			};

			var swipeItems = new SwipeItems
			{
				swipeItem
			};

			var swipeView = new SwipeView()
			{
				HeightRequest = 60,
				LeftItems = swipeItems,
				Content = content
			};

			await AttachAndRun(swipeView, async (handler) =>
			{
				var platformView = ((SwipeViewHandler)handler).PlatformView;
				var openRequest = new SwipeViewOpenRequest(OpenSwipeItem.LeftItems, false);
				swipeView.Open(OpenSwipeItem.LeftItems, false);

				// The SwipeView add children dynamically opening it.
				await AssertEventually(() => platformView.ChildCount > 1);

				var actionView = platformView.GetChildAt(1) as ViewGroup;
				Assert.NotNull(actionView);

				await AssertEventually(() => actionView.ChildCount > 0);

				var swipeItem = actionView.GetChildAt(0);
				Assert.NotNull(swipeItem);

				await AssertEventually(() => swipeItem.Width > 0);
				Assert.NotEqual(0, swipeItem.Width);
			});
		}

		[Fact(DisplayName = "Execute Mode SwipeItem Measures Native Content Width (Issue 37700)")]
		public async Task ExecuteModeSwipeItemMeasuresNativeContentWidth()
		{
			SetupBuilder();

			var content = new VerticalStackLayout
			{
				HeightRequest = 60,
				Background = new SolidColorBrush(Colors.White)
			};

			var swipeItem = new SwipeItem
			{
				Text = "OK"
			};

			var swipeItems = new SwipeItems
			{
				swipeItem
			};
			swipeItems.Mode = SwipeMode.Execute;

			var swipeView = new SwipeView()
			{
				HeightRequest = 60,
				WidthRequest = 300,
				LeftItems = swipeItems,
				Content = content
			};

			await AttachAndRun(swipeView, async (handler) =>
			{
				var platformView = ((SwipeViewHandler)handler).PlatformView;

				swipeView.Open(OpenSwipeItem.LeftItems, false);

				// The SwipeView adds children dynamically when opening it.
				await AssertEventually(() => platformView.ChildCount > 1);

				var actionView = platformView.GetChildAt(1) as ViewGroup;
				Assert.NotNull(actionView);

				await AssertEventually(() => actionView.ChildCount > 0);

				var nativeSwipeItem = actionView.GetChildAt(0);
				Assert.NotNull(nativeSwipeItem);

				await AssertEventually(() => nativeSwipeItem.Width > 0);

				int contentWidthPixels = platformView.Width;
				int swipeItemWidthPixels = nativeSwipeItem.Width;

				// Prior to the fix, a single Execute-mode SwipeItem was sized to
				// contentWidth / items.Count, i.e. the entire SwipeView content
				// width, instead of the native menu button's measured content size.
				// With a single short-text item, the measured native width should be
				// noticeably smaller than the full SwipeView content width.
				Assert.True(swipeItemWidthPixels < contentWidthPixels,
					$"Expected the Execute-mode SwipeItem width ({swipeItemWidthPixels}px) to be smaller " +
					$"than the full SwipeView content width ({contentWidthPixels}px), matching the native " +
					$"button's measured content size instead of the entire SwipeView width.");
			});
		}

		[Fact(DisplayName = "Execute Mode Menu Item Width Excludes SwipeItemView")]
		public async Task ExecuteModeMenuItemWidthExcludesSwipeItemView()
		{
			SetupBuilder();

			var swipeItems = new SwipeItems
			{
				Mode = SwipeMode.Execute
			};
			swipeItems.Add(new SwipeItem { Text = "OK" });
			swipeItems.Add(new SwipeItemView
			{
				Content = new Grid
				{
					WidthRequest = 240,
					HeightRequest = 60
				}
			});
			swipeItems.Add(new SwipeItem { Text = "A significantly longer action" });

			var swipeView = new SwipeView
			{
				HeightRequest = 60,
				WidthRequest = 500,
				LeftItems = swipeItems,
				Content = new VerticalStackLayout
				{
					HeightRequest = 60,
					Background = new SolidColorBrush(Colors.White)
				}
			};

			await AttachAndRun(swipeView, async (handler) =>
			{
				var platformView = ((SwipeViewHandler)handler).PlatformView;

				swipeView.Open(OpenSwipeItem.LeftItems, false);

				await AssertEventually(() => platformView.ChildCount > 1);

				var actionView = Assert.IsAssignableFrom<ViewGroup>(platformView.GetChildAt(1));
				await AssertEventually(() => actionView.ChildCount == 3);

				var firstMenuItem = actionView.GetChildAt(0);
				var secondMenuItem = actionView.GetChildAt(2);
				var unspecifiedWidth = AView.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified);
				var exactHeight = AView.MeasureSpec.MakeMeasureSpec(actionView.Height, MeasureSpecMode.Exactly);

				firstMenuItem.Measure(unspecifiedWidth, exactHeight);
				secondMenuItem.Measure(unspecifiedWidth, exactHeight);

				var expectedMenuItemWidth = (firstMenuItem.MeasuredWidth + secondMenuItem.MeasuredWidth) / 2;

				Assert.InRange(firstMenuItem.Width, expectedMenuItemWidth - 1, expectedMenuItemWidth + 1);
				Assert.InRange(secondMenuItem.Width, expectedMenuItemWidth - 1, expectedMenuItemWidth + 1);
			});
		}

		[Fact]
		[Description("The ScaleX property of a SwipeView should match with native ScaleX")]
		public async Task ScaleXConsistent()
		{
			var swipeView = new SwipeView() { ScaleX = 0.45f };
			var expected = swipeView.ScaleX;
			var handler = await CreateHandlerAsync<SwipeViewHandler>(swipeView);
			var platformSwipeView = GetPlatformControl(handler);
			var platformScaleX = await InvokeOnMainThreadAsync(() => platformSwipeView.ScaleX);
			Assert.Equal(expected, platformScaleX);
		}

		[Fact]
		[Description("The ScaleY property of a SwipeView should match with native ScaleY")]
		public async Task ScaleYConsistent()
		{
			var swipeView = new SwipeView() { ScaleY = 1.23f };
			var expected = swipeView.ScaleY;
			var handler = await CreateHandlerAsync<SwipeViewHandler>(swipeView);
			var platformSwipeView = GetPlatformControl(handler);
			var platformScaleY = await InvokeOnMainThreadAsync(() => platformSwipeView.ScaleY);
			Assert.Equal(expected, platformScaleY);
		}

		[Fact]
		[Description("The Scale property of a SwipeView should match with native Scale")]
		public async Task ScaleConsistent()
		{
			var swipeView = new SwipeView() { Scale = 2.0f };
			var expected = swipeView.Scale;
			var handler = await CreateHandlerAsync<SwipeViewHandler>(swipeView);
			var platformSwipeView = GetPlatformControl(handler);
			var platformScaleX = await InvokeOnMainThreadAsync(() => platformSwipeView.ScaleX);
			var platformScaleY = await InvokeOnMainThreadAsync(() => platformSwipeView.ScaleY);
			Assert.Equal(expected, platformScaleX);
			Assert.Equal(expected, platformScaleY);
		}

		[Fact]
		[Description("The RotationX property of a SwipeView should match with native RotationX")]
		public async Task RotationXConsistent()
		{
			var swipeView = new SwipeView() { RotationX = 33.0 };
			var expected = swipeView.RotationX;
			var handler = await CreateHandlerAsync<SwipeViewHandler>(swipeView);
			var platformSwipeView = GetPlatformControl(handler);
			var platformRotationX = await InvokeOnMainThreadAsync(() => platformSwipeView.RotationX);
			Assert.Equal(expected, platformRotationX);
		}

		[Fact]
		[Description("The RotationY property of a SwipeView should match with native RotationY")]
		public async Task RotationYConsistent()
		{
			var swipeView = new SwipeView() { RotationY = 87.0 };
			var expected = swipeView.RotationY;
			var handler = await CreateHandlerAsync<SwipeViewHandler>(swipeView);
			var platformSwipeView = GetPlatformControl(handler);
			var platformRotationY = await InvokeOnMainThreadAsync(() => platformSwipeView.RotationY);
			Assert.Equal(expected, platformRotationY);
		}

		[Fact]
		[Description("The Rotation property of a SwipeView should match with native Rotation")]
		public async Task RotationConsistent()
		{
			var swipeView = new SwipeView() { Rotation = 23.0 };
			var expected = swipeView.Rotation;
			var handler = await CreateHandlerAsync<SwipeViewHandler>(swipeView);
			var platformSwipeView = GetPlatformControl(handler);
			var platformRotation = await InvokeOnMainThreadAsync(() => platformSwipeView.Rotation);
			Assert.Equal(expected, platformRotation);
		}
		MauiSwipeView GetPlatformControl(SwipeViewHandler handler) =>
			handler.PlatformView;

		Task<bool> HasChildren(SwipeViewHandler handler)
		{
			return InvokeOnMainThreadAsync(()
				=> GetPlatformControl(handler).ChildCount != 0);
		}

		[Fact]
		[Description("The Opacity property of a SwipeView should match with native Opacity")]
		public async Task VerifySwipeViewOpacityProperty()
		{
			var swipeView = new SwipeView
			{
				Opacity = 0.35f
			};
			var expectedValue = swipeView.Opacity;

			var handler = await CreateHandlerAsync<SwipeViewHandler>(swipeView);
			var nativeView = GetPlatformControl(handler);
			await InvokeOnMainThreadAsync(() =>
   			{
				   var nativeOpacityValue = (float)nativeView.Alpha;
				   Assert.Equal(expectedValue, nativeOpacityValue);
			   });
		}

		[Fact]
		[Description("The IsVisible property of a SwipeView should match with native IsVisible")]
		public async Task VerifySwipeViewIsVisibleProperty()
		{
			var swipeView = new SwipeView
			{
				IsVisible = false
			};
			var expectedValue = swipeView.IsVisible;

			var handler = await CreateHandlerAsync<SwipeViewHandler>(swipeView);
			var nativeView = GetPlatformControl(handler);
			await InvokeOnMainThreadAsync(() =>
   			{
				   var isVisible = nativeView.Visibility == global::Android.Views.ViewStates.Visible;
				   Assert.Equal(expectedValue, isVisible);
			   });
		}

		//src/Compatibility/Core/tests/Android/TranslationTests.cs
		[Fact]
		[Description("The Translation property of a SwipeView should match with native Translation")]
		public async Task SwipeViewTranslationConsistent()
		{
			var swipeView = new SwipeView()
			{
				TranslationX = 50,
				TranslationY = -20
			};

			var handler = await CreateHandlerAsync<SwipeViewHandler>(swipeView);
			var nativeView = GetPlatformControl(handler);
			await InvokeOnMainThreadAsync(() =>
			{
				AssertTranslationMatches(nativeView, swipeView.TranslationX, swipeView.TranslationY);
			});
		}

		[Fact]
		[Description("The IsEnabled of a SwipeView should match with native IsEnabled")]
		public async Task VerifySwipeViewIsEnabledProperty()
		{
			var swipeView = new SwipeView
			{
				IsEnabled = false
			};
			var expectedValue = swipeView.IsEnabled;

			var handler = await CreateHandlerAsync<SwipeViewHandler>(swipeView);
			var nativeView = GetPlatformControl(handler);
			await InvokeOnMainThreadAsync(() =>
			{
				var isEnabled = nativeView.Enabled;
				Assert.Equal(expectedValue, isEnabled);
			});
		}

		[Theory]
		[InlineData(1)]
		[InlineData(5)]
		[InlineData(20)]
		[Description("SwipeItem icon and text should remain centered together when wrapping a CollectionView")]
		public async Task SwipeItemIconAndTextRemainAlignedWithCollectionView(int itemCount)
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = Enumerable.Range(1, itemCount).Select(index => $"{index} record").ToArray(),
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label { Padding = 10 };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			var swipeItem = new SwipeItem
			{
				Text = "Back",
				BackgroundColor = Colors.White,
				IconImageSource = new FileImageSource { File = "red.png" }
			};

			var swipeItems = new SwipeItems
			{
				swipeItem
			};

			var swipeView = new SwipeView()
			{
				LeftItems = swipeItems,
				Content = collectionView
			};

			var root = new Grid
			{
				HeightRequest = 500,
				WidthRequest = 300,
				RowDefinitions =
				{
					new RowDefinition { Height = 40 },
					new RowDefinition { Height = GridLength.Star }
				}
			};
			root.Add(new Label { Text = "Records" });
			root.Add(swipeView, row: 1);

			await AttachAndRun(root, async (_) =>
			{
				var platformView = Assert.IsType<SwipeViewHandler>(swipeView.Handler).PlatformView;
				swipeView.Open(OpenSwipeItem.LeftItems, false);

				await AssertEventually(() =>
					Enumerable.Range(0, platformView.ChildCount)
						.Select(platformView.GetChildAt)
						.OfType<ALinearLayoutCompat>()
						.Any(view => view.ChildCount > 0));

				var actionView = Assert.Single(
					Enumerable.Range(0, platformView.ChildCount)
						.Select(platformView.GetChildAt)
						.OfType<ALinearLayoutCompat>(),
					view => view.ChildCount > 0);
				var swipeButton = Assert.IsAssignableFrom<ATextView>(actionView.GetChildAt(0));

				await AssertEventually(() =>
					swipeButton.Height > 0 &&
					swipeButton.Baseline > 0 &&
					swipeButton.GetCompoundDrawables()[1] is not null);

				var icon = swipeButton.GetCompoundDrawables()[1];
				var fontMetrics = new global::Android.Graphics.Paint.FontMetricsInt();
				swipeButton.Paint.GetFontMetricsInt(fontMetrics);
				var iconTop = swipeButton.PaddingTop;
				var iconBottom = iconTop + icon.Bounds.Height();
				var textTop = swipeButton.Baseline + fontMetrics.Top;
				var density = swipeButton.Context.GetDisplayDensity();
				var tolerance = (int)Math.Ceiling(density);
				var maxAlignmentGap = Math.Max(
					swipeButton.CompoundDrawablePadding + tolerance,
					swipeButton.LineHeight / 2);

				Assert.InRange(textTop - iconBottom, -tolerance, maxAlignmentGap);
			});
		}
	}
}