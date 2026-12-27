using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue40332 : _IssuesUITest
{
	public Issue40332(TestDevice device) : base(device)
	{
	}

	public override string Issue => "[CollectionView] ItemTapped event - Parity with ListView";

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 1)]
	public void ItemTappedIsRaisedWhenTheSelectedItemIsTappedAgain()
	{
		ResetPage();

		App.Tap("ItemB");
		WaitForLog("Selection:B;Tapped:B@1");

		TapAgain("ItemB");
		WaitForLog("Selection:B;Tapped:B@1;Tapped:B@1");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 1)]
	public void TappingAnotherItemInSelectionModeSingleReportsOnlyTheTappedItem()
	{
		ResetPage();

		App.Tap("ItemA");
		WaitForLog("Selection:A;Tapped:A@0");

		App.Tap("ItemB");
		WaitForLog("Selection:A;Tapped:A@0;Selection:B;Tapped:B@1");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 1)]
	public void ItemTappedIsRaisedWithoutSelectionInSelectionModeNone()
	{
		ResetPage();
		App.Tap("ModeNone");

		App.Tap("ItemC");
		WaitForLog("Tapped:C@2");

		TapAgain("ItemC");
		WaitForLog("Tapped:C@2;Tapped:C@2");
	}

#if WINDOWS
	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 1)]
	public void DoubleClickActivatesBothTapsWithoutSelection()
	{
		ResetPage();
		App.Tap("ModeNone");

		var (x, y) = GetScreenCenter(App.WaitForElementAndGetRect("ItemC"));
		App.DoubleClickCoordinates(x, y);
		WaitForLog("Tapped:C@2;Tapped:C@2");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 1)]
	public void GroupedTapUsesOriginalRowWhenSelectionReplacesTheSource()
	{
		// The default and CV1 Windows CI lanes run this same test against their respective handlers.
		ResetPage();
		App.Tap("ReplaceGroupedSource");

		ClickRowElement("ItemB");

		WaitForLog("Selection:B;Tapped:B@3/OriginalG2");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 1)]
	public void GroupedDuplicateTapReportsTheSecondGroupAndIgnoresTheFooter()
	{
		// The default and CV1 Windows CI lanes exercise both native handlers.
		ResetPage();
		App.Tap("GroupedDuplicates");

		ClickRowElement("FooterG2");
		var rows = App.FindElements("ItemA");
		Assert.That(rows, Has.Count.EqualTo(2));
		var secondRow = rows.Select(row => row.GetRect()).MaxBy(bounds => bounds.CenterY());
		ClickRowElement(secondRow);

		// Use a real item tap to wait out any queued activation from the footer.
		WaitForLog("Command:A;Tapped:A@3/G2");
	}

	void ClickRowElement(string automationId)
	{
		ClickRowElement(App.WaitForElementAndGetRect(automationId));
	}

	void ClickRowElement(System.Drawing.Rectangle bounds)
	{
		var (x, y) = GetScreenCenter(bounds);
		App.Click(x, y);
	}

	(int X, int Y) GetScreenCenter(System.Drawing.Rectangle bounds)
	{
		// WinAppDriver reports element bounds relative to the window; mouse clicks use screen coordinates.
		var origin = ((AppiumApp)App).Driver.Manage().Window.Position;
		return (origin.X + bounds.CenterX(), origin.Y + bounds.CenterY());
	}

	[TestCase("ModeSingle")]
	[TestCase("ModeMultiple")]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 1)]
	public void SpaceActivatesTheFocusedRowOnlyOnceAndDoesNotActivateFromAChild(string mode)
	{
		const string rowLog = "Selection:B;Command:B;Tapped:B@1";
		ResetPage();
		App.Tap("UseItems2WithCommandAndEvent");
		App.Tap(mode);
		App.WaitForElement("InnerB");
		App.Tap("FocusRowForSpace");
		Assert.That(App.WaitForTextEqualToElement("SpaceStatus", "Space:RowFocused"), Is.True);

		try
		{
			SendSpace(true);
			WaitForLog(rowLog);
			SendSpace(true);
			Assert.That(App.WaitForTextEqualToElement("SpaceStatus", "Space:Repeated"), Is.True);
		}
		finally
		{
			SendSpace(false);
		}

		App.Tap("FocusChildForSpace");
		Assert.That(App.WaitForTextEqualToElement("SpaceStatus", "Space:ChildFocused"), Is.True);

		// WinUI can toggle Multiple selection on the repeated key without activating the item.
		var afterRepeat = App.FindElement("EventLog").GetText() ?? string.Empty;
		var expectedAfterRow = "Log:" + rowLog;
		if (mode == "ModeMultiple")
			Assert.That(afterRepeat, Is.EqualTo(expectedAfterRow).Or.EqualTo(expectedAfterRow + ";Selection:"));
		else
			Assert.That(afterRepeat, Is.EqualTo(expectedAfterRow));

		try
		{
			SendSpace(true);
		}
		finally
		{
			SendSpace(false);
		}

		WaitForLog(afterRepeat["Log:".Length..] + ";Inner:B");
	}

	void SendSpace(bool down) =>
		((AppiumApp)App).Driver.ExecuteScript("windows: keys", new Dictionary<string, object>
		{
			["actions"] = new[] { new Dictionary<string, object> { ["virtualKeyCode"] = 0x20, ["down"] = down } }
		});
