#if TEST_FAILS_ON_CATALYST // https://github.com/dotnet/maui/issues/39956
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues
{
	public class Issue2653 : _IssuesUITest
	{
		const string ButtonText = "Insert Box View";
		const string BoxViewPresent = "Box View Is Overlapping";
		const string Success = "BoxView Not Overlapping";
		const string Result = "OverlapResult";

		public Issue2653(TestDevice testDevice) : base(testDevice)
		{
		}

		public override string Issue => "[UWP] Grid insert z-order on UWP broken in Forms 3";

		[Test]
		[Category(UITestCategories.Layout)]
		public void ZIndexWhenInsertingChildren()
		{
			App.WaitForElement(ButtonText);
			App.Tap(ButtonText);
			Assert.That(App.WaitForTextEqualToElement(Result, BoxViewPresent), Is.True,
				"The first tap should insert the box.");

			var bounds = App.WaitForElementAndGetRect(ButtonText);
			if (Device == TestDevice.Windows)
				App.ClickCoordinates(bounds.CenterX(), bounds.CenterY());
			else
				App.TapCoordinates(bounds.CenterX(), bounds.CenterY());

			Assert.That(App.WaitForTextEqualToElement(Result, Success), Is.True,
				"The inserted box should stay behind the button so the second tap can remove it.");
		}
	}
}
#endif