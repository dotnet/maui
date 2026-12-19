using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;
internal class Issue20177 : _IssuesUITest
{
	public Issue20177(TestDevice device) : base(device) { }

	public override string Issue => "Shell TitleColor changes the secondary ToolbarItems TextColor";

	[Test]
	[Category(UITestCategories.ToolbarItem)]
	public void ToolBarSecondayItemsShouldNotUseBarTextColor()
	{
		App.WaitForMoreButton();
		App.TapMoreButton();
		// The iOS overflow menu animates open; retry until the settled menu matches the baseline.
		VerifyScreenshot(retryTimeout: TimeSpan.FromSeconds(2));
	}
}