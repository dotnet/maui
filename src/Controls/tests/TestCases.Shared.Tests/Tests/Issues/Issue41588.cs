#if IOS || MACCATALYST
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue41588 : _IssuesUITest
{
	public Issue41588(TestDevice device) : base(device)
	{
	}

	protected override bool ResetAfterEachTest => true;

	public override string Issue => "[iOS] Changing app theme with bound Shell flyout icons crashes after CollectionView.ScrollTo";

	[Test]
	[ShardedTestCategory(UITestCategories.Shell, shard: 1)]
	public void ChangingThemeAfterCollectionViewScrollDoesNotCrash()
	{
		App.WaitForElement("Issue41588OpenFlyout");
		App.Tap("Issue41588OpenFlyout");
		App.WaitForElement("Issue41588FlyoutHome");
		App.Tap("Issue41588FlyoutHome");

		App.WaitForElement("Issue41588ToggleTheme");
		App.Tap("Issue41588ToggleTheme");
		App.Tap("Issue41588ToggleTheme");
		App.Tap("Issue41588ScrollToFirstItem");
		Assert.That(
			App.WaitForElement("Issue41588ThemeChangeStatus").GetText(),
			Is.EqualTo("Scroll requested"));

		App.Tap("Issue41588ToggleTheme");
		Assert.That(
			App.WaitForElement("Issue41588ThemeChangeStatus").GetText(),
			Is.EqualTo("Theme changes: 3"));
	}
}
#endif
