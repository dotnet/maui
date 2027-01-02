using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Xunit;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using Slider = Microsoft.Maui.Controls.Slider;
using Microsoft.Maui.Controls.PlatformConfiguration;
using UIKit;

namespace Microsoft.Maui.DeviceTests
{
    public partial class SliderTests
    {
        [Fact]
        public Task SliderAccessibilityValueReportsLogicalValueOnlyWhenStepped() =>
            InvokeOnMainThreadAsync(() =>
            {
                var slider = new Slider(2, 12, 5);
                var native = CreateHandler<SliderHandler>(slider).PlatformView;
                const string nativeValue = "Custom native value";
                native.AccessibilityValue = nativeValue;

                slider.StepSize = 3;
                Assert.Equal(5d.ToString("G", CultureInfo.CurrentCulture), native.AccessibilityValue);

                slider.StepSize = null;
                Assert.Equal(nativeValue, native.AccessibilityValue);
            });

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
		public Task DisabledSteppedSliderIgnoresAccessibilityAdjustments() =>
			InvokeOnMainThreadAsync(() =>
			{
				var source = new Slider(0, 10, 3);
				var slider = new Slider(0, 10, 3) { StepSize = 3, IsEnabled = false };
				slider.SetBinding(Slider.ValueProperty, new Binding(nameof(Slider.Value), mode: BindingMode.TwoWay, source: source));
				var native = CreateHandler<SliderHandler>(slider).PlatformView;
				native.Enabled = true;
				var changes = 0;
				slider.ValueChanged += (_, _) => changes++;

				native.AccessibilityIncrement();
				AssertSelection(3, 0.3f, 0);
				native.AccessibilityDecrement();
				AssertSelection(3, 0.3f, 0);

				slider.IsEnabled = true;
				native.AccessibilityIncrement();
				AssertSelection(6, 0.6f, 1);
				native.AccessibilityDecrement();
				AssertSelection(3, 0.3f, 2);

				void AssertSelection(double expected, float position, int expectedChanges)
				{
					Assert.Equal(expected, slider.Value);
					Assert.Equal(expected, source.Value);
					Assert.Equal(position, native.Value, 5);
					Assert.Equal(expectedChanges, changes);
				}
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

        [Theory]
        [InlineData(null)]
        [InlineData(3d)]
        public Task AppleBoundsChangeRespectsValueReplacement(double? stepSize) =>
            InvokeOnMainThreadAsync(() =>
            {
                var slider = new Slider(0, 10, 3) { StepSize = stepSize };
                int calls = 0;
                slider.GetRendererOverrides<ISlider>()[nameof(ISlider.Value)] = (_, _) => calls++;
                var native = CreateHandler<SliderHandler>(slider).PlatformView;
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
        public Task AppleSliderRemapsNativeRangeWhenStepSizeChanges() =>
            InvokeOnMainThreadAsync(() =>
            {
                var slider = new Slider(2, 12, 5);
                var native = CreateHandler<SliderHandler>(slider).PlatformView;

                AssertSelection(5, 2, 12, 5);

                slider.StepSize = 3;
                AssertSelection(5, 0, 1, 0.3f);

                slider.StepSize = 2;
                AssertSelection(6, 0, 1, 0.4f);

                slider.StepSize = null;
                AssertSelection(5, 2, 12, 5);

                void AssertSelection(double value, float min, float max, float position)
                {
                    Assert.Equal(value, slider.Value);
                    Assert.Equal((min, max), (native.MinValue, native.MaxValue));
                    Assert.Equal(position, native.Value, 5);
                }
            });

        [Fact]
        public Task AppleSteppedSliderRestoresNativeRangeAfterInvertedBounds() =>
            InvokeOnMainThreadAsync(() =>
            {
                var slider = new Slider(-1, 0, -1) { StepSize = 1 };
                var native = CreateHandler<SliderHandler>(slider).PlatformView;

                slider.Minimum = 0.5;
                Assert.True(slider.Minimum > slider.Maximum);
                slider.Maximum = 2.5;

                Assert.Equal((0f, 1f), (native.MinValue, native.MaxValue));
                native.Value = native.MaxValue;
                native.SendActionForControlEvents(UIControlEvent.ValueChanged);
                Assert.Equal(2.5, slider.Value);
                native.Value = native.MinValue;
                native.SendActionForControlEvents(UIControlEvent.ValueChanged);
                Assert.Equal(0.5, slider.Value);
            });

        [Fact]
        public Task SteppedRtlKeyboardHandlesOnlyUnmodifiedRightArrow() =>
            InvokeOnMainThreadAsync(() =>
            {
                var slider = new Slider(0, 10, 10) { StepSize = 3, FlowDirection = FlowDirection.RightToLeft };
                var native = new KeyboardProbeSlider();
                var handler = new KeyboardProbeSliderHandler(native);
                handler.SetMauiContext(MauiContext);
                handler.SetVirtualView(slider);
                Assert.Same(native, handler.PlatformView);
                Assert.Equal(UIUserInterfaceLayoutDirection.RightToLeft, native.EffectiveUserInterfaceLayoutDirection);
                using var presses = new NSSet<UIPress>();

                native.Modifiers = UIKeyModifierFlags.Shift;
                native.PressesBegan(presses, null);
                Assert.Equal(1, native.ForwardedPresses);
                Assert.Equal(10d, slider.Value);

                native.Modifiers = 0;
                native.PressesBegan(presses, null);
                Assert.Equal(1, native.ForwardedPresses);
                Assert.Equal(9d, slider.Value);
            });

        sealed class KeyboardProbeSliderHandler(KeyboardProbeSlider native) : SliderHandler
        {
            protected override UISlider CreatePlatformView() => native;
        }

        sealed class KeyboardProbeSlider : SliderHandler.SteppedNativeSlider
        {
            internal UIKeyModifierFlags Modifiers { get; set; }
            internal int ForwardedPresses { get; private set; }

            internal override (UIKeyboardHidUsage Code, UIKeyModifierFlags Modifiers)? ReadKeyboardPress(NSSet<UIPress> presses)
                => (UIKeyboardHidUsage.KeyboardRightArrow, Modifiers);

            internal override void ForwardPressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
                => ForwardedPresses++;
        }

        [Fact]
        public Task DisabledSteppedSliderIgnoresTrackTaps() =>
            InvokeOnMainThreadAsync(() =>
            {
                var source = new Slider(0, 10, 3);
                var slider = new Slider(0, 10, 3) { StepSize = 3, IsEnabled = false };
                slider.SetBinding(Slider.ValueProperty, new Binding(nameof(Slider.Value), mode: BindingMode.TwoWay, source: source));
                slider.On<iOS>().SetUpdateOnTap(true);
                var handler = CreateHandler<SliderHandler>(slider);
                var native = handler.PlatformView;
                Assert.Contains(native.GestureRecognizers, recognizer => recognizer is UITapGestureRecognizer);
                native.SemanticContentAttribute = UISemanticContentAttribute.ForceLeftToRight;
                native.Frame = new CGRect(0, 0, 200, 40);
                var track = native.TrackRectForBounds(native.Bounds);
                Assert.True(track.Width > 0);
                var tap = new CGPoint(track.X + 0.9 * track.Width, track.Y + track.Height / 2);

                handler.OnTrackTapped(native, tap);
                Assert.Equal(3d, slider.Value);
                Assert.Equal(3d, source.Value);
                Assert.Equal(0.3f, native.Value, 5);

                slider.IsEnabled = true;
                handler.OnTrackTapped(native, tap);
                Assert.Equal(9d, slider.Value);
                Assert.Equal(9d, source.Value);
                Assert.Equal(0.9f, native.Value, 5);
            });

        [Fact]
        public Task SteppedRtlTrackTapRunsValueMapperOncePerTap() =>
            InvokeOnMainThreadAsync(() =>
            {
                var slider = new Slider(0, 10, 3) { StepSize = 3 };
                slider.On<iOS>().SetUpdateOnTap(true);
                int calls = 0;
                bool customize = false;
                var mapper = slider.GetRendererOverrides<ISlider>();
                mapper.Chained = [SliderHandler.Mapper];
                mapper.AppendToMapping(nameof(ISlider.Value), (elementHandler, _) =>
                {
                    if (customize)
                    {
                        calls++;
                        ((SliderHandler)elementHandler).PlatformView.Value += 0.01f;
                    }
                });
                var handler = CreateHandler<SliderHandler>(slider);
                var native = handler.PlatformView;
                Assert.Contains(native.GestureRecognizers, recognizer => recognizer is UITapGestureRecognizer);
                native.SemanticContentAttribute = UISemanticContentAttribute.ForceRightToLeft;
                native.Frame = new CGRect(0, 0, 200, 40);
                var track = native.TrackRectForBounds(native.Bounds);
                Assert.True(track.Width > 0);
                Assert.Equal(UIUserInterfaceLayoutDirection.RightToLeft, native.EffectiveUserInterfaceLayoutDirection);
                customize = true;
                Tap(0.2);
                Assert.Equal(9d, slider.Value);
                Assert.Equal(0.91f, native.Value, 5);
                Assert.Equal(1, calls);

                calls = 0;
                native.Value = 0.8f;
                Tap(0.12);
                Assert.Equal(9d, slider.Value);
                Assert.Equal(0.91f, native.Value, 5);
                Assert.Equal(1, calls);

                void Tap(double position) =>
                    handler.OnTrackTapped(native, new CGPoint(track.X + position * track.Width, track.Y + track.Height / 2));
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