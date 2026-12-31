using System;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml.Controls;
using WBrush = Microsoft.UI.Xaml.Media.Brush;

namespace Microsoft.Maui.Platform
{
	public static class DatePickerExtensions
	{
		public static void UpdateDate(this CalendarDatePicker platformDatePicker, IDatePicker datePicker)
		{
			if (datePicker.Date is null)
			{
				platformDatePicker.Date = null;
			}
			else
			{
				platformDatePicker.UpdateDate(datePicker.Date.Value);
			}

			var format = datePicker.Format;
			var dateFormat = format.ToDateFormat();

			if (!string.IsNullOrEmpty(dateFormat))
			{
				platformDatePicker.DateFormat = dateFormat;
			}

			platformDatePicker.UpdateTextColor(datePicker);
		}

		public static void UpdateDate(this CalendarDatePicker platformDatePicker, DateTime dateTime)
		{
			// A DatePicker represents a calendar day, independent of the source time zone.
			var wallTime = DateTime.SpecifyKind(dateTime, DateTimeKind.Unspecified);
			var offset = TimeZoneInfo.Local.GetUtcOffset(wallTime);
			var utcTicks = wallTime.Ticks - offset.Ticks;

			// Keep the wall time with a zero offset if the local offset would overflow.
			if (utcTicks < DateTime.MinValue.Ticks || utcTicks > DateTime.MaxValue.Ticks)
				offset = TimeSpan.Zero;

			platformDatePicker.Date = new DateTimeOffset(wallTime, offset);
		}

		static DateTimeOffset ToDateTimeOffset(DateTime date, TimeZoneInfo timeZone)
		{
			var offset = date.Kind == DateTimeKind.Utc ? TimeSpan.Zero : timeZone.GetUtcOffset(date);

			// Local midnight on the first day can precede the earliest representable UTC instant.
			if (date.Ticks < offset.Ticks)
				return DateTimeOffset.MinValue;

			return new DateTimeOffset(date.Ticks, offset);
		}

		public static void UpdateMinimumDate(this CalendarDatePicker platformDatePicker, IDatePicker datePicker) =>
			platformDatePicker.UpdateMinimumDate(datePicker, TimeZoneInfo.Local);

		internal static void UpdateMinimumDate(this CalendarDatePicker platformDatePicker, IDatePicker datePicker, TimeZoneInfo timeZone)
		{
			if (datePicker?.MinimumDate is not null)
			{
				platformDatePicker.MinDate = ToDateTimeOffset(datePicker.MinimumDate.Value, timeZone);
			}
			else
			{
				// Matches WinUI default MinDate behavior by jumping 100 years back if MinDate is null.
				// Ref: https://github.com/microsoft/microsoft-ui-xaml/blob/2aa50f0dff795cbd948588ee0e62cac7da3a396f/src/dxaml/xcp/components/DependencyObject/DependencyProperty.cpp#L253
				platformDatePicker.MinDate = DateTime.Now.AddYears(-100);
			}
		}

		public static void UpdateMaximumDate(this CalendarDatePicker platformDatePicker, IDatePicker datePicker)
		{
			if (datePicker?.MaximumDate is not null)
			{
				platformDatePicker.MaxDate = datePicker.MaximumDate.Value;
			}
			else
			{
				// DateTime.MaxValue cannot be safely converted to DateTimeOffset in negative UTC timezones
				// (e.g. UTC-8) because the implicit conversion adds the local offset, causing an overflow.
				// Mirror the MinDate pattern by jumping 100 years forward instead.
				platformDatePicker.MaxDate = DateTime.Now.AddYears(100);
			}
		}

		public static void UpdateCharacterSpacing(this CalendarDatePicker platformDatePicker, IDatePicker datePicker)
		{
			// Store the character spacing value to apply it when ready
			var characterSpacing = datePicker.CharacterSpacing;

			// Apply immediately if loaded, otherwise wait for load
			if (platformDatePicker.IsLoaded)
			{
				ApplyCharacterSpacingToTextBlocks(platformDatePicker, characterSpacing);
			}
			else
			{
				// Clean up any existing handler to prevent memory leaks
				platformDatePicker.Loaded -= OnDatePickerLoaded;
				
				void OnDatePickerLoaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
				{
					if (sender is CalendarDatePicker picker)
					{
						// Clean up handler immediately
						picker.Loaded -= OnDatePickerLoaded;
						ApplyCharacterSpacingToTextBlocks(picker, characterSpacing);
					}
				}
				
				platformDatePicker.Loaded += OnDatePickerLoaded;
			}
		}

		static void ApplyCharacterSpacingToTextBlocks(CalendarDatePicker platformDatePicker, double characterSpacing)
		{
			var characterSpacingEm = characterSpacing.ToEm();
			var dateTextBlock = platformDatePicker.GetDescendantByName<TextBlock>("DateText");
			if (dateTextBlock is not null)
			{
				dateTextBlock.CharacterSpacing = characterSpacingEm;
			}
		}
		
		public static void UpdateFont(this CalendarDatePicker platformDatePicker, IDatePicker datePicker, IFontManager fontManager) =>
			platformDatePicker.UpdateFont(datePicker.Font, fontManager);

		public static void UpdateTextColor(this CalendarDatePicker platformDatePicker, IDatePicker datePicker)
		{
			Color textColor = datePicker.TextColor;

			WBrush? brush = textColor?.ToPlatform();

			if (brush is null)
			{
				platformDatePicker.Resources.RemoveKeys(TextColorResourceKeys);
				platformDatePicker.ClearValue(CalendarDatePicker.ForegroundProperty);
			}
			else
			{
				platformDatePicker.Resources.SetValueForAllKey(TextColorResourceKeys, brush);
				platformDatePicker.Foreground = brush;
			}

			platformDatePicker.RefreshThemeResources();
		}

		// ResourceKeys controlling the foreground color of the CalendarDatePicker.
		// https://docs.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.controls.calendardatepicker?view=windows-app-sdk-1.1
		static readonly string[] TextColorResourceKeys =
		{
			"CalendarDatePickerTextForeground",
			"CalendarDatePickerTextForegroundPointerOver",
			"CalendarDatePickerTextForegroundPressed",
			"CalendarDatePickerTextForegroundDisabled",
			"CalendarDatePickerTextForegroundSelected",

			// below resource keys are used for the calendar icon
			"CalendarDatePickerCalendarGlyphForeground",
			"CalendarDatePickerCalendarGlyphForegroundPointerOver",
			"CalendarDatePickerCalendarGlyphForegroundPressed",
			"CalendarDatePickerCalendarGlyphForegroundDisabled",
		};

		public static void UpdateBackground(this CalendarDatePicker platformDatePicker, IDatePicker datePicker)
		{
			ControlExtensions.BackgroundImageRequests.Begin(platformDatePicker);
			var brush = datePicker?.Background?.ToPlatform();

			if (brush is null)
			{
				platformDatePicker.Resources.RemoveKeys(BackgroundColorResourceKeys);
				platformDatePicker.ClearValue(CalendarDatePicker.BackgroundProperty);
			}
			else
			{
				platformDatePicker.Resources.SetValueForAllKey(BackgroundColorResourceKeys, brush);
				platformDatePicker.Background = brush;
			}

			platformDatePicker.RefreshThemeResources();
		}

		static readonly string[] BackgroundColorResourceKeys =
		{
			"CalendarDatePickerBackground",
			"CalendarDatePickerBackgroundPointerOver",
			"CalendarDatePickerBackgroundPressed",
			"CalendarDatePickerBackgroundDisabled",
			"CalendarDatePickerBackgroundFocused",
		};

		internal static void UpdateIsOpen(this CalendarDatePicker platformDatePicker, IDatePicker datePicker)
		{
			platformDatePicker.IsCalendarOpen = datePicker.IsOpen;
		}
	}
}
