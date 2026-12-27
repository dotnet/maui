using NUnit.Framework;
using UITest.Appium;
using UITest.Core;
namespace Microsoft.Maui.TestCases.Tests;

[Category(UITestCategories.WebView)]
public class WebViewFeatureTests : _GalleryUITest
{
	public const string WebViewFeatureMatrix = "WebView Feature Matrix";
	public override string GalleryPageName => WebViewFeatureMatrix;
	public const string Options = "Options";
	public const string Apply = "Apply";
	public const string WebViewControl = "WebViewControl";
	public const string HtmlSourceButton = "HtmlSourceButton";
	public const string GithubUrlButton = "GithubUrlButton";
	public const string EvaluateJSButton = "EvaluateJSButton";
	public const string GoBackButton = "GoBackButton";
	public const string CanGoBackLabel = "CanGoBackLabel";
	public const string CanGoForwardLabel = "CanGoForwardLabel";
	public const string NavigatingStatusLabel = "NavigatingStatusLabel";
	public const string NavigatedStatusLabel = "NavigatedStatusLabel";
	public const string JSResultLabel = "JSResultLabel";
	public const string AddTestCookieButton = "AddTestCookieButton";
	public const string ClearCookiesButton = "ClearCookiesButton";
	public const string CookieStatusMainLabel = "CookieStatusMainLabel";
	public WebViewFeatureTests(TestDevice device)
		: base(device)
	{
	}

	public override void TestSetup()
	{
		base.TestSetup();
		// Reset only the feature page, keeping the app and Appium session alive.
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement("ResetWebViewButton");
		App.Tap("ResetWebViewButton");
		App.WaitForElementTillPageNavigationSettled(Options);
		WaitForText(NavigatedStatusLabel, "Navigated: Success");
		WaitForText(CanGoBackLabel, "False");
		WaitForText(CanGoForwardLabel, "False");
		VerifyJavaScriptTitle("Default WebView Page");
	}

	// Android's native WebView does not expose its AutomationId to UIAutomator.
	IUIElement? FindVisibleWebView() =>
		(Device == TestDevice.Android
			? App.FindElements(AppiumQuery.ByClass("android.webkit.WebView"))
			: App.FindElements(WebViewControl)).FirstOrDefault(element => element.IsDisplayed());

