using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests;

/// <summary>
/// Shell SearchHandler feature matrix tests.
/// WARNING: Tests use [Order] and maintain state across methods.
/// They are NOT independent — running out of order may cause failures.
/// Fixture setup navigates to the Shell Search page; tests
/// continue from the same page. Each Options round-trip calls Reset()
/// on the ViewModel so all properties return to defaults before the
/// next option is applied.
/// </summary>
public class ShellSearchHandlerFeatureTests : _GalleryUITest
{
	public const string ShellSearchFeatureMatrix = "Shell Feature Matrix";
	public override string GalleryPageName => ShellSearchFeatureMatrix;
	protected override string GallerySubPageButton => "ShellSearchButton";
	public const string Options = "Options";
	public const string Apply = "Apply";
	bool _resetAfterSearch;

#if IOS
	private const int CropBottomValue = 1450;
#elif ANDROID
	private const int CropBottomValue = 1050;
#endif

	public ShellSearchHandlerFeatureTests(TestDevice device)
		: base(device)
	{
	}

	public override void TestTearDown()
	{
		bool resetAfterSearch = _resetAfterSearch;
		_resetAfterSearch = false;
		base.TestTearDown();

		// The native search UI can still be active even if the test failed before opening the detail page.
		if (resetAfterSearch)
			FixtureSetup();
	}

	// Android and iOS require cropping the bottom of the screenshot (e.g. to exclude the keyboard);
	// Windows and Mac Catalyst do not need this adjustment.
	void VerifyShellSearchScreenshot()
	{
#if ANDROID || IOS
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2), cropBottom: CropBottomValue);
#else
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
#endif
	}

	void OpenOptions()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
	}

	void ApplyAndReturn()
	{
		App.WaitForElement(Apply);
		App.Tap(Apply);
		App.WaitForNoElement(Apply);
	}

	// Scrolls/drags the search page into view on platforms where the collapsible
	// search box can be pushed off-screen; no-op on platforms that don't need it.
	void ScrollSearchPageIntoView()
	{
#if MACCATALYST
		App.ScrollUp("SearchContentPage", ScrollStrategy.Gesture, 0.9, 1000);
#elif IOS
		var rect = App.WaitForElement("SearchContentPage").GetRect();
		float startX = rect.X + rect.Width * 0.05f;
		float startY = rect.Y + rect.Height * 0.15f;
		float endY = rect.Y + rect.Height * 0.6f;
		App.DragCoordinates(startX, startY, startX, endY);
#endif
	}

	[Test, Order(1)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_Placeholder()
	{
		OpenOptions();
		App.WaitForElement("PlaceholderEntry");
		App.ClearText("PlaceholderEntry");
		App.EnterText("PlaceholderEntry", "Custom placeholder");
		ApplyAndReturn();
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

#if TEST_FAILS_ON_IOS && TEST_FAILS_ON_CATALYST && TEST_FAILS_ON_ANDROID// Issue Link: https://github.com/dotnet/maui/issues/14497
	[Test, Order(2)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_SetQueryProgrammatically()
	{
		App.WaitForElement("SetQueryButton");
		App.Tap("SetQueryButton");
		var log = App.WaitForElement("QueryChangedLog").GetText();
		Assert.That(log, Does.Contain("Robin"));
	}
#endif

	[Test, Order(3)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_PlaceholderColor()
	{
		OpenOptions();
		App.WaitForElement("PlaceholderColorPinkRadio");
		App.Tap("PlaceholderColorPinkRadio");
		ApplyAndReturn();
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(4)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_SelectedItem()
	{
		SelectSearchResult("Mango");
		App.Tap("BackToSearchButton");
		Assert.That(App.WaitForTextEqualToElement("SelectedItem", "Mango"), Is.True);
	}

	[Test, Order(5)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_BackgroundColor()
	{
		OpenOptions();
		App.WaitForElement("BackgroundColorYellowRadio");
		App.Tap("BackgroundColorYellowRadio");
		ApplyAndReturn();
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

#if TEST_FAILS_ON_WINDOWS // Issue Link: https://github.com/dotnet/maui/issues/36629
	[Test, Order(6)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_FontAttributesBold()
	{
		OpenOptions();
		App.WaitForElement("FontAttributesBold");
		App.Tap("FontAttributesBold");
		ApplyAndReturn();
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(7)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_FontAttributesItalic()
	{
		OpenOptions();
		App.WaitForElement("FontAttributesItalic");
		App.Tap("FontAttributesItalic");
		ApplyAndReturn();
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(8)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_FontFamily()
	{
		OpenOptions();
		App.WaitForElement("FontFamilyDokdoRadio");
		App.Tap("FontFamilyDokdoRadio");
		ApplyAndReturn();
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(9)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_FontSize()
	{
		OpenOptions();
		App.WaitForElement("FontSizeEntry");
		App.ClearText("FontSizeEntry");
		App.EnterText("FontSizeEntry", "24");
		ApplyAndReturn();
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}
#endif 

#if TEST_FAILS_ON_IOS && TEST_FAILS_ON_CATALYST // Issue Link: https://github.com/dotnet/maui/issues/35085
	[Test, Order(10)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_HorizontalTextAlignmentCenter()
	{
		OpenOptions();
		App.WaitForElement("HTextAlignmentCenter");
		App.Tap("HTextAlignmentCenter");
		ApplyAndReturn();
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(11)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_HorizontalTextAlignmentEnd()
	{
		OpenOptions();
		App.WaitForElement("HTextAlignmentEnd");
		App.Tap("HTextAlignmentEnd");
		ApplyAndReturn();
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}
#endif 

#if TEST_FAILS_ON_CATALYST && TEST_FAILS_ON_IOS && TEST_FAILS_ON_WINDOWS // Issue Link: https://github.com/dotnet/maui/issues/35085, https://github.com/dotnet/maui/issues/36629
	[Test, Order(12)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_VerticalTextAlignmentStart()
	{
		OpenOptions();
		App.WaitForElement("VTextAlignmentStart");
		App.Tap("VTextAlignmentStart");
		ApplyAndReturn();
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}
#endif

#if TEST_FAILS_ON_WINDOWS // Issue Link: https://github.com/dotnet/maui/issues/36629
	[Test, Order(13)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_VerticalTextAlignmentEnd()
	{
		OpenOptions();
		App.WaitForElement("VTextAlignmentEnd");
		App.Tap("VTextAlignmentEnd");
		ApplyAndReturn();
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}
#endif

#if TEST_FAILS_ON_CATALYST && TEST_FAILS_ON_IOS // Issue Link: https://github.com/dotnet/maui/issues/35085
	[Test, Order(14)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_HorizontalTextAlignmentStart()
	{
		OpenOptions();
		App.WaitForElement("HTextAlignmentStart");
		App.Tap("HTextAlignmentStart");
		ApplyAndReturn();
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}
#endif

#if TEST_FAILS_ON_WINDOWS // Issue Link: https://github.com/dotnet/maui/issues/36629
	[Test, Order(15)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_VerticalTextAlignmentCenter()
	{
		OpenOptions();
		App.WaitForElement("VTextAlignmentCenter");
		App.Tap("VTextAlignmentCenter");
		ApplyAndReturn();
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}
#endif 

	[Test, Order(16)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_IsSearchEnabledFalse()
	{
		OpenOptions();
		App.WaitForElement("IsSearchEnabledFalse");
		App.Tap("IsSearchEnabledFalse");
		ApplyAndReturn();
		var searchHandler = App.GetShellSearchHandler();
		searchHandler.Tap();
		var status = App.WaitForElement("FocusStatus").GetText();
		Assert.That(status, Is.Null.Or.Empty);

	}

	[Test, Order(17)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_SearchBoxVisibilityHidden()
	{
		OpenOptions();
		App.WaitForElement("SearchBoxVisibilityHidden");
		App.Tap("SearchBoxVisibilityHidden");
		ApplyAndReturn();
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(18)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_SearchBoxVisibilityCollapsible()
	{
		OpenOptions();
		App.WaitForElement("SearchBoxVisibilityCollapsible");
		App.Tap("SearchBoxVisibilityCollapsible");
		ApplyAndReturn();
		ScrollSearchPageIntoView();
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(19)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_SearchBoxVisibilityExpanded()
	{
		OpenOptions();
		App.WaitForElement("SearchBoxVisibilityExpanded");
		App.Tap("SearchBoxVisibilityExpanded");
		ApplyAndReturn();
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

#if TEST_FAILS_ON_ANDROID && TEST_FAILS_ON_WINDOWS // Issue Link: https://github.com/dotnet/maui/issues/35764
	[Test, Order(20)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_ClearPlaceholderEnabledTrue()
	{
		OpenOptions();
		App.WaitForElement("ClearPlaceholderEnabledTrue");
		App.Tap("ClearPlaceholderEnabledTrue");
		ApplyAndReturn();
		App.WaitForElement("ToggleClearPlaceholderIconButton");
		App.Tap("ToggleClearPlaceholderIconButton");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}
#endif

	[Test, Order(21)]
	[Ignore("Fails on all platforms, see https://github.com/dotnet/maui/issues/35736")]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_QueryIcon()
	{
		App.WaitForElement("ToggleQueryIconButton");
		App.Tap("ToggleQueryIconButton");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(22)]
	[Ignore("Fails on all platforms, see https://github.com/dotnet/maui/issues/35736")]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_ClearIcon()
	{
		App.WaitForElement("ToggleClearIconButton");
		App.Tap("ToggleClearIconButton");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(23)]
	[Ignore("Fails on all platforms, see https://github.com/dotnet/maui/issues/35736")]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_ClearPlaceholderIcon()
	{
		OpenOptions();
		App.WaitForElement("ClearPlaceholderEnabledTrue");
		App.Tap("ClearPlaceholderEnabledTrue");
		ApplyAndReturn();
		App.WaitForElement("ToggleClearPlaceholderIconButton");
		App.Tap("ToggleClearPlaceholderIconButton");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(24)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_ShowsResultsTrue()
	{
		SelectSearchResult("Apple");
		App.Tap("BackToSearchButton");
	}

	void SelectSearchResult(string name)
	{
		_resetAfterSearch = true;
		ShowSearchResults();
		var searchHandler = App.GetShellSearchHandler();
		searchHandler.Tap();
		searchHandler.Clear();
		searchHandler.SendKeys(name);

		if (Device is TestDevice.Android || App is AppiumCatalystApp)
			App.TapFirstSearchResult(this, searchHandler);
		else
			App.WaitForElement("SearchResultName").Tap();

		App.WaitForElement("BackToSearchButton");
		Assert.That(App.WaitForTextEqualToElement("DetailName", name), Is.True);
	}

	void ShowSearchResults()
	{
		var toggle = App.WaitForElement("ToggleShowsResultsButton");
		if (toggle.GetText() == "ShowsResults:False")
			App.Tap("ToggleShowsResultsButton");

		Assert.That(App.WaitForTextToBePresentInElement("ToggleShowsResultsButton", "ShowsResults:True"), Is.True);
	}

	[Test, Order(25)]
	[Ignore("Fails on all platforms, see https://github.com/dotnet/maui/issues/35767")]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_FocusAndUnfocusEvent()
	{
		App.WaitForElement("ToggleShowsResultsButton");
		App.Tap("ToggleShowsResultsButton");
		var searchHandler = App.GetShellSearchHandler();
		searchHandler.Tap();
		var status = App.WaitForElement("FocusStatus").GetText();
		Assert.That(status, Is.EqualTo("Focused"));
		searchHandler.Clear();
		searchHandler.SendKeys("Mango");
		App.WaitForElement("Mango");
		App.TapFirstSearchResult(this, searchHandler, "SearchResultName");
		App.WaitForElement("Mango");
		App.WaitForElement("BackToSearchButton");
		App.Tap("BackToSearchButton");
		var status2 = App.WaitForElement("FocusStatus").GetText();
		Assert.That(status2, Is.EqualTo("Unfocused"));
	}


	[Test, Order(26)]
	[Ignore("Fails on all platforms, see https://github.com/dotnet/maui/issues/35767")]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_ItemsSourceFruits()
	{
		OpenOptions();
		App.WaitForElement("ItemsSourceFruitsRadio");
		App.Tap("ItemsSourceFruitsRadio");
		ApplyAndReturn();
		App.WaitForElement("ToggleShowsResultsButton");
		App.Tap("ToggleShowsResultsButton");
		var searchHandler = App.GetShellSearchHandler();
		searchHandler.Tap();
		searchHandler.Clear();
		searchHandler.SendKeys("Apple");
		App.WaitForElement("Apple");
		App.TapFirstSearchResult(this, searchHandler, "SearchResultName");
		App.WaitForElement("Fruit");
		App.WaitForElement("BackToSearchButton");
		App.Tap("BackToSearchButton");
	}

	[Test, Order(27)]
	[Ignore("Fails on all platforms, see https://github.com/dotnet/maui/issues/35767")]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_ItemsSourceBirds()
	{
		OpenOptions();
		App.WaitForElement("ItemsSourceBirdsRadio");
		App.Tap("ItemsSourceBirdsRadio");
		ApplyAndReturn();
		App.WaitForElement("ToggleShowsResultsButton");
		App.Tap("ToggleShowsResultsButton");
		var searchHandler = App.GetShellSearchHandler();
		searchHandler.Tap();
		searchHandler.Clear();
		searchHandler.SendKeys("Peacock");
		App.WaitForElement("Peacock");
		App.TapFirstSearchResult(this, searchHandler, "SearchResultName");
		App.WaitForElement("Bird");
		App.WaitForElement("BackToSearchButton");
		App.Tap("BackToSearchButton");
	}

	[Test, Order(28)]
	[Ignore("Fails on all platforms, see https://github.com/dotnet/maui/issues/35767")]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_ItemsSourceQuery()
	{
		OpenOptions();
		App.WaitForElement("ItemsSourceQueryRadio");
		App.Tap("ItemsSourceQueryRadio");
		ApplyAndReturn();
		App.WaitForElement("ToggleShowsResultsButton");
		App.Tap("ToggleShowsResultsButton");
		var searchHandler = App.GetShellSearchHandler();
		searchHandler.Tap();
		searchHandler.Clear();
		searchHandler.SendKeys("Peacock");
		App.WaitForElement("Peacock");
		App.TapFirstSearchResult(this, searchHandler, "SearchResultName");
		App.WaitForElement("Bird");
		App.WaitForElement("BackToSearchButton");
		App.Tap("BackToSearchButton");
		var searchHandler2 = App.GetShellSearchHandler();
		searchHandler2.Tap();
		searchHandler2.Clear();
		searchHandler2.SendKeys("Apple");
		App.WaitForElement("Apple");
		App.TapFirstSearchResult(this, searchHandler2, "SearchResultName");
		App.WaitForElement("Fruit");
		App.WaitForElement("BackToSearchButton");
		App.Tap("BackToSearchButton");
	}

	[Test, Order(29)]
	[Ignore("Fails on all platforms, see https://github.com/dotnet/maui/issues/35767")]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_ItemsSourceNull()
	{
		OpenOptions();
		App.WaitForElement("ItemsSourceNullRadio");
		App.Tap("ItemsSourceNullRadio");
		ApplyAndReturn();
		App.WaitForElement("ToggleShowsResultsButton");
		App.Tap("ToggleShowsResultsButton");
		var searchHandler = App.GetShellSearchHandler();
		searchHandler.Tap();
		searchHandler.Clear();
		searchHandler.SendKeys("Apple");
		App.WaitForNoElement("Apple");
	}

	[Test, Order(30)]
	[Ignore("Fails on all platforms, see https://github.com/dotnet/maui/issues/35767")]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_ItemTemplateCustom()
	{
		OpenOptions();
		App.WaitForElement("ItemTemplateCustomRadio");
		App.Tap("ItemTemplateCustomRadio");
		ApplyAndReturn();
		App.WaitForElement("ToggleShowsResultsButton");
		App.Tap("ToggleShowsResultsButton");
		var searchHandler = App.GetShellSearchHandler();
		searchHandler.Tap();
		searchHandler.Clear();
		searchHandler.SendKeys("Apple");
		App.WaitForElement("Apple");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(31)]
	[Ignore("Fails on all platforms, see https://github.com/dotnet/maui/issues/35767")]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_ItemTemplateNull()
	{
		OpenOptions();
		App.WaitForElement("ItemTemplateNullRadio");
		App.Tap("ItemTemplateNullRadio");
		ApplyAndReturn();
		App.WaitForElement("ToggleShowsResultsButton");
		App.Tap("ToggleShowsResultsButton");
		var searchHandler = App.GetShellSearchHandler();
		searchHandler.Tap();
		searchHandler.Clear();
		searchHandler.SendKeys("Apple");
		App.WaitForElement("Apple");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(32)]
	[Ignore("Fails on all platforms, see https://github.com/dotnet/maui/issues/35767")]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_CommandParameter()
	{
		OpenOptions();
		App.WaitForElement("CommandParameterEntry");
		App.ClearText("CommandParameterEntry");
		App.EnterText("CommandParameterEntry", "TestParam");
		ApplyAndReturn();
		App.WaitForElement("ToggleShowsResultsButton");
		App.Tap("ToggleShowsResultsButton");
		// Type a query and press Enter to trigger QueryConfirmed → SearchCommand
		var searchHandler = App.GetShellSearchHandler();
		searchHandler.Tap();
		searchHandler.Clear();
		searchHandler.SendKeys("Apple");
		App.WaitForElement("Apple");
		App.TapFirstSearchResult(this, searchHandler, "SearchResultName");
		App.WaitForElement("BackToSearchButton");
		App.Tap("BackToSearchButton");
		var fired = App.WaitForElement("CommandFired").GetText();
		Assert.That(fired, Does.Contain("QueryConfirmed"));
		Assert.That(fired, Does.Contain("Param:TestParam"));
	}

#if TEST_FAILS_ON_ANDROID && TEST_FAILS_ON_WINDOWS // Issue Link: https://github.com/dotnet/maui/issues/35764
	[Test, Order(33)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_ClearPlaceholderCommand()
	{
		OpenOptions();
		App.WaitForElement("ClearPlaceholderEnabledTrue");
		App.Tap("ClearPlaceholderEnabledTrue");
		App.WaitForElement("ClearPlaceholderCommandParameterEntry");
		App.ClearText("ClearPlaceholderCommandParameterEntry");
		App.EnterText("ClearPlaceholderCommandParameterEntry", "ClearParam");
		ApplyAndReturn();
		App.WaitForElement("TriggerClearPlaceholderButton");
		App.Tap("TriggerClearPlaceholderButton");
		var fired = App.WaitForElement("ClearPlaceholderCommandFired").GetText();
		Assert.That(fired, Does.Contain("ClearPlaceholder"));
		Assert.That(fired, Is.EqualTo("ClearPlaceholder:ClearParam"));
	}
#endif

#if TEST_FAILS_ON_ANDROID // Issue Link: https://github.com/dotnet/maui/issues/26968
	[Test, Order(34)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_TextTransformLowercase()
	{
		OpenOptions();
		App.WaitForElement("TextTransformLowercase");
		App.Tap("TextTransformLowercase");
		ApplyAndReturn();
		var searchHandler = App.GetShellSearchHandler();
		searchHandler.Tap();
		searchHandler.Clear();
		searchHandler.SendKeys("Testing");
		VerifyShellSearchScreenshot();
	}

#if TEST_FAILS_ON_WINDOWS // Issue Link: https://github.com/dotnet/maui/issues/39776
	[Test, Order(35)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_TextColor()
	{
#if IOS
	 App.PressEnter();
#elif MACCATALYST
	 App.WaitForElement("Options");
	 App.Tap("Options");
#endif
		OpenOptions();
		App.WaitForElement("TextColorRedRadio");
		App.Tap("TextColorRedRadio");
		ApplyAndReturn();
		var searchHandler = App.GetShellSearchHandler();
		searchHandler.Tap();
		searchHandler.Clear();
		searchHandler.SendKeys("Testing");
		Assert.That(() => App.GetShellSearchHandler().GetText(), Is.EqualTo("Testing").After(10000, 200));
		VerifyShellSearchScreenshot();
	}
#endif

	[Test, Order(36)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_CancelButtonColor()
	{
// TODO: For now, CI shows an incorrect screenshot for this test; it renders properly on local macOS 26.
#if IOS
	 App.PressEnter();
#elif MACCATALYST
	 App.WaitForElement("Options");
	 App.Tap("Options");
#endif
		OpenOptions();
		App.WaitForElement("CancelButtonColorOrangeRadio");
		App.Tap("CancelButtonColorOrangeRadio");
		ApplyAndReturn();
		var searchHandler = App.GetShellSearchHandler();
		searchHandler.Tap();
		searchHandler.Clear();
		searchHandler.SendKeys("Testing");
#if WINDOWS
		Assert.That(() => App.WaitForElement("FocusStatus").GetText(),
			Is.EqualTo("Focused").After(2000, 100),
			"Typing in the search box should report its focused state.");
#endif
		VerifyShellSearchScreenshot();
	}
#endif

#if TEST_FAILS_ON_ANDROID && TEST_FAILS_ON_CATALYST && TEST_FAILS_ON_IOS && TEST_FAILS_ON_WINDOWS // Issue Link: https://github.com/dotnet/maui/issues/35624, https://github.com/dotnet/maui/issues/39776
	[Test, Order(37)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_CharacterSpacing()
	{
#if IOS
	 App.PressEnter();
#elif MACCATALYST
	 App.WaitForElement("Options");
	 App.Tap("Options");
#endif
		OpenOptions();
		App.WaitForElement("CharacterSpacingEntry");
		App.ClearText("CharacterSpacingEntry");
		App.EnterText("CharacterSpacingEntry", "5");
		ApplyAndReturn();
		var searchHandler = App.GetShellSearchHandler();
		searchHandler.Tap();
		searchHandler.Clear();
		searchHandler.SendKeys("Testing");
		VerifyShellSearchScreenshot();
	}
#endif

#if TEST_FAILS_ON_ANDROID && TEST_FAILS_ON_CATALYST && TEST_FAILS_ON_IOS // Issue Link: https://github.com/dotnet/maui/issues/35667
	[Test, Order(38)]
	[ShardedTestCategory(UITestCategories.Shell, shard: 2)]
	public void VerifyShellSearch_TextTransformUppercase()
	{
#if IOS
      App.PressEnter();
#elif MACCATALYST
	 App.WaitForElement("Options");
	 App.Tap("Options");
#endif
		OpenOptions();
		App.WaitForElement("TextTransformUppercase");
		App.Tap("TextTransformUppercase");
		ApplyAndReturn();
		var searchHandler = App.GetShellSearchHandler();
		searchHandler.Tap();
		searchHandler.Clear();
		searchHandler.SendKeys("Testing");
		Assert.That(() => App.WaitForElement("FocusStatus").GetText(),
			Is.EqualTo("Focused").After(2000, 100),
			"Typing in the search box should report its focused state.");
		VerifyShellSearchScreenshot();
	}
#endif

}
