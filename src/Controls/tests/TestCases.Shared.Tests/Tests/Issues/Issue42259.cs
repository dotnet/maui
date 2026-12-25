#if ANDROID // Android must pass the native touch through to Entry without also passing it through to Switch.
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue42259 : _IssuesUITest
{
	public Issue42259(TestDevice device) : base(device) { }

	public override string Issue => "Entry with TapGestureRecognizer remains interactive";

	[Test]
	[Category(UITestCategories.Entry)]
	public void EntryWithTapGestureRemainsFocusableAndEditable()
	{
		App.WaitForElement("Issue42259Entry");
		Assert.That(App.IsKeyboardShown(), Is.False);

		App.Tap("Issue42259Entry");

		Assert.That(App.WaitForTextEqualToElement("Issue42259TapCount", "Entry tap count: 1"), Is.True,
			"Tapping the Entry should fire Tapped exactly once.");
		Assert.That(App.IsKeyboardShown(), Is.True);

		App.EnterText("Issue42259Entry", " editable");
		Assert.That(App.FindElement("Issue42259Entry").GetText(), Does.Contain("editable"));
	}

	[Test]
	[Category(UITestCategories.Switch)]
	public void SwitchWithTapGestureDoesNotToggle()
	{
		App.WaitForElement("Issue42259Switch");
		Assert.That(App.WaitForElement("Issue42259SwitchStatus").GetText(), Is.EqualTo("Switch: Off"));

		App.Tap("Issue42259Switch");

		Assert.That(App.WaitForTextEqualToElement("Issue42259SwitchTapCount", "Switch tap count: 1"), Is.True,
			"Tapping the Switch should fire Tapped exactly once.");
		Assert.That(App.FindElement("Issue42259SwitchStatus").GetText(), Is.EqualTo("Switch: Off"),
			"Recognizing the tap should not toggle the Switch.");
	}
}
#endif
