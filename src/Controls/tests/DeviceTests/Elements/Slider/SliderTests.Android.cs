using System;
using System.Threading.Tasks;
using Android.Views;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Xunit;
using AccessibilityAction = Android.Views.Accessibility.Action;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SliderTests
	{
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
