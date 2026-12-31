#nullable enable
#if __IOS__ || MACCATALYST
using PlatformView = Microsoft.Maui.Platform.MauiTextView;
#elif MONOANDROID
using PlatformView = AndroidX.AppCompat.Widget.AppCompatEditText;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.Controls.TextBox;
#elif !PLATFORM || (!IOS && !ANDROID)
using PlatformView = System.Object;
#endif

namespace Microsoft.Maui.Handlers
{
	public partial class EditorHandler : IEditorHandler
	{
		public static IPropertyMapper<IEditor, IEditorHandler> Mapper = new PropertyMapper<IEditor, IEditorHandler>(ViewHandler.ViewMapper)
		{
			[nameof(IEditor.Background)] = MapBackground,
			[nameof(IEditor.CharacterSpacing)] = MapCharacterSpacing,
			[nameof(IEditor.Font)] = MapFont,
			[nameof(IEditor.IsReadOnly)] = MapIsReadOnly,
			[nameof(IEditor.IsTextPredictionEnabled)] = MapIsTextPredictionEnabled,
			[nameof(IEditor.IsSpellCheckEnabled)] = MapIsSpellCheckEnabled,
			[nameof(IEditor.MaxLength)] = MapMaxLength,
			[nameof(IEditor.Placeholder)] = MapPlaceholder,
			[nameof(IEditor.PlaceholderColor)] = MapPlaceholderColor,
			[nameof(IEditor.Text)] = MapText,
			[nameof(IEditor.TextColor)] = MapTextColor,
			[nameof(IEditor.HorizontalTextAlignment)] = MapHorizontalTextAlignment,
			[nameof(IEditor.VerticalTextAlignment)] = MapVerticalTextAlignment,
			[nameof(IEditor.Keyboard)] = MapKeyboard,
			[nameof(IEditor.CursorPosition)] = MapCursorPosition,
			[nameof(IEditor.SelectionLength)] = MapSelectionLength,
#if IOS
			[nameof(IEditor.IsEnabled)] = MapIsEnabled,
#endif
			[nameof(IInputBorder.Stroke)] = MapStroke,
			[nameof(IInputBorder.StrokeThickness)] = MapStrokeThickness,
			[nameof(IInputBorder.CornerRadius)] = MapCornerRadius,
		}.WithFrameworkMappingsSealed();

		public static CommandMapper<IEditor, IEditorHandler> CommandMapper = new CommandMapper<IEditor, IEditorHandler>(ViewCommandMapper)
		{
#if ANDROID
			[nameof(IEditor.Focus)] = MapFocus
#endif
		}.WithFrameworkMappingsSealed();

		public EditorHandler() : this(Mapper)
		{
		}

		public EditorHandler(IPropertyMapper? mapper)
			: base(mapper ?? Mapper, CommandMapper)
		{
		}

		public EditorHandler(IPropertyMapper? mapper, CommandMapper? commandMapper)
			: base(mapper ?? Mapper, commandMapper ?? CommandMapper)
		{
		}

		IEditor IEditorHandler.VirtualView => VirtualView;

		PlatformView IEditorHandler.PlatformView => PlatformView;

		/// <summary>
		/// Maps the abstract <see cref="IInputBorder.Stroke"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="editor">The associated <see cref="IEditor"/> instance.</param>
		public static void MapStroke(IEditorHandler handler, IEditor editor) =>
			InputBorderMapping.MapStroke(handler, editor);

		/// <summary>
		/// Maps the abstract <see cref="IInputBorder.StrokeThickness"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="editor">The associated <see cref="IEditor"/> instance.</param>
		public static void MapStrokeThickness(IEditorHandler handler, IEditor editor) =>
			InputBorderMapping.MapStrokeThickness(handler, editor);

		/// <summary>
		/// Maps the abstract <see cref="IInputBorder.CornerRadius"/> property to the platform-specific implementations.
		/// </summary>
		/// <param name="handler">The associated handler.</param>
		/// <param name="editor">The associated <see cref="IEditor"/> instance.</param>
		public static void MapCornerRadius(IEditorHandler handler, IEditor editor) =>
			InputBorderMapping.MapCornerRadius(handler, editor);
	}
}
