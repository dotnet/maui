#nullable enable
#if __IOS__ || MACCATALYST
using PlatformView = Microsoft.Maui.Platform.MauiCheckBox;
#elif __ANDROID__
using PlatformView = Microsoft.Maui.Platform.MauiTriStateCheckBox;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.Controls.CheckBox;
#elif (NETSTANDARD || !PLATFORM)
using PlatformView = System.Object;
#endif

namespace Microsoft.Maui.Handlers
{
	/// <summary>Represents the platform-specific handler for <see cref="ITriStateCheckbox"/>.</summary>
	public partial class TriStateCheckboxHandler : ITriStateCheckboxHandler
	{
		public static IPropertyMapper<ITriStateCheckbox, ITriStateCheckboxHandler> Mapper = new PropertyMapper<ITriStateCheckbox, ITriStateCheckboxHandler>(ViewHandler.ViewMapper)
		{
#if MONOANDROID
			[nameof(ITriStateCheckbox.Background)] = MapBackground,
#elif WINDOWS || IOS || MACCATALYST
			[nameof(ITriStateCheckbox.Background)] = MapOwnedBackground,
#endif
			[nameof(ITriStateCheckbox.IsChecked)] = MapIsChecked,
			[nameof(ITriStateCheckbox.Foreground)] = MapForeground,
			[nameof(ICheckBoxContent.Content)] = static (handler, view) =>
				(handler as TriStateCheckboxHandler)?.UpdateContent((view as ICheckBoxContent)?.Content),
#if __ANDROID__ || __IOS__ || MACCATALYST
			[nameof(IViewHandler.ContainerView)] = CheckBoxHandler.MapContentContainer,
#endif
#if __ANDROID__
			[nameof(IView.FlowDirection)] = MapContentFlowDirection,
			[nameof(IView.Opacity)] = CheckBoxHandler.MapContentOpacity,
			[nameof(IView.MinimumWidth)] = CheckBoxHandler.MapContentMinimumWidth,
			[nameof(IView.MinimumHeight)] = CheckBoxHandler.MapContentMinimumHeight,
#endif
		}.WithFrameworkMappingsSealed();

		public static CommandMapper<ITriStateCheckbox, ITriStateCheckboxHandler> CommandMapper = new(ViewCommandMapper)
		{
		};

		public TriStateCheckboxHandler() : base(Mapper, CommandMapper)
		{
		}

		public TriStateCheckboxHandler(IPropertyMapper? mapper)
			: base(mapper ?? Mapper, CommandMapper)
		{
		}

		public TriStateCheckboxHandler(IPropertyMapper? mapper, CommandMapper? commandMapper)
			: base(mapper ?? Mapper, commandMapper ?? CommandMapper)
		{
		}

		ITriStateCheckbox ITriStateCheckboxHandler.VirtualView => VirtualView;
		PlatformView ITriStateCheckboxHandler.PlatformView => PlatformView;

		internal void DetachContentBeforeLogicalRemoval() => DetachPlatformContent();

		partial void UpdateContent(object? content);
		partial void DetachPlatformContent();

#if MONOANDROID
		/// <summary>Maps the background to the platform control.</summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="checkbox">The associated view.</param>
		public static partial void MapBackground(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox);
#endif

		/// <summary>Maps the nullable checked state to the platform control.</summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="checkbox">The associated view.</param>
		public static partial void MapIsChecked(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox);

		/// <summary>Maps the foreground to the platform control.</summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="checkbox">The associated view.</param>
		public static partial void MapForeground(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox);
	}
}
