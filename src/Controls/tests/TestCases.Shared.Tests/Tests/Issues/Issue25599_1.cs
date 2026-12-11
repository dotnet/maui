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
		App.TapTab("Settings");
		App.WaitForElement("PushButton");
		// Record any initial section proposal so the assertion measures only the active tap.
		var previous = App.WaitForElement("ReselectionProposal").GetText()
			?? throw new AssertionException("The reselection proposal label did not expose text.");
		int previousCount = previous == "Not triggered" ? 0 : int.Parse(previous.Split(':')[0]);
		App.Tap("PushButton");
		App.WaitForElement("SecondReselectionDetail");
		App.TapTab("Settings");
		App.WaitForElement("PushButton");
		App.WaitForNoElement("FirstReselectionDetail");
		App.WaitForNoElement("SecondReselectionDetail");
		Assert.That(App.WaitForElement("ReselectionProposal").GetText(),
			Is.EqualTo($"{previousCount + 1}: //SettingsPage/FirstReselectionRoute/SecondReselectionRoute -> //SettingsPage"));
		Assert.That(App.WaitForElement("ReselectionResult").GetText(), Is.EqualTo("1: PopToRoot, stack 1"));
	}
}