#if WINDOWS
using NUnit.Framework;
using OpenQA.Selenium.Appium;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue22849 : _IssuesUITest
{
	public Issue22849(TestDevice device) : base(device) { }

	public override string Issue => "CollectionView group footer button executes its command";

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 5)]
	public void ClickingGroupFooterButtonExecutesCommand()
	{
		this.IgnoreOnWindowsCV2("Regression test for the legacy Windows CollectionView handler.");

		Assert.That(App.WaitForElement("GroupFooterCommandStatus").GetText(), Is.EqualTo("Not executed"));

		const string footerButtonId = "GroupFooterButton";
		App.WaitForElement(footerButtonId);

		// Let Windows resolve the pointer target at click time without invoking the button through UI Automation.
		var driver = ((AppiumWindowsApp)App).Driver;
		var button = driver.FindElement(MobileBy.AccessibilityId(footerButtonId));
		driver.ExecuteScript("windows: click", new Dictionary<string, object> { ["elementId"] = button.Id });

		Assert.That(App.WaitForTextEqualToElement("GroupFooterCommandStatus", "Command executed"), Is.True);
	}
}
#endif