	void WaitForText(string automationId, string expected)
	{
		static string Normalize(string? text) =>
			string.Join(" ", (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

		App.WaitForElement(() =>
			{
				var element = App.FindElements(automationId).FirstOrDefault();
				return element != null && Normalize(element.GetText()) == Normalize(expected) ? element : null;
			},
			timeoutMessage: $"Expected '{automationId}' to contain exactly '{expected}'.");
	}

	void TapApplyAndWaitForMainPage(bool waitForNavigation = true, bool showDiagnostics = true)
	{
		if (showDiagnostics)
		{
			App.WaitForElement("ShowDiagnosticsButton");
			App.Tap("ShowDiagnosticsButton");
		}
		App.WaitForElement(Apply);
		App.Tap(Apply);
		App.WaitForElementTillPageNavigationSettled(Options);
		if (waitForNavigation)
			WaitForSuccessfulNavigation();
	}

	void WaitForSuccessfulNavigation() => WaitForText(NavigatedStatusLabel, "Navigated: Success");

	void WaitForEnabledButton(string automationId) =>
		App.WaitForElement(() =>
			{
				var button = App.FindElements(automationId).FirstOrDefault();
				return button?.IsEnabled() == true ? button : null;
			});

	void VerifyJavaScriptTitle(string title)
	{
		WaitForEnabledButton(EvaluateJSButton);
		App.Tap(EvaluateJSButton);
		WaitForText(JSResultLabel, $"JS Result: {title}");
	}

	void NavigateAndWait(string button)
	{
		if (!int.TryParse(App.WaitForElement("NavigationCountLabel").GetText(), out var previousCount))
			throw new InvalidOperationException("The WebView navigation count is not a number.");
		App.WaitForElement(button);
		App.Tap(button);
		App.WaitForElement(() =>
			{
				var label = App.FindElements("NavigationCountLabel").FirstOrDefault();
				return int.TryParse(label?.GetText(), out var count) && count > previousCount ? label : null;
			},
			timeoutMessage: $"'{button}' did not complete a new WebView navigation.");
		WaitForSuccessfulNavigation();
	}

	void VerifyCookieContainer(string domain)
	{
		WaitForText(CookieStatusMainLabel, $"Domain: {domain}\nCount: 1\nDotNetMAUICookie = My cookie");
	}

	void LoadExamplePageWithTestCookie()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement("AddExampleCookieAndLoadButton");
		App.Tap("AddExampleCookieAndLoadButton");
		TapApplyAndWaitForMainPage(waitForNavigation: false);
		WaitForText(NavigatingStatusLabel, "Navigating to: example.com");
		WaitForText(NavigatedStatusLabel, "Navigated: Success");
		VerifyCookieContainer("example.com");
		VerifyJavaScriptTitle("Example Domain");
		WaitForText("BrowserCookiesLabel", "Browser cookies: [DotNetMAUICookie=My cookie]");
	}

	[Test, Order(1)]
	public void WebView_ValidateDefaultValues_VerifyInitialState()
	{
		App.WaitForElement(Options);
		WaitForText(NavigatedStatusLabel, "Navigated: Success");
		WaitForText(CanGoBackLabel, "False");
		WaitForText(CanGoForwardLabel, "False");
	}

	[Test, Order(2)]
	public void WebView_VerifyCanGoBackForward()
	{
		bool useBundledPages = Device is TestDevice.iOS or TestDevice.Mac;
		string sourceButton = useBundledPages ? "LoadBundledHistoryPagesButton" : "LoadMultiplePagesButton";
		string destinationTitle = useBundledPages ? "WebView history destination" : "Example Domain";

		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement(sourceButton);
		App.Tap(sourceButton);
		TapApplyAndWaitForMainPage();
		VerifyJavaScriptTitle("Multiple Pages Navigation");
		// Follow a link instead of reopening Options, whose reset loads the default page into history.
		FollowExampleLink(useBundledPages);
		VerifyJavaScriptTitle(destinationTitle);
		WaitForText(CanGoBackLabel, "True");
		NavigateAndWait(GoBackButton);
		VerifyJavaScriptTitle("Multiple Pages Navigation");
		WaitForText(CanGoForwardLabel, "True");
		NavigateAndWait("GoForwardButton");
		VerifyJavaScriptTitle(destinationTitle);
	}

	[Test, Order(3)]
	public void WebView_SetHtmlSource_VerifyJavaScript()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement(HtmlSourceButton);
		App.Tap(HtmlSourceButton);
		TapApplyAndWaitForMainPage();
		VerifyJavaScriptTitle("HTML WebView Source");
	}

	[Test, Order(4)]
	public void WebView_SetUrlSource_VerifyNavigatingEvent()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement(GithubUrlButton);
		App.Tap(GithubUrlButton);
		TapApplyAndWaitForMainPage();
		WaitForText(NavigatingStatusLabel, "Navigating to: example.com");
	}

	[Test, Order(5)]
	public void WebView_SetUrlSource_VerifyNavigatedEvent()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement(GithubUrlButton);
		App.Tap(GithubUrlButton);
		TapApplyAndWaitForMainPage();
		WaitForText(NavigatedStatusLabel, "Navigated: Success");
		VerifyJavaScriptTitle("Example Domain");
	}

	[Test, Order(6)]
	public void WebView_SetHtmlSource_VerifyNavigatingEvent()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement(HtmlSourceButton);
		App.Tap(HtmlSourceButton);
		TapApplyAndWaitForMainPage();
		WaitForText(NavigatingStatusLabel, "Navigating to: Embedded HTML");
		WaitForText(NavigatedStatusLabel, "Navigated: Success");
		VerifyJavaScriptTitle("HTML WebView Source");
	}

