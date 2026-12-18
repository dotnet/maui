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
					var targetId = $"{container}Target";
					var target = App.WaitForElementAndGetRect(targetId);
					Assert.That(target.Width > 0 && target.Height > 0, Is.True,
						$"The {container} tap target must have a nonempty rectangle.");
					if (App is AppiumAndroidApp androidApp)
					{
						var child = App.WaitForElementAndGetRect(container);
						Assert.That(child.Width > 0 && child.Height > 0, Is.True,
							$"The {container} child must have a nonempty rectangle.");
						var tapX = child.CenterX();
						var tapY = child.CenterY();
						Assert.That(target.Contains(tapX, tapY), Is.True,
							$"The {container} child tap point must be inside its parent target.");

						// Use UiAutomator2's native coordinate gesture rather than the prior element/W3C click paths.
						androidApp.Driver.ExecuteScript("mobile: clickGesture", new Dictionary<string, object>
						{
							["x"] = tapX,
							["y"] = tapY,
						});
					}
					else if (Device == TestDevice.Windows)
						App.Tap(targetId);
					else
						App.TapCoordinates(target.CenterX(), target.CenterY());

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