using System;
using Android.Content.Res;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using Google.Android.Material.TextField;
using static Android.Views.View;
using static Android.Widget.TextView;

namespace Microsoft.Maui.Handlers;

public class EntryHandler2 : ViewHandler<IEntry, MauiMaterialTextInputLayout>
{
	ClearButtonClickListener? _clearButtonClickListener;
	ColorStateList? _defaultHintTextColors;

	public static PropertyMapper<IEntry, EntryHandler2> Mapper =
	  new PropertyMapper<IEntry, EntryHandler2>(ViewMapper)
	  {
		  [nameof(IEntry.Background)] = MapBackground,
		  [nameof(IEntry.Text)] = MapText,
		  [nameof(IEntry.TextColor)] = MapTextColor,
		  [nameof(IEntry.IsPassword)] = MapIsPassword,
		  [nameof(IEntry.HorizontalTextAlignment)] = MapHorizontalTextAlignment,
		  [nameof(IEntry.VerticalTextAlignment)] = MapVerticalTextAlignment,
		  [nameof(IEntry.IsTextPredictionEnabled)] = MapIsTextPredictionEnabled,
		  [nameof(IEntry.IsSpellCheckEnabled)] = MapIsSpellCheckEnabled,
		  [nameof(IEntry.MaxLength)] = MapMaxLength,
		  [nameof(IEntry.Placeholder)] = MapPlaceholder,
		  [nameof(IEntry.PlaceholderColor)] = MapPlaceholderColor,
		  [nameof(IEntry.Font)] = MapFont,
		  [nameof(IEntry.IsReadOnly)] = MapIsReadOnly,
		  [nameof(IEntry.Keyboard)] = MapKeyboard,
		  [nameof(IEntry.ReturnType)] = MapReturnType,
		  [nameof(IEntry.CharacterSpacing)] = MapCharacterSpacing,
		  [nameof(IEntry.CursorPosition)] = MapCursorPosition,
		  [nameof(IEntry.SelectionLength)] = MapSelectionLength,
		  [nameof(IEntry.ClearButtonVisibility)] = MapClearButtonVisibility,
		  [nameof(IView.FlowDirection)] = MapFlowDirection,
	  }.WithFrameworkMappingsSealed();

	public static CommandMapper<IEntry, EntryHandler2> CommandMapper =
	  new CommandMapper<IEntry, EntryHandler2>(ViewCommandMapper)
	  {
		  [nameof(IEntry.Focus)] = MapFocus
	  }.WithFrameworkMappingsSealed();

	public EntryHandler2() : base(Mapper, CommandMapper)
	{
	}

	protected override MauiMaterialTextInputLayout CreatePlatformView()
	{
		var layout = new MauiMaterialTextInputLayout(Context);
		layout.BoxBackgroundMode = TextInputLayout.BoxBackgroundOutline;
		layout.AddView(new MauiMaterialEditText(layout.Context!));

		// Store the original default hint colors before any customization
		_defaultHintTextColors = layout.DefaultHintTextColor;

		return layout;
	}

	public override void SetVirtualView(IView view)
	{
		base.SetVirtualView(view);

		if (PlatformView.EditText is MauiMaterialEditText _editText)
		{
			_editText.SelectionChanged -= OnSelectionChanged;
			_editText.SelectionChanged += OnSelectionChanged;
		}
	}

	protected override void ConnectHandler(MauiMaterialTextInputLayout platformView)
	{
		platformView.ViewAttachedToWindow += OnViewAttachedToWindow;
		platformView.EditText?.TextChanged += OnTextChanged;
		platformView.EditText?.FocusChange += OnFocusedChange;

		_clearButtonClickListener ??= new ClearButtonClickListener(this);
		platformView.SetEndIconOnClickListener(_clearButtonClickListener);

		platformView.EditText?.EditorAction += OnEditorAction;
	}

	protected override void DisconnectHandler(MauiMaterialTextInputLayout platformView)
	{
		platformView.ViewAttachedToWindow -= OnViewAttachedToWindow;

		if (platformView.EditText is MauiMaterialEditText _editText)
		{
			_editText.SelectionChanged -= OnSelectionChanged;
		}

		platformView.EditText?.EditorAction -= OnEditorAction;
		platformView.EditText?.TextChanged -= OnTextChanged;
		platformView.EditText?.FocusChange -= OnFocusedChange;
		platformView.SetEndIconOnClickListener(null);

		_clearButtonClickListener?.Dispose();
		_clearButtonClickListener = null;

		_defaultHintTextColors = null;
	}

