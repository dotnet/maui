using System;
using System.Collections.Specialized;
using Android.App;
using Android.Content.Res;
using Android.Graphics.Drawables;
using Android.Text;
using Android.Text.Style;
using Google.Android.Material.Dialog;
using AppCompatAlertDialog = AndroidX.AppCompat.App.AlertDialog;
using AResource = Android.Resource;

namespace Microsoft.Maui.Handlers
{
	public partial class PickerHandler : ViewHandler<IPicker, MauiPicker>
	{
		protected AppCompatAlertDialog? _dialog;
		ColorStateList? _defaultHintTextColors;
		PickerMenuPopup? _menuPopup;
		PickerClearButtonManager? _clearButtonManager;

		protected override MauiPicker CreatePlatformView()
		{
			var platformView = new MauiPicker(Context);
			_defaultHintTextColors = platformView.HintTextColors;
			return platformView;
		}

		protected override void ConnectHandler(MauiPicker platformView)
		{
			platformView.Click += OnClick;

			base.ConnectHandler(platformView);
		}

		protected override void DisconnectHandler(MauiPicker platformView)
		{
			platformView.Click -= OnClick;
			platformView.ClearButtonManager = null;
			_clearButtonManager?.Dispose();
			_clearButtonManager = null;
			_menuPopup?.Dispose();
			_menuPopup = null;

			if (_dialog != null)
			{
				_dialog.ShowEvent -= OnDialogShown;
				_dialog.DismissEvent -= OnDialogDismiss;
				_dialog.Dismiss();
				_dialog = null;
			}

			base.DisconnectHandler(platformView);
		}

		// This is a Android-specific mapping
		public static void MapBackground(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateBackground(picker);
		}

		[Obsolete("Use Microsoft.Maui.Handlers.PickerHandler.MapItems instead")]
		public static void MapReload(IPickerHandler handler, IPicker picker, object? args) => Reload(handler);

		internal static void MapItems(IPickerHandler handler, IPicker picker) => Reload(handler);

		public static void MapPresentationMode(IPickerHandler handler, IPicker picker)
		{
			if (handler is PickerHandler pickerHandler)
				pickerHandler.DismissDialog();
		}

		public static void MapTitle(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateTitle(picker);
		}

		public static void MapTitleColor(IPickerHandler handler, IPicker picker)
		{
			if (picker.TitleColor is null && handler is PickerHandler pickerHandler)
			{
				handler.PlatformView?.SetHintTextColor(pickerHandler._defaultHintTextColors);
			}
			else
			{
				handler.PlatformView?.UpdateTitleColor(picker);
			}
		}

		public static void MapSelectedIndex(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateSelectedIndex(picker);
			if (handler is PickerHandler pickerHandler)
				pickerHandler._menuPopup?.UpdateSelection(picker);
			handler.UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));
		}

		public static void MapCharacterSpacing(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateCharacterSpacing(picker);
		}

		public static void MapFont(IPickerHandler handler, IPicker picker)
		{
			var fontManager = handler.GetRequiredService<IFontManager>();

			handler.PlatformView?.UpdateFont(picker, fontManager);
			handler.UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));
		}

		public static void MapHorizontalTextAlignment(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateHorizontalAlignment(picker.HorizontalTextAlignment);
		}

		public static void MapTextColor(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView.UpdateTextColor(picker);
			handler.UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));
		}

		public static void MapVerticalTextAlignment(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateVerticalAlignment(picker.VerticalTextAlignment);
		}

		internal static void MapIsOpen(IPickerHandler handler, IPicker picker)
		{
			if (handler.IsConnected() && handler is PickerHandler pickerHandler)
			{
				bool isOpen = picker.IsOpen;
				if (pickerHandler._menuPopup?.ShouldMapIsOpen(isOpen) == false)
					return;

				if (isOpen)
					pickerHandler.ShowDialog();
				else
					pickerHandler.DismissDialog();
			}
		}

		internal static void MapIsEnabled(IPickerHandler handler, IPicker picker)
		{
			var platformView = handler.PlatformView;
			if (platformView == null)
				return;

			// Set native enabled state
			platformView.Enabled = picker.IsEnabled;

			// Ensure touch events propagate to parent views when disabled
			platformView.Clickable = picker.IsEnabled;
			platformView.Focusable = picker.IsEnabled;
			if (!picker.IsEnabled && handler is PickerHandler pickerHandler)
				pickerHandler._menuPopup?.Dismiss();
			handler.UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));
		}

		partial void UpdateClearButton()
		{
			if (VirtualView is not { } picker || PlatformView is not { } platformView)
				return;

			if (_clearButtonManager is null && picker is IPickerClearButton { IsClearButtonVisible: true })
			{
				_clearButtonManager = new PickerClearButtonManager(platformView, ClearSelection);
				platformView.ClearButtonManager = _clearButtonManager;
				if (_dialog is { IsShowing: true })
					_clearButtonManager.SetDialog(_dialog);
			}

			_clearButtonManager?.Update(picker);
			if (_clearButtonManager is { } manager && picker is not IPickerClearButton { IsClearButtonVisible: true })
			{
				platformView.ClearButtonManager = null;
				_clearButtonManager = null;
				manager.Dispose();
			}
		}

		void ClearSelection()
		{
			VirtualView?.ClearSelection();

		}

		internal static void MapFocus(IPickerHandler handler, IPicker picker, object? args)
		{
			if (handler.IsConnected() && handler is PickerHandler pickerHandler)
			{
				ViewHandler.MapFocus(handler, picker, args);
				pickerHandler.ShowDialog();
			}
		}

		internal static void MapUnfocus(IPickerHandler handler, IPicker picker, object? args)
		{
			if (handler.IsConnected() && handler is PickerHandler pickerHandler)
			{
				pickerHandler.DismissDialog();
				ViewHandler.MapUnfocus(handler, picker, args);
			}
		}

		void ShowDialog()
		{
			if (PlatformView.Clickable)
				PlatformView.CallOnClick();
			else
				OnClick(PlatformView, EventArgs.Empty);
		}

		void DismissDialog()
		{
			_menuPopup?.Dismiss();
			_dialog?.Dismiss();
		}

		internal bool IsMenuPopupShowing => _menuPopup?.IsShowing == true;
		internal PickerMenuPopup? MenuPopup => _menuPopup;

		void OnClick(object? sender, EventArgs e)
		{
			if (VirtualView is not { } picker)
				return;

			if (picker.PresentationMode == PickerPresentationMode.Menu)
			{
				if (!picker.IsEnabled)
				{
					picker.IsOpen = false;
					return;
				}

				(_menuPopup ??= new PickerMenuPopup(Context)).Show(picker, PlatformView);
				return;
			}

			if (!picker.IsEnabled)
				return;

			if (_dialog == null && VirtualView != null)
			{
				using (var builder = new MaterialAlertDialogBuilder(Context))
				{
					if (VirtualView.TitleColor == null)
					{
						builder.SetTitle(VirtualView.Title ?? string.Empty);
					}
					else
					{
						var title = new SpannableString(VirtualView.Title ?? string.Empty);
						title.SetSpan(new ForegroundColorSpan(VirtualView.TitleColor.ToPlatform()), 0, title.Length(), SpanTypes.ExclusiveExclusive);
						builder.SetTitle(title);
					}

					string[] items = VirtualView.GetItemsAsArray();

					for (var i = 0; i < items.Length; i++)
					{
						var item = items[i];
						if (item == null)
							items[i] = string.Empty;
					}

					builder.SetSingleChoiceItems(items, VirtualView.SelectedIndex, (s, e) =>
					{
						var picker = VirtualView;
						var mappingVersion = picker.GetSelectedIndexMappingVersion();
						picker.SelectedIndex = e.Which;
						base.PlatformView?.UpdatePicker(VirtualView);
						picker.UpdateClearButtonAfterNativeSelection(this, mappingVersion);

						_dialog?.Dismiss();
					});

					builder.SetNegativeButton(AResource.String.Cancel, (o, args) => { });
					builder.SetNeutralButton(Resource.String.maui_picker_clear_selection, (o, args) => { });

					_dialog = builder.Create();
				}

				if (_dialog == null)
					return;

				_dialog.UpdateFlowDirection(PlatformView);

				_dialog.SetCanceledOnTouchOutside(true);

				_dialog.ShowEvent += OnDialogShown;

				_dialog.DismissEvent += OnDialogDismiss;

				_dialog.Show();
				PickerClearButtonManager.ConnectDialog(_clearButtonManager, _dialog);
				if (_clearButtonManager is not null)
					UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));

				VirtualView.IsOpen = true;
			}
		}

		void OnDialogDismiss(object? sender, EventArgs e)
		{
			if (_dialog is null)
			{
				return;
			}

			_dialog.DismissEvent -= OnDialogDismiss;
			_clearButtonManager?.SetDialog(null);
			VirtualView.IsFocused = false;
			VirtualView.IsOpen = false;
			_dialog = null;
		}

		void OnDialogShown(object? sender, EventArgs e)
		{
			if (_dialog is null)
			{
				return;
			}

			_dialog.ShowEvent -= OnDialogShown;
			VirtualView.IsFocused = true;
		}

		static void Reload(IPickerHandler handler)
		{
			if (((IElementHandler)handler).PlatformView is not MauiPicker platformView || handler.VirtualView is not { } picker)
				return;

			if (handler is PickerHandler pickerHandler)
				pickerHandler._menuPopup?.DismissIfShowing();

			if (ReferenceEquals(((IElementHandler)handler).PlatformView, platformView) && ReferenceEquals(handler.VirtualView, picker))
			{
				platformView.UpdatePicker(picker);
				handler.UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));
			}
		}
	}
}