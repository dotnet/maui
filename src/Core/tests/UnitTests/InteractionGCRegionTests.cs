using System;
using System.Threading;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.UnitTests
{
	public class InteractionGCRegionTests
	{
		const long Budget = 32L * 1024 * 1024;
		const long LohBudget = 4L * 1024 * 1024;
		static readonly TimeSpan RegionTimeout = TimeSpan.FromSeconds(5);

		[Fact]
		public void OverlappingInteractionsShareOneRegion()
		{
			var runtime = new FakeRuntime();
			var region = new InteractionGCRegion(runtime, new ManualTimeProvider(), RegionTimeout, Budget, LohBudget);

			var scroll = region.Begin();
			var animation = region.Begin();
			region.End(scroll);

			Assert.Equal(1, runtime.Starts);
			Assert.Equal(Budget, runtime.LastBudget);
			Assert.Equal(LohBudget, runtime.LastLohBudget);
			Assert.True(runtime.IsActive);

			region.End(animation);

			Assert.False(runtime.IsActive);
			Assert.Equal(1, runtime.Ends);
		}

		[Fact]
		public void DoesNotStartOrEndAnotherOwnersRegion()
		{
			var runtime = new FakeRuntime { IsActive = true };
			var region = new InteractionGCRegion(runtime, new ManualTimeProvider(), RegionTimeout, Budget, LohBudget);

			region.End(region.Begin());

			Assert.Equal(0, runtime.Starts);
			Assert.Equal(0, runtime.Ends);
			Assert.True(runtime.IsActive);
		}

		[Fact]
		public void DoesNotEndARegionTheRuntimeAlreadyEnded()
		{
			var runtime = new FakeRuntime();
			var region = new InteractionGCRegion(runtime, new ManualTimeProvider(), RegionTimeout, Budget, LohBudget);

			var token = region.Begin();
			// The interaction allocated more than the budget, so the runtime collected and left the region.
			runtime.IsActive = false;
			region.End(token);

			Assert.Equal(0, runtime.Ends);
		}

		[Fact]
		public void TimeoutEndsTheRegionAndIgnoresStaleTokens()
		{
			var runtime = new FakeRuntime();
			var time = new ManualTimeProvider();
			var region = new InteractionGCRegion(runtime, time, RegionTimeout, Budget, LohBudget);

			var stale = region.Begin();
			time.Fire();

			Assert.False(runtime.IsActive);
			Assert.Equal(1, runtime.Ends);

			var current = region.Begin();
			region.End(stale);

			Assert.True(runtime.IsActive);

			region.End(current);

			Assert.False(runtime.IsActive);
			Assert.Equal(2, runtime.Starts);
		}

		[Fact]
		public void StaleTimeoutCallbackDoesNotEndANewerInteraction()
		{
			var runtime = new FakeRuntime();
			var time = new ManualTimeProvider();
			var region = new InteractionGCRegion(runtime, time, RegionTimeout, Budget, LohBudget);

			var first = region.Begin();
			time.Advance(RegionTimeout); // the first interaction's timer is due, its callback is queued
			region.End(first);
			Assert.False(runtime.IsActive);

			var second = region.Begin();
			var started = time.GetTimestamp();
			var endsBeforeStale = runtime.Ends;
			Assert.True(runtime.IsActive);

			// The queued callback from the first interaction runs after the second Begin.
			time.Advance(TimeSpan.FromMilliseconds(300));
			time.DeliverQueuedCallback();

			Assert.True(runtime.IsActive);
			Assert.Equal(endsBeforeStale, runtime.Ends);
			Assert.Equal(TimeSpan.FromMilliseconds(4700), time.DueTime);

			var nested = region.Begin();
			region.End(nested);
			Assert.True(runtime.IsActive);
			Assert.Equal(TimeSpan.FromMilliseconds(4700), time.DueTime);

			time.Fire();

			Assert.Equal(RegionTimeout, time.GetElapsedTime(started));
			Assert.False(runtime.IsActive);
			Assert.Equal(endsBeforeStale + 1, runtime.Ends);
			Assert.Equal(2, runtime.Starts);

			region.End(second);
			Assert.Equal(endsBeforeStale + 1, runtime.Ends);
		}

		[Fact]
		public void EarlyCallbackWithFractionalMillisecondLeft()
		{
			var runtime = new FakeRuntime();
			var time = new ManualTimeProvider();
			var region = new InteractionGCRegion(runtime, time, RegionTimeout, Budget, LohBudget);

			var first = region.Begin();
			time.Advance(RegionTimeout);
			region.End(first);

			var second = region.Begin();
			// 0.25 ms before the second interaction's deadline.
			time.Advance(RegionTimeout - TimeSpan.FromTicks(2500));
			time.DeliverQueuedCallback();

			Assert.True(runtime.IsActive);
			Assert.Equal(TimeSpan.FromMilliseconds(1), time.DueTime);

			time.Fire();

			Assert.False(runtime.IsActive);
			Assert.Equal(2, runtime.Ends);

			region.End(second);
		}

		[Fact]
		public void EndingTheLastInteractionDisarmsTheTimeout()
		{
			var runtime = new FakeRuntime();
			var time = new ManualTimeProvider();
			var region = new InteractionGCRegion(runtime, time, RegionTimeout, Budget, LohBudget);

			region.End(region.Begin());
			Assert.Equal(Timeout.InfiniteTimeSpan, time.DueTime);

			region.Begin();
			Assert.Equal(RegionTimeout, time.DueTime);
		}

		[Fact]
		public void FailedStartStillTracksTheInteraction()
		{
			var runtime = new FakeRuntime { StartSucceeds = false };
			var region = new InteractionGCRegion(runtime, new ManualTimeProvider(), RegionTimeout, Budget, LohBudget);

			var first = region.Begin();
			runtime.StartSucceeds = true;
			var second = region.Begin();
			region.End(first);
			region.End(second);

			// Interactions that overlap the failed attempt don't retry; the next one does.
			Assert.Equal(1, runtime.Starts);
			region.End(region.Begin());
			Assert.Equal(2, runtime.Starts);
		}

		class FakeRuntime : InteractionGCRegion.INoGCRegionRuntime
		{
			public bool IsActive { get; set; }
			public bool StartSucceeds { get; set; } = true;
			public int Starts { get; private set; }
			public int Ends { get; private set; }
			public long LastBudget { get; private set; }
			public long LastLohBudget { get; private set; }

			public bool TryStart(long budget, long lohBudget)
			{
				Starts++;
				LastBudget = budget;
				LastLohBudget = lohBudget;
				IsActive = StartSucceeds;
				return StartSucceeds;
			}

			public void End()
			{
				Ends++;
				IsActive = false;
			}
		}

		class ManualTimeProvider : TimeProvider
		{
			TimerCallback _callback;
			object _state;
			TimeSpan _now;
			TimeSpan _dueAt;

			public TimeSpan DueTime { get; private set; } = Timeout.InfiniteTimeSpan;

			public override long TimestampFrequency => TimeSpan.TicksPerSecond;

			public override long GetTimestamp() => _now.Ticks;

			public void Advance(TimeSpan by) => _now += by;

			// Moves the clock to the timer's due time (when armed) and delivers its callback.
			public void Fire()
			{
				if (DueTime != Timeout.InfiniteTimeSpan)
					_now = _dueAt;
				_callback(_state);
			}

			// Delivers a callback the timer had already scheduled before it was re-armed, without moving the clock.
			public void DeliverQueuedCallback() => _callback(_state);

			public override ITimer CreateTimer(TimerCallback callback, object state, TimeSpan dueTime, TimeSpan period)
			{
				_callback = callback;
				_state = state;
				SetDueTime(dueTime);
				return new ManualTimer(this);
			}

			void SetDueTime(TimeSpan dueTime)
			{
				DueTime = dueTime;
				if (dueTime != Timeout.InfiniteTimeSpan)
					_dueAt = _now + dueTime;
			}

			sealed class ManualTimer : ITimer
			{
				readonly ManualTimeProvider _owner;

				public ManualTimer(ManualTimeProvider owner) => _owner = owner;

				public bool Change(TimeSpan dueTime, TimeSpan period)
				{
					_owner.SetDueTime(dueTime);
					return true;
				}

				public void Dispose() { }

				public global::System.Threading.Tasks.ValueTask DisposeAsync() => default;
			}
		}
	}
}
