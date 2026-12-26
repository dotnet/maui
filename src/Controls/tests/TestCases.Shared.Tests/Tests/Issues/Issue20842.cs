using NUnit.Framework;
using OpenQA.Selenium;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues
{
	public class Issue20842 : _IssuesUITest
	{
		const string scrollUpButton = "ScrollUpButton";
		const string scrollDownButton = "ScrollDownButton";
		const string personList = "PersonList";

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
			// Check rows near the ends so a clipped boundary row doesn't block the screenshot.
			WaitForVisibleRow("Tom 98");
			App.Tap(scrollUpButton);
			WaitForVisibleRow("Steve 0");
			App.Tap(scrollDownButton);
			WaitForVisibleRow("Tom 98");
			VerifyScreenshot();
		}

		void WaitForVisibleRow(string name)
		{
			var viewport = App.WaitForElementAndGetRect(personList);
			App.WaitForElement(() =>
			{
				var row = App.FindElementByText(name);
				if (row is null)
					return null;

				try
				{
					var bounds = row.GetRect();
					return bounds.Height > 0 && viewport.Top <= bounds.Top && bounds.Bottom <= viewport.Bottom
						? row
						: null;
				}
				catch (StaleElementReferenceException)
				{
					return null;
				}
			}, $"The row '{name}' did not scroll into the CollectionView viewport.");
		}
	}
}