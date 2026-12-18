#if IOS
using NUnit.Framework;
using OpenQA.Selenium.Appium.Interactions;
using OpenQA.Selenium.Interactions;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue33037NonShell : _IssuesUITest
{
	const string Title = "Large Title Demo";

	public Issue33037NonShell(TestDevice device) : base(device) { }

	public override string Issue => "iOS Large Title display disappears when scrolling in non-Shell NavigationPage";

	[TestCase("Reporter")]
	[TestCase("Nested")]
	[TestCase("Table")]
	[TestCase("FullHeightWrappers")]
	[Category(UITestCategories.Navigation)]
	public void LargeTitleCollapsesAndRestoresWithoutMovingTheList(string scenario)
	{
		Open(scenario);
		try
		{
			var expanded = GetTitle(expanded: true);
			var list = App.WaitForElement("Scroller").GetRect();
			Assert.That(list.Y, Is.LessThan(expanded.Y));
			var firstRow = App.WaitForElement("Item 0").GetRect();
			var firstRowY = firstRow.Y;
			Assert.That(firstRowY, Is.InRange(expanded.Bottom - 2, expanded.Bottom + 50));

			var x = list.CenterX();
			var y = expanded.Bottom + 50;
			var bottom = Math.Min(list.Bottom, App.WaitForElement("CloseScenario").GetRect().Top);
			var wrapped = scenario == "FullHeightWrappers";
			if (wrapped)
			{
				var expandedBar = GetNavigationBar(expanded);
				DragWithoutFling(x, bottom - 24, y);
				var collapsed = GetTitle(expanded: false, expandedFrame: expanded);
				var collapsedBar = GetNavigationBar(collapsed);
				Assert.That(collapsedBar.Height, Is.LessThan(expandedBar.Height));
				Assert.That(collapsed.Bottom, Is.LessThanOrEqualTo(collapsedBar.Bottom));
			}
			else
			{
				App.DragCoordinates(x, y + (bottom - y) / 3, x, y);
				GetTitle(expanded: false);
			}
			AssertStableList(list);

			for (var i = 0; i < 3; i++)
			{
				App.DragCoordinates(x, y, x, y + 40);
				AssertValidTitle(expanded, wrapped);
				AssertStableList(list);
				App.DragCoordinates(x, y + 40, x, y);
				AssertValidTitle(expanded, wrapped);
				AssertStableList(list);
			}

			ReturnToTop(list, expanded, wrapped);
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[TestCase("Nested", false)]
	[TestCase("Nested", true)]
	[TestCase("NestedCompatibility", false)]
	[TestCase("NestedCompatibility", true)]
	[Category(UITestCategories.Navigation)]
	public void LargeTitleSurvivesRotationUnderAFullScreenCover(string scenario, bool collapse)
	{
		Open(scenario);
		try
		{
			var expanded = GetTitle(expanded: true);
			var list = App.WaitForElement("Scroller").GetRect();
			if (collapse)
				App.ScrollDown("Scroller", ScrollStrategy.Gesture, swipePercentage: 0.8, withInertia: false);
			var before = GetTitle();
			Assert.That(before.Height, collapse ? Is.LessThan(30) : Is.GreaterThan(30));

			App.SetOrientationLandscape();
			App.WaitForElement("Cover").Click();
			App.WaitForElement("DismissCover");
			App.SetOrientationPortrait();
			App.WaitForElement("DismissCover").Click();

			var after = GetTitle();
			Assert.That(after.Height, Is.EqualTo(before.Height).Within(2));
			Assert.That(after.Y, Is.EqualTo(before.Y).Within(2));
			ReturnToTop(list, expanded);
		}
		finally
		{
			App.SetOrientationPortrait();
			if (App.FindElements("DismissCover").Any())
				App.WaitForElement("DismissCover").Click();
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[TestCase("Explicit")]
	[TestCase("NestedExplicit")]
	[TestCase("Header")]
	[TestCase("Multiple")]
	[TestCase("Opaque")]
	[TestCase("Margin")]
	[TestCase("MaximumHeight")]
	[TestCase("MaximumWrapperHeight")]
	[TestCase("SplitWrapper")]
	[Category(UITestCategories.Navigation)]
	public void IneligibleLayoutsKeepTheirExistingSafeArea(string scenario)
	{
		Open(scenario);
		try
		{
			var expanded = GetTitle(expanded: true);
			var list = App.WaitForElement("Scroller").GetRect();
			var gap = list.Y - GetNavigationBar(expanded).Bottom;
			Assert.That(list.Y, Is.GreaterThanOrEqualTo(expanded.Bottom - 2));
			if (scenario == "Header")
				Assert.That(list.Y, Is.GreaterThanOrEqualTo(App.WaitForElement("Header").GetRect().Bottom - 2));
			AssertUnadjustedGridCell(scenario, list);
			if (scenario == "SplitWrapper")
			{
				var footer = App.WaitForElement("CloseScenario").GetRect();
				Assert.That(list.Bottom, Is.EqualTo((list.Y + footer.Y) / 2.0).Within(2));
			}
			App.ScrollDown("Scroller", ScrollStrategy.Gesture, swipePercentage: 0.3, withInertia: false);
			var after = GetTitle();
			Assert.That(after.Height, Is.EqualTo(expanded.Height).Within(2));
			var listAfter = App.WaitForElement("Scroller").GetRect();
			Assert.That(listAfter.Y, Is.GreaterThanOrEqualTo(after.Bottom - 2));
			if (scenario is not ("Multiple" or "MaximumHeight" or "MaximumWrapperHeight"))
				Assert.That(listAfter.Y - GetNavigationBar(after).Bottom, Is.EqualTo(gap).Within(2));
			AssertUnadjustedGridCell(scenario, listAfter);
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	void AssertUnadjustedGridCell(string scenario, System.Drawing.Rectangle list)
	{
		// UIKit can resize the safe grid row while scrolling, so compare with a sibling in that row.
		if (scenario == "Multiple")
		{
			var second = App.WaitForElement("SecondScroller").GetRect();
			var rowTop = App.WaitForElement("SafeRowTop").GetRect().Y;
			Assert.That(list.Y, Is.EqualTo(rowTop).Within(2));
			Assert.That(second.Y, Is.EqualTo(rowTop).Within(2));
			Assert.That(second.Height, Is.EqualTo(list.Height).Within(2));
		}
		else if (scenario is "MaximumHeight" or "MaximumWrapperHeight")
		{
			Assert.That(list.Height, Is.EqualTo(240).Within(2));
			var cellCenter = App.WaitForElement("CellCenter").GetRect().CenterY();
			Assert.That(list.CenterY(), Is.EqualTo(cellCenter).Within(2));
		}
	}

	[TestCase("CustomList", false)]
	[TestCase("CustomScrollList", true)]
	[Category(UITestCategories.Navigation)]
	public void CustomListHandlerKeepsItsSafeArea(string scenario, bool scrollMenu)
	{
		Open(scenario, waitForScroller: false, scrollMenu: scrollMenu);
		try
		{
			var expanded = GetTitle(expanded: true);
			var container = App.WaitForElement("Scroller").GetRect();
			Assert.That(container.Y, Is.GreaterThanOrEqualTo(expanded.Bottom - 2));
			if (scenario == "CustomScrollList")
			{
				App.WaitForElement("SampleCustomScroll").Click();
				Assert.That(App.WaitForElement("SampleCustomScroll").GetText(), Is.EqualTo("Preserved custom coordinates"));
			}
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[TestCase("Never")]
	[TestCase("Hidden")]
	[Category(UITestCategories.Navigation)]
	public void OptingOutOfTheLargeNavigationBarKeepsContentVisible(string scenario)
	{
		Open(scenario);
		try
		{
			var first = App.WaitForElement("Item 0").GetRect();
			if (scenario == "Never")
			{
				var title = GetTitle();
				Assert.That(title.Height, Is.LessThan(30));
				Assert.That(first.Y, Is.GreaterThanOrEqualTo(title.Bottom - 2));
			}
			else
			{
				Assert.That(App.FindElements(Title), Is.Empty);
				Assert.That(first.Y, Is.GreaterThan(0));
			}
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[TestCase("Dynamic")]
	[TestCase("NestedDynamic")]
	[Category(UITestCategories.Navigation)]
	public void ExplicitSafeAreaCanTakeAndReleaseOwnershipAfterDelegation(string scenario)
	{
		Open(scenario, scrollMenu: scenario == "NestedDynamic");
		try
		{
			var expanded = GetTitle(expanded: true);
			Assert.That(App.WaitForElement("Scroller").GetRect().Y, Is.LessThanOrEqualTo(2));
			App.WaitForElement("ToggleSafeArea").Click();
			App.WaitForElement(
				() => App.FindElements("Scroller").FirstOrDefault(e => e.GetRect().Y >= expanded.Bottom - 2),
				"Setting the default safe area explicitly must move the list below the large title.");
			Assert.That(App.WaitForElement("Item 0").GetRect().Y, Is.GreaterThanOrEqualTo(expanded.Bottom - 2));

			App.WaitForElement("ToggleSafeArea").Click();
			App.WaitForElement(
				() => App.FindElements("Scroller").FirstOrDefault(e => e.GetRect().Y <= 2),
				"Clearing the explicit default must restore the list under the large title.");
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[TestCase("TemplateSafeArea")]
	[TestCase("PresenterSafeArea")]
	[TestCase("NestedPresenterSafeArea")]
	[TestCase("DirectPresenterSafeArea")]
	[Category(UITestCategories.Navigation)]
	public void ClearingTemplateRootSafeAreaRestoresLargeTitleScrolling(string scenario)
	{
		Open(scenario, scrollMenu: true);
		try
		{
			var expanded = GetTitle(expanded: true);
			Assert.That(App.WaitForElement("Scroller").GetRect().Y, Is.GreaterThanOrEqualTo(expanded.Bottom - 2));

			App.WaitForElement("ClearTemplateSafeArea").Click();
			Assert.That(WaitForTemplateClearResult(), Is.EqualTo("List at adjusted top"));
			App.WaitForElement(
				() => App.FindElements("Scroller").FirstOrDefault(e => e.GetRect().Y <= 2),
				"Clearing the template root's explicit default must restore the list under the large title.");
			App.WaitForElement(
				() => App.FindElements("Item 0").FirstOrDefault(e => e.GetRect().Y >= expanded.Bottom - 2 &&
					e.GetRect().Y <= expanded.Bottom + 50),
				"After UIKit adjusts the table inset, the first row must rest below the expanded title.");

			App.ScrollDown("Scroller", ScrollStrategy.Gesture, swipePercentage: 0.3, withInertia: false);
			GetTitle(expanded: false);
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	string? WaitForTemplateClearResult() => App.WaitForElement(
		() => App.FindElements("ClearTemplateSafeArea").FirstOrDefault(e =>
			e.GetText() is not ("Clear safe area" or "Waiting for list registration")),
		"The app should report the list position after clearing the safe area.").GetText();

	[Test]
	[Category(UITestCategories.Navigation)]
	public void ClearingTemplateRootSafeAreaDoesNotResetAScrolledList()
	{
		Open("TemplateSafeArea", scrollMenu: true);
		try
		{
			var expanded = GetTitle(expanded: true);
			var list = App.WaitForElement("Scroller").GetRect();
			var firstRow = App.WaitForElement("Item 0").GetRect();
			Assert.That(list.Y, Is.GreaterThanOrEqualTo(expanded.Bottom - 2));

			DragWithoutFling(list.CenterX(), list.Bottom - 24, firstRow.CenterY());
			App.WaitForElement("ClearTemplateSafeArea").Click();
			Assert.That(WaitForTemplateClearResult(), Is.EqualTo("List stayed scrolled"));
			App.WaitForElement(
				() => App.FindElements("Scroller").FirstOrDefault(e => e.GetRect().Y <= 2),
				"Clearing the template root's explicit default must restore the list under the large title without resetting its position.");
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[Test]
	[Category(UITestCategories.Navigation)]
	public void RegistrationPreservesAListOffsetRequestedByAScrolledSubscriber()
	{
		Open("RegistrationOffset", waitForScroller: false, scrollMenu: true);
		try
		{
			GetTitle(expanded: true);
			App.WaitForElement("SampleRegistrationOffset").Click();
			Assert.That(App.WaitForElement("SampleRegistrationOffset").GetText(), Is.EqualTo("Requested offset survived"));
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[Test]
	[Category(UITestCategories.Navigation)]
	public void RevealingAListWithoutRelayoutAllowsTheLargeTitleToCollapse()
	{
		Open("RevealList", waitForScroller: false);
		try
		{
			GetTitle(expanded: true);
			App.WaitForElement("RevealScroller").Click();
			App.WaitForElement("Item 0");
			Assert.That(App.WaitForElement("Scroller").GetRect().Y, Is.LessThanOrEqualTo(2));
			App.ScrollDown("Scroller", ScrollStrategy.Gesture, swipePercentage: 0.3, withInertia: false);
			Assert.That(GetTitle().Height, Is.LessThan(30));
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[Test]
	[Category(UITestCategories.Navigation)]
	public void ListDoesNotReplaceTheAppSelectedScrollHost()
	{
		Open("AppScrollHost", waitForScroller: false);
		try
		{
			App.WaitForElement("ShowList").Click();
			App.WaitForElement("Scroller");
			CheckHost("List selected");

			App.WaitForElement("SelectAppScroller").Click();
			App.WaitForNoElement("Scroller");
			CheckHost("App selected");

			App.WaitForElement("ShowList").Click();
			var list = App.WaitForElement("Scroller").GetRect();
			CheckHost("App selected");
			Assert.That(list.Y, Is.GreaterThanOrEqualTo(GetTitle().Bottom - 2));
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}

		void CheckHost(string expected)
		{
			App.WaitForElement("CheckScrollHost").Click();
			Assert.That(App.WaitForElement("CheckScrollHost").GetText(), Is.EqualTo(expected));
		}
	}

	[TestCase("AppRegisteredList", "Never")]
	[TestCase("AppChangesInset", "ScrollableAxes")]
	[TestCase("AppRemovesChangedInset", "ScrollableAxes")]
	[Category(UITestCategories.Navigation)]
	public void ListPreservesAppInsetModeWhenDelegationEnds(string scenario, string expectedBehavior)
	{
		Open(scenario, waitForScroller: false, scrollMenu: true);
		try
		{
			var expanded = GetTitle(expanded: true);
			App.WaitForElement("RegisterList").Click();
			Assert.That(App.WaitForElement("RegisteredListStatus").GetText(), Is.EqualTo("List registered"));
			App.WaitForElement(
				() => App.FindElements("Scroller").FirstOrDefault(e => e.GetRect().Y < expanded.Y),
				"The app-registered list must participate in large-title delegation.");
			CheckHost("Always");

			App.WaitForElement("OptOutOfDelegation").Click();
			if (scenario == "AppRemovesChangedInset")
			{
				App.WaitForNoElement("Scroller");
				Assert.That(App.WaitForElement("RegisteredListStatus").GetText(), Is.EqualTo(expectedBehavior));
				return;
			}

			App.WaitForElement(
				() => App.FindElements("Scroller").FirstOrDefault(e => e.GetRect().Y >= expanded.Bottom - 2),
				"Explicit safe area must move the list below the large title.");

			CheckHost(expectedBehavior);
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}

		void CheckHost(string expected)
		{
			App.WaitForElement("CheckScrollHost").Click();
			Assert.That(App.WaitForElement("RegisteredListStatus").GetText(), Is.EqualTo(expected));
		}
	}

	[Test]
	[Category(UITestCategories.Navigation)]
	public void VisibleListReturnsToSafeAreaWhenAppDisablesNativeInset()
	{
		App.SetOrientationPortrait();
		Open("KeepListAfterInsetChange", scrollMenu: true);
		try
		{
			GetTitle(expanded: true);
			for (var pass = 1; pass <= 2; pass++)
			{
				App.WaitForElement("ChangeListInsetMode").Click();
				var status = App.WaitForElement(
					() => App.FindElements("InsetModeStatus").FirstOrDefault(e =>
						e.GetText()?.StartsWith("Expected ", StringComparison.Ordinal) == true ||
						e.GetText() == $"Safe layout {pass}" || e.GetText() == $"Unsafe layout {pass}"),
					$"The native host must report layout pass {pass} after the app changes the inset mode.");
				Assert.That(status.GetText(), Is.EqualTo($"Safe layout {pass}"));
				Assert.That(App.WaitForElement("Item 0").GetRect().Y, Is.GreaterThanOrEqualTo(GetTitle().Bottom - 2));
			}

			App.WaitForElement("ChangeListInsetMode").Click();
			var restored = App.WaitForElement(
				() => App.FindElements("InsetModeStatus").FirstOrDefault(e =>
					e.GetText()?.StartsWith("Expected ", StringComparison.Ordinal) == true ||
					e.GetText() is "List registered again" or "List not registered again"),
				"The native host must report whether the original list was registered again.");
			Assert.That(restored.GetText(), Is.EqualTo("List registered again"));

			var expanded = GetTitle(expanded: true);
			var list = App.WaitForElement("Scroller").GetRect();
			DragWithoutFling(list.CenterX(), list.Bottom - 30, Math.Max(list.Top, expanded.Bottom) + 30);
			GetTitle(expanded: false);
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[Test]
	[Category(UITestCategories.Navigation)]
	public void ListPreservesTheScrollHostSelectedDuringInsetRegistration()
	{
		Open("InsetScrollHost", waitForScroller: false);
		try
		{
			GetTitle(expanded: true);
			App.WaitForElement("ShowList").Click();
			App.WaitForElement(
				() =>
				{
					var safeTop = App.FindElements("SafeRowTop").FirstOrDefault()?.GetRect().Y;
					return safeTop is { } y
						? App.FindElements("Scroller").FirstOrDefault(e => Math.Abs(e.GetRect().Y - y) <= 2)
						: null;
				},
				"The list must return to the top of its safe grid row after yielding to the app's scroll view.");

			App.WaitForElement("CheckScrollHost").Click();
			Assert.That(App.WaitForElement("CheckScrollHost").GetText(), Is.EqualTo("App selected"));
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[Test]
	[Category(UITestCategories.Navigation)]
	public void ListRemovedDuringInsetRegistrationIsNotSelected()
	{
		Open("RemoveDuringInset", waitForScroller: false, scrollMenu: true);
		try
		{
			GetTitle(expanded: true);
			App.WaitForElement("ShowList").Click();
			var status = App.WaitForElement(
				() => App.FindElements("InsetRemovalStatus").FirstOrDefault(e => e.GetText() != "Waiting for inset callback"),
				"The inset registration callback must synchronously remove the list.");
			Assert.That(status.GetText(), Is.EqualTo("Removed list was not registered"));
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[TestCase("RemoveDuringSize")]
	[TestCase("OptOutDuringSize")]
	[Category(UITestCategories.Navigation)]
	public void ListIsNotRegisteredWhenWrapperChangesDuringArrange(string scenario) =>
		CheckListRegistrationDuringArrange(scenario, "List was not registered");

	[Test]
	[Category(UITestCategories.Navigation)]
	public void ListRemainsRegisteredAfterReentrantArrange() =>
		CheckListRegistrationDuringArrange("ReenterDuringSize", "List stayed registered");

	[Test]
	[Category(UITestCategories.Navigation)]
	public void OutgoingListIsNotRegisteredOnPagePushedDuringArrange()
	{
		Open("PushDuringSize", waitForScroller: false, scrollMenu: true);
		try
		{
			GetTitle(expanded: true);
			App.WaitForElement("ShowList").Click();
			var status = App.WaitForElement(
				() => App.FindElements("PushDuringSizeStatus").FirstOrDefault(e => e.GetText() != "Waiting for outgoing arrange"),
				"The next page must be pushed synchronously during the outgoing arrange.");
			Assert.That(status.GetText(), Is.EqualTo("Outgoing list was not registered"));
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	void CheckListRegistrationDuringArrange(string scenario, string expectedStatus)
	{
		Open(scenario, waitForScroller: false, scrollMenu: true);
		try
		{
			var expanded = GetTitle(expanded: true);
			App.WaitForElement("ShowList").Click();
			var status = App.WaitForElement(
				() => App.FindElements("SizeRemovalStatus").FirstOrDefault(e => e.GetText() != "Waiting for stretched wrapper"),
				"The stretched wrapper's SizeChanged callback must run during the first eligible arrange.");
			Assert.That(status.GetText(), Is.EqualTo(expectedStatus));
			if (scenario == "OptOutDuringSize")
				App.WaitForElement(
					() => App.FindElements("Scroller").FirstOrDefault(e => e.GetRect().Y >= expanded.Bottom - 2),
					"The opted-out list must return below the large title.");
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[TestCase("Refresh", false)]
	[TestCase("TemplateRefresh", true)]
	[TestCase("PresenterRefresh", true)]
	[Category(UITestCategories.Navigation)]
	public void ListRefreshRequiresPullingPastAndReturnsToTheLargeTitleInset(string scenario, bool scrollMenu)
	{
		App.SetOrientationPortrait();
		Open(scenario, scrollMenu: scrollMenu);
		try
		{
			var expanded = GetTitle(expanded: true);
			var list = App.WaitForElement("Scroller").GetRect();
			Assert.That(list.Y, Is.LessThan(expanded.Y));
			var firstRowY = App.WaitForElement("Item 0").GetRect().Y;
			Assert.That(firstRowY, Is.InRange(expanded.Bottom - 2, expanded.Bottom + 50));
			Assert.That(App.WaitForElement("RefreshCount").GetText(), Is.EqualTo("Refreshes: 0"));

			var x = list.CenterX();
			App.WaitForElement("RefreshInsetTravel").Click();
			Assert.That(App.WaitForElement("RefreshInsetTravel").GetText(), Is.EqualTo("Scrolled within inset"));
			Assert.That(App.WaitForElement("RefreshCount").GetText(), Is.EqualTo("Refreshes: 0"));

			if (scenario is "TemplateRefresh" or "PresenterRefresh")
				App.WaitForElement("TemplateRefreshPull").Click();
			else
			{
				var firstRow = App.WaitForElement(
					() => App.FindElements("Item 0").FirstOrDefault(e => Math.Abs(e.GetRect().Y - firstRowY) <= 2),
					"The forward-travel sample must return the list to its resting position before the pull.").GetRect();
				var bottom = Math.Min(list.Bottom, App.WaitForElement("CloseScenario").GetRect().Top);
				DragWithoutFling(x, firstRow.CenterY(), bottom - 24);
			}
			App.WaitForElement(
				() => App.FindElements("RefreshCount").FirstOrDefault(e => e.GetText() == "Refreshes: 1"),
				"Pulling past the resting top should execute the refresh command.");

			App.WaitForElement("FinishRefresh").Click();
			App.WaitForElement(
				() => App.FindElements("Item 0").FirstOrDefault(e => Math.Abs(e.GetRect().Y - firstRowY) <= 2),
				"Finishing refresh should return the first row to its resting position below the large title.");
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[Test]
	[Category(UITestCategories.Navigation)]
	public void ManagedRefreshReturnsToTheRotatedInset()
	{
		App.SetOrientationPortrait();
		Open("ManagedRefresh", scrollMenu: true);
		try
		{
			var portraitWidth = App.WaitForElement("Scroller").GetRect().Width;
			App.WaitForElement("StartManagedRefresh").Click();
			App.WaitForElement(
				() => App.FindElements("ManagedRefreshStatus").FirstOrDefault(e => e.GetText() == "Refreshing"),
				"The native refresh should start before rotating.");
			App.SetOrientationLandscape();
			App.WaitForElement(
				() => App.FindElements("Scroller").FirstOrDefault(e => e.GetRect().Width > portraitWidth),
				"The list should complete its landscape layout before refresh ends.");
			App.WaitForElement("FinishManagedRefresh").Click();
			Assert.That(App.WaitForElement(
				() => App.FindElements("ManagedRefreshStatus").FirstOrDefault(e => e.GetText() != "Refreshing"),
				"The app should report the end of refresh.").GetText(), Is.EqualTo("Rested at the new inset"));
		}
		finally
		{
			App.SetOrientationPortrait();
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[Test]
	[Category(UITestCategories.Navigation)]
	public void SynchronouslyEndedManagedRefreshDoesNotScrollAfterCancellation()
	{
		App.SetOrientationPortrait();
		Open("ManagedRefresh", scrollMenu: true);
		try
		{
			var firstRowY = App.WaitForElement("Item 0").GetRect().Y;
			App.WaitForElement("QuickManagedRefresh").Click();
			CheckQuickRefresh("Inactive at rest", "Ready");
			Assert.That(App.WaitForElement("Item 0").GetRect().Y, Is.EqualTo(firstRowY).Within(2));

			App.ScrollDown("Scroller", ScrollStrategy.Gesture, swipePercentage: 0.65, withInertia: false);
			GetTitle(expanded: false);
			App.WaitForElement("QuickManagedRefresh").Click();
			CheckQuickRefresh("No deferred scroll", "Inactive at rest");
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}

		void CheckQuickRefresh(string expected, string previous)
		{
			var status = App.WaitForElement(
				() => App.FindElements("ManagedRefreshStatus").FirstOrDefault(e =>
					e.GetText() is { } text && text != previous && text != "Waiting for cancelled startup"),
				"The app should sample the list after the deferred startup.");
			Assert.That(status.GetText(), Is.EqualTo(expected));
		}
	}

	[Test]
	[Category(UITestCategories.Navigation)]
	public void ListScrolledReportsForwardTravelFromBelowTheLargeTitle()
	{
		Open("Refresh");
		try
		{
			App.WaitForElement("Item 0");
			App.WaitForElement("SampleScroll").Click();
			Assert.That(App.WaitForElement("SampleScroll").GetText(), Is.EqualTo("-8.00, 12.00"));
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[TestCase("AppSafeAreaList")]
	[TestCase("AppAlwaysList")]
	[TestCase("AppScrollableAxesList")]
	[TestCase("AppAutomaticList")]
	[TestCase("AppSafeAreaListNever")]
	[TestCase("AppBottomInsetListNever")]
	[TestCase("AppLeftInsetListNever")]
	[TestCase("AppRightInsetListNever")]
	[TestCase("UncontainedInsetListNever")]
	[TestCase("AppTopInsetTableNever")]
	[Category(UITestCategories.Navigation)]
	public void ListScrolledPreservesAnAppOwnedSafeAreaInset(string scenario)
	{
		Open(scenario, waitForScroller: false, scrollMenu: true);
		try
		{
			GetTitle(expanded: true);
			App.WaitForElement("ShowAppSafeAreaList").Click();
			Assert.That(App.WaitForElement("ShowAppSafeAreaList").GetText(), Is.EqualTo("List ready"));
			App.WaitForElement("Scroller");
			App.WaitForElement("SampleAppSafeAreaScroll").Click();
			Assert.That(App.WaitForElement("SampleAppSafeAreaScroll").GetText(),
				Is.EqualTo(scenario.EndsWith("Never", StringComparison.Ordinal) ? "Preserved disabled adjustment" : "Preserved native offset"));
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[Test]
	[Category(UITestCategories.Navigation)]
	public void ListRefreshWithDelegatedCustomInsetKeepsTheLegacyDragThreshold()
	{
		App.SetOrientationPortrait();
		Open("CustomInsetRefresh", scrollMenu: true);
		try
		{
			GetTitle(expanded: true);
			App.WaitForElement("SampleCustomInsetRefresh").Click();
			Assert.That(App.WaitForElement("SampleCustomInsetRefresh").GetText(), Is.EqualTo("Shallow: 0; deep: 1"));
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[Test]
	[Category(UITestCategories.Navigation)]
	public void ListRefreshWithDelegatedCustomInsetKeepsTheLegacyCompletionOffset()
	{
		App.SetOrientationPortrait();
		Open("CustomInsetRefreshEnd", scrollMenu: true);
		try
		{
			App.WaitForElement("CompleteCustomInsetRefresh").Click();
			Assert.That(App.WaitForElement("CustomInsetRefreshOffset").GetText(), Is.EqualTo("Refresh scroll Y: -1.00"));
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[Test]
	[Category(UITestCategories.Navigation)]
	public void ListRefreshWithoutScrollHostKeepsTheLegacyOffset()
	{
		Open("UnownedRefresh");
		try
		{
			App.WaitForElement("CompleteUnownedRefresh").Click();
			Assert.That(App.WaitForElement("RefreshOffset").GetText(), Is.EqualTo("Refresh offset: -1.00"));
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	[Test]
	[Category(UITestCategories.Navigation)]
	public void ListRefreshWithoutScrollHostKeepsTheLegacyDragThreshold()
	{
		App.SetOrientationPortrait();
		Open("UnownedRefresh");
		try
		{
			App.WaitForElement("SampleUnownedRefreshDrag").Click();
			Assert.That(App.WaitForElement("SampleUnownedRefreshDrag").GetText(), Is.EqualTo("Refreshes: 1"));
		}
		finally
		{
			App.WaitForElement("CloseScenario").Click();
		}
	}

	void Open(string scenario, bool waitForScroller = true, bool scrollMenu = false)
	{
		if (App is not AppiumIOSApp iosApp || !HelperExtensions.IsIOS26OrHigher(iosApp))
			Assert.Ignore("The fix is specific to iOS 26 and later.");
		if (scrollMenu)
			App.ScrollDown("LargeTitleScenarios", ScrollStrategy.Gesture, swipePercentage: 0.5, withInertia: false);
		App.WaitForElement(scenario).Click();
		if (waitForScroller)
			App.WaitForElement("Scroller");
	}

	[Test]
	[Category(UITestCategories.Navigation)]
	public void MovingAListToAnotherPageReleasesTheCachedPagesOwnership()
	{
		Open("Transfer");
		try
		{
			GetTitle(expanded: true);
			App.WaitForElement("TransferList").Click();
			var expanded = GetTitle(expanded: true, title: "Transferred list");
			Assert.That(App.WaitForElement("Scroller").GetRect().Y, Is.LessThanOrEqualTo(2));
			Assert.That(App.WaitForElement("Item 0").GetRect().Y, Is.GreaterThanOrEqualTo(expanded.Bottom - 2));
			App.ScrollDown("Scroller", ScrollStrategy.Gesture, swipePercentage: 0.3, withInertia: false);
			Assert.That(GetTitle(title: "Transferred list").Height, Is.LessThan(30));
			App.Back();
		}
		finally
		{
			if (App.FindElements("Transferred list").Any())
				App.Back();
			App.WaitForElement("CloseScenario").Click();
		}
	}

	void DragWithoutFling(int x, int fromY, int toY)
	{
		var finger = new OpenQA.Selenium.Appium.Interactions.PointerInputDevice(PointerKind.Touch);
		var sequence = new ActionSequence(finger, 0);
		sequence.AddAction(finger.CreatePointerMove(CoordinateOrigin.Viewport, x, fromY, TimeSpan.Zero));
		sequence.AddAction(finger.CreatePointerDown(PointerButton.TouchContact));
		sequence.AddAction(finger.CreatePointerMove(CoordinateOrigin.Viewport, x, toY, TimeSpan.FromMilliseconds(450)));
		sequence.AddAction(finger.CreatePause(TimeSpan.FromMilliseconds(150)));
		sequence.AddAction(finger.CreatePointerUp(PointerButton.TouchContact));
		((AppiumIOSApp)App).Driver.PerformActions([sequence]);
	}

	void ReturnToTop(System.Drawing.Rectangle list, System.Drawing.Rectangle expanded, bool allowRaisedTitle = false)
	{
		var x = list.CenterX();
		var bottom = Math.Min(list.Bottom, App.WaitForElement("CloseScenario").GetRect().Top);
		for (var i = 0; i < 3; i++)
			App.DragCoordinates(x, expanded.Bottom + 50, x, bottom - 50);
		var restored = GetTitle(expanded: true, expandedFrame: allowRaisedTitle ? expanded : null);
		Assert.That(restored.Y, Is.EqualTo(expanded.Y).Within(2));
		Assert.That(restored.Height, Is.EqualTo(expanded.Height).Within(2));
		Assert.That(App.WaitForElement("Item 0").GetRect().Y, Is.InRange(restored.Bottom - 2, restored.Bottom + 50));
		AssertStableList(list);
	}

	void AssertStableList(System.Drawing.Rectangle expected)
	{
		var actual = App.WaitForElement("Scroller").GetRect();
		Assert.That(actual.Y, Is.EqualTo(expected.Y).Within(2));
		Assert.That(actual.Height, Is.EqualTo(expected.Height).Within(2));
	}

	void AssertValidTitle(System.Drawing.Rectangle expanded, bool allowRaisedTitle)
	{
		var title = GetTitle();
		Assert.That(title.Height, Is.GreaterThan(0));
		Assert.That(title.Height < 30 && title.Y < expanded.Y - 5 ||
			title.Height > 30 && Math.Abs(title.Y - expanded.Y) <= 5 ||
			allowRaisedTitle && title.Bottom <= expanded.Top, Is.True,
			$"Malformed title geometry near the collapse threshold: {title}");
	}

	System.Drawing.Rectangle GetTitle(bool? expanded = null, string title = Title, System.Drawing.Rectangle? expandedFrame = null)
	{
		var element = App.WaitForElement(
			() => App.FindElements(title).OrderBy(e => e.GetRect().Height).FirstOrDefault(e =>
			{
				var frame = e.GetRect();
				// UIKit can move the large label into the compact bar instead of replacing it.
				return frame.Height is > 0 and < 50 && (expanded is null ||
					(expanded.Value ? frame.Height > 30 && (expandedFrame is null || Math.Abs(frame.Y - expandedFrame.Value.Y) <= 2) :
						frame.Height < 30 || expandedFrame is { } original && frame.Bottom <= original.Top));
			}),
			$"The navigation title '{title}' must remain visible in the {(expanded == true ? "expanded" : expanded == false ? "collapsed" : "current")} state.");
		return element.GetRect();
	}

	System.Drawing.Rectangle GetNavigationBar(System.Drawing.Rectangle title)
	{
		return App.Query.ByClass("XCUIElementTypeNavigationBar").Select(e => e.GetRect())
			.Where(rect => rect.Y <= title.Y && rect.Width > title.Width)
			.OrderBy(rect => rect.Height).First();
	}
}
#endif
