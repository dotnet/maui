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
		const string closeAlert = "CLOSE STARTUP ALERT";
		bool isCatalyst = App is AppiumCatalystApp;
		if (isCatalyst)
			App.TapDisplayAlertButton(closeAlert);

		TapActionSheetOption("ActionSheet", "Page option");
		TapActionSheetOption("Main page ActionSheet", "Root option");

		if (!isCatalyst)
			App.TapDisplayAlertButton(closeAlert);

		Assert.That(App.WaitForTextEqualToElement("StatusLabel", "Test passed"), Is.True);

		void TapActionSheetOption(string sheetTitle, string option)
		{
			// Native sheets reuse button IDs, so wait for the intended sheet before tapping.
			if (isCatalyst)
				App.WaitForElement(sheetTitle);
			// Catalyst assigns index 0 to Cancel and index 1 to the sole option.
			App.TapDisplayAlertButton(option, buttonIndex: 1);
		}
	}
}
