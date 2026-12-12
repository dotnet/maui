#if TEST_FAILS_ON_WINDOWS // On Windows AutomationId is not working for Stacklayout, Hence we measure the layout height here so we can't use the inner elements AutomationId. More Information:https://github.com/dotnet/maui/issues/4715
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue12429 : _IssuesUITest
{
	public Issue12429(TestDevice testDevice) : base(testDevice)
	{

	}

#if ANDROID // AutomationId not works iOS and Catalyst, hence using the text of the element.
	const string SmallFlyoutItem = "SmallFlyoutItem";
#else
    const string SmallFlyoutItem="I'm set to specific height: ";
#endif

#if ANDROID || IOS // Rect value measurements from Appium vary across platforms; these values ensure consistent behavior
	double SmallFlyoutItemValue = 35d;
	double SizeToModifyBy = 20d;
#elif MACCATALYST
    double SmallFlyoutItemValue=28d;
    double SizeToModifyBy=15d;
#endif
	const string ResizeMe = "Default Flyout Item. Height is 44 on iOS and UWP. Height is 50 on Android)";



	public override string Issue => "[Bug] Shell flyout items have a minimum height";
	protected override bool ResetAfterEachTest => true;

	public override void TestSetup()
	{
		base.TestSetup();
		App.WaitForElement("PageLoaded");
		App.ShowFlyout();
	}

	[Test]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void FlyoutItemSizesToExplicitHeight()
	{
		var height = App.WaitForElementAndGetRect(SmallFlyoutItem).Height;
		Assert.That(height, Is.EqualTo(SmallFlyoutItemValue).Within(1));
	}

	[Test]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void FlyoutItemHeightAndWidthIncreaseAndDecreaseCorrectly()
	{
		var initialY = App.WaitForElementAndGetRect(ResizeMe).Y;

		TapResizeButton("ResizeFlyoutItem");
		WaitForFlyoutItemY(initialY + SizeToModifyBy);

		TapResizeButton("ResizeFlyoutItemDown");
		WaitForFlyoutItemY(initialY);

		TapResizeButton("ResizeFlyoutItemDown");
		WaitForFlyoutItemY(initialY - SizeToModifyBy);
	}

	void TapResizeButton(string automationId)
	{
		if (Device is TestDevice.iOS && UseDirectLaunch)
			App.TapElement(automationId);
		else
			App.Tap(automationId);
	}

	void WaitForFlyoutItemY(double expectedY)
	{
		UtilExtensions.RetryAssert(App, () =>
			Assert.That(App.WaitForElement(ResizeMe).GetRect().Y, Is.EqualTo(expectedY).Within(1)));
	}
}
#endif
