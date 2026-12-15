using System;
using System.Threading.Tasks;
using Android.OS;
using Android.Views;
using Android.Widget;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SliderHandlerTests
	{
		[Fact(DisplayName = "Thumb Color Initializes Correctly")]
		public async Task ThumbColorInitializesCorrectly()
		{
			var slider = new SliderStub()
			{
				ThumbColor = Colors.Purple
			};

			await ValidateNativeThumbColor(slider, Colors.Purple);
		}

		[Fact(DisplayName = "ThumbImageSource Initializes Correctly", Skip = "There seems to be an issue, so disable for now: https://github.com/dotnet/maui/issues/1275")]
		public async Task ThumbImageSourceInitializesCorrectly()
		{
			var slider = new SliderStub()
			{
				ThumbImageSource = new FileImageSourceStub("red.png")
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<SliderHandler>(slider);
				await Task.Delay(1000);
				await handler.PlatformView.AssertContainsColor(Colors.Red, MauiContext);
			});
		}

		SeekBar GetNativeSlider(SliderHandler sliderHandler) =>
			sliderHandler.PlatformView;

		double GetNativeProgress(SliderHandler sliderHandler) =>
			GetNativeSlider(sliderHandler).Progress;

		double GetNativeMinimum(SliderHandler sliderHandler)
		{
			if (OperatingSystem.IsAndroidVersionAtLeast(26))
			{
				return GetNativeSlider(sliderHandler).Min;
			}

			return 0;
		}

		double GetNativeMaximum(SliderHandler sliderHandler) =>
			GetNativeSlider(sliderHandler).Max;

		Task ValidateNativeThumbColor(ISlider slider, Color color)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				return GetNativeSlider(CreateHandler(slider)).AssertContainsColor(color, MauiContext);
			});
		}

		[Fact(DisplayName = "Maximum Value Initializes Correctly")]
		public async Task MaximumInitializesCorrectly()
		{
			var xplatMaximum = 1;
			var slider = new SliderStub()
			{
				Maximum = xplatMaximum
			};

			double expectedValue = SliderExtensions.PlatformMaxValue;

			var values = await GetValueAsync(slider, (handler) =>
			{
				return new
				{
					ViewValue = slider.Maximum,
					PlatformViewValue = GetNativeMaximum(handler)
				};
			});

			Assert.Equal(xplatMaximum, values.ViewValue);
			Assert.Equal(expectedValue, values.PlatformViewValue);
		}

		[Fact(DisplayName = "Value Initializes Correctly")]
		public async Task ValueInitializesCorrectly()
		{
			var xplatValue = 0.5;
			var slider = new SliderStub()
			{
				Maximum = 1,
				Minimum = 0,
				Value = xplatValue
			};

			int expectedValue = (int)(SliderExtensions.PlatformMaxValue / 2);

			var values = await GetValueAsync(slider, (handler) =>
			{
				return new
				{
					ViewValue = slider.Value,
					PlatformViewValue = GetNativeProgress(handler)
				};
			});

			Assert.Equal(xplatValue, values.ViewValue);
			Assert.Equal(expectedValue, values.PlatformViewValue);
		}

		[Theory]
		[InlineData(0f, -0.75f, false)] // Vertical swipe, as delivered by the emulator for wheel input.
		[InlineData(0.25f, 0f, true)] // Horizontal drag.
		[InlineData(0f, 0f, true)] // Tap.
		public Task TouchGestureChangesValueOnlyForTapOrHorizontalDrag(float horizontalTravel, float verticalTravel, bool changesValue)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var slider = new SliderStub { Maximum = 1, Value = 0.25 };
				var platformSlider = GetNativeSlider(CreateHandler(slider));
				var size = (int)platformSlider.Context!.ToPixels(320);
				var height = size / 4;
				platformSlider.Measure(
					View.MeasureSpec.MakeMeasureSpec(size, MeasureSpecMode.Exactly),
					View.MeasureSpec.MakeMeasureSpec(height, MeasureSpecMode.Exactly));
				platformSlider.Layout(0, 0, size, height);

				var initialValue = slider.Value;
				var initialProgress = platformSlider.Progress;
				var downTime = SystemClock.UptimeMillis();
				var startX = size / 2f;
				var startY = height / 2f;
				var endX = startX + horizontalTravel * size;
				var endY = startY + verticalTravel * height;

				Dispatch(MotionEventActions.Down, 0, startX, startY);
				if (horizontalTravel != 0 || verticalTravel != 0)
				{
					Dispatch(MotionEventActions.Move, 16, endX, endY);
				}
				Dispatch(MotionEventActions.Up, 32, endX, endY);

				if (changesValue)
				{
					Assert.InRange(slider.Value, horizontalTravel != 0 ? 0.65 : 0.4, horizontalTravel != 0 ? 0.85 : 0.6);
					Assert.True(platformSlider.Progress > initialProgress);
				}

				void Dispatch(MotionEventActions action, int elapsed, float x, float y)
				{
					using var motion = MotionEvent.Obtain(downTime, downTime + elapsed, action, x, y, 0);
					motion.SetSource(InputSourceType.Touchscreen | InputSourceType.Stylus);
					Assert.True(platformSlider.DispatchTouchEvent(motion));

					if (!changesValue)
					{
						Assert.Equal(initialValue, slider.Value);
						Assert.Equal(initialProgress, platformSlider.Progress);
					}
				}
			});
		}
	}
}