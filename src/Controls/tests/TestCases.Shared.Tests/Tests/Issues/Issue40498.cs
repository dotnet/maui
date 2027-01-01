#if IOS || MACCATALYST
#if IOS
using ImageMagick;
#endif
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue40498 : _IssuesUITest
{
	public Issue40498(TestDevice testDevice) : base(testDevice)
	{
	}

	public override string Issue => "Overflow menu icons for Secondary toolbar items are blurry because GetPlatformMenuImage renders FontImageSource at 1x";

	[Test]
	[Category(UITestCategories.ToolbarItem)]
	public void OverflowMenuIconsAreRenderedAtScreenScale()
	{
		App.WaitForElement("Issue40498_DescriptionLabel");
		App.WaitForMoreButton();
		App.TapMoreButton();
		App.WaitForElement("Info");
		App.WaitForElement("Share");

#if IOS
		// iOS 26 opens the menu at a slightly different horizontal position on each launch, so a screenshot can't match.
		// Blurry icons change too few pixels for a full-screen comparison to notice, so check their edges directly.
		if (App is AppiumIOSApp iosApp && HelperExtensions.IsIOS26OrHigher(iosApp))
		{
			Assert.That(() => CountSteepIconEdges("Info"), Is.GreaterThan(50).After(3000, 500),
				"The 'Info' menu icon should have sharp edges. A 1x image stretched to the screen scale has none.");
			return;
		}
#endif

		VerifyScreenshot(tolerance: 2.0, retryTimeout: TimeSpan.FromSeconds(2));
	}

#if IOS
	// A sharp icon has about 180 steep edges on a 3x screen. An icon rendered at 1x and stretched has none.
	int CountSteepIconEdges(string item)
	{
		const int steepEdge = 60;
		const int iconAreaStart = 20;
		const int iconAreaEnd = 58;

		var window = App.WaitForElement(AppiumQuery.ByXPath("//XCUIElementTypeWindow")).GetRect();
		var bounds = App.WaitForElement(item).GetRect();
		using var image = new MagickImage(App.Screenshot());
		var scaleX = image.Width / (double)window.Width;
		var scaleY = image.Height / (double)window.Height;
		var left = Math.Max(0, (int)((bounds.Left - window.Left + iconAreaStart) * scaleX));
		var right = Math.Min((int)image.Width, (int)((bounds.Left - window.Left + iconAreaEnd) * scaleX));
		var top = Math.Max(0, (int)((bounds.Top - window.Top) * scaleY));
		var bottom = Math.Min((int)image.Height, (int)((bounds.Bottom - window.Top) * scaleY));

		using var pixels = image.GetPixels();
		var count = 0;
		for (var y = top; y < bottom; y++)
		{
			for (var x = left; x < right - 1; x++)
			{
				if (Math.Abs(GetLuminance(x + 1, y) - GetLuminance(x, y)) >= steepEdge)
					count++;
			}
		}

		return count;

		double GetLuminance(int x, int y) =>
			pixels.GetPixel(x, y).ToColor() is { } color ? (0.299 * color.R) + (0.587 * color.G) + (0.114 * color.B) : 0;
	}
#endif
}
#endif
