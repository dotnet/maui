using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue25599_1 : _IssuesUITest
{
	public Issue25599_1(TestDevice testDevice) : base(testDevice)
	{
	}
	public override string Issue => "Shell Navigating event shows identical Current and Target on tab click";

	[Test]
	[ShardedTestCategory(UITestCategories.Shell, shard: 1)]
	public void VerifyNavigatingEventOnTabReselection()
	{
		App.WaitForElement("ReselectionHome");
		App.WaitForElementTillPageNavigationSettled("ReselectionSettingsTab");
		App.Tap("ReselectionSettingsTab");
		App.WaitForElement("PushButton", timeoutMessage: "Selecting Settings should show its root page.");
		App.Tap("PushButton");
		App.WaitForElement("SecondReselectionDetail", timeoutMessage: "Pushing detail pages should show the second detail.");
		App.WaitForElementTillPageNavigationSettled("ReselectionSettingsTab");
		App.Tap("ReselectionSettingsTab");
		App.WaitForElement("PushButton", timeoutMessage: "Reselecting Settings should return to its root page.");
		Assert.That(App.WaitForTextEqualToElement("ReselectionProposal",
			"1: //SettingsPage/FirstReselectionRoute/SecondReselectionRoute -> //SettingsPage"),
			Is.True, "The active Settings tap should propose one navigation from the deepest page to its root.");
		Assert.That(App.WaitForTextEqualToElement("ReselectionResult", "1: PopToRoot, stack 1"),
			Is.True, "Reselecting Settings should report exactly one pop to root and leave only the root on its stack.");
	}
}