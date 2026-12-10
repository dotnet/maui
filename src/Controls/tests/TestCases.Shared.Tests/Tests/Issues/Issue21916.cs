using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues
{
	public class Issue21916 : _IssuesUITest
	{
		public Issue21916(TestDevice testDevice) : base(testDevice)
		{
		}

		public override string Issue => "Page and control Unloaded events firing on iOS when navigating to another page"; 
		
		[Test]
		[ShardedTestCategory(UITestCategories.Shell, shard: 1)]
		public void Shell_Issue21916()
		{
			this.IgnoreOnAndroidShellRenderer("The Android Shell renderer does not show the lifecycle counts after returning to the main page.");

			App.WaitForElement("Button");
			App.Click("Button");
			App.WaitForElement("Button");
			App.Click("Button");
			VerifyScreenshot();
		}
	}
}