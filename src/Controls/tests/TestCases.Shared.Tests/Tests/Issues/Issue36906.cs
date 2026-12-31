#if ANDROID
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues
{
	public class Issue36906 : _IssuesUITest
	{
		public Issue36906(TestDevice device) : base(device)
		{
		}

		public override string Issue => "[Android] Button icons crash with \"Canvas: trying to use a recycled bitmap\" after Glide clears the request";

		[Test]
		[Category(UITestCategories.Button)]
		public void ButtonIconDoesNotCrashAfterGlideClearsTheRequest()
		{
			App.WaitForElement("GlyphButton");
			App.Tap("ClearGlideButton");

			var result = App.WaitForElement("ResultLabel");
			App.WaitForTextToBePresentInElement("ResultLabel", "Drawn");
			Assert.That(result.GetText(), Is.EqualTo("Drawn"));
		}
	}
}
#endif
