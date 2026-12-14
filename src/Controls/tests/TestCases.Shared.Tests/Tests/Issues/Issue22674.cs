using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue22674 : _IssuesUITest
{
	public Issue22674(TestDevice device) : base(device) { }

	public override string Issue => "Crash when quickly clicking to delete item";

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 4)]
	public void RemoveItemWhenSelectionChanged()
	{
		var rect = App.WaitForElement("TestCollectionView").GetRect();

		// Tap the first item repeatedly. Absolute screen coordinates near the top-left corner
		// land in the Android status bar and can leave the notification shade open for later tests.
		var x = rect.X + rect.Width / 2;
		var y = rect.Y + 10;

		for (int i = 0; i < 5; i++)
		{
			App.TapCoordinates(x, y);
		}

		// Without crashes, the test has passed.
		App.WaitForElement("TestCollectionView");
	}
}
