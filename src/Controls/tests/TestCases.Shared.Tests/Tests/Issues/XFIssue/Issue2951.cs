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

		var initialButtonCount = App.FindElements("btnChangeStatus").Count();
		Assert.That(initialButtonCount, Is.EqualTo(3));

		ClickChangeStatusButton(1);

		bool useTouch = Device is TestDevice.iOS;
		System.Drawing.Rectangle updatedButtonBounds = default;
		IUIElement? updatedButton = null;
		UtilExtensions.RetryAssert(App, () =>
		{
			var buttons = App.FindElements("btnChangeStatus");
			updatedButton = useTouch
				? buttons.FirstOrDefault(button => button.GetText() == "B")
				: buttons.ElementAtOrDefault(1);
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
			ClickChangeStatusButton(1);
		Assert.That(() => App.FindElements("btnChangeStatus").Count(),
			Is.EqualTo(2).After(5000, 100));

		ClickChangeStatusButton(1);

		// Use VerifyScreenshot to ensure the button background color has been updated properly
		// This screenshot is captured to visually confirm that the background color has changed as expected
		VerifyScreenshot();
	}

	// ListView can re-render its rows after "Ready" appears, so a found button can go stale
	// before the Catalyst click reads its identifier. That read happens before the click is
	// dispatched, so re-querying and retrying cannot double-tap the button.
	void ClickChangeStatusButton(int index) =>
		UtilExtensions.RetryAssert(App, () => App.FindElements("btnChangeStatus").ElementAt(index).Click());
}
