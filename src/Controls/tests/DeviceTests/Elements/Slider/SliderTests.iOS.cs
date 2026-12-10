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
        [Fact]
        public Task AccessibilityIncrementOnlyUpdatesConnectedSlider() =>
            InvokeOnMainThreadAsync(() =>
            {
                var slider = new Slider(0, 10, 9) { StepSize = 3 };
                var handler = CreateHandler<SliderHandler>(slider);
                var native = handler.PlatformView;
                var replacement = new Slider(0, 10, 9) { StepSize = 3 };

                handler.SetVirtualView(replacement);
                native.AccessibilityIncrement();
                Assert.Equal(9d, slider.Value);
                Assert.Equal(10d, replacement.Value);

                ((IElementHandler)handler).DisconnectHandler();
                replacement.Value = 9;
                handler.SetVirtualView(replacement);
                native.AccessibilityIncrement();
                Assert.Equal(9d, replacement.Value);

                handler.PlatformView.AccessibilityIncrement();
                Assert.Equal(10d, replacement.Value);
            });

        [Fact]
        public Task NativeValueCorrectionRunsCustomValueMappingOnce() =>
            InvokeOnMainThreadAsync(() =>
            {
                int calls = 0;
                var mapper = new PropertyMapper<ISlider, ISliderHandler>(SliderHandler.Mapper);
                mapper.AppendToMapping(nameof(ISlider.Value), (handler, slider) =>
                {
                    calls++;
                    handler.PlatformView.Value += 0.01f;
                });
                var slider = new Slider(0, 10, 3) { StepSize = 3 };
                var handler = new SliderHandler(mapper);
                handler.SetMauiContext(MauiContext);
                handler.SetVirtualView(slider);
                var native = handler.PlatformView;

                calls = 0;
                native.Value = 0.32f;
                native.SendActionForControlEvents(UIKit.UIControlEvent.ValueChanged);
                Assert.Equal(3d, slider.Value);
                Assert.Equal(0.31f, native.Value, 5);
                Assert.Equal(1, calls);

                calls = 0;
                native.Value = 0.57f;
                native.SendActionForControlEvents(UIKit.UIControlEvent.ValueChanged);
                Assert.Equal(6d, slider.Value);
                Assert.Equal(0.61f, native.Value, 5);
                Assert.Equal(1, calls);
            });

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