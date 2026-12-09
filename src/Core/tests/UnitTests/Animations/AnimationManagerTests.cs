#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Animations;
using Xunit;

namespace Microsoft.Maui.UnitTests
{
	[Category(TestCategory.Animations)]
	public class AnimationManagerTests
	{
		[Theory]
		[InlineData(3)]
		[InlineData(100)]
		public void TickPreservesSnapshotAndInsertionOrder(int count)
		{
			var ticker = new TestTicker();
			using var manager = new AnimationManager(ticker);
			var order = new List<int>();
			var animations = new Animation[count];
			var added = new CallbackAnimation(() => order.Add(count));
			for (int i = 0; i < count; i++)
			{
				int index = i;
				animations[i] = new CallbackAnimation(() =>
				{
					order.Add(index);
					if (index == 0)
					{
						manager.Remove(animations[1]);
						manager.Add(added);
						manager.Add(added);
					}
				});
				manager.Add(animations[i]);
			}

			ticker.Fire!();
			Assert.Equal(count, order.Count);
			for (int i = 0; i < count; i++)
				Assert.Equal(i, order[i]);

			order.Clear();
			ticker.Fire!();
			Assert.Equal(count, order.Count);
			Assert.Equal(0, order[0]);
			for (int i = 1; i < count - 1; i++)
				Assert.Equal(i + 1, order[i]);
			Assert.Equal(count, order[count - 1]);
		}

