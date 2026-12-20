using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue3139 : _IssuesUITest
{
	public Issue3139(TestDevice testDevice) : base(testDevice)
	{
	}

	public override string Issue => "DisplayActionSheet is hiding behind Dialogs";

	[Test]
	[Category(UITestCategories.ActionSheet)]
	public void Issue3139Test()
	{
		TapActionSheetOption("Page option");
		TapActionSheetOption("Root option");
		App.TapDisplayAlertButton("CLOSE STARTUP ALERT");
		Assert.That(App.WaitForElementTillPageNavigationSettled("StatusLabel")?.GetText(), Is.EqualTo("Test passed"));
	}

	void TapActionSheetOption(string title)
	{
		if (App is AppiumCatalystApp)
		{
			var option = AppiumQuery.ByXPath($"//XCUIElementTypeButton[@title='{title}']");
			App.WaitForElement(option);
			App.Tap(option);
		}
		else
		{
			App.WaitForElement(title);
			App.Tap(title);
		}
	}
}
