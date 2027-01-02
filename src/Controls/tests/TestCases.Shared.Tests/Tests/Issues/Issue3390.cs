using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues
{
	public class Issue3390 : _IssuesUITest
	{
		public Issue3390(TestDevice testDevice) : base(testDevice)
		{
		}

		public override string Issue => "Crash or incorrect behavior with corner radius 5";

		[Test]
		[Category(UITestCategories.Button)]
		public void Issue3390Test()
		{
			App.WaitForElement("TestButton");
			App.Tap("TestButton");
			// The page updates the text 200 ms after the command starts.
			Assert.That(App.WaitForTextEqualToElement("TestButton", "Success"), Is.True);
		}

		void WaitForSuccess()
		{
#if WINDOWS
			Assert.That(App.WaitForTextToBePresentInElement("TestButton", "Success"), Is.True);
#endif
		}
	}
}