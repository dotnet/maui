using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Xunit;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using Slider = Microsoft.Maui.Controls.Slider;
using Microsoft.Maui.Controls.PlatformConfiguration;

namespace Microsoft.Maui.DeviceTests
{
    public partial class SliderTests
    {
        [Theory]
        [InlineData(true, 15)]
        [InlineData(false, -15)]
        public Task RepeatedRangeMappingDoesNotCoercePendingSliderValue(bool updateMaximum, int value) =>
            InvokeOnMainThreadAsync(() =>
            {
                var slider = new BatchingSlider { Maximum = 10, Value = 1 };
                var nativeSlider = CreateHandler<SliderHandler>(slider).PlatformView;

                slider.BatchBegin();
                if (updateMaximum)
                    slider.Maximum = 20;
                else
                    slider.Minimum = -20;
                slider.Value = value;
                if (updateMaximum)
                    slider.Maximum = 30;
                else
                    slider.Minimum = -30;
                Assert.Equal(1f, nativeSlider.Value);
                slider.BatchCommit();

                Assert.Equal(updateMaximum ? 30f : 10f, nativeSlider.MaxValue);
                Assert.Equal(updateMaximum ? 0f : -30f, nativeSlider.MinValue);
                Assert.Equal((float)value, nativeSlider.Value);
                Assert.Equal((double)value, slider.Value);
            });

        [Fact]
        public Task PendingValueDoesNotWriteToSliderDisconnectedByMaximumMapping() =>
            InvokeOnMainThreadAsync(() =>
            {
                var slider = new BatchingSlider { Maximum = 10, Value = 1 };
                var handler = CreateHandler<DisconnectingSliderHandler>(slider);
                var nativeSlider = handler.PlatformView;

                slider.BatchBegin();
                slider.Maximum = 20;
                slider.Value = 15;
                slider.Maximum = 30;
                Assert.Equal(1f, nativeSlider.Value);
                Assert.Same(handler, slider.Handler);
                slider.BatchCommit();

                Assert.Null(slider.Handler);
                Assert.Equal(30f, nativeSlider.MaxValue);
                Assert.Equal(1f, nativeSlider.Value);
            });

        sealed class DisconnectingSliderHandler : SliderHandler
        {
            public DisconnectingSliderHandler() : base(CreateMapper())
            {
            }

            static IPropertyMapper CreateMapper()
            {
                var mapper = new PropertyMapper<ISlider, ISliderHandler>(Mapper);
                mapper.AppendToMapping(nameof(ISlider.Maximum), static (handler, slider) =>
                {
                    if (slider.Maximum == 30)
                        handler.DisconnectHandler();
                });
                return mapper;
            }
        }

        [Fact("Slider Does Not Leak")]
        public async Task DoesNotLeak()
        {
            SetupBuilder();
            WeakReference platformViewReference = null;
            WeakReference handlerReference = null;

            await InvokeOnMainThreadAsync(() =>
            {
                var layout = new VerticalStackLayout();
                var slider = new Slider();
                slider.On<iOS>().SetUpdateOnTap(true);
                layout.Add(slider);

                var handler = CreateHandler<LayoutHandler>(layout);
                handlerReference = new WeakReference(slider.Handler);
                platformViewReference = new WeakReference(slider.Handler.PlatformView);
            });

            await AssertionExtensions.WaitForGC(handlerReference, platformViewReference);
        }
    }
}