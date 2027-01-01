using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue29261 : _IssuesUITest
{
	public override string Issue => "CarouselViewHandler2 for iOS does not properly bounce back when reaching the end with Loop=false";

	public Issue29261(TestDevice device)
	: base(device)
	{ }

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void VerifyCarouselViewBounceTest()
	{
		App.WaitForElement("carouselview");

		// Use button to navigate to the last position
		App.Tap("goToLastButton");
		WaitForLastItem();

		// Swipe once more past the end — should bounce back to position 2
		App.ScrollRight("carouselview", ScrollStrategy.Gesture, 0.9, 500);
		App.ScrollRight("carouselview", ScrollStrategy.Gesture, 0.9, 500);
		AssertLastPosition();
	}

	void WaitForLastItem()
	{
#if WINDOWS
		App.RetryAssert(() =>
		{
			var carouselRect = App.FindElement("carouselview").GetRect();
			var itemRects = App.FindElements(AppiumQuery.ByName("Last Item")).Select(item => item.GetRect());
			Assert.That(itemRects.Any(rect => rect.Width > 0 && Math.Abs(rect.CenterX() - carouselRect.CenterX()) <= 5),
				Is.True, "The rendered last item should be centered in the carousel.");
			Assert.That(App.FindElement("positionLabel").GetAttribute<string>("Name"),
				Is.EqualTo("CarouselView Position - 2"));
		});
#else
		App.WaitForTextToBePresentInElement("positionLabel", "CarouselView Position - 2");
#endif
	}

	void AssertLastPosition()
	{
#if WINDOWS
		App.RetryAssert(() =>
		{
			var text = App.FindElement("positionLabel").GetAttribute<string>("Name");
			Assert.That(text, Is.EqualTo("CarouselView Position - 2"));
		});
#else
		var text = App.FindElement("positionLabel").GetText();
		Assert.That(text, Is.EqualTo("CarouselView Position - 2"));
#endif
	}
}