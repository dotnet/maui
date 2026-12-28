#if IOS
using ImageMagick;
#endif
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;
internal class Issue20177 : _IssuesUITest
{
	public Issue20177(TestDevice device) : base(device) { }

	public override string Issue => "Shell TitleColor changes the secondary ToolbarItems TextColor";

	[Test]
	[Category(UITestCategories.ToolbarItem)]
	public void ToolBarSecondayItemsShouldNotUseBarTextColor()
	{
		App.WaitForMoreButton();
		App.TapMoreButton();

#if IOS
		// iOS 26 opens the menu at a slightly different horizontal position on each launch, so a screenshot can't match.
		// A tolerance large enough for that shift would also accept text in the white title color.
		if (App is AppiumIOSApp iosApp && HelperExtensions.IsIOS26OrHigher(iosApp))
		{
			foreach (var item in new[] { "Menu item 1", "Menu item 2", "Menu item 3" })
			{
				App.WaitForElement(item);
				Assert.That(() => CountDarkPixels(item), Is.GreaterThan(500).After(3000, 500),
					$"'{item}' should use the default dark text color, not the white title color.");
			}

			return;
		}
#endif

		VerifyScreenshot();
	}

#if IOS
	int CountDarkPixels(string item)
	{
		var window = App.WaitForElement(AppiumQuery.ByXPath("//XCUIElementTypeWindow")).GetRect();
		var bounds = App.WaitForElement(item).GetRect();
		using var image = new MagickImage(App.Screenshot());
		var scaleX = image.Width / (double)window.Width;
		var scaleY = image.Height / (double)window.Height;
		var left = Math.Max(0, (int)((bounds.Left - window.Left) * scaleX));
		var top = Math.Max(0, (int)((bounds.Top - window.Top) * scaleY));
		var right = Math.Min((int)image.Width, (int)((bounds.Right - window.Left) * scaleX));
		var bottom = Math.Min((int)image.Height, (int)((bounds.Bottom - window.Top) * scaleY));

		using var pixels = image.GetPixels();
		var count = 0;
		for (var y = top; y < bottom; y++)
		{
			for (var x = left; x < right; x++)
			{
				if (pixels.GetPixel(x, y).ToColor() is { R: < 80, G: < 80, B: < 80 })
					count++;
			}
		}

		return count;
	}
#endif
}