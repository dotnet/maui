#if ANDROID // Android's gesture manager can consume the native touch before Entry receives it for focus and text input.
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

		App.WaitForTextToBePresentInElement("Issue42259TapCount", "Entry tap count: 1");
		Assert.That(App.IsKeyboardShown(), Is.True);

		App.EnterText("Issue42259Entry", " editable");
		Assert.That(App.FindElement("Issue42259Entry").GetText(), Does.Contain("editable"));
	}
}
#endif
