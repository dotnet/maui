#if __IOS__ || MACCATALYST
using PlatformView = Microsoft.Maui.Platform.MauiPicker;
#elif MONOANDROID
using PlatformView = Microsoft.Maui.Platform.MauiPicker;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.Controls.ComboBox;
#elif !PLATFORM || (!IOS && !ANDROID)
using PlatformView = System.Object;
#endif

namespace Microsoft.Maui.Handlers
{
	public partial class PickerHandler : IPickerHandler
	{
		static readonly PropertyMapper<IPicker, PickerHandler> DefaultMapper = new PropertyMapper<IPicker, PickerHandler>(ViewMapper)
		{
#if __ANDROID__ || WINDOWS
			[nameof(IPicker.Background)] = MapBackground,
#endif
#if __ANDROID__
			[nameof(IView.IsEnabled)] = MapIsEnabled,
#endif
#if IOS || MACCATALYST
			[nameof(IView.IsEnabled)] = static (handler, picker) =>
			{
				MapMenuIsEnabled(handler, picker);
				handler.UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));
			},
			[nameof(IView.Semantics)] = MapMenuSemantics,
			[nameof(IView.AutomationId)] = MapMenuAutomationId,
			[IsInAccessibleTreeKey] = MapMenuIsInAccessibleTree,
#endif
			[nameof(IPicker.CharacterSpacing)] = MapCharacterSpacing,
			[nameof(IPicker.Font)] = MapFont,
			[nameof(IPicker.SelectedIndex)] = MapSelectedIndex,
			[nameof(IPicker.TextColor)] = MapTextColor,
			[nameof(IPicker.Title)] = MapTitle,
			[nameof(IPicker.TitleColor)] = MapTitleColor,
			[nameof(ITextAlignment.HorizontalTextAlignment)] = MapHorizontalTextAlignment,
			[nameof(ITextAlignment.VerticalTextAlignment)] = MapVerticalTextAlignment,
			[nameof(IPicker.Items)] = MapItems,
			[nameof(IPicker.PresentationMode)] = MapPresentationMode,
			[nameof(IPicker.IsOpen)] = MapIsOpen,
			[nameof(IPickerClearButton.IsClearButtonVisible)] = MapIsClearButtonVisible,
			[nameof(IInputBorder.Stroke)] = MapStroke,
			[nameof(IInputBorder.StrokeThickness)] = MapStrokeThickness,
			[nameof(IInputBorder.CornerRadius)] = MapCornerRadius,
		}.WithFrameworkMappingsSealed();

		public static IPropertyMapper<IPicker, IPickerHandler> Mapper = DefaultMapper;

		static readonly CommandMapper<IPicker, IPickerHandler> DefaultCommandMapper = new(ViewCommandMapper)
		{
#if ANDROID
			[nameof(IPicker.Focus)] = MapFocus,
			[nameof(IPicker.Unfocus)] = MapUnfocus
#elif IOS || MACCATALYST
			[nameof(IPicker.Focus)] = MapFocus,
			[nameof(IPicker.Unfocus)] = MapUnfocus
#endif
		};

		public static CommandMapper<IPicker, IPickerHandler> CommandMapper = DefaultCommandMapper;

		public PickerHandler() : base(Mapper, CommandMapper)
		{
		}

		public PickerHandler(IPropertyMapper? mapper)
			: base(mapper ?? Mapper, CommandMapper)
		{
		}

		public PickerHandler(IPropertyMapper? mapper, CommandMapper? commandMapper)
			: base(mapper ?? Mapper, commandMapper ?? CommandMapper)
		{
		}

		IPicker IPickerHandler.VirtualView => VirtualView;

		PlatformView IPickerHandler.PlatformView => PlatformView;

		/// <summary>Updates the optional clear-selection affordance.</summary>
		/// <param name="handler">The picker handler.</param>
		/// <param name="picker">The picker.</param>
		public static void MapIsClearButtonVisible(IPickerHandler handler, IPicker picker)
		{
			if (handler is PickerHandler pickerHandler)
				pickerHandler.UpdateClearButton();
		}

		partial void UpdateClearButton();

		/// <summary>
		/// Maps the abstract <see cref="IInputBorder.Stroke"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="picker">The associated <see cref="IPicker"/> instance.</param>
		public static void MapStroke(IPickerHandler handler, IPicker picker) =>
			InputBorderMapping.MapStroke(handler, picker);

		/// <summary>
		/// Maps the abstract <see cref="IInputBorder.StrokeThickness"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="picker">The associated <see cref="IPicker"/> instance.</param>
		public static void MapStrokeThickness(IPickerHandler handler, IPicker picker) =>
			InputBorderMapping.MapStrokeThickness(handler, picker);

		/// <summary>
		/// Maps the abstract <see cref="IInputBorder.CornerRadius"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="picker">The associated <see cref="IPicker"/> instance.</param>
		public static void MapCornerRadius(IPickerHandler handler, IPicker picker) =>
			InputBorderMapping.MapCornerRadius(handler, picker);
	}
}
