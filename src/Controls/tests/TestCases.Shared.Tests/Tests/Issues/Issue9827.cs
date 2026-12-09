#if ANDROID // Nested scroll chaining from a CollectionView into its ScrollView is Android-specific.
using System.Drawing;
using System.Globalization;
using NUnit.Framework;
using OpenQA.Selenium.Appium.Interactions;
using OpenQA.Selenium.Interactions;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue9827 : _IssuesUITest
{
	const int LastScrollableItemIndex = 29;
	const int NearEndFirstItemIndex = 18;
	const string PageScrollViewId = "Issue9827PageScrollView";
	const string PageScrollYLabelId = "Issue9827PageScrollY";
	const string FirstVisibleItemLabelId = "Issue9827FirstVisibleItem";
	const string LastVisibleItemLabelId = "Issue9827LastVisibleItem";
	const string InnerScrollYLabelId = "Issue9827InnerScrollY";
	const string RefreshCountLabelId = "Issue9827RefreshCount";
	const string PageRefreshCountLabelId = "Issue9827PageRefreshCount";
	const string ListRemainingLabelId = "Issue9827ListRemainingPx";
	const string UsePageRefreshViewButtonId = "Issue9827UsePageRefreshView";
	const string ScrollListToEndButtonId = "Issue9827ScrollListToEnd";
	const string ScrollListNearEndButtonId = "Issue9827ScrollListNearEnd";
	const string ScrollPageButtonId = "Issue9827ScrollPage";
	const string UseRefreshViewButtonId = "Issue9827UseRefreshView";
	const string UseInnerScrollViewButtonId = "Issue9827UseInnerScrollView";
	const string EnableIsolationButtonId = "Issue9827EnableIsolation";
	const string ScrollableListId = "Issue9827ScrollableList";
	const string FittingListId = "Issue9827FittingList";

	public Issue9827(TestDevice testDevice) : base(testDevice)
	{
	}

	protected override bool ResetAfterEachTest => true;

	public override string Issue => "[Android] Scrolls conflicts with nested ScrollView(s) (CarouselView, CollectionView, ListView)";

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 2)]
	public void DraggingScrollableListPastItsEndDoesNotScrollPage()
	{
		EnableIsolation();
		ScrollListToEnd();

		SlowDragWithin(ScrollableListId, fromYRatio: 0.85, toYRatio: 0.15);

		AssertStays(PageScrollYLabelId, 0);
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 2)]
	public void DraggingScrollableListPastItsStartDoesNotScrollPage()
	{
		EnableIsolation();
		ScrollPageTo100();

		SlowDragWithin(ScrollableListId, fromYRatio: 0.15, toYRatio: 0.85);

		AssertStays(PageScrollYLabelId, 100);
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 2)]
	public void FlingPastScrollableListEndDoesNotScrollPage()
	{
		EnableIsolation();
		App.WaitForElement(ScrollableListId);
		App.Tap(ScrollListNearEndButtonId);
		App.RetryAssert(() => Assert.That(GetNumber(FirstVisibleItemLabelId), Is.EqualTo(NearEndFirstItemIndex)));

		const double fromYRatio = 0.7;
		const double toYRatio = 0.3;
		var fingerTravel = (int)(GetVisibleRect(ScrollableListId).Height * (fromYRatio - toYRatio));
		Assert.That(GetNumber(ListRemainingLabelId), Is.GreaterThan(fingerTravel), "The finger must lift before the list reaches its end, so only the fling can reach it.");

		DragWithin(ScrollableListId, fromYRatio, toYRatio, TimeSpan.FromMilliseconds(60), TimeSpan.Zero);

		App.RetryAssert(() => Assert.That(GetNumber(ListRemainingLabelId), Is.EqualTo(0), "The fling should carry the list to its end."));
		AssertStays(PageScrollYLabelId, 0);
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 2)]
	public void DraggingListWhoseItemsFitScrollsPage()
	{
		EnableIsolation();
		App.WaitForElement(FittingListId);

		SlowDragWithin(FittingListId, fromYRatio: 0.8, toYRatio: 0.2);

		App.RetryAssert(() => Assert.That(GetNumber(PageScrollYLabelId), Is.GreaterThan(20)));
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 2)]
	public void PullingScrollableListInRefreshViewRefreshesWithoutScrollingPage()
	{
		EnableIsolation();
		App.WaitForElement(UseRefreshViewButtonId);
		App.Tap(UseRefreshViewButtonId);
		App.WaitForElement(ScrollableListId);
		ScrollPageTo100();

		SlowDragWithin(ScrollableListId, fromYRatio: 0.1, toYRatio: 0.95);

		App.RetryAssert(() => Assert.That(GetNumber(RefreshCountLabelId), Is.GreaterThan(0), "The RefreshView around the list should still get the pull."));
		AssertStays(PageScrollYLabelId, 100);
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 2)]
	public void PullingScrollableListPassesPullToRefreshViewAroundPage()
	{
		EnableIsolation();
		App.WaitForElement(UsePageRefreshViewButtonId);
		App.Tap(UsePageRefreshViewButtonId);
		App.WaitForElement(ScrollableListId);

		SlowDragWithin(ScrollableListId, fromYRatio: 0.1, toYRatio: 0.95);

		App.RetryAssert(() => Assert.That(GetNumber(PageRefreshCountLabelId), Is.GreaterThan(0), "The page ScrollView should pass the list's pull on to the RefreshView around it."));
		AssertStays(PageScrollYLabelId, 0);
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 2)]
	public void DraggingScrollableListPastItsEndDoesNotScrollEnclosingScrollViews()
	{
		EnableIsolation();
		App.WaitForElement(UseInnerScrollViewButtonId);
		App.Tap(UseInnerScrollViewButtonId);
		App.WaitForElement(ScrollableListId);
		ScrollListToEnd();

		SlowDragWithin(ScrollableListId, fromYRatio: 0.85, toYRatio: 0.15);

		AssertStays(PageScrollYLabelId, 0);
		Assert.That(GetNumber(InnerScrollYLabelId), Is.EqualTo(0), "The inner ScrollView around the list should not scroll either.");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 2)]
	public void DraggingScrollableListPastItsEndScrollsPageByDefault()
	{
		ScrollListToEnd();

		SlowDragWithin(ScrollableListId, fromYRatio: 0.85, toYRatio: 0.15);

		App.RetryAssert(() => Assert.That(GetNumber(PageScrollYLabelId), Is.GreaterThan(20), "Without opting in, the page should scroll as before."));
	}

	void EnableIsolation()
	{
		App.WaitForElement(EnableIsolationButtonId);
		App.Tap(EnableIsolationButtonId);
	}

	void ScrollListToEnd()
	{
		App.WaitForElement(ScrollableListId);
		App.Tap(ScrollListToEndButtonId);
		App.RetryAssert(() => Assert.That(GetNumber(LastVisibleItemLabelId), Is.EqualTo(LastScrollableItemIndex)));
	}

	void ScrollPageTo100()
	{
		App.WaitForElement(ScrollableListId);
		App.Tap(ScrollPageButtonId);
		App.RetryAssert(() => Assert.That(GetNumber(PageScrollYLabelId), Is.EqualTo(100)));
		Assert.That(GetNumber(FirstVisibleItemLabelId), Is.EqualTo(0));
	}

	void AssertStays(string labelId, int expected)
	{
		// Give a chained fling time to settle before reading the position.
		Thread.Sleep(1500);
		Assert.That(GetNumber(labelId), Is.EqualTo(expected), "Scrolling inside a scrollable CollectionView should not scroll the ScrollView around it.");
	}

	// Drags slowly and holds before lifting the finger, so the gesture ends without a fling.
	void SlowDragWithin(string automationId, double fromYRatio, double toYRatio) =>
		DragWithin(automationId, fromYRatio, toYRatio, TimeSpan.FromMilliseconds(1000), TimeSpan.FromMilliseconds(500));

	Rectangle GetVisibleRect(string automationId) =>
		Intersect(App.WaitForElement(automationId).GetRect(), App.WaitForElement(PageScrollViewId).GetRect());

	void DragWithin(string automationId, double fromYRatio, double toYRatio, TimeSpan moveDuration, TimeSpan holdBeforeRelease)
	{
		var rect = GetVisibleRect(automationId);
		var x = rect.X + (rect.Width / 2);
		var fromY = rect.Y + (int)(rect.Height * fromYRatio);
		var toY = rect.Y + (int)(rect.Height * toYRatio);

		var touch = new OpenQA.Selenium.Appium.Interactions.PointerInputDevice(PointerKind.Touch);
		var drag = new ActionSequence(touch, 0);
		drag.AddAction(touch.CreatePointerMove(CoordinateOrigin.Viewport, x, fromY, TimeSpan.Zero));
		drag.AddAction(touch.CreatePointerDown(PointerButton.TouchContact));
		drag.AddAction(touch.CreatePointerMove(CoordinateOrigin.Viewport, x, toY, moveDuration));
		drag.AddAction(touch.CreatePause(holdBeforeRelease));
		drag.AddAction(touch.CreatePointerUp(PointerButton.TouchContact));
		((AppiumApp)App).Driver.PerformActions([drag]);
	}

	static Rectangle Intersect(Rectangle a, Rectangle b)
	{
		var result = Rectangle.Intersect(a, b);
		return result.IsEmpty ? a : result;
	}

	int GetNumber(string automationId) =>
		int.Parse(App.FindElement(automationId).GetText() ?? "0", CultureInfo.InvariantCulture);
}
#endif
