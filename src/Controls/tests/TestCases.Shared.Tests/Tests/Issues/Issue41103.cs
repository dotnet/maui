#if IOS
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue41103 : _IssuesUITest
{
	public Issue41103(TestDevice testDevice) : base(testDevice)
	{
	}

	public override string Issue => "[iOS] Shell absolute routes into tabs under More lose their navigation stack";

	[Test]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void AbsoluteRouteIntoMoreTabAppliesPageTitles()
	{
		App.WaitForElement("AbsoluteRouteToMoreTabButton");
		App.Tap("AbsoluteRouteToMoreTabButton");
		App.WaitForElementTillPageNavigationSettled("Sub");
		App.WaitForElement("SubAppearingLabel");

		App.TapBackArrow();
		App.WaitForElementTillPageNavigationSettled("Detail");
		App.WaitForElement("DetailAppearingLabel");

		App.TapBackArrow();
		App.WaitForElementTillPageNavigationSettled("Tab 6");
		App.WaitForElement("Tab6AppearingLabel");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void RelativeRouteIntoMoreTabCallsAppearingWhenBackingOut()
	{
		App.WaitForElement("RelativeRouteToMoreTabButton");
		App.Tap("RelativeRouteToMoreTabButton");
		App.WaitForElementTillPageNavigationSettled("Sub");

		var detailAppearingCountBeforeBack = GetCount("DetailAppearingCountBeforeBackLabel");
		App.TapBackArrow();
		App.WaitForElementTillPageNavigationSettled("Detail");
		Assert.That(GetCount("DetailAppearingLabel"), Is.GreaterThan(detailAppearingCountBeforeBack),
			"DetailPage.OnAppearing should run when backing out of SubPage.");

		var tab6AppearingCountBeforeBack = GetCount("Tab6AppearingCountBeforeBackLabel");
		App.TapBackArrow();
		App.WaitForElementTillPageNavigationSettled("Tab 6");
		Assert.That(GetCount("Tab6AppearingLabel"), Is.GreaterThan(tab6AppearingCountBeforeBack),
			"Tab6Page.OnAppearing should run when backing out of DetailPage.");
	}

	int GetCount(string automationId)
	{
		var text = App.WaitForElement(automationId).GetText();
		var separator = text.LastIndexOf(':');
		var countText = separator >= 0 ? text[(separator + 1)..].Trim() : text;
		Assert.That(int.TryParse(countText, out var count), Is.True, $"Expected a numeric count in '{text}'.");
		return count;
	}
}
#endif
