#if WINDOWS
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue41645 : _IssuesUITest
{
	public override string Issue => "Stepped Slider handles routed Down input on Windows";

	public Issue41645(TestDevice device) : base(device) { }

	[Test]
	[Category(UITestCategories.Slider)]
	public void DownIsHandledAndMovesToPreviousStep()
	{
		App.WaitForElement("FocusSlider");
		App.Tap("FocusSlider");
		Assert.That(App.WaitForElement("KeyResult").GetText(), Is.EqualTo("Ready: 9, 9, 9"));

		const int Down = 0x28;
		((AppiumApp)App).Driver.ExecuteScript("windows: keys", new Dictionary<string, object>
		{
			["actions"] = new[]
			{
				new Dictionary<string, object> { ["virtualKeyCode"] = Down, ["down"] = true },
				new Dictionary<string, object> { ["virtualKeyCode"] = Down, ["down"] = false },
			}
		});

		Assert.That(App.WaitForElement("KeyResult").GetText(), Is.EqualTo("Handled: 6, 6, 6"));
	}
}
#endif
