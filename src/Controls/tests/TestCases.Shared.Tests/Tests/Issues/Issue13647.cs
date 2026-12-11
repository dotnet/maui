#if IOS || MACCATALYST
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue13647 : _IssuesUITest
{
	public Issue13647(TestDevice device) : base(device)
	{
	}

	public override string Issue => "Clear selection in an open Picker";
	protected override bool ResetAfterEachTest => true;

	[Test]
	[Category(UITestCategories.Picker)]
	public void OutsideTapDismissesSelectedPickerWithClearingEnabled()
	{
		var outside = App.WaitForElement("OutsidePicker").GetRect();
		OpenPicker();
#if MACCATALYST
		// Mac2 element rectangles are in screen coordinates, not viewport coordinates.
		((AppiumCatalystApp)App).Driver.ExecuteScript("macos: click", new Dictionary<string, object>
		{
			["x"] = outside.CenterX(),
			["y"] = outside.CenterY()
		});
		App.WaitForNoElement("Done");
#else
		App.TapCoordinates(outside.CenterX(), outside.CenterY());
#endif
		AssertStatus("False:1:Two:1");
	}

	[Test]
	[Category(UITestCategories.Picker)]
	public void ClearTapKeepsPickerOpenAndDoneDoesNotReselect()
	{
		OpenPicker();
#if MACCATALYST
		var clear = App.WaitForElement("PickerClearButton").GetRect();
#else
		var clear = App.WaitForElement(AppiumQuery.ByXPath("//XCUIElementTypeButton[@name='Clear text']")).GetRect();
#endif
		App.TapCoordinates(clear.CenterX(), clear.CenterY());
#if MACCATALYST
		App.WaitForNoElement("PickerClearButton");
#else
		AssertStatus("True:-1:none:-1");
#endif
		App.WaitForElement("Done");
		App.Tap("Done");
		AssertStatus("False:-1:none:-1");
	}

	void OpenPicker()
	{
		AssertStatus("False:1:Two:1");
		App.WaitForElement("ClearablePicker");
		App.Tap("ClearablePicker");
#if MACCATALYST
		App.WaitForElement("Done");
#else
		AssertStatus("True:1:Two:1");
#endif
	}

	void AssertStatus(string expected) =>
		Assert.That(App.WaitForTextToBePresentInElement("PickerSelectionStatus", expected), Is.True,
			$"Expected Picker status: {expected}");
}
#endif
