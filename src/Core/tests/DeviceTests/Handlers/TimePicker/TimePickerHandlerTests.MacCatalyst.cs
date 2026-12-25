#if MACCATALYST
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.TimePicker)]
	public partial class TimePickerHandlerTests : CoreHandlerTestBase
	{
		[Fact(DisplayName = "TextColor Applies To Time Text")]
		public async Task TextColorAppliesToTimeText()
		{
			var timePicker = new TimePickerStub
			{
				Time = new TimeSpan(10, 30, 0),
				TextColor = Colors.Red,
				Width = 200,
				Height = 44
			};

			await AttachAndRun<TimePickerHandler>(timePicker, async handler =>
			{
				await AssertTextColor(handler.PlatformView, Colors.Red);

				timePicker.TextColor = Colors.Blue;
				handler.UpdateValue(nameof(ITimePicker.TextColor));
				timePicker.Time = new TimeSpan(23, 5, 0);
				handler.UpdateValue(nameof(ITimePicker.Time));

				await AssertTextColor(handler.PlatformView, Colors.Blue);
			});
		}

		static async Task AssertTextColor(UIView platformView, Color expected)
		{
			await AssertEventually(
				() => GetTextFields(platformView).Any() && GetTextFields(platformView).All(textField => expected.Equals(textField.TextColor?.ToColor())),
				message: $"TimePicker text was not drawn with {expected}.");
		}

		static IEnumerable<UITextField> GetTextFields(UIView view)
		{
			foreach (var subview in view.Subviews)
			{
				if (subview is UITextField textField)
				{
					yield return textField;
				}
				else
				{
					foreach (var nested in GetTextFields(subview))
					{
						yield return nested;
					}
				}
			}
		}
	}
}
#endif
