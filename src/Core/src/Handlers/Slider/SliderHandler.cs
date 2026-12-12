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
			[nameof(ISteppedSlider.StepSize)] = MapStepSize,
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

		internal static void MapStepSize(IElementHandler handler, ISlider slider)
		{
			// A continuous slider's bulk mapping already applied its bounds and value.
			// A standalone update (including clearing a step) still has to refresh them.
			const string stepSize = nameof(ISteppedSlider.StepSize);
			if (slider is not ISteppedSlider { StepSize: not null } &&
				PropertyMapperPassScope.IsRedundantBulkPassRedirect(handler, stepSize, nameof(ISlider.Minimum)) &&
				PropertyMapperPassScope.IsRedundantBulkPassRedirect(handler, stepSize, nameof(ISlider.Maximum)) &&
				PropertyMapperPassScope.IsRedundantBulkPassRedirect(handler, stepSize, nameof(ISlider.Value)))
				return;

			handler.UpdateValue(nameof(ISlider.Minimum));
			handler.UpdateValue(nameof(ISlider.Maximum));
			handler.UpdateValue(nameof(ISlider.Value));
		}
	}
}