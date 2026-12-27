using System.Threading.Tasks;
using Android.OS;
using Android.Views;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class RefreshViewTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NativePullUpdatesIndicatorAndRefreshesOnlyAboveThreshold(bool crossThreshold)
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(withIndicator: true);
				var refreshCount = 0;
				refreshView.Refreshing += (_, _) => refreshCount++;

				await AttachAndRun<LayoutHandler>(new Grid { refreshView }, async _ =>
				{
					await AssertIndicatorShownAsync(refreshView, expected: true);
					var platformView = (MauiSwipeRefreshLayout)refreshView.Handler.PlatformView;
					await AssertEventually(() => platformView.IsAttachedToWindow && platformView.Width > 0 && platformView.Height > 0);

					var context = refreshView.IndicatorContext;
					var touchSlop = ViewConfiguration.Get(platformView.Context).ScaledTouchSlop;
					var dragRange = platformView.ProgressViewEndOffset - platformView.ProgressViewStartOffset;
					Assert.True(dragRange > 0);
					var x = platformView.Width / 2f;
					var startY = 1f;
					var shortPullY = startY + touchSlop + dragRange;
					var longPullY = startY + touchSlop + 3 * dragRange;
					var downTime = SystemClock.UptimeMillis();

					void SendTouch(MotionEventActions action, float y)
					{
						using var touch = MotionEvent.Obtain(downTime, SystemClock.UptimeMillis(), action, x, y, 0);
						platformView.OnTouchEvent(touch);
					}

					// Drive the parent's native touch handler directly. It applies a drag rate of one half after touch slop.
					SendTouch(MotionEventActions.Down, startY);
					SendTouch(MotionEventActions.Move, shortPullY);
					await WaitForIndicatorState(refreshView, RefreshIndicatorState.Pulling, "A short native pull did not report Pulling");
					Assert.True(context.Progress > 0 && context.Progress < 1);

					if (crossThreshold)
					{
						SendTouch(MotionEventActions.Move, longPullY);
						await WaitForIndicatorState(refreshView, RefreshIndicatorState.Armed, "A long native pull did not report Armed");
						Assert.Equal(1d, context.Progress);
					}

					Assert.False(platformView.Refreshing);
					Assert.Equal(0, refreshCount);
					SendTouch(MotionEventActions.Up, crossThreshold ? longPullY : shortPullY);

					if (crossThreshold)
					{
						await WaitForIndicatorState(refreshView, RefreshIndicatorState.Refreshing, "Releasing an armed pull did not start refreshing");
						await AssertEventually(() => refreshView.IsRefreshing);
						Assert.True(platformView.Refreshing);
						Assert.Equal(1, refreshCount);
						refreshView.IsRefreshing = false;
						await WaitForIndicatorState(refreshView, RefreshIndicatorState.Idle, "The indicator did not settle after refresh");
					}
					else
					{
						Assert.False(platformView.Refreshing);
						await WaitForIndicatorState(refreshView, RefreshIndicatorState.Idle, "Releasing a short pull did not return to Idle");
						Assert.Equal(0d, context.Progress);
						Assert.False(refreshView.IsRefreshing);
						Assert.Equal(0, refreshCount);
					}
				});
			});
		}
	}
}
