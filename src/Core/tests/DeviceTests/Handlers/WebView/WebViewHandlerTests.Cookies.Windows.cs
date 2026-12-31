using System;
using System.Net;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

public partial class WebViewHandlerTests
{
	[Fact]
	public Task WebsiteCookieSurvivesNavigationWithEmptyContainer() =>
		InvokeOnMainThreadAsync(async () =>
		{
			var uri = new Uri("https://example.invalid/");
			var name = "session" + Guid.NewGuid().ToString("N");
			var view = new WebViewStub { Cookies = new CookieContainer() };
			var handler = CreateHandler(view);
			await handler.PlatformView.EnsureCoreWebView2Async();
			var store = handler.PlatformView.CoreWebView2.CookieManager;
			await handler.SyncPlatformCookies(uri.AbsoluteUri);
			var cookie = store.CreateCookie(name, "website", uri.Host, "/");
			store.AddOrUpdateCookie(cookie);
			Assert.Contains(await store.GetCookiesAsync(uri.AbsoluteUri), item => item.Name == name);
			await handler.SyncPlatformCookies(uri.AbsoluteUri);
			Assert.Equal("website", view.Cookies.GetCookies(uri)[name]?.Value);
			Assert.Contains(await store.GetCookiesAsync(uri.AbsoluteUri), item => item.Name == name && item.Value == "website");
			store.DeleteCookie(cookie);
		});
}
