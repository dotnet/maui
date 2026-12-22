using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue28449 : _IssuesUITest
{
	public Issue28449(TestDevice device) : base(device) { }

	public override string Issue => "CollectionView item root tap gestures must not consume selection";

	[TestCase(2)]
	[TestCase(1)]
	[TestCase(0)]
	[ShardedTestCategory(UITestCategories.CollectionView)]
	public void ItemRootTapPreservesNativeSelectionAndVisualState(int taps)
	{
		Configure(taps, "Single");
		AssertText("SelectedItem", "null");
		AssertText("SelectionChanged", "0");

		App.Tap("FirstItem");
		AssertSelection("FirstItem", "1", "Selected", "Normal");

		App.Tap("SecondItem");
		AssertSelection("SecondItem", "2", "Normal", "Selected");

		if (taps == 1)
			AssertText("Tapped", "2");
		else
			AssertText("Tapped", "0");
	}

	[TestCase("Single")]
	[TestCase("None")]
	[ShardedTestCategory(UITestCategories.CollectionView)]
	public void ItemRootDoubleTapStillFiresWithAndWithoutSelection(string mode)
	{
		Configure(2, mode);
		App.DoubleTap("FirstItem");

		// Check the gesture first so loss of selection cannot hide a broken
		// double-tap handler. SelectionMode.None must not be force-selected.
		AssertText("Tapped", "1");
		if (mode == "Single")
			AssertSelection("FirstItem", "1", "Selected", "Normal");
		else
			AssertSelection("null", "0", "Normal", "Normal");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView)]
	public void ItemRootTapThenDoubleTapMovesSelection()
	{
		Configure(2, "Single");

		App.Tap("FirstItem");
		AssertSelection("FirstItem", "1", "Selected", "Normal");
		AssertText("Tapped", "0");

		App.DoubleTap("SecondItem");
		AssertText("Tapped", "1");
		AssertSelection("SecondItem", "2", "Normal", "Selected");
	}

	void Configure(int taps, string mode)
	{
		var id = $"Configure{taps}{mode}";
		App.WaitForElement(id);
		App.Tap(id);
		App.WaitForElement("FirstItem");
		App.WaitForElement("SecondItem");
	}

	void AssertSelection(string selected, string changes, string firstState, string secondState)
	{
		Assert.Multiple(() =>
		{
			AssertText("SelectedItem", selected);
			AssertText("SelectionChanged", changes);
			AssertText("FirstItemState", firstState);
			AssertText("SecondItemState", secondState);
		});
	}

	void AssertText(string id, string expected)
	{
		Assert.That(() => App.FindElement(id).GetText(),
			Is.EqualTo(expected).After(3000, 100), id);
	}
}
