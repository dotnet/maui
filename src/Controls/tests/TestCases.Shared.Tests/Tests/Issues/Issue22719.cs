#if MACCATALYST || WINDOWS // Maximizing the FlyoutPage window is applicable only on the MacCatalyst and Windows platforms.
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;
namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue22719 : _IssuesUITest
{
	public Issue22719(TestDevice device) : base(device)
	{ }

	public override string Issue => "FlyoutPage flyout disappears when maximizing the window on the mac platform";

	[Test]
	[Category(UITestCategories.FlyoutPage)]
	public void ShouldFlyoutBeVisibleAfterMaximizingWindow()
	{
		App.WaitForElement("Label");
#if MACCATALYST //The EnterFullScreen script is applicable only for MacCatalyst
		var window = ((AppiumApp)App).Driver.Manage().Window;
		var windowedSize = window.Size;
		App.EnterFullScreen();
		CatalystTipsBannerCleanup.InjectBannerForValidation(); // VALIDATION ONLY (throwaway commit)
		Exception? screenshotException = null;
		VerifyScreenshotOrSetException(ref screenshotException, includeTitleBar: true);
		// Exit fullscreen and tap the label to move cursor away from toolbar area and prevent unwanted hover effects for subsequent tests
		App.ExitFullScreen();
		// Later tests in this process share the window, so a window left in full screen fails all of their snapshots.
		var restoredSize = window.Size;
		var timeout = DateTime.UtcNow.AddSeconds(10);
		while (restoredSize != windowedSize && DateTime.UtcNow < timeout)
		{
			Thread.Sleep(250);
			restoredSize = window.Size;
		}
		Assert.That(restoredSize, Is.EqualTo(windowedSize),
			$"The window did not leave full screen: expected {windowedSize.Width}x{windowedSize.Height}, got {restoredSize.Width}x{restoredSize.Height} after 10 s.");
		if (screenshotException is not null)
			throw screenshotException;
		App.WaitForElement("Label");
		App.Tap("Label");
#else
		VerifyScreenshot();
#endif
	}
}
#endif
