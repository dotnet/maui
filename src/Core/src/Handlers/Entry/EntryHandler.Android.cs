using System;
using Android.Graphics.Drawables;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using AndroidX.Core.Content;
using static Android.Views.View;
using static Android.Widget.TextView;

namespace Microsoft.Maui.Handlers
{
	public partial class EntryHandler : ViewHandler<IEntry, MauiAppCompatEditText>
	{
		Drawable? _clearButtonDrawable;
		bool _clearButtonVisible;
		bool _set;

		protected override MauiAppCompatEditText CreatePlatformView()
		{
			var nativeEntry = new MauiAppCompatEditText(Context);
			return nativeEntry;
		}

		// Returns the default 'X' char drawable in the AppCompatEditText.
		protected virtual Drawable? GetClearButtonDrawable() =>
			_clearButtonDrawable ??= ContextCompat.GetDrawable(Context, Resource.Drawable.abc_ic_clear_material);

		public override void SetVirtualView(IView view)
		{
			base.SetVirtualView(view);

			if (!_set)
				PlatformView.SelectionChanged += OnSelectionChanged;

			_set = true;
		}

		protected override void ConnectHandler(MauiAppCompatEditText platformView)
		{
			platformView.ViewAttachedToWindow += OnViewAttachedToWindow;
			platformView.TextChanged += OnTextChanged;
			platformView.FocusChange += OnFocusedChange;
			platformView.Touch += OnTouch;
			platformView.EditorAction += OnEditorAction;
		}

		protected override void DisconnectHandler(MauiAppCompatEditText platformView)
		{
			_clearButtonDrawable = null;
			platformView.ViewAttachedToWindow -= OnViewAttachedToWindow;
			platformView.TextChanged -= OnTextChanged;
			platformView.FocusChange -= OnFocusedChange;
			platformView.Touch -= OnTouch;
			platformView.EditorAction -= OnEditorAction;

			if (_set)
				platformView.SelectionChanged -= OnSelectionChanged;

			_set = false;
		}

		void OnViewAttachedToWindow(object? sender, ViewAttachedToWindowEventArgs e)
		{
			if (PlatformView is null || VirtualView is null)
				return;

			PlatformView.UpdateReturnType(VirtualView);
		}

