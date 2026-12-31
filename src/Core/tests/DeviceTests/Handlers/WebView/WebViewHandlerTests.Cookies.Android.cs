using System;
using System.Net;
using System.Threading.Tasks;
using AndroidX.WebKit;
using Microsoft.Maui.DeviceTests.Stubs;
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
}
