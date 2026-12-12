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
		TapAction("GoToLastItemButton");
		App.WaitForElement("5");

		TapAction("ReloadItemsButton");
		App.WaitForElement("5last");
	}

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void LatestPositionWinsBeforeNewItemsAreLaidOut()
	{
		TapAction("SelectTwiceButton");

		App.WaitForElement("Latest 3");
	}

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void AppliesPositionSelectedDuringItemsSourceReset()
	{
		TapAction("GoToLastItemButton");
		App.WaitForElement("5");

		TapAction("SelectDuringResetButton");
		App.WaitForElement("Reset 3");
	}

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void LatestCurrentItemWinsOverDeferredPosition()
	{
		TapAction("SelectPositionThenItemButton");

		App.WaitForElement("Item 3");
		Assert.That(App.WaitForTextToBePresentInElement("StatusLabel", "Position:2 CurrentItem:Item 3"), Is.True);
	}

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void ReloadAtZeroKeepsNearestWraparound()
	{
		TapAction("ReloadAtZeroButton");
		App.WaitForElement("Wrap 1");

		TapAction("ScrollToLastButton");
		App.WaitForElement("Wrap 5");
		Assert.That(App.WaitForTextToBePresentInElement("DirectionLabel", "Backward"), Is.True);
	}

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void ExplicitItemJumpSupersedesDeferredPosition()
	{
		TapAction("ReloadAndJumpButton");

		App.WaitForElement("Jump 3");
		Assert.That(App.WaitForTextToBePresentInElement("StatusLabel", "Position:2 CurrentItem:Jump 3"), Is.True);
	}

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void ExplicitIndexJumpSurvivesRendererPositionUpdate()
	{
		TapAction("ReloadAndJumpToIndexButton");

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
		TapAction("SelectDuringLayoutButton");

		App.WaitForElement("Native 2");
		Assert.That(App.WaitForTextToBePresentInElement("StatusLabel", "Position:1 CurrentItem:Native 2"), Is.True);
	}

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void PreservesCurrentItemSelectedWhileRemovingCurrentItem() => AssertSelectionSurvivesRemoval("RemoveAndSelectButton");

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void PreservesPositionSelectedWhileRemovingCurrentItem() => AssertSelectionSurvivesRemoval("RemoveAndSetPositionButton");

	void AssertSelectionSurvivesRemoval(string automationId)
	{
		TapAction("SelectMiddleItemButton");
		Assert.That(App.WaitForTextToBePresentInElement("StatusLabel", "Position:2 CurrentItem:C"), Is.True);

		TapAction(automationId);

		App.WaitForElement("Removal processed");
		Assert.That(App.WaitForTextToBePresentInElement("StatusLabel", "Position:3 CurrentItem:E"), Is.True);
		var itemBounds = App.WaitForElement("E").GetRect();
		var carouselBounds = App.WaitForElement("IssueCarousel").GetRect();
		Assert.That(itemBounds.X + itemBounds.Width / 2, Is.EqualTo(carouselBounds.X + carouselBounds.Width / 2).Within(2));
	}

	void TapAction(string automationId)
	{
		const string actionsId = "Issue24499Actions";
		App.WaitForElement(actionsId);

		// Each test starts at the top and requests its actions in page order.
		for (int swipe = 0; swipe <= 12; swipe++)
		{
			if (App.FindElements(automationId).FirstOrDefault() is { } action)
			{
				var bounds = action.GetRect();
				var panelBounds = App.WaitForElement(actionsId).GetRect();
				if (bounds.Height > 0 && panelBounds.Contains(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2))
				{
					App.Tap(automationId);
					return;
				}
			}

			if (swipe < 12)
				App.ScrollDown(actionsId, swipePercentage: 0.65);
		}

		Assert.Fail($"Action '{automationId}' did not scroll into view.");
	}
}
#endif
