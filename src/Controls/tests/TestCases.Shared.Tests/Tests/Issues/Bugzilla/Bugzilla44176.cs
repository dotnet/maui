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
					var parent = App.WaitForElementAndGetRect($"{container}Target");
					var child = App.WaitForElementAndGetRect(container);
					var x = parent.CenterX();
					var y = parent.CenterY();
					Assert.That(child.Contains(x, y), Is.True,
						$"The {container} child must cover its parent's tap point.");
					App.TapCoordinates(x, y);

					var expected = $"{++tapCount}: {expectedRecipient}";
					var reachedExpected = App.WaitForTextEqualToElement(Result, expected);
					Assert.That(reachedExpected, Is.True, () =>
						$"Expected '{expected}' after tapping {container}; got '{App.FindElement(Result).GetText()}'.");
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