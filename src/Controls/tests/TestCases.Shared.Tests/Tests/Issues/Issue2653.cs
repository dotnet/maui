#if TEST_FAILS_ON_CATALYST // https://github.com/dotnet/maui/issues/39956
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues
{
	public class Issue2653 : _IssuesUITest
	{
		const string ButtonText = "Insert Box View";
		const string MoveUp = "Move Box View Up";
		const string MoveDown = "Move Box View Down";
		const string BoxViewPresent = "Box View Is Overlapping";
		const string BoxViewTapped = "Box View Tapped";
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
				"The first tap should insert the box over the button's center.");

			TapBoxButtonCenter();

			Assert.That(App.WaitForTextEqualToElement(Result, Success), Is.True,
				"The inserted box should stay behind the button so the second tap can remove it.");

			if (Device == TestDevice.Android)
			{
				App.Tap(ButtonText);
				App.Tap(MoveUp);
				TapBoxButtonCenter();

				Assert.That(App.WaitForTextEqualToElement(Result, BoxViewTapped), Is.True,
					"A deliberately foregrounded box must receive the tap instead of allowing it to fall through.");
				Assert.That(App.FindElement("InsertedBox").IsDisplayed(), Is.True,
					"The deliberately foregrounded box should not be removed by the tap.");

				App.Tap(MoveDown);
				TapBoxButtonCenter();

				Assert.That(App.WaitForTextEqualToElement(Result, Success), Is.True,
					"Moving the box back behind the button should restore the original tap behavior.");
			}

			void TapBoxButtonCenter()
			{
				var bounds = App.WaitForElementAndGetRect(ButtonText);
				var x = bounds.CenterX();
				var y = bounds.CenterY();
				if (Device != TestDevice.Windows)
				{
					var box = App.WaitForElement("InsertedBox");
					Assert.That(() => box.GetRect().Contains(x, y), Is.True.After(5000, 100),
						"The inserted box must be arranged over the button's center before the tap.");
				}

				App.TapElementCoordinates(x, y);
			}
		}
	}
}
#endif