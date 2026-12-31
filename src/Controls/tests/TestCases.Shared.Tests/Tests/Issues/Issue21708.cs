using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue21708 : _IssuesUITest
{
	public Issue21708(TestDevice device) : base(device) { }

	public override string Issue => "CollectionView.Scrolled event offset isn't correctly reset when items change";

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 3)]
	public void VerifyCollectionViewVerticalOffset()
	{
		App.WaitForElement("Fill");
		App.ScrollDown("CollectionView");
		Assert.That(App.FindElement("Label").GetText(), Is.GreaterThan("0"));
		App.Tap("Empty");
		// The offset label is updated by the asynchronous Scrolled event after the items are cleared.
		Assert.That(App.WaitForTextEqualToElement("Label", "0"), Is.True);
	}
}