using System;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class TimePickerHandlerTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task IsOpenTracksPopupClosure(bool closeFromCode)
		{
			var timePicker = new TimePickerStub
			{
				Time = TimeSpan.FromHours(10),
				Width = 200,
				Height = 50
			};

			await AttachAndRun(timePicker, async handler =>
			{
				var platformView = handler.PlatformView;

				try
				{
					timePicker.IsOpen = true;
					handler.UpdateValue(nameof(ITimePicker.IsOpen));

					await AssertEventually(() =>
					{
						foreach (var openPopup in VisualTreeHelper.GetOpenPopupsForXamlRoot(platformView.XamlRoot))
						{
							if (openPopup.Child is TimePickerFlyoutPresenter)
								return true;
						}

						return false;
					});

					var popup = Assert.Single(VisualTreeHelper.GetOpenPopupsForXamlRoot(platformView.XamlRoot),
						popup => popup.Child is TimePickerFlyoutPresenter);
					if (closeFromCode)
					{
						timePicker.IsOpen = false;
						handler.UpdateValue(nameof(ITimePicker.IsOpen));
					}
					else
					{
						popup.IsOpen = false;
					}

					await AssertEventually(() => !popup.IsOpen && !timePicker.IsOpen);
				}
				finally
				{
					foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(platformView.XamlRoot))
					{
						if (popup.Child is TimePickerFlyoutPresenter)
							popup.IsOpen = false;
					}
				}
			});
		}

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