		[Theory]
		[InlineData(0)]
		[InlineData(100)]
		public void NestedTickUsesItsOwnSnapshot(int additionalAnimations)
		{
			var ticker = new TestTicker();
			using var manager = new AnimationManager(ticker);
			var order = new List<int>();
			var added = new CallbackAnimation(() => order.Add(3));
			var second = new CallbackAnimation(() => order.Add(2));
			manager.Add(new CallbackAnimation(() =>
			{
				order.Add(1);
				manager.Remove(second);
				manager.Add(added);
				ticker.Fire!();
			}));
			manager.Add(second);
			for (int i = 0; i < additionalAnimations; i++)
				manager.Add(new CallbackAnimation(() => { }));

			ticker.Fire!();

			Assert.Equal(new[] { 1, 3, 2 }, order);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void FinishingManyAnimationsPreservesOrderAndStopsTicker(bool systemDisabled)
		{
			var ticker = new TestTicker();
			using var manager = new AnimationManager(ticker);
			var order = new List<int>();
			for (int i = 0; i < 100; i++)
			{
				int index = i;
				manager.Add(new CallbackAnimation(() => order.Add(index), finish: true));
			}

			ticker.SystemEnabled = !systemDisabled;
			ticker.Fire!();

			Assert.Equal(100, order.Count);
			for (int i = 0; i < 100; i++)
				Assert.Equal(i, order[i]);
			Assert.False(ticker.IsRunning);
		}

		[Fact]
		public void ForceFinishPreservesSnapshotWhenCallbacksRemoveAnimations()
		{
			var ticker = new TestTicker();
			using var manager = new AnimationManager(ticker);
			var order = new List<int>();
			var second = new CallbackAnimation(() => order.Add(2));
			manager.Add(new CallbackAnimation(() =>
			{
				order.Add(1);
				manager.Remove(second);
			}));
			manager.Add(second);
			ticker.SystemEnabled = false;

			ticker.Fire!();

			Assert.Equal(new[] { 1, 2 }, order);
			Assert.False(ticker.IsRunning);
		}

		[Fact]
		public void RemoveAndReAddMovesAnimationToEnd()
		{
			var ticker = new TestTicker();
			using var manager = new AnimationManager(ticker);
			var order = new List<int>();
			var animations = new Animation[100];
			for (int i = 0; i < animations.Length; i++)
			{
				int index = i;
				animations[i] = new CallbackAnimation(() => order.Add(index));
				manager.Add(animations[i]);
			}

			for (int i = 0; i < 90; i++)
				manager.Remove(animations[i]);
			for (int i = 0; i < 90; i++)
				manager.Add(animations[i]);

			ticker.Fire!();

			Assert.Equal(100, order.Count);
			for (int i = 0; i < 100; i++)
				Assert.Equal((i + 90) % 100, order[i]);
		}

		[Fact]
		public void IndexedTickKeepsSnapshotThenMovesReaddedAnimationToEnd()
		{
			const int count = 20;
			var ticker = new TestTicker();
			using var manager = new FixedStepAnimationManager(ticker);
			var order = new List<int>();
			var finished = new List<int>();
			var animations = new Animation[count];
			bool reordered = false;
			for (int i = 0; i < count; i++)
			{
				int index = i;
				void Step(double progress)
				{
					order.Add(index);
					if (index == 0 && !reordered)
					{
						reordered = true;
						manager.Remove(animations[1]);
						manager.Add(animations[1]);
					}
				}
				void Finish() => finished.Add(index);
				animations[i] = i % 2 == 0
					? new Animation(Step, duration: 3, finished: Finish)
					: new LerpingAnimation(Step, end: 3, finished: Finish);
				manager.Add(animations[i]);
			}

			ticker.Fire!();
			Assert.Equal(Enumerable.Range(0, count), order);

			order.Clear();
			ticker.Fire!();
			var reorderedIndexes = Enumerable.Range(2, count - 2).Prepend(0).Append(1);
			Assert.Equal(reorderedIndexes, order);
			Assert.Empty(finished);
			Assert.True(ticker.IsRunning);

			order.Clear();
			ticker.Fire!();
			Assert.Equal(reorderedIndexes, order);
			Assert.Equal(reorderedIndexes, finished);
			Assert.False(ticker.IsRunning);
		}

		sealed class FixedStepAnimationManager(ITicker ticker) : AnimationManager(ticker)
		{
			internal override double AdjustSpeed(double elapsedMilliseconds) => 1000;
		}

		[Theory]
		[InlineData(1)]
		[InlineData(10)]
		[InlineData(100)]
		[InlineData(1_000)]
		public void UnchangedTicksDoNotAllocateSnapshots(int count)
		{
			var ticker = new TestTicker();
			using var manager = new AnimationManager(ticker);
			for (int i = 0; i < count; i++)
				manager.Add(new CallbackAnimation(() => { }));

			ticker.Fire!();
			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				ticker.Fire!();
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
			GC.KeepAlive(manager);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RemovingNullLeavesIndexedAnimationsUnchanged(bool empty)
		{
			var ticker = new TestTicker();
			using var manager = new AnimationManager(ticker);
			var animations = new Animation[17];
			for (int i = 0; i < animations.Length; i++)
			{
				animations[i] = new Animation();
				manager.Add(animations[i]);
			}
			if (empty)
				foreach (var animation in animations)
					manager.Remove(animation);

			manager.Remove(null!);

			Assert.Equal(!empty, ticker.IsRunning);
			if (!empty)
			{
				foreach (var animation in animations[..^1])
					manager.Remove(animation);
				Assert.True(ticker.IsRunning);
				manager.Remove(animations[^1]);
				Assert.False(ticker.IsRunning);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void MutableEqualityAnimationIsRemovedAfterHashChanges(bool completes)
		{
			var ticker = new TestTicker();
			using var manager = new AnimationManager(ticker);
			var animations = new Animation[17];
			for (int i = 0; i < animations.Length; i++)
			{
				animations[i] = new Animation();
				manager.Add(animations[i]);
			}
			manager.Remove(animations[5]);

			int ticks = 0;
			var animation = new MutableEqualityAnimation(() => ticks++, completes);
			manager.Add(animation);
			animation.Id++;
			if (completes)
				ticker.Fire!();
			else
				manager.Remove(animation);

			foreach (var other in animations)
				manager.Remove(other);
			Assert.False(ticker.IsRunning);
			ticker.Fire!();
			Assert.Equal(completes ? 1 : 0, ticks);
		}

		[Fact]
		public void RemoveUsesFirstMatchWhenRegisteredAnimationsBecomeEqual()
		{
			var ticker = new TestTicker();
			using var manager = new AnimationManager(ticker);
			for (int i = 0; i < 17; i++)
				manager.Add(new Animation());

			var order = new List<int>();
			var first = new MutableEqualityAnimation(() => order.Add(1), false) { Id = 1 };
			var second = new MutableEqualityAnimation(() => order.Add(2), false) { Id = 2 };
			manager.Add(first);
			manager.Add(second);

			first.Id = second.Id;
			manager.Remove(second);
			ticker.Fire!();

			Assert.Equal(new[] { 2 }, order);
		}

		[Fact]
		public void DisposeDuringTickDoesNotChangeTheActiveSnapshot()
		{
			var ticker = new TestTicker();
			var manager = new AnimationManager(ticker);
			var order = new List<int>();
			manager.Add(new CallbackAnimation(() =>
			{
				order.Add(1);
				manager.Dispose();
			}));
			manager.Add(new CallbackAnimation(() => order.Add(2)));

			ticker.Fire!();

			Assert.Equal(new[] { 1, 2 }, order);
			Assert.Null(ticker.Fire);
			Assert.False(ticker.IsRunning);
		}

		class MutableEqualityAnimation(Action tick, bool finish) : CallbackAnimation(tick, finish)
		{
			public int Id { get; set; }
			public override bool Equals(object? obj) => obj is MutableEqualityAnimation other && Id == other.Id;
			public override int GetHashCode() => Id;
		}

		class CallbackAnimation : Animation
		{
			readonly Action _tick;
			readonly bool _finish;

			public CallbackAnimation(Action tick, bool finish = false)
			{
				_tick = tick;
				_finish = finish;
			}

			protected override void OnTick(double millisecondsSinceLastUpdate)
			{
				_tick();
				HasFinished = _finish;
			}

			public override void Update(double percent)
			{
				_tick();
				HasFinished = _finish;
			}
		}

		[Fact]
		public void DisposeReleasesOwnedTickerCallbackWithoutDisposingAnimation()
		{
			var ticker = new TestTicker();
			var manager = new AnimationManager(ticker);
			bool stepCalled = false;
			bool finishedCalled = false;
			var animation = new Animation(_ => stepCalled = true, duration: 10, finished: () => finishedCalled = true);

			manager.Add(animation);
			manager.Dispose();

			Assert.Null(ticker.Fire);
			Assert.False(ticker.IsRunning);
			Assert.Equal(1, ticker.StopCount);
			Assert.Equal(1, ticker.DisposeCount);
			Assert.False(animation.IsDisposed);
			Assert.NotNull(animation.Step);
			Assert.NotNull(animation.Finished);
			Assert.False(stepCalled);
			Assert.False(finishedCalled);
		}

		[Fact]
		public void DisposeReleasesAnimationPayloadWhenTickerOutlivesManager()
		{
			var ticker = new TestTicker();
			WeakReference<object> payload = CreateDisposedManagerPayload(ticker);

			CollectGarbage();

			Assert.False(payload.TryGetTarget(out _));
			GC.KeepAlive(ticker);
		}

		[Fact]
		public void DisposeRemovesOwnedCallbackFromMulticastDelegate()
		{
			var ticker = new TestTicker();
			var manager = new AnimationManager(ticker);
			bool stepCalled = false;
			int otherCallbackCount = 0;
			manager.Add(new Animation(_ => stepCalled = true, duration: 10));
			ticker.Fire += () => otherCallbackCount++;

			manager.Dispose();
			ticker.Fire?.Invoke();

			Assert.False(stepCalled);
			Assert.Equal(1, otherCallbackCount);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference<object> CreateDisposedManagerPayload(TestTicker ticker)
		{
			var payload = new object();
			var manager = new AnimationManager(ticker);
			manager.Add(new Animation(_ => GC.KeepAlive(payload), duration: 10));
			manager.Dispose();
			return new(payload);
		}

		static void CollectGarbage()
		{
			for (int i = 0; i < 3; i++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();
			}
		}

		class TestTicker : ITicker, IDisposable
		{
			public bool IsRunning { get; private set; }

			public bool SystemEnabled { get; set; } = true;

			public int MaxFps { get; set; } = 60;

			public Action? Fire { get; set; }

			public int DisposeCount { get; private set; }

			public int StopCount { get; private set; }

			public void Start()
			{
				IsRunning = true;
			}

			public void Stop()
			{
				StopCount++;
				IsRunning = false;
			}

			public void Dispose()
			{
				DisposeCount++;
			}
		}
	}
}
