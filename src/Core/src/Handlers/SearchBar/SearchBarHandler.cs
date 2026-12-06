#nullable enable
#if __IOS__ || MACCATALYST
using PlatformView = Microsoft.Maui.Platform.MauiSearchBar;
#elif MONOANDROID
using PlatformView = AndroidX.AppCompat.Widget.SearchView;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.Controls.AutoSuggestBox;
#elif !PLATFORM || (!IOS && !ANDROID)
using PlatformView = System.Object;
#endif

namespace Microsoft.Maui.Handlers
{
	public partial class SearchBarHandler : ISearchBarHandler
	{
		public static IPropertyMapper<ISearchBar, ISearchBarHandler> Mapper = new PropertyMapper<ISearchBar, ISearchBarHandler>(ViewHandler.ViewMapper)
		{
#if __IOS__ || ANDROID
			[nameof(ISearchBar.IsEnabled)] = MapIsEnabled,
#endif
			[nameof(ISearchBar.Background)] = MapBackground,
			[nameof(ISearchBar.CharacterSpacing)] = MapCharacterSpacing,
			[nameof(ISearchBar.Font)] = MapFont,
			[nameof(ITextAlignment.HorizontalTextAlignment)] = MapHorizontalTextAlignment,
			[nameof(ITextAlignment.VerticalTextAlignment)] = MapVerticalTextAlignment,
			[nameof(ISearchBar.IsReadOnly)] = MapIsReadOnly,
			[nameof(ISearchBar.IsTextPredictionEnabled)] = MapIsTextPredictionEnabled,
			[nameof(ISearchBar.IsSpellCheckEnabled)] = MapIsSpellCheckEnabled,
			[nameof(ISearchBar.MaxLength)] = MapMaxLength,
			[nameof(ISearchBar.Placeholder)] = MapPlaceholder,
			[nameof(ISearchBar.PlaceholderColor)] = MapPlaceholderColor,
			[nameof(ISearchBar.Text)] = MapText,
			[nameof(ISearchBar.TextColor)] = MapTextColor,
			[nameof(ISearchBar.CursorPosition)] = MapCursorPosition,
			[nameof(ISearchBar.SelectionLength)] = MapSelectionLength,
			[nameof(ISearchBar.CancelButtonColor)] = MapCancelButtonColor,
			[nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility)] = MapClearButtonVisibility,
			[nameof(ISearchBar.SearchIconColor)] = MapSearchIconColor,
			[nameof(ISearchBar.Keyboard)] = MapKeyboard,
			[nameof(ISearchBar.ReturnType)] = MapReturnType,
#if ANDROID
			[nameof(ISearchBar.FlowDirection)] = MapFlowDirection,
#endif
		}.WithFrameworkMappingsSealed();

		public static CommandMapper<ISearchBar, ISearchBarHandler> CommandMapper = new CommandMapper<ISearchBar, ISearchBarHandler>(ViewCommandMapper)
		{
#if ANDROID
			[nameof(ISearchBar.Focus)] = MapFocus
#endif
		}.WithFrameworkMappingsSealed();

		public SearchBarHandler() : this(Mapper)
		{
		}

		public SearchBarHandler(IPropertyMapper? mapper)
			: base(mapper ?? Mapper, CommandMapper)
		{
		}

		public SearchBarHandler(IPropertyMapper? mapper, CommandMapper? commandMapper)
			: base(mapper ?? Mapper, commandMapper ?? CommandMapper)
		{
		}

		internal static void SynchronizeRetainedFocus(IElementHandler handler, IView view, object retainedPlatformView, bool isFocused)
		{
			if (view.IsFocused == isFocused)
				return;

			// Focus callbacks can disconnect the handler or attach it to another view.
			view.IsFocused = isFocused;
			if (ReferenceEquals(handler.VirtualView, view) && ReferenceEquals(handler.PlatformView, retainedPlatformView))
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
		}

		private protected override bool StopMappingOnAttachmentChange => CancelBulkMappingOnAttachmentChange;

		/// <summary>
		/// Gets whether to stop a bulk mapper pass when this handler detaches from its virtual view. The default is <see langword="true"/>.
		/// </summary>
		/// <remarks>
		/// Override to return <see langword="false"/> to let an already-running bulk mapping pass continue
		/// after reattachment or disconnection. Remaining mappings must not assume the supplied view is
		/// still attached or use the handler's native view on its behalf.
		/// </remarks>
		protected virtual bool CancelBulkMappingOnAttachmentChange => true;

		ISearchBar ISearchBarHandler.VirtualView => VirtualView;

		PlatformView ISearchBarHandler.PlatformView => PlatformView;
	}
}
