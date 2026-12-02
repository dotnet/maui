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
		public void HeadersSentToAnotherOriginAreReportedAsLeaked()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://api.example.com/account", Headers());

			Assert.Equal(new[] { "Authorization", "X-Tenant" }, state.FindLeakedHeaders("https://evil.net/landing", Sent()));
			Assert.Empty(state.FindLeakedHeaders("https://api.example.com/landing", Sent()));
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
		public void AHeaderGivenToBothOriginsIsKept()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://a.example.com/", Headers());
			state.BeginRequest("https://b.example.com/", Headers());

			Assert.Empty(state.FindLeakedHeaders("https://b.example.com/x", Sent()));
			Assert.Equal(new[] { "Authorization", "X-Tenant" }, state.FindLeakedHeaders("https://c.example.com/x", Sent()));
		}

		[Fact]
		public void NothingIsLeakedWithoutHeaders()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://api.example.com/", new Dictionary<string, string>());

			Assert.Empty(state.FindLeakedHeaders("https://evil.net/", Sent()));
		}

		[Fact]
		public void HeadersAreAddedToTheNavigationOnlyOnTheirOrigin()
		{
			var state = new WebViewRequestHeaders();
			state.BeginRequest("https://api.example.com/start", Headers());

			Assert.NotNull(state.GetPendingHeaders("https://api.example.com/start"));
			Assert.NotNull(state.GetPendingHeaders("https://api.example.com/home")); // same-origin redirect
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
	}
}
