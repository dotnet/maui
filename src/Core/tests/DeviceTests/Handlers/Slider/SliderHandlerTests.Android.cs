using System;
using System.Threading.Tasks;
using Android.Content;
using Android.Content.Res;
using Android.OS;
using Android.Views;
using Android.Widget;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SliderHandlerTests
	{
		[Fact]
		public Task ClearingMaterialSliderColorsRestoresTheme() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new Google.Android.Material.Slider.Slider(
					MauiMaterialContextThemeWrapper.Create(MauiContext.Context, true));
				var active = native.TrackActiveTintList;
				var inactive = native.TrackInactiveTintList;
				var thumb = native.ThumbTintList;
				var slider = new SliderStub { MinimumTrackColor = Colors.Red, MaximumTrackColor = Colors.Red, ThumbColor = Colors.Red };
				void Apply()
				{
					native.UpdateMinimumTrackColor(slider);
					native.UpdateMaximumTrackColor(slider);
					native.UpdateThumbColor(slider);
				}

				Apply();
				Assert.Equal(unchecked((int)0xffff0000), native.ThumbTintList.DefaultColor);
				slider.MinimumTrackColor = slider.MaximumTrackColor = slider.ThumbColor = null;
				Apply();
				Assert.Equal(active, native.TrackActiveTintList);
				Assert.Equal(inactive, native.TrackInactiveTintList);
				Assert.Equal(thumb, native.ThumbTintList);
			});

		[Fact]
		public Task ClearingSeekBarColorsRestoresTheme() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new SeekBar(MauiContext.Context);
				var active = native.ProgressTintList;
				var inactive = native.ProgressBackgroundTintList;
				var slider = new SliderStub { MinimumTrackColor = Colors.Red, MaximumTrackColor = Colors.Red, ThumbColor = Colors.Red };
				native.UpdateMinimumTrackColor(slider);
				native.UpdateMaximumTrackColor(slider);
				native.UpdateThumbColor(slider);
				slider.MinimumTrackColor = slider.MaximumTrackColor = slider.ThumbColor = null;
				native.UpdateMinimumTrackColor(slider);
				native.UpdateMaximumTrackColor(slider);
				native.UpdateThumbColor(slider);
				Assert.Equal(active, native.ProgressTintList);
				Assert.Equal(inactive, native.ProgressBackgroundTintList);
				Assert.Null(native.Thumb!.ColorFilter);
			});

		[Fact]
		public Task UnsetSeekBarTrackColorsDoNotOverwriteNativeTints() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new TintTrackingSeekBar(MauiContext.Context);
				var slider = new SliderStub();
				int initialMinimumWrites = native.MinimumTintWrites;
				int initialMaximumWrites = native.MaximumTintWrites;

				native.UpdateMinimumTrackColor(slider);
				native.UpdateMaximumTrackColor(slider);
				Assert.Equal(initialMinimumWrites, native.MinimumTintWrites);
				Assert.Equal(initialMaximumWrites, native.MaximumTintWrites);

				slider.MinimumTrackColor = Colors.Red;
				native.UpdateMinimumTrackColor(slider);
				native.UpdateMaximumTrackColor(slider);
				Assert.Equal(initialMinimumWrites + 1, native.MinimumTintWrites);
				Assert.Equal(initialMaximumWrites, native.MaximumTintWrites);

				slider.MinimumTrackColor = null;
				native.UpdateMinimumTrackColor(slider);
				native.UpdateMinimumTrackColor(slider);
				Assert.Equal(initialMinimumWrites + 2, native.MinimumTintWrites);
			});

#nullable enable
		sealed class TintTrackingSeekBar(Context context) : SeekBar(context)
		{
			public int MinimumTintWrites { get; private set; }
			public int MaximumTintWrites { get; private set; }

			public override ColorStateList? ProgressTintList
			{
				get => base.ProgressTintList;
				set
				{
					MinimumTintWrites++;
					base.ProgressTintList = value;
				}
			}

			public override ColorStateList? ProgressBackgroundTintList
			{
				get => base.ProgressBackgroundTintList;
				set
				{
					MaximumTintWrites++;
					base.ProgressBackgroundTintList = value;
				}
			}
		}
