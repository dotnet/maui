#if ANDROID || WINDOWS
using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Platform;
using Xunit;
#if WINDOWS
using Microsoft.Web.WebView2.Core;
#endif

namespace Microsoft.Maui.DeviceTests
{
	public partial class WebViewHandlerTests
	{
		[Fact]
		public async Task HttpOnlyCookiesRemainHiddenAfterReload()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var uri = new Uri($"https://cookies-{Guid.NewGuid():N}.example.com/");
				var secretCookie = new Cookie("SecretCookie", "secret_value", "/", uri.Host) { HttpOnly = true };
				var visibleCookie = new Cookie("VisibleCookie", "visible_value", "/", uri.Host);
				var webView = new WebViewStub { Cookies = new CookieContainer() };
				webView.Cookies.Add(uri, secretCookie);
				webView.Cookies.Add(uri, visibleCookie);
				secretCookie = webView.Cookies.GetCookies(uri)[secretCookie.Name];

				await AttachAndRun(webView, async handler =>
				{
					const string html = "<html><body>Cookie test</body></html>";
#if ANDROID
					var platformView = handler.PlatformView;
					var originalClient = OperatingSystem.IsAndroidVersionAtLeast(26) ? platformView.WebViewClient : null;
					using var client = new CookieTestWebViewClient(handler, html);
#elif WINDOWS
					await handler.PlatformView.EnsureCoreWebView2Async();
					var coreWebView = handler.PlatformView.CoreWebView2;
					coreWebView.AddWebResourceRequestedFilter(uri.AbsoluteUri, CoreWebView2WebResourceContext.All);
					void Respond(CoreWebView2 sender, CoreWebView2WebResourceRequestedEventArgs args)
					{
						var content = new MemoryStream(Encoding.UTF8.GetBytes(html));
						args.Response = sender.Environment.CreateWebResourceResponse(
							content.AsRandomAccessStream(), 200, "OK", "Content-Type: text/html");
					}
					coreWebView.WebResourceRequested += Respond;
#endif
					try
					{
#if ANDROID
						platformView.SetWebViewClient(client);
#endif
						for (var cycle = 0; cycle < 2; cycle++)
						{
							var navigated = new TaskCompletionSource<WebNavigationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
							webView.NavigatedDelegate = (_, url, result) =>
							{
								if (url == uri.AbsoluteUri)
									navigated.TrySetResult(result);
							};

							if (cycle == 0)
							{
								webView.Source = new UrlWebViewSourceStub { Url = uri.AbsoluteUri };
								handler.UpdateValue(nameof(IWebView.Source));
							}
							else
							{
								handler.Invoke(nameof(IWebView.Reload), null);
							}

							Assert.Equal(WebNavigationResult.Success, await navigated.Task.WaitAsync(TimeSpan.FromSeconds(15)));
							var documentCookies = await webView.EvaluateJavaScriptAsync("document.cookie");
							Assert.Contains("VisibleCookie=visible_value", documentCookies, StringComparison.Ordinal);
							Assert.DoesNotContain("SecretCookie", documentCookies, StringComparison.Ordinal);

#if ANDROID
							var nativeCookies = global::Android.Webkit.CookieManager.Instance.GetCookie(uri.AbsoluteUri);
							Assert.Contains("SecretCookie=secret_value", nativeCookies, StringComparison.Ordinal);
							Assert.Contains("VisibleCookie=visible_value", nativeCookies, StringComparison.Ordinal);
#elif WINDOWS
							var nativeCookies = await coreWebView.CookieManager.GetCookiesAsync(uri.AbsoluteUri);
							var nativeSecret = Assert.Single(nativeCookies, cookie => cookie.Name == secretCookie.Name);
							Assert.Equal(secretCookie.Value, nativeSecret.Value);
							Assert.True(nativeSecret.IsHttpOnly);
							Assert.True(nativeSecret.IsSession);
							var nativeVisible = Assert.Single(nativeCookies, cookie => cookie.Name == visibleCookie.Name);
							Assert.Equal(visibleCookie.Value, nativeVisible.Value);
							Assert.False(nativeVisible.IsHttpOnly);
							Assert.True(nativeVisible.IsSession);
#endif
							Assert.Same(secretCookie, webView.Cookies.GetCookies(uri)[secretCookie.Name]);
							Assert.True(secretCookie.HttpOnly);
							Assert.False(secretCookie.Expired);
							Assert.Equal(DateTime.MinValue, secretCookie.Expires);
							Assert.Equal(visibleCookie.Value, webView.Cookies.GetCookies(uri)[visibleCookie.Name].Value);
						}
					}
					finally
					{
#if ANDROID
						// Detach the temporary peer before disposing it. Restore the original on API 26+,
						// where handler teardown reads the active client.
						platformView.StopLoading();
						platformView.SetWebViewClient(originalClient);
						var manager = global::Android.Webkit.CookieManager.Instance;
						manager.SetCookie(uri.AbsoluteUri, "SecretCookie=; Max-Age=0");
						manager.SetCookie(uri.AbsoluteUri, "VisibleCookie=; Max-Age=0");
#elif WINDOWS
						coreWebView.WebResourceRequested -= Respond;
						coreWebView.CookieManager.DeleteCookiesWithDomainAndPath(secretCookie.Name, uri.Host, "/");
						coreWebView.CookieManager.DeleteCookiesWithDomainAndPath(visibleCookie.Name, uri.Host, "/");
#endif
					}
				});
			});
		}

#if ANDROID
		class CookieTestWebViewClient : MauiWebViewClient
		{
			readonly string _html;

			public CookieTestWebViewClient(WebViewHandler handler, string html) : base(handler)
			{
				_html = html;
			}

			public override global::Android.Webkit.WebResourceResponse ShouldInterceptRequest(
				global::Android.Webkit.WebView view, global::Android.Webkit.IWebResourceRequest request)
				=> new global::Android.Webkit.WebResourceResponse("text/html", "UTF-8",
					new MemoryStream(Encoding.UTF8.GetBytes(_html)));
		}
#endif
	}
}
#endif
