using System.Net;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.UnitTests.Handlers
{
	[Category(TestCategory.Core)]
	public class WebViewCookieSyncStateTests
	{
		static Cookie Create(string value = "fresh", string domain = "127.0.0.1") =>
			new Cookie("token", value, "/", domain);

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
			state.Record("127.0.0.1", "token", "fresh");

			Assert.Equal(CookieSyncResult.Expire, state.ResolveContainerCookie(Create(), existsOnPlatform: false));
		}

		[Fact]
		public void CookieTheAppChangedKeepsItsValueAndIsPushedToTheWebView()
		{
			var state = new WebViewCookieSyncState();
			state.Record("127.0.0.1", "token", "old");
			var cookie = Create("new");

			Assert.Equal(CookieSyncResult.Keep, state.ResolveContainerCookie(cookie, existsOnPlatform: true));
			Assert.True(state.ShouldPushToPlatform(cookie, platformValue: "old"));
		}

		[Fact]
		public void CookieTheWebsiteRenewedTakesTheWebViewValueAndIsNotPushedBack()
		{
			var state = new WebViewCookieSyncState();
			state.Record("127.0.0.1", "token", "old");
			var cookie = Create("old");

			Assert.Equal(CookieSyncResult.TakePlatformValue, state.ResolveContainerCookie(cookie, existsOnPlatform: true));
			Assert.False(state.ShouldPushToPlatform(cookie, platformValue: "renewed"));
		}

		[Fact]
		public void OnlyCookiesSyncedBeforeAreDeletedFromTheWebView()
		{
			var state = new WebViewCookieSyncState();
			state.Record("127.0.0.1", "token", "fresh");

			Assert.True(state.ShouldDeleteFromPlatform("127.0.0.1", "token"));
			Assert.False(state.ShouldDeleteFromPlatform("127.0.0.1", "session"));

			state.Forget("127.0.0.1", "token");
			Assert.False(state.ShouldDeleteFromPlatform("127.0.0.1", "token"));
		}

		[Fact]
		public void CookiesAreRememberedByTheirOwnDomainAndName()
		{
			var state = new WebViewCookieSyncState();
			state.Record(".Example.com", "token", "shared");

			Assert.True(state.WasSynced("example.com", "token"));
			Assert.False(state.WasSynced("www.example.com", "token"));
			Assert.False(state.AppChanged(Create("shared", "example.com")));
			Assert.True(state.AppChanged(Create("other", "example.com")));
		}
	}
}
