#if MACCATALYST
using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.PlatformConfiguration;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using DatePicker = Microsoft.Maui.Controls.DatePicker;
using TimePicker = Microsoft.Maui.Controls.TimePicker;

namespace Microsoft.Maui.DeviceTests;

public class PickerUpdateModeTests : ControlsHandlerTestBase
{
	[Theory]
	[InlineData(UpdateMode.Immediately)]
	[InlineData(UpdateMode.WhenFinished)]
	[Category(TestCategory.DatePicker)]
	public Task DatePickerCommitsNativeSelection(UpdateMode mode) =>
		VerifyDatePickerSelection(mode, callMapperDirectly: false);

	[Fact]
	[Category(TestCategory.DatePicker)]
	public Task DatePickerCommitsNativeSelectionAfterDirectMapping() =>
		VerifyDatePickerSelection(UpdateMode.WhenFinished, callMapperDirectly: true);

	Task VerifyDatePickerSelection(UpdateMode mode, bool callMapperDirectly) =>
		InvokeOnMainThreadAsync(() =>
		{
			var initialDate = new DateTime(2026, 6, 15);
			var selectedDate = initialDate.AddDays(5);
			var picker = new DatePicker { Date = initialDate };
			picker.On<iOS>().SetUpdateMode(mode);

			var handler = CreateHandler<DatePickerHandler>(picker);
			if (callMapperDirectly)
				DatePicker.MapUpdateMode(handler, picker);

			handler.PlatformView.SetDate(selectedDate.ToNSDate(), false);
			handler.PlatformView.SendActionForControlEvents(UIControlEvent.ValueChanged);

			Assert.Equal(selectedDate, picker.Date);
		});

	[Theory]
	[InlineData(UpdateMode.Immediately)]
	[InlineData(UpdateMode.WhenFinished)]
	public Task TimePickerCommitsNativeSelection(UpdateMode mode) =>
		VerifyTimePickerSelection(mode, callMapperDirectly: false);

	[Fact]
	public Task TimePickerCommitsNativeSelectionAfterDirectMapping() =>
		VerifyTimePickerSelection(UpdateMode.WhenFinished, callMapperDirectly: true);

	Task VerifyTimePickerSelection(UpdateMode mode, bool callMapperDirectly) =>
		InvokeOnMainThreadAsync(() =>
		{
			var selectedTime = new TimeSpan(14, 45, 0);
			var picker = new TimePicker { Time = new TimeSpan(7, 30, 0) };
			picker.On<iOS>().SetUpdateMode(mode);

			var handler = CreateHandler<TimePickerHandler>(picker);
			if (callMapperDirectly)
				TimePicker.MapUpdateMode(handler, picker);

			handler.PlatformView.SetDate(new DateTime(2026, 6, 15).Add(selectedTime).ToNSDate(), false);
			handler.PlatformView.SendActionForControlEvents(UIControlEvent.ValueChanged);

			Assert.Equal(selectedTime, picker.Time);
		});
}
#endif
