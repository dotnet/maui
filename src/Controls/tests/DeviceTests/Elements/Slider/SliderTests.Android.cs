using System;
using System.Globalization;
using System.Threading.Tasks;
using Android.Views;
using Android.Views.Accessibility;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Xunit;
using AccessibilityAction = Android.Views.Accessibility.Action;
using NativeView = Android.Views.View;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SliderTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task SliderAccessibilityNodeReportsLogicalValueOnlyWhenStepped(bool material) =>
			InvokeOnMainThreadAsync(() =>
			{
				if (!OperatingSystem.IsAndroidVersionAtLeast(30))
					return;

				var slider = new Slider(2, 12, 5);
				NativeView native = material ? CreateHandler<SliderHandler2>(slider).PlatformView : CreateHandler<SliderHandler>(slider).PlatformView;
				string expected = 5d.ToString("G", CultureInfo.CurrentCulture);
				string continuous = ReadStateDescription();
				Assert.NotEqual(expected, continuous);

				slider.StepSize = 3;
				Assert.Equal(expected, ReadStateDescription());

				slider.StepSize = null;
				Assert.Equal(continuous, ReadStateDescription());

				string ReadStateDescription()
				{
					using var node = material
						? native.AccessibilityNodeProvider?.CreateAccessibilityNodeInfo(0)
						: native.CreateAccessibilityNodeInfo();
					return Assert.IsAssignableFrom<AccessibilityNodeInfo>(node).StateDescription;
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task SteppedTouchCorrectsNativePositionThroughValueMapper(bool material) =>
			InvokeOnMainThreadAsync(() =>
			{
				var slider = new Slider(0, 10, 3) { StepSize = 3 };
				int calls = 0;
				double mappedPosition = 0;
				bool customize = false;
				var mapper = slider.GetRendererOverrides<ISlider>();
				mapper.Chained = [material ? SliderHandler2.Mapper : SliderHandler.Mapper];
				mapper.AppendToMapping(nameof(ISlider.Value), (handler, _) =>
				{
					if (!customize)
						return;

					calls++;
					switch (handler)
					{
						case SliderHandler2 materialHandler:
							var materialSlider = materialHandler.PlatformView;
							mappedPosition = materialSlider.Value;
							materialSlider.Value += 0.01f;
							break;
						case SliderHandler seekBarHandler:
							var seekBar = seekBarHandler.PlatformView;
							mappedPosition = (double)seekBar.Progress / seekBar.Max;
							seekBar.Progress += seekBar.Max / 100;
							break;
					}
				});

				NativeView native = material ? CreateHandler<SliderHandler2>(slider).PlatformView : CreateHandler<SliderHandler>(slider).PlatformView;
				using var host = new global::Android.Widget.FrameLayout(native.Context);
				host.AddView(native);
				native.LayoutDirection = LayoutDirection.Ltr;
				const int width = 1000;
				host.Measure(NativeView.MeasureSpec.MakeMeasureSpec(width, MeasureSpecMode.Exactly),
					NativeView.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified));
				host.Layout(0, 0, host.MeasuredWidth, host.MeasuredHeight);
				customize = true;

				long downTime = global::Android.OS.SystemClock.UptimeMillis();
				InteractAndAssert(0.34f, 3d);
				// Start on the SeekBar thumb and move it across the step boundary.
				if (material)
					InteractAndAssert(0.62f, 6d);
				else
					InteractAndAssert(0.68f, 6d, drag: true);

				double NativePosition() => native is Google.Android.Material.Slider.Slider materialSlider
					? materialSlider.Value
					: (double)((global::Android.Widget.SeekBar)native).Progress / ((global::Android.Widget.SeekBar)native).Max;

				void InteractAndAssert(float position, double expected, bool drag = false)
				{
					calls = 0;
					int downCalls = Dispatch(MotionEventActions.Down, drag ? (float)NativePosition() : position, 0);
					int moveCalls = drag ? Dispatch(MotionEventActions.Move, position, 16) : 0;
					int upCalls = Dispatch(MotionEventActions.Up, position, drag ? 32 : 16);
					downTime += drag ? 48 : 32;

					Assert.Equal(expected, slider.Value);
					Assert.True(calls > (drag ? downCalls : 0));
					Assert.InRange(downCalls, 0, 1);
					Assert.InRange(moveCalls, 0, 1);
					Assert.InRange(upCalls, 0, 1);
					double snappedPosition = expected / 10;
					Assert.Equal(snappedPosition, mappedPosition, 3);
					Assert.Equal(snappedPosition + 0.01, NativePosition(), 3);
				}

				int Dispatch(MotionEventActions action, float position, int elapsed)
				{
					float x = native.PaddingLeft + (native.Width - native.PaddingLeft - native.PaddingRight) * position;
					float y = native.Height / 2f;
					using var motion = MotionEvent.Obtain(downTime, downTime + elapsed, action, x, y, 0);
					int previousCalls = calls;
					Assert.True(native.DispatchTouchEvent(motion));
					return calls - previousCalls;
				}
			});

		[Fact]
		public Task MaterialSliderRemapsNativeRangeWhenStepSizeChanges() =>
			InvokeOnMainThreadAsync(() =>
			{
				var slider = new Slider(2, 12, 5);
				var native = CreateHandler<SliderHandler2>(slider).PlatformView;
				Assert.Equal((2f, 12f, 5f), (native.ValueFrom, native.ValueTo, native.Value));

				slider.StepSize = 3;
				Assert.Equal(5d, slider.Value);
				Assert.Equal((0f, 1f, 0.3f), (native.ValueFrom, native.ValueTo, native.Value));

				slider.StepSize = 2;
				Assert.Equal(6d, slider.Value);
				Assert.Equal(0.4f, native.Value);

				slider.StepSize = null;
				Assert.Equal(5d, slider.Value);
				Assert.Equal((2f, 12f, 5f), (native.ValueFrom, native.ValueTo, native.Value));
			});

		[Theory]
		[InlineData(true, 20d, 30d)]
		[InlineData(false, -30d, -20d)]
		public Task MaterialSteppedSliderRestoresNativeRangeAfterInvertedBounds(bool minimumFirst, double minimum, double maximum) =>
			InvokeOnMainThreadAsync(() =>
			{
				var slider = new Slider(0, 10, 4) { StepSize = 2 };
				var native = CreateHandler<SliderHandler2>(slider).PlatformView;

				if (minimumFirst)
				{
					slider.Minimum = minimum;
					Assert.True(slider.Minimum > slider.Maximum);
					slider.Maximum = maximum;
				}
				else
				{
					slider.Maximum = maximum;
					Assert.True(slider.Minimum > slider.Maximum);
					slider.Minimum = minimum;
				}

				Assert.Equal((0f, 1f), (native.ValueFrom, native.ValueTo));
				slider.Value = minimum + 4;
				Assert.Equal(0.4f, native.Value, 5);
			});

		[Theory]
		[InlineData(null)]
		[InlineData(3d)]
		public Task MaterialBoundsChangeRespectsValueReplacement(double? stepSize) =>
			InvokeOnMainThreadAsync(() =>
			{
				var slider = new Slider(0, 10, 3) { StepSize = stepSize };
				int calls = 0;
				slider.GetRendererOverrides<ISlider>()[nameof(ISlider.Value)] = (_, _) => calls++;
				var native = CreateHandler<SliderHandler2>(slider).PlatformView;
				float nativeValue = stepSize is null ? 3f : 0.3f;
				native.Value = nativeValue;

				calls = 0;
				slider.Maximum = 12;

				Assert.Equal(3d, slider.Value);
				Assert.Equal(stepSize is null ? 0 : 1, calls);
				Assert.Equal(nativeValue, native.Value, 5);

				slider.Minimum = -3;

				Assert.Equal(3d, slider.Value);
				Assert.Equal(stepSize is null ? 0 : 2, calls);
				Assert.Equal(nativeValue, native.Value, 5);
			});

		[Fact]
		public Task SeekBarStepChangesRespectValueReplacement() =>
			InvokeOnMainThreadAsync(() =>
			{
				var slider = new Slider(0, 10, 3);
				int calls = 0;
				slider.GetRendererOverrides<ISlider>()[nameof(ISlider.Value)] = (_, _) => calls++;
				var native = CreateHandler<SliderHandler>(slider).PlatformView;
				int progress = native.Max / 2;
				native.Progress = progress;
				calls = 0;

				slider.StepSize = 3d;
				Assert.Equal(3d, slider.Value);
				Assert.Equal(progress, native.Progress);
				Assert.Equal(1, calls);

				slider.Maximum = 12d;
				Assert.Equal(3d, slider.Value);
				Assert.Equal(progress, native.Progress);
				Assert.Equal(2, calls);

				slider.StepSize = null;
				Assert.Equal(3d, slider.Value);
				Assert.Equal(progress, native.Progress);
				Assert.Equal(3, calls);
			});

		[Fact]
		public Task SeekBarAccessibilityAndRtlKeyUseAdjacentStops() =>
			InvokeOnMainThreadAsync(() =>
			{
				var slider = new Slider(0, 10, 9) { StepSize = 3 };
				var native = CreateHandler<SliderHandler>(slider).PlatformView;
				Assert.True(native.PerformAccessibilityAction(AccessibilityAction.ScrollForward, null));
				Assert.Equal(10d, slider.Value);
				Assert.Equal(native.Max, native.Progress);

				native.LayoutDirection = LayoutDirection.Rtl;
				using var right = new KeyEvent(KeyEventActions.Down, Keycode.DpadRight);
				Assert.True(native.OnKeyDown(Keycode.DpadRight, right));
				Assert.Equal(9d, slider.Value);

				using var unrelated = new KeyEvent(KeyEventActions.Down, Keycode.A);
				Assert.False(native.OnKeyDown(Keycode.A, unrelated));
				Assert.Equal(9d, slider.Value);

				slider.StepSize = null;
				slider.Value = 5;
				Assert.True(native.PerformAccessibilityAction(AccessibilityAction.ScrollForward, null));
				Assert.InRange(slider.Value, 5.01, 5.99);
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task DisabledSteppedSliderIgnoresAccessibilityAdjustments(bool material) =>
			InvokeOnMainThreadAsync(() =>
			{
				var source = new Slider(0, 10, 3);
				var slider = new Slider(0, 10, 3) { StepSize = 3, IsEnabled = false };
				slider.SetBinding(Slider.ValueProperty, new Binding(nameof(Slider.Value), mode: BindingMode.TwoWay, source: source));
				IElementHandler handler = material
					? CreateHandler<SliderHandler2>(slider)
					: CreateHandler<SliderHandler>(slider);
				// The managed disabled state must also block the native fallback if app code enables the platform view.
				((NativeView)handler.PlatformView).Enabled = true;
				var increment = GetNativeIncrement(handler);
				var changes = 0;
				slider.ValueChanged += (_, _) => changes++;

				Assert.False(increment());
				Assert.Equal(3d, slider.Value);
				Assert.Equal(3d, source.Value);
				Assert.Equal(0, changes);

				slider.IsEnabled = true;
				Assert.True(increment());
				Assert.Equal(6d, slider.Value);
				Assert.Equal(6d, source.Value);
				Assert.Equal(1, changes);
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task DisabledSteppedSliderConsumesDirectionalKeyWithoutMoving(bool material) =>
			InvokeOnMainThreadAsync(() =>
			{
				var source = new Slider(0, 10, 3);
				var slider = new Slider(0, 10, 3) { StepSize = 3, IsEnabled = false };
				slider.SetBinding(Slider.ValueProperty, new Binding(nameof(Slider.Value), mode: BindingMode.TwoWay, source: source));
				NativeView native = material ? CreateHandler<SliderHandler2>(slider).PlatformView : CreateHandler<SliderHandler>(slider).PlatformView;
				// A native fallback must not be able to move the managed disabled slider.
				native.Enabled = true;
				native.LayoutDirection = LayoutDirection.Ltr;
				var changes = 0;
				slider.ValueChanged += (_, _) => changes++;
				using var right = new KeyEvent(KeyEventActions.Down, Keycode.DpadRight);

				Assert.True(native.OnKeyDown(Keycode.DpadRight, right));
				AssertSelection(3, 0);

				using var unrelated = new KeyEvent(KeyEventActions.Down, Keycode.A);
				Assert.False(native.OnKeyDown(Keycode.A, unrelated));
				AssertSelection(3, 0);

				slider.IsEnabled = true;
				Assert.True(native.OnKeyDown(Keycode.DpadRight, right));
				AssertSelection(6, 1);

				slider.StepSize = null;
				slider.Value = 3;
				Assert.True(native.OnKeyDown(Keycode.DpadRight, right));
				Assert.True(slider.Value > 3);
				Assert.Equal(slider.Value, source.Value);

				void AssertSelection(double expected, int expectedChanges)
				{
					Assert.Equal(expected, slider.Value);
					Assert.Equal(expected, source.Value);
					Assert.Equal(expectedChanges, changes);
					double position = native is Google.Android.Material.Slider.Slider materialSlider
						? materialSlider.Value
						: (double)((global::Android.Widget.SeekBar)native).Progress / ((global::Android.Widget.SeekBar)native).Max;
					Assert.Equal(expected / 10, position, 3);
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task RetainedNativeAccessibilityDoesNotActOnReconnectedHandler(bool material) =>
			InvokeOnMainThreadAsync(() =>
			{
				var slider = new Slider(0, 10, 9) { StepSize = 3 };
				IElementHandler handler = material
					? CreateHandler<SliderHandler2>(slider)
					: CreateHandler<SliderHandler>(slider);
				var oldIncrement = GetNativeIncrement(handler);
				Assert.True(oldIncrement());
				Assert.Equal(10d, slider.Value);

				handler.DisconnectHandler();
				slider.Value = 9;
				handler.SetVirtualView(slider);

				oldIncrement();
				Assert.Equal(9d, slider.Value);
				Assert.True(GetNativeIncrement(handler)());
				Assert.Equal(10d, slider.Value);
			});

		static Func<bool> GetNativeIncrement(IElementHandler handler)
		{
			if (handler is SliderHandler2 material)
			{
				var provider = material.PlatformView.AccessibilityNodeProvider;
				Assert.NotNull(provider);
				return () => provider!.PerformAction(0, AccessibilityAction.ScrollForward, null);
			}

			var seekBar = ((SliderHandler)handler).PlatformView;
			return () => seekBar.PerformAccessibilityAction(AccessibilityAction.ScrollForward, null);
		}
	}
}