#nullable restore

		[Theory]
		[InlineData(0, 0)]
		[InlineData(10, 10)]
		[InlineData(5, 2)]
		public Task MaterialSliderHandlesCollapsedRange(double minimum, double maximum) =>
			InvokeOnMainThreadAsync(async () =>
			{
				var slider = new SliderStub { Minimum = minimum, Maximum = maximum, Value = minimum };
				using var native = new Google.Android.Material.Slider.Slider(
					MauiMaterialContextThemeWrapper.Create(MauiContext.Context, true));
				native.UpdateMinimum(slider);
				native.UpdateMaximum(slider);
				native.UpdateValue(slider);
				using var collapsed = await native.ToBitmap(MauiContext);
				Assert.True(native.ValueFrom < native.ValueTo);
				Assert.Equal((float)minimum, native.Value);

				slider.Maximum = minimum + 10;
				slider.Value = minimum + 5;
				native.UpdateMaximum(slider);
				native.UpdateValue(slider);
				using var restored = await native.ToBitmap(MauiContext);
				Assert.Equal((float)slider.Maximum, native.ValueTo);
				Assert.Equal((float)slider.Value, native.Value);
			});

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

		[Fact]
		public Task MaterialSliderDisplaysFontImageThumb()
		{
			return InvokeOnMainThreadAsync(async () =>
			{
				var slider = new SliderStub
				{
					Maximum = 1,
					Value = 0.5,
					ThumbImageSource = new FontImageSourceStub
					{
						Glyph = "M",
						Font = Font.OfSize(null, 24),
						Color = Colors.Lime,
					},
				};
				using var platformSlider = new Google.Android.Material.Slider.Slider(
					MauiMaterialContextThemeWrapper.Create(MauiContext.Context, true)) { Value = 0.5f };
				var provider = MauiContext.Services.GetRequiredService<IImageSourceServiceProvider>();

				await platformSlider.UpdateThumbImageSourceAsync(slider, provider);

				using var bitmap = await platformSlider.ToBitmap(MauiContext);
				await bitmap.AssertContainsColor(Colors.Lime);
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

		[Theory]
		[InlineData(0, 0)]
		[InlineData(2, 2)]
		[InlineData(0, 2)]
		public Task PredominantlyVerticalFingerGestureFromTouchscreenAndStylusSourceDoesNotChangeValue(int moveHorizontalSlops, int upHorizontalSlops)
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
				var touchSlop = ViewConfiguration.Get(platformSlider.Context!)!.ScaledTouchSlop;
				var x = size / 2f;
				var startY = height / 2f;
				var endY = startY - 10 * touchSlop;

				Dispatch(MotionEventActions.Down, 0, x, startY);
				Dispatch(MotionEventActions.Move, 16, x + moveHorizontalSlops * touchSlop, endY);
				Assert.Equal(initialValue, slider.Value);
				Assert.Equal(initialProgress, platformSlider.Progress);

				Dispatch(MotionEventActions.Up, 32, x + upHorizontalSlops * touchSlop, endY);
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
		[InlineData(MotionEventButtonState.Primary)]
		[InlineData((MotionEventButtonState)0)]
		public Task MouseTapChangesValue(MotionEventButtonState buttonState)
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

				Dispatch(MotionEventActions.Down, 0, buttonState);
				Dispatch(MotionEventActions.Up, 16, 0);

				Assert.NotEqual(initialValue, slider.Value);

				void Dispatch(MotionEventActions action, int elapsed, MotionEventButtonState buttons)
				{
					using var motion = CreatePointerEvent(
						downTime,
						downTime + elapsed,
						action,
						[0],
						[(startX, startY)],
						MotionEventToolType.Mouse,
						InputSourceType.Mouse,
						buttons);
					Assert.True(platformSlider.DispatchTouchEvent(motion));
				}
			});
		}

		[Theory]
		[InlineData(Axis.Vscroll)]
		[InlineData(Axis.Hscroll)]
		public Task MouseScrollIsNotConsumedAndDoesNotChangeValue(Axis scrollAxis)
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
					InputSourceType.Mouse,
					MotionEventFlags.None)!;

				Assert.False(platformSlider.DispatchGenericMotionEvent(motion));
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
				var touchSlop = ViewConfiguration.Get(platformSlider.Context!)!.ScaledTouchSlop;
				var startX = size / 2f;
				var startY = height / 2f;
				var verticalY = startY - 4 * touchSlop;
				var horizontalX = startX + 6 * touchSlop;

				Dispatch(MotionEventActions.Down, 0, startX, startY);
				Dispatch(MotionEventActions.Move, 16, startX + 2 * touchSlop, verticalY);
				Assert.Equal(initialValue, slider.Value);

				Dispatch(MotionEventActions.Move, 32, horizontalX, verticalY);
				Assert.NotEqual(initialValue, slider.Value);
				Dispatch(MotionEventActions.Up, 48, horizontalX, verticalY);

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
