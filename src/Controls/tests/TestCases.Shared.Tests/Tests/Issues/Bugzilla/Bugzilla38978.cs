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

		// ForceUpdateSize reloads the row, so the tapped element can be briefly missing or stale
		// and its new size may not be applied yet. Re-query until the row has been re-laid out.
		// On Mac Catalyst the click can be swallowed (the image never grows and its label never
		// changes), so tap again if the row has not grown. Extra taps only make the image larger.
		var afterRect = beforeRect;
		for (int attempt = 0; attempt < 3; attempt++)
		{
			App.Tap("2");

			var stopwatch = Stopwatch.StartNew();
			while (stopwatch.Elapsed < TimeSpan.FromSeconds(3))
			{
				afterRect = App.WaitForElementAndGetRect("2");
				if (afterRect.Width > beforeRect.Width && afterRect.Height > beforeRect.Height)
					break;

				Thread.Sleep(250);
			}

			if (afterRect.Width > beforeRect.Width && afterRect.Height > beforeRect.Height)
				break;
		}

		Assert.That(afterRect.Width, Is.GreaterThan(beforeRect.Width));
		Assert.That(afterRect.Height, Is.GreaterThan(beforeRect.Height));
	}
}
