#if TEST_FAILS_ON_CATALYST // Secondary ToolBar still not supported for Shell page of Catalyst Issue Link: https://github.com/dotnet/maui/issues/30674
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue6127 : _IssuesUITest
{

	public Issue6127(TestDevice testDevice) : base(testDevice)
	{
	}

	public override string Issue => "[Bug] ToolbarItem Order property ignored";

	[Test]
	[Category(UITestCategories.ToolbarItem)]
	public void Issue6127Test()
	{
		var device = App.GetTestDevice();
		WaitForPrimaryToolbarItem(device);
		App.WaitForMoreButton();
		App.TapMoreButton();
		WaitForSecondaryToolbarItem(device);
	}

	void WaitForPrimaryToolbarItem(TestDevice device)
	{
		const string message = "The primary item did not appear in the toolbar.";
		if (device == TestDevice.Android)
			App.WaitForElement(AppiumQuery.ByXPath("//android.widget.Button[@content-desc='PrimaryToolbarIcon']"), timeoutMessage: message);
		else if (device == TestDevice.iOS)
			App.WaitForElement(AppiumQuery.ByXPath("//*[@name='PrimaryToolbarIcon' or @label='PrimaryToolbarIcon' or @identifier='PrimaryToolbarIcon']"), timeoutMessage: message);
		else
			App.WaitForElement("PrimaryToolbarIcon", timeoutMessage: message);
	}

	void WaitForSecondaryToolbarItem(TestDevice device)
	{
		const string message = "The Coffee item did not appear in the toolbar overflow.";
		if (device == TestDevice.iOS)
			App.WaitForElement(AppiumQuery.ByXPath("//*[@name='Coffee' or @label='Coffee' or @name='SecondaryToolbarIcon' or @identifier='SecondaryToolbarIcon']"), timeoutMessage: message);
		else
			App.WaitForElement("Coffee", timeoutMessage: message);
	}
}
#endif