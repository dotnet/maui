#if TEST_FAILS_ON_CATALYST // https://github.com/dotnet/maui/issues/39956
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues
{
	public class Issue2858 : _IssuesUITest
	{
		const string Success = "Success";
		const string RedTapped = "Red tapped";
		const string InnerGrid = "InnerGrid";
		const string GreenStrip = "GreenStrip";
		const string Result = "Result";

		public Issue2858(TestDevice testDevice) : base(testDevice)
		{
		}

		public override string Issue => "Transparency Cascading";

		[Test]
		[Category(UITestCategories.Layout)]
		public void CascadeInputTransparentGrids()
		{
			var red = App.WaitForElementAndGetRect(InnerGrid);
			var green = App.WaitForElementAndGetRect(GreenStrip);
			Assert.That(green.CenterY(), Is.LessThan(red.Y), "A green strip must be visible above the red box.");

			App.TapElementCoordinates(red.CenterX(), red.CenterY());
			var redReceivedTap = App.WaitForTextEqualToElement(Result, RedTapped);
			Assert.That(redReceivedTap, Is.True, () =>
				$"The red box should receive the tap instead of the underlying grid; got '{App.FindElement(Result).GetText()}'.");

			App.TapElementCoordinates(green.CenterX(), green.CenterY());
			Assert.That(App.WaitForTextEqualToElement(Result, Success), Is.True,
				"The tap outside the red box should reach the underlying grid.");
		}
	}
}
#endif