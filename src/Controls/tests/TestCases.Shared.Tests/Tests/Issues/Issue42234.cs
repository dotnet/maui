#if ANDROID
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue42234 : _IssuesUITest
{
	public override string Issue => "Clipboard.HasText does not show a paste toast";

	public Issue42234(TestDevice device) : base(device) { }

	[Test]
	[Category(UITestCategories.Essentials)]
	public async Task HasTextDoesNotShowPasteToastForAnotherAppsClip()
	{
		var result = App.WaitForElement("ClipboardResult");
		if (result.GetText() == "Requires Android 12")
			Assert.Ignore("Clipboard access toasts require Android 12 or later.");

		var toast = AppiumQuery.ByXPath("//android.widget.Toast");
		var clip = $"Clipboard test {Guid.NewGuid():N}";
		App.WaitForElement("CheckClipboard");
		App.WaitForNoElement(toast);
		// Appium writes through its Android settings helper, not the MAUI app.
		App.SetClipboardText(clip);
		App.Tap("CheckClipboard");

		var elapsed = Stopwatch.StartNew();
		do
		{
			Assert.That(App.FindElements(toast), Is.Empty, "HasText showed a paste toast.");
			await Task.Delay(100);
		}
		while (elapsed.Elapsed < TimeSpan.FromSeconds(3));
		Assert.That(App.FindElement("ClipboardResult").GetText(), Is.EqualTo("Has text"));

		// Android notifies only on the first read of this clip by the app.
		App.Tap("PasteClipboard");
		App.WaitForElement(toast, "Reading the same clip should show the paste toast.");
		Assert.That(App.FindElement("ClipboardResult").GetText(), Is.EqualTo(clip));
	}
}
#endif
