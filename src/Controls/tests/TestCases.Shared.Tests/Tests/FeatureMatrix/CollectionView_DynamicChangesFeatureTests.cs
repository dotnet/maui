using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests;
public class CollectionView_DynamicChangesFeatureTests : _GalleryUITest
{
	public const string DynamicChangesFeatureMatrix = "CollectionView Feature Matrix";
	public const string Options = "Options";
	public const string Apply = "Apply";

	public override string GalleryPageName => DynamicChangesFeatureMatrix;
	protected override string GallerySubPageButton => "DynamicButton";

	public CollectionView_DynamicChangesFeatureTests(TestDevice device)
		: base(device)
	{
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 3)]
	public void ValidateDynamicItemTemplateDisplayed()
	{
		ApplyOptions("ItemTemplateBasic", "ItemsSourceNone", "ItemsSourceObservableCollection");
		App.WaitForElement("DynamicItemTemplateLabel");
		App.WaitForElement("Banana");
		App.WaitForElement("Orange");

		WaitAndTap("ItemTemplateButton");
		App.WaitForElement("Template 1 - Apple");
		App.WaitForElement("Template 1 - Orange");
		// On Windows, item containers can retain the bare captions as their automation names.
		App.WaitForNoElement("DynamicItemTemplateLabel");

		WaitAndTap("ItemTemplateButton");
		App.WaitForElement("Template 2 - Apple");
		App.WaitForElement("Template 2 - Orange");
		WaitForNoText("Template 1 - Apple");
		WaitForNoText("Template 1 - Orange");
	}

#if TEST_FAILS_ON_WINDOWS // Issue Link: https://github.com/dotnet/maui/issues/40859
	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 3)]
	public void ValidateDynamicItemTemplateCanBeCleared()
	{
		ApplyOptions("ItemTemplateBasic", "ItemsSourceNone", "ItemsSourceObservableCollection");
		App.WaitForElement("DynamicItemTemplateLabel");

		ApplyOptions("ItemTemplateBasic", "ItemTemplateNone", "ItemsSourceNone", "ItemsSourceObservableCollection");
		App.WaitForElement("Apple");
		App.WaitForNoElement("DynamicItemTemplateLabel");

		WaitAndTap("ItemTemplateButton");
		WaitForNoText("Template 1 - Apple");
	}
#endif


	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 2)]
	public void ValidateDynamicHeaderStringDisplayed()
	{
		ApplyOptions("HeaderString");
		VerifyDynamicUpdates("HeaderStringButton", "Default Header String", "Header String1", "Header String2");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 2)]
	public void ValidateDynamicHeaderStringResetsAfterReopeningOptions()
	{
		ApplyOptions("HeaderString");
		WaitAndTap("HeaderStringButton");
		App.WaitForElement("Header String1");

		ApplyOptions("HeaderString");
		WaitAndTap("HeaderStringButton");
		App.WaitForElement("Header String1");
		WaitForNoText("Header String2");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 2)]
	public void ValidateDynamicHeaderGridDisplayed()
	{
		ApplyOptions("HeaderGrid");
		VerifyDynamicUpdates("HeaderGridButton", "Default Header Grid", "Header Grid1", "Header Grid2");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 5)]
	public void ValidateDynamicHeaderTemplateDisplayed()
	{
		ApplyOptions("HeaderTemplateGrid");
		VerifyDynamicUpdates("HeaderTemplateButton", "Default HeaderTemplate", "Header Template1", "Header Template2");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 2)]
	public void ValidateDynamicFooterStringDisplayed()
	{
		ApplyOptions("FooterString");
		VerifyDynamicUpdates("FooterStringButton", "Default Footer String", "Footer String1", "Footer String2");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 2)]
	public void ValidateDynamicFooterGridDisplayed()
	{
		ApplyOptions("FooterGrid");
		VerifyDynamicUpdates("FooterGridButton", "Default Footer Grid", "Footer Grid1", "Footer Grid2");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 3)]
	public void ValidateDynamicFooterTemplateDisplayed()
	{
		ApplyOptions("FooterTemplateGrid");
		VerifyDynamicUpdates("FooterTemplateButton", "Default FooterTemplate", "Footer Template1", "Footer Template2");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 2)]
	public void ValidateDynamicGroupHeaderTemplateDisplayed()
	{
		ApplyOptions("ItemsSourceGroupedList", "IsGroupedTrue", "GroupHeaderTemplateGrid");
		VerifyDynamicUpdates("GroupHeaderTemplateButton", "Default GroupHeaderTemplate", "GroupHeaderTemplate1", "GroupHeaderTemplate2");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 2)]
	public void ValidateDynamicGroupHeaderTemplateCanBeCleared()
	{
		ApplyOptions("ItemsSourceGroupedList", "IsGroupedTrue", "GroupHeaderTemplateGrid");
		App.WaitForElement("Default GroupHeaderTemplate");

		ApplyOptions("ItemsSourceGroupedList", "IsGroupedTrue", "GroupHeaderTemplateGrid", "GroupHeaderTemplateNone");
		App.WaitForElement("Apple");
		WaitForNoText("Default GroupHeaderTemplate");
		WaitForNoText("GroupHeaderTemplate1");

		WaitAndTap("GroupHeaderTemplateButton");
		WaitForNoText("GroupHeaderTemplate1");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 6)]
	public void ValidateDynamicGroupFooterTemplateDisplayed()
	{
		ApplyOptions("ItemsSourceGroupedList", "IsGroupedTrue", "GroupFooterTemplateGrid");
		VerifyDynamicUpdates("GroupFooterTemplateButton", "Default GroupFooterTemplate", "GroupFooterTemplate1", "GroupFooterTemplate2");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 6)]
	public void ValidateDynamicGroupFooterTemplateCanBeCleared()
	{
		const string defaultFooterLabel = "GroupFooterTemplateLabel";
		ApplyOptions("ItemsSourceGroupedList", "IsGroupedTrue", "GroupFooterTemplateGrid");
		App.WaitForElement(defaultFooterLabel);

		ApplyOptions("ItemsSourceGroupedList", "IsGroupedTrue", "GroupFooterTemplateGrid", "GroupFooterTemplateNone");
		App.WaitForElement("Apple");
		App.WaitForNoElement(defaultFooterLabel);
		WaitForNoText("GroupFooterTemplate1");

		WaitAndTap("GroupFooterTemplateButton");
		WaitForNoText("GroupFooterTemplate1");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 2)]
	public void ValidateDynamicHeaderSelectionChanges()
	{
		ApplyOptions("HeaderString", "HeaderGrid");
		App.WaitForElement("Default Header Grid");

		WaitAndTap("HeaderStringButton");
		WaitForNoText("Header String1");
		VerifyDynamicUpdates("HeaderGridButton", "Default Header Grid", "Header Grid1", "Header Grid2");

		ApplyOptions("HeaderString", "HeaderGrid", "HeaderNone");
		App.WaitForElement("Apple");
		WaitForNoText("Default Header String");
		WaitForNoText("Default Header Grid");
		WaitForNoText("Header Grid2");

		WaitAndTap("HeaderStringButton");
		WaitForNoText("Header String1");
		WaitAndTap("HeaderGridButton");
		WaitForNoText("Header Grid1");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 2)]
	public void ValidateDynamicFooterSelectionChanges()
	{
		ApplyOptions("FooterString", "FooterGrid");
		App.WaitForElement("Default Footer Grid");

		WaitAndTap("FooterStringButton");
		WaitForNoText("Footer String1");
		VerifyDynamicUpdates("FooterGridButton", "Default Footer Grid", "Footer Grid1", "Footer Grid2");

		ApplyOptions("FooterString", "FooterGrid", "FooterNone");
		App.WaitForElement("Apple");
		WaitForNoText("Default Footer String");
		WaitForNoText("Default Footer Grid");
		WaitForNoText("Footer Grid2");

		WaitAndTap("FooterStringButton");
		WaitForNoText("Footer String1");
		WaitAndTap("FooterGridButton");
		WaitForNoText("Footer Grid1");
	}

