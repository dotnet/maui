#if IOS
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue41103 : Issue41103Tests
{
	public Issue41103(TestDevice testDevice) : base(testDevice)
	{
	}

	public override string Issue => "[iOS] Shell absolute routes into tabs under More lose their navigation stack";
}

public class Issue41103Handler : Issue41103Tests
{
	public Issue41103Handler(TestDevice testDevice) : base(testDevice)
	{
	}

	public override string Issue => "[iOS] Shell handler More tab route preserves its Back stack";
}

public abstract class Issue41103Tests : _IssuesUITest
{
	protected Issue41103Tests(TestDevice testDevice) : base(testDevice)
	{
	}

	[TestCase("AbsoluteRouteToMoreTabButton")]
	[TestCase("RelativeRouteToMoreTabButton")]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void ThreePageRouteIntoMoreTabPreservesBackStack(string routeButton)
	{
		App.WaitForElement(routeButton);
		App.Tap(routeButton);
		App.WaitForElementTillPageNavigationSettled("Third");

		var subAppearingCountBeforeBack = GetCount("SubAppearingCountBeforeBackLabel");
		App.TapBackArrow();
		App.WaitForElementTillPageNavigationSettled("Sub");
		Assert.That(GetCount("SubAppearingLabel"), Is.GreaterThan(subAppearingCountBeforeBack),
			"SubPage.OnAppearing should run when backing out of ThirdPage.");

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
		var text = App.WaitForElement(automationId).GetText()
			?? throw new AssertionException($"No appearance count text for '{automationId}'.");
		var separator = text.LastIndexOf(':', StringComparison.Ordinal);
		var countText = separator >= 0 ? text[(separator + 1)..].Trim() : text;
		Assert.That(int.TryParse(countText, out var count), Is.True, $"Expected a numeric count in '{text}'.");
		return count;
	}
}
#endif
