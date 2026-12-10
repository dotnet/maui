using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues
{
	public class Issue26049 : _IssuesUITest
	{
		public Issue26049(TestDevice device) : base(device)
		{
		}

		public override string Issue => "Fix ShellContent Title Does Not Update at Runtime";

		[Test, Order(1)]
		[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
		public void VerifyFirstShellContentTitle()
		{
			App.WaitForElement("ChangeShellContentTitle");
			App.Click("ChangeShellContentTitle");
			TabNavigationViewItemIfWindows();
			VerifyScreenshot();
		}

		[Test, Order(2)]
		[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
		public void VerifyNewlyAddedShellContentTitle()
		{
			this.IgnoreOnAndroidShellRenderer("The Android Shell renderer does not update a dynamically added tab title: https://github.com/dotnet/maui/issues/26049");

			TabNavigationViewItemIfWindows();
			App.WaitForElement("AddShellContent");
			App.Click("AddShellContent");
			App.Click("UpdateNewShellContentTitle");
			TabNavigationViewItemIfWindows();
			VerifyScreenshot();
		}

		[Test, Order(3)]
		[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
		public void VerifyExistingTabTitle()
		{
			TabNavigationViewItemIfWindows();
			App.WaitForElement("RemoveShellContent");
			App.Click("RemoveShellContent");
			App.Click("UpdateThirdTabTitle");
			TabNavigationViewItemIfWindows();
			VerifyScreenshot();
		}

		void TabNavigationViewItemIfWindows()
		{
#if WINDOWS
			App.WaitForElement("tabbar");
			App.Tap("tabbar");
#endif
		}
	}
}