using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue29499 : _IssuesUITest
{
	public Issue29499(TestDevice testDevice) : base(testDevice) { }

	public override string Issue => "[Android] The number of SearchHandler toolbar item increases abnormally";

	[Test]
	[Category(UITestCategories.SearchBar)]
	public void NumberOfToolbarItemsShouldNotIncrease()
	{
		App.WaitForElement("GotoIssue29499Subpage");
		App.Click("GotoIssue29499Subpage");
		App.WaitForElement("GoBackButton");
		App.Click("GoBackButton");
		App.WaitForElement("GotoIssue29499Subpage");
		App.WaitForMoreButton();
		App.TapMoreButton();

#if IOS
		// iOS 26 opens the menu at a slightly different horizontal position on each launch, so a screenshot can't match.
		// Check the item count directly instead, which is what this test guards.
		if (App is AppiumIOSApp iosApp && HelperExtensions.IsIOS26OrHigher(iosApp))
		{
			foreach (var item in new[] { "Item1", "Item2", "Item3", "Item4" })
			{
				App.WaitForElement(item);
				Assert.That(App.FindElements(item).Count, Is.EqualTo(1), $"'{item}' should appear exactly once in the toolbar menu.");
			}

			return;
		}
#endif

		VerifyScreenshot();
	}
}