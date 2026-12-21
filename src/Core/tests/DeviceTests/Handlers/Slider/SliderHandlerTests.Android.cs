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
		[InlineData(0.25f, 0f, true, InputSourceType.Touchscreen)] // Horizontal drag.
		[InlineData(0f, 0f, true, InputSourceType.Touchscreen)] // Tap.
		public Task TouchGestureChangesValueOnlyForTapOrHorizontalDrag(float horizontalTravel, float verticalTravel, bool changesValue, InputSourceType source)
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
					if (horizontalTravel != 0)
					{
						Assert.NotEqual(initialValue, slider.Value);
						Assert.NotEqual(initialProgress, platformSlider.Progress);
					}
					else
					{
						Assert.InRange(slider.Value, 0.4, 0.6);
						Assert.True(platformSlider.Progress > initialProgress);
					}
				}

				void Dispatch(MotionEventActions action, int elapsed, float x, float y)
				{
					using var motion = MotionEvent.Obtain(downTime, downTime + elapsed, action, x, y, 0);
					motion.SetSource(source);
					Assert.True(platformSlider.DispatchTouchEvent(motion));

					if (!changesValue)
					{
						Assert.Equal(initialValue, slider.Value);
						Assert.Equal(initialProgress, platformSlider.Progress);
					}
				}
			});
		}

		[Fact]
		public Task TapWithOnePixelVerticalJitterChangesValue()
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
				var downTime = SystemClock.UptimeMillis();
				var x = size / 2f;
				var y = height / 2f;

				Dispatch(MotionEventActions.Down, 0, x, y);
				Dispatch(MotionEventActions.Move, 16, x, y + 1);
				Dispatch(MotionEventActions.Up, 32, x, y + 1);

				Assert.NotEqual(initialValue, slider.Value);

				void Dispatch(MotionEventActions action, int elapsed, float x, float y)
				{
					using var motion = MotionEvent.Obtain(downTime, downTime + elapsed, action, x, y, 0);
					motion.SetSource(InputSourceType.Touchscreen | InputSourceType.Stylus);
					Assert.True(platformSlider.DispatchTouchEvent(motion));
				}
			});
		}

		[Fact]
		public Task VerticalFingerGestureFromTouchscreenAndStylusSourceDoesNotChangeValue()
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
				var x = size / 2f;
				var startY = height / 2f;
				var endY = startY - height * 2;

				Dispatch(MotionEventActions.Down, 0, x, startY);
				Dispatch(MotionEventActions.Move, 16, x, endY);
				Dispatch(MotionEventActions.Up, 32, x, endY);

				Assert.Equal(initialValue, slider.Value);
				Assert.Equal(initialProgress, platformSlider.Progress);

				void Dispatch(MotionEventActions action, int elapsed, float x, float y)
				{
					using var motion = CreatePointerEvent(
						downTime,
						downTime + elapsed,
						action,
						[0],
						[(x, y)],
						MotionEventToolType.Finger,
						InputSourceType.Touchscreen | InputSourceType.Stylus);
					Assert.True(platformSlider.DispatchTouchEvent(motion));
				}
			});
		}

		[Theory]
		[InlineData(-0.75f, InputSourceType.Touchscreen | InputSourceType.Stylus)]
		[InlineData(-0.02f, InputSourceType.Touchscreen | InputSourceType.Stylus)]
		[InlineData(0f, InputSourceType.Touchscreen | InputSourceType.Stylus)]
		[InlineData(-0.75f, InputSourceType.Mouse)]
		[InlineData(-0.02f, InputSourceType.Mouse)]
		[InlineData(0f, InputSourceType.Mouse)]
		public Task MouseWheelTouchFallbackDoesNotChangeValue(float verticalTravel, InputSourceType source)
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
				var x = size / 2f;
				var startY = height / 2f;
				var endY = startY + verticalTravel * height;

				Dispatch(MotionEventActions.Down, 0, x, startY);
				Dispatch(MotionEventActions.Move, 16, x, endY);
				Dispatch(MotionEventActions.Up, 32, x, endY);

				Assert.Equal(initialValue, slider.Value);
				Assert.Equal(initialProgress, platformSlider.Progress);

				void Dispatch(MotionEventActions action, int elapsed, float x, float y)
				{
					using var motion = CreatePointerEvent(
						downTime,
						downTime + elapsed,
						action,
						[0],
						[(x, y)],
						MotionEventToolType.Mouse,
						source);
					Assert.True(platformSlider.DispatchTouchEvent(motion));
				}
			});
		}

		[Fact]
		public Task MouseClickWithPressedButtonChangesValue()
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
				var downTime = SystemClock.UptimeMillis();
				var startX = size / 2f;
				var startY = height / 2f;

				Dispatch(
					MotionEventActions.Down,
					0,
					startX,
					startY,
					MotionEventButtonState.Primary);
				Dispatch(
					MotionEventActions.Move,
					16,
					startX + size / 4f,
					startY,
					MotionEventButtonState.Primary);
				Dispatch(MotionEventActions.Up, 32, startX + size / 4f, startY);

				Assert.NotEqual(initialValue, slider.Value);

				void Dispatch(
					MotionEventActions action,
					int elapsed,
					float x,
					float y,
					MotionEventButtonState buttonState = (MotionEventButtonState)0)
				{
					using var motion = CreatePointerEvent(
						downTime,
						downTime + elapsed,
						action,
						[0],
						[(x, y)],
						MotionEventToolType.Mouse,
						InputSourceType.Mouse,
						buttonState);
					Assert.True(platformSlider.DispatchTouchEvent(motion));
				}
			});
		}

		[Theory]
		[InlineData(Axis.Vscroll, InputSourceType.Mouse)]
		[InlineData(Axis.Hscroll, InputSourceType.Mouse)]
		[InlineData(Axis.Vscroll, InputSourceType.Touchscreen)]
		[InlineData(Axis.Hscroll, InputSourceType.Touchscreen)]
		public Task ScrollGenericMotionDoesNotChangeValue(Axis scrollAxis, InputSourceType source)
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
				var time = SystemClock.UptimeMillis();
				var x = size / 2f;
				var y = height / 2f;
				var pointer = new MotionEvent.PointerProperties
				{
					Id = 0,
					ToolType = MotionEventToolType.Mouse
				};
				var coordinates = new MotionEvent.PointerCoords
				{
					X = x,
					Y = y,
					Pressure = 1,
					Size = 1
				};
				coordinates.SetAxisValue(scrollAxis, 1);
				using var motion = MotionEvent.Obtain(
					time,
					time + 16,
					MotionEventActions.Scroll,
					1,
					[pointer],
					[coordinates],
					MetaKeyStates.None,
					(MotionEventButtonState)0,
					1,
					1,
					0,
					(Edge)0,
					source,
					MotionEventFlags.None)!;

				Assert.True(platformSlider.DispatchGenericMotionEvent(motion));
				Assert.Equal(initialValue, slider.Value);
				Assert.Equal(initialProgress, platformSlider.Progress);
			});
		}

		[Fact]
		public Task HorizontalDragAfterInitialVerticalMovementChangesValue()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var slider = new SliderStub { Maximum = 1, Value = 0.1 };
				var platformSlider = GetNativeSlider(CreateHandler(slider));
				var size = (int)platformSlider.Context!.ToPixels(320);
				var height = size / 4;
				platformSlider.Measure(
					View.MeasureSpec.MakeMeasureSpec(size, MeasureSpecMode.Exactly),
					View.MeasureSpec.MakeMeasureSpec(height, MeasureSpecMode.Exactly));
				platformSlider.Layout(0, 0, size, height);

				var initialValue = slider.Value;
				var downTime = SystemClock.UptimeMillis();
				var startX = size / 2f;
				var startY = height / 2f;
				var verticalY = startY - height / 4f;
				var horizontalX = startX + size / 4f;

				Dispatch(MotionEventActions.Down, 0, startX, startY);
				Dispatch(MotionEventActions.Move, 16, startX, verticalY);
				Dispatch(MotionEventActions.Move, 32, horizontalX, verticalY);
				Dispatch(MotionEventActions.Up, 48, horizontalX, verticalY);

				Assert.NotEqual(initialValue, slider.Value);

				void Dispatch(MotionEventActions action, int elapsed, float x, float y)
				{
					using var motion = MotionEvent.Obtain(downTime, downTime + elapsed, action, x, y, 0);
					motion.SetSource(InputSourceType.Touchscreen | InputSourceType.Stylus);
					Assert.True(platformSlider.DispatchTouchEvent(motion));
				}
			});
		}

		[Fact]
		public Task SecondaryPointerDoesNotCancelPrimaryHorizontalDrag()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var slider = new SliderStub { Maximum = 1, Value = 0.1 };
				var platformSlider = GetNativeSlider(CreateHandler(slider));
				var size = (int)platformSlider.Context!.ToPixels(320);
				var height = size / 4;
				platformSlider.Measure(
					View.MeasureSpec.MakeMeasureSpec(size, MeasureSpecMode.Exactly),
					View.MeasureSpec.MakeMeasureSpec(height, MeasureSpecMode.Exactly));
				platformSlider.Layout(0, 0, size, height);

				var initialValue = slider.Value;
				var downTime = SystemClock.UptimeMillis();
				var startX = size / 2f;
				var startY = height / 2f;
				var movedX = startX + size / 4f;
				var secondaryX = size / 4f;

				using var down = CreatePointerEvent(downTime, downTime, MotionEventActions.Down, [0], [(startX, startY)]);
				using var pointerDown = CreatePointerEvent(
					downTime,
					downTime + 8,
					(MotionEventActions)((int)MotionEventActions.PointerDown | (1 << 8)),
					[0, 1],
					[(startX, startY), (secondaryX, startY)]);
				using var pointerUp = CreatePointerEvent(
					downTime,
					downTime + 16,
					(MotionEventActions)((int)MotionEventActions.PointerUp | (1 << 8)),
					[0, 1],
					[(startX, startY), (secondaryX, startY)]);
				using var move = CreatePointerEvent(
					downTime,
					downTime + 24,
					MotionEventActions.Move,
					[0],
					[(movedX, startY)]);
				using var up = CreatePointerEvent(
					downTime,
					downTime + 32,
					MotionEventActions.Up,
					[0],
					[(movedX, startY)]);

				Assert.True(platformSlider.DispatchTouchEvent(down));
				Assert.True(platformSlider.DispatchTouchEvent(pointerDown));
				Assert.True(platformSlider.DispatchTouchEvent(pointerUp));
				Assert.True(platformSlider.DispatchTouchEvent(move));
				Assert.True(platformSlider.DispatchTouchEvent(up));

				Assert.NotEqual(initialValue, slider.Value);
			});
		}

		static MotionEvent CreatePointerEvent(
			long downTime,
			long eventTime,
			MotionEventActions action,
			int[] pointerIds,
			(float X, float Y)[] points,
			MotionEventToolType toolType = MotionEventToolType.Finger,
			InputSourceType source = InputSourceType.Touchscreen | InputSourceType.Stylus,
			MotionEventButtonState buttonState = (MotionEventButtonState)0)
		{
			var pointerCoords = new MotionEvent.PointerCoords[points.Length];
			var pointerProperties = new MotionEvent.PointerProperties[points.Length];

			for (var i = 0; i < points.Length; i++)
			{
				pointerProperties[i] = new MotionEvent.PointerProperties
				{
					Id = pointerIds[i],
					ToolType = toolType
				};

				pointerCoords[i] = new MotionEvent.PointerCoords
				{
					X = points[i].X,
					Y = points[i].Y,
					Pressure = 1,
					Size = 1
				};
			}

			return MotionEvent.Obtain(
				downTime,
				eventTime,
				action,
				pointerIds.Length,
				pointerProperties,
				pointerCoords,
				MetaKeyStates.None,
				buttonState,
				1,
				1,
				0,
				(Edge)0,
				source,
				MotionEventFlags.None)!;
		}
	}
}