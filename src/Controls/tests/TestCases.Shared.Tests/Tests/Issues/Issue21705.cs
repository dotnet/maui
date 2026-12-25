#if IOS || MACCATALYST
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues
{
	public class Issue21705 : _IssuesUITest
	{
		public override string Issue => "Label LineHeight renders single-line text off center";

		public Issue21705(TestDevice device) : base(device) { }

		[Test]
		[Category(UITestCategories.Label)]
		public void SingleLineTextIsVerticallyCentered()
		{
			App.WaitForElement("LineHeightLabel");
			VerifyScreenshot();
		}
	}
}
#endif
