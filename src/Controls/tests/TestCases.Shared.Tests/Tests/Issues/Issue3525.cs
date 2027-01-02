using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue3525 : _IssuesUITest
{
	const string kClickCount = "Click Count: ";
	const string kClickCountAutomationId = "ClickCount";
	const string kLabelTestAutomationId = "SpanningLabel";

	public Issue3525(TestDevice device)
		: base(device)
	{ }

	public override string Issue => "Finicky tap gesture recognition on Spans";

	[Test]
	[Category(UITestCategories.Label)]
	public void SpanRegionClicking()
	{
		if (Device == TestDevice.Mac)
		{
			Assert.Ignore("Click (x, y) pointer type mouse is not implemented.");
		}

		var label = App.WaitForElement(kLabelTestAutomationId);
		var location = label.GetRect();

		var lineHeight = location.Height / 5;
		var lineCenterOffset = lineHeight / 2;
		var y = location.Y;

		App.TapElementCoordinates(location.X + 10, y + lineCenterOffset);

		App.TapElementCoordinates(location.X + 10, y + (lineHeight * 2) + lineCenterOffset);

		App.TapElementCoordinates(location.X + 10, y + (lineHeight * 4) + lineCenterOffset);

		App.WaitForTextToBePresentInElement(kClickCountAutomationId, $"{kClickCount}{1}");
	}
}
