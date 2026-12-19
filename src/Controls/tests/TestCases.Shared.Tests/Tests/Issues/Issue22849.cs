#if WINDOWS
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue22849 : _IssuesUITest
{
	public Issue22849(TestDevice device) : base(device) { }

	public override string Issue => "CollectionView group footer button executes its command";

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 5)]
	public void ClickingGroupFooterButtonExecutesCommand()
	{
		this.IgnoreOnWindowsCV2("Regression test for the legacy Windows CollectionView handler.");

		Assert.That(App.WaitForElement("GroupFooterCommandStatus").GetText(), Is.EqualTo("Not executed"));

		// Exercise pointer hit testing rather than invoking the button through automation.
		var button = App.WaitForElementAndGetRect("GroupFooterButton");
		App.ClickCoordinates(button.CenterX(), button.CenterY());

		Assert.That(App.WaitForTextToBePresentInElement("GroupFooterCommandStatus", "Command executed"), Is.True);
	}
}
#endif
