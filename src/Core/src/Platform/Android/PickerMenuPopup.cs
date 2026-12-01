using Android.Content;
using Android.Widget;
using ListPopupWindow = AndroidX.AppCompat.Widget.ListPopupWindow;

namespace Microsoft.Maui.Platform;

internal sealed class PickerMenuPopup : Java.Lang.Object, AdapterView.IOnItemClickListener, PopupWindow.IOnDismissListener
{
	readonly ListPopupWindow _popup;
	ArrayAdapter<string>? _adapter;
	IPicker? _picker;
	bool _disposed;

	internal PickerMenuPopup(Context context)
	{
		_popup = new ListPopupWindow(context) { Modal = true };
		_popup.SetOnItemClickListener(this);
		_popup.SetOnDismissListener(this);
	}

	internal void Show(IPicker picker, global::Android.Views.View anchor)
	{
		if (!picker.IsEnabled || picker.GetCount() == 0 || _popup.IsShowing)
		{
			if (!_popup.IsShowing)
				picker.IsOpen = false;
			return;
		}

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
		picker.IsFocused = picker.IsOpen = true;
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
		if (!_disposed)
			_popup.Dismiss();
	}

	public void OnItemClick(AdapterView? parent, global::Android.Views.View? view, int position, long id)
	{
		if (_picker is { IsEnabled: true } picker && position >= 0 && position < picker.GetCount())
			picker.SelectedIndex = position;

		Dismiss();
	}

	public void OnDismiss()
	{
		var picker = _picker;
		_picker = null;
		if (picker is not null)
			picker.IsFocused = picker.IsOpen = false;
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing && !_disposed)
		{
			_disposed = true;
			_popup.Dismiss();
			_popup.SetOnItemClickListener(null);
			_popup.SetOnDismissListener(null);
			_popup.SetAdapter(null);
			_popup.AnchorView = null;
			_popup.Dispose();
			_adapter?.Dispose();
			_adapter = null;
			_picker = null;
		}

		base.Dispose(disposing);
	}
}
