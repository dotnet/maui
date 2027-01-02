using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue14689 : _IssuesUITest
{
	public Issue14689(TestDevice testDevice) : base(testDevice)
	{
	}
	public override string Issue => "TabbedPage Back button not updated";

	[Test]
	[Category(UITestCategories.TabbedPage)]
	public void TabbedPageBackButtonUpdated()
	{
		App.TapTab("HasNavigationPage");
		App.WaitForElement("button");
		App.Tap("button");

		const string backButton = "NavigationViewBackButton";
		IUIElement? FindVisibleBackButton() => App.FindElements(backButton).FirstOrDefault(element => element.IsDisplayed());

		if (Device == TestDevice.Windows)
			App.WaitForElement(FindVisibleBackButton, "The back button should appear after pushing a page.");

		App.TapTab("NoNavigationPage");

		if (Device == TestDevice.Windows)
			App.WaitForNoElement(FindVisibleBackButton, "The back button should disappear on the tab without navigation.");
		else
			VerifyScreenshot();
	}
}