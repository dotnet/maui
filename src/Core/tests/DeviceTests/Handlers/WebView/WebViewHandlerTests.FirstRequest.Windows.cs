using System;
using System.Net;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

public partial class WebViewHandlerTests
{
	[Fact]
	public Task FirstNavigationHasAppCookie() =>
		InvokeOnMainThreadAsync(async () =>
		{
			var uri = new Uri("https://example.invalid/");
			var name = "first" + Guid.NewGuid().ToString("N");
			var view = new WebViewStub { Cookies = new CookieContainer() };
			view.Cookies.Add(uri, new Cookie(name, "app", "/"));
			var handler = CreateHandler(view);
			var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			handler.PlatformView.NavigationStarting += (_, args) =>
			{
				args.Cancel = true;
				ready.TrySetResult(true);
			};
			view.Source = new UrlWebViewSourceStub { Url = uri.AbsoluteUri };
			handler.UpdateValue(nameof(IWebView.Source));
			await ready.Task.WaitAsync(TimeSpan.FromSeconds(15));
			var store = handler.PlatformView.CoreWebView2.CookieManager;
			var cookies = await store.GetCookiesAsync(uri.AbsoluteUri);
			Assert.Contains(cookies, cookie => cookie.Name == name && cookie.Value == "app");
			store.DeleteCookies(name, uri.AbsoluteUri);
		});
}
