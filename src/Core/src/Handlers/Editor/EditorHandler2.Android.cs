using System;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Microsoft.Maui.Graphics;
using static Android.Views.View;

namespace Microsoft.Maui.Handlers;

public class EditorHandler2 : ViewHandler<IEditor, MauiMaterialEditText>
{
	bool _set;

	public static PropertyMapper<IEditor, EditorHandler2> Mapper =
		new PropertyMapper<IEditor, EditorHandler2>(ViewMapper)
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
		}.WithFrameworkMappingsSealed();

	public static CommandMapper<IEditor, EditorHandler2> CommandMapper =
		new CommandMapper<IEditor, EditorHandler2>(ViewCommandMapper)
		{
			[nameof(IEditor.Focus)] = MapFocus
		}.WithFrameworkMappingsSealed();

	public EditorHandler2() : base(Mapper, CommandMapper)
	{
	}

	protected override MauiMaterialEditText CreatePlatformView()
	{
		var editText = new MauiMaterialEditText(MauiMaterialContextThemeWrapper.Create(Context))
		{
			ImeOptions = ImeAction.Done,
			Gravity = GravityFlags.Top,
			TextAlignment = global::Android.Views.TextAlignment.ViewStart,
		};

		editText.SetSingleLine(false);
		editText.SetHorizontallyScrolling(false);

		return editText;
	}

	public override void SetVirtualView(IView view)
	{
		base.SetVirtualView(view);

		if (!_set)
		{
			PlatformView.SelectionChanged += OnSelectionChanged;
		}

		_set = true;
	}

	protected override void ConnectHandler(MauiMaterialEditText platformView)
	{
		platformView.TextChanged += OnTextChanged;
		platformView.FocusChange += OnFocusChange;
	}

	protected override void DisconnectHandler(MauiMaterialEditText platformView)
	{
		platformView.TextChanged -= OnTextChanged;
		platformView.FocusChange -= OnFocusChange;

		if (_set)
		{
			platformView.SelectionChanged -= OnSelectionChanged;
		}

		_set = false;
	}

	public static void MapBackground(EditorHandler2 handler, IEditor editor)
	{
		handler.PlatformView?.UpdateBackground(editor);
	}

	public static void MapText(EditorHandler2 handler, IEditor editor)
	{
		if (TryApplyPendingTextInputMaxLength(handler, editor))
			handler.PlatformView?.UpdateText(editor);
	}

	public static void MapTextColor(EditorHandler2 handler, IEditor editor)
	{
		handler.PlatformView?.UpdateTextColor(editor);
	}

	public static void MapPlaceholder(EditorHandler2 handler, IEditor editor)
	{
		handler.PlatformView?.UpdatePlaceholder(editor);
	}

	public static void MapPlaceholderColor(EditorHandler2 handler, IEditor editor)
	{
		handler.PlatformView?.UpdatePlaceholderColor(editor);
	}

	public static void MapCharacterSpacing(EditorHandler2 handler, IEditor editor)
	{
		handler.PlatformView?.UpdateCharacterSpacing(editor);
	}

	public static void MapMaxLength(EditorHandler2 handler, IEditor editor)
	{
		UpdateTextInputMaxLength(handler, handler.PlatformView, editor);
	}

	public static void MapIsReadOnly(EditorHandler2 handler, IEditor editor)
	{
		if (TryUpdateTextInputText(handler, editor))
			handler.PlatformView.UpdateIsReadOnly(editor);
	}

	public static void MapIsTextPredictionEnabled(EditorHandler2 handler, IEditor editor)
	{
		handler.PlatformView?.UpdateIsTextPredictionEnabled(editor);
	}

	public static void MapIsSpellCheckEnabled(EditorHandler2 handler, IEditor editor)
	{
		handler.PlatformView?.UpdateIsSpellCheckEnabled(editor);
	}

	public static void MapFont(EditorHandler2 handler, IEditor editor)
	{
		handler.PlatformView?.UpdateFont(editor, handler.GetRequiredService<IFontManager>());
	}

	public static void MapHorizontalTextAlignment(EditorHandler2 handler, IEditor editor)
	{
		handler.PlatformView?.UpdateHorizontalTextAlignment(editor);
	}

	public static void MapVerticalTextAlignment(EditorHandler2 handler, IEditor editor)
	{
		handler.PlatformView?.UpdateVerticalTextAlignment(editor);
	}

	public static void MapKeyboard(EditorHandler2 handler, IEditor editor)
	{
		if (TryUpdateTextInputText(handler, editor))
			handler.PlatformView.UpdateKeyboard(editor);
	}

	public static void MapCursorPosition(EditorHandler2 handler, ITextInput editor)
	{
		handler.PlatformView?.UpdateCursorPosition(editor);
	}

	public static void MapSelectionLength(EditorHandler2 handler, ITextInput editor)
	{
		handler.PlatformView?.UpdateSelectionLength(editor);
	}

	static void MapFocus(EditorHandler2 handler, IEditor editor, object? args)
	{
		if (args is FocusRequest request)
		{
			handler.PlatformView.Focus(request);
		}
	}

	void OnTextChanged(object? sender, TextChangedEventArgs e)
	{
		if (((IElementHandler)this).VirtualView is IEditor editor)
			UpdateTextInputFromPlatform(editor, e);
	}

	void OnFocusChange(object? sender, FocusChangeEventArgs e)
	{
		IElementHandler handler = this;
		if (sender is not MauiMaterialEditText editText || handler.VirtualView is not IEditor editor ||
			!ReferenceEquals(PlatformViewWithoutUpdateBarrier, editText) ||
			(e.HasFocus && (!ReferenceEquals(handler.PlatformView, editText) || !ReferenceEquals(handler.VirtualView, editor))))
			return;

		// Synced before Completed, as handlers and listeners expect
		editor.IsFocused = e.HasFocus;

		if (!ReferenceEquals(handler.VirtualView, editor) || !ReferenceEquals(PlatformViewWithoutUpdateBarrier, editText))
			return;

		if (!e.HasFocus)
			editor.Completed();
		else if (ReferenceEquals(handler.PlatformView, editText) && ReferenceEquals(handler.VirtualView, editor))
			editText.HideSoftInputIfReadOnly(editor, true);
	}

	void OnSelectionChanged(object? sender, EventArgs e)
	{
		IElementHandler handler = this;
		if (sender is not MauiMaterialEditText platformView || handler.VirtualView is not IEditor editor)
			return;

		FlushPendingPropertyUpdatesBeforePlatformViewAccess();
		if (!ReferenceEquals(handler.VirtualView, editor))
			return;

		var cursorPosition = platformView.GetCursorPosition();
		var selectedTextLength = platformView.GetSelectedTextLength();

		if (editor.CursorPosition != cursorPosition && !HasPendingPropertyUpdateDuringMapping(nameof(IEditor.CursorPosition)))
		{
			editor.CursorPosition = cursorPosition;
		}

		if (editor.SelectionLength != selectedTextLength && !HasPendingPropertyUpdateDuringMapping(nameof(IEditor.SelectionLength)))
		{
			editor.SelectionLength = selectedTextLength;
		}
	}

	public override void PlatformArrange(Rect frame)
	{
		this.PrepareForTextViewArrange(frame);
		base.PlatformArrange(frame);
	}
}
