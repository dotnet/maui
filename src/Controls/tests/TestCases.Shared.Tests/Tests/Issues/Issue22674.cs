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
		App.WaitForElement("TestCollectionView");

		// Tap the centre of an item instead of a CollectionView-relative offset: on edge-to-edge
		// Android the CollectionView starts at screen Y=0, so its top edge lies under the status bar
		// and taps there open the notification shade, breaking all later tests in the shard.
		// Each removal shifts the next item into the same spot, so repeated taps keep deleting items.
		var rect = App.WaitForElement("C").GetRect();
		var x = rect.X + rect.Width / 2;
		var y = rect.Y + rect.Height / 2;

		for (int i = 0; i < 5; i++)
		{
			App.TapElementCoordinates(x, y);
		}

		// Without crashes, the test has passed.
		App.WaitForElement("TestCollectionView");
	}
}
