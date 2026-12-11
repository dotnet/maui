using NUnit.Framework;
using OpenQA.Selenium;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Bugzilla43469 : _IssuesUITest
{
	const string CancelBtn = "Cancel";

	public Bugzilla43469(TestDevice testDevice) : base(testDevice)
	{
	}

	public override string Issue => "Calling DisplayAlert twice in WinRT causes a crash";

	[Test]
	[Category(UITestCategories.DisplayAlert)]
	public void Bugzilla43469Test()
	{
		App.WaitForElement("kButton");
		App.Tap("kButton");
		App.WaitForElementTillPageNavigationSettled("First");
		App.TapDisplayAlertButton(CancelBtn);
		App.WaitForElementTillPageNavigationSettled("Second");
		App.TapDisplayAlertButton(CancelBtn);
		App.WaitForElementTillPageNavigationSettled("Three");
		App.TapDisplayAlertButton(CancelBtn);
#if !MACCATALYST // Test fails on Catalyst platforms because the alert box cannot be opened propely 6 times when invoke this on using BeginInvokeOnMainThread Issue: https://github.com/dotnet/maui/issues/26481
		// The final three alerts are dispatched concurrently and may stack, so a Cancel button
		// can still be found while its alert is dismissing. Keep cancelling until the page
		// reports that all six alerts returned Cancel.
		var deadline = DateTime.UtcNow.AddSeconds(30);
		while (App.FindElements("AllAlertsCancelled").Count == 0)
		{
			Assert.That(DateTime.UtcNow, Is.LessThan(deadline), "Timed out cancelling the concurrent alerts.");
			// Android alert buttons expose "Cancel" only as text, not as an id.
			var cancel = App.FindElements(CancelBtn).FirstOrDefault() ?? App.FindElementsByText(CancelBtn).FirstOrDefault();
			if (cancel is not null)
			{
				try
				{
					cancel.Tap();
				}
				catch (WebDriverException)
				{
					// The alert finished dismissing before the tap was delivered.
				}
			}
			Thread.Sleep(250);
		}
		App.WaitForElement("AllAlertsCancelled");
#endif
		App.WaitForElement("kButton");
	}
}