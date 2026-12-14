#nullable enable
#if __IOS__ || MACCATALYST
using PlatformView = UIKit.UISlider;
#elif MONOANDROID
using PlatformView = Android.Widget.SeekBar;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.Controls.Slider;
#elif !PLATFORM || (!IOS && !ANDROID)
using PlatformView = System.Object;
#endif

namespace Microsoft.Maui.Handlers
{
	public partial class SliderHandler : ISliderHandler
	{
		public static IPropertyMapper<ISlider, ISliderHandler> Mapper = new PropertyMapper<ISlider, ISliderHandler>(ViewHandler.ViewMapper)
		{
			[nameof(ISlider.Maximum)] = MapMaximum,
			[nameof(ISlider.MaximumTrackColor)] = MapMaximumTrackColor,
			[nameof(ISlider.Minimum)] = MapMinimum,
			[nameof(ISlider.MinimumTrackColor)] = MapMinimumTrackColor,
			[nameof(ISlider.ThumbColor)] = MapThumbColor,
			[nameof(ISlider.ThumbImageSource)] = MapThumbImageSource,
			[nameof(ISlider.Value)] = MapValue,
#if ANDROID
			[nameof(ISteppedSlider.StepSize)] = MapSeekBarStepSize,
#else
			[nameof(ISteppedSlider.StepSize)] = SliderStepMapper.MapRangeAndValue,
#endif
#if WINDOWS
			[nameof(ISlider.Background)] = MapBackgroundColor
#endif
		}.WithFrameworkMappingsSealed();

		public static CommandMapper<ISlider, ISliderHandler> CommandMapper = new(ViewCommandMapper)
		{
		};

		public SliderHandler() : base(Mapper, CommandMapper)
		{
		}

		public SliderHandler(IPropertyMapper? mapper)
			: base(mapper ?? Mapper, CommandMapper)
		{
		}

		public SliderHandler(IPropertyMapper? mapper, CommandMapper? commandMapper)
			: base(mapper ?? Mapper, commandMapper ?? CommandMapper)
		{
		}

		ISlider ISliderHandler.VirtualView => VirtualView;

		PlatformView ISliderHandler.PlatformView => PlatformView;
	}

	internal static class SliderStepMapper
	{
		internal static void MapRangeAndValue(IElementHandler handler, ISlider slider)
		{
			if (IsContinuousStepSizeBulkMapping(handler, slider))
				return;

			handler.UpdateValue(nameof(ISlider.Minimum));
			handler.UpdateValue(nameof(ISlider.Maximum));
			handler.UpdateValue(nameof(ISlider.Value));
		}

		internal static bool IsContinuousStepSizeBulkMapping(IElementHandler handler, ISlider slider)
		{
			if (slider is ISteppedSlider { StepSize: not null })
				return false;

			var pass = PropertyMapperPassScope.Current;
			// A custom UpdateProperties implementation can enumerate the keys without creating a pass.
			return pass is not null && ReferenceEquals(pass.Handler, handler)
				? pass.IsMappingKey(handler, nameof(ISteppedSlider.StepSize))
				: handler is ElementHandler { IsApplyingMapper: true };
		}
	}
}