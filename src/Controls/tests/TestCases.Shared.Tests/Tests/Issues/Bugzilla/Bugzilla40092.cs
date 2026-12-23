using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Bugzilla40092 : _IssuesUITest
{

	const string Ok = "Ok";

	public Bugzilla40092(TestDevice testDevice) : base(testDevice)
	{
	}

	public override string Issue => "Ensure android devices with fractional scale factors (3.5) don't have a white line around the border";


	[Test]
	[Category(UITestCategories.BoxView)]
	public void AllScreenIsBlack()
	{
		// The page shows its instruction alert from OnAppearing on every platform; dismiss it before capturing.
		App.TapDisplayAlertButton(Ok);
#if WINDOWS
		// The BoxView isn't exposed in the Windows UI Automation tree; wait for its parent layout instead.
		App.WaitForElement("white");
#else
		App.WaitForElement("black");
#endif
		VerifyScreenshot();
	}
}