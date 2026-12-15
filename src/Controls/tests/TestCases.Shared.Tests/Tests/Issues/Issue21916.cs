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
			this.IgnoreOnAndroidShellRenderer("The legacy Android Shell renderer does not update the lifecycle counts for this navigation. See #26050.");

			App.WaitForElement("NavigateToNewPage");
			App.Click("NavigateToNewPage");
			App.WaitForElement("NavigateToMainPage");
			App.Click("NavigateToMainPage");
			Assert.That(App.WaitForTextToBePresentInElement("LifecycleCounts", "Unloaded event triggered"), Is.True);
			VerifyScreenshot();
		}
	}
}