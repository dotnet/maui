using System;
using Android.App;
using Android.Content;
using Android.Views;
using Microsoft.Maui.Devices;

namespace Microsoft.Maui.Handlers
{
	public partial class DatePickerHandler : ViewHandler<IDatePicker, MauiDatePicker>
	{
		DatePickerDialog? _dialog;

		internal DatePickerDialog? DatePickerDialog => _dialog;

		// The dialog is created when the picker is first opened (see ShowPickerDialog): creating it here inflates the
		// whole calendar view for every DatePicker on a page, and Controls' default MinimumDate destroys it again right away.
		protected override MauiDatePicker CreatePlatformView() => new MauiDatePicker(Context);

		protected override void ConnectHandler(MauiDatePicker platformView)
		{
			base.ConnectHandler(platformView);

			platformView.ShowPicker = ShowPickerDialog;
			platformView.HidePicker = HidePickerDialog;

			platformView.ViewAttachedToWindow += OnViewAttachedToWindow;
			platformView.ViewDetachedFromWindow += OnViewDetachedFromWindow;

			if (platformView.IsAttachedToWindow)
			{
				OnViewAttachedToWindow();
			}
		}

		void OnViewDetachedFromWindow(object? sender = null, View.ViewDetachedFromWindowEventArgs? e = null)
		{
			// This is called when an activity is destroyed
			DeviceDisplay.MainDisplayInfoChanged -= OnMainDisplayInfoChanged;
		}

		void OnViewAttachedToWindow(object? sender = null, View.ViewAttachedToWindowEventArgs? e = null)
		{
			DeviceDisplay.MainDisplayInfoChanged += OnMainDisplayInfoChanged;
		}

		protected override void DisconnectHandler(MauiDatePicker platformView)
		{
			DestroyDialog();

			platformView.ViewAttachedToWindow -= OnViewAttachedToWindow;
			platformView.ViewDetachedFromWindow -= OnViewDetachedFromWindow;

			platformView.ShowPicker = null;
			platformView.HidePicker = null;

			OnViewDetachedFromWindow();

			base.DisconnectHandler(platformView);
		}

		protected virtual DatePickerDialog CreateDatePickerDialog(int year, int month, int day)
		{
			var dialog = new DatePickerDialog(Context!, (o, e) =>
			{
				if (VirtualView is not null)
				{
					VirtualView.Date = e.Date;
				}
			}, year, month, day);

			dialog.DismissEvent += OnDialogDismiss;

			return dialog;
		}

		public static partial void MapBackground(IDatePickerHandler handler, IDatePicker datePicker)
		{
			handler.PlatformView?.UpdateBackground(datePicker);
		}

		public static partial void MapFormat(IDatePickerHandler handler, IDatePicker datePicker)
		{
			handler.PlatformView?.UpdateFormat(datePicker);
		}

		public static partial void MapDate(IDatePickerHandler handler, IDatePicker datePicker)
		{
			handler.PlatformView?.UpdateDate(datePicker);
		}

		public static partial void MapMinimumDate(IDatePickerHandler handler, IDatePicker datePicker)
		{
			if (handler is DatePickerHandler platformHandler)
			{
				// Force dialog recreation when MinimumDate is provided.
				// Android's DatePickerDialog caches min/max dates internally,
				// making it unreliable to update them after the dialog is created.
				if (datePicker.MinimumDate is not null)
				{
					platformHandler.DestroyDialog();
				}
				else
				{
					handler.PlatformView?.UpdateMinimumDate(datePicker, platformHandler._dialog);
				}
			}
		}

		public static partial void MapMaximumDate(IDatePickerHandler handler, IDatePicker datePicker)
		{
			if (handler is DatePickerHandler platformHandler)
			{
				// Force dialog recreation when MaximumDate is provided.
				// Android's DatePickerDialog caches min/max dates internally,
				// making it unreliable to update them after the dialog is created.
				if (datePicker.MaximumDate is not null)
				{
					platformHandler.DestroyDialog();
				}
				else
				{
					handler.PlatformView?.UpdateMaximumDate(datePicker, platformHandler._dialog);
				}
			}
		}

		void DestroyDialog()
		{
			if (_dialog is not null)
			{
				_dialog.DismissEvent -= OnDialogDismiss;
				_dialog.Dismiss();
				_dialog = null;
			}
		}

		public static partial void MapCharacterSpacing(IDatePickerHandler handler, IDatePicker datePicker)
		{
			handler.PlatformView?.UpdateCharacterSpacing(datePicker);
		}

		public static partial void MapFont(IDatePickerHandler handler, IDatePicker datePicker)
		{
			var fontManager = handler.GetRequiredService<IFontManager>();

			handler.PlatformView?.UpdateFont(datePicker, fontManager);
		}

		public static partial void MapTextColor(IDatePickerHandler handler, IDatePicker datePicker)
		{
			if (handler is DatePickerHandler platformHandler)
				handler.PlatformView?.UpdateTextColor(datePicker);
		}

		internal static partial void MapIsOpen(IDatePickerHandler handler, IDatePicker datePicker)
		{
			if (handler.IsConnected() && handler is DatePickerHandler platformHandler)
			{
				if (datePicker.IsOpen)
					platformHandler.ShowPickerDialog(datePicker.Date);
				else
					platformHandler.HidePickerDialog();
			}
		}

		void ShowPickerDialog()
		{
			if (VirtualView is null)
			{
				return;
			}

			if (_dialog is not null && _dialog.IsShowing)
			{
				return;
			}

			var date = VirtualView.Date;
			ShowPickerDialog(date);
			VirtualView.IsOpen = true;
		}

		void ShowPickerDialog(DateTime? date)
		{
			if (_dialog is { IsShowing: true })
			{
				return;
			}

			var year = date?.Year ?? DateTime.Today.Year;
			var month = (date?.Month ?? DateTime.Today.Month) - 1;
			var day = date?.Day ?? DateTime.Today.Day;

			if (_dialog is null)
			{
				_dialog = CreateDatePickerDialog(year, month, day);

				// Apply min/max constraints to newly created dialog
				if (VirtualView is not null)
				{
					PlatformView?.UpdateMinimumDate(VirtualView, _dialog);
					PlatformView?.UpdateMaximumDate(VirtualView, _dialog);
				}
			}
			else
			{
				var dialog = _dialog;
				EventHandler? setDateLater = null;
				setDateLater = (sender, e) =>
				{
					dialog.ShowEvent -= setDateLater;
					if (ReferenceEquals(_dialog, dialog) && dialog.IsShowing)
					{
						dialog.UpdateDate(year, month, day);
					}
				};
				dialog.ShowEvent += setDateLater;
			}

			_dialog.Window.InheritSecureFlag(Context);
			_dialog.Show();
		}

		void HidePickerDialog()
		{
			_dialog?.Dismiss();

			if (((IElementHandler)this).VirtualView is IDatePicker datePicker)
			{
				datePicker.IsOpen = false;
			}
		}

		void OnDialogDismiss(object? sender, EventArgs e)
		{
			if (_dialog is { IsShowing: false } dialog && ReferenceEquals(sender, dialog)
				&& ((IElementHandler)this).VirtualView is IDatePicker datePicker)
			{
				datePicker.IsOpen = false;
			}
		}

		void OnMainDisplayInfoChanged(object? sender, DisplayInfoChangedEventArgs e)
		{
			if (_dialog is not null && _dialog.IsShowing)
			{
				var currentDate = _dialog.DatePicker.DateTime;
				DestroyDialog();
				ShowPickerDialog(currentDate);
			}
		}
	}
}