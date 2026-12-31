#if IOS && !MACCATALYST
using PlatformView = Microsoft.Maui.Platform.MauiTimePicker;
#elif MACCATALYST
using PlatformView = UIKit.UIDatePicker;
#elif ANDROID
using PlatformView = Microsoft.Maui.Platform.MauiTimePicker;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.Controls.TimePicker;
#elif !PLATFORM || (!IOS && !ANDROID)
using PlatformView = System.Object;
#endif

namespace Microsoft.Maui.Handlers
{
	public partial class TimePickerHandler : ITimePickerHandler
	{
		public static IPropertyMapper<ITimePicker, ITimePickerHandler> Mapper = new PropertyMapper<ITimePicker, ITimePickerHandler>(ViewHandler.ViewMapper)
		{
#if IOS || ANDROID || WINDOWS
			[nameof(ITimePicker.Background)] = MapBackground,
#endif
#if IOS || ANDROID
			[nameof(ITimePicker.FlowDirection)] = MapFlowDirection,
#endif
			[nameof(ITimePicker.CharacterSpacing)] = MapCharacterSpacing,
			[nameof(ITimePicker.Font)] = MapFont,
			[nameof(ITimePicker.Format)] = MapFormat,
			[nameof(ITimePicker.TextColor)] = MapTextColor,
			[nameof(ITimePicker.Time)] = MapTime,
			[nameof(ITimePicker.IsOpen)] = MapIsOpen,
			[nameof(IInputBorder.Stroke)] = MapStroke,
			[nameof(IInputBorder.StrokeThickness)] = MapStrokeThickness,
			[nameof(IInputBorder.CornerRadius)] = MapCornerRadius,
		}.WithFrameworkMappingsSealed();

		public static CommandMapper<ITimePicker, ITimePickerHandler> CommandMapper = new(ViewCommandMapper)
		{
		};

		public TimePickerHandler() : base(Mapper, CommandMapper)
		{
		}

		public TimePickerHandler(IPropertyMapper? mapper)
			: base(mapper ?? Mapper, CommandMapper)
		{
		}

		public TimePickerHandler(IPropertyMapper? mapper, CommandMapper? commandMapper)
			: base(mapper ?? Mapper, commandMapper ?? CommandMapper)
		{
		}

		ITimePicker ITimePickerHandler.VirtualView => VirtualView;

		PlatformView ITimePickerHandler.PlatformView => PlatformView;

		/// <summary>
		/// Maps the abstract <see cref="IInputBorder.Stroke"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="timePicker">The associated <see cref="ITimePicker"/> instance.</param>
		public static void MapStroke(ITimePickerHandler handler, ITimePicker timePicker) =>
			InputBorderMapping.MapStroke(handler, timePicker);

		/// <summary>
		/// Maps the abstract <see cref="IInputBorder.StrokeThickness"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="timePicker">The associated <see cref="ITimePicker"/> instance.</param>
		public static void MapStrokeThickness(ITimePickerHandler handler, ITimePicker timePicker) =>
			InputBorderMapping.MapStrokeThickness(handler, timePicker);

		/// <summary>
		/// Maps the abstract <see cref="IInputBorder.CornerRadius"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="timePicker">The associated <see cref="ITimePicker"/> instance.</param>
		public static void MapCornerRadius(ITimePickerHandler handler, ITimePicker timePicker) =>
			InputBorderMapping.MapCornerRadius(handler, timePicker);
	}
}