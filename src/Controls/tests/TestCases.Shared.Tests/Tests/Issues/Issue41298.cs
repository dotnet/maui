using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue41298 : _IssuesUITest
{
	public Issue41298(TestDevice device)
		: base(device)
	{
	}

	public override string Issue => "Empty image sources report a loading failure on Android";

	[Test]
	[Category(UITestCategories.Image)]
	public void EmptyImageSourcesReportSuccessfulCompletion()
	{
		App.WaitForElement("FileImageSourceEvents");
		App.WaitForElement("UriImageSourceEvents");
		App.WaitForElement("StreamImageSourceEvents");

		App.RetryAssert(() =>
		{
			AssertSuccessfulLoads("FileImageSourceEvents");
			AssertSuccessfulLoads("UriImageSourceEvents");
			AssertSuccessfulLoads("StreamImageSourceEvents");
		});
	}

	void AssertSuccessfulLoads(string automationId)
	{
		Assert.That(
			App.FindElement(automationId).GetText(),
			Does.Match(@"^(?:Started,Completed\(True\),)*Started,Completed\(True\)$"));
	}
}
