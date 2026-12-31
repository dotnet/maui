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
			var store = global::Android.Webkit.CookieManager.Instance!;
			handler.NavigatingCanceled(uri.AbsoluteUri);
			store.SetCookie(uri.AbsoluteUri, name + "=website; Path=/");
			handler.NavigatingCanceled(uri.AbsoluteUri);
			Assert.Contains(name + "=website", store.GetCookie(uri.AbsoluteUri), StringComparison.Ordinal);
			Assert.Equal("website", view.Cookies.GetCookies(uri)[name]?.Value);
			store.SetCookie(uri.AbsoluteUri, name + "=; Max-Age=0; Path=/");
			await Task.CompletedTask;
		});
}
