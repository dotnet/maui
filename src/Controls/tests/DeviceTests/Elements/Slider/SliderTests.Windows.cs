using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SliderTests
	{
		[Fact]
		public Task SteppedWindowsCorrectionRunsCustomValueMappingOnce()
		{
			var slider = new Slider(0, 10, 3) { StepSize = 3 };
			int calls = 0;
			bool customize = false;
			var mapper = slider.GetRendererOverrides<ISlider>();
			mapper.Chained = [SliderHandler.Mapper];
			mapper.AppendToMapping(nameof(ISlider.Value), (handler, _) =>
			{
				if (customize && ++calls == 1)
					((SliderHandler)handler).PlatformView.Value += 0.01;
			});

			return CreateHandlerAndAddToWindow<SliderHandler>(slider, handler =>
			{
				var native = handler.PlatformView;
				Assert.True(native.IsLoaded);
				customize = true;

				native.Value = 3.2;
				Assert.Equal(1, calls);
				Assert.Equal(3d, slider.Value);
				Assert.Equal(3.01, native.Value, 6);

				calls = 0;
				native.Value = 5.8;
				Assert.Equal(1, calls);
				Assert.Equal(6d, slider.Value);
				Assert.Equal(6.01, native.Value, 6);

				calls = 0;
				slider.Value = 3;
				Assert.Equal(1, calls);
				Assert.Equal(3d, slider.Value);
				Assert.Equal(3.01, native.Value, 6);
			});
		}
	}
}
