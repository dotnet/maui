using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Animations;
using NSubstitute;
using Xunit;
using System.Collections.Generic;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.UnitTests;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class AnimationTests : BaseTestFixture
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void DirectManagerCommitPreservesConstructorTiming(bool explicitlySetDelay)
		{
			using var manager = new ManualAnimationManager();
			double? value = null;
			bool finished = false;
			var animation = new Animation(v => value = v, 0.5, 1, finished: () => finished = true);
			if (explicitlySetDelay)
				animation.StartDelay = 0.5;

			animation.Commit(manager);
			manager.Tick(250);
			Assert.Null(value);
			Assert.False(finished);
			manager.Tick(250);
			Assert.Equal(0.5, value);
			Assert.False(finished);
			manager.Tick(250);
			Assert.Equal(0.75, value);
			Assert.False(finished);
			manager.Tick(250);
			Assert.Equal(1, value);
			Assert.True(finished);
		}

		[Fact]
		public void ControlsCommitDoesNotTreatConstructorStartValueAsDelay()
		{
			using var manager = new ManualAnimationManager();
			var view = new BoxView { Handler = new AnimationReadyHandler<BlockingTicker>(manager) };
			double? value = null;
			bool finished = false;
			var animation = new Animation(v => value = v, 0.5, 1);

			animation.Commit(view, "constructor-start", length: 1000, finished: (_, _) => finished = true);

			Assert.Equal(0.5, value);
			manager.Tick(500);
			Assert.Equal(0.75, value);
			Assert.False(finished);
			manager.Tick(500);
			Assert.Equal(1, value);
			Assert.True(finished);
		}

		[Fact]
		public void ControlsCommitHonorsExplicitDelayAssignedThroughBaseReference()
		{
			using var manager = new ManualAnimationManager();
			var view = new BoxView { Handler = new AnimationReadyHandler<BlockingTicker>(manager) };
			double? value = null;
			var animation = new Animation(v => value = v, 0.5, 1);
			Microsoft.Maui.Animations.Animation baseAnimation = animation;
			baseAnimation.StartDelay = 0.5;

			animation.Commit(view, "explicit-delay", length: 1000);

			Assert.Null(value);
			manager.Tick(250);
			Assert.Null(value);
			manager.Tick(250);
			Assert.Equal(0.5, value);
			manager.Tick(1000);
			Assert.Equal(1, value);
			Assert.False(view.AnimationIsRunning("explicit-delay"));
		}

		[Theory]
		[InlineData(-0.5)]
		[InlineData(-2)]
		public void NegativeStartDelayRunsForFullCommittedDuration(double delay)
		{
			using var manager = new ManualAnimationManager();
			var view = new BoxView { Handler = new AnimationReadyHandler<BlockingTicker>(manager) };
			double value = -1;
			bool finished = false;
			var animation = new Animation(v => value = v) { StartDelay = delay };

			animation.Commit(view, "negative-delay", length: 1000, finished: (_, canceled) =>
			{
				Assert.False(canceled);
				finished = true;
			});

			Assert.Equal(0, value);
			manager.Tick(16);
			Assert.Equal(0.016, value, precision: 6);
			manager.Tick(484);
			Assert.Equal(0.5, value);
			Assert.False(finished);
			Assert.True(view.AnimationIsRunning("negative-delay"));
			manager.Tick(499);
			Assert.False(finished);
			manager.Tick(1);
			Assert.Equal(1, value);
			Assert.True(finished);
			Assert.False(view.AnimationIsRunning("negative-delay"));
		}

		[Theory]
		[InlineData(double.NaN)]
		[InlineData(double.PositiveInfinity)]
		[InlineData(double.NegativeInfinity)]
		[InlineData(double.MaxValue)]
		[InlineData(double.MinValue)]
		public void ControlsCommitRejectsNonFiniteStartDelayBeforeRegistrationOrReplacement(double delay)
		{
			using var manager = new ManualAnimationManager();
			var view = new BoxView { Handler = new AnimationReadyHandler<BlockingTicker>(manager) };
			bool stepCalled = false;
			var animation = new Animation(_ => stepCalled = true) { StartDelay = delay };

			Assert.Throws<ArgumentOutOfRangeException>(() => animation.Commit(view, "invalid-delay"));

			Assert.False(stepCalled);
			Assert.False(view.AnimationIsRunning("invalid-delay"));

			double value = 0;
			bool finished = false;
			var running = new Animation(v => value = v);
			running.Commit(view, "invalid-delay", length: 1000, finished: (_, canceled) =>
			{
				Assert.False(canceled);
				finished = true;
			});
			manager.Tick(500);
			Assert.Equal(0.5, value);

			Assert.Throws<ArgumentOutOfRangeException>(() => animation.Commit(view, "invalid-delay"));

			Assert.False(stepCalled);
			Assert.False(finished);
			Assert.True(view.AnimationIsRunning("invalid-delay"));
			manager.Tick(500);
			Assert.Equal(1, value);
			Assert.True(finished);
			Assert.False(view.AnimationIsRunning("invalid-delay"));
		}

		[Theory]
		[InlineData("Add", false)]
		[InlineData("Add", true)]
		[InlineData("Insert", false)]
		[InlineData("Insert", true)]
		[InlineData("WithConcurrent", false)]
		[InlineData("WithConcurrent", true)]
		[InlineData("WithConcurrentCallback", false)]
		[InlineData("WithConcurrentCallback", true)]
		[InlineData("CoreAdd", false)]
		[InlineData("CoreAdd", true)]
		public void ChildPlacementDoesNotChangeStandaloneDelay(string placement, bool hasExplicitDelay)
		{
			using var manager = new ManualAnimationManager();
			var view = new BoxView { Handler = new AnimationReadyHandler<BlockingTicker>(manager) };
			double? value = null;
			var child = new Animation(v => value = v);
			if (hasExplicitDelay)
				child.StartDelay = 0.25;

			var parent = new Animation();
			switch (placement)
			{
				case "Add":
					parent.Add(0.5, 1, child);
					break;
				case "Insert":
					parent.Insert(0.5, 1, child);
					break;
				case "WithConcurrent":
					parent.WithConcurrent(child, 0.5, 1);
					break;
				case "WithConcurrentCallback":
					parent.WithConcurrent(v => value = v, beginAt: 0.5, finishAt: 1);
					foreach (Animation animation in parent)
						child = animation;
					if (hasExplicitDelay)
						child.StartDelay = 0.25;
					break;
				case "CoreAdd":
					((Microsoft.Maui.Animations.Animation)parent).Add(0.5, 1, child);
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(placement));
			}

			child.Commit(view, "standalone", length: 1000);

			if (hasExplicitDelay)
			{
				Assert.Null(value);
				manager.Tick(125);
				Assert.Null(value);
				manager.Tick(125);
			}

			Assert.Equal(0, value);
			manager.Tick(500);
			Assert.Equal(0.5, value);
			manager.Tick(500);
			Assert.Equal(1, value);
			Assert.False(view.AnimationIsRunning("standalone"));
		}

		[Fact]
		public void ConcurrentChildRetainsParentRelativeTimingWithStandaloneDelay()
		{
			double? value = null;
			var child = new Animation(v => value = v) { StartDelay = 0.25 };
			var parent = new Animation().WithConcurrent(child, 0.5, 1);
			var callback = parent.GetCallback();

			callback(0.25);
			Assert.Null(value);
			callback(0.5);
			Assert.Null(value);
			callback(0.75);
			Assert.Equal(0.5, value);
			callback(1);
			Assert.Equal(1, value);
		}

		[Theory]
		[InlineData(0, 0)]
		[InlineData(0.5, 500)]
		[InlineData(0.5, 501)]
		public void ZeroDurationAnimationFinishesOnFirstTickAtOrAfterDelay(double delay, double elapsed)
		{
			using var manager = new ManualAnimationManager();
			var view = new BoxView { Handler = new AnimationReadyHandler<BlockingTicker>(manager) };
			double? value = null;
			bool finished = false;
			bool receivedNaN = false;
			var animation = new Animation(v =>
			{
				receivedNaN |= double.IsNaN(v);
				value = v;
			}) { StartDelay = delay };

			animation.Commit(view, "zero-duration", length: 0, finished: (_, _) => finished = true);

			if (delay > 0)
			{
				manager.Tick(499);
				Assert.Null(value);
				Assert.False(finished);
				manager.Tick(elapsed - 499);
			}
			else
			{
				manager.Tick(elapsed);
			}

			Assert.False(receivedNaN);
			Assert.Equal(1, value);
			Assert.True(finished);
			Assert.False(view.AnimationIsRunning("zero-duration"));
		}

		[Theory]
		[InlineData(0, 0)]
		[InlineData(10, 0)]
		[InlineData(0, 0.5)]
		[InlineData(10, 0.5)]
		public void CommittedAnimationHonorsStartDelay(double start, double delay)
		{
			using var manager = new ManualAnimationManager();
			var view = new BoxView { Handler = new AnimationReadyHandler<BlockingTicker>(manager) };
			double? value = null;
			bool finished = false;
			var animation = new Animation(v => value = v, start, start + 20) { StartDelay = delay };

			animation.Commit(view, "delayed", length: 1000, easing: Easing.CubicIn,
				finished: (_, canceled) =>
				{
					Assert.False(canceled);
					finished = true;
				});

			if (delay > 0)
			{
				Assert.Null(value);
				manager.Tick(250);
				Assert.Null(value);
				Assert.False(finished);
				Assert.True(view.AnimationIsRunning("delayed"));
				manager.Tick(250);
			}

			Assert.Equal(start, value);
			manager.Tick(500);
			Assert.Equal(start + 2.5, value);
			Assert.False(finished);
			manager.Tick(500);
			Assert.Equal(start + 20, value);
			Assert.True(finished);
			Assert.False(view.AnimationIsRunning("delayed"));
		}

		[Fact]
		public void DelayedAnimationRepeatsWithChildTimingPreserved()
		{
			using var manager = new ManualAnimationManager();
			var view = new BoxView { Handler = new AnimationReadyHandler<BlockingTicker>(manager) };
			double? value = null;
			int completed = 0;
			var animation = new Animation { StartDelay = 0.5 };
			animation.Add(0.5, 1, new Animation(v => value = v));
			animation.Commit(view, "delayed", length: 1000, repeat: () => ++completed < 2);

			for (int iteration = 0; iteration < 2; iteration++)
			{
				value = null;
				manager.Tick(500);
				Assert.Null(value);
				manager.Tick(500);
				Assert.Null(value);
				manager.Tick(250);
				Assert.Equal(0.5, value);
				manager.Tick(250);
				Assert.Equal(1, value);
				Assert.Equal(iteration + 1, completed);
			}

			Assert.False(view.AnimationIsRunning("delayed"));
		}

		[Fact]
		public void DelayedAnimationCanBeAbortedBeforeStarting()
		{
			using var manager = new ManualAnimationManager();
			var view = new BoxView { Handler = new AnimationReadyHandler<BlockingTicker>(manager) };
			bool stepCalled = false;
			bool canceled = false;
			var animation = new Animation(_ => stepCalled = true) { StartDelay = 1 };
			animation.Commit(view, "delayed", finished: (_, wasCanceled) => canceled = wasCanceled);

			manager.Tick(500);
			Assert.True(view.AbortAnimation("delayed"));
			manager.Tick(1000);

			Assert.False(stepCalled);
			Assert.True(canceled);
			Assert.False(view.AnimationIsRunning("delayed"));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void DisablingAnimationsSkipsStartDelay(bool disableWhileWaiting)
		{
			using var manager = new ManualAnimationManager();
			var view = new BoxView { Handler = new AnimationReadyHandler<BlockingTicker>(manager) };
			double? value = null;
			bool finished = false;
			var animation = new Animation(v => value = v) { StartDelay = 10 };
			if (!disableWhileWaiting)
				manager.Ticker.SystemEnabled.Returns(false);

			animation.Commit(view, "delayed", finished: (_, _) => finished = true);

			if (disableWhileWaiting)
			{
				manager.Tick(500);
				Assert.Null(value);
				manager.Ticker.SystemEnabled.Returns(false);
				manager.Tick(0);
			}

			Assert.Equal(1, value);
			Assert.True(finished);
			Assert.False(view.AnimationIsRunning("delayed"));
		}

		sealed class ManualAnimationManager : AnimationManager
		{
			double _elapsed;

			public ManualAnimationManager() : base(Substitute.For<ITicker>())
			{
				Ticker.SystemEnabled.Returns(true);
				Ticker.IsRunning.Returns(true);
			}

			public void Tick(double milliseconds)
			{
				_elapsed = milliseconds;
				Ticker.Fire();
			}

			internal override double AdjustSpeed(double elapsedMilliseconds) => _elapsed;
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void AnimationWithDisabledTickerDoesNotRetainCallback(bool useAdd)
		{
			using var manager = new AnimationManager(new DisabledTicker());

			var id = AddAnimation(manager, useAdd, null);

			Assert.False(AnimationExtensions.HasTweener(id));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void AnimationWithDisposedManagerDoesNotRetainCallback(bool useAdd)
		{
			var manager = new AnimationManager(new Ticker()) { AutoStartTicker = false };
			manager.Dispose();

			var id = AddAnimation(manager, useAdd, null);

			Assert.False(AnimationExtensions.HasTweener(id));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void DisposingNonStartingManagerReleasesCallback(bool useAdd)
		{
			var (manager, id, payload) = CreateDisposedManagerPayload(useAdd);

			CollectGarbage();

			Assert.False(payload.IsAlive);
			Assert.False(AnimationExtensions.HasTweener(id));
			GC.KeepAlive(manager);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static (AnimationManager Manager, int Id, WeakReference Payload) CreateDisposedManagerPayload(bool useAdd)
		{
			var payload = new object();
			var payloadReference = new WeakReference(payload);
			using var manager = new AnimationManager(new Ticker()) { AutoStartTicker = false };

			var id = AddAnimation(manager, useAdd, payload);

			return (manager, id, payloadReference);
		}

		static int AddAnimation(
			IAnimationManager manager,
			bool useAdd,
			object payload)
		{
			if (useAdd)
			{
				return AnimationExtensions.Add(manager, _ =>
				{
					GC.KeepAlive(payload);
				});
			}

			return AnimationExtensions.Insert(manager, _ =>
			{
				GC.KeepAlive(payload);
				return true;
			});
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static void CollectGarbage()
		{
			for (var iteration = 0; iteration < 3; iteration++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();
			}
		}

		sealed class DisabledTicker : Ticker
		{
			public DisabledTicker()
			{
				SystemEnabled = false;
			}
		}

		[Fact]
		//https://bugzilla.xamarin.com/show_bug.cgi?id=51424
		public async Task AnimationRepeats()
		{
			var box = AnimationReadyHandler.Prepare(new BoxView());
			Assert.Equal(0d, box.Rotation);
			var sb = new Animation();
			var animcount = 0;
			var rot45 = new Animation(d =>
			{
				box.Rotation = d;
				if (d > 44)
					animcount++;
			}, box.Rotation, box.Rotation + 45);
			sb.Add(0, .5, rot45);
			Assert.Equal(0d, box.Rotation);

			var i = 0;
			sb.Commit(box, "foo", length: 100, repeat: () => ++i < 2);

			await Task.Delay(1000);
			Assert.Equal(2, animcount);
		}

		[Fact]
		public async Task FadeToAsyncWithPreCanceledTokenReturnsImmediately()
		{
			var box = AnimationReadyHandler<AsyncTicker>.Prepare(new BoxView());
			box.Opacity = 1;

			// Create an already canceled token
			using var cts = new CancellationTokenSource();
			cts.Cancel();

			// Animation should return immediately
			var wasCanceled = await box.FadeToAsync(0, 2000, null, cts.Token);

			// Should report canceled
			Assert.True(wasCanceled);

			// Opacity should not have changed
			Assert.Equal(1d, box.Opacity);
		}

		[Fact]
		public async Task RotateToAsyncWithPreCanceledTokenReturnsImmediately()
		{
			var box = AnimationReadyHandler<AsyncTicker>.Prepare(new BoxView());
			box.Rotation = 0;

			// Create an already canceled token
			using var cts = new CancellationTokenSource();
			cts.Cancel();

			// Animation should return immediately
			var wasCanceled = await box.RotateToAsync(360, 2000, null, cts.Token);

			// Should report canceled
			Assert.True(wasCanceled);

			// Rotation should not have changed
			Assert.Equal(0d, box.Rotation);
		}

		[Fact]
		public async Task TranslateToAsyncWithPreCanceledTokenReturnsImmediately()
		{
			var box = AnimationReadyHandler<AsyncTicker>.Prepare(new BoxView());
			box.TranslationX = 0;
			box.TranslationY = 0;

			// Create an already canceled token
			using var cts = new CancellationTokenSource();
			cts.Cancel();

			// Animation should return immediately
			var wasCanceled = await box.TranslateToAsync(100, 100, 2000, null, cts.Token);

			// Should report canceled
			Assert.True(wasCanceled);

			// Translation should not have changed
			Assert.Equal(0d, box.TranslationX);
			Assert.Equal(0d, box.TranslationY);
		}

		[Fact]
		public async Task ScaleToAsyncWithPreCanceledTokenReturnsImmediately()
		{
			var box = AnimationReadyHandler<AsyncTicker>.Prepare(new BoxView());
			box.Scale = 1;

			// Create an already canceled token
			using var cts = new CancellationTokenSource();
			cts.Cancel();

			// Animation should return immediately
			var wasCanceled = await box.ScaleToAsync(5, 2000, null, cts.Token);

			// Should report canceled
			Assert.True(wasCanceled);

			// Scale should not have changed
			Assert.Equal(1d, box.Scale);
		}

		[Fact]
		public async Task FadeToAsyncWithoutCancellationCompletesNormally()
		{
			var box = AnimationReadyHandler<AsyncTicker>.Prepare(new BoxView());
			box.Opacity = 1;

			// Run animation without cancellation
			var wasCanceled = await box.FadeToAsync(0, 100);

			// Should report not canceled (completed normally)
			Assert.False(wasCanceled);

			// Opacity should have reached the target value
			Assert.Equal(0d, box.Opacity);
		}

		[Fact]
		public async Task RotateToAsyncWithDefaultCancellationTokenCompletesNormally()
		{
			var box = AnimationReadyHandler<AsyncTicker>.Prepare(new BoxView());
			box.Rotation = 0;

			// Run animation with default (none) cancellation token
			var wasCanceled = await box.RotateToAsync(90, 100, null, default);

			// Should report not canceled
			Assert.False(wasCanceled);

			// Rotation should have reached the target value
			Assert.Equal(90d, box.Rotation);
		}

		[Fact]
		public async Task ScaleToAsyncCompletesNormally()
		{
			var box = AnimationReadyHandler<AsyncTicker>.Prepare(new BoxView());
			box.Scale = 1;

			// Run animation to completion
			var wasCanceled = await box.ScaleToAsync(2, 100);

			// Should report not canceled
			Assert.False(wasCanceled);

			// Scale should have reached the target value
			Assert.Equal(2d, box.Scale);
		}

		[Fact]
		public async Task TranslateToAsyncCompletesNormally()
		{
			var box = AnimationReadyHandler<AsyncTicker>.Prepare(new BoxView());
			box.TranslationX = 0;
			box.TranslationY = 0;

			// Run animation to completion
			var wasCanceled = await box.TranslateToAsync(50, 50, 100);

			// Should report not canceled
			Assert.False(wasCanceled);

			// Translation should have reached the target values
			Assert.Equal(50d, box.TranslationX);
			Assert.Equal(50d, box.TranslationY);
		}

		[Fact]
		public async Task RotateXToAsyncWithPreCanceledTokenReturnsImmediately()
		{
			var box = AnimationReadyHandler<AsyncTicker>.Prepare(new BoxView());
			box.RotationX = 0;

			// Create an already canceled token
			using var cts = new CancellationTokenSource();
			cts.Cancel();

			// Animation should return immediately
			var wasCanceled = await box.RotateXToAsync(45, 2000, null, cts.Token);

			// Should report canceled
			Assert.True(wasCanceled);

			// RotationX should not have changed
			Assert.Equal(0d, box.RotationX);
		}

		[Fact]
		public async Task RotateYToAsyncWithPreCanceledTokenReturnsImmediately()
		{
			var box = AnimationReadyHandler<AsyncTicker>.Prepare(new BoxView());
			box.RotationY = 0;

			// Create an already canceled token
			using var cts = new CancellationTokenSource();
			cts.Cancel();

			// Animation should return immediately
			var wasCanceled = await box.RotateYToAsync(45, 2000, null, cts.Token);

			// Should report canceled
			Assert.True(wasCanceled);

			// RotationY should not have changed
			Assert.Equal(0d, box.RotationY);
		}

		[Fact]
		public async Task ScaleXToAsyncWithPreCanceledTokenReturnsImmediately()
		{
			var box = AnimationReadyHandler<AsyncTicker>.Prepare(new BoxView());
			box.ScaleX = 1;

			// Create an already canceled token
			using var cts = new CancellationTokenSource();
			cts.Cancel();

			// Animation should return immediately
			var wasCanceled = await box.ScaleXToAsync(3, 2000, null, cts.Token);

			// Should report canceled
			Assert.True(wasCanceled);

			// ScaleX should not have changed
			Assert.Equal(1d, box.ScaleX);
		}

		[Fact]
		public async Task ScaleYToAsyncWithPreCanceledTokenReturnsImmediately()
		{
			var box = AnimationReadyHandler<AsyncTicker>.Prepare(new BoxView());
			box.ScaleY = 1;

			// Create an already canceled token
			using var cts = new CancellationTokenSource();
			cts.Cancel();

			// Animation should return immediately
			var wasCanceled = await box.ScaleYToAsync(3, 2000, null, cts.Token);

			// Should report canceled
			Assert.True(wasCanceled);

			// ScaleY should not have changed
			Assert.Equal(1d, box.ScaleY);
		}

		[Fact]
		public async Task RelRotateToAsyncWithPreCanceledTokenReturnsImmediately()
		{
			var box = AnimationReadyHandler<AsyncTicker>.Prepare(new BoxView());
			box.Rotation = 45;

			// Create an already canceled token
			using var cts = new CancellationTokenSource();
			cts.Cancel();

			// Animation should return immediately
			var wasCanceled = await box.RelRotateToAsync(90, 2000, null, cts.Token);

			// Should report canceled
			Assert.True(wasCanceled);

			// Rotation should not have changed (should still be 45, not 135)
			Assert.Equal(45d, box.Rotation);
		}

		[Fact]
		public async Task RelScaleToAsyncWithPreCanceledTokenReturnsImmediately()
		{
			var box = AnimationReadyHandler<AsyncTicker>.Prepare(new BoxView());
			box.Scale = 2;

			// Create an already canceled token
			using var cts = new CancellationTokenSource();
			cts.Cancel();

			// Animation should return immediately
			var wasCanceled = await box.RelScaleToAsync(1, 2000, null, cts.Token);

			// Should report canceled
			Assert.True(wasCanceled);

			// Scale should not have changed (should still be 2, not 3)
			Assert.Equal(2d, box.Scale);
		}

		[Fact]
		public async Task FadeToAsyncCanceledMidFlightReturnsCanceled()
		{
			var box = AnimationReadyHandler<AsyncTicker>.Prepare(new BoxView());
			box.Opacity = 1;

			using var cts = new CancellationTokenSource();

			// Start a long animation (10 seconds) and cancel it after a short delay
			var animationTask = box.FadeToAsync(0, 10_000, null, cts.Token);

			// Let a few frames run so the animation is mid-flight
			// Poll until opacity actually changes (avoids fixed-delay flakiness on loaded CI machines)
			var sw = System.Diagnostics.Stopwatch.StartNew();
			while (box.Opacity >= 1d && sw.ElapsedMilliseconds < 5000)
				await Task.Delay(32);

			// Verify it hasn't completed yet
			Assert.False(animationTask.IsCompleted, "Animation should still be running");

			// Opacity should have moved somewhat (animation is running)
			Assert.True(box.Opacity < 1d, $"Expected opacity to have decreased from 1, but was {box.Opacity}");

			// Cancel mid-flight
			cts.Cancel();

			var wasCanceled = await animationTask;

			// Should report canceled
			Assert.True(wasCanceled);

			// Opacity should be between 0 and 1 (stopped mid-flight, not reached target)
			Assert.True(box.Opacity < 1d, "Opacity should not have reset to start value");
			Assert.True(box.Opacity > 0d, "Opacity should not have reached target value 0");
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SynchronousCompletionDoesNotRetainCallback(bool useAdd)
		{
			var ticker = Substitute.For<ITicker>();
			ticker.SystemEnabled.Returns(true);
			ticker.When(t => t.Stop()).Do(_ => ticker.IsRunning.Returns(false));
			ticker.When(t => t.Start()).Do(_ =>
			{
				ticker.IsRunning.Returns(true);
				for (int frame = 0; frame < 64 && ticker.IsRunning; frame++)
					ticker.Fire.Invoke();
			});
			using var manager = new TestAnimationManager(ticker);

			var id = useAdd
				? AnimationExtensions.Add(manager, _ => { })
				: AnimationExtensions.Insert(manager, _ => false);

			Assert.False(ticker.IsRunning);
			Assert.False(AnimationExtensions.HasTweener(id));
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, false, true)]
		[InlineData(true, false, true)]
		[InlineData(false, true, false)]
		[InlineData(true, true, false)]
		public void CancelingOldAnimationDoesNotCancelReplacement(bool translate, bool cancelOnUiThread, bool replacementHasToken)
		{
			RunWithQueuedAnimationDispatcher((box, manager, posted) =>
			{
				using var cts = new CancellationTokenSource();
				using var replacementCts = new CancellationTokenSource();
				var first = StartTokenAnimation(box, translate, false, cts.Token);
				manager.Ticker.Fire();
				Assert.False(first.IsCompleted);

				if (cancelOnUiThread)
					cts.Cancel();
				else
					CancelOnWorkerThread(cts);

				Assert.Equal(cancelOnUiThread ? 0 : 1, posted.Count);
				var second = StartTokenAnimation(box, translate, true,
					replacementHasToken ? replacementCts.Token : CancellationToken.None);
				Assert.True(first.IsCompleted);
				Assert.True(first.Result);

				while (posted.TryDequeue(out var action))
					action();

				Assert.False(second.IsCompleted);
				for (var frame = 0; frame < 30; frame++)
					manager.Ticker.Fire();

				Assert.True(second.IsCompleted);
				Assert.False(second.Result);
				Assert.Equal(translate ? 200d : 1d, translate ? box.TranslationX : box.Opacity);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void QueuedCancellationStillCancelsOriginalAnimation(bool translate)
		{
			RunWithQueuedAnimationDispatcher((box, manager, posted) =>
			{
				using var cts = new CancellationTokenSource();
				var animation = StartTokenAnimation(box, translate, false, cts.Token);
				manager.Ticker.Fire();
				var value = translate ? box.TranslationX : box.Opacity;

				CancelOnWorkerThread(cts);
				Assert.False(animation.IsCompleted);
				Assert.Single(posted);

				posted.Dequeue()();

				Assert.True(animation.IsCompleted);
				Assert.True(animation.Result);
				Assert.Equal(value, translate ? box.TranslationX : box.Opacity);
			});
		}

		static Task<bool> StartTokenAnimation(BoxView box, bool translate, bool replacement, CancellationToken token) =>
			translate
				? box.TranslateToAsync(replacement ? 200 : 100, 0, replacement ? 300u : 2000u, Easing.Linear, token)
				: box.FadeToAsync(replacement ? 1 : 0, replacement ? 300u : 2000u, Easing.Linear, token);

		static void CancelOnWorkerThread(CancellationTokenSource cts)
		{
			// Keep dispatched work queued until the test thread starts the replacement.
			var thread = new Thread(cts.Cancel);
			thread.Start();
			thread.Join();
		}

		static void RunWithQueuedAnimationDispatcher(Action<BoxView, TestAnimationManager, Queue<Action>> test)
		{
			var uiThreadId = Environment.CurrentManagedThreadId;
			var posted = new Queue<Action>();
			var previousIsInvokeRequired = DispatcherProviderStubOptions.IsInvokeRequired;
			var previousInvokeOnMainThread = DispatcherProviderStubOptions.InvokeOnMainThread;
			DispatcherProviderStubOptions.IsInvokeRequired = () => Environment.CurrentManagedThreadId != uiThreadId;
			DispatcherProviderStubOptions.InvokeOnMainThread = posted.Enqueue;
			DispatcherProvider.SetCurrent(new DispatcherProviderStub());

			using var manager = new TestAnimationManager(new ManualTicker()) { AutoStartTicker = false };
			var box = new BoxView { Opacity = 1, Handler = new AnimationReadyHandler<Ticker>(manager) };
			try
			{
				test(box, manager, posted);
			}
			finally
			{
				box.CancelAnimations();
				DispatcherProviderStubOptions.IsInvokeRequired = previousIsInvokeRequired;
				DispatcherProviderStubOptions.InvokeOnMainThread = previousInvokeOnMainThread;
				DispatcherProvider.SetCurrent(new DispatcherProviderStub());
			}
		}

		sealed class ManualTicker : Ticker
		{
			bool _isRunning;

			public override bool IsRunning => _isRunning;

			public override void Start() => _isRunning = true;

			public override void Stop() => _isRunning = false;
		}
	}
}