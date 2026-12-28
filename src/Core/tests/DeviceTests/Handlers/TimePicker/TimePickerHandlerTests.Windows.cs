using System;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Controls;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class TimePickerHandlerTests
	{
		[Theory]
		[InlineData("de-DE", "t", "24HourClock")]
		[InlineData("en-US", "t", "12HourClock")]
		[InlineData("de-DE", "h:mm tt", "12HourClock")]
		[InlineData("en-US", "H:mm", "24HourClock")]
		public Task ClockRespectsFormatAndCulture(string culture, string format, string expected) =>
			InvokeOnMainThreadAsync(() =>
			{
				var original = System.Globalization.CultureInfo.CurrentCulture;
				try
				{
					System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
					var picker = new TimePicker();
					var stub = new Stubs.TimePickerStub { Format = format, Time = TimeSpan.FromHours(19) };
					picker.UpdateTime(stub);
					Assert.Equal(expected, picker.ClockIdentifier);
				}
				finally
				{
					System.Globalization.CultureInfo.CurrentCulture = original;
				}
			});

		TimePicker GetNativeTimePicker(TimePickerHandler timePickerHandler) =>
			timePickerHandler.PlatformView;

		async Task ValidateTime(ITimePicker timePickerStub, Action action = null)
		{
			var actual = await GetValueAsync(timePickerStub, handler =>
			{
				var native = GetNativeTimePicker(handler);
				action?.Invoke();

				return native.Time.ToString();
			});

			var expected = timePickerStub.ToFormattedString();

			bool condition = actual.StartsWith(expected);

			Assert.True(condition);
		}
	}
}
