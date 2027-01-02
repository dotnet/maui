using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue30535 : _IssuesUITest
{
	public override string Issue => "[Windows] RefreshView IsRefreshing property not working while binding";

	public Issue30535(TestDevice device) : base(device)
	{
	}

	[Test]
	[Category(UITestCategories.RefreshView)]
	public void RefreshViewSetIsRefreshingValueinNewPageAndVerifyStatus()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("SetIsRefreshingTrue");
		App.Tap("SetIsRefreshingTrue");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		Assert.That(App.WaitForElement("IsRefreshingLabel").GetText(), Is.EqualTo("IsRefreshing: True"));
#if IOS
		// UIRefreshControl rotates its spinner continuously, so captures differ slightly in the spinner's pose.
		VerifyScreenshot(tolerance: 1.0, retryTimeout: TimeSpan.FromSeconds(2));
#else
		VerifyScreenshot();
#endif
	}
}
