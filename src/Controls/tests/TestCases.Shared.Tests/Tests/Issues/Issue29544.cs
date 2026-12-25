using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue29544 : _IssuesUITest
{
	public override string Issue =>
		"PreviousItem and PreviousPosition not updating correctly on ScrollTo or Position set";

	public Issue29544(TestDevice device) : base(device) { }

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void PreviousPositionUpdatesCorrectlyOnScrollTo()
	{
		if (App is AppiumIOSApp iosApp && HelperExtensions.IsIOS26OrHigher(iosApp))
		{
			Assert.Ignore("Ignored due to a bug issue in iOS 26"); // Issue Link: https://github.com/dotnet/maui/issues/34965
		}
		App.WaitForElement("ScrollTo3Button");
		App.Tap("ScrollTo3Button");

		WaitForScrollToPosition(3);

		var previousPositionText = App.FindElement("PreviousPositionLabel").GetText();
		Assert.That(previousPositionText, Does.Contain("0"),
			"After scrolling from position 0 to 3, PreviousPosition should be 0");

		var previousItemText = App.FindElement("PreviousItemLabel").GetText();
		Assert.That(previousItemText, Does.Contain("Item 1"),
			"After scrolling from position 0 to 3, PreviousItem should be 'Item 1'");

		App.Tap("ScrollTo1Button");

		WaitForScrollToPosition(1);

		var secondPreviousPosition = App.FindElement("PreviousPositionLabel").GetText();
		Assert.That(secondPreviousPosition, Does.Contain("3"),
			"After scrolling from position 3 to 1, PreviousPosition should be 3");

		var secondPreviousItem = App.FindElement("PreviousItemLabel").GetText();
		Assert.That(secondPreviousItem, Does.Contain("Item 4"),
			"After scrolling from position 3 to 1, PreviousItem should be 'Item 4'");
	}

	void WaitForScrollToPosition(int position)
	{
#if WINDOWS
		var itemQuery = AppiumQuery.ByName($"Item {position + 1}");
		bool wasCentered = false;
#endif
		App.RetryAssert(() =>
		{
#if WINDOWS
			// The requested position and even a centered item can be observed before
			// the native animation's final position update.
			bool wasPreviouslyCentered = wasCentered;
			wasCentered = false;
			var label = App.FindElement("CurrentPositionLabel");
			var center = App.FindElement("CarouselView").GetRect().CenterX();
			wasCentered = label.GetAttribute<string>("Name") == $"Current Position: {position}" &&
				App.FindElements(itemQuery).Select(item => item.GetRect())
					.Any(rect => rect.Width > 0 && Math.Abs(rect.CenterX() - center) <= 1);
			Assert.That(wasPreviouslyCentered && wasCentered, Is.True, $"CarouselView should settle at position {position} after ScrollTo.");
#else
			Assert.That(App.FindElement("CurrentPositionLabel").GetText(), Does.Contain(position.ToString()));
#endif
		});
	}

	[Test]
	[Category(UITestCategories.CarouselView)]
	public void PreviousPositionUpdatesCorrectlyOnSetPosition()
	{
		App.WaitForElement("SetPosition0Button");
		App.Tap("SetPosition0Button");

		App.RetryAssert(() =>
		{
			var pos = App.FindElement("CurrentPositionLabel").GetText();
			Assert.That(pos, Does.Contain("0"), "CarouselView should be at position 0");
		});

		App.Tap("SetPosition3Button");

		App.RetryAssert(() =>
		{
			var currentPos = App.FindElement("CurrentPositionLabel").GetText();
			Assert.That(currentPos, Does.Contain("3"),
				"CarouselView should reach position 3 after setting Position = 3");
		});

		var previousPositionText = App.FindElement("PreviousPositionLabel").GetText();
		Assert.That(previousPositionText, Does.Contain("0"),
			"After setting Position from 0 to 3, PreviousPosition should be 0");

		var previousItemText = App.FindElement("PreviousItemLabel").GetText();
		Assert.That(previousItemText, Does.Contain("Item 1"),
			"After setting Position from 0 to 3, PreviousItem should be 'Item 1'");
	}
}
