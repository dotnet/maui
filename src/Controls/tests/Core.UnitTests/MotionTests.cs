using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Animations;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class MotionTests : BaseTestFixture
	{
		[Fact]
		public void ZeroLengthTweenCompletingInsideAddDoesNotRestartTicker()
		{
			var ticker = Substitute.For<ITicker>();
			ticker.SystemEnabled.Returns(true);
			ticker.When(t => t.Stop()).Do(_ => ticker.IsRunning.Returns(false));
			ticker.When(t => t.Start()).Do(_ =>
			{
				ticker.IsRunning.Returns(true);
				ticker.Fire.Invoke();
			});
			using var manager = new AnimationManager(ticker) { SpeedModifier = 0 };
			var tweener = new Tweener(0, manager);
			var values = new List<double>();
			int finished = 0;
			tweener.ValueUpdated += (sender, args) => values.Add(tweener.Value);
			tweener.Finished += (sender, args) => finished++;

			tweener.Start();

			Assert.Equal(new[] { 1.0 }, values);
			Assert.Equal(1, finished);
			Assert.False(ticker.IsRunning);
			ticker.Received(1).Start();
		}

		[Fact]
		public void PositiveLengthTweenStopsTickerBeforeFinishedCallback()
		{
			var ticker = Substitute.For<ITicker>();
			ticker.SystemEnabled.Returns(true);
			ticker.When(t => t.Stop()).Do(_ => ticker.IsRunning.Returns(false));
			ticker.When(t => t.Start()).Do(_ => ticker.IsRunning.Returns(true));
			using var manager = new TestAnimationManager(ticker);
			var view = new BoxView { Handler = new AnimationReadyHandler<Ticker>(manager) };
			bool tickerRunningWhenFinished = true;

			view.Animate("finish", static _ => { }, length: 16,
				finished: (_, _) => tickerRunningWhenFinished = ticker.IsRunning);
			ticker.Fire.Invoke();

			Assert.False(tickerRunningWhenFinished);
			Assert.False(ticker.IsRunning);
		}

		[Fact]
		public void RestartingTweenInFinishedHandlerRetainsNewAnimation()
		{
			var ticker = Substitute.For<ITicker>();
			ticker.SystemEnabled.Returns(true);
			ticker.When(t => t.Stop()).Do(_ => ticker.IsRunning.Returns(false));
			ticker.When(t => t.Start()).Do(_ => ticker.IsRunning.Returns(true));
			using var manager = new TestAnimationManager(ticker);
			var tweener = new Tweener(16, manager);
			int finished = 0;
			tweener.Finished += (_, _) =>
			{
				if (++finished == 1)
					tweener.Start();
			};

			tweener.Start();
			ticker.Fire.Invoke();

			Assert.Equal(1, finished);
			Assert.True(ticker.IsRunning);

			ticker.Fire.Invoke();

			Assert.Equal(2, finished);
			Assert.False(ticker.IsRunning);
		}

		[Theory]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(false, false)]
		public void ZeroLengthRepeatWaitsForNextTick(bool abort, bool reportRunningDuringStart)
		{
			var ticker = Substitute.For<ITicker>();
			ticker.SystemEnabled.Returns(true);
			ticker.When(t => t.Stop()).Do(_ => ticker.IsRunning.Returns(false));
			ticker.When(t => t.Start()).Do(_ =>
			{
				ticker.IsRunning.Returns(reportRunningDuringStart);
				ticker.Fire.Invoke();
				if (!reportRunningDuringStart)
					ticker.IsRunning.Returns(true);
			});
			using var manager = new AnimationManager(ticker) { SpeedModifier = 0 };
			var view = new BoxView { Handler = new AnimationReadyHandler<Ticker>(manager) };
			var completions = new List<bool>();
			const string name = "repeat";

			view.Animate(name, static _ => { }, length: 0,
				finished: (_, canceled) => completions.Add(canceled),
				repeat: () => completions.Count == 0);

			Assert.Equal(new[] { false }, completions);
			Assert.True(ticker.IsRunning);
			ticker.Received(1).Start();

			if (abort)
				Assert.True(view.AbortAnimation(name));
			else
				ticker.Fire.Invoke();

			Assert.Equal(new[] { false, abort }, completions);
			Assert.False(ticker.IsRunning);
			Assert.False(view.AnimationIsRunning(name));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RepeatDoesNotRestartAfterFinishedCallbackAbortsOrReplacesAnimation(bool replace)
		{
			var ticker = Substitute.For<ITicker>();
			ticker.SystemEnabled.Returns(true);
			ticker.When(t => t.Stop()).Do(_ => ticker.IsRunning.Returns(false));
			ticker.When(t => t.Start()).Do(_ => ticker.IsRunning.Returns(true));
			using var manager = new TestAnimationManager(ticker);
			// A stale tweener can register again without notifying its former owner.
			var registrations = Substitute.For<IAnimationManager>();
			registrations.Ticker.Returns(ticker);
			registrations.When(m => m.Add(Arg.Any<Microsoft.Maui.Animations.Animation>()))
				.Do(call => manager.Add(call.Arg<Microsoft.Maui.Animations.Animation>()));
			registrations.When(m => m.Remove(Arg.Any<Microsoft.Maui.Animations.Animation>()))
				.Do(call => manager.Remove(call.Arg<Microsoft.Maui.Animations.Animation>()));
			var view = new BoxView { Handler = new AnimationReadyHandler<Ticker>(registrations) };
			const string name = "repeat";
			var originalCompletions = new List<bool>();
			var replacementCompletions = new List<bool>();

			try
			{
				view.Animate(name, static _ => { }, length: 0, repeat: static () => true,
					finished: (_, canceled) =>
					{
						originalCompletions.Add(canceled);
						if (canceled)
							return;

						if (replace)
							view.Animate(name, static _ => { }, length: 16,
								finished: (_, replacementCanceled) => replacementCompletions.Add(replacementCanceled));
						else
							Assert.True(view.AbortAnimation(name));
					});

				ticker.Fire.Invoke();

				Assert.Equal(new[] { false, true }, originalCompletions);
				registrations.Received(replace ? 2 : 1).Add(Arg.Any<Microsoft.Maui.Animations.Animation>());
				Assert.Equal(replace, view.AnimationIsRunning(name));
				Assert.Equal(replace, ticker.IsRunning);
				Assert.Empty(replacementCompletions);

				if (replace)
				{
					ticker.Fire.Invoke();
					Assert.Equal(new[] { false }, replacementCompletions);
					Assert.False(view.AnimationIsRunning(name));
					Assert.False(ticker.IsRunning);
				}
			}
			finally
			{
				view.AbortAnimation(name);
			}
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(16)]
		public void ZeroLengthTweenCompletesOnFirstFrame(double elapsedMilliseconds)
		{
			var animations = Substitute.For<IAnimationManager>();
			var ticker = Substitute.For<ITicker>();
			animations.Ticker.Returns(ticker);
			ticker.SystemEnabled.Returns(true);

			Microsoft.Maui.Animations.Animation animation = null;
			animations.When(manager => manager.Add(Arg.Any<Microsoft.Maui.Animations.Animation>()))
				.Do(call => animation = call.Arg<Microsoft.Maui.Animations.Animation>());
			ticker.When(t => t.Start()).Do(_ => animation.Tick(elapsedMilliseconds));

			var tweener = new Tweener(0, animations);
			var values = new List<double>();
			bool finished = false;
			tweener.ValueUpdated += (sender, args) => values.Add(tweener.Value);
			tweener.Finished += (sender, args) => finished = true;

			tweener.Start();

			Assert.Equal(new[] { 1.0 }, values);
			Assert.True(finished);
			Assert.True(animation.HasFinished);
		}

		[Fact]
		public void TestLinearTween()
		{
			var animations = new TestAnimationManager();
			var tweener = new Tweener(250, animations);

			double value = 0;
			int updates = 0;
			tweener.ValueUpdated += (sender, args) =>
			{
				Assert.True(tweener.Value >= (value));
				value = tweener.Value;
				updates++;
			};
			tweener.Start();

			Assert.True(updates >= (10));
		}

		[Theory]
		[InlineData(nameof(VisualElement.ScaleX))]
		[InlineData(nameof(VisualElement.ScaleY))]
		[InlineData(nameof(VisualElement.Scale))]
		public async Task ZeroLengthScaleAnimationNeverWritesNaN(string property)
		{
			using var manager = new ZeroFirstFrameAnimationManager();
			var box = new BoxView();
			box.Handler = new AnimationReadyHandler<BlockingTicker>(manager);
			Func<double> read = property switch
			{
				nameof(VisualElement.ScaleX) => () => box.ScaleX,
				nameof(VisualElement.ScaleY) => () => box.ScaleY,
				_ => () => box.Scale,
			};
			var written = new List<double>();
			box.PropertyChanged += (sender, args) =>
			{
				if (args.PropertyName == property)
					written.Add(read());
			};

			var wasCanceled = await (property switch
			{
				nameof(VisualElement.ScaleX) => box.ScaleXToAsync(2, 0),
				nameof(VisualElement.ScaleY) => box.ScaleYToAsync(2, 0),
				_ => box.ScaleToAsync(2, 0),
			});

			Assert.False(wasCanceled);
			Assert.DoesNotContain(written, double.IsNaN);
			Assert.Equal(2d, written[^1]);
		}

		class ZeroFirstFrameAnimationManager : AnimationManager
		{
			bool _firstFrame = true;

			public ZeroFirstFrameAnimationManager()
				: base(new BlockingTicker())
			{
			}

			internal override double AdjustSpeed(double elapsedMilliseconds)
			{
				if (_firstFrame)
				{
					_firstFrame = false;
					return 0;
				}

				return 16;
			}
		}

		[Fact]
		public void AnimationCommitWithZeroRateCompletes()
		{
			var view = AnimationReadyHandler.Prepare(new View());
			var completed = false;
			var animation = new Animation(_ => { });

			animation.Commit(
				view,
				"ZeroRate",
				rate: 0,
				length: 250,
				finished: (_, wasCanceled) => completed = !wasCanceled);

			Assert.True(completed);
		}

		[Theory]
		[InlineData(0u, 1u)]
		[InlineData(32u, 32u)]
		public void TweenerNormalizesZeroRateButPreservesPositiveRate(uint rate, uint expectedRate)
		{
			var tweener = new Tweener(250, rate, new TestAnimationManager());

			Assert.Equal(expectedRate, tweener.Rate);
		}

		[Fact]
		public void ThrowsWithNullCallback()
		{
			Assert.Throws<ArgumentNullException>(() => new View().Animate("Test", (Action<double>)null));
		}

		[Fact]
		public void ThrowsWithNullTransform()
		{
			Assert.Throws<ArgumentNullException>(() => new View().Animate<float>("Test", null, f => { }));
		}

		[Fact]
		public void ThrowsWithNullSelf()
		{
			Assert.Throws<ArgumentNullException>(() => AnimationExtensions.Animate(null, "Foo", d => (float)d, f => { }));
		}

		[Fact]
		public void Kinetic()
		{
			var view = AnimationReadyHandler.Prepare(new View());
			var resultList = new List<Tuple<double, double>>();
			view.AnimateKinetic(
				name: "Kinetics",
				callback: (distance, velocity) =>
				{
					resultList.Add(new Tuple<double, double>(distance, velocity));
					return true;
				},
				velocity: 100,
				drag: 1);

			Assert.NotEmpty(resultList);
			int checkVelo = 100;
			int dragStep = 16;

			foreach (var item in resultList)
			{
				checkVelo -= dragStep;
				Assert.Equal(checkVelo, item.Item2);
				Assert.Equal(checkVelo * dragStep, item.Item1);
			}
		}

		[Fact]
		public void KineticFinished()
		{
			var view = AnimationReadyHandler.Prepare(new View());
			bool finished = false;
			view.AnimateKinetic(
				name: "Kinetics",
				callback: (distance, velocity) => true,
				velocity: 100,
				drag: 1,
				finished: () => finished = true);

			Assert.True(finished);
		}
	}
}