#if TEST_FAILS_ON_CATALYST // https://github.com/dotnet/maui/issues/39956
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues
{
	public class Bugzilla44176 : _IssuesUITest
	{
		public Bugzilla44176(TestDevice testDevice) : base(testDevice)
		{
		}

		public override string Issue => "InputTransparent fails if BackgroundColor not explicitly set on Android";

		[Test]
		[Category(UITestCategories.Layout)]
		public void Bugzilla44176Test()
		{
			var tapCount = 0;
			var containers = new[] { "grid", "contentView", "stackLayout" };

			void VerifyTaps(string expectedRecipient)
			{
				foreach (var container in containers)
				{
					var bounds = App.WaitForElement(container).GetRect();
					App.TapCoordinates(bounds.CenterX(), bounds.CenterY());
					App.WaitForElement($"{++tapCount}: {expectedRecipient}");
				}
			}

			VerifyTaps("Parent");

			App.WaitForElement("color");
			App.Tap("color");

			VerifyTaps("Parent");

			App.WaitForElement("nontransparent");
			App.Tap("nontransparent");

			VerifyTaps("Child");

			App.WaitForElement("color");
			App.Tap("color");

			VerifyTaps("Child");
		}
	}
}
#endif