#if IOS // Threshold distances here are in points
using NUnit.Framework;
using OpenQA.Selenium.Interactions;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue20039 : _IssuesUITest
{
	public Issue20039(TestDevice device) : base(device) { }

	public override string Issue => "Threshold for SwipeGestureRecognizer doesn't work";

	[Test]
	[Category(UITestCategories.Gestures)]
	public void SwipeHonorsExplicitThreshold()
	{
		App.WaitForElement("Result");

		Drag("ThresholdBox", 0, 100);
		AssertCount("threshold", 0);
		Drag("ThresholdBox", 0, 230);
		AssertCount("threshold", 1);

		App.Tap("ThresholdBox");
		AssertCount("tap", 1);

		Drag("DefaultBox", 0, 70);
		AssertCount("default", 1);
		App.Tap("SetThreshold");
		Drag("DefaultBox", 0, 70);
		AssertCount("default", 1);

		Drag("HorizontalBox", 100, 0);
		AssertCount("horizontal", 0);
		Drag("HorizontalBox", -260, 0);
		AssertCount("horizontal", 1);
		Drag("HorizontalBox", 260, 0);
		AssertCount("horizontal", 2);

		// Rotated 90 degrees: the view's "down" is the screen's "left".
		Drag("RotatedBox", -60, 0);
		AssertCount("rotated", 0);
		Drag("RotatedBox", -130, 0);
		AssertCount("rotated", 1);

		Drag("ScrollChild", -100, 0);
		AssertCount("scroll", 0);
		Drag("ScrollChild", -220, 0);
		AssertCount("scroll", 1);

		QuickDragDown("ThresholdBox", 60);
		AssertCount("threshold", 1);
		App.Tap("ThresholdBox");
		AssertCount("tap", 2);
		AssertCount("threshold", 1);
		Drag("ThresholdBox", 0, 230);
		AssertCount("threshold", 2);

		Drag("PanBox", 0, 40);
		AssertCount("pan", 1);
		AssertCount("panswipe", 0);
		Drag("PanBox", 0, 100);
		AssertCount("pan", 2);
		AssertCount("panswipe", 1);

		App.Tap("SetDirection");
		Drag("DirectionBox", -90, 0);
		AssertCount("direction", 0);
		Drag("DirectionBox", -260, 0);
		AssertCount("direction", 1);
	}

	void QuickDragDown(string element, int distance)
	{
		var rect = App.WaitForElement(element).GetRect();
		var driver = ((AppiumApp)App).Driver;
		var finger = new OpenQA.Selenium.Appium.Interactions.PointerInputDevice(PointerKind.Touch);
		var sequence = new ActionSequence(finger);
		sequence.AddAction(finger.CreatePointerMove(CoordinateOrigin.Viewport, rect.CenterX(), rect.CenterY(), TimeSpan.Zero));
		sequence.AddAction(finger.CreatePointerDown(MouseButton.Left));
		sequence.AddAction(finger.CreatePointerMove(CoordinateOrigin.Viewport, rect.CenterX(), rect.CenterY() + distance, TimeSpan.FromMilliseconds(80)));
		sequence.AddAction(finger.CreatePointerUp(MouseButton.Left));
		driver.PerformActions([sequence]);
	}

	void Drag(string element, int x, int y)
	{
		var rect = App.WaitForElement(element).GetRect();
		var startX = rect.CenterX() - x / 2;
		var startY = element switch
		{
			"ScrollChild" => rect.Y + 50,
			"PanBox" => rect.Y + 5,
			_ => rect.CenterY() - y / 2,
		};
		App.DragCoordinates(startX, startY, startX + x, startY + y);
	}

	void AssertCount(string key, int expected)
	{
		var text = App.WaitForElement("Result").GetText();
		Assert.That(text, Does.Contain($"{key}:{expected}"), text);
	}
}
#endif
