using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SliderTests
	{
		sealed class BatchingSlider : Slider, IPropertyUpdateBatchingElement
		{
			bool IPropertyUpdateBatchingElement.IsPropertyUpdateBatchingEnabled => true;
			bool IPropertyUpdateBatchingElement.IsAutomaticPropertyUpdateBatchingEnabled => false;
			bool IPropertyUpdateBatchingElement.IsPropertyUpdateBatchingExplicitlyScoped => Batched;
		}

		[Fact]
		public Task RepeatedRangeMappingDoesNotCoercePendingSliderValue()
		{
			var slider = new BatchingSlider { Maximum = 10, Value = 1 };
			return AttachAndRun<SliderHandler>(slider, handler =>
			{
				var nativeSlider = handler.PlatformView;
				Assert.True(nativeSlider.IsLoaded);

				slider.BatchBegin();
				slider.Maximum = 20;
				slider.Value = 15;
				slider.Maximum = 30;
				var valueChangesDuringCommit = 0;
				slider.ValueChanged += (_, _) => valueChangesDuringCommit++;
				slider.BatchCommit();

				Assert.Equal(30, nativeSlider.Maximum);
				Assert.Equal(15, nativeSlider.Value);
				Assert.Equal(15, slider.Value);
				Assert.Equal(0, valueChangesDuringCommit);

				nativeSlider.Value = 16;
				Assert.Equal(16, slider.Value);
			});
		}

		[Fact]
		public Task RangeMappingPreservesPendingSliderValue()
		{
			var slider = new BatchingSlider { Maximum = 10, Value = 1 };
			return AttachAndRun<SliderHandler>(slider, handler =>
			{
				var nativeSlider = handler.PlatformView;
				Assert.True(nativeSlider.IsLoaded);

				slider.BatchBegin();
				slider.Minimum = 5;
				slider.Value = 8;
				Assert.Equal(1, nativeSlider.Value);
				slider.BatchCommit();

				Assert.Equal(5, nativeSlider.Minimum);
				Assert.Equal(8, nativeSlider.Value);
				Assert.Equal(8, slider.Value);
			});
		}
	}
}
