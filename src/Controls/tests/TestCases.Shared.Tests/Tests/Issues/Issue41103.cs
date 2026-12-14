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

	protected override bool ResetAfterEachTest => true;

	// NavigateToGallery skips the home-page readiness check when direct launch is enabled.
	protected override string? StartupTest => null;

	protected override void TryToResetTestState() =>
		App.NavigateToGallery(Issue, "AbsoluteRouteToMoreTabButton");

	[TestCase("AbsoluteRouteToMoreTabButton")]
	[TestCase("RelativeRouteToMoreTabButton")]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void ThreePageRouteIntoMoreTabPreservesBackStack(string routeButton)
	{
		App.WaitForElement(routeButton, $"The Issue41103 home page did not show '{routeButton}'.");
		App.Tap(routeButton);

		var subAppearingCountBeforeBack = GetCount("SubAppearingCountBeforeBackLabel", "Third");
		TapNativeBack("Third");
		Assert.That(GetCount("SubAppearingLabel", "Sub"), Is.GreaterThan(subAppearingCountBeforeBack),
			"SubPage.OnAppearing should run when backing out of ThirdPage.");

		var detailAppearingCountBeforeBack = GetCount("DetailAppearingCountBeforeBackLabel");
		TapNativeBack("Sub");
		Assert.That(GetCount("DetailAppearingLabel", "Detail"), Is.GreaterThan(detailAppearingCountBeforeBack),
			"DetailPage.OnAppearing should run when backing out of SubPage.");

		var tab6AppearingCountBeforeBack = GetCount("Tab6AppearingCountBeforeBackLabel");
		TapNativeBack("Detail");
		Assert.That(GetCount("Tab6AppearingLabel", "Tab 6"), Is.GreaterThan(tab6AppearingCountBeforeBack),
			"Tab6Page.OnAppearing should run when backing out of DetailPage.");
	}

	static string NavigationBar(string title) =>
		$"//XCUIElementTypeNavigationBar[@name='{title}' or .//XCUIElementTypeStaticText[@name='{title}' or @label='{title}']]";

	void TapNativeBack(string title) =>
		App.WaitForElement(AppiumQuery.ByXPath($"({NavigationBar(title)}//XCUIElementTypeButton)[1]"),
			$"The native navigation bar for '{title}' did not expose a Back button.").Tap();

	int GetCount(string automationId, string? title = null)
	{
		var element = App.WaitForElement(automationId, $"The page did not show '{automationId}'.");
		if (title is not null)
			App.WaitForElement(AppiumQuery.ByXPath(NavigationBar(title)), $"The native navigation bar did not show '{title}'.");

		var text = element.GetText()
			?? throw new AssertionException($"No appearance count text for '{automationId}'.");
		var separator = text.LastIndexOf(':', StringComparison.Ordinal);
		var countText = separator >= 0 ? text[(separator + 1)..].Trim() : text;
		Assert.That(int.TryParse(countText, out var count), Is.True, $"Expected a numeric count in '{text}'.");
		return count;
	}
}
#endif
