using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue19219 : _IssuesUITest
{
	public override string Issue => "[Android, iOS, macOS] Shell SearchHandler Command Not Executed on Item Selection";

	public Issue19219(TestDevice device) : base(device)
	{
	}

	[Test]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void ShouldExecuteCommandWhenTappingShellSearchItem()
	{
		App.WaitForElement("SearchHandlerLabel");
		var searchHandler = App.GetShellSearchHandler();
		searchHandler.Tap();
		searchHandler.SendKeys("Los Angeles");
		if (Device is TestDevice.iOS && UseDirectLaunch)
			App.TapElement("Los Angeles");
		else if (Device is TestDevice.Android)
			App.TapFirstSearchResult(this, searchHandler, "Los Angeles");
		else
			App.Tap("Los Angeles");

		Assert.That(App.WaitForTextEqualToElement("SearchHandlerLabel",
			"SearchHandler Command Executed when tap on item"), Is.True);
	}
}
