#nullable enable
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Microsoft.Maui.Handlers
{
	public partial class EditorHandler : ViewHandler<IEditor, TextBox>
	{
		bool _set;
		bool _suppressTextFeedback;

		protected override TextBox CreatePlatformView() =>
			new TextBox
			{
				AcceptsReturn = true,
				TextWrapping = TextWrapping.Wrap,
			};

		public override void SetVirtualView(IView view)
		{
			base.SetVirtualView(view);

			if (!_set)
				PlatformView.SelectionChanged += OnSelectionChanged;

			_set = true;
		}

		protected override void ConnectHandler(TextBox platformView)
		{
			platformView.TextChanged += OnTextChanged;
			platformView.LostFocus += OnLostFocus;
			platformView.SizeChanged += OnPlatformViewSizeChanged;
		}

		protected override void DisconnectHandler(TextBox platformView)
		{
			platformView.SizeChanged -= OnPlatformViewSizeChanged;
			platformView.TextChanged -= OnTextChanged;
			platformView.LostFocus -= OnLostFocus;

			if (_set)
				platformView.SelectionChanged -= OnSelectionChanged;

			_set = false;
		}

		public static void MapText(IEditorHandler handler, IEditor editor) =>
			handler.PlatformView?.UpdateText(editor);

		public static void MapPlaceholder(IEditorHandler handler, IEditor editor) =>
			handler.PlatformView?.UpdatePlaceholder(editor);

		public static void MapPlaceholderColor(IEditorHandler handler, IEditor editor) =>
			handler.PlatformView?.UpdatePlaceholderColor(editor);

		public static void MapCharacterSpacing(IEditorHandler handler, IEditor editor) =>
			handler.PlatformView?.UpdateCharacterSpacing(editor);

		public static void MapMaxLength(IEditorHandler handler, IEditor editor)
		{
			if (handler.PlatformView is not TextBox platformView)
				return;

			if (handler is not EditorHandler editorHandler || !editorHandler.HasPendingPropertyUpdateDuringMapping(nameof(IEditor.Text)))
			{
				platformView.UpdateMaxLength(editor);
				return;
			}

			var previous = editorHandler._suppressTextFeedback;
			editorHandler._suppressTextFeedback = true;
			try
			{
				platformView.UpdateMaxLength(editor);
			}
			finally
			{
				editorHandler._suppressTextFeedback = previous;
			}
		}

		public static void MapIsTextPredictionEnabled(IEditorHandler handler, IEditor editor) =>
			handler.PlatformView?.UpdateIsTextPredictionEnabled(editor);

		public static void MapIsSpellCheckEnabled(IEditorHandler handler, IEditor editor) =>
			handler.PlatformView?.UpdateIsSpellCheckEnabled(editor);

		public static void MapFont(IEditorHandler handler, IEditor editor) =>
			handler.PlatformView?.UpdateFont(editor, handler.GetRequiredService<IFontManager>());

		public static void MapIsReadOnly(IEditorHandler handler, IEditor editor) =>
			handler.PlatformView?.UpdateIsReadOnly(editor);

		public static void MapBackground(IEditorHandler handler, IEditor editor) =>
			handler.PlatformView?.UpdateBackground(editor);

		public static void MapTextColor(IEditorHandler handler, IEditor editor) =>
			handler.PlatformView?.UpdateTextColor(editor);

		public static void MapHorizontalTextAlignment(IEditorHandler handler, IEditor editor) =>
			handler.PlatformView?.UpdateHorizontalTextAlignment(editor);

		public static void MapCursorPosition(IEditorHandler handler, IEditor editor) =>
			handler.PlatformView?.UpdateCursorPosition(editor);

		public static void MapSelectionLength(IEditorHandler handler, IEditor editor) =>
			UpdateTextInputSelectionLength(handler, editor);

		public static void MapVerticalTextAlignment(IEditorHandler handler, IEditor editor) =>
			handler.PlatformView?.UpdateVerticalTextAlignment(editor);

		public static void MapKeyboard(IEditorHandler handler, IEditor editor) =>
			handler.PlatformView?.UpdateKeyboard(editor);

		void OnTextChanged(object sender, TextChangedEventArgs args)
		{
			IElementHandler handler = this;
			if (_suppressTextFeedback || sender is not TextBox platformView || handler.VirtualView is not IEditor editor ||
				!ReferenceEquals(PlatformViewWithoutUpdateBarrier, platformView))
				return;

			var text = platformView.Text;
			if (ReferenceEquals(handler.PlatformView, platformView) && ReferenceEquals(handler.VirtualView, editor))
				editor.UpdateText(text);
		}

		void OnLostFocus(object? sender, RoutedEventArgs e) =>
			VirtualView?.Completed();

		void OnPlatformViewSizeChanged(object sender, SizeChangedEventArgs e) =>
			MauiTextBox.InvalidateAttachedProperties(PlatformView);

		private void OnSelectionChanged(object sender, RoutedEventArgs e)
		{
			if (sender is not TextBox platformView || VirtualView is not IEditor editor)
				return;

			var cursorPosition = platformView.GetCursorPosition();
			var selectedTextLength = platformView.SelectionLength;

			if (editor.CursorPosition != cursorPosition && !HasPendingPropertyUpdateDuringMapping(nameof(IEditor.CursorPosition)))
				editor.CursorPosition = cursorPosition;

			if (editor.SelectionLength != selectedTextLength && !ShouldPreserveTextInputSelectionLength(editor))
				editor.SelectionLength = selectedTextLength;
		}
	}
}