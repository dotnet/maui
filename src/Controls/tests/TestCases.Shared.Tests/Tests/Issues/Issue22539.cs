#if WINDOWS // Reproduces WinUI NavigationView's top-navigation overflow behavior.
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue22539 : _IssuesUITest
{
	public Issue22539(TestDevice device) : base(device) { }

	public override string Issue => "Shell overflow button disappears after selecting an overflow tab";

	[Test]
	[ShardedTestCategory(UITestCategories.Shell)]
	public void OverflowButtonRemainsAccessibleAfterSelectingOverflowTab()
	{
		App.WaitForElement("RecipeSearchPage");
		App.Tap("NarrowWindow");
		try
		{
			App.WaitForElement("TopNavOverflowButton");
			App.Tap("TopNavOverflowButton");
			App.WaitForElement("MyRecipesTab");
			App.Tap("MyRecipesTab");
			App.WaitForElement("MyRecipesPage");

			// Capture the missing More button on the baseline, before asserting.
			var screenshot = App.Screenshot(System.IO.Path.Combine(
				TestContext.CurrentContext.WorkDirectory,
				$"Issue22539-overflow-after-selection-{System.DateTime.UtcNow:yyyyMMddHHmmssfff}.png"));
			TestContext.AddTestAttachment(screenshot.FullName);

			App.WaitForElement("TopNavOverflowButton");
			Assert.That(App.FindElement("TopNavOverflowButton").IsDisplayed(), Is.True,
				"More must remain visible so the displaced tab is reachable.");
			App.Tap("TopNavOverflowButton");
			App.WaitForElement("RecipeSearchTab");
			App.Tap("RecipeSearchTab");
			App.WaitForElement("RecipeSearchPage");
		}
		finally
		{
			App.Tap("RestoreWindow");
		}

		App.RetryAssert(() =>
		{
			Assert.That(App.FindElements("RecipeSearchTab").Any(tab => tab.IsDisplayed()), Is.True,
				"Recipe Search must be visible directly in the widened tab bar.");
			Assert.That(App.FindElements("MyRecipesTab").Any(tab => tab.IsDisplayed()), Is.True,
				"My Recipes must be visible directly in the widened tab bar.");
			Assert.That(App.FindElements("TopNavOverflowButton").Any(button => button.IsDisplayed()), Is.False,
				"More must be hidden once both tabs fit.");
		});
	}
}
#endif
