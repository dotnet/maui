using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue2951 : _IssuesUITest
{
	public Issue2951(TestDevice testDevice) : base(testDevice)
	{
	}

	public override string Issue => "On Android, button background is not updated when color changes ";

	[Test]
	[Category(UITestCategories.Button)]
	public void Issue2951Test()
	{
		App.WaitForElement("Ready");

		const string firstButton = "ChangeStatusButtonA";
		const string middleButton = "ChangeStatusButtonB";
		const string lastButton = "ChangeStatusButtonC";

		ClickChangeStatusButton(1);

		// The cell re-renders after the tap, which can invalidate element references
		// (StaleElementReferenceException on Mac Catalyst), so re-query on each attempt.
		App.RetryAssert(() =>
			Assert.That(App.FindElements("btnChangeStatus").ElementAt(1).GetText(), Is.EqualTo("B")));

		ClickChangeStatusButton(1);
		App.RetryAssert(() =>
			Assert.That(App.FindElements("btnChangeStatus").Count(), Is.EqualTo(2)));

		ClickChangeStatusButton(1);

		// Use VerifyScreenshot to ensure the button background color has been updated properly
		// This screenshot is captured to visually confirm that the background color has changed as expected
		VerifyScreenshot();
	}

	// ListView can re-render its rows after "Ready" appears, so a found button can go stale
	// before the Catalyst click reads its identifier. That read happens before the click is
	// dispatched, so re-querying and retrying cannot double-tap the button.
	void ClickChangeStatusButton(int index) =>
		App.RetryAssert(() => App.FindElements("btnChangeStatus").ElementAt(index).Click());
}