using System.Diagnostics;
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Bugzilla38978 : _IssuesUITest
{
	public Bugzilla38978(TestDevice testDevice) : base(testDevice)
	{
	}

	public override string Issue => "Cell.ForceUpdateSize issues with row selection/deselection (ViewCell)";

	[Test]
	[Category(UITestCategories.ManualReview)]
	public void Bugzilla38978Test()
	{
		var beforeRect = App.WaitForElementAndGetRect("2");

		App.Tap("2");

		// ForceUpdateSize reloads the row, so the tapped element can be briefly missing or stale
		// and its new size may not be applied yet. Re-query until the row has been re-laid out.
		var afterRect = beforeRect;
		var stopwatch = Stopwatch.StartNew();
		while (stopwatch.Elapsed < TimeSpan.FromSeconds(5))
		{
			afterRect = App.WaitForElementAndGetRect("2");
			if (afterRect.Width > beforeRect.Width && afterRect.Height > beforeRect.Height)
				break;

			Thread.Sleep(250);
		}

		Assert.That(afterRect.Width, Is.GreaterThan(beforeRect.Width));
		Assert.That(afterRect.Height, Is.GreaterThan(beforeRect.Height));
	}
}
