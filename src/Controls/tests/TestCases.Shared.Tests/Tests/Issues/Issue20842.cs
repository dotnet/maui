using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues
{
	public class Issue20842 : _IssuesUITest
	{
		const string scrollUpButton = "ScrollUpButton";
		const string scrollDownButton = "ScrollDownButton";

		public Issue20842(TestDevice device) : base(device)
		{
		}

		public override string Issue => "Verify data templates in CollectionView virtualize correctly";

		[Test]
		[ShardedTestCategory(UITestCategories.CollectionView, shard: 5)]
		public void VerifyCollectionViewItemsAfterScrolling()
		{
			App.WaitForElement(scrollUpButton);
			App.WaitForElement(scrollDownButton);
			App.Tap(scrollDownButton);
			App.WaitForElement("Tom 99", "The last row did not appear after scrolling to the bottom.");
			App.Tap(scrollUpButton);
			App.WaitForElement("Kath 0", "The first row did not appear after scrolling to the top.");
			App.Tap(scrollDownButton);
			App.WaitForElement("Tom 99", "The last row did not appear after scrolling back to the bottom.");
			VerifyScreenshot();
		}
	}
}