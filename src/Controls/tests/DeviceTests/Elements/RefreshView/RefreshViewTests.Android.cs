using System;
using System.Threading.Tasks;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views;
using AndroidX.SwipeRefreshLayout.Widget;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using System.Collections.Generic;
using System.Linq;
using AView = Android.Views.View;
using MeasureSpecMode = Android.Views.MeasureSpecMode;

namespace Microsoft.Maui.DeviceTests
{
	[CollectionDefinition(nameof(RefreshViewTests), DisableParallelization = true)]
	public sealed class RefreshViewTestCollection
	{
	}

	[Collection(nameof(RefreshViewTests))]
	public partial class RefreshViewTests
	{
		[Fact]
		public async Task NativeRefreshDeliversManagedCallbacksBeforeLaterNativeSubscribersByDefault()
		{
			SetupCallbackRefreshHandler();
			var managedEventRaised = false;
			var commandExecuted = false;
			var refreshView = new RefreshView { Command = new Command(() => commandExecuted = true) };
			refreshView.Refreshing += (_, _) => managedEventRaised = true;

			await CreateHandlerAndAddToWindow<CallbackRefreshViewHandler>(refreshView, handler =>
			{
				var nativeView = Assert.IsType<CallbackRefreshLayout>(handler.PlatformView);
				var nativeEventRaised = false;
				void ObserveRefresh(object sender, EventArgs args)
				{
					nativeEventRaised = true;
					Assert.True(refreshView.IsRefreshing);
					Assert.True(managedEventRaised);
					Assert.True(commandExecuted);
				}

				nativeView.Refresh += ObserveRefresh;
				try
				{
					nativeView.RaiseRefresh();
					Assert.True(nativeEventRaised);
				}
				finally
				{
					nativeView.Refresh -= ObserveRefresh;
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NativeRefreshDefersCommandAndIgnoresDisconnectedHandler(bool disconnect)
		{
			SetupCallbackRefreshHandler();
			var executed = 0;
			var refreshView = new RefreshView { Command = new Command(() => executed++) };

			const string switchName = RefreshViewHandler.DeferRefreshCallbacksSwitch;
			AppContext.TryGetSwitch(switchName, out var previous);
			AppContext.SetSwitch(switchName, true);
			try
			{
				await CreateHandlerAndAddToWindow<CallbackRefreshViewHandler>(refreshView, async handler =>
				{
					var nativeView = Assert.IsType<CallbackRefreshLayout>(handler.PlatformView);
					nativeView.RaiseRefresh();
					Assert.Equal(0, executed);

					if (disconnect)
						((IElementHandler)handler).DisconnectHandler();

					var posted = new TaskCompletionSource();
					nativeView.Post(() => posted.SetResult());
					await posted.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(disconnect ? 0 : 1, executed);
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}

		[Fact]
		public async Task DeferredNativeRefreshStopsSpinnerWhenCommandBecomesDisabled()
		{
			SetupCallbackRefreshHandler();
			var canExecute = true;
			var executed = false;
			var command = new Command(() => executed = true, () => canExecute);
			var refreshView = new RefreshView { Command = command };

			const string switchName = RefreshViewHandler.DeferRefreshCallbacksSwitch;
			AppContext.TryGetSwitch(switchName, out var previous);
			AppContext.SetSwitch(switchName, true);
			try
			{
				await CreateHandlerAndAddToWindow<CallbackRefreshViewHandler>(refreshView, async handler =>
				{
					var nativeView = Assert.IsType<CallbackRefreshLayout>(handler.PlatformView);
					Assert.True(refreshView.IsRefreshEnabled);

					// Android starts the spinner before notifying the listener.
					nativeView.Refreshing = true;
					nativeView.RaiseRefresh();
					Assert.True(nativeView.Refreshing);
					Assert.False(refreshView.IsRefreshing);

					canExecute = false;
					command.ChangeCanExecute();
					Assert.False(refreshView.IsRefreshEnabled);

					var posted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					Assert.True(nativeView.Post(() => posted.SetResult()));
					await posted.Task.WaitAsync(TimeSpan.FromSeconds(5));

					Assert.False(executed);
					Assert.False(refreshView.IsRefreshing);
					Assert.False(nativeView.Refreshing);
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}

		[Fact]
		public async Task NativePullToRefreshReplacesContentAfterDrawing()
		{
			SetupCallbackRefreshHandler();
			var original = new Label { Text = "Before refresh" };
			var replacement = new Label { Text = "After refresh" };
			var refreshView = new RefreshView { Content = original };

			const string switchName = RefreshViewHandler.DeferRefreshCallbacksSwitch;
			AppContext.TryGetSwitch(switchName, out var previous);
			AppContext.SetSwitch(switchName, true);
			try
			{
				await CreateHandlerAndAddToWindow<CallbackRefreshViewHandler>(refreshView, async handler =>
				{
					var nativeView = Assert.IsType<CallbackRefreshLayout>(handler.PlatformView);
					var originalPlatformView = original.ToPlatform();
					Assert.Same(nativeView, originalPlatformView.Parent);

					var refreshRaisedDuringDraw = false;
					void ObserveRefresh(object sender, EventArgs args) =>
						refreshRaisedDuringDraw = nativeView.IsDrawingChildren;

					var commandRanDuringDraw = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
					refreshView.Command = new Command(() =>
					{
						var isDrawing = nativeView.IsDrawingChildren;
						// Fail the test instead of mutating the child list mid-draw if the regression returns.
						if (!isDrawing)
							refreshView.Content = replacement;
						commandRanDuringDraw.SetResult(isDrawing);
					});

					nativeView.Refresh += ObserveRefresh;
					try
					{
						PullToRefresh(nativeView);
						var ranDuringDraw = await commandRanDuringDraw.Task.WaitAsync(TimeSpan.FromSeconds(5));
						Assert.True(refreshRaisedDuringDraw, "The native swipe must notify during child drawing.");
						Assert.False(ranDuringDraw, "The refresh command must run after child drawing.");
						Assert.Null(originalPlatformView.Parent);
						Assert.Same(nativeView, replacement.ToPlatform().Parent);
					}
					finally
					{
						nativeView.Refresh -= ObserveRefresh;
					}
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}

		static void PullToRefresh(CallbackRefreshLayout nativeView)
		{
			Assert.True(nativeView.Width > 0 && nativeView.Height > 0, "The refresh view must be laid out before pulling.");
			nativeView.SetDistanceToTriggerSync(1);
			var x = nativeView.Width / 2f;
			var startY = nativeView.Height / 4f;
			var endY = nativeView.Height * 3 / 4f;
			var downTime = SystemClock.UptimeMillis();

			using var down = MotionEvent.Obtain(downTime, downTime, MotionEventActions.Down, x, startY, MetaKeyStates.None);
			using var move = MotionEvent.Obtain(downTime, downTime + 16, MotionEventActions.Move, x, endY, MetaKeyStates.None);
			using var up = MotionEvent.Obtain(downTime, downTime + 32, MotionEventActions.Up, x, endY, MetaKeyStates.None);
			Assert.True(nativeView.OnTouchEvent(down));
			Assert.True(nativeView.OnTouchEvent(move));
			nativeView.OnTouchEvent(up);
		}

		void SetupCallbackRefreshHandler() =>
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<RefreshView, CallbackRefreshViewHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));

		class CallbackRefreshViewHandler : RefreshViewHandler
		{
			protected override MauiSwipeRefreshLayout CreatePlatformView() => new CallbackRefreshLayout(Context);
		}

		class CallbackRefreshLayout(Context context) : MauiSwipeRefreshLayout(context)
		{
			SwipeRefreshLayout.IOnRefreshListener _listener;

			public bool IsDrawingChildren { get; private set; }

			protected override void DispatchDraw(Canvas canvas)
			{
				IsDrawingChildren = true;
				try
				{
					base.DispatchDraw(canvas);
				}
				finally
				{
					IsDrawingChildren = false;
				}
			}

			public override void SetOnRefreshListener(SwipeRefreshLayout.IOnRefreshListener listener)
			{
				base.SetOnRefreshListener(listener);
				_listener = listener;
			}

			public void RaiseRefresh() => _listener.OnRefresh();
		}

		[Fact(DisplayName = "Content with a Margin is measured and laid out at one width")]
		public async Task ContentWithMarginIsMeasuredAndLaidOutAtOneWidth()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<RefreshView, RefreshViewHandler>();
					handlers.AddHandler<WidthRecorder, WidthRecorderHandler>();
				});
			});

			var content = new WidthRecorder { Margin = new Thickness(20, 0) };
			var refreshView = new RefreshView { Content = content, WidthRequest = 300, HeightRequest = 300 };

			await AttachAndRun(refreshView, (handler) =>
			{
				var platformRefreshView = (AView)handler.PlatformView;
				var platformContent = (WidthRecordingView)content.Handler.PlatformView;

				// Run one measure and layout pass of the RefreshView at its current size.
				platformContent.Widths.Clear();
				platformContent.ForceLayout();
				platformRefreshView.ForceLayout();
				platformRefreshView.Measure(
					AView.MeasureSpec.MakeMeasureSpec(platformRefreshView.Width, MeasureSpecMode.Exactly),
					AView.MeasureSpec.MakeMeasureSpec(platformRefreshView.Height, MeasureSpecMode.Exactly));
				platformRefreshView.Layout(platformRefreshView.Left, platformRefreshView.Top, platformRefreshView.Right, platformRefreshView.Bottom);

				Assert.Equal(new[] { platformContent.Width }, platformContent.Widths.Distinct());
			});
		}

		class WidthRecorder : Microsoft.Maui.Controls.View
		{
		}

		class WidthRecorderHandler : ViewHandler<WidthRecorder, WidthRecordingView>
		{
			public WidthRecorderHandler() : base(ViewMapper)
			{
			}

			protected override WidthRecordingView CreatePlatformView() => new(Context);
		}

		// Records every width the content's platform view is measured and laid out at.
		class WidthRecordingView : AView
		{
			public WidthRecordingView(Context context) : base(context)
			{
			}

			public List<int> Widths { get; } = new();

			protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
			{
				Widths.Add(MeasureSpec.GetSize(widthMeasureSpec));
				base.OnMeasure(widthMeasureSpec, heightMeasureSpec);
			}

			protected override void OnLayout(bool changed, int left, int top, int right, int bottom)
			{
				Widths.Add(right - left);
				base.OnLayout(changed, left, top, right, bottom);
			}
		}
	}
}