		public static void MapBackground(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateBackground(entry);

		public static void MapText(IEntryHandler handler, IEntry entry)
		{
			if (TryApplyPendingTextInputMaxLength(handler, entry))
				handler.PlatformView?.UpdateText(entry);
		}

		public static void MapTextColor(IEntryHandler handler, IEntry entry)
		{
			handler.PlatformView?.UpdateTextColor(entry);
			if (handler is EntryHandler platformHandler && platformHandler._clearButtonVisible)
			{
				// Update the clear button color to match the text color
				handler.PlatformView?.UpdateClearButtonColor(entry.TextColor, platformHandler.GetClearButtonDrawable());
			}
		}

		public static void MapIsPassword(IEntryHandler handler, IEntry entry)
		{
			if (TryUpdateTextInputText(handler, entry))
				handler.PlatformView?.UpdateIsPassword(entry);
		}

		public static void MapHorizontalTextAlignment(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateHorizontalTextAlignment(entry);

		public static void MapVerticalTextAlignment(IEntryHandler handler, IEntry entry) =>
			handler?.PlatformView?.UpdateVerticalTextAlignment(entry);

		public static void MapIsTextPredictionEnabled(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateIsTextPredictionEnabled(entry);

		public static void MapIsSpellCheckEnabled(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateIsSpellCheckEnabled(entry);

		public static void MapMaxLength(IEntryHandler handler, IEntry entry) =>
			UpdateTextInputMaxLength(handler, handler.PlatformView, entry);

		public static void MapPlaceholder(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdatePlaceholder(entry);

		public static void MapPlaceholderColor(IEntryHandler handler, IEntry entry)
		{
			if (handler is EntryHandler platformHandler)
				handler.PlatformView?.UpdatePlaceholderColor(entry);
		}

		public static void MapFont(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateFont(entry, handler.GetRequiredService<IFontManager>());

		public static void MapIsReadOnly(IEntryHandler handler, IEntry entry)
		{
			if (TryUpdateTextInputText(handler, entry))
			{
				handler.PlatformView?.UpdateIsReadOnly(entry);
				handler.UpdateValue(nameof(IEntry.ClearButtonVisibility));
			}
		}

		public static void MapKeyboard(IEntryHandler handler, IEntry entry)
		{
			if (TryUpdateTextInputText(handler, entry))
				handler.PlatformView?.UpdateKeyboard(entry);
		}

		public static void MapReturnType(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateReturnType(entry);

		public static void MapCharacterSpacing(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateCharacterSpacing(entry);

		public static void MapCursorPosition(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateCursorPosition(entry);

		public static void MapSelectionLength(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateSelectionLength(entry);

		public static void MapClearButtonVisibility(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateClearButtonVisibility(entry);

		static void MapFocus(IEntryHandler handler, IEntry entry, object? args)
		{
			if (args is FocusRequest request)
				handler.PlatformView.Focus(request);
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
			if (sender is not MauiAppCompatEditText editText ||
				!ReferenceEquals(PlatformViewWithoutUpdateBarrier, editText) ||
				handler.VirtualView is not IEntry entry ||
				!ReferenceEquals(handler.PlatformView, editText) ||
				!ReferenceEquals(handler.VirtualView, entry))
				return;

			// Synced before the rest of the focus handling, as handlers and listeners expect
			entry.IsFocused = e.HasFocus;
			if (!ReferenceEquals(handler.PlatformView, editText) || !ReferenceEquals(handler.VirtualView, entry))
				return;

			MapClearButtonVisibility(this, entry);
			if (ReferenceEquals(PlatformViewWithoutUpdateBarrier, editText) && ReferenceEquals(handler.VirtualView, entry))
				editText.HideSoftInputIfReadOnly(entry, e.HasFocus);
		}

		// Check whether the touched position inbounds with clear button.
		void OnTouch(object? sender, TouchEventArgs e)
		{
			IElementHandler handler = this;
			e.Handled = _clearButtonVisible && sender is MauiAppCompatEditText editText &&
				ReferenceEquals(PlatformViewWithoutUpdateBarrier, editText) &&
				handler.VirtualView is IEntry entry && ReferenceEquals(handler.PlatformView, editText) &&
				ReferenceEquals(handler.VirtualView, entry) && _clearButtonVisible &&
				editText.HandleClearButtonTouched(e, GetClearButtonDrawable);
		}

		void OnEditorAction(object? sender, EditorActionEventArgs e)
		{
			IElementHandler handler = this;

			// Inside of the android implementations that map events to listeners, the default return value for "Handled" is always true
			// This means, just by subscribing to EditorAction/KeyPressed/etc.. you change the behavior of the control
			// So, we are setting handled to false here in order to maintain default behavior
			bool handled = false;
			if (sender is MauiAppCompatEditText editText && handler.VirtualView is IEntry entry &&
				ReferenceEquals(PlatformViewWithoutUpdateBarrier, editText) &&
				ReferenceEquals(handler.PlatformView, editText) && ReferenceEquals(handler.VirtualView, entry))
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
					// In case of Search, Go, Send the EditorAction will be invoked for KeyEventActions which will cause Completed to inovke twice
					//So for these setting handled to true
					if (actionId == ImeAction.Search ||
					 actionId == ImeAction.Go ||
					  actionId == ImeAction.Send)
						handled = true;
				}
			}

			e.Handled = handled;
		}

		private void OnSelectionChanged(object? sender, EventArgs e)
		{
			IElementHandler handler = this;
			if (sender is not MauiAppCompatEditText editText || handler.VirtualView is not IEntry entry)
				return;

			// The untyped getter flushes pending mappings, which may detach this input.
			var attachedView = handler.PlatformView;
			if (!ReferenceEquals(attachedView, editText) || !ReferenceEquals(handler.VirtualView, entry))
				return;

			var cursorPosition = editText.GetCursorPosition();
			var selectedTextLength = editText.GetSelectedTextLength();

			if (entry.CursorPosition != cursorPosition && !HasPendingPropertyUpdateDuringMapping(nameof(IEntry.CursorPosition)))
				entry.CursorPosition = cursorPosition;

			if (ReferenceEquals(handler.VirtualView, entry) &&
				entry.SelectionLength != selectedTextLength && !HasPendingPropertyUpdateDuringMapping(nameof(IEntry.SelectionLength)))
				entry.SelectionLength = selectedTextLength;
		}

		internal void ShowClearButton()
		{
			if (_clearButtonVisible)
			{
				return;
			}

			var drawable = GetClearButtonDrawable();

			PlatformView.UpdateClearButtonColor(VirtualView.TextColor, drawable);

			if (PlatformView.LayoutDirection == LayoutDirection.Rtl)
				PlatformView.SetCompoundDrawablesWithIntrinsicBounds(drawable, null, null, null);
			else
				PlatformView.SetCompoundDrawablesWithIntrinsicBounds(null, null, drawable, null);

			_clearButtonVisible = true;
		}

		internal void HideClearButton()
		{
			if (!_clearButtonVisible)
			{
				return;
			}

			PlatformView.SetCompoundDrawablesWithIntrinsicBounds(null, null, null, null);
			_clearButtonVisible = false;
		}
	}
}
