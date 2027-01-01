#if WINDOWS // The regression involves WinUI AppBarButton templates and toolbar clipping.
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue42504 : _IssuesUITest
{
	public Issue42504(TestDevice device) : base(device) { }

	public override string Issue => "Font toolbar icon badges are clipped on Windows";

	[Test]
	[Category(UITestCategories.ToolbarItem)]
	public void NumericToolbarBadgesAreNotClipped()
	{
		App.WaitForElement("NumericBadgesReady");
		VerifyScreenshot();
	}
}
#endif
