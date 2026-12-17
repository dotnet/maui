#if IOS || MACCATALYST // The floating glass tab bar is a UIKit-only feature introduced in iOS/MacCatalyst 26. This issue does not affect Android or Windows.
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue35490 : _IssuesUITest
{
	public Issue35490(TestDevice testDevice) : base(testDevice)
	{
	}

	public override string Issue => "[iOS 26] TabbedPage with NavigationPage children clips content above floating glass tab bar";

	[Test]
	[Category(UITestCategories.TabbedPage)]
	public void NavigationPageChildContentExtendsUnderFloatingTabBar()
	{
		App.WaitForElement("Tab1Label");
#if IOSUITEST
		App.WaitForElement(AppiumQuery.ByXPath("//XCUIElementTypeTabBar"));
		// Compare the left 150 pixels on the iPhone 11 Pro, outside the glass bar and its shadow.
		// This still catches content clipped above the tab bar without comparing UIKit's glass tint.
		VerifyScreenshot(cropRight: 974);
#else
		VerifyScreenshot();
#endif
	}
}
#endif
