#nullable enable
using System;
using System.Collections.Generic;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.UnitTests.Handlers
{
	// UrlWebViewSource.Headers go only to the origin of the URL they were given with.
	[Category(TestCategory.Core)]
	public class WebViewRequestHeadersTests
	{
		static Dictionary<string, string> Headers(string token = "Bearer secret") =>
			new(StringComparer.OrdinalIgnoreCase) { ["Authorization"] = token, ["X-Tenant"] = "42" };

		static KeyValuePair<string, string>[] Sent(string token = "Bearer secret") =>
			new KeyValuePair<string, string>[] { new("Authorization", token), new("X-Tenant", "42"), new("Accept", "text/html") };

		[Fact]
		public void NewHandlerDoesNotAllocateRequestHeaderState()
		{
			var handler = new WebViewHandler();

			Assert.Null(handler.RequestHeaders);
		}

		[Theory]
		[InlineData("https://example.test:8443//path/to/page?x=a%2Fb#section", "https://example.test:8443//path/to/page?x=a%2Fb#section")]
		[InlineData("https://reader@example.test/path", "https://example.test/path")]
		public void AbsoluteRequestUriPreservesAuthorityAndOmitsUserInfo(string url, string expected) =>
			Assert.Equal(expected, WebViewHandler.CreateAbsoluteRequestUri(url).AbsoluteUri);

		[Theory]
		[InlineData("https://api.example.com/account", "https://api.example.com/other?x=1", true)]
		[InlineData("https://api.example.com/account", "https://API.Example.com:443/", true)]
		[InlineData("https://api.example.com/account", "https://evil.net/", false)]
		[InlineData("https://api.example.com/account", "https://www.example.com/", false)]
		[InlineData("https://api.example.com/account", "http://api.example.com/", false)]
		[InlineData("https://api.example.com/account", "https://api.example.com:8443/", false)]
		[InlineData("http://10.0.2.2:5100/page", "http://10.0.2.2:5101/page", false)]
		[InlineData("https://api.example.com/account", "about:blank", false)]
		[InlineData("https://api.example.com/account", null, false)]
		[InlineData("file:///android_asset/index.html", "file:///android_asset/index.html", false)]
		public void HeadersAreAllowedOnlyOnTheirOrigin(string loaded, string? target, bool expected) =>
			Assert.Equal(expected, new WebViewRequestHeaderScope(loaded, Headers()).IsAllowed(target));

		[Fact]
		public void RequestSnapshotKeepsOriginalHeadersWhenCallerEditsDictionary()
		{
			var callerHeaders = Headers();
			var headers = WebViewRequestHeaderScope.Snapshot(callerHeaders)!;

			callerHeaders["X-Tenant"] = "changed";
			callerHeaders.Remove("Authorization");

			Assert.Equal("42", headers["X-Tenant"]);
			Assert.True(headers.ContainsKey("Authorization"));
		}

		[Fact]
		public void RequestSnapshotKeepsOneValuePerCaseInsensitiveFieldName()
		{
			var callerHeaders = new Dictionary<string, string>(StringComparer.Ordinal)
			{
				["X-Theme"] = "light",
				["x-theme"] = "dark",
			};

			var snapshot = WebViewRequestHeaderScope.Snapshot(callerHeaders)!;

			Assert.Single(snapshot);
			Assert.Equal("dark", snapshot["X-THEME"]);
		}

		[Fact]
		public void HeadersSentToAnotherOriginAreReportedAsLeaked()
		{
			var state = new WebViewRequestHeaders();
			var owner = state.BeginAppleRequest("https://api.example.com/account", Headers());

			Assert.Equal(new[] { "Authorization", "X-Tenant" }, state.FindLeakedHeaders("https://evil.net/landing", Sent()));
			Assert.Empty(state.FindLeakedHeaders("https://api.example.com/landing", Sent(), owner));
			Assert.Equal(new[] { "Authorization", "X-Tenant" }, state.FindLeakedHeaders("https://api.example.com/landing", Sent()));
		}

		[Fact]
		public void OnlyHeadersWithTheValueSentAreLeaked()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://api.example.com/account", Headers());

			// Same names, other values: set by someone else (the engine, the page), not by the app.
			Assert.Empty(state.FindLeakedHeaders("https://evil.net/", new KeyValuePair<string, string>[] { new("Authorization", "Basic other"), new("X-Tenant", "7") }));
		}

		[Fact]
		public void OnlyTheIssuingScopeCanAuthorizeHeadersSharedByDifferentOrigins()
		{
			var state = new WebViewRequestHeaders();
			var first = state.BeginAppleRequest("https://a.example.com/", Headers());
			var second = state.BeginAppleRequest("https://b.example.com/", Headers());

			Assert.Empty(state.FindLeakedHeaders("https://a.example.com/x", Sent(), first));
			Assert.Empty(state.FindLeakedHeaders("https://b.example.com/x", Sent(), second));
			Assert.Equal(new[] { "Authorization", "X-Tenant" }, state.FindLeakedHeaders("https://b.example.com/x", Sent()));
		}

		[Fact]
		public void NothingIsLeakedWithoutHeaders()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://api.example.com/", new Dictionary<string, string>());

			Assert.Empty(state.FindLeakedHeaders("https://evil.net/", Sent()));
		}

		[Fact]
		public void WindowsHeadersRequireTheCurrentNativeRequestMarker()
		{
			const string url = "https://example.test/page";
			var state = new WebViewRequestHeaders();
			var previous = state.BeginWindowsRequest(url, Headers());
			var current = state.BeginWindowsRequest(url, Headers());

			Assert.Null(state.GetWindowsRequestHeaders(url, null));
			Assert.Null(state.GetWindowsRequestHeaders(url, previous));
			Assert.Equal("42", state.GetWindowsRequestHeaders(url, current)?["X-Tenant"]);
			Assert.NotNull(state.GetWindowsRequestHeaders("https://example.test/next", current));
			Assert.Null(state.GetWindowsRequestHeaders("https://other.example.test/next", current));

			state.OnNavigationStarting(1, url, isRedirected: false, canceled: false);
			state.OnNavigationStarting(1, "https://example.test/next", isRedirected: true, canceled: false);
			Assert.Null(state.GetWindowsRequestHeaders("https://example.test/next", null));
			Assert.NotNull(state.GetWindowsRequestHeaders("https://example.test/next", current));

			state.OnNavigationStarting(1, "https://example.test/next", isRedirected: true, canceled: true);
			Assert.Null(state.GetWindowsRequestHeaders(url, current));
		}

		[Fact]
		public void HeadersAreAddedToTheNavigationOnlyOnTheirOrigin()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://api.example.com/start", Headers());
			Assert.Null(state.GetPendingHeaders("https://api.example.com/start")); // its navigation has not started yet

			state.OnNavigationStarting(1, "https://api.example.com/start", isRedirected: false, canceled: false);
			Assert.NotNull(state.GetPendingHeaders("https://api.example.com/start"));

			state.OnNavigationStarting(1, "https://api.example.com/home", isRedirected: true, canceled: false);
			Assert.NotNull(state.GetPendingHeaders("https://api.example.com/home")); // same-origin redirect

			state.OnNavigationStarting(1, "https://evil.net/landing", isRedirected: true, canceled: false);
			Assert.Null(state.GetPendingHeaders("https://evil.net/landing")); // cross-origin redirect

			state.OnCommitted("https://api.example.com/home");
			Assert.Null(state.GetPendingHeaders("https://api.example.com/next")); // a later link or back navigation
		}

		[Fact]
		public void ReloadSendsTheHeadersAgainOnThePageLoadedWithThem()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://api.example.com/start", Headers());
			state.OnCommitted("https://api.example.com/home"); // same-origin redirect

			Assert.Equal("Bearer secret", state.GetReloadHeaders("https://api.example.com/home")!["Authorization"]);
			Assert.Null(state.GetReloadHeaders("https://evil.net/"));
		}

		[Theory]
		[InlineData("https://api.example.com/previous")]
		[InlineData("https://api.example.com/replacement")]
		public void StaleAndroidPageCommitDoesNotConsumeReplacementHeaders(string previous)
		{
			const string replacement = "https://api.example.com/replacement";
			const string redirected = "https://api.example.com/landing";
			var state = new WebViewRequestHeaders();
			state.BeginRequest(previous, Headers("previous"));
			var previousScope = state.PendingScope;
			state.BeginRequest(replacement, Headers("replacement"));
			var pending = state.PendingScope;

			state.OnAndroidPageCommitted(previous, previousScope);
			Assert.Same(pending, state.PendingScope);
			Assert.Null(state.GetReloadHeaders(previous));

			state.OnAndroidRedirect(redirected);
			state.OnAndroidPageCommitted(replacement, pending);
			Assert.Same(pending, state.PendingScope);

			state.OnAndroidPageCommitted(redirected, pending);
			Assert.Null(state.PendingScope);
			Assert.Equal("replacement", state.GetReloadHeaders(redirected)!["Authorization"]);
		}

		[Fact]
		public void ReloadDoesNotSendTheHeadersAfterARedirectToAnotherOrigin()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://api.example.com/start", Headers());
			state.OnCommitted("https://evil.net/landing");

			Assert.Null(state.GetReloadHeaders("https://evil.net/landing"));
		}

		[Fact]
		public void ReloadDoesNotSendTheHeadersOnceAnotherPageIsCommitted()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://api.example.com/start", Headers());
			state.OnCommitted("https://api.example.com/start");
			state.BeginOtherNavigation();
			state.OnCommitted("https://api.example.com/next"); // a link on the same site

			Assert.Null(state.GetReloadHeaders("https://api.example.com/next"));
		}

		[Fact]
		public void ARedirectOfTheNavigationToAnotherOriginIsDropped()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://api.example.com/start", Headers());

			Assert.False(state.MustDropOnRedirect("https://api.example.com/home"));
			Assert.True(state.MustDropOnRedirect("https://evil.net/landing"));
			Assert.True(state.MustDropOnRedirect("http://api.example.com/home"));
		}

		[Fact]
		public void ARedirectDuringAReloadOfThePageWithHeadersIsDropped()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://api.example.com/start", Headers());
			state.OnCommitted("https://api.example.com/start");

			// Native reload or back navigation: the engine can send the headers again, and the page can redirect.
			Assert.True(state.MustDropOnRedirect("https://evil.net/landing"));
		}

		[Fact]
		public void ARedirectOfALinkIsNotTouched()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://api.example.com/start", Headers());
			state.OnCommitted("https://api.example.com/start");
			state.BeginOtherNavigation();

			Assert.False(state.MustDropOnRedirect("https://evil.net/landing"));
		}

		[Fact]
		public void APlainLoadClearsTheHeadersOfThePreviousRequest()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://api.example.com/start", Headers());
			state.BeginRequest("https://api.example.com/plain", null);

			Assert.Null(state.GetPendingHeaders("https://api.example.com/plain"));
			state.OnCommitted("https://api.example.com/plain");
			Assert.Null(state.GetReloadHeaders("https://api.example.com/plain"));
		}

		[Fact]
		public void AppleCommitUsesOnlyTheScopeSuppliedByItsNavigation()
		{
			const string url = "https://api.example.com/page";
			var state = new WebViewRequestHeaders();
			var scope = state.BeginAppleRequest(url, Headers());

			state.OnCommitted(url, null);
			Assert.Null(state.GetReloadHeaders(url));

			state.OnCommitted(url, scope);
			Assert.Same(scope.Headers, state.GetReloadHeaders(url));
		}

		[Fact]
		public void RecentRequestsDoNotForgetTheCommittedHeaderScope()
		{
			const string url = "https://api.example.com/page";
			var state = new WebViewRequestHeaders();
			var scope = state.BeginAppleRequest(url, Headers("Bearer current"));
			state.OnCommitted(url, scope);
			for (var i = 0; i < WebViewRequestHeaders.MaxScopes; i++)
				state.BeginAppleRequest(url, Headers($"Bearer pending-{i}"));

			Assert.Contains("Authorization", state.FindLeakedHeaders(url, Sent("Bearer current")));
			Assert.Empty(state.FindLeakedHeaders(url, Sent("Bearer current"), scope));
		}

		[Fact]
		public void AppleHeaderRecognitionFollowsLiveHistoryAfterRecentRequestsAreEvicted()
		{
			const string url = "https://api.example.com/page";
			const string header = "X-Maui-History";
			var state = new WebViewRequestHeaders();
			var headers = new Dictionary<string, string> { [header] = "earlier page" };
			var scope = state.BeginAppleRequest(url, headers);
			state.RememberAppleHistoryScope(1, url, scope);
			for (var i = 0; i < WebViewRequestHeaders.MaxScopes; i++)
				state.OnCommitted(url, state.BeginAppleRequest(url, Headers($"Bearer newer-{i}")));

			state.PruneAppleHistoryScopes(new() { 1, 2 });
			Assert.Same(scope, state.GetAppleHistoryScope(1, url));
			Assert.Null(state.GetAppleHistoryScope(1, "https://api.example.com/different"));
			Assert.Null(state.GetAppleHistoryScope(2, url));
			Assert.Contains(header, state.FindLeakedHeaders(url, headers));
			Assert.Empty(state.FindLeakedHeaders(url, headers, scope));

			state.PruneAppleHistoryScopes(new() { 2 });
			Assert.Null(state.GetAppleHistoryScope(1, url));
			Assert.Empty(state.FindLeakedHeaders(url, headers));
		}

		[Fact]
		public void OldScopesAreForgottenAfterSixteenRequests()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://first.example.com/", Headers("Bearer first"));
			for (var i = 0; i < 16; i++)
				state.BeginRequest($"https://site{i}.example.com/", Headers($"Bearer {i}"));

			// X-Tenant has the same value in every scope, so it is still recognized; the first token is not.
			Assert.DoesNotContain("Authorization", state.FindLeakedHeaders("https://evil.net/", Sent("Bearer first")));
			Assert.Contains("Authorization", state.FindLeakedHeaders("https://evil.net/", Sent("Bearer 15")));
		}

		// Windows: the pending headers belong to the WebView2 navigation that loads their URL.

		[Fact]
		public void CanceledNavigationDoesNotLeaveHeadersForALaterLink()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://a.example.com/private", Headers());

			state.OnNavigationStarting(7, "https://a.example.com/private", isRedirected: false, canceled: true);

			state.OnNavigationStarting(8, "https://a.example.com/private", isRedirected: false, canceled: false);
			Assert.Null(state.GetPendingHeaders("https://a.example.com/private"));
		}

		[Fact]
		public void FailedNavigationDoesNotLeaveHeadersPending()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://a.example.com/private", Headers());
			state.OnNavigationStarting(7, "https://a.example.com/private", isRedirected: false, canceled: false);
			Assert.NotNull(state.GetPendingHeaders("https://a.example.com/private"));

			state.OnNavigationCompleted(7);

			Assert.Null(state.GetPendingHeaders("https://a.example.com/private"));
		}

		[Fact]
		public void HeadersStayPendingAcrossSameOriginRedirectsOfTheirNavigation()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://a.example.com/private", Headers());
			state.OnNavigationStarting(7, "https://a.example.com/private", isRedirected: false, canceled: false);

			state.OnNavigationStarting(7, "https://a.example.com/login", isRedirected: true, canceled: false);

			Assert.NotNull(state.GetPendingHeaders("https://a.example.com/login"));
		}

		[Fact]
		public void CanceledRedirectDropsTheHeaders()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://a.example.com/private", Headers());
			state.OnNavigationStarting(7, "https://a.example.com/private", isRedirected: false, canceled: false);
			Assert.NotNull(state.GetPendingHeaders("https://a.example.com/private"));

			state.OnNavigationStarting(7, "https://a.example.com/login", isRedirected: true, canceled: true);

			Assert.Null(state.GetPendingHeaders("https://a.example.com/private"));
			Assert.Null(state.GetPendingHeaders("https://a.example.com/login"));
		}

		[Fact]
		public void ANavigationThatReplacesOursDropsTheHeaders()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://a.example.com/private", Headers());
			state.OnNavigationStarting(7, "https://a.example.com/private", isRedirected: false, canceled: false);
			Assert.NotNull(state.GetPendingHeaders("https://a.example.com/private"));

			state.OnNavigationStarting(8, "https://a.example.com/help", isRedirected: false, canceled: false);

			Assert.Null(state.GetPendingHeaders("https://a.example.com/private"));
		}

		[Fact]
		public void ANavigationStartedBeforeOursDoesNotTakeOrDropTheHeaders()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://a.example.com/private", Headers());

			// A link clicked just before the request started: not ours, canceled.
			state.OnNavigationStarting(6, "https://a.example.com/help", isRedirected: false, canceled: true);
			state.OnNavigationCompleted(6);

			Assert.Null(state.GetPendingHeaders("https://a.example.com/help"));
			state.OnNavigationStarting(7, "https://a.example.com/private", isRedirected: false, canceled: false);
			Assert.NotNull(state.GetPendingHeaders("https://a.example.com/private"));
		}

		[Fact]
		public void CompletionOfASupersededNavigationKeepsTheNewerHeaders()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://a.example.com/first", Headers("Bearer first"));
			state.OnNavigationStarting(7, "https://a.example.com/first", isRedirected: false, canceled: false);

			// A newer Source with headers, then the old navigation reports that it was stopped.
			state.BeginRequest("https://a.example.com/second", Headers("Bearer second"));
			state.OnNavigationCompleted(7);
			state.OnNavigationStarting(8, "https://a.example.com/second", isRedirected: false, canceled: false);

			Assert.Equal("Bearer second", state.GetPendingHeaders("https://a.example.com/second")!["Authorization"]);
		}

		[Fact]
		public void CanceledNavigationDoesNotDropReentrantSameUrlReplacement()
		{
			const string url = "https://a.example.com/page";
			var state = new WebViewRequestHeaders();
			state.BeginRequest(url, Headers("first"));
			var initialScope = state.PendingScope;

			state.BeginRequest(url, Headers("replacement"));
			state.OnWindowsNavigationStarting(initialScope, 7, url, isRedirected: false, canceled: true);
			state.OnWindowsNavigationStarting(state.PendingScope, 8, url, isRedirected: false, canceled: false);

			Assert.Equal("replacement", state.GetPendingHeaders(url)?["Authorization"]);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ContentLoadingDoesNotConsumeHeadersForANewerNavigation(bool newerNavigationStarted)
		{
			const string first = "https://a.example.com/first";
			const string second = "https://a.example.com/second";
			var state = new WebViewRequestHeaders();
			state.BeginRequest(first, Headers("first"));
			state.OnNavigationStarting(7, first, isRedirected: false, canceled: false);
			state.BeginRequest(second, Headers("second"));
			if (newerNavigationStarted)
				state.OnNavigationStarting(8, second, isRedirected: false, canceled: false);

			state.OnWindowsContentLoading(7, first);

			Assert.Null(state.GetReloadHeaders(first));
			if (!newerNavigationStarted)
				state.OnNavigationStarting(8, second, isRedirected: false, canceled: false);
			Assert.Equal("second", state.GetPendingHeaders(second)!["Authorization"]);

			state.OnWindowsContentLoading(8, second);
			Assert.Equal("second", state.GetReloadHeaders(second)!["Authorization"]);
		}

		[Fact]
		public void OrdinaryContentLoadingClearsThePreviousReloadScope()
		{
			const string first = "https://a.example.com/first";
			const string second = "https://a.example.com/second";
			var state = new WebViewRequestHeaders();
			state.BeginRequest(first, Headers());
			state.OnNavigationStarting(7, first, isRedirected: false, canceled: false);
			state.OnWindowsContentLoading(7, first);
			Assert.NotNull(state.GetReloadHeaders(first));

			state.OnWindowsContentLoading(8, second);

			Assert.Null(state.GetReloadHeaders(second));
		}

		[Fact]
		public void ClearingStateDropsCommittedAndPendingHeaders()
		{
			const string first = "https://a.example.com/first";
			const string second = "https://a.example.com/second";
			var state = new WebViewRequestHeaders();
			state.BeginRequest(first, Headers("first"));
			state.OnNavigationStarting(7, first, isRedirected: false, canceled: false);
			state.OnWindowsContentLoading(7, first);
			state.BeginRequest(second, Headers("second"));
			state.OnNavigationStarting(8, second, isRedirected: false, canceled: false);
			Assert.NotNull(state.GetReloadHeaders(first));
			Assert.NotNull(state.GetPendingHeaders(second));
			Assert.Contains("Authorization", state.FindLeakedHeaders("https://third.example.com/", Sent("first")));

			state.Clear();

			Assert.Null(state.GetReloadHeaders(first));
			Assert.Null(state.GetPendingHeaders(second));
			Assert.Empty(state.FindLeakedHeaders("https://third.example.com/", Sent("first")));
		}

		[Fact]
		public void AnIframeOfThePageStillDisplayedDoesNotGetTheHeaders()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://a.example.com/private", Headers());
			state.OnNavigationStarting(7, "https://a.example.com/private", isRedirected: false, canceled: false);

			// While waiting for the response, the old page reloads a same-origin iframe.
			Assert.Null(state.GetPendingHeaders("https://a.example.com/widget"));
			Assert.NotNull(state.GetPendingHeaders("https://a.example.com/private"));
		}

		[Fact]
		public void AfterARedirectOnlyItsTargetGetsTheHeaders()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://a.example.com/private", Headers());
			state.OnNavigationStarting(7, "https://a.example.com/private", isRedirected: false, canceled: false);
			state.OnNavigationStarting(7, "https://a.example.com/login", isRedirected: true, canceled: false);

			Assert.Null(state.GetPendingHeaders("https://a.example.com/private"));
			Assert.NotNull(state.GetPendingHeaders("https://a.example.com/login"));
		}

		[Fact]
		public void TheFragmentIsNotPartOfTheRequestedUrl()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://a.example.com/page#section", Headers());
			state.OnNavigationStarting(7, "https://a.example.com/page#section", isRedirected: false, canceled: false);

			Assert.NotNull(state.GetPendingHeaders("https://a.example.com/page"));
		}

		[Fact]
		public void WindowsNavigationWithPunycodeHostKeepsHeadersForReload()
		{
			const string source = "https://b\u00fccher.example:8443/catalog?q=1#section";
			const string nativeUrl = "https://xn--bcher-kva.example:8443/catalog?q=1";
			var state = new WebViewRequestHeaders();
			var headers = Headers();
			state.BeginWindowsRequest(source, headers);
			state.OnNavigationStarting(7, nativeUrl, isRedirected: false, canceled: false);
			state.OnWindowsContentLoading(7, nativeUrl);

			Assert.Same(headers, state.GetReloadHeaders(nativeUrl));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TheNavigationIsBoundByItsNormalizedUrl(bool canceled)
		{
			const string normalizedUrl = "https://a.example.com/";
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://A.Example.com", Headers());

			state.OnNavigationStarting(7, normalizedUrl, isRedirected: false, canceled);

			if (canceled)
			{
				state.OnNavigationStarting(8, normalizedUrl, isRedirected: false, canceled: false);
				Assert.Null(state.GetPendingHeaders(normalizedUrl));
			}
			else
				Assert.NotNull(state.GetPendingHeaders(normalizedUrl));
		}
	}
}
