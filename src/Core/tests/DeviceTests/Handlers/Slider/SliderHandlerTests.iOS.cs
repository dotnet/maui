using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SliderHandlerTests
	{
		[Fact]
		public Task ClearingSliderColorsRestoresDefaults() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new UISlider();
				var slider = new SliderStub { MinimumTrackColor = Colors.Red, MaximumTrackColor = Colors.Red, ThumbColor = Colors.Red };
				native.UpdateMinimumTrackColor(slider);
				native.UpdateMaximumTrackColor(slider);
				native.UpdateThumbColor(slider);
				slider.MinimumTrackColor = slider.MaximumTrackColor = slider.ThumbColor = null;
				native.UpdateMinimumTrackColor(slider);
				native.UpdateMaximumTrackColor(slider);
				native.UpdateThumbColor(slider);
				Assert.Null(native.MinimumTrackTintColor);
				Assert.Null(native.MaximumTrackTintColor);
				Assert.Null(native.ThumbTintColor);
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

		[Fact(DisplayName = "ThumbImageSource Initializes Correctly")]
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

		[Theory(DisplayName = "Slider Maximum Text Updates Correctly")]
		[InlineData(0, 1)]
		[InlineData(0, 10)]
		[InlineData(10, 20)]
		public async Task MinimumUpdatesCorrectly(int setValue, int unsetValue)
		{
			var slider = new SliderStub
			{
				Maximum = 100
			};

			await ValidatePropertyUpdatesValue(
				slider,
				nameof(ISlider.Minimum),
				GetNativeMinimum,
				setValue,
				unsetValue);
		}

		[Theory(DisplayName = "Slider Maximum Text Updates Correctly")]
		[InlineData(10, 20)]
		[InlineData(0, 10)]
		[InlineData(10, 100)]
		public async Task MaximumUpdatesCorrectly(int setValue, int unsetValue)
		{
			var slider = new SliderStub();

			await ValidatePropertyUpdatesValue(
				slider,
				nameof(ISlider.Maximum),
				GetNativeMaximum,
				setValue,
				unsetValue);
		}

		UISlider GetNativeSlider(SliderHandler sliderHandler) =>
			sliderHandler.PlatformView;

		double GetNativeProgress(SliderHandler sliderHandler) =>
			GetNativeSlider(sliderHandler).Value;

		double GetNativeMinimum(SliderHandler sliderHandler) =>
			GetNativeSlider(sliderHandler).MinValue;

		double GetNativeMaximum(SliderHandler sliderHandler) =>
			GetNativeSlider(sliderHandler).MaxValue;

		async Task ValidateNativeThumbColor(ISlider slider, Color color)
		{
			var expected = await GetValueAsync(slider, handler => GetNativeSlider(handler).ThumbTintColor.ToColor());
			Assert.Equal(expected, color);
		}
	}
}
