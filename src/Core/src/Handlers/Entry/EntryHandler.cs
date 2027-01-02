#nullable enable
#if __IOS__ || MACCATALYST
using PlatformView = Microsoft.Maui.Platform.MauiTextField;
#elif MONOANDROID
using PlatformView = AndroidX.AppCompat.Widget.AppCompatEditText;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.Controls.TextBox;
#elif !PLATFORM || (!IOS && !ANDROID)
using PlatformView = System.Object;
#endif

using System;

namespace Microsoft.Maui.Handlers
{
	public partial class EntryHandler : IEntryHandler
	{
		private static readonly IPropertyMapper<IEntry, IEntryHandler> EntryPriorityMapper = new PropertyMapper<IEntry, IEntryHandler>()
		{
			[nameof(IEntry.MaxLength)] = MapMaxLength,
		};

		public static IPropertyMapper<IEntry, IEntryHandler> Mapper = new PropertyMapper<IEntry, IEntryHandler>(ViewHandler.ViewMapper, EntryPriorityMapper)
		{
			[nameof(IEntry.Background)] = MapBackground,
			[nameof(IEntry.CharacterSpacing)] = MapCharacterSpacing,
			[nameof(IEntry.ClearButtonVisibility)] = MapClearButtonVisibility,
			[nameof(IEntry.Font)] = MapFont,
			[nameof(IEntry.IsPassword)] = MapIsPassword,
			[nameof(IEntry.HorizontalTextAlignment)] = MapHorizontalTextAlignment,
			[nameof(IEntry.VerticalTextAlignment)] = MapVerticalTextAlignment,
			[nameof(IEntry.IsReadOnly)] = MapIsReadOnly,
			[nameof(IEntry.IsTextPredictionEnabled)] = MapIsTextPredictionEnabled,
			[nameof(IEntry.IsSpellCheckEnabled)] = MapIsSpellCheckEnabled,
			[nameof(IEntry.Keyboard)] = MapKeyboard,
			[nameof(IEntry.Placeholder)] = MapPlaceholder,
			[nameof(IEntry.PlaceholderColor)] = MapPlaceholderColor,
			[nameof(IEntry.ReturnType)] = MapReturnType,
			[nameof(IEntry.Text)] = MapText,
			[nameof(IEntry.TextColor)] = MapTextColor,
			[nameof(IEntry.CursorPosition)] = MapCursorPosition,
			[nameof(IEntry.SelectionLength)] = MapSelectionLength,
			[nameof(IInputBorder.Stroke)] = MapStroke,
			[nameof(IInputBorder.StrokeThickness)] = MapStrokeThickness,
			[nameof(IInputBorder.CornerRadius)] = MapCornerRadius,
		}.WithFrameworkMappingsSealed();

		public static CommandMapper<IEntry, IEntryHandler> CommandMapper = new CommandMapper<IEntry, IEntryHandler>(ViewCommandMapper)
		{
#if ANDROID
			[nameof(IEntry.Focus)] = MapFocus
#endif
		}.WithFrameworkMappingsSealed();

		public EntryHandler() : this(Mapper)
		{
		}

		public EntryHandler(IPropertyMapper? mapper)
			: base(mapper ?? Mapper, CommandMapper)
		{
		}

		public EntryHandler(IPropertyMapper? mapper, CommandMapper? commandMapper)
			: base(mapper ?? Mapper, commandMapper ?? CommandMapper)
		{
		}

		IEntry IEntryHandler.VirtualView => VirtualView;

		PlatformView IEntryHandler.PlatformView => PlatformView;

		/// <summary>
		/// Maps the abstract <see cref="IInputBorder.Stroke"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="entry">The associated <see cref="IEntry"/> instance.</param>
		public static void MapStroke(IEntryHandler handler, IEntry entry) =>
			InputBorderMapping.MapStroke(handler, entry);

		/// <summary>
		/// Maps the abstract <see cref="IInputBorder.StrokeThickness"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="entry">The associated <see cref="IEntry"/> instance.</param>
		public static void MapStrokeThickness(IEntryHandler handler, IEntry entry) =>
			InputBorderMapping.MapStrokeThickness(handler, entry);

		/// <summary>
		/// Maps the abstract <see cref="IInputBorder.CornerRadius"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="entry">The associated <see cref="IEntry"/> instance.</param>
		public static void MapCornerRadius(IEntryHandler handler, IEntry entry) =>
			InputBorderMapping.MapCornerRadius(handler, entry);
	}
}
