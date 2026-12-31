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

		App.WaitForElement(firstButton);
		App.WaitForElement(middleButton);
		App.WaitForElement(lastButton);

		ClickChangeStatusButton(middleButton);

		bool useTouch = Device is TestDevice.iOS;
		System.Drawing.Rectangle updatedButtonBounds = default;
		UtilExtensions.RetryAssert(App, () =>
		{
			var updatedButton = App.FindElement(middleButton);
			Assert.That(updatedButton?.GetText(), Is.EqualTo("B"));

			if (useTouch)
			{
				updatedButtonBounds = updatedButton!.GetRect();
				Assert.That(updatedButtonBounds.Width, Is.Positive);
				Assert.That(updatedButtonBounds.Height, Is.Positive);
			}
		});

		// Send the second touch to the started button instead of invoking it through accessibility.
		if (useTouch)
			App.TapCoordinates(updatedButtonBounds.CenterX(), updatedButtonBounds.CenterY());
		else
			ClickChangeStatusButton(middleButton);
		App.WaitForNoElement(middleButton);

		ClickChangeStatusButton(lastButton);
		UtilExtensions.RetryAssert(App, () =>
		{
			Assert.That(App.FindElement(firstButton)?.GetText(), Is.EqualTo("A"));
			Assert.That(App.FindElement(lastButton)?.GetText(), Is.EqualTo("B"));
		});

		// Use VerifyScreenshot to ensure the button background color has been updated properly
		// This screenshot is captured to visually confirm that the background color has changed as expected
		VerifyScreenshot();
	}

	void ClickChangeStatusButton(string automationId)
	{
		if (Device is TestDevice.Mac or TestDevice.iOS)
		{
			// The row button can be found by ID while its Catalyst frame is still zero-sized just after
			// "Ready". On iOS, removing a row replaces the remaining rows' accessibility elements, and an
			// element tap on a replaced button is dropped while the request still succeeds. Wait for
			// layout, then send a single native touch at the button's center.
			System.Drawing.Rectangle bounds = default;
			UtilExtensions.RetryAssert(App, () =>
			{
				bounds = App.WaitForElementAndGetRect(automationId);
				Assert.That(bounds.Width, Is.Positive);
				Assert.That(bounds.Height, Is.Positive);
			});
			App.TapCoordinates(bounds.CenterX(), bounds.CenterY());
			return;
		}

		UtilExtensions.RetryAssert(App, () =>
		{
			var button = App.FindElement(automationId);
			Assert.That(button, Is.Not.Null, $"Could not find '{automationId}'.");
			button!.Click();
		});
	}
}
