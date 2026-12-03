using Android.Content;
using Android.Widget;
using AView = Android.Views.View;
using ListPopupWindow = AndroidX.AppCompat.Widget.ListPopupWindow;

namespace Microsoft.Maui.Platform;

internal sealed class PickerMenuPopup : Java.Lang.Object, AdapterView.IOnItemClickListener, PopupWindow.IOnDismissListener
{
	readonly ListPopupWindow _popup;
	ArrayAdapter<string>? _adapter;
	IPicker? _picker;
	AView? _pendingAnchor;
	IPicker? _pendingPicker;
	int _presentation;
	bool _publishingOpen;
	bool _disposed;

	internal PickerMenuPopup(Context context)
	{
		_popup = new ListPopupWindow(context) { Modal = true };
		_popup.SetOnItemClickListener(this);
		_popup.SetOnDismissListener(this);
	}

	internal void Show(IPicker picker, AView anchor)
	{
		if (_disposed || _popup.IsShowing)
			return;

		if (!picker.IsEnabled || picker.GetCount() == 0)
		{
			ClearPending();
			picker.IsOpen = false;
			return;
		}

		if (!anchor.IsAttachedToWindow || anchor.WindowToken is null || !anchor.IsLaidOut || anchor.Width <= 0)
		{
			if (_pendingAnchor != anchor)
			{
				ClearPending();
				_pendingAnchor = anchor;
				anchor.ViewAttachedToWindow += OnAnchorAttached;
				anchor.LayoutChange += OnAnchorLayout;
			}
			_pendingPicker = picker;

			// A child laid out before its parent was attached is not laid out again
			// unless something requests it, so IsLaidOut would never become true.
			if (anchor.IsAttachedToWindow && !anchor.IsLaidOut && !anchor.IsInLayout)
				anchor.RequestLayout();
			return;
		}

		ClearPending();
		int presentation = ++_presentation;
		_picker = picker;
		_popup.AnchorView = anchor;
		_popup.Width = anchor.Width;
		_popup.InputMethodMode = (int)InputMethod.NotNeeded;
		_adapter?.Dispose();
		var items = picker.GetItemsAsArray();
		for (int i = 0; i < items.Length; i++)
			items[i] ??= string.Empty;
		_adapter = new ArrayAdapter<string>(anchor.Context!, global::Android.Resource.Layout.SimpleListItemSingleChoice, items);
		_popup.SetAdapter(_adapter);
		_popup.Show();
		if (_popup.ListView is { } list)
		{
			list.ChoiceMode = ChoiceMode.Single;
			list.LayoutDirection = anchor.LayoutDirection;
		}
		UpdateSelection(picker);
		picker.IsFocused = true;
		if (_presentation == presentation && !_disposed && _popup.IsShowing && !picker.IsOpen)
		{
			_publishingOpen = true;
			try
			{
				picker.IsOpen = true;
			}
			finally
			{
				_publishingOpen = false;
			}
		}
	}

	internal bool IsShowing => !_disposed && _popup.IsShowing;

	internal bool ShouldMapIsOpen(bool isOpen)
	{
		// Opened can dismiss the popup before Controls maps IsOpen=true back
		// to the handler. Ignore that echo, not a new request after IsOpen=false.
		if (!isOpen)
			_publishingOpen = false;
		return !_publishingOpen;
	}

	void OnAnchorAttached(object? sender, AView.ViewAttachedToWindowEventArgs args) => TryShowPending(sender);

	void OnAnchorLayout(object? sender, AView.LayoutChangeEventArgs args)
	{
		// IsLaidOut is set after the first layout-change notification.
		if (sender is AView anchor)
			anchor.Post(() => TryShowPending(anchor));
	}

	void TryShowPending(object? sender)
	{
		if (_pendingAnchor is { } anchor && sender == anchor && _pendingPicker is { } picker)
			Show(picker, anchor);
	}

	IPicker? ClearPending()
	{
		var picker = _pendingPicker;
		_pendingPicker = null;
		if (_pendingAnchor is { } anchor)
		{
			_pendingAnchor = null;
			anchor.ViewAttachedToWindow -= OnAnchorAttached;
			anchor.LayoutChange -= OnAnchorLayout;
		}
		return picker;
	}

	internal void UpdateSelection(IPicker picker)
	{
		if (_picker != picker || !_popup.IsShowing)
			return;

		if (_popup.ListView is { } list)
		{
			list.ClearChoices();
			if (picker.SelectedIndex >= 0 && picker.SelectedIndex < picker.GetCount())
				list.SetItemChecked(picker.SelectedIndex, true);
		}
		_popup.SetSelection(picker.SelectedIndex);
	}

	internal void Dismiss()
	{
		if (_disposed)
			return;

		var pending = ClearPending();
		_popup.Dismiss();
		if (pending is not null)
			pending.IsOpen = false;
	}

	internal void DismissIfShowing()
	{
		// A pending request has not taken a snapshot of the items yet.
		if (!_disposed && _popup.IsShowing)
			_popup.Dismiss();
	}

	public void OnItemClick(AdapterView? parent, global::Android.Views.View? view, int position, long id)
	{
		int presentation = _presentation;
		if (_picker is { IsEnabled: true } picker && position >= 0 && position < picker.GetCount())
			picker.SelectedIndex = position;

		if (_presentation == presentation)
			Dismiss();
	}

	public void OnDismiss()
	{
		var picker = _picker;
		_picker = null;
		int presentation = ++_presentation;
		if (picker is not null)
		{
			picker.IsFocused = false;
			// A mapped close already set IsOpen to false. Echoing it can queue another
			// close behind the reopen requested by a Closed subscriber.
			if (_presentation == presentation && picker.IsOpen)
				picker.IsOpen = false;
		}
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing && !_disposed)
		{
			_disposed = true;
			var pending = ClearPending();
			_popup.Dismiss();
			_popup.SetOnItemClickListener(null);
			_popup.SetOnDismissListener(null);
			_popup.SetAdapter(null);
			_popup.AnchorView = null;
			_popup.Dispose();
			_adapter?.Dispose();
			_adapter = null;
			_picker = null;
			if (pending is not null)
				pending.IsOpen = false;
		}

		base.Dispose(disposing);
	}
}
