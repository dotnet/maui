#if WINDOWS // On Android and iOS, tapping a CollectionView item does not move focus away from the Entry.
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue5446 : _IssuesUITest
{
	public Issue5446(TestDevice device) : base(device) { }

	public override string Issue => "Entry Unfocused should be raised before CollectionView SelectionChanged";

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 3)]
	public void EntryUnfocusedIsRaisedBeforeCollectionViewSelectionChanged()
	{
		App.WaitForElement("Entry");
		App.Tap("Entry");
		Assert.That(App.WaitForTextEqualToElement("EventLog", "Focused|"), Is.True);
		App.TapElement("Second");

		App.WaitForTextToBePresentInElement("EventLog", "SelectionChanged");
		Assert.That(App.FindElement("EventLog").GetText(),
			Is.EqualTo("Focused|Unfocused:First|SelectionChanged:Second|"));
	}
}
#endif
