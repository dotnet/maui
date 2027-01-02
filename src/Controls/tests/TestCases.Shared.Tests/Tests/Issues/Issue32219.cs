using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue32219 : _IssuesUITest
{
	public override string Issue => "[Windows] Current page indicator does not update properly in Shell flyout menu";

	public Issue32219(TestDevice device)
	: base(device)
	{ }

	[Test]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyFlyoutSelectedCurrentItem()
	{
		App.WaitForElement("homePageLabel");
		App.TapShellFlyoutIcon();
		TapLoginPageFlyoutItem();
		App.WaitForElement("loginButton");
		App.Tap("loginButton");
		App.WaitForElement("homePageLabel");
		App.TapShellFlyoutIcon();
		VerifyScreenshot();
	}

	void TapLoginPageFlyoutItem()
	{
		if (Device is not TestDevice.iOS)
		{
			App.Tap("Login Page");
			return;
		}

		// While the flyout opens, iOS can replace the item's accessibility element between the find and an
		// element tap; the tap is then dropped while the request still succeeds. Wait for layout, then send a
		// single native touch at the item's center.
		System.Drawing.Rectangle bounds = default;
		UtilExtensions.RetryAssert(App, () =>
		{
			bounds = App.WaitForElementAndGetRect("Login Page");
			Assert.That(bounds.Width, Is.Positive);
			Assert.That(bounds.Height, Is.Positive);
		});
		App.TapCoordinates(bounds.CenterX(), bounds.CenterY());
	}
}
