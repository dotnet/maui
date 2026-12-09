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

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void LatestCurrentItemWinsOverDeferredPosition()
	{
		App.WaitForElement("SelectPositionThenItemButton");
		App.Tap("SelectPositionThenItemButton");

		App.WaitForElement("Item 3");
		Assert.That(App.WaitForTextToBePresentInElement("StatusLabel", "Position:2 CurrentItem:Item 3"), Is.True);
	}

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void ReloadAtZeroKeepsNearestWraparound()
	{
		App.WaitForElement("ReloadAtZeroButton");
		App.Tap("ReloadAtZeroButton");
		App.WaitForElement("Wrap 1");

		App.Tap("ScrollToLastButton");
		App.WaitForElement("Wrap 5");
		Assert.That(App.WaitForTextToBePresentInElement("DirectionLabel", "Backward"), Is.True);
	}

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void ExplicitItemJumpSupersedesDeferredPosition()
	{
		App.WaitForElement("ReloadAndJumpButton");
		App.Tap("ReloadAndJumpButton");

		App.WaitForElement("Jump 3");
		Assert.That(App.WaitForTextToBePresentInElement("StatusLabel", "Position:2 CurrentItem:Jump 3"), Is.True);
	}

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void ExplicitIndexJumpSurvivesRendererPositionUpdate()
	{
		App.WaitForElement("ReloadAndJumpToIndexButton");
		App.Tap("ReloadAndJumpToIndexButton");

		App.WaitForElement("Index 3");
		Assert.That(App.WaitForTextToBePresentInElement("StatusLabel", "Position:2 CurrentItem:Index 3"), Is.True);
		var itemBounds = App.WaitForElement("Index 3").GetRect();
		var carouselBounds = App.WaitForElement("IssueCarousel").GetRect();
		Assert.That(itemBounds.X + itemBounds.Width / 2, Is.EqualTo(carouselBounds.X + carouselBounds.Width / 2).Within(2));
	}

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void ApplicationPositionSelectedDuringNativeUpdateSupersedesPendingJump()
	{
		App.WaitForElement("SelectDuringLayoutButton");
		App.Tap("SelectDuringLayoutButton");

		App.WaitForElement("Native 2");
		Assert.That(App.WaitForTextToBePresentInElement("StatusLabel", "Position:1 CurrentItem:Native 2"), Is.True);
	}
}
#endif