#endif

#if WINDOWS || MACCATALYST
	[TestCase("ModeSingle")]
	[TestCase("ModeMultiple")]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 1)]
	public void DoubleClickActivatesBothTapsWithSelectionEnabled(string mode)
	{
		ResetPage();
		App.Tap("UseCommandAndEvent");
		App.Tap(mode);

		DoubleClickRow("ItemC");
		// A later activation flushes queued delivery; native selection order can differ.
		ActivateAtCenter("ItemA");
		Assert.That(App.WaitForTextToBePresentInElement("EventLog", "Tapped:A@0"), Is.True);
		var log = App.FindElement("EventLog").GetText() ?? string.Empty;
		Assert.That(log["Log:".Length..].Split(';').Where(entry => !entry.StartsWith("Selection:", StringComparison.Ordinal)),
			Is.EqualTo(new[] { "Command:C", "Tapped:C@2", "Command:C", "Tapped:C@2", "Command:A", "Tapped:A@0" }));
	}

	void DoubleClickRow(string automationId)
	{
#if WINDOWS
		var (x, y) = GetPointerCenter(automationId);
		App.DoubleClickCoordinates(x, y);
#else
		App.WaitForElement(automationId);
		App.DoubleClick(automationId);
#endif
	}
#endif

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 1)]
	public void ItemTappedFollowsSelectionAndDeselectionInSelectionModeMultiple()
	{
		ResetPage();
		App.Tap("ModeMultiple");

		App.Tap("ItemA");
		WaitForLog("Selection:A;Tapped:A@0");

#if MACCATALYST
		// On Mac Catalyst a plain click replaces the selection (https://github.com/dotnet/maui/issues/18028): UIKit
		// deselects A and selects B, which is still a single tap
		App.Tap("ItemB");
		WaitForLog("Selection:A;Tapped:A@0;Selection:;Selection:B;Tapped:B@1");
#else
		App.Tap("ItemB");
		WaitForLog("Selection:A;Tapped:A@0;Selection:A,B;Tapped:B@1");

		// Deselecting is also a tap
		App.Tap("ItemA");
		WaitForLog("Selection:A;Tapped:A@0;Selection:A,B;Tapped:B@1;Selection:B;Tapped:A@0");
#endif
	}

	[TestCase("ModeNone", "")]
	[TestCase("ModeSingle", "Selection:A;")]
	[TestCase("ModeMultiple", "Selection:A;")]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 1)]
	public void ChildPointerActionsDoNotActivateTheCollection(string mode, string selectionLog)
	{
		ResetPage();
		EnableChildPointerScenario();
		App.Tap(mode);

		ActivateAtCenter("InnerB");
		ActivateAtCenter("GestureC");
		ActivateAtCenter("ItemA");
#if WINDOWS
		// WinUI can select the gesture's row without raising ItemTapped or its command.
		selectionLog = mode switch
		{
			"ModeSingle" => "Selection:C;Selection:A;",
			"ModeMultiple" => "Selection:C;Selection:C,A;",
			_ => selectionLog,
		};
#endif
		WaitForLog($"Inner:B;Gesture:C;{selectionLog}Command:A;Tapped:A@0");
	}

	void EnableChildPointerScenario()
	{
#if WINDOWS
		App.Tap("UseItems2WithCommandAndEvent");
#else
		App.Tap("UseCommandAndEvent");
#endif
	}

	void ActivateAtCenter(string automationId)
	{
		var (x, y) = GetPointerCenter(automationId);
#if WINDOWS || MACCATALYST
		App.Click(x, y);
#else
		App.TapCoordinates(x, y);
#endif
	}

	(int X, int Y) GetPointerCenter(string automationId)
	{
		var bounds = App.WaitForElementAndGetRect(automationId);
#if WINDOWS
		return GetScreenCenter(bounds);
#else
		return (bounds.CenterX(), bounds.CenterY());
#endif
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 1)]
	public void GroupedItemIndexMatchesListView()
	{
		ResetPage();
		App.Tap("Grouped");

		// G1 header = 0, A = 1, B = 2, G2 header = 3, C = 4, D = 5
		App.Tap("ItemD");
		WaitForLog("Selection:D;Tapped:D@5/G2");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 1)]
	public void ItemsAreNotInteractiveInSelectionModeNoneWithoutItemTappedHandlers()
	{
		ResetPage();
		App.Tap("ModeNone");
		App.Tap("Unsubscribe");

		App.Tap("ItemA");
		App.Tap("InnerB");
		WaitForLog("Inner:B");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 1)]
	public void RepeatedItemsReportTheTappedRow()
	{
		ResetPage();
		App.Tap("Duplicates");

		App.WaitForElement("ItemA");
		var rows = App.FindElements("ItemA");
		Assert.That(rows, Has.Count.EqualTo(2));
		rows.Last().Tap();
		WaitForLog("Selection:A;Tapped:A@2");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 1)]
	public void ItemTappedIsRaisedWithoutAnItemTemplate()
	{
		ResetPage();
		App.Tap("NoTemplate");

		// Without an item template the rows only show the items' text
		App.WaitForElement("Plain2").Tap();
		WaitForLog("Selection:Plain2;Tapped:Plain2@1");

		TapAgain("Plain2");
		WaitForLog("Selection:Plain2;Tapped:Plain2@1;Tapped:Plain2@1");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 1)]
	public void ItemTappedCommandReceivesTheTappedItem()
	{
		ResetPage();
		App.Tap("ModeNone");
		App.Tap("UseCommand");

		App.Tap("ItemB");
		WaitForLog("Command:B");
	}

	// Wait out the double-click interval, so that tapping the same item again is a second tap rather than a
	// double click; on Mac Catalyst UIKit reports a double click on an item as three selection changes
	void TapAgain(string element)
	{
		Thread.Sleep(600);
		App.WaitForElement(element).Tap();
	}

	void ResetPage()
	{
		App.WaitForElement("Reset");
		App.Tap("Reset");
		WaitForLog(string.Empty);
	}

	void WaitForLog(string expected)
	{
		expected = "Log:" + expected;
		var log = string.Empty;

		for (var attempt = 0; attempt < 20; attempt++)
		{
			log = App.FindElement("EventLog").GetText() ?? string.Empty;

			if (log == expected)
			{
				return;
			}

			Thread.Sleep(250);
		}

		Assert.That(log, Is.EqualTo(expected));
	}
}
