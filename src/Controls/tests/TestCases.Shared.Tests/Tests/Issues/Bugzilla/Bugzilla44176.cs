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
			const string Result = "TapResult";
			var tapCount = 0;
			var containers = new[] { "grid", "contentView", "stackLayout" };

			void VerifyTaps(string expectedRecipient)
			{
				foreach (var container in containers)
				{
					var bounds = App.WaitForElement(container, $"Could not find the {container} tap target.").GetRect();
					if (Device == TestDevice.Windows)
						App.ClickCoordinates(bounds.CenterX(), bounds.CenterY());
					else
						App.TapCoordinates(bounds.CenterX(), bounds.CenterY());

					var expected = $"{++tapCount}: {expectedRecipient}";
					Assert.That(App.WaitForTextEqualToElement(Result, expected), Is.True,
						$"Expected '{expected}' after tapping {container}.");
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