#if WINDOWS
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue31408 : _IssuesUITest
{
	public Issue31408(TestDevice device) : base(device) { }

	public override string Issue => "Parent pan over legacy Windows CollectionView items";

	protected override bool ResetAfterEachTest => true;

	[TestCase("List")]
	[TestCase("Grid")]
	[ShardedTestCategory(UITestCategories.CollectionView)]
	public void ParentPanCompletesOverHeaderAndItem(string layout)
	{
		Assert.That(App.WaitForElement($"{layout}PanStatus").GetText(), Is.EqualTo("Waiting"));
		DragAcross($"{layout}Header");
		AssertPanCompleted(layout, 1);
		DragAcross($"{layout}Item");
		AssertPanCompleted(layout, 2);
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView)]
	public void RemovingLastPanDuringItemPressDoesNotAffectNextPan()
	{
		App.WaitForElement("ListItem");
		App.Tap("TogglePan");
		DragAcross("ListItem");
		Assert.That(App.WaitForTextEqualToElement("ListPanStatus", "Pan removed during press"), Is.True);

		App.Tap("TogglePan");
		Assert.That(App.WaitForTextEqualToElement("ListPanStatus", "Pan restored"), Is.True);
		DragAcross("ListHeader");
		AssertPanCompleted("List", 1);
	}

	void AssertPanCompleted(string layout, int completed) =>
		Assert.That(App.WaitForTextEqualToElement($"{layout}PanStatus", $"Started, Running, Completed ({completed})"), Is.True,
			() => $"{layout} parent pan: {App.FindElement($"{layout}PanStatus").GetText()}");

	void DragAcross(string automationId)
	{
		var bounds = App.WaitForElement(automationId).GetRect();
		float y = bounds.CenterY();
		App.DragCoordinates(bounds.X + bounds.Width / 4f, y, bounds.X + bounds.Width * 3 / 4f, y);
	}
}
#endif
