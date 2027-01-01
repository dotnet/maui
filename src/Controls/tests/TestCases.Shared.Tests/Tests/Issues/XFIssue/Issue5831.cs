using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue5831 : _IssuesUITest
{
	const string flyoutMainTitle = "Main";
	const string flyoutOtherTitle = "Other Page";
	public Issue5831(TestDevice testDevice) : base(testDevice)
	{
	}

	public override string Issue => "Navigating away from CollectionView and coming back leaves weird old items";

	[Test]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void CollectionViewRenderingWhenLeavingAndReturningViaFlyout()
	{
		TapFlyoutItem(flyoutOtherTitle);
		App.WaitForElementTillPageNavigationSettled("Label");
		TapFlyoutItem(flyoutMainTitle);
		App.WaitForElement("Baboon");
		App.WaitForElement("Capuchin Monkey");
		App.WaitForElement("Blue Monkey");
		App.WaitForElement("Squirrel Monkey");
		App.WaitForElement("Golden Lion Tamarin");
		App.WaitForElement("Howler Monkey");
		App.WaitForElement("Japanese Macaque");
	}

	void TapFlyoutItem(string title)
	{
#if IOS
		App.TapShellFlyoutIcon();

		// XCTest can fail to rebind the flyout row it just found, and WebDriverAgent then reports success
		// without tapping. Tap the row's current position so no cached element is needed.
		var bounds = App.WaitForElementAndGetRect(AppiumQuery.ByXPath($"//XCUIElementTypeButton[@name='{title}']"));
		App.TapCoordinates(bounds.CenterX(), bounds.CenterY());
#else
		App.TapInShellFlyout(title);
#endif
	}
}
