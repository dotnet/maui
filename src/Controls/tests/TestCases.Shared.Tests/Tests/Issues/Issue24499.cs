#if TEST_FAILS_ON_CATALYST && TEST_FAILS_ON_IOS && TEST_FAILS_ON_WINDOWS // Exercises the Android CarouselView handler only.
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue24499 : _IssuesUITest
{
	public Issue24499(TestDevice device) : base(device) { }

	protected override bool ResetAfterEachTest => true;

	public override string Issue => "CarouselView loses its position after replacing ItemsSource";

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void RestoresPositionImmediatelyAfterReplacingItemsSource()
	{
		App.WaitForElement("GoToLastItemButton");
		App.Tap("GoToLastItemButton");
		App.WaitForElement("5");

		App.Tap("ReloadItemsButton");
		App.WaitForElement("5last");
	}

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void LatestPositionWinsBeforeNewItemsAreLaidOut()
	{
		App.WaitForElement("SelectTwiceButton");
		App.Tap("SelectTwiceButton");

		App.WaitForElement("Latest 3");
	}

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void AppliesPositionSelectedDuringItemsSourceReset()
	{
		App.WaitForElement("GoToLastItemButton");
		App.Tap("GoToLastItemButton");
		App.WaitForElement("5");

		App.Tap("SelectDuringResetButton");
		App.WaitForElement("Reset 3");
	}
}
#endif
