using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Android.Animation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Animations;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.VisualElement)]
	public class AndroidLegacyPlatformTickerTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task LegacyFadeCompletesWhenAnimationsAreDisabled(bool scaleInitiallyEnabled, bool useDeviceScale)
		{
			Assert.SkipWhen(useDeviceScale &&
				(!OperatingSystem.IsAndroidVersionAtLeast(24) || OperatingSystem.IsAndroidVersionAtLeast(26)),
				"The device-scale case exercises Android's API 24/25 legacy animator.");

			return InvokeOnMainThreadAsync(async () =>
			{
				using var animator = new ValueAnimator();
				using var energySaver = new EnergySaverListenerManager();
				var scaleEnabled = scaleInitiallyEnabled;
				var ticker = useDeviceScale ? new PlatformTicker(energySaver, animator) :
					new PlatformTicker(energySaver, animator, () => scaleEnabled);
				using var manager = new AnimationManager(ticker);
				EnsureHandlerCreated(builder => builder.Services.AddSingleton<IAnimationManager>(manager));
				var label = new Label { Opacity = 1 };
				var handler = CreateHandler<LabelHandler>(label);
				var firstFrame = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				label.PropertyChanged += OnLabelPropertyChanged;
				try
				{
					var fade = label.FadeToAsync(0, 60_000);

					if (scaleInitiallyEnabled)
					{
						Assert.True(ticker.IsRunning);
						await firstFrame.Task.WaitAsync(TimeSpan.FromSeconds(3));
						Assert.False(fade.IsCompleted);

						// Reproduce the native end notification delivered on Android 7 when scale drops to zero.
						if (!useDeviceScale)
							scaleEnabled = false;
						animator.End();
					}
					else
					{
						Assert.False(ticker.IsRunning);
					}

					Assert.True(await fade.WaitAsync(TimeSpan.FromSeconds(2)));
					Assert.Equal(0d, label.Opacity);
					Assert.False(ticker.IsRunning);
				}
				finally
				{
					label.PropertyChanged -= OnLabelPropertyChanged;
					label.AbortAnimation(nameof(Controls.ViewExtensions.FadeToAsync));
					((IElementHandler)handler).DisconnectHandler();
				}

				void OnLabelPropertyChanged(object sender, PropertyChangedEventArgs args)
				{
					if (args.PropertyName == nameof(Label.Opacity) && label.Opacity is > 0 and < 1)
						firstFrame.TrySetResult();
				}
			});
		}

		[Fact]
		public Task FadesRespectDurationScaleChangesOnSameTicker() =>
			InvokeOnMainThreadAsync(async () =>
			{
				Assert.SkipWhen(!OperatingSystem.IsAndroidVersionAtLeast(26),
					"The legacy ticker is covered separately.");

				using var animator = new ValueAnimator();
				using var energySaver = new EnergySaverListenerManager();
				var scaleEnabled = true;
				var ticker = new PlatformTicker(energySaver, animator, isLegacyAnimatorScaleEnabled: null,
					areNativeAnimatorsEnabled: () => scaleEnabled);
				using var manager = new AnimationManager(ticker);
				EnsureHandlerCreated(builder => builder.Services.AddSingleton<IAnimationManager>(manager));
				var label = new Label { Opacity = 0 };
				var handler = CreateHandler<LabelHandler>(label);
				try
				{
					var fade = label.FadeToAsync(1, 60_000);
					Assert.True(ticker.IsRunning);
					Assert.False(fade.IsCompleted);

					scaleEnabled = false;
					animator.End();

					Assert.True(await fade.WaitAsync(TimeSpan.FromSeconds(2)));
					Assert.Equal(1d, label.Opacity);
					Assert.False(ticker.IsRunning);

					ticker.CheckAnimationEnabledStatus();
					var disabledFade = label.FadeToAsync(0, 60_000);
					Assert.True(disabledFade.IsCompletedSuccessfully);
					Assert.Equal(0d, label.Opacity);
					Assert.False(ticker.IsRunning);

					// The native setting has changed, but the UI-thread refresh has not run yet.
					scaleEnabled = true;
					var reenabledFade = label.FadeToAsync(1, 60_000);
					Assert.False(reenabledFade.IsCompleted);
					Assert.True(ticker.IsRunning);
				}
				finally
				{
					label.AbortAnimation(nameof(Controls.ViewExtensions.FadeToAsync));
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task LegacyTickerStopDoesNotFireAndRestartTicksAgain() =>
			InvokeOnMainThreadAsync(async () =>
			{
				using var animator = new ValueAnimator();
				using var energySaver = new EnergySaverListenerManager();
				using var ticker = new PlatformTicker(energySaver, animator, static () => true);
				var fires = 0;
				ticker.Fire = () => fires++;
				try
				{
					ticker.Start();
					Assert.True(ticker.IsRunning);
					var firesBeforeStop = fires;
					ticker.Stop();
					Assert.Equal(firesBeforeStop, fires);
					Assert.False(ticker.IsRunning);

					var restarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					ticker.Fire = () => restarted.TrySetResult();
					ticker.Start();
					await restarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
					Assert.True(ticker.IsRunning);
				}
				finally
				{
					ticker.Stop();
				}
			});
	}
}
