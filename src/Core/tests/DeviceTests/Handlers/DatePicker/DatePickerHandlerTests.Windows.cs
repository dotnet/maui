using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.UI.Xaml.Controls;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class DatePickerHandlerTests
	{
		[Fact]
		public Task UtcDatePreservesCalendarDay() =>
			InvokeOnMainThreadAsync(() =>
			{
				var picker = new CalendarDatePicker();
				var date = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc);
				picker.UpdateDate(date);
				Assert.Equal(date.Date, picker.Date!.Value.Date);
				Assert.Equal(TimeSpan.Zero, picker.Date.Value.TimeOfDay);
			});

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public Task UtcDateAtRangeBoundaryCanBeAssigned(bool minimum) =>
			InvokeOnMainThreadAsync(() =>
			{
				var picker = new CalendarDatePicker();
				var boundary = minimum ? DateTime.MinValue : DateTime.MaxValue;

				var exception = Record.Exception(() => picker.UpdateDate(DateTime.SpecifyKind(boundary, DateTimeKind.Utc)));

				Assert.Null(exception);
			});

		[Theory]
		[InlineData(0, 0)]
		[InlineData(24, 23)]
		public Task MinimumDateSupportsEarliestDayInPositiveUtcOffset(int localHours, int expectedUtcHours) =>
			InvokeOnMainThreadAsync(() =>
			{
				var offset = TimeSpan.FromHours(1);
				var timeZone = TimeZoneInfo.CreateCustomTimeZone("UTC+01", offset, "UTC+01", "UTC+01");
				var picker = new CalendarDatePicker();
				var stub = new DatePickerStub { MinimumDate = DateTime.MinValue.AddHours(localHours) };

				picker.UpdateMinimumDate(stub, timeZone);

				Assert.Equal(DateTime.MinValue.AddHours(expectedUtcHours), picker.MinDate.UtcDateTime);
			});

		[Theory]
		[InlineData(1900)]
		[InlineData(1920)]
		public async Task InitialDateRespectsConfiguredRange(int year)
		{
			var date = new DateTime(year, 1, 1);
			var picker = new DatePickerStub
			{
				MinimumDate = new DateTime(1900, 1, 1),
				MaximumDate = new DateTime(2100, 12, 31),
				Date = date,
			};
			await AttachAndRun<DatePickerHandler>(picker, handler =>
			{
				Assert.Equal(date, handler.PlatformView.Date!.Value.Date);
				Assert.Equal(date, picker.Date);
			});
		}

		[Theory(DisplayName = "Native View Bounding Box is not empty")]
		[InlineData(1)]
		[InlineData(100)]
		[InlineData(1000)]
		public override async Task ReturnsNonEmptyNativeBoundingBox(int size)
		{
			var datePicker = new DatePickerStub()
			{
				Height = size,
				Width = size,
				Date = DateTime.Today,
				MinimumDate = DateTime.Today.AddDays(-1),
				MaximumDate = DateTime.Today.AddDays(1)
			};

			var nativeBoundingBox = await GetValueAsync(datePicker, handler => GetBoundingBox(handler));
			Assert.NotEqual(nativeBoundingBox, Rect.Zero);

			var expectedSize = new Size(size, size);
			AssertWithinTolerance(expectedSize, nativeBoundingBox.Size);
		}

		[Fact]
		public override async Task DisconnectHandlerDoesntCrash()
		{
			var datePicker = new DatePickerStub
			{
				MinimumDate = DateTime.Today.AddDays(-1),
				MaximumDate = DateTime.Today.AddDays(1),
				Date = DateTime.Today
			};

			var handler = await CreateHandlerAsync(datePicker) as IPlatformViewHandler;
			await InvokeOnMainThreadAsync(handler.DisconnectHandler);
		}

		[Theory(DisplayName = "Format Initializes Correctly")]
		[InlineData("dd/MM/yyyy", "{day.integer(2)}/{month.integer(2)}/{year.full}")]
		[InlineData("d/M/yy", "{day.integer}/{month.integer(1)}/{year.abbreviated}")]
		[InlineData("ddd/MMM/yyyy", "{dayofweek.abbreviated}/{month.abbreviated}/{year.full}")]
		[InlineData("dddd/MMMM/yyyy", "{dayofweek.full}/{month.full}/{year.full}")]
		public async Task FormatInitializesCorrectly(string format, string nativeFormat)
		{
			var datePicker = new DatePickerStub();

			datePicker.Date = DateTime.Today;
			datePicker.Format = format;

			await ValidatePropertyInitValue(datePicker, () => datePicker.Format, GetNativeFormat, format, nativeFormat);
		}

		CalendarDatePicker GetNativeDatePicker(DatePickerHandler datePickerHandler) =>
			datePickerHandler.PlatformView;

		string GetNativeFormat(DatePickerHandler datePickerHandler)
		{
			var plaformDatePicker = GetNativeDatePicker(datePickerHandler);
			return plaformDatePicker.DateFormat;
		}

		DateTime? GetNativeDate(DatePickerHandler datePickerHandler)
		{
			var plaformDatePicker = GetNativeDatePicker(datePickerHandler);
			var date = plaformDatePicker.Date;

			if (date.HasValue)
				return date.Value.DateTime;

			return DateTime.MinValue;
		}

		Color GetNativeTextColor(DatePickerHandler datePickerHandler)
		{
			var foreground = GetNativeDatePicker(datePickerHandler).Foreground;

			if (foreground is UI.Xaml.Media.SolidColorBrush solidColorBrush)
				return solidColorBrush.Color.ToColor();

			return null;
		}
	}
}
