using System;
using System.Net;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

public partial class WebViewHandlerTests
{
	[Fact]
	public Task NavigationCompletionDoesNotNotifyDisconnectedView() =>
		InvokeOnMainThreadAsync(async () =>
		{
			var navigated = false;
			var view = new WebViewStub
			{
				Cookies = new CookieContainer(),
				NavigatedDelegate = (_, _, _) => navigated = true,
			};
			var handler = CreateHandler(view);
			var platformView = handler.PlatformView;
			var sync = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			try
			{
				var completion = handler.SendNavigatedAsync("https://example.invalid/", WebNavigationEvent.NewPage,
					WebNavigationResult.Success, () => sync.Task);
				Assert.False(completion.IsCompleted);

				((IElementHandler)handler).DisconnectHandler();
				Assert.Null(((IElementHandler)handler).VirtualView);
				sync.SetResult();

				await completion;
				Assert.False(navigated);
			}
			finally
			{
				sync.TrySetCanceled();
				((IElementHandler)handler).DisconnectHandler();
				platformView.Close();
			}
		});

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
