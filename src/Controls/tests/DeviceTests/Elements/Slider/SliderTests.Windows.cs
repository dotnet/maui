#nullable enable annotations

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SliderTests
	{
		[Fact]
		public Task ContinuousWindowsSliderUpdatesManagedValueBeforeNativeSubscriberAfterReload()
		{
			var slider = new Slider(0, 10, 3);
			return CreateHandlerAndAddToWindow<SliderHandler>(slider, async handler =>
			{
				var native = handler.PlatformView;
				Assert.True(native.IsLoaded);
				var parent = Assert.IsAssignableFrom<MauiPanel>(VisualTreeHelper.GetParent(native));
				var children = parent.CachedChildren;
				int index = children.IndexOf(native);
				Assert.InRange(index, 0, children.Count - 1);
				var unloaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				double? observedValue = null;
				native.ValueChanged += ObserveValue;
				native.Unloaded += OnUnloaded;
				native.Loaded += OnLoaded;
				try
				{
					native.Value = 4;
					Assert.Equal(4d, observedValue);

					children.RemoveAt(index);
					await unloaded.Task.WaitAsync(TimeSpan.FromSeconds(5));
					children.Insert(index, native);
					await loaded.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Same(handler, slider.Handler);
					Assert.Same(native, handler.PlatformView);
					Assert.Equal(4d, slider.Value);

					observedValue = null;
					native.Value = 6;
					Assert.Equal(6d, observedValue);
				}
				finally
				{
					native.ValueChanged -= ObserveValue;
					native.Unloaded -= OnUnloaded;
					native.Loaded -= OnLoaded;
					if (!children.Contains(native))
						children.Insert(index, native);
				}

				void ObserveValue(object sender, RangeBaseValueChangedEventArgs args) => observedValue = slider.Value;
				void OnUnloaded(object sender, RoutedEventArgs args) => unloaded.TrySetResult();
				void OnLoaded(object sender, RoutedEventArgs args) => loaded.TrySetResult();
			});
		}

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

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task SteppedWindowsBoundsChangeRunsCustomValueMapping(bool updateMinimum)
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
				handler.UpdateValue(nameof(ISlider.Value));
				Assert.Equal(3.01, native.Value, 6);
				calls = 0;

				if (updateMinimum)
					slider.Minimum = -3;
				else
					slider.Maximum = 11;

				Assert.Equal(slider.Minimum, native.Minimum);
				Assert.Equal(slider.Maximum, native.Maximum);
				Assert.Equal(1, calls);
				Assert.Equal(3d, slider.Value);
				Assert.Equal(3.01, native.Value, 6);
			});
		}

		[Fact]
		public Task ClearingWindowsStepSizeGuardsCustomValueMapping()
		{
			var slider = new Slider(0, 10, 4) { StepSize = 3 };
			int writes = 0;
			bool customize = false;
			var mapper = slider.GetRendererOverrides<ISlider>();
			mapper.Chained = [SliderHandler.Mapper];
			mapper.AppendToMapping(nameof(ISlider.Value), (handler, _) =>
			{
				if (customize)
					((SliderHandler)handler).PlatformView.Value = ++writes == 1 ? 4.01 : 4.02;
			});

			return CreateHandlerAndAddToWindow<SliderHandler>(slider, handler =>
			{
				var native = handler.PlatformView;
				Assert.True(native.IsLoaded);
				Assert.Equal(3d, slider.Value);
				customize = true;

				slider.StepSize = null;
				Assert.Equal(4d, slider.Value);
				Assert.True(writes >= 2);
				Assert.Equal(4.02, native.Value, 6);

				customize = false;
				native.Value = 5.25;
				Assert.Equal(5.25, slider.Value);
			});
		}

		[Fact]
		public Task ReusedWindowsSliderHandlerGuardsBulkValueMapping()
		{
			var original = new Slider(0, 10, 2);
			var replacement = new Slider(0, 10, 3) { StepSize = 1 };
			int writes = 0;
			var mapper = replacement.GetRendererOverrides<ISlider>();
			mapper.Chained = [SliderHandler.Mapper];
			mapper.AppendToMapping(nameof(ISlider.Value), (handler, view) =>
			{
				if (view.Value == 3)
				{
					writes++;
					((SliderHandler)handler).PlatformView.Value = 4;
				}
			});

			return CreateHandlerAndAddToWindow<SliderHandler>(original, handler =>
			{
				var native = handler.PlatformView;
				Assert.True(native.IsLoaded);
				native.StepFrequency = 0.5;

				handler.SetVirtualView(replacement);

				Assert.Same(native, handler.PlatformView);
				Assert.True(writes > 0);
				Assert.Equal(3d, replacement.Value);
				Assert.Equal(4d, native.Value);

				replacement.StepSize = null;
				native.Value = 6.5;
				Assert.Equal(6.5, replacement.Value);

				replacement.StepSize = 2;
				var continuousReplacement = new Slider(0, 10, 4);
				handler.SetVirtualView(continuousReplacement);
				Assert.Equal(0.5, native.StepFrequency);
				Assert.Equal(4d, native.Value);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task StandaloneWindowsSliderBulkMappingDoesNotWriteBackWhenStepped(bool enumerate)
		{
			var source = new Slider(0, 10, 3);
			var slider = new Slider(0, 10, 3) { StepSize = 1 };
			slider.SetBinding(Slider.ValueProperty, new Binding(nameof(Slider.Value), mode: BindingMode.TwoWay, source: source));
			var mapper = slider.GetRendererOverrides<ISlider>();
			mapper.Chained = [SliderHandler.Mapper];
			bool customize = false;
			mapper.AppendToMapping(nameof(ISlider.Value), (handler, view) =>
			{
				if (customize && view.Value == 3)
					((SliderHandler)handler).PlatformView.Value = 4;
			});

			return CreateHandlerAndAddToWindow<SliderHandler>(slider, handler =>
			{
				var native = handler.PlatformView;
				Assert.True(native.IsLoaded);
				customize = true;

				IPropertyMapper dispatcher = enumerate ? new EnumeratingWindowsSliderMapper(mapper) : mapper;
				dispatcher.UpdateProperties(handler, slider);

				Assert.Equal(4d, native.Value);
				Assert.Equal(3d, slider.Value);
				Assert.Equal(3d, source.Value);

				native.Value = 5;
				Assert.Equal(5d, slider.Value);
				Assert.Equal(5d, source.Value);
			});
		}

		sealed class EnumeratingWindowsSliderMapper(IPropertyMapper mapper) : IPropertyMapper
		{
			public Action<IElementHandler, IElement>? GetProperty(string key) => mapper.GetProperty(key);
			public IEnumerable<string> GetKeys() => mapper.GetKeys();
			public void UpdateProperty(IElementHandler handler, IElement view, string key) => mapper.UpdateProperty(handler, view, key);

			public void UpdateProperties(IElementHandler handler, IElement view)
			{
				foreach (string key in GetKeys())
					UpdateProperty(handler, view, key);
			}
		}

		[Fact]
		public Task DisabledSteppedWindowsSliderConsumesDirectionalInputWithoutMoving()
		{
			var source = new Slider(0, 10, 3);
			var slider = new Slider(0, 10, 3) { StepSize = 3, IsEnabled = false };
			slider.SetBinding(Slider.ValueProperty, new Binding(nameof(Slider.Value), mode: BindingMode.TwoWay, source: source));
			int changes = 0;
			slider.ValueChanged += (_, _) => changes++;
			var mapper = slider.GetRendererOverrides<ISlider>();
			mapper.Chained = [SliderHandler.Mapper];
			mapper.AppendToMapping(nameof(ISlider.IsEnabled), (handler, _) => ((SliderHandler)handler).PlatformView.IsEnabled = true);

			return CreateHandlerAndAddToWindow<SliderHandler>(slider, handler =>
			{
				var native = handler.PlatformView;
				Assert.True(native.IsEnabled);
				Assert.True(handler.TryHandleStepKey(native, VirtualKey.Right));
				Assert.Equal(3d, native.Value);
				Assert.Equal(3d, slider.Value);
				Assert.Equal(3d, source.Value);
				Assert.Equal(0, changes);
			});
		}

		[Fact]
		public Task ClearingWindowsStepSizeRestoresCustomizedFrequency()
		{
			var slider = new Slider(0, 10, 4);
			return CreateHandlerAndAddToWindow<SliderHandler>(slider, handler =>
			{
				var native = handler.PlatformView;
				Assert.True(native.IsLoaded);
				native.StepFrequency = 0.5;

				slider.StepSize = 2;
				Assert.Equal(2d, native.StepFrequency);
				slider.StepSize = 5;
				Assert.Equal(5d, native.StepFrequency);

				slider.StepSize = null;
				Assert.Equal(0.5d, native.StepFrequency);

				native.StepFrequency = 0.25;
				slider.StepSize = 2;
				slider.StepSize = null;
				Assert.Equal(0.25, native.StepFrequency);
			});
		}

		[Fact]
		public Task ClearingInitiallySteppedWindowsSliderUsesContinuousFrequency()
		{
			var slider = new Slider { StepSize = 0.25, Value = 0.5 };
			return CreateHandlerAndAddToWindow<SliderHandler>(slider, handler =>
			{
				var native = handler.PlatformView;
				Assert.Equal(0.25, native.StepFrequency);

				slider.StepSize = null;
				Assert.Equal(0.001, native.StepFrequency);
				native.Value = 0.375;
				Assert.Equal(0.375, slider.Value);
			});
		}

		[Theory]
		[InlineData(null, 0.001)]
		[InlineData(0.25, 0.25)]
		public Task ClearingWindowsStepSizeAfterRangeChangeUsesCurrentDefaultOrCustomFrequency(double? customFrequency, double expectedFrequency)
		{
			var slider = new Slider(0, 1000, 0);
			return CreateHandlerAndAddToWindow<SliderHandler>(slider, handler =>
			{
				var native = handler.PlatformView;
				Assert.Equal(1d, native.StepFrequency);
				if (customFrequency is double frequency)
					native.StepFrequency = frequency;

				slider.StepSize = 10;
				slider.Maximum = 1;
				slider.StepSize = null;

				Assert.Equal(expectedFrequency, native.StepFrequency);
			});
		}

		[Fact]
		public Task SteppedWindowsSliderSynchronizesNativeInputAndBinding()
		{
			var source = new Slider(0, 10, 3);
			var slider = new Slider(0, 10, 3);
			slider.SetBinding(Slider.ValueProperty, new Binding(nameof(Slider.Value), mode: BindingMode.TwoWay, source: source));

			return CreateHandlerAndAddToWindow<SliderHandler>(slider, handler =>
			{
				var native = handler.PlatformView;
				Assert.True(native.IsLoaded);
				double continuousFrequency = native.StepFrequency;

				slider.StepSize = 3;
				Assert.InRange(native.StepFrequency, double.Epsilon, 0.001);
				AssertSelection(3);

				native.Value = 9.75;
				AssertSelection(10);

				Assert.True(handler.TryHandleStepKey(native, VirtualKey.Down));
				AssertSelection(9);

				slider.StepSize = 2;
				Assert.Equal(2d, native.StepFrequency);
				AssertSelection(10);

				slider.StepSize = null;
				Assert.Equal(continuousFrequency, native.StepFrequency);
				AssertSelection(9);
				Assert.False(handler.TryHandleStepKey(native, VirtualKey.Down));
				native.Value = 8.25;
				AssertSelection(8.25);

				void AssertSelection(double expected)
				{
					Assert.Equal(expected, slider.Value);
					Assert.Equal(expected, native.Value);
					Assert.Equal(expected, source.Value);
				}
			});
		}
	}
}