#if TEST_FAILS_ON_ANDROID // Android reports WebNavigationResult.Success for a main-frame load error (e.g. ERR_NAME_NOT_RESOLVED).
	[Test, Order(25)]
	public void WebView_LoadFailure_VerifyEvaluateJavaScriptDisabled()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement("InvalidUrlButton");
		App.Tap("InvalidUrlButton");
		TapApplyAndWaitForMainPage(waitForNavigation: false);
		App.WaitForElement(() =>
			{
				var label = App.FindElements(NavigatedStatusLabel).FirstOrDefault();
				var text = label?.GetText() ?? string.Empty;
				return text.StartsWith("Navigated:", StringComparison.Ordinal)
	&& !text.Contains("Success", StringComparison.Ordinal) ? label : null;
			},
			timeoutMessage: "The invalid URL did not report a failed navigation.");
		App.WaitForElement(() =>
			{
				var button = App.FindElements(EvaluateJSButton).FirstOrDefault();
				return button?.IsEnabled() == false ? button : null;
			},
			timeoutMessage: "Evaluate JavaScript remained enabled after the invalid URL failed to load.");

		App.Tap(Options);
		App.WaitForElement(HtmlSourceButton);
		App.Tap(HtmlSourceButton);
		TapApplyAndWaitForMainPage();
		VerifyJavaScriptTitle("HTML WebView Source");
	}
#endif

	[Test, Order(24)]
	public void WebView_JavaScriptCompletesAfterSourceChange_VerifyStaleResultIgnored()
	{
		VerifyJavaScriptEvaluationAfterSourceChange("ReleaseJsButton");
	}

	[Test, Order(26)]
	public void WebView_JavaScriptThrowsAfterSourceChange_VerifyStaleErrorIgnored()
	{
		VerifyJavaScriptEvaluationAfterSourceChange("FailJsButton");
	}

	[Test, Order(28)]
	public void WebView_JavaScriptThrowsOnCurrentSource_VerifyErrorDisplayed()
	{
		StartHeldJavaScriptEvaluation();

		App.WaitForElement("FailJsButton");
		App.Tap("FailJsButton");
		WaitForText(JSResultLabel, "JS Error: Simulated JavaScript failure");
	}

	[TestCase("ReleaseJsButton"), TestCase("FailJsButton"), Order(29)]
	public void WebView_JavaScriptFinishesAfterFollowingLink_VerifyStaleOutcomeIgnored(string finishButton)
	{
		App.Tap(Options);
		App.WaitForElement("LoadMultiplePagesButton");
		App.Tap("LoadMultiplePagesButton");
		TapApplyAndWaitForMainPage();
		VerifyJavaScriptTitle("Multiple Pages Navigation");
		HoldCurrentPageEvaluation();

		FollowExampleLink();
		VerifyJavaScriptTitle("Example Domain");
		FinishHeldJavaScriptEvaluation(finishButton);
		WaitForText(JSResultLabel, "JS Result: Example Domain");
	}

	[Test, Order(27)]
	public void WebView_SourceChangeWhileLoading_VerifyEvaluateJavaScriptDisabledUntilNavigated()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement("LoadPage1Button");
		App.Tap("LoadPage1Button");
		TapApplyAndWaitForMainPage();
		VerifyJavaScriptTitle("Navigation Test - Page 1");

		// Opening Options resets the source to the default page; its Navigated result is held, keeping the page loading.
		App.WaitForElement("HoldNavigationButton");
		App.Tap("HoldNavigationButton");
		App.Tap(Options);
		TapApplyAndWaitForMainPage(waitForNavigation: false);
		WaitForText("HeldNavigationLabel", "Held: Success");
		Assert.That(App.WaitForElement(EvaluateJSButton).IsEnabled(), Is.False,
			"Evaluate JavaScript must stay disabled while the new source is loading.");
		var navigatedStatus = App.FindElements(NavigatedStatusLabel).FirstOrDefault()?.GetText() ?? string.Empty;
		Assert.That(navigatedStatus, Does.Not.Contain("Success"));

		App.Tap("ReleaseNavigationButton");
		WaitForText(NavigatedStatusLabel, "Navigated: Success");
		VerifyJavaScriptTitle("Default WebView Page");
	}

	void StartHeldJavaScriptEvaluation()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
		TapApplyAndWaitForMainPage(waitForNavigation: false);
		WaitForText(NavigatedStatusLabel, "Navigated: Success");
		HoldCurrentPageEvaluation();
	}

	void HoldCurrentPageEvaluation()
	{
		App.WaitForElement("HoldJsButton");
		App.Tap("HoldJsButton");
		WaitForEnabledButton(EvaluateJSButton);
		App.Tap(EvaluateJSButton);
		WaitForEnabledButton("ReleaseJsButton");
	}

	void VerifyJavaScriptEvaluationAfterSourceChange(string finishButton)
	{
		StartHeldJavaScriptEvaluation();
		App.Tap(Options);
		App.WaitForElement("LoadPage1Button");
		App.Tap("LoadPage1Button");
		TapApplyAndWaitForMainPage();
		VerifyJavaScriptTitle("Navigation Test - Page 1");
		FinishHeldJavaScriptEvaluation(finishButton);
		WaitForText(JSResultLabel, "JS Result: Navigation Test - Page 1");
	}

	void FinishHeldJavaScriptEvaluation(string finishButton)
	{
		var completionsBefore = int.Parse(App.WaitForElement("JsCompletionCountLabel").GetText()!);

		// The held evaluation targets the previous document, so its outcome must be discarded.
		App.WaitForElement(finishButton);
		App.Tap(finishButton);
		App.WaitForElement(() =>
			{
				var label = App.FindElements("JsCompletionCountLabel").FirstOrDefault();
				return int.TryParse(label?.GetText(), out var count) && count > completionsBefore ? label : null;
			},
			timeoutMessage: "The held JavaScript evaluation did not finish.");
	}

	[Test, Order(7)]
	public void WebView_SetHtmlSource_VerifyNavigatedEvent()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement(HtmlSourceButton);
		App.Tap(HtmlSourceButton);
		TapApplyAndWaitForMainPage();
		WaitForText(NavigatedStatusLabel, "Navigated: Success");
		VerifyJavaScriptTitle("HTML WebView Source");
	}

	[Test, Order(8)]
	public void WebView_TestCookieManagement_VerifyAddCookie()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement(AddTestCookieButton);
		App.Tap(AddTestCookieButton);
		App.WaitForElement(HtmlSourceButton);
		App.Tap(HtmlSourceButton);
		TapApplyAndWaitForMainPage();
		VerifyCookieContainer("localhost");
	}

	[Test, Order(9)]
	public void WebView_TestCookieManagement_VerifyAddCookieWithUrlSource()
	{
		LoadExamplePageWithTestCookie();
	}

	[Test, Order(10)]
	public void WebView_TestCookieManagement_VerifyAddCookieAndEvaluateJavaScript()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement(AddTestCookieButton);
		App.Tap(AddTestCookieButton);
		App.WaitForElement(HtmlSourceButton);
		App.Tap(HtmlSourceButton);
		TapApplyAndWaitForMainPage();
		VerifyJavaScriptTitle("HTML WebView Source");
		VerifyCookieContainer("localhost");
	}

	[Test, Order(11)]
	public void WebView_TestClearCookies_VerifyCookiesCleared()
	{
		LoadExamplePageWithTestCookie();
		App.WaitForElement("ClearBrowserCookiesButton");
		App.Tap("ClearBrowserCookiesButton");
		WaitForText(CookieStatusMainLabel, "No cookies available.");
		NavigateAndWait("ReloadButton");
		VerifyJavaScriptTitle("Example Domain");
		WaitForText("BrowserCookiesLabel", "Browser cookies: []");
	}

	[Test, Order(12)]
	public void WebView_TestReloadMethod_VerifyReloadFunctionality()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement(GithubUrlButton);
		App.Tap(GithubUrlButton);
		TapApplyAndWaitForMainPage();
		NavigateAndWait("ReloadButton");
		VerifyJavaScriptTitle("Example Domain");
	}

	[Test, Order(13)]
	public void WebView_VerifyReloadFunctionalityForHtmlWebViewSource()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement(HtmlSourceButton);
		App.Tap(HtmlSourceButton);
		TapApplyAndWaitForMainPage();
		NavigateAndWait("ReloadButton");
		VerifyJavaScriptTitle("HTML WebView Source");
	}

	[Test, Order(14)]
	public void WebView_TestEvaluateJavaScriptAsync_VerifyJavaScriptExecution()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement("LoadPage1Button");
		App.Tap("LoadPage1Button");
		TapApplyAndWaitForMainPage();
		VerifyJavaScriptTitle("Navigation Test - Page 1");
	}

	[Test, Order(15)]
	public void WebView_TestEvaluateJavaScriptAsync_VerifyJavaScriptExecutionWithMultiplePages()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement("LoadMultiplePagesButton");
		App.Tap("LoadMultiplePagesButton");
		TapApplyAndWaitForMainPage();
		VerifyJavaScriptTitle("Multiple Pages Navigation");
	}

	[Test, Order(16)]
	public void WebView_SetIsVisibleFalse_VerifyWebViewHidden()
	{
		App.WaitForElement(Options);
		App.WaitForElement(FindVisibleWebView);
		App.Tap(Options);
		App.WaitForElement(GithubUrlButton);
		App.Tap(GithubUrlButton);
		App.WaitForElement("IsVisibleFalse");
		App.Tap("IsVisibleFalse");
		TapApplyAndWaitForMainPage(waitForNavigation: false);
		App.WaitForElement(CanGoBackLabel);
		App.WaitForNoElement(FindVisibleWebView);
	}

#if TEST_FAILS_ON_WINDOWS // Issue Link: https://github.com/dotnet/maui/issues/42194
	[Test, Order(17)]
	public void WebView_CombineShadowAndIsVisibleFalse_VerifyWebViewHiddenRegardlessOfShadow()
	{
		App.WaitForElement(Options);
		App.WaitForElement(FindVisibleWebView);
		App.Tap(Options);
		App.WaitForElement("ShadowTrue");
		App.Tap("ShadowTrue");
		App.WaitForElement("IsVisibleFalse");
		App.Tap("IsVisibleFalse");
		TapApplyAndWaitForMainPage(waitForNavigation: false);
		App.WaitForElement(CanGoBackLabel);
		App.WaitForNoElement(FindVisibleWebView);
	}
#endif

	[Test, Order(18)]
	public void WebView_CombineUrlSourceCookieAndReload_VerifyCookiePersistsAfterReload()
	{
		LoadExamplePageWithTestCookie();
		NavigateAndWait("ReloadButton");
		VerifyJavaScriptTitle("Example Domain");
		WaitForText("BrowserCookiesLabel", "Browser cookies: [DotNetMAUICookie=My cookie]");
	}

	[Test, Order(19)]
	public void WebView_CombineCookieAndLoadMultiplePages_VerifyCookieContainerPreservedAcrossHtmlSourceChange()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement(AddTestCookieButton);
		App.Tap(AddTestCookieButton);
		App.WaitForElement(HtmlSourceButton);
		App.Tap(HtmlSourceButton);
		App.WaitForElement("LoadMultiplePagesButton");
		App.Tap("LoadMultiplePagesButton");
		TapApplyAndWaitForMainPage();
		VerifyCookieContainer("localhost");
		VerifyJavaScriptTitle("Multiple Pages Navigation");
	}

	[Test, Order(20)]
	public void WebView_CombineSequentialPageNavigation_VerifyResetToDefaultsClearsPreviousJavaScriptResult()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement("LoadPage1Button");
		App.Tap("LoadPage1Button");
		TapApplyAndWaitForMainPage();
		VerifyJavaScriptTitle("Navigation Test - Page 1");

		App.WaitForElement(Options);
		App.Tap(Options);
		// Check reset before selecting a source, whose setter also clears the result.
		Assert.That(App.WaitForElement("InitialStateLabel").GetText(), Does.Contain("JavaScript: []"));
		App.WaitForElement("LoadPage2Button");
		App.Tap("LoadPage2Button");
		TapApplyAndWaitForMainPage();
		VerifyJavaScriptTitle("Navigation Test - Page 2");
	}

#if TEST_FAILS_ON_WINDOWS // Issue Link: https://github.com/dotnet/maui/issues/42194
	[Test, Order(21)]
	public void WebView_ReopenOptions_VerifyCookiesVisibilityAndShadowReset()
	{
		//App.WaitForElement(WebViewQuery);
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement(AddTestCookieButton);
		App.Tap(AddTestCookieButton);
		App.WaitForElement("ShadowTrue");
		App.Tap("ShadowTrue");
		App.WaitForElement("IsVisibleFalse");
		App.Tap("IsVisibleFalse");
		TapApplyAndWaitForMainPage(waitForNavigation: false);
		VerifyCookieContainer("localhost");
		//App.WaitForNoElement(WebViewQuery);

		App.WaitForElement(Options);
		App.Tap(Options);
		WaitForText("InitialStateLabel",
			"JavaScript: []\nCookies: 0\nVisible: True\nShadow: False\nProcess terminated: []");
		TapApplyAndWaitForMainPage();
		//App.WaitForElement(WebViewQuery);
		WaitForText(CookieStatusMainLabel, "No cookies available.");
	}
#endif

	[Test, Order(22)]
	public void WebView_LoadMultiplePages_VerifyLinkNavigation()
	{
		// Android keeps the native cookie when reopening Options clears the managed container.
		if (Device == TestDevice.Android)
			LoadExamplePageWithTestCookie();

		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement("LoadMultiplePagesButton");
		App.Tap("LoadMultiplePagesButton");
		TapApplyAndWaitForMainPage();
		VerifyJavaScriptTitle("Multiple Pages Navigation");
		if (Device == TestDevice.Android)
			WaitForText("BrowserCookiesLabel", "Browser cookies: []");

		FollowExampleLink();
		VerifyJavaScriptTitle("Example Domain");
		if (Device == TestDevice.Android)
			WaitForText("BrowserCookiesLabel", "Browser cookies: [DotNetMAUICookie=My cookie]");
	}

	// Mac2 reports incorrect WebKit link bounds; activate the DOM link through diagnostics there.
	void FollowExampleLink(bool useBundledPages = false)
	{
		if (Device == TestDevice.Windows)
			App.ScrollDown(WebViewControl, ScrollStrategy.Gesture);

		NavigateAndWait(useBundledPages || Device == TestDevice.Mac ? "FollowFirstLinkButton" : "Go to Page 2 (Example.com)");
	}

#if TEST_FAILS_ON_WINDOWS // No Windows screenshot baseline; the Windows device test covers adding Shadow after navigation.
	[Test, Order(23)]
	public void VerifyWebViewWithShadow()
	{
		App.WaitForElement(Options);
		App.Tap(Options);
		App.WaitForElement("ShadowTrue");
		App.Tap("ShadowTrue");
		TapApplyAndWaitForMainPage(showDiagnostics: false);
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}
#endif
}
