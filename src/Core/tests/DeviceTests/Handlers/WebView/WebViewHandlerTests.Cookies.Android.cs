using System;
using System.Net;
using System.Threading.Tasks;
using AndroidX.WebKit;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

public partial class WebViewHandlerTests
{
	[Fact]
	public Task WebsiteCookieSurvivesNavigationWithEmptyContainer() =>
		InvokeOnMainThreadAsync(async () =>
		{
			var uri = new Uri("https://example.invalid/account/settings");
			var name = "session" + Guid.NewGuid().ToString("N");
			var view = new WebViewStub { Cookies = new CookieContainer() };
			var handler = CreateHandler(view);
			var store = global::Android.Webkit.CookieManager.Instance!;
			handler.NavigatingCanceled(uri.AbsoluteUri);
			store.SetCookie(uri.AbsoluteUri, name + "=website; Path=/account; Secure; HttpOnly");
			try
			{
				handler.NavigatingCanceled(uri.AbsoluteUri);
				Assert.Contains(name + "=website", store.GetCookie(uri.AbsoluteUri), StringComparison.Ordinal);
				var sibling = new Uri("https://example.invalid/account/profile");
				var imported = view.Cookies.GetCookies(sibling)[name];
				if (WebViewFeature.IsFeatureSupported(WebViewFeature.GetCookieInfo))
				{
					Assert.NotNull(imported);
					Assert.Equal("website", imported.Value);
					Assert.True(imported.HttpOnly);
					Assert.True(imported.Secure);
					Assert.Null(view.Cookies.GetCookies(new Uri("http://example.invalid/account/profile"))[name]);
					Assert.Null(view.Cookies.GetCookies(new Uri("https://child.example.invalid/account/profile"))[name]);
					imported.Expired = true;
					handler.NavigatingCanceled(uri.AbsoluteUri);
					Assert.DoesNotContain(name + "=website", store.GetCookie(uri.AbsoluteUri) ?? "", StringComparison.Ordinal);
				}
				else
				{
					Assert.Null(imported);
				}
			}
			finally
			{
				store.SetCookie(uri.AbsoluteUri, name + "=; Max-Age=0; Path=/account; Secure; HttpOnly");
			}
			await Task.CompletedTask;
		});

	[Fact]
	public Task HttpsSyncCanReplaceASecureCookieWithANonSecureCookie() =>
		InvokeOnMainThreadAsync(() =>
		{
			var uri = new Uri("https://example.invalid/account/settings");
			var name = "session" + Guid.NewGuid().ToString("N");
			var view = new WebViewStub { Cookies = new CookieContainer() };
			var handler = CreateHandler(view);
			var store = global::Android.Webkit.CookieManager.Instance!;
			view.Cookies.Add(uri, new Cookie(name, "original", "/account") { Secure = true });
			try
			{
				handler.NavigatingCanceled(uri.AbsoluteUri, isSourceLoad: true);
				Assert.Contains(name + "=original", store.GetCookie(uri.AbsoluteUri) ?? "", StringComparison.Ordinal);

				var managed = view.Cookies.GetCookies(uri)[name]!;
				managed.Secure = false;
				managed.Value = "updated";
				handler.NavigatingCanceled(uri.AbsoluteUri, isSourceLoad: true);

				var httpUri = new UriBuilder(uri) { Scheme = Uri.UriSchemeHttp, Port = -1 }.Uri;
				Assert.Contains(name + "=updated", store.GetCookie(httpUri.AbsoluteUri) ?? "", StringComparison.Ordinal);
			}
			finally
			{
				store.SetCookie(uri.AbsoluteUri, name + "=; Max-Age=0; Path=/account; Secure");
			}
		});

	[Fact]
	public Task UnparseableNativeCookieDoesNotCauseDeletionOfAReissuedCookie() =>
		InvokeOnMainThreadAsync(() =>
		{
			if (!WebViewFeature.IsFeatureSupported(WebViewFeature.GetCookieInfo))
				return;

			var uri = new Uri("https://example.invalid/account/settings");
			var name = "session" + Guid.NewGuid().ToString("N");
			var unrelatedName = "$" + name;
			var view = new WebViewStub { Cookies = new CookieContainer() };
			var handler = CreateHandler(view);
			var store = global::Android.Webkit.CookieManager.Instance!;
			view.Cookies.Add(uri, new Cookie(name, "original", "/account"));
			try
			{
				handler.NavigatingCanceled(uri.AbsoluteUri);
				Assert.Contains(name + "=original", store.GetCookie(uri.AbsoluteUri) ?? "", StringComparison.Ordinal);
				store.SetCookie(uri.AbsoluteUri, unrelatedName + "=unparseable; Path=/account");
				var headers = CookieManagerCompat.GetCookieInfo(store, uri.AbsoluteUri);
				Assert.NotNull(headers);
				var unrelated = Assert.Single(headers, header => header.StartsWith(unrelatedName + "=", StringComparison.Ordinal));
				Assert.Null(WebViewCookieHeader.Parse(uri, unrelated));

				view.Cookies.GetCookies(uri)[name]!.Expired = true;
				handler.NavigatingCanceled(uri.AbsoluteUri);
				Assert.DoesNotContain(name + "=original", store.GetCookie(uri.AbsoluteUri) ?? "", StringComparison.Ordinal);

				store.SetCookie(uri.AbsoluteUri, name + "=reissued; Path=/account");
				handler.NavigatingCanceled(uri.AbsoluteUri);

				var nativeCookies = store.GetCookie(uri.AbsoluteUri) ?? "";
				Assert.Contains(name + "=reissued", nativeCookies, StringComparison.Ordinal);
				Assert.Contains(unrelatedName + "=unparseable", nativeCookies, StringComparison.Ordinal);
				Assert.Equal("reissued", view.Cookies.GetCookies(uri)[name]?.Value);
			}
			finally
			{
				store.SetCookie(uri.AbsoluteUri, name + "=; Max-Age=0; Path=/account");
				store.SetCookie(uri.AbsoluteUri, unrelatedName + "=; Max-Age=0; Path=/account");
			}
		});
}
