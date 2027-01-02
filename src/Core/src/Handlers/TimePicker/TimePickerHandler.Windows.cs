using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using WBrush = Microsoft.UI.Xaml.Media.Brush;

namespace Microsoft.Maui.Handlers
{
	public partial class TimePickerHandler : ViewHandler<ITimePicker, TimePicker>
	{
		Popup? _timePickerPopup;

		protected override TimePicker CreatePlatformView() => new TimePicker();

		protected override void ConnectHandler(TimePicker platformView)
		{
			base.ConnectHandler(platformView);
			platformView.SelectedTimeChanged += OnSelectedTimeChanged;
			platformView.LosingFocus += OnLosingFocus;
			platformView.LostFocus += OnLostFocus;
		}

		protected override void DisconnectHandler(TimePicker platformView)
		{
			platformView.SelectedTimeChanged -= OnSelectedTimeChanged;
			platformView.LosingFocus -= OnLosingFocus;
			platformView.LostFocus -= OnLostFocus;

			if (_timePickerPopup is Popup popup)
			{
				popup.Closed -= OnPopupClosed;
				_timePickerPopup = null;
				popup.IsOpen = false;
			}

			base.DisconnectHandler(platformView);
		}

		public static void MapFormat(ITimePickerHandler handler, ITimePicker timePicker)
		{
			handler.PlatformView.UpdateTime(timePicker);
		}

		public static void MapTime(ITimePickerHandler handler, ITimePicker timePicker)
		{
			handler.PlatformView.UpdateTime(timePicker);
		}

		public static void MapCharacterSpacing(ITimePickerHandler handler, ITimePicker timePicker)
		{
			handler.PlatformView.UpdateCharacterSpacing(timePicker);
		}

		public static void MapFont(ITimePickerHandler handler, ITimePicker timePicker)
		{
			var fontManager = handler.GetRequiredService<IFontManager>();

			handler.PlatformView.UpdateFont(timePicker, fontManager);
		}

		public static void MapTextColor(ITimePickerHandler handler, ITimePicker timePicker)
		{
			handler.PlatformView.UpdateTextColor(timePicker);
		}

		public static void MapBackground(ITimePickerHandler handler, ITimePicker timePicker)
		{
			handler.PlatformView?.UpdateBackground(timePicker);
		}

		internal static void MapIsOpen(ITimePickerHandler handler, ITimePicker timePicker)
		{
			if (handler is TimePickerHandler timePickerHandler && timePickerHandler._timePickerPopup is Popup popup)
			{
				if (!timePicker.IsOpen)
					popup.IsOpen = false;

				return;
			}

			handler.PlatformView?.UpdateIsOpen(timePicker);
		}

		void OnLosingFocus(UIElement sender, LosingFocusEventArgs e)
		{
			// WinUI's TimePicker has no Opened event; its flyout takes focus through a Popup.
			if (VirtualView is null ||
				e.NewFocusedElement is not Popup { Child: TimePickerFlyoutPresenter } popup ||
				ReferenceEquals(_timePickerPopup, popup))
			{
				return;
			}

			if (_timePickerPopup is not null)
				_timePickerPopup.Closed -= OnPopupClosed;

			_timePickerPopup = popup;
			popup.Closed += OnPopupClosed;
		}

		void OnLostFocus(object sender, RoutedEventArgs e)
		{
			// LostFocus is asynchronous, so Opened handlers can safely move focus.
			if (VirtualView is not null && _timePickerPopup is { IsOpen: true })
				VirtualView.IsOpen = true;
		}

		void OnPopupClosed(object? sender, object e)
		{
			if (_timePickerPopup is not Popup popup || !ReferenceEquals(sender, popup))
				return;

			popup.Closed -= OnPopupClosed;
			_timePickerPopup = null;

			if (VirtualView is not null)
				VirtualView.IsOpen = false;
		}

		void OnSelectedTimeChanged(TimePicker sender, TimePickerSelectedValueChangedEventArgs e)
		{
			if (VirtualView is not null)
			{
				VirtualView.Time = e.NewTime;
				VirtualView.InvalidateMeasure();
			}
		}

		internal override bool PreventGestureBubbling => true;
	}
}