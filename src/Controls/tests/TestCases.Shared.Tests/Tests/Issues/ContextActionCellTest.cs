#if TEST_FAILS_ON_WINDOWS && TEST_FAILS_ON_CATALYST // Using ActivateContextMenu internally does a right click and is not working correctly.
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class ContextActionCellTest : _IssuesUITest
{
	public ContextActionCellTest(TestDevice testDevice) : base(testDevice)
	{
	}

	public override string Issue => "Table View ContextActionCell Test";

	[Test]
	[Category(UITestCategories.TableView)]
	public void VerifyContextActionCell()
	{
		App.WaitForElement("Text Cell");
#if IOS
		App.SwipeRightToLeft("Text Cell", swipePercentage: 0.85);
		var screenWidth = ((AppiumApp)App).Driver.Manage().Window.Size.Width;
		App.WaitForElement(() =>
		{
			var action = App.FindElement("Save");
			if (action is null || !action.IsDisplayed())
				return null;

			var bounds = action.GetRect();
			return bounds.Width >= 60 && Math.Abs(bounds.Right - screenWidth) <= 1 ? action : null;
		}, "The Save context action did not fully open.");
#elif ANDROID
		App.LongPress("Text Cell");
#endif
		VerifyScreenshot();
	}
}
#endif