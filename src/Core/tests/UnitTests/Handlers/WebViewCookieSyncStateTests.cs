using System;
using System.Net;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.UnitTests.Handlers
{
	[Category(TestCategory.Core)]
	public class WebViewCookieSyncStateTests
	{
		static Cookie Create(string value = "fresh", string domain = "127.0.0.1", string path = "/") =>
			new Cookie("token", value, path, domain);

		[Fact]
		public void CookieTheAppAddedAfterTheLastSyncIsKeptWhenTheWebViewDoesNotHaveItYet()
		{
			var state = new WebViewCookieSyncState();

			Assert.Equal(CookieSyncResult.Keep, state.ResolveContainerCookie(Create(), existsOnPlatform: false));
			Assert.True(state.ShouldPushToPlatform(Create(), platformValue: null));
		}

		[Fact]
		public void CookieTheWebsiteRemovedIsExpiredInTheContainer()
		{
			var state = new WebViewCookieSyncState();
			state.Record("127.0.0.1", "/", "token", "fresh");

			Assert.Equal(CookieSyncResult.Expire, state.ResolveContainerCookie(Create(), existsOnPlatform: false));
		}

		[Fact]
		public void CookieTheAppChangedKeepsItsValueAndIsPushedToTheWebView()
		{
			var state = new WebViewCookieSyncState();
			state.Record("127.0.0.1", "/", "token", "old");
			var cookie = Create("new");

			Assert.Equal(CookieSyncResult.Keep, state.ResolveContainerCookie(cookie, existsOnPlatform: true));
			Assert.True(state.ShouldPushToPlatform(cookie, platformValue: "old"));
		}

		[Fact]
		public void CookieTheAppChangedIsNotExpiredWhenTheWebsiteRemovedTheOldValue()
		{
			var state = new WebViewCookieSyncState();
			state.Record("127.0.0.1", "/", "token", "old");
			var cookie = Create("new");

			Assert.Equal(CookieSyncResult.Keep, state.ResolveContainerCookie(cookie, existsOnPlatform: false));
			Assert.True(state.ShouldPushToPlatform(cookie, platformValue: null));
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void CookieTheAppRenewedWithTheSameValueIsKeptAndPushed(bool existsOnPlatform)
		{
			var state = new WebViewCookieSyncState();
			var cookie = Create();
			var oldExpiry = DateTime.UtcNow.Date.AddDays(1);
			state.Record(cookie.Domain, cookie.Path, cookie.Name, cookie.Value, oldExpiry);
			cookie.Expires = oldExpiry.AddDays(1);

			Assert.Equal(CookieSyncResult.Keep, state.ResolveContainerCookie(cookie, existsOnPlatform));
			Assert.True(state.ShouldPushToPlatform(cookie, existsOnPlatform ? cookie.Value : null, oldExpiry));
			Assert.False(state.ShouldPushToPlatform(cookie, cookie.Value, cookie.Expires));
		}

		[Fact]
		public void CookieTheWebsiteRenewedTakesTheWebViewValueAndIsNotPushedBack()
		{
			var state = new WebViewCookieSyncState();
			state.Record("127.0.0.1", "/", "token", "old");
			var cookie = Create("old");

			Assert.Equal(CookieSyncResult.TakePlatformValue, state.ResolveContainerCookie(cookie, existsOnPlatform: true));
			Assert.False(state.ShouldPushToPlatform(cookie, platformValue: "renewed"));
		}

		[Fact]
		public void OnlyCookiesSyncedBeforeAreDeletedFromTheWebView()
		{
			var state = new WebViewCookieSyncState();
			state.Record("127.0.0.1", "/", "token", "fresh");

			Assert.True(state.WasSynced("127.0.0.1", "/", "token"));
			Assert.False(state.WasSynced("127.0.0.1", "/", "session"));

			state.Forget("127.0.0.1", "/", "token");
			Assert.False(state.WasSynced("127.0.0.1", "/", "token"));
		}

		[Fact]
		public void SameNameCookiesKeepSeparateBaselinesByDomainAndPath()
		{
			var state = new WebViewCookieSyncState();
			state.Record(".Example.com", "/", "token", "root");
			state.Record(".Example.com", "/account", "token", "account");

			Assert.False(state.AppChanged(Create("root", "example.com")));
			Assert.False(state.AppChanged(Create("account", "example.com", "/account")));
			Assert.True(state.AppChanged(Create("account", "example.com", "/public")));
			Assert.True(state.AppChanged(Create("account", "www.example.com", "/account")));
			var cookie = Create("account", "example.com", "/account");
			Assert.True(WebViewCookieSyncState.MatchesIdentity(cookie, ".Example.com", "/account", "token"));
			Assert.False(WebViewCookieSyncState.MatchesIdentity(cookie, ".Example.com", "/", "token"));
			Assert.False(WebViewCookieSyncState.MatchesIdentity(cookie, "www.example.com", "/account", "token"));
		}

		[Theory]
		[InlineData("https://example.com/public", ".example.com", false, false)]
		[InlineData("https://example.com/accounting", ".example.com", false, false)]
		[InlineData("https://example.com/account", ".example.com", false, true)]
		[InlineData("https://www.example.com/account/status", ".example.com", false, true)]
		[InlineData("https://www.example.com/account/status", "example.com", false, false)]
		[InlineData("https://notexample.com/account", ".example.com", false, false)]
		[InlineData("http://example.com/account", ".example.com", true, false)]
		public void ScopedPlatformCookiesOnlyApplyToMatchingRequests(string url, string domain, bool secure, bool applies)
		{
			Assert.Equal(applies, WebViewCookieSyncState.AppliesToUri(new Uri(url), domain, "/account", secure));
		}

		[Fact]
		public void ReplacingContainerRebasesValuesWithoutForgettingRemovableCookies()
		{
			var state = new WebViewCookieSyncState();
			var original = new CookieContainer();
			var replacement = new CookieContainer();
			var cookie = Create("old");
			state.UseContainer(original);
			state.Record(cookie.Domain, cookie.Path, cookie.Name, cookie.Value);

			state.UseContainer(original);
			Assert.False(state.ShouldPushToPlatform(cookie, platformValue: "renewed"));

			state.UseContainer(replacement);
			Assert.Equal(CookieSyncResult.Keep, state.ResolveContainerCookie(cookie, existsOnPlatform: true));
			Assert.True(state.ShouldPushToPlatform(cookie, platformValue: "renewed"));
			Assert.True(state.WasSynced(cookie.Domain, cookie.Path, cookie.Name));
		}
	}
}
