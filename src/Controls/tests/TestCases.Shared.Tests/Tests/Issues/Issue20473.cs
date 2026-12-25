#if IOS //Swipe down dismissal only applies to iOS
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue20473 : _IssuesUITest
{
	public Issue20473(TestDevice device) : base(device) { }

	public override string Issue => "PageSheet swipe dismissal does not notify the modal page delegate";

	[Test]
	[Category(UITestCategories.Navigation)]
	public void SwipingPageSheetNotifiesOriginalDelegateAndClearsModalStack()
	{
		App.WaitForElement("Issue20473OpenSheet");
		App.Tap("Issue20473OpenSheet");

		var sheetContent = App.WaitForElement("Issue20473SheetContent").GetRect();
		App.DragCoordinates(
			sheetContent.CenterX(), sheetContent.CenterY(),
			sheetContent.CenterX(), sheetContent.CenterY() + 500);

		App.RetryAssert(() =>
		{
			var status = App.WaitForElement("Issue20473Status").GetText();
			Assert.That(status, Is.EqualTo("DidDismiss: 1; ModalStack: 0"));
		});
	}
}
#endif
