using System;
using System.Collections.Generic;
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

		[Fact]
		public void ImportsSecureScopedCookiesWithoutRewritingNativeCookies()
		{
			var jar = new CookieContainer();
			var state = new WebViewCookieReconciler();
			var store = new RecordingStore();
			var native = new List<Cookie>
			{
				Create("collision", ".example.com"),
				Create("root", "example.com"),
				new("wider", "domain", "/", ".example.com"),
				new("token", "account", "/account", "example.com") { Secure = true, Expires = DateTime.UtcNow.AddDays(1) },
			};
			var uri = new Uri("https://example.com/account/settings");

			state.Sync(jar, uri, native, store);
			state.Sync(jar, uri, native, store);

			Assert.Empty(store.Writes);
			Assert.Contains(jar.GetCookies(new Uri("https://example.com/account/profile")), c => c.Value == "account");
			Assert.DoesNotContain(jar.GetCookies(new Uri("http://example.com/account/profile")), c => c.Value == "account");
			var subdomain = Assert.Single(jar.GetCookies(new Uri("https://child.example.com/account/profile")));
			Assert.Equal("domain", subdomain.Value);
			Assert.Contains(jar.GetAllCookies(), c => c.Value == "root" && c.Domain == "example.com" && c.Path == "/");
			Assert.DoesNotContain(jar.GetAllCookies(), c => c.Value == "collision");
		}

		[Fact]
		public void AppFlagsAreWrittenEvenWhenTheNativeValueMatches()
		{
			var uri = new Uri("https://example.com/");
			var jar = new CookieContainer();
			jar.Add(uri, new Cookie("token", "same", "/") { HttpOnly = true });
			var state = new WebViewCookieReconciler();
			var store = new RecordingStore();

			state.Sync(jar, uri, new List<Cookie> { Create("same", "example.com") }, store);

			Assert.True(Assert.Single(store.Writes).HttpOnly);
		}

		[Fact]
		public void WebsiteRenewalPreservesAppConfiguredHttpOnly()
		{
			var uri = new Uri("https://example.com/");
			var jar = new CookieContainer();
			jar.Add(uri, new Cookie("token", "initial", "/") { HttpOnly = true });
			var state = new WebViewCookieReconciler();
			var store = new RecordingStore();
			state.Sync(jar, uri, new List<Cookie> { new("token", "initial", "/", uri.Host) { HttpOnly = true } }, store);

			state.Sync(jar, uri, new List<Cookie> { Create("renewed", uri.Host) }, store);

			var written = Assert.Single(store.Writes);
			Assert.Equal("renewed", written.Value);
			Assert.True(written.HttpOnly);
			Assert.True(Assert.Single(jar.GetCookies(uri)).HttpOnly);
		}

		[Theory]
		[InlineData("example.com")]
		[InlineData(".example.com")]
		public void AndroidCookieHeaderPreservesCommaInPathAndNativeDomainScope(string domain)
		{
			var uri = new Uri("https://example.com/account,settings/profile");
			var cookie = WebViewCookieHeader.Parse(uri, $"token=website; Expires=Wed, 09 Jun 2038 10:18:14 GMT; Path=/account,settings; Secure; HttpOnly; Domain={domain}");

			Assert.NotNull(cookie);
			Assert.Equal("token", cookie.Name);
			Assert.Equal("website", cookie.Value);
			Assert.Equal("/account,settings", cookie.Path);
			Assert.Equal(domain, cookie.Domain);
			Assert.True(cookie.Secure);
			Assert.True(cookie.HttpOnly);
			Assert.Equal(2038, cookie.Expires.Year);
		}

		[Theory]
		[InlineData("first,second", "/account")]
		[InlineData("first,second", "/account,settings")]
		[InlineData("\"first,second\"", "/account,settings")]
		public void AndroidCookieHeaderImportsLiteralCommaInValue(string value, string path)
		{
			var uri = new Uri($"https://example.com{path}/profile");
			var cookie = WebViewCookieHeader.Parse(uri, $"token={value}; Path={path}; Secure; HttpOnly; Domain=example.com");
			Assert.NotNull(cookie);

			var jar = new CookieContainer(1, 1, value.Length);
			var store = new RecordingStore();
			var state = new WebViewCookieReconciler();
			state.Sync(jar, uri, new List<Cookie> { cookie }, store);
			state.Sync(jar, uri, new List<Cookie> { cookie }, store);

			var imported = Assert.Single(jar.GetCookies(uri));
			Assert.Equal("token", imported.Name);
			Assert.Equal(value, imported.Value);
			Assert.Equal($"token={value}", jar.GetCookieHeader(uri));
			Assert.Equal(path, imported.Path);
			Assert.True(imported.Secure);
			Assert.True(imported.HttpOnly);
			Assert.Empty(jar.GetCookies(new Uri($"https://child.example.com{path}/profile")));
			Assert.Empty(jar.GetCookies(new Uri(uri, $"{path}-other/profile")));
			Assert.Empty(store.Writes);
			Assert.Equal(0, store.RejectedCount);
		}

		[Fact]
		public void AndroidNativeDomainDistinguishesExplicitAndImplicitDomains()
		{
			var uri = new Uri("https://example.com/account/profile");
			var childUri = new Uri("https://child.example.com/account/profile");
			var jar = new CookieContainer();
			jar.Add(uri, new Cookie("host", "host", "/account") { Secure = true });
			jar.Add(uri, new Cookie("domain", "domain", "/account", uri.Host) { Secure = true });
			var host = jar.GetCookies(uri)["host"]!;
			var domain = jar.GetCookies(uri)["domain"]!;

			Assert.Equal(uri.Host, WebViewCookieHeader.GetNativeDomain(jar, uri, host));
			Assert.Same(domain, jar.GetCookies(childUri)["domain"]);
			Assert.Equal("." + uri.Host, WebViewCookieHeader.GetNativeDomain(jar, uri, domain));
			Assert.Equal("." + uri.Host, WebViewCookieHeader.GetNativeDomain(jar, childUri, domain));
		}

		[Fact]
		public void CaseVariantDoesNotOverwriteTheManagedCookie()
		{
			var uri = new Uri("https://example.com/");
			var jar = new CookieContainer();
			jar.Add(uri, new Cookie("Token", "managed", "/"));
			var store = new RecordingStore();

			new WebViewCookieReconciler().Sync(jar, uri, new List<Cookie> { Create("website", "example.com") }, store);

			var managed = Assert.Single(jar.GetCookies(uri));
			Assert.Equal("Token", managed.Name);
			Assert.Equal("managed", managed.Value);
		}

		[Fact]
		public void ContainerEvictionDoesNotDeleteNativeCookie()
		{
			var uri = new Uri("https://example.com/");
			var jar = new CookieContainer(2, 1, 16);
			var state = new WebViewCookieReconciler();
			var store = new RecordingStore();
			var root = Create("root", "example.com");

			state.Sync(jar, uri, new List<Cookie> { root }, store);
			jar.Add(uri, new Cookie("evicts", "root", "/"));
			Assert.Null(jar.GetCookies(uri)[root.Name]);
			state.Sync(jar, uri, new List<Cookie> { root }, store);

			Assert.Empty(store.Deletes);
		}

		[Fact]
		public void ExplicitExpiryDeletesOnlyTheOriginalNativeIdentity()
		{
			var uri = new Uri("https://example.com/account/settings");
			var jar = new CookieContainer();
			var state = new WebViewCookieReconciler();
			var store = new RecordingStore();
			var root = Create("root", "example.com");
			var scoped = Create("scoped", "example.com", "/account");

			state.Sync(jar, uri, new List<Cookie> { root, scoped }, store);
			var managed = Assert.Single(jar.GetCookies(uri), cookie => cookie.Path == "/account");
			managed.Expired = true;
			state.Sync(jar, new Uri("https://example.com/account/nested/page"), new List<Cookie> { scoped, root }, store);

			Assert.Equal("/account", Assert.Single(store.Deletes).Path);
			Assert.Equal("root", Assert.Single(jar.GetCookies(uri)).Value);
		}

		[Fact]
		public void ExplicitExpiryUsesCurrentSecureCookieAndRetriesUnconfirmedDeletion()
		{
			var uri = new Uri("https://example.com/account/settings");
			var jar = new CookieContainer();
			var state = new WebViewCookieReconciler();
			var store = new RecordingStore { ConfirmDeletion = false };
			state.Sync(jar, uri, new List<Cookie> { Create("original", uri.Host, "/account") }, store);
			Assert.Single(jar.GetCookies(uri)).Expired = true;

			var renewed = Create("renewed", uri.Host, "/account");
			renewed.Secure = true;
			state.Sync(jar, uri, new List<Cookie> { renewed }, store);

			Assert.True(Assert.Single(store.Deletes).Secure);
			Assert.Empty(jar.GetCookies(uri));
			state.Sync(jar, uri, null, store);
			store.ConfirmDeletion = true;
			state.Sync(jar, uri, new List<Cookie> { renewed }, store);

			Assert.Equal(3, store.Deletes.Count);
			Assert.Empty(jar.GetCookies(uri));
		}

		[Theory]
		[InlineData("Token", true)]
		[InlineData("token", false)]
		public void ExplicitExpiryDeletesOnlyWhenTheExactNameIsNotReplaced(string replacementName, bool deletesOriginal)
		{
			var uri = new Uri("https://example.com/");
			var jar = new CookieContainer();
			var state = new WebViewCookieReconciler();
			var store = new RecordingStore();
			var original = Create("original", uri.Host);

			state.Sync(jar, uri, new List<Cookie> { original }, store);
			Assert.Single(jar.GetCookies(uri)).Expired = true;
			jar.Add(uri, new Cookie(replacementName, "replacement", "/"));
			state.Sync(jar, uri, new List<Cookie> { original }, store);

			if (deletesOriginal)
				Assert.Equal("token", Assert.Single(store.Deletes).Name);
			else
				Assert.Empty(store.Deletes);
			Assert.Equal(replacementName, Assert.Single(store.Writes).Name);
			Assert.Equal("replacement", Assert.Single(jar.GetCookies(uri)).Value);
		}

		[Fact]
		public void UnavailableMetadataDoesNotExpireOrRewriteAnUnchangedAppCookie()
		{
			var uri = new Uri("https://example.com/");
			var jar = new CookieContainer();
			jar.Add(uri, new Cookie("token", "managed", "/"));
			var state = new WebViewCookieReconciler();
			var store = new RecordingStore();

			state.Sync(jar, uri, null, store);
			state.Sync(jar, uri, null, store);

			Assert.Equal("managed", Assert.Single(jar.GetCookies(uri)).Value);
			Assert.Single(store.Writes);
		}

		[Fact]
		public void SourceLoadReseedsUnchangedAppCookieWhenMetadataIsUnavailable()
		{
			var uri = new Uri("https://example.com/");
			var jar = new CookieContainer();
			jar.Add(uri, new Cookie("token", "managed", "/"));
			var state = new WebViewCookieReconciler();
			var store = new RecordingStore();
			state.Sync(jar, uri, null, store, reseedWithoutSnapshot: true);
			store.Writes.Clear();

			state.Sync(jar, uri, null, store, reseedWithoutSnapshot: true);
			state.Sync(jar, uri, null, store);

			Assert.Equal("managed", Assert.Single(store.Writes).Value);
		}

		[Theory]
		[InlineData("", true)]
		[InlineData("token_other=website; Token=website", true)]
		[InlineData("other=website; token=rotated", false)]
		public void LinkNavigationReseedsOnlyMissingAppCookiesWhenMetadataIsUnavailable(string legacyCookieHeader, bool reseeds)
		{
			var uri = new Uri("https://example.com/");
			var jar = new CookieContainer();
			jar.Add(uri, new Cookie("token", "managed", "/"));
			var state = new WebViewCookieReconciler();
			var store = new RecordingStore();
			state.Sync(jar, uri, null, store, reseedWithoutSnapshot: true);
			store.Writes.Clear();

			state.Sync(jar, new Uri(uri, "account"), null, store, legacyCookieHeader: legacyCookieHeader);

			Assert.Equal("managed", Assert.Single(jar.GetCookies(uri)).Value);
			Assert.Empty(store.Deletes);
			if (reseeds)
				Assert.Equal("managed", Assert.Single(store.Writes).Value);
			else
				Assert.Empty(store.Writes);
		}

		[Fact]
		public void OversizedNativeCookieDoesNotAbortOtherImports()
		{
			var uri = new Uri("https://example.com/");
			var jar = new CookieContainer(2, 2, 8);
			var store = new RecordingStore();
			var oversized = new Cookie("large", "oversized", "/", "example.com");

			new WebViewCookieReconciler().Sync(jar, uri, new List<Cookie> { oversized, Create("ok", "example.com") }, store);

			Assert.Equal(1, store.RejectedCount);
			Assert.Equal("ok", Assert.Single(jar.GetCookies(uri)).Value);
		}

		sealed class RecordingStore : WebViewCookieReconciler.IStore
		{
			public List<Cookie> Writes { get; } = new();
			public List<Cookie> Deletes { get; } = new();
			public int RejectedCount { get; private set; }
			public bool ConfirmDeletion { get; set; } = true;

			public void Write(Cookie cookie) => Writes.Add(cookie);
			public bool TryDelete(Cookie cookie)
			{
				Deletes.Add(cookie);
				return ConfirmDeletion;
			}
			public void LogRejectedCookie() => RejectedCount++;
		}
	}
}
