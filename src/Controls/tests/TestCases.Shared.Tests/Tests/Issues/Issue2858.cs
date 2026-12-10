#if TEST_FAILS_ON_CATALYST // https://github.com/dotnet/maui/issues/39956
using System;
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues
{
	public class Issue2858 : _IssuesUITest
	{
		const string Success = "Success";
		const string InnerGrid = "InnerGrid";
		const string OuterGrid = "OuterGrid";
		const string Result = "Result";

		public Issue2858(TestDevice testDevice) : base(testDevice)
		{
		}

		public override string Issue => "Transparency Cascading";

		[Test]
		[Category(UITestCategories.Layout)]
		public void CascadeInputTransparentGrids()
		{
			void TapAt(float x, float y)
			{
				if (Device == TestDevice.Windows)
					App.ClickCoordinates(x, y);
				else
					App.TapCoordinates(x, y);
			}

			var red = App.WaitForElement(InnerGrid).GetRect();
			var green = App.WaitForElement(OuterGrid).GetRect();
			Assert.That(red.Y, Is.GreaterThan(green.Y), "A green strip must be visible above the red box.");

			TapAt(red.CenterX(), red.CenterY());
			Assert.That(App.WaitForTextEqualToElement(Result, Success, timeout: TimeSpan.FromSeconds(1)), Is.False,
				"The red-box tap should not register, even if the gesture is dispatched after the tap returns.");
			Assert.That(App.WaitForElement(Result).GetText(), Is.EqualTo("Running..."),
				"The red box should block the tap from reaching the underlying grid.");

			TapAt(red.CenterX(), (green.Y + red.Y) / 2f);
			Assert.That(App.WaitForTextEqualToElement(Result, Success), Is.True,
				"The tap outside the red box should reach the underlying grid.");
		}
	}
}
#endif