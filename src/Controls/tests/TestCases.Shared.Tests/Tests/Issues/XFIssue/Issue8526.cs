using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue8526 : _IssuesUITest
{
	public Issue8526(TestDevice testDevice) : base(testDevice)
	{
	}

	public override string Issue => "[Bug] DisplayPromptAsync hangs app, doesn't display when called in page load";

	[Test]
	[Category(UITestCategories.DisplayPrompt)]
	public void StartupPromptReturnsSubmittedValue()
	{
		const string submit = "Submit startup prompt";
		if (App is AppiumCatalystApp)
		{
			var button = AppiumQuery.ByXPath($"//XCUIElementTypeButton[@title='{submit}']");
			App.WaitForElement(button);
			App.Tap(button);
		}
		else
		{
			App.TapDisplayAlertButton(submit);
		}

		Assert.That(App.WaitForTextEqualToElement("PromptResult", "Startup value"), Is.True);
	}
}