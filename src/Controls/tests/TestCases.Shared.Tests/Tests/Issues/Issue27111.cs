using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue27111 : _IssuesUITest
{
	public Issue27111(TestDevice device) : base(device) { }

	public override string Issue => "Tap gesture on a read-only Entry";

	[Test]
	[Category(UITestCategories.Gestures)]
	public void TappingReadOnlyEntryExecutesCommandOnceWithoutFocusing()
	{
		if (Device is not (TestDevice.iOS or TestDevice.Mac))
			Assert.Ignore("The read-only Entry gesture opt-in is Apple-specific.");

		App.TapElement("ReadOnlyEntry");

		const string expectedStatus = "Taps: 1; Focused: False";
		Assert.That(App.WaitForTextToBePresentInElement("ReadOnlyEntryStatus", expectedStatus), Is.True);
		Assert.That(App.FindElement("ReadOnlyEntryStatus").GetText(), Is.EqualTo(expectedStatus));
	}
}