#if TEST_FAILS_ON_WINDOWS
	//[Testing] EmptyView(null ItemsSource) elements Not Accessible via Automation on Windows Platform Issue Link:  https://github.com/dotnet/maui/issues/28022
	//EmptyViewTemplate not shown in Windows Issue Link: https://github.com/dotnet/maui/issues/28334
	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 3)]
	public void ValidateDynamicEmptyViewStringDisplayed()
	{
		ApplyOptions("EmptyViewString", "ItemsSourceNone");
		VerifyDynamicUpdates("EmptyViewStringButton", "No Items Available(String)",
			"EmptyView String1: No items available", "EmptyView String2: No items available");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 3)]
	public void ValidateDynamicEmptyViewGridDisplayed()
	{
		ApplyOptions("EmptyViewGrid", "ItemsSourceNone");
		VerifyDynamicUpdates("EmptyViewGridButton", "No Items Available(Grid View)",
			"EmptyView Grid1: No items available", "EmptyView Grid2: No items available");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 3)]
	public void ValidateDynamicEmptyViewTemplateDisplayed()
	{
		ApplyOptions("EmptyViewTemplateGrid", "ItemsSourceNone");
		VerifyDynamicUpdates("EmptyViewTemplateButton", "No Template Items Available(Grid View)",
			"EmptyViewTemplate1: No items available", "EmptyViewTemplate2: No items available");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 3)]
	public void ValidateDynamicEmptyViewTemplateCanBeCleared()
	{
		ApplyOptions("EmptyViewTemplateGrid", "ItemsSourceNone");
		App.WaitForElement("No Template Items Available(Grid View)");

		ApplyOptions("EmptyViewTemplateGrid", "EmptyViewTemplateNone", "ItemsSourceNone");
		App.WaitForElement("EmptyViewTemplateButton");
		WaitForNoText("No Template Items Available(Grid View)");
		WaitForNoText("EmptyViewTemplate1: No items available");

		WaitAndTap("EmptyViewTemplateButton");
		WaitForNoText("EmptyViewTemplate1: No items available");
	}

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 3)]
	public void ValidateDynamicEmptyViewSelectionChanges()
	{
		ApplyOptions("EmptyViewString", "EmptyViewGrid", "ItemsSourceNone");
		App.WaitForElement("No Items Available(Grid View)");

		WaitAndTap("EmptyViewStringButton");
		WaitForNoText("EmptyView String1: No items available");
		VerifyDynamicUpdates("EmptyViewGridButton", "No Items Available(Grid View)",
			"EmptyView Grid1: No items available", "EmptyView Grid2: No items available");

		ApplyOptions("EmptyViewString", "EmptyViewGrid", "EmptyViewNone", "ItemsSourceNone");
		App.WaitForElement("EmptyViewGridButton");
		WaitForNoText("No Items Available(String)");
		WaitForNoText("No Items Available(Grid View)");
		WaitForNoText("EmptyView Grid2: No items available");

		WaitAndTap("EmptyViewStringButton");
		WaitForNoText("EmptyView String1: No items available");
		WaitAndTap("EmptyViewGridButton");
		WaitForNoText("EmptyView Grid1: No items available");
	}
#endif

	private void ApplyOptions(params string[] optionIds)
	{
		WaitAndTap(Options);

		foreach (var optionId in optionIds)
		{
			WaitAndTap(optionId);
		}

		WaitAndTap(Apply);
	}

	private void VerifyDynamicUpdates(string buttonId, string initialText, string firstUpdateText, string secondUpdateText)
	{
		App.WaitForElement(initialText);

		WaitAndTap(buttonId);
		App.WaitForElement(firstUpdateText);
		WaitForNoText(initialText);

		WaitAndTap(buttonId);
		App.WaitForElement(secondUpdateText);
		WaitForNoText(firstUpdateText);
	}

	private void WaitForNoText(string text)
	{
		App.WaitForNoElement(() => App.FindElementByText(text), $"Timed out waiting for '{text}' to disappear.");
	}

	private void WaitAndTap(string automationId)
	{
		App.WaitForElement(automationId);
		App.Tap(automationId);
	}
}