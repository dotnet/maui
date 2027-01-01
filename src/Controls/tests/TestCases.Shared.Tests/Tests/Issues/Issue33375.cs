using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues
{
	public class Issue33375 : _IssuesUITest
	{
		public Issue33375(TestDevice testDevice) : base(testDevice)
		{
		}

		public override string Issue => "SwipeGestureRecognizer triggers while scrolling CollectionView horizontally on iOS";

		[Test]
		[Category(UITestCategories.Gestures)]
		public void SwipeGestureRecognizerShouldNotTriggerWhenScrollingCollectionView()
		{
			App.WaitForElement("TestCollectionView");
			var statusLabel = App.WaitForElement("StatusLabel");
			Assert.That(statusLabel.GetText(), Is.EqualTo("No swipe detected"));
			// Scroll right in the CollectionView
			ScrollCollectionView(scrollRight: true);

			App.WaitForElement("StatusLabel");
			statusLabel = App.FindElement("StatusLabel");
			Assert.That(statusLabel.GetText(), Is.EqualTo("No swipe detected"),
				"SwipeGestureRecognizer should not trigger when scrolling CollectionView");

			// Scroll back left to original position
			ScrollCollectionView(scrollRight: false);

			App.WaitForElement("StatusLabel");
			statusLabel = App.FindElement("StatusLabel");
			Assert.That(statusLabel.GetText(), Is.EqualTo("No swipe detected"),
				"SwipeGestureRecognizer should not trigger when scrolling back");
		}

		void ScrollCollectionView(bool scrollRight)
		{
#if WINDOWS
			if (scrollRight)
				App.ScrollRight("TestCollectionView", ScrollStrategy.Gesture, swipePercentage: 0.5, swipeSpeed: 250);
			else
				App.ScrollLeft("TestCollectionView", ScrollStrategy.Gesture, swipePercentage: 0.5, swipeSpeed: 250);
#else
			var rect = App.WaitForElement("TestCollectionView").GetRect();
			App.DragCoordinates(
				scrollRight ? rect.CenterX() : rect.X + 50,
				rect.CenterY(),
				scrollRight ? rect.X + 50 : rect.CenterX(),
				rect.CenterY());
#endif
		}
	}
}