	void OnViewAttachedToWindow(object? sender, ViewAttachedToWindowEventArgs e)
	{
		if (PlatformView is null || VirtualView is null)
		{
			return;
		}

		PlatformView.EditText?.UpdateReturnType(VirtualView);
	}

	public static void MapBackground(EntryHandler2 handler, IEntry entry) =>
		handler.PlatformView?.UpdateBackground(entry);

	public static void MapText(EntryHandler2 handler, IEntry entry)
	{
		if (TryApplyPendingTextInputMaxLength(handler, entry))
			handler.PlatformView.EditText?.UpdateText(entry);
	}

	public static void MapTextColor(EntryHandler2 handler, IEntry entry) =>
		handler.PlatformView.EditText?.UpdateTextColor(entry);

	public static void MapIsPassword(EntryHandler2 handler, IEntry entry)
	{
		if (!TryUpdateTextInputText(handler, entry))
			return;

		handler.PlatformView.EditText?.UpdateIsPassword(entry);

		// Password toggle takes precedence over clear button
		if (entry.IsPassword)
		{
			handler.PlatformView.EndIconMode = TextInputLayout.EndIconPasswordToggle;
		}
		else
		{
			// Save cursor position before EndIconMode change, which resets it
			var cursorPosition = handler.PlatformView.EditText?.SelectionStart ?? 0;

			// Re-evaluate clear button visibility
			MapClearButtonVisibility(handler, entry);

			// Material's EndIconPasswordToggle overrides the EditText's TransformationMethod.
			// When IsPassword is turned off, explicitly reset it so text becomes visible.
			if (handler.PlatformView.EditText is { } editText)
			{
				editText.TransformationMethod = null;
				editText.SetSelection(Math.Min(cursorPosition, editText.Length()));
			}
		}
	}

	public static void MapHorizontalTextAlignment(EntryHandler2 handler, IEntry entry) =>
		handler.PlatformView.EditText?.UpdateHorizontalTextAlignment(entry);

	public static void MapVerticalTextAlignment(EntryHandler2 handler, IEntry entry) =>
		handler?.PlatformView.EditText?.UpdateVerticalTextAlignment(entry);

	public static void MapIsTextPredictionEnabled(EntryHandler2 handler, IEntry entry) =>
		handler.PlatformView.EditText?.UpdateIsTextPredictionEnabled(entry);

	public static void MapIsSpellCheckEnabled(EntryHandler2 handler, IEntry entry) =>
		handler.PlatformView.EditText?.UpdateIsSpellCheckEnabled(entry);

	public static void MapMaxLength(EntryHandler2 handler, IEntry entry) =>
		UpdateTextInputMaxLength(handler, handler.PlatformView.EditText, entry);

	public static void MapPlaceholder(EntryHandler2 handler, IEntry entry)
	{
		handler.PlatformView.Hint = entry.Placeholder;
	}

	public static void MapPlaceholderColor(EntryHandler2 handler, IEntry entry)
	{
		if (entry.PlaceholderColor is not null)
		{
			// Set both to ensure color applies in both focused (floating) and unfocused (inline) states
			handler.PlatformView.DefaultHintTextColor = ColorStateList.ValueOf(entry.PlaceholderColor.ToPlatform());
		}
		else
		{
			// Reset to the original default Material Design hint colors stored during creation
			handler.PlatformView.DefaultHintTextColor = handler._defaultHintTextColors;
		}
	}

	public static void MapFont(EntryHandler2 handler, IEntry entry)
	{
		var fontManager = handler.GetRequiredService<IFontManager>();
		handler.PlatformView.EditText?.UpdateFont(entry, fontManager);

		// TextInputLayout has its own Typeface for the hint/placeholder text,
		// separate from the EditText's Typeface which only affects input text.
		handler.PlatformView.Typeface = fontManager.GetTypeface(entry.Font);
	}

	public static void MapIsReadOnly(EntryHandler2 handler, IEntry entry)
	{
		if (TryUpdateTextInputText(handler, entry))
		{
			handler.PlatformView.EditText?.UpdateIsReadOnly(entry);
			handler.UpdateValue(nameof(IEntry.ClearButtonVisibility));
		}
	}

	public static void MapKeyboard(EntryHandler2 handler, IEntry entry)
	{
		if (TryUpdateTextInputText(handler, entry))
			handler.PlatformView.EditText?.UpdateKeyboard(entry);
	}

	public static void MapReturnType(EntryHandler2 handler, IEntry entry) =>
		handler.PlatformView.EditText?.UpdateReturnType(entry);

	public static void MapCharacterSpacing(EntryHandler2 handler, IEntry entry) =>
		handler.PlatformView.EditText?.UpdateCharacterSpacing(entry);

	public static void MapFlowDirection(EntryHandler2 handler, IEntry entry)
	{
		handler.PlatformView.UpdateFlowDirection(entry);
		handler.PlatformView.EditText?.UpdateFlowDirection(entry);
	}

	public static void MapCursorPosition(EntryHandler2 handler, IEntry entry) =>
		handler.PlatformView.EditText?.UpdateCursorPosition(entry);

	public static void MapSelectionLength(EntryHandler2 handler, IEntry entry) =>
		handler.PlatformView.EditText?.UpdateSelectionLength(entry);

	public static void MapClearButtonVisibility(EntryHandler2 handler, IEntry entry)
	{
		// Password toggle takes precedence
		if (entry.IsPassword)
		{
			return;
		}

		bool shouldShowClearButton = entry.ClearButtonVisibility == ClearButtonVisibility.WhileEditing &&
			!entry.IsReadOnly &&
			!string.IsNullOrEmpty(entry.Text) &&
			handler.PlatformView.HasFocus;

		var targetMode = shouldShowClearButton
			? TextInputLayout.EndIconClearText
			: TextInputLayout.EndIconNone;

		// Only update if mode actually changed to avoid unnecessary native updates
		if (handler.PlatformView.EndIconMode != targetMode)
		{
			handler.PlatformView.EndIconMode = targetMode;
			if (targetMode == TextInputLayout.EndIconClearText)
				handler.PlatformView.SetEndIconOnClickListener(handler._clearButtonClickListener);
		}
	}

	static void MapFocus(EntryHandler2 handler, IEntry entry, object? args)
	{
		if (args is FocusRequest request)
		{
			// Focus the EditText directly, not the TextInputLayout container
			handler.PlatformView.EditText?.Focus(request);
		}
	}

	void OnTextChanged(object? sender, TextChangedEventArgs e)
	{
		IElementHandler handler = this;
		if (handler.VirtualView is not IEntry view)
		{
			return;
		}

		if (UpdateTextInputFromPlatform(view, e) && ReferenceEquals(handler.VirtualView, view))
			MapClearButtonVisibility(this, view);
	}

	void OnFocusedChange(object? sender, FocusChangeEventArgs e)
	{
		IElementHandler handler = this;
		if (PlatformViewWithoutUpdateBarrier is not MauiMaterialTextInputLayout layout ||
			layout.EditText is not { } editText || !ReferenceEquals(editText, sender) ||
			handler.VirtualView is not IEntry entry ||
			!ReferenceEquals(handler.PlatformView, layout) ||
			!ReferenceEquals(layout.EditText, editText) ||
			!ReferenceEquals(handler.VirtualView, entry))
			return;

		entry.IsFocused = e.HasFocus;
		if (!ReferenceEquals(handler.PlatformView, layout) || !ReferenceEquals(layout.EditText, editText) ||
			!ReferenceEquals(handler.VirtualView, entry))
			return;

		MapClearButtonVisibility(this, entry);
		if (ReferenceEquals(PlatformViewWithoutUpdateBarrier, layout) && ReferenceEquals(layout.EditText, editText) &&
			ReferenceEquals(handler.VirtualView, entry))
			layout.HideSoftInputIfReadOnly(entry, e.HasFocus);
	}

	void OnEditorAction(object? sender, EditorActionEventArgs e)
	{
		IElementHandler handler = this;

		// Inside of the android implementations that map events to listeners, the default return value for "Handled" is always true
		// This means, just by subscribing to EditorAction/KeyPressed/etc.. you change the behavior of the control
		// So, we are setting handled to false here in order to maintain default behavior
		bool handled = false;
		if (sender is EditText editText && handler.VirtualView is IEntry entry &&
			PlatformViewWithoutUpdateBarrier is MauiMaterialTextInputLayout layout &&
			ReferenceEquals(layout.EditText, editText) && ReferenceEquals(handler.PlatformView, layout) &&
			ReferenceEquals(layout.EditText, editText) && ReferenceEquals(handler.VirtualView, entry))
		{
			var actionId = e.ActionId;
			var evt = e.Event;
			ImeAction currentInputImeFlag = editText.ImeOptions;

			// On API 34 it looks like they fixed the issue where the actionId is ImeAction.ImeNull when using a keyboard
			// so I'm just setting the actionId here to the current ImeOptions so the logic can all be simplified
			if (actionId == ImeAction.ImeNull && evt?.KeyCode == Keycode.Enter)
			{
				actionId = currentInputImeFlag;
			}

			// keyboard path
			if (evt?.KeyCode == Keycode.Enter && evt?.Action == KeyEventActions.Down)
			{
				handled = true;
			}
			else if (evt?.KeyCode == Keycode.Enter && evt?.Action == KeyEventActions.Up)
			{
				entry.Completed();
			}
			// InputPaneView Path
			else if (evt?.KeyCode is null && (actionId == ImeAction.Done || actionId == currentInputImeFlag))
			{
				entry.Completed();
				// In case of Search, Go, Send the EditorAction will be invoked for KeyEventActions which will cause Completed to invoke twice
				//So for these setting handled to true
				if (actionId == ImeAction.Search ||
				 actionId == ImeAction.Go ||
				  actionId == ImeAction.Send)
				{
					handled = true;
				}
			}
		}

		e.Handled = handled;
	}

	void OnSelectionChanged(object? sender, EventArgs e)
	{
		IElementHandler handler = this;
		if (sender is not MauiMaterialEditText editText || handler.VirtualView is not IEntry entry)
			return;

		// The untyped getter flushes pending mappings, which may detach this input.
		if (handler.PlatformView is not MauiMaterialTextInputLayout layout ||
			!ReferenceEquals(layout.EditText, editText) || !ReferenceEquals(handler.VirtualView, entry))
			return;

		var cursorPosition = editText.GetCursorPosition();
		var selectedTextLength = editText.GetSelectedTextLength();

		if (entry.CursorPosition != cursorPosition && !HasPendingPropertyUpdateDuringMapping(nameof(IEntry.CursorPosition)))
			entry.CursorPosition = cursorPosition;

		if (ReferenceEquals(handler.VirtualView, entry) &&
			entry.SelectionLength != selectedTextLength && !HasPendingPropertyUpdateDuringMapping(nameof(IEntry.SelectionLength)))
			entry.SelectionLength = selectedTextLength;
	}

	class ClearButtonClickListener : Java.Lang.Object, IOnClickListener
	{
		readonly WeakReference<EntryHandler2> _handlerRef;

		public ClearButtonClickListener(EntryHandler2 handler)
		{
			_handlerRef = new WeakReference<EntryHandler2>(handler);
		}

		public void OnClick(global::Android.Views.View? v)
		{
			if (!_handlerRef.TryGetTarget(out var handler) || !ReferenceEquals(handler._clearButtonClickListener, this))
				return;

			IElementHandler elementHandler = handler;
			if (handler.PlatformViewWithoutUpdateBarrier is MauiMaterialTextInputLayout layout &&
				elementHandler.VirtualView is IEntry entry && layout.EditText is { } editText &&
				ReferenceEquals(elementHandler.PlatformView, layout) &&
				ReferenceEquals(elementHandler.VirtualView, entry) &&
				ReferenceEquals(layout.EditText, editText) && layout.EndIconMode == TextInputLayout.EndIconClearText)
			{
				// Clear the text — setting EditText.Text fires OnTextChanged,
				// which propagates the value to VirtualView via UpdateText.
				editText.Text = string.Empty;
			}
		}
	}
}
