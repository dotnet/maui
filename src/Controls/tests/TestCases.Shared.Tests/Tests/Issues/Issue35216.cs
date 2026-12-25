#if WINDOWS // Existing PR for iOS & Android: https://github.com/dotnet/maui/pull/35217
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue35216 : _IssuesUITest
{
	public override string Issue => "SwipeItem IsVisible should properly refresh native swipe items when binding value changes dynamically";

	public Issue35216(TestDevice device) : base(device)
	{
	}

	[Test]
	[Order(1)]
	[Category(UITestCategories.SwipeView)]
	public void Issue35216SwipeItemInitiallyHiddenBecomesVisibleAfterBindingChanges()
	{
		Exception? exception = null;
		App.WaitForElement("SwipeContent");
		App.SwipeLeftToRight("SwipeContent", swipeSpeed: 250);

		VerifyScreenshotOrSetException(ref exception, "Issue35216SwipeOpen_InitiallyHidden",
			retryTimeout: TimeSpan.FromSeconds(2), tolerance: 1.0);

		App.Tap("ToggleVisibilityButton");

		App.SwipeLeftToRight("SwipeContent", swipeSpeed: 250);
		VerifyScreenshotOrSetException(ref exception, "Issue35216SwipeOpen_BecomeVisible",
			retryTimeout: TimeSpan.FromSeconds(2), tolerance: 1.0);

		App.Tap("ResetButton");

		if (exception is not null)
		{
			throw exception;
		}
	}

	[Test]
	[Order(2)]
	[Category(UITestCategories.SwipeView)]
	public void Issue35216SwipeItemBecomesHiddenAfterBindingChanges()
	{
		Exception? exception = null;
		App.WaitForElement("SwipeContent");

		App.Tap("ToggleVisibilityButton");
		App.SwipeLeftToRight("SwipeContent", swipeSpeed: 250);

		VerifyScreenshotOrSetException(ref exception, "Issue35216SwipeOpen_DeleteVisible",
			retryTimeout: TimeSpan.FromSeconds(2), tolerance: 1.0);

		App.Tap("ToggleVisibilityButton");

		App.SwipeLeftToRight("SwipeContent", swipeSpeed: 250);
		VerifyScreenshotOrSetException(ref exception, "Issue35216SwipeOpen_DeleteHidden",
			retryTimeout: TimeSpan.FromSeconds(2), tolerance: 1.0);

		App.Tap("ResetButton");

		if (exception is not null)
		{
			throw exception;
		}
	}
}
#endif
