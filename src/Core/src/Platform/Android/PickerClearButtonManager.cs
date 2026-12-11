using System;
using Android.Content;
using Android.Graphics.Drawables;
using Android.Views;
using AndroidX.AppCompat.Widget;
using AndroidX.Core.Content;
using AndroidX.Core.View;
using AndroidX.Core.View.Accessibility;
using AView = Android.Views.View;
using AppCompatAlertDialog = AndroidX.AppCompat.App.AlertDialog;

namespace Microsoft.Maui.Platform
{
	internal sealed class PickerClearButtonManager : IDisposable
	{
		readonly AppCompatEditText _view;
		readonly IElementHandler _handler;
		PickerClearButtonClickListener? _clickListener;
		PickerClearAccessibilityCommand? _accessibilityCommand;
		int _accessibilityActionId = AView.NoId;
		Drawable? _drawable;
		Drawable? _originalEndDrawable;
		int _drawableSize;
		IPicker? _picker;
		int _selectedIndex;
		Graphics.Color? _textColor;
		AppCompatAlertDialog? _dialog;
		bool _visible;
		bool _trackingTouch;
		float _touchDownX;
		float _touchDownY;
		readonly int _touchSlop;

		internal PickerClearButtonManager(AppCompatEditText view, IElementHandler handler)
		{
			_view = view;
			_handler = handler;
			var context = view.Context ?? throw new InvalidOperationException("The picker clear-button manager requires a platform context.");
			_touchSlop = Math.Max(1, ViewConfiguration.Get(context)?.ScaledTouchSlop ?? 0);
		}

		internal void Update(IPicker picker)
		{
			var selectedIndex = picker.SelectedIndex;
			var samePicker = ReferenceEquals(_picker, picker);
			var selectionChanged = samePicker && selectedIndex != _selectedIndex;
			_picker = picker;
			_selectedIndex = selectedIndex;
			var clearButtonEnabled = picker is IPickerClearButton { IsClearButtonVisible: true };
			var visible = clearButtonEnabled && selectedIndex >= 0;

			if (visible)
			{
				_drawable ??= ContextCompat.GetDrawable(_view.Context, Resource.Drawable.abc_ic_clear_material)?.Mutate();
				if (_drawable is null)
					throw new InvalidOperationException("The picker clear-button drawable could not be loaded.");

				var density = _view.Resources?.DisplayMetrics?.Density ?? 1;
				// Keep the icon within the text line so toggling it cannot increase the field height.
				var size = Math.Max(1, (int)Math.Min(20 * density, _view.LineHeight));
				if (!_visible || size != _drawableSize)
				{
					var drawables = _view.GetCompoundDrawablesRelative();
					if (!_visible)
						_originalEndDrawable = drawables[2];

					if (!_visible || ReferenceEquals(drawables[2], _drawable))
					{
						_drawableSize = size;
						_drawable.SetBounds(0, 0, size, size);
						_view.SetCompoundDrawablesRelative(drawables[0], drawables[1], _drawable, drawables[3]);
					}
				}

				var textColor = picker.TextColor;
				// A selection-only change need not resolve the same tint again.
				if (!_visible || !selectionChanged || !Equals(_textColor, textColor))
					_view.UpdateClearButtonColor(textColor, _drawable);
				_textColor = textColor;
			}
			else if (_visible)
			{
				RestoreEndDrawable();
			}

			_visible = visible;
			UpdateAccessibilityAction(visible && picker.IsEnabled && _view.Enabled);
			if (!samePicker || !visible || !picker.IsEnabled)
				_trackingTouch = false;

			if (_dialog?.GetButton((int)DialogButtonType.Neutral) is { } button)
			{
				// Replace AlertDialog's default listener so clearing does not dismiss the dialog.
				if (visible && _clickListener is null)
					button.SetOnClickListener(_clickListener = new PickerClearButtonClickListener(this));
				button.Visibility = visible ? ViewStates.Visible : ViewStates.Gone;
				button.Enabled = picker.IsEnabled;
			}

			if (clearButtonEnabled &&
				_dialog?.ListView is { } list && list.CheckedItemPosition != selectedIndex)
			{
				list.ClearChoices();
				if (selectedIndex >= 0)
					list.SetItemChecked(selectedIndex, true);
				list.InvalidateViews();
			}
		}

		void RestoreEndDrawable()
		{
			var drawables = _view.GetCompoundDrawablesRelative();
			if (ReferenceEquals(drawables[2], _drawable))
				_view.SetCompoundDrawablesRelative(drawables[0], drawables[1], _originalEndDrawable, drawables[3]);
			_originalEndDrawable = null;
		}

		internal static void ConnectDialog(PickerClearButtonManager? manager, AppCompatAlertDialog dialog)
		{
			if (manager is not null)
				manager.SetDialog(dialog);
			else if (dialog.GetButton((int)DialogButtonType.Neutral) is { } button)
				button.Visibility = ViewStates.Gone;
		}

		internal void SetDialog(AppCompatAlertDialog? dialog)
		{
			if (ReferenceEquals(_dialog, dialog))
				return;

			if (_dialog?.GetButton((int)DialogButtonType.Neutral) is { } previousButton)
				previousButton.SetOnClickListener(null);

			_dialog = dialog;
			if (_clickListener is not null)
				_dialog?.GetButton((int)DialogButtonType.Neutral)?.SetOnClickListener(_clickListener);
		}

		internal void ClearSelection() => TryClearSelection(_picker);

		bool TryClearSelection(IPicker? picker) =>
			picker is not null && ReferenceEquals(_handler.VirtualView, picker) && picker.ClearSelection();

		bool TryClearFromAccessibility() => _visible && _view.Enabled && TryClearSelection(_picker);

		void UpdateAccessibilityAction(bool available)
		{
			if (available == (_accessibilityActionId != AView.NoId))
				return;

			if (available)
			{
				var context = _view.Context ?? throw new InvalidOperationException("The picker clear-button manager requires a platform context.");
				using var label = new Java.Lang.String(context.GetString(Resource.String.maui_picker_clear_selection));
				_accessibilityActionId = ViewCompat.AddAccessibilityAction(
					_view,
					label,
					_accessibilityCommand ??= new PickerClearAccessibilityCommand(this));
			}
			else
			{
				ViewCompat.RemoveAccessibilityAction(_view, _accessibilityActionId);
				_accessibilityActionId = AView.NoId;
			}
		}

		bool TryConsumeClearTouch(MotionEvent? motion)
		{
			if (!_visible || _picker is not { IsEnabled: true } || !_view.Enabled || motion is null)
			{
				_trackingTouch = false;
				return false;
			}

			switch (motion.ActionMasked)
			{
				case MotionEventActions.Down:
					_trackingTouch = IsInClearTarget(motion);
					if (_trackingTouch)
					{
						_touchDownX = motion.GetX();
						_touchDownY = motion.GetY();
					}
					break;
				case MotionEventActions.Move:
					if (_trackingTouch && HasExceededTouchSlop(motion))
						_trackingTouch = false;
					break;
				case MotionEventActions.Up:
					if (_trackingTouch)
					{
						_trackingTouch = false;
						return !HasExceededTouchSlop(motion) && IsInClearTarget(motion) &&
							ReferenceEquals(_view.GetCompoundDrawablesRelative()[2], _drawable);
					}
					break;
				case MotionEventActions.Cancel:
				case MotionEventActions.PointerDown:
					_trackingTouch = false;
					break;
			}
			return false;
		}

		internal bool DispatchClearTouch(MotionEvent? motion)
		{
			var picker = _picker;
			if (!TryConsumeClearTouch(motion))
				return false;

			// Let existing touch listeners and the native view reset their DOWN state,
			// but never give them the UP that could also open the picker.
			using var cancel = MotionEvent.Obtain(motion!);
			if (cancel is not null)
			{
				cancel.Action = MotionEventActions.Cancel;
				_view.DispatchTouchEvent(cancel);
			}

			// A touch listener can rebind the native field during the synthetic Cancel.
			if (ReferenceEquals(_picker, picker))
				TryClearSelection(picker);
			return true;
		}

		bool HasExceededTouchSlop(MotionEvent motion) =>
			Math.Max(Math.Abs(motion.GetX() - _touchDownX), Math.Abs(motion.GetY() - _touchDownY)) >= _touchSlop;

		bool IsInClearTarget(MotionEvent motion)
		{
			var x = motion.GetX();
			var y = motion.GetY();
			if (x < 0 || x > _view.Width || y < 0 || y > _view.Height)
				return false;

			var targetWidth = Math.Max(_drawable?.IntrinsicWidth ?? 0,
				48 * (_view.Resources?.DisplayMetrics?.Density ?? 1));
			return _view.LayoutDirection == LayoutDirection.Rtl
				? x <= _view.PaddingLeft + targetWidth
				: x >= _view.Width - _view.PaddingRight - targetWidth;
		}

		public void Dispose()
		{
			if (_dialog?.GetButton((int)DialogButtonType.Neutral) is { } button)
			{
				button.SetOnClickListener(null);
			}
			_dialog = null;
			UpdateAccessibilityAction(false);
			if (_visible)
				RestoreEndDrawable();
			_picker = null;
			_drawable?.Dispose();
			_drawable = null;
			_clickListener?.Dispose();
			_accessibilityCommand?.Dispose();
			_accessibilityCommand = null;
		}

		sealed class PickerClearAccessibilityCommand(PickerClearButtonManager manager) : Java.Lang.Object, IAccessibilityViewCommand
		{
			readonly WeakReference<PickerClearButtonManager> _manager = new(manager);

			public bool Perform(AView? view, AccessibilityViewCommandCommandArguments? arguments) =>
				_manager.TryGetTarget(out var manager) && manager.TryClearFromAccessibility();
		}
	}

	internal sealed class PickerClearButtonClickListener : Java.Lang.Object, AView.IOnClickListener
	{
		readonly WeakReference<PickerClearButtonManager> _manager;

		public PickerClearButtonClickListener(PickerClearButtonManager manager)
		{
			_manager = new WeakReference<PickerClearButtonManager>(manager);
		}

		public void OnClick(AView? view)
		{
			if (_manager.TryGetTarget(out var manager))
				manager.ClearSelection();
		}
	}
}
