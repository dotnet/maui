#nullable enable annotations

using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using ObjCRuntime;
using WebKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class WebViewTests
	{
		[Theory]
		[InlineData("example.test", "example.test", true)]
		[InlineData("example.test", "notexample.test", false)]
		[InlineData("example.test", "sub.example.test", false)]
		[InlineData(".example.test", "EXAMPLE.TEST", true)]
		[InlineData(".example.test", "sub.example.test", true)]
		[InlineData(".example.test", "notexample.test", false)]
		[InlineData(".sub.example.test", "example.test", false)]
		[InlineData("", "example.test", false)]
		[InlineData(".", "example.test", false)]
		public void AppleCookieScopeMatchesOnlyItsHostOrDomain(string cookieDomain, string host, bool matches)
		{
			Assert.Equal(matches, WebViewHandler.CookieMatchesHost(cookieDomain, host));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task AppleResponseCookieUsesNativeNameCasing(bool originalStillExists)
		{
			SetupBuilder();
			var domain = $"{Guid.NewGuid():N}.example.test";
			var uri = new Uri($"https://{domain}/");
			var jar = new CookieContainer();
			jar.Add(uri, new Cookie("session", "old", "/"));
			var webView = new WebView { Cookies = jar, WidthRequest = 100, HeightRequest = 100 };
			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				var store = handler.PlatformView.Configuration.WebsiteDataStore.HttpCookieStore;
				using var original = new NSHttpCookie(new Cookie("session", "original", "/", domain));
				using var updated = new NSHttpCookie(new Cookie("Session", "new", "/", domain));
				if (originalStillExists)
					await store.SetCookieAsync(original);
				await store.SetCookieAsync(updated);
				try
				{
					await handler.SyncPlatformCookiesToVirtualViewAsync(uri.AbsoluteUri);

					var managedCookies = jar.GetCookies(uri);
					Assert.Equal(1, managedCookies.Count);
					var managed = managedCookies[0];
					Assert.Equal(originalStillExists ? "session" : "Session", managed.Name);
					Assert.Equal(originalStillExists ? "original" : "new", managed.Value);
					var native = await store.GetAllCookiesAsync();
					Assert.Contains(native, cookie => cookie.Domain == domain && cookie.Name == "Session" && cookie.Value == "new");
					Assert.Equal(originalStillExists, Array.Exists(native, cookie => cookie.Domain == domain && cookie.Name == "session"));
				}
				finally
				{
					await store.DeleteCookieAsync(updated);
					if (originalStillExists)
						await store.DeleteCookieAsync(original);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task AppleResponseCookieKeepsHostOnlyScopeWhenDomainCookieIsGone(bool leadingDot)
		{
			SetupBuilder();
			var domain = $"{Guid.NewGuid():N}.example.test";
			var uri = new Uri($"https://{domain}/");
			var jar = new CookieContainer();
			jar.Add(uri, new Cookie("scope", "domain", "/", leadingDot ? $".{domain}" : domain));
			var childUri = new Uri($"https://child.{domain}/");
			Assert.Equal("domain", jar.GetCookies(childUri)["scope"]?.Value);
			var webView = new WebView { Cookies = jar, WidthRequest = 100, HeightRequest = 100 };

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				var store = handler.PlatformView.Configuration.WebsiteDataStore.HttpCookieStore;
				using var hostOnly = new NSHttpCookie(new Cookie("scope", "host", "/", domain));
				await store.SetCookieAsync(hostOnly);
				try
				{
					Assert.Contains(await store.GetAllCookiesAsync(), cookie => cookie.Name == "scope" && cookie.Domain == domain);
					await handler.SyncPlatformCookiesToVirtualViewAsync(uri.AbsoluteUri);

					var managedCookies = jar.GetCookies(uri);
					Assert.Single(managedCookies);
					var managed = managedCookies[0];
					Assert.Equal("host", managed.Value);
					Assert.Equal(domain, managed.Domain);
					Assert.Empty(jar.GetCookies(childUri));
				}
				finally
				{
					await store.DeleteCookieAsync(hostOnly);
				}
			});
		}

		[Fact]
		public async Task ClearingSourceUrlDoesNotCancelAcceptedLink()
		{
			SetupBuilder();
			using var server = new LoopbackHttpServer(request => LoopbackHttpResponse.Html(
				request.Path == "/first" ? "<a href='/next'>Continue</a>" : "next"));
			var firstUrl = $"{server.Origin}/first";
			var nextUrl = $"{server.Origin}/next";
			var source = new UrlWebViewSource { Url = firstUrl };
			var webView = new WebView { WidthRequest = 100, HeightRequest = 100, Source = source };
			webView.Navigating += (_, args) =>
			{
				if (args.Url == nextUrl)
					source.Url = null;
			};

			var first = WaitForNavigatedAsync(webView, firstUrl);
			await AttachAndRun<WebViewHandler>(webView, async _ =>
			{
				await first;
				var next = WaitForNavigatedAsync(webView, nextUrl);
				await webView.EvaluateJavaScriptAsync("document.querySelector('a').click(); 'clicked';");
				await next;
				Assert.Null(source.Url);
				await AssertPageTextAsync(webView, "next");
			});
		}

		[Fact]
		public async Task UnrelatedAppleCookieDoesNotFailFirstHostSynchronization()
		{
			SetupBuilder();

			var cookieName = $"MauiCookie{Guid.NewGuid():N}";
			var domain = $"{Guid.NewGuid():N}.example.test";
			var matching = new Uri($"https://{domain}/");
			var unrelated = new Uri($"https://not{domain}/");
			var webView = new WebView { Cookies = new CookieContainer(), WidthRequest = 100, HeightRequest = 100 };
			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				var store = handler.PlatformView.Configuration.WebsiteDataStore.HttpCookieStore;
				using var stored = new NSHttpCookie(new Cookie(cookieName, "stored", "/", domain));
				await store.SetCookieAsync(stored);
				try
				{
					Assert.True(await handler.SyncPlatformCookiesAsync(unrelated.AbsoluteUri));
					Assert.Null(webView.Cookies.GetCookies(unrelated)[cookieName]);
					Assert.True(await handler.SyncPlatformCookiesAsync(matching.AbsoluteUri));
					Assert.Equal("stored", webView.Cookies.GetCookies(matching)[cookieName]?.Value);
				}
				finally
				{
					await store.DeleteCookieAsync(stored);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ClearingSourceDoesNotDiscardPendingPlainCookieBackedUrl(bool clearUrl)
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(_ => LoopbackHttpResponse.Html("ready"));
			var url = $"{server.Origin}/plain";
			var webView = new WebView { Cookies = new CookieContainer(), WidthRequest = 100, HeightRequest = 100 };
			webView.Cookies.Add(new Uri(url), new Cookie("MauiPlainLoad", "ready", "/"));

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				var loaded = WaitForNavigatedAsync(webView, url);
				var source = new UrlWebViewSource { Url = url };
				webView.Source = source;
				Assert.True(Assert.IsType<MauiWKWebView>(handler.PlatformView).HasPendingUrlLoad);
				if (clearUrl)
					source.Url = null;
				else
					webView.Source = null;

				await loaded;
				Assert.Contains("MauiPlainLoad=ready", Assert.Single(server.RequestsFor("/plain")).GetHeader("Cookie"), StringComparison.Ordinal);
			});
		}

		[Fact]
		public async Task AppleCookieSyncPreservesOtherPathsAndSecureAttribute()
		{
			SetupBuilder();
			var domain = $"{Guid.NewGuid():N}.example.test";
			var http = new Uri($"http://{domain}/public");
			var https = new Uri($"https://{domain}/private/page");
			var jar = new CookieContainer();
			var webView = new WebView { Cookies = jar, WidthRequest = 100, HeightRequest = 100 };
			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				var store = handler.PlatformView.Configuration.WebsiteDataStore.HttpCookieStore;
				using var publicCookie = new NSHttpCookie(new Cookie("session", "public", "/public", domain));
				using var privateCookie = new NSHttpCookie(new Cookie("session", "private", "/private", domain) { Secure = true });
				await store.SetCookieAsync(publicCookie);
				await store.SetCookieAsync(privateCookie);
				try
				{
					Assert.True(await handler.SyncPlatformCookiesAsync(http.AbsoluteUri));
					Assert.Equal("public", jar.GetCookies(http)["session"]?.Value);
					var imported = Assert.IsType<Cookie>(jar.GetCookies(https)["session"]);
					Assert.Equal("private", imported.Value);
					Assert.True(imported.Secure);
					Assert.Null(jar.GetCookies(new Uri($"http://{domain}/private/page"))["session"]);
					Assert.Contains(await store.GetAllCookiesAsync(), cookie => cookie.Domain == domain && cookie.Path == "/private");

					jar.GetCookies(http)["session"].Expired = true;
					Assert.True(await handler.SyncPlatformCookiesAsync(http.AbsoluteUri));
					Assert.Contains(await store.GetAllCookiesAsync(), cookie => cookie.Domain == domain && cookie.Path == "/private");
				}
				finally
				{
					await store.DeleteCookieAsync(publicCookie);
					await store.DeleteCookieAsync(privateCookie);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task AppleResponseCookieForAnotherPathSurvivesNextLoad(bool alreadyManaged)
		{
			SetupBuilder();
			var domain = $"{Guid.NewGuid():N}.example.test";
			var login = new Uri($"https://{domain}/login");
			var account = new Uri($"https://{domain}/account");
			var jar = new CookieContainer();
			if (alreadyManaged)
				jar.Add(account, new Cookie("session", "old", "/account"));
			jar.Add(account, new Cookie("preference", "dark", "/account"));
			var webView = new WebView { Cookies = jar, WidthRequest = 100, HeightRequest = 100 };

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				var store = handler.PlatformView.Configuration.WebsiteDataStore.HttpCookieStore;
				using var oldSession = new NSHttpCookie(new Cookie("session", "old", "/account", domain));
				using var session = new NSHttpCookie(new Cookie("session", "signed-in", "/account", domain));
				using var preference = new NSHttpCookie(new Cookie("preference", "light", "/account", domain));
				try
				{
					if (alreadyManaged)
						await store.SetCookieAsync(oldSession);
					await store.SetCookieAsync(preference);
					Assert.True(await handler.SyncPlatformCookiesAsync(login.AbsoluteUri));
					Assert.Contains(await store.GetAllCookiesAsync(),
						cookie => cookie.Domain == domain && cookie.Name == "preference" && cookie.Value == "light");
					await store.SetCookieAsync(session);
					await handler.SyncPlatformCookiesToVirtualViewAsync(login.AbsoluteUri);

					Assert.Null(jar.GetCookies(login)["session"]);
					Assert.Equal("signed-in", jar.GetCookies(account)["session"]?.Value);
					Assert.Equal("dark", jar.GetCookies(account)["preference"]?.Value);
					Assert.True(await handler.SyncPlatformCookiesAsync(account.AbsoluteUri));
					Assert.Contains(await store.GetAllCookiesAsync(),
						cookie => cookie.Domain == domain && cookie.Path == "/account" && cookie.Value == "signed-in");
					Assert.Contains(await store.GetAllCookiesAsync(),
						cookie => cookie.Domain == domain && cookie.Name == "preference" && cookie.Value == "dark");
				}
				finally
				{
					await store.DeleteCookieAsync(session);
					await store.DeleteCookieAsync(preference);
				}
			});
		}

		[Fact]
		public async Task AppleResponseCookieUpdatesFlagsAndExpiryOnExistingManagedCookie()
		{
			SetupBuilder();
			var domain = $"{Guid.NewGuid():N}.example.test";
			var uri = new Uri($"https://{domain}/");
			var jar = new CookieContainer();
			var originalExpiry = DateTime.UtcNow.AddMinutes(10);
			jar.Add(uri, new Cookie("session", "old", "/") { HttpOnly = true, Expires = originalExpiry });
			var webView = new WebView { Cookies = jar, WidthRequest = 100, HeightRequest = 100 };
			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				var store = handler.PlatformView.Configuration.WebsiteDataStore.HttpCookieStore;
				using var updated = new NSHttpCookie(new Cookie("session", "new", "/", domain)
				{
					Secure = true,
					Expires = originalExpiry.AddHours(1),
				});
				await store.SetCookieAsync(updated);
				try
				{
					await handler.SyncPlatformCookiesToVirtualViewAsync(uri.AbsoluteUri);

					var managed = Assert.IsType<Cookie>(jar.GetCookies(uri)["session"]);
					Assert.Equal("new", managed.Value);
					Assert.False(managed.HttpOnly);
					Assert.True(managed.Secure);
					var native = Assert.Single(await store.GetAllCookiesAsync(), cookie => cookie.Domain == domain && cookie.Name == "session");
					Assert.False(native.IsHttpOnly);
					Assert.True(native.IsSecure);
					var nativeExpiry = native.ExpiresDate;
					Assert.NotNull(nativeExpiry);
					Assert.True(managed.Expires > originalExpiry);
					Assert.Equal((DateTime)nativeExpiry, managed.Expires);
				}
				finally
				{
					await store.DeleteCookieAsync(updated);
				}
			});
		}

		[Fact]
		public async Task ClearingSourceUrlDoesNotCancelCookieBackedReload()
		{
			SetupBuilder();
			using var server = new LoopbackHttpServer(_ => LoopbackHttpResponse.Html("ready"));
			var url = $"{server.Origin}/plain";
			var source = new UrlWebViewSource { Url = url };
			var webView = new WebView { Source = source, Cookies = new CookieContainer(), WidthRequest = 100, HeightRequest = 100 };
			var loaded = WaitForNavigatedAsync(webView, url);
			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await loaded;
				var reloaded = WaitForNavigatedAsync(webView, url);
				var reload = WebViewHandler.ReloadAsync(handler, webView);
				source.Url = null;
				await reload;
				await reloaded;
				Assert.Equal(2, server.RequestsFor("/plain").Count);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task HistoryNavigationSupersedesCookieBackedReload(bool forward)
		{
			SetupBuilder();
			using var server = new LoopbackHttpServer(_ => LoopbackHttpResponse.Html("ready"));
			var firstUrl = $"{server.Origin}/first";
			var secondUrl = $"{server.Origin}/second";
			var webView = new WebView
			{
				Source = new UrlWebViewSource { Url = firstUrl },
				Cookies = new CookieContainer(),
				WidthRequest = 100,
				HeightRequest = 100,
			};
			var first = WaitForNavigatedAsync(webView, firstUrl);
			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await first;
				var second = WaitForNavigatedAsync(webView, secondUrl);
				webView.Source = new UrlWebViewSource { Url = secondUrl };
				await second;
				if (forward)
				{
					var back = WaitForNavigatedAsync(webView, firstUrl);
					webView.GoBack();
					await back;
				}

				Assert.True(forward ? handler.PlatformView.CanGoForward : handler.PlatformView.CanGoBack);
				var destination = WaitForNavigatedAsync(webView, forward ? secondUrl : firstUrl);
				var reload = WebViewHandler.ReloadAsync(handler, webView);
				Assert.False(reload.IsCompleted, "The reload must still be waiting for native cookie synchronization.");
				if (forward)
					webView.GoForward();
				else
					webView.GoBack();

				await reload;
				var navigationDelegate = Assert.IsType<MauiWebViewNavigationDelegate>(handler.PlatformView.NavigationDelegate);
				Assert.Equal(forward ? WebNavigationEvent.Forward : WebNavigationEvent.Back, navigationDelegate.CurrentNavigationEvent);
				await destination;
			});
		}

		[Fact]
		public async Task VetoedCookieBackedReplacementDoesNotCancelAllowedLink()
		{
			SetupBuilder();
			using var server = new LoopbackHttpServer(request => LoopbackHttpResponse.Html(
				request.Path == "/first" ? "<a href='/next'>Continue</a>" : request.Path));
			var firstUrl = $"{server.Origin}/first";
			var nextUrl = $"{server.Origin}/next";
			var replacementUrl = $"{server.Origin}/replacement";
			var webView = new WebView
			{
				Source = new UrlWebViewSource { Url = firstUrl },
				Cookies = new CookieContainer(),
				WidthRequest = 100,
				HeightRequest = 100,
			};
			var first = WaitForNavigatedAsync(webView, firstUrl);
			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await first;
				var platformView = Assert.IsType<MauiWKWebView>(handler.PlatformView);
				var next = WaitForNavigatedAsync(webView, nextUrl);
				var replacementPending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				var replacementVetoed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				webView.Navigating += (_, args) =>
				{
					if (args.Url == nextUrl)
					{
						webView.Source = new UrlWebViewSource { Url = replacementUrl };
						replacementPending.TrySetResult(platformView.HasPendingUrlLoad);
					}
					else if (args.Url == replacementUrl)
					{
						args.Cancel = true;
						replacementVetoed.TrySetResult();
					}
				};
				await webView.EvaluateJavaScriptAsync("document.querySelector('a').click(); 'clicked';");
				Assert.True(await replacementPending.Task.WaitAsync(RequestHeadersTimeout));
				await replacementVetoed.Task.WaitAsync(RequestHeadersTimeout);
				await next;
				await AssertPageTextAsync(webView, "/next");
				Assert.Empty(server.RequestsFor("/replacement"));
			});
		}

		[Fact]
		public async Task NativeBackSupersedesCookieBackedReloadAfterRefresh()
		{
			SetupBuilder();
			using var server = new LoopbackHttpServer(request => LoopbackHttpResponse.Html(request.Path));
			var firstUrl = $"{server.Origin}/first";
			var secondUrl = $"{server.Origin}/second";
			var webView = new WebView
			{
				Source = new UrlWebViewSource { Url = firstUrl },
				Cookies = new CookieContainer(),
				WidthRequest = 100,
				HeightRequest = 100,
			};
			var first = WaitForNavigatedAsync(webView, firstUrl);
			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await first;
				var second = WaitForNavigatedAsync(webView, secondUrl);
				webView.Source = new UrlWebViewSource { Url = secondUrl };
				await second;
				var refreshed = WaitForNavigatedAsync(webView, secondUrl);
				await WebViewHandler.ReloadAsync(handler, webView);
				await refreshed;
				Assert.True(handler.PlatformView.CanGoBack);
				Assert.Equal(WebNavigationEvent.Refresh,
					Assert.IsType<MauiWebViewNavigationDelegate>(handler.PlatformView.NavigationDelegate).CurrentNavigationEvent);

				var platformView = Assert.IsType<MauiWKWebView>(handler.PlatformView);
				var nextReloadVersion = platformView.BeginReload() + 1;
				var pendingReload = new TaskCompletionSource<(Task Reload, bool WasPending)>(TaskCreationOptions.RunContinuationsAsynchronously);
				webView.Navigating += (_, args) =>
				{
					if (args.Url == firstUrl && !pendingReload.Task.IsCompleted)
					{
						var reload = WebViewHandler.ReloadAsync(handler, webView);
						pendingReload.SetResult((reload, !reload.IsCompleted));
					}
				};
				var back = WaitForNavigatedAsync(webView, firstUrl);
				platformView.GoBack();
				var (reload, wasPending) = await pendingReload.Task.WaitAsync(RequestHeadersTimeout);
				Assert.True(wasPending);
				Assert.False(platformView.IsCurrentReload(nextReloadVersion));
				await reload;
				await back;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task OnlyAcceptedLinkSupersedesCookieBackedReload(bool cancel)
		{
			SetupBuilder();
			using var server = new LoopbackHttpServer(request => LoopbackHttpResponse.Html(
				request.Path == "/first" ? "<a href='/next'>Continue</a>" : "next"));
			var firstUrl = $"{server.Origin}/first";
			var nextUrl = $"{server.Origin}/next";
			var webView = new WebView
			{
				Source = new UrlWebViewSource { Url = firstUrl },
				Cookies = new CookieContainer(),
				WidthRequest = 100,
				HeightRequest = 100,
			};
			var first = WaitForNavigatedAsync(webView, firstUrl);
			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await first;
				var destination = WaitForNavigatedAsync(webView, cancel ? firstUrl : nextUrl);
				var pendingReload = new TaskCompletionSource<(Task Reload, bool WasPending)>(TaskCreationOptions.RunContinuationsAsynchronously);

				// Start the reload in the policy callback so cookie synchronization overlaps the link decision.
				webView.Navigating += (_, args) =>
				{
					if (args.Url != nextUrl || pendingReload.Task.IsCompleted)
						return;

					args.Cancel = cancel;
					var reload = WebViewHandler.ReloadAsync(handler, webView);
					pendingReload.SetResult((reload, !reload.IsCompleted));
				};

				await webView.EvaluateJavaScriptAsync("document.querySelector('a').click(); 'clicked';");
				var (reload, wasPending) = await pendingReload.Task.WaitAsync(TimeSpan.FromSeconds(30));
				Assert.True(wasPending, "The reload must still be waiting for native cookie synchronization.");
				await reload;

				var navigationDelegate = Assert.IsType<MauiWebViewNavigationDelegate>(handler.PlatformView.NavigationDelegate);
				Assert.Equal(cancel, navigationDelegate.CurrentNavigationEvent == WebNavigationEvent.Refresh);
				await destination;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReloadFromRefreshNavigatingSendsUpdatedCookies(bool withHeaders)
		{
			SetupBuilder();
			var cookieName = $"MauiReload{Guid.NewGuid():N}";
			var updatedRequest = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			using var server = new LoopbackHttpServer(request =>
			{
				if (request.Path == "/refresh" && request.GetHeader("Cookie")?.Contains($"{cookieName}=updated", StringComparison.Ordinal) == true)
					updatedRequest.TrySetResult();
				return LoopbackHttpResponse.Html("ready");
			});
			var url = $"{server.Origin}/refresh";
			var webView = withHeaders ? CreateWebViewWithHeaders(url) : new WebView
			{
				Source = new UrlWebViewSource { Url = url },
				WidthRequest = 100,
				HeightRequest = 100,
			};
			webView.Cookies = new CookieContainer();
			var loaded = WaitForNavigatedAsync(webView, url);
			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await loaded;
				var pendingReload = new TaskCompletionSource<(Task Reload, bool WasPending)>(TaskCreationOptions.RunContinuationsAsynchronously);
				webView.Navigating += (_, args) =>
				{
					if (args.NavigationEvent != WebNavigationEvent.Refresh || pendingReload.Task.IsCompleted)
						return;

					var cookies = new CookieContainer();
					cookies.Add(new Uri(url), new Cookie(cookieName, "updated", "/"));
					webView.Cookies = cookies;
					var reload = WebViewHandler.ReloadAsync(handler, webView);
					pendingReload.SetResult((reload, !reload.IsCompleted));
				};

				webView.Reload();
				var (reload, wasPending) = await pendingReload.Task.WaitAsync(RequestHeadersTimeout);
				Assert.True(wasPending, "The second reload must wait for native cookie synchronization.");
				await reload.WaitAsync(RequestHeadersTimeout);
				await updatedRequest.Task.WaitAsync(RequestHeadersTimeout);
			});
		}

		[Fact]
		public async Task ReloadAfterAssigningHtmlDoesNotReplayPreviousUrl()
		{
			SetupBuilder();
			using var server = new LoopbackHttpServer(HeaderGatedRoutes);
			var url = $"{server.Origin}/protected";
			var webView = CreateWebViewWithHeaders(url);
			var loaded = WaitForNavigatedAsync(webView, url);
			await AttachAndRun<WebViewHandler>(webView, async _ =>
			{
				await loaded;
				var htmlUrl = $"{server.Origin}/html";
				var htmlLoaded = WaitForNavigatedAsync(webView, htmlUrl);
				webView.Source = new HtmlWebViewSource { BaseUrl = htmlUrl, Html = "replacement HTML" };
				webView.Reload();
				await htmlLoaded;
				await AssertPageTextAsync(webView, "replacement HTML");
				Assert.Single(server.RequestsFor("/protected"));
			});
		}

		[Fact]
		public async Task ReloadAfterBackRestoresCommittedRequestHeaders()
		{
			SetupBuilder();
			using var server = new LoopbackHttpServer(request => request.Path == "/plain"
				? LoopbackHttpResponse.Html("plain page")
				: HeaderGatedRoutes(request));
			var url = $"{server.Origin}/protected";
			var otherUrl = $"{server.Origin}/plain";
			var webView = CreateWebViewWithHeaders(url);
			var loaded = WaitForNavigatedAsync(webView, url);
			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await loaded;
				var other = WaitForNavigatedAsync(webView, otherUrl);
				webView.Source = new UrlWebViewSource { Url = otherUrl };
				await other;
				var back = WaitForNavigatedAsync(webView, url);
				webView.GoBack();
				await back;

				Assert.True(handler.RequestHeaders?.GetReloadHeaders(url)?[RequestHeaderName] == RequestHeaderValue,
					"Going back did not restore the request header scope of the committed history item.");
				var reloaded = WaitForNavigatedAsync(webView, url);
				var beforeReload = server.RequestsFor("/protected").Count;
				webView.Reload();
				await reloaded;
				var requests = server.RequestsFor("/protected");
				Assert.Equal(beforeReload + 1, requests.Count);
				Assert.Equal(RequestHeaderValue, requests[^1].GetHeader(RequestHeaderName));
			});
		}

		[Fact]
		public async Task HeaderSourceIsRestoredAfterWebContentProcessTerminates()
		{
			SetupBuilder();
			using var server = new LoopbackHttpServer(HeaderGatedRoutes);
			var url = $"{server.Origin}/protected";
			var webView = CreateWebViewWithHeaders(url);
			var loaded = WaitForNavigatedAsync(webView, url);
			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await loaded;
				var restored = WaitForNavigatedAsync(webView, url);
				KillWebContentProcess(handler.PlatformView);
				await restored;
				AssertAllCarryHeader(server.RequestsFor("/protected"), expectedCount: 2);
			});
		}

		[Fact]
		public async Task SourceAssignedDuringProcessTerminationOwnsRecovery()
		{
			SetupBuilder();
			using var server = new LoopbackHttpServer(request => request.Path == "/replacement"
				? LoopbackHttpResponse.Html("replacement")
				: HeaderGatedRoutes(request));
			var firstUrl = $"{server.Origin}/protected";
			var replacementUrl = $"{server.Origin}/replacement";
			var webView = CreateWebViewWithHeaders(firstUrl);
			webView.Cookies = new CookieContainer();
			var loaded = WaitForNavigatedAsync(webView, firstUrl);

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await loaded;
				var restored = WaitForNavigatedAsync(webView, replacementUrl);
				var navigationDelegate = Assert.IsType<MauiWebViewNavigationDelegate>(handler.PlatformView.NavigationDelegate);
				webView.ProcessTerminated += (_, _) => webView.Source = new UrlWebViewSource { Url = replacementUrl };

				KillWebContentProcess(handler.PlatformView);
				await restored;

				await AssertPageTextAsync(webView, "replacement");
				Assert.Null(navigationDelegate.LastProcessTerminationReload);
				AssertAllCarryHeader(server.RequestsFor("/protected"), expectedCount: 1);
			});
		}

		[Fact]
		public async Task ClearingSourceUrlDoesNotDiscardResponseCookieSynchronization()
		{
			SetupBuilder();

			var cookieName = $"MauiResponse{Guid.NewGuid():N}";
			using var server = new LoopbackHttpServer(_ => LoopbackHttpResponse.Html("ready") with
			{
				SetCookie = $"{cookieName}=refreshed; Path=/",
			});
			var uri = new Uri($"{server.Origin}/plain");
			var source = new UrlWebViewSource { Url = uri.AbsoluteUri };
			var webView = new WebView { Source = source, WidthRequest = 100, HeightRequest = 100 };
			var loaded = WaitForNavigatedAsync(webView, uri.AbsoluteUri);

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await loaded;
				var cookies = new CookieContainer();
				cookies.Add(uri, new Cookie(cookieName, "old", "/"));
				webView.Cookies = cookies;

				var synchronization = handler.SyncPlatformCookiesToVirtualViewAsync(uri.AbsoluteUri);
				Assert.False(synchronization.IsCompleted);
				source.Url = null;
				await synchronization;

				Assert.Equal("refreshed", cookies.GetCookies(uri)[cookieName]?.Value);
			});
		}

		[Fact]
		public async Task ReloadBeforeFirstCookieBackedUrlDoesNotDiscardSource()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(_ => LoopbackHttpResponse.Html("first page"));
			var url = $"{server.Origin}/start";
			var webView = new WebView { Cookies = new CookieContainer(), WidthRequest = 100, HeightRequest = 100 };
			webView.Cookies.Add(new Uri(url), new Cookie("MauiStartup", "ready", "/"));

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				var loaded = WaitForNavigatedAsync(webView, url);
				webView.Source = new UrlWebViewSource { Url = url };
				Assert.Null(handler.PlatformView.Url);
				webView.Reload();

				await loaded;
				await AssertPageTextAsync(webView, "first page");
				Assert.Contains("MauiStartup=ready", Assert.Single(server.RequestsFor("/start")).GetHeader("Cookie"), StringComparison.Ordinal);
			});
		}

		[Fact]
		public async Task ReloadOfCurrentPageDoesNotDiscardPendingCookieBackedSource()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(request => LoopbackHttpResponse.Html(request.Path));
			var firstUrl = $"{server.Origin}/first";
			var secondUrl = $"{server.Origin}/second";
			var webView = new WebView
			{
				Source = new UrlWebViewSource { Url = firstUrl },
				WidthRequest = 100,
				HeightRequest = 100,
			};
			var firstLoaded = WaitForNavigatedAsync(webView, firstUrl);

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await firstLoaded;
				webView.Cookies = new CookieContainer();
				webView.Cookies.Add(new Uri(secondUrl), new Cookie("MauiReload", "ready", "/"));

				var secondLoaded = WaitForNavigatedAsync(webView, secondUrl);
				webView.Source = new UrlWebViewSource { Url = secondUrl };
				Assert.True(Assert.IsType<MauiWKWebView>(handler.PlatformView).HasPendingUrlLoad);
				webView.Reload();

				await secondLoaded;
				await AssertPageTextAsync(webView, "/second");
				Assert.Contains("MauiReload=ready", Assert.Single(server.RequestsFor("/second")).GetHeader("Cookie"), StringComparison.Ordinal);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ClearingHtmlDuringLinkNavigationDoesNotCancelIt(bool useCustomWebView)
		{
			if (useCustomWebView)
				EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
					handlers.AddHandler<WebView, NullHtmlNoOpHandler>()));
			else
				SetupBuilder();

			using var server = new LoopbackHttpServer(request => LoopbackHttpResponse.Html(request.Path));
			var startUrl = $"{server.Origin}/start";
			var nextUrl = $"{server.Origin}/next";
			var source = new HtmlWebViewSource { BaseUrl = startUrl, Html = $"<a href='{nextUrl}'>Continue</a>" };
			var webView = new WebView { Source = source, WidthRequest = 100, HeightRequest = 100 };
			var startLoaded = WaitForNavigatedAsync(webView, startUrl);
			webView.Navigating += (_, args) =>
			{
				if (args.Url == nextUrl)
					source.Html = null;
			};

			await AttachAndRun(webView, async handler =>
			{
				if (useCustomWebView)
					Assert.IsType<NullHtmlNoOpWebView>(Assert.IsType<NullHtmlNoOpHandler>(handler).PlatformView);

				await startLoaded;
				var nextLoaded = WaitForNavigatedAsync(webView, nextUrl);
				await webView.EvaluateJavaScriptAsync("document.querySelector('a').click(); 'clicked';");
				await nextLoaded;
				Assert.Null(source.Html);
				await AssertPageTextAsync(webView, "/next");
			});
		}

		sealed class NullHtmlNoOpHandler : WebViewHandler
		{
			protected override WKWebView CreatePlatformView() => new NullHtmlNoOpWebView(this);
		}

		sealed class NullHtmlNoOpWebView : WKWebView, IWebViewDelegate
		{
			readonly MauiWebViewNavigationDelegate _navigationDelegate;

			public NullHtmlNoOpWebView(WebViewHandler handler) : base(CoreGraphics.CGRect.Empty, new WKWebViewConfiguration())
			{
				_navigationDelegate = new MauiWebViewNavigationDelegate(handler);
				NavigationDelegate = _navigationDelegate;
			}

			public void LoadHtml(string? html, string? baseUrl)
			{
				if (html is not null)
				{
					using var nativeBaseUrl = baseUrl is null ? null : new NSUrl(baseUrl);
					LoadHtmlString(html, nativeBaseUrl);
				}
			}

			public void LoadUrl(string? url)
			{
				if (url is not null)
				{
					using var nativeUrl = new NSUrl(url);
					using var request = new NSUrlRequest(nativeUrl);
					LoadRequest(request);
				}
			}
		}

		[Fact]
		public async Task CanceledSourceDoesNotSupplyHeadersForAnOrdinaryLinkOrItsReload()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(request => LoopbackHttpResponse.Html(request.Path == "/start"
				? "<a href='/help'>Continue</a>"
				: request.Path));
			var startUrl = $"{server.Origin}/start";
			var canceledUrl = $"{server.Origin}/canceled";
			var helpUrl = $"{server.Origin}/help";
			var webView = new WebView
			{
				Source = new UrlWebViewSource { Url = startUrl },
				WidthRequest = 100,
				HeightRequest = 100,
			};
			var startLoaded = WaitForNavigatedAsync(webView, startUrl);
			var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			webView.Navigating += (_, args) =>
			{
				if (args.Url == canceledUrl)
				{
					args.Cancel = true;
					canceled.TrySetResult();
				}
			};

			await AttachAndRun<WebViewHandler>(webView, async _ =>
			{
				await startLoaded;
				webView.Source = new UrlWebViewSource
				{
					Url = canceledUrl,
					Headers = new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue },
				};
				await canceled.Task.WaitAsync(RequestHeadersTimeout);

				var helpLoaded = WaitForNavigatedAsync(webView, helpUrl);
				await webView.EvaluateJavaScriptAsync("document.querySelector('a').click(); 'clicked';");
				await helpLoaded;
				var reloaded = WaitForNavigatedAsync(webView, helpUrl);
				webView.Reload();
				await reloaded;

				Assert.Empty(server.RequestsFor("/canceled"));
				var requests = server.RequestsFor("/help");
				Assert.Equal(2, requests.Count);
				AssertNoneCarryHeader(requests);
			});
		}

		[Fact]
		public async Task CanceledSourceDoesNotAuthorizeSameValueFromAnotherOrigin()
		{
			SetupBuilder();

			using var destination = new LoopbackHttpServer(_ => LoopbackHttpResponse.Html("landing"));
			var landingUrl = $"{destination.Origin}/landing";
			using var origin = new LoopbackHttpServer(request => LoopbackHttpResponse.Redirect(
				request.Path == "/start" ? "/hop" : landingUrl));
			var webView = new WebView { WidthRequest = 100, HeightRequest = 100 };
			var headers = new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue };
			var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			void CancelFirstLanding(object? sender, WebNavigatingEventArgs args)
			{
				if (args.Url != landingUrl)
					return;

				args.Cancel = true;
				webView.Navigating -= CancelFirstLanding;
				cancelled.TrySetResult();
			}

			await AttachAndRun<WebViewHandler>(webView, async _ =>
			{
				webView.Navigating += CancelFirstLanding;
				webView.Source = new UrlWebViewSource { Url = landingUrl, Headers = headers };
				await cancelled.Task.WaitAsync(RequestHeadersTimeout);
				Assert.Empty(destination.RequestsFor("/landing"));

				var loaded = WaitForNavigatedAsync(webView, landingUrl);
				webView.Source = new UrlWebViewSource { Url = $"{origin.Origin}/start", Headers = headers };
				await loaded;

				AssertAllCarryHeader(origin.RequestsFor("/start"), expectedCount: 1);
				AssertAllCarryHeader(origin.RequestsFor("/hop"), expectedCount: 1);
				Assert.Null(Assert.Single(destination.RequestsFor("/landing")).GetHeader(RequestHeaderName));
			});
		}

		[Fact]
		public async Task PendingUrlLoadUsesReplacementCookieContainer()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(_ => LoopbackHttpResponse.Html("ready"));
			var firstUrl = $"{server.Origin}/initial-cookies";
			var url = $"{server.Origin}/replacement-cookies";
			var webView = new WebView { Cookies = new CookieContainer(), WidthRequest = 100, HeightRequest = 100 };
			var previousCookie = $"MauiPrevious{Guid.NewGuid():N}";
			webView.Cookies.Add(new Uri(firstUrl), new Cookie(previousCookie, "old", "/"));
			var replacement = new CookieContainer();
			var cookieName = $"MauiReplacement{Guid.NewGuid():N}";
			replacement.Add(new Uri(url), new Cookie(cookieName, "replacement", "/"));

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				var firstLoaded = WaitForNavigatedAsync(webView, firstUrl);
				webView.Source = new UrlWebViewSource { Url = firstUrl };
				await firstLoaded;
				Assert.Contains($"{previousCookie}=old", Assert.Single(server.RequestsFor("/initial-cookies")).GetHeader("Cookie"), StringComparison.Ordinal);

				var loaded = WaitForNavigatedAsync(webView, url);
				webView.Source = new UrlWebViewSource
				{
					Url = url,
					Headers = new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue },
				};
				Assert.True(Assert.IsType<MauiWKWebView>(handler.PlatformView).HasPendingUrlLoad);
				webView.Cookies = replacement;

				await loaded;
				var request = Assert.Single(server.RequestsFor("/replacement-cookies"));
				Assert.Equal(RequestHeaderValue, request.GetHeader(RequestHeaderName));
				var cookieHeader = request.GetHeader("Cookie");
				Assert.Contains($"{cookieName}=replacement", cookieHeader, StringComparison.Ordinal);
				Assert.DoesNotContain($"{previousCookie}=", cookieHeader, StringComparison.Ordinal);
			});
		}

		[Fact]
		public async Task ReplacedAppleLoadDoesNotSynchronizeAbandonedCookies()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(request => LoopbackHttpResponse.Html(request.Path));
			var abandoned = new Uri($"{server.Origin}/abandoned");
			var replacement = new Uri($"{server.Origin}/replacement");
			var webView = new WebView { Cookies = new CookieContainer(), WidthRequest = 100, HeightRequest = 100 };
			var cookieName = $"MauiAbandoned{Guid.NewGuid():N}";
			webView.Cookies.Add(abandoned, new Cookie(cookieName, "obsolete", abandoned.AbsolutePath));

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				var platform = Assert.IsType<MauiWKWebView>(handler.PlatformView);
				var store = platform.Configuration.WebsiteDataStore.HttpCookieStore;
				var nativeCookieName = $"{cookieName}Native";
				using var nativeCookie = new NSHttpCookie(new Cookie(nativeCookieName, "session", "/", replacement.Host));
				try
				{
					await store.SetCookieAsync(nativeCookie);
					var abandonedLoad = platform.LoadUrlAsync(abandoned.AbsoluteUri,
						new Dictionary<string, string> { [RequestHeaderName] = "obsolete" });
					Assert.True(platform.HasPendingHeaderLoad);

					Assert.Null(webView.Cookies.GetCookies(replacement)[nativeCookieName]);
					var loaded = WaitForNavigatedAsync(webView, replacement.AbsoluteUri);
					webView.Source = new UrlWebViewSource
					{
						Url = replacement.AbsoluteUri,
						Headers = new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue },
					};
					await abandonedLoad;
					await loaded;

					var reloaded = WaitForNavigatedAsync(webView, replacement.AbsoluteUri);
					webView.Reload();
					await reloaded;

					Assert.Empty(server.RequestsFor(abandoned.AbsolutePath));
					var cookies = await store.GetAllCookiesAsync();
					Assert.DoesNotContain(cookies, cookie => cookie.Name == cookieName);
					var requests = server.RequestsFor(replacement.AbsolutePath);
					AssertAllCarryHeader(requests, expectedCount: 2);
					Assert.Equal("session", webView.Cookies.GetCookies(replacement)[nativeCookieName]?.Value);
					Assert.All(requests, request => Assert.Contains($"{nativeCookieName}=session", request.GetHeader("Cookie"), StringComparison.Ordinal));
				}
				finally
				{
					await store.DeleteCookieAsync(nativeCookie);
				}
			});
		}

		[Fact]
		public async Task DisconnectWhileRetrievingAppleCookiesDoesNotAffectReplacementLoad()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(request => LoopbackHttpResponse.Html(request.Path));
			var abandoned = new Uri($"{server.Origin}/abandoned");
			var replacement = new Uri($"{server.Origin}/replacement");
			var cookieName = $"MauiReusePending{Guid.NewGuid():N}";
			var abandonedCookieName = $"{cookieName}Abandoned";
			var webView = new WebView { Cookies = new CookieContainer(), WidthRequest = 100, HeightRequest = 100 };
			webView.Cookies.Add(abandoned, new Cookie(cookieName, "obsolete", "/"));
			webView.Cookies.Add(abandoned, new Cookie(abandonedCookieName, "obsolete", abandoned.AbsolutePath));

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				var oldPlatformView = Assert.IsType<MauiWKWebView>(handler.PlatformView);
				var abandonedLoad = oldPlatformView.LoadUrlAsync(abandoned.AbsoluteUri,
					new Dictionary<string, string> { [RequestHeaderName] = "obsolete" });
				Assert.True(oldPlatformView.HasPendingHeaderLoad);

				IElementHandler elementHandler = handler;
				elementHandler.DisconnectHandler();
				var nextView = new WebView { Cookies = new CookieContainer(), WidthRequest = 100, HeightRequest = 100 };
				nextView.Cookies.Add(replacement, new Cookie(cookieName, "replacement", "/"));
				handler.SetVirtualView(nextView);
				var nativeCookieName = $"{cookieName}Native";
				using var nativeCookie = new NSHttpCookie(new Cookie(nativeCookieName, "session", "/", replacement.Host));
				var store = handler.PlatformView.Configuration.WebsiteDataStore.HttpCookieStore;
				try
				{
					Assert.NotSame(oldPlatformView, handler.PlatformView);
					await store.SetCookieAsync(nativeCookie);
					await handler.PlatformView.AttachAndRun(async () =>
					{
						Assert.Null(nextView.Cookies.GetCookies(replacement)[nativeCookieName]);
						var loaded = WaitForNavigatedAsync(nextView, replacement.AbsoluteUri);
						nextView.Source = new UrlWebViewSource
						{
							Url = replacement.AbsoluteUri,
							Headers = new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue },
						};
						await abandonedLoad;
						await loaded;

						var reloaded = WaitForNavigatedAsync(nextView, replacement.AbsoluteUri);
						nextView.Reload();
						await reloaded;
					});

					Assert.Empty(server.RequestsFor(abandoned.AbsolutePath));
					var requests = server.RequestsFor(replacement.AbsolutePath);
					AssertAllCarryHeader(requests, expectedCount: 2);
					Assert.All(requests, request => Assert.Contains($"{cookieName}=replacement", request.GetHeader("Cookie"), StringComparison.Ordinal));
					Assert.All(requests, request => Assert.Contains($"{nativeCookieName}=session", request.GetHeader("Cookie"), StringComparison.Ordinal));
					Assert.Equal("session", nextView.Cookies.GetCookies(replacement)[nativeCookieName]?.Value);
					Assert.Equal("obsolete", webView.Cookies.GetCookies(abandoned)[cookieName]?.Value);
					var cookies = await store.GetAllCookiesAsync();
					Assert.DoesNotContain(cookies, cookie => cookie.Name == abandonedCookieName);
				}
				finally
				{
					try
					{
						await store.DeleteCookieAsync(nativeCookie);
					}
					finally
					{
						elementHandler.DisconnectHandler();
					}
				}
			});
		}

		[Fact]
		public async Task ReloadUsesReplacementCookieContainer()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(_ => LoopbackHttpResponse.Html("ready"));
			var url = $"{server.Origin}/reload-cookies";
			var cookieJar = new CookieContainer();
			var cookieName = $"MauiReload{Guid.NewGuid():N}";
			var uri = new Uri(url);
			cookieJar.Add(uri, new Cookie(cookieName, "original", "/"));
			var replacement = new CookieContainer();
			replacement.Add(uri, new Cookie(cookieName, "replacement", "/"));
			var webView = CreateWebViewWithHeaders(url);
			webView.Cookies = cookieJar;
			var loaded = WaitForNavigatedAsync(webView, url);

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await loaded;
				var reloaded = WaitForNavigatedAsync(webView, url);
				var reload = WebViewHandler.ReloadAsync(handler, webView);
				Assert.False(reload.IsCompleted, "The reload must still be waiting for native cookie synchronization.");
				webView.Cookies = replacement;

				await reload;
				await reloaded;
				var requests = server.RequestsFor("/reload-cookies");
				AssertAllCarryHeader(requests, expectedCount: 2);
				Assert.Contains($"{cookieName}=original", requests[0].GetHeader("Cookie"), StringComparison.Ordinal);
				Assert.Contains($"{cookieName}=replacement", requests[1].GetHeader("Cookie"), StringComparison.Ordinal);
			});
		}

		[Fact]
		public async Task EmptyCookieContainerClearsVisitedHostOnHandlerReuse()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(_ => LoopbackHttpResponse.Html("ready"));
			var url = $"{server.Origin}/handler-reuse";
			var cookieName = $"MauiReuse{Guid.NewGuid():N}";
			var cookieJar = new CookieContainer();
			cookieJar.Add(new Uri(url), new Cookie(cookieName, "original", "/")
			{
				Expires = DateTime.UtcNow.AddMinutes(5),
			});
			var webView = new WebView { Cookies = cookieJar, WidthRequest = 100, HeightRequest = 100 };

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				var loaded = WaitForNavigatedAsync(webView, url);
				webView.Source = new UrlWebViewSource { Url = url };
				await loaded;
				Assert.Contains($"{cookieName}=original", Assert.Single(server.RequestsFor("/handler-reuse")).GetHeader("Cookie"), StringComparison.Ordinal);

				IElementHandler elementHandler = handler;
				elementHandler.DisconnectHandler();
				var replacement = new WebView { Cookies = new CookieContainer(), WidthRequest = 100, HeightRequest = 100 };
				handler.SetVirtualView(replacement);
				try
				{
					await handler.PlatformView.AttachAndRun(async () =>
					{
						var replacementLoaded = WaitForNavigatedAsync(replacement, url);
						replacement.Source = new UrlWebViewSource { Url = url };
						await replacementLoaded;
					});

					var requests = server.RequestsFor("/handler-reuse");
					Assert.Equal(2, requests.Count);
					Assert.DoesNotContain($"{cookieName}=", requests[1].GetHeader("Cookie") ?? string.Empty, StringComparison.Ordinal);
				}
				finally
				{
					elementHandler.DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task PlainUrlCanBeLoadedFromCreatePlatformView()
		{
			using var server = new LoopbackHttpServer(_ => LoopbackHttpResponse.Html("constructor load"));
			var url = $"{server.Origin}/construction";
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<WebView>(_ => new ConstructionLoadWebViewHandler(url))));

			var webView = new WebView { WidthRequest = 100, HeightRequest = 100 };
			var loaded = WaitForNavigatedAsync(webView, url);

			await AttachAndRun(webView, async handler =>
			{
				var webViewHandler = Assert.IsType<ConstructionLoadWebViewHandler>(handler);
				Assert.Null(webView.Source);
				Assert.Null(webViewHandler.RequestHeaders);
				await loaded;
				await AssertPageTextAsync(webView, "constructor load");
				Assert.Null(webViewHandler.RequestHeaders);

				var reloaded = WaitForNavigatedAsync(webView, url);
				webView.Reload();
				await reloaded;
				Assert.Null(webViewHandler.RequestHeaders);
			});
		}

		sealed class ConstructionLoadWebViewHandler(string url) : WebViewHandler
		{
			protected override WKWebView CreatePlatformView()
			{
				var view = new MauiWKWebView(this);
				view.LoadUrl(url);
				return view;
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task BundledFileCanBeLoadedFromCreatePlatformViewWithCookies(bool useAbsoluteUrl)
		{
			var url = NSBundle.MainBundle.GetUrlForResource("index", "html", "HybridTestRoot").AbsoluteString;
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<WebView>(_ => new ConstructionLoadWebViewHandler(
					useAbsoluteUrl ? url : "HybridTestRoot/index.html"))));

			var webView = new WebView { Cookies = new CookieContainer(), WidthRequest = 100, HeightRequest = 100 };
			var loaded = WaitForNavigatedAsync(webView, url);

			await AttachAndRun(webView, async handler =>
			{
				Assert.IsType<ConstructionLoadWebViewHandler>(handler);
				Assert.Null(webView.Source);
				await loaded;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task StandaloneWebViewLoadsBundleFile(bool useAbsoluteUrl)
		{
			await InvokeOnMainThreadAsync(() => AssertNativeManagedBundleLoad(new WebViewHandler(), useAbsoluteUrl));
		}

		[Fact]
		public async Task SecondNativeManagedWebViewLoadsRelativeBundleFile()
		{
			SetupBuilder();

			var webView = new WebView { WidthRequest = 100, HeightRequest = 100 };
			await AttachAndRun<WebViewHandler>(webView, handler => AssertNativeManagedBundleLoad(handler, useAbsoluteUrl: false));
		}

		[Fact]
		public async Task SecondNativeManagedWebViewLoadsRegisteredSchemeWithCookies()
		{
			SetupBuilder();

			const string scheme = "maui-test";
			const string url = scheme + "://bundle/page";
			var webView = new WebView { Cookies = new CookieContainer(), WidthRequest = 100, HeightRequest = 100 };
			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				using var schemeHandler = new BundleSchemeHandler();
				using var configuration = new WKWebViewConfiguration();
				configuration.SetUrlSchemeHandler(schemeHandler, scheme);
				using var view = new MauiWKWebView(CoreGraphics.CGRect.Empty, handler, configuration);
				using var nativeDelegate = new StandaloneNavigationDelegate();
				view.NavigationDelegate = nativeDelegate;

				await view.AttachAndRun(async () =>
				{
					view.LoadUrl(url);
					Assert.Equal(url, await nativeDelegate.Finished.Task.WaitAsync(RequestHeadersTimeout));
					Assert.Equal("custom scheme", (await view.EvaluateJavaScriptAsync("document.body.innerText")).ToString());
				});
			});
		}

		sealed class BundleSchemeHandler : NSObject, IWKUrlSchemeHandler
		{
			[Export("webView:startURLSchemeTask:")]
			public void StartUrlSchemeTask(WKWebView webView, IWKUrlSchemeTask task)
			{
				using var data = NSData.FromString("<html><body>custom scheme</body></html>");
				using var response = new NSUrlResponse(task.Request.Url!, "text/html", (nint)data.Length, "utf-8");
				task.DidReceiveResponse(response);
				task.DidReceiveData(data);
				task.DidFinish();
			}

			[Export("webView:stopURLSchemeTask:")]
			public void StopUrlSchemeTask(WKWebView webView, IWKUrlSchemeTask task)
			{
			}
		}

		[Theory]
		[InlineData(false, false, false, false)]
		[InlineData(true, false, false, false)]
		[InlineData(true, true, false, false)]
		[InlineData(true, false, true, false)]
		[InlineData(true, false, true, true)]
		public async Task SecondNativeManagedWebViewLoadsHttpUrl(bool withCookieContainer, bool withUnrelatedCookie, bool withDestinationCookie, bool replaceContainer)
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(_ => LoopbackHttpResponse.Html("ready"));
			var url = $"{server.Origin}/plain";
			var webView = new WebView
			{
				WidthRequest = 100,
				HeightRequest = 100,
				Cookies = withCookieContainer ? new CookieContainer() : null,
			};
			if (withUnrelatedCookie)
				webView.Cookies!.Add(new Uri("https://unrelated.example.test"), new Cookie("MauiOther", "present", "/"));
			var cookieName = $"MauiSecondary{Guid.NewGuid():N}";
			if (withDestinationCookie)
				webView.Cookies!.Add(new Uri(url), new Cookie(cookieName, "ready", "/"));

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				using var view = new MauiWKWebView(handler);
				using var nativeDelegate = new StandaloneNavigationDelegate();
				view.NavigationDelegate = nativeDelegate;

				await view.AttachAndRun(async () =>
				{
					var load = view.LoadUrlAsync(url, null);
					if (replaceContainer)
					{
						Assert.False(load.IsCompleted);
						var replacement = new CookieContainer();
						replacement.Add(new Uri(url), new Cookie(cookieName, "replacement", "/"));
						webView.Cookies = replacement;
					}
					await load;
					Assert.Equal(url, await nativeDelegate.Finished.Task.WaitAsync(RequestHeadersTimeout));
					if (withDestinationCookie)
					{
						var cookie = Assert.Single(server.RequestsFor("/plain")).GetHeader("Cookie");
						Assert.Contains($"{cookieName}={(replaceContainer ? "replacement" : "ready")}", cookie, StringComparison.Ordinal);
						if (replaceContainer)
							Assert.DoesNotContain($"{cookieName}=ready", cookie, StringComparison.Ordinal);
					}
				});
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SecondWebViewWithMauiDelegateAllowsNativeNavigation(bool usePlainWebView)
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(_ => LoopbackHttpResponse.Html("ready"));
			var url = $"{server.Origin}/plain";
			var webView = new WebView { WidthRequest = 100, HeightRequest = 100 };
			bool navigating = false;
			webView.Navigating += (_, args) => navigating |= args.Url == url;
			var navigated = WaitForNavigatedAsync(webView, url);

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				using WKWebView view = usePlainWebView
					? new WKWebView(CoreGraphics.CGRect.Empty, new WKWebViewConfiguration())
					: new MauiWKWebView(handler);
				using var navigationDelegate = new MauiWebViewNavigationDelegate(handler);
				view.NavigationDelegate = navigationDelegate;
				using var request = new NSUrlRequest(new NSUrl(url));
				await view.AttachAndRun(async () =>
				{
					view.LoadRequest(request);
					await navigated;
					Assert.True(navigating);
				});
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task SecondWebViewSynchronizesCookiesForVisitedHost(bool clearCookies, bool usePlainWebView)
		{
			SetupBuilder();

			var cookieName = $"MauiSecondary{Guid.NewGuid():N}";
			using var server = new LoopbackHttpServer(request => LoopbackHttpResponse.Html(request.Path) with
			{
				SetCookie = request.Path == "/second" && !clearCookies ? $"{cookieName}=refreshed; Path=/" : null,
			});
			var initial = new Uri($"{server.Origin}/initial");
			var second = $"{server.Origin}/second";
			var webView = new WebView { Cookies = new CookieContainer(), WidthRequest = 100, HeightRequest = 100 };
			webView.Cookies.Add(initial, new Cookie(cookieName, "old", "/"));

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				var initialLoaded = WaitForNavigatedAsync(webView, initial.AbsoluteUri);
				webView.Source = new UrlWebViewSource { Url = initial.AbsoluteUri };
				await initialLoaded;
				Assert.Contains($"{cookieName}=old", Assert.Single(server.RequestsFor("/initial")).GetHeader("Cookie"), StringComparison.Ordinal);
				if (clearCookies)
					webView.Cookies = new CookieContainer();

				using WKWebView view = usePlainWebView
					? new WKWebView(CoreGraphics.CGRect.Empty, handler.PlatformView.Configuration)
					: new MauiWKWebView(handler);
				using var navigationDelegate = new MauiWebViewNavigationDelegate(handler);
				view.NavigationDelegate = navigationDelegate;
				var loaded = WaitForNavigatedAsync(webView, second);

				await view.AttachAndRun(async () =>
				{
					if (view is MauiWKWebView mauiWebView)
						mauiWebView.LoadUrl(second);
					else
						view.LoadRequest(new NSUrlRequest(new NSUrl(second)));
					await loaded;
					var request = Assert.Single(server.RequestsFor("/second"));
					if (clearCookies)
						Assert.DoesNotContain($"{cookieName}=", request.GetHeader("Cookie") ?? "", StringComparison.Ordinal);
					else
						await AssertHelpers.AssertEventually(() => webView.Cookies.GetCookies(initial)[cookieName]?.Value == "refreshed");
				});
			});
		}

		[Fact]
		public async Task IsolatedSecondWebViewLoadsPlainUrlWithoutPrimaryCookies()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(_ => LoopbackHttpResponse.Html("ready"));
			var url = $"{server.Origin}/isolated";
			var cookieName = $"MauiIsolated{Guid.NewGuid():N}";
			var isolatedCookieName = $"{cookieName}Native";
			var webView = new WebView { Cookies = new CookieContainer(), WidthRequest = 100, HeightRequest = 100 };
			webView.Cookies.Add(new Uri(url), new Cookie(cookieName, "primary", "/"));

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				using var dataStore = WKWebsiteDataStore.NonPersistentDataStore;
				using var configuration = new WKWebViewConfiguration { WebsiteDataStore = dataStore };
				using var view = new MauiWKWebView(CoreGraphics.CGRect.Empty, handler, configuration);
				using var nativeDelegate = new StandaloneNavigationDelegate();
				view.NavigationDelegate = nativeDelegate;

				await view.AttachAndRun(async () =>
				{
					using var nativeCookie = new NSHttpCookie(new Cookie(isolatedCookieName, "isolated", "/", new Uri(url).Host));
					await dataStore.HttpCookieStore.SetCookieAsync(nativeCookie);
					view.LoadUrl(url);
					Assert.Equal(url, await nativeDelegate.Finished.Task.WaitAsync(RequestHeadersTimeout));
					var cookies = Assert.Single(server.RequestsFor("/isolated")).GetHeader("Cookie");
					Assert.Contains($"{isolatedCookieName}=isolated", cookies, StringComparison.Ordinal);
					Assert.DoesNotContain($"{cookieName}=", cookies, StringComparison.Ordinal);
				});
			});
		}

		[Fact]
		public async Task NativeManagedWebViewLoadsPlainUrlAfterHandlerCollection()
		{
			using var server = new LoopbackHttpServer(_ => LoopbackHttpResponse.Html("ready"));
			var url = $"{server.Origin}/native";

			await InvokeOnMainThreadAsync(async () =>
			{
				var (platformView, handler) = CreateNativeViewWithWeakHandler();
				using var view = platformView;
				using var nativeDelegate = new StandaloneNavigationDelegate();
				view.NavigationDelegate = nativeDelegate;
				await AssertionExtensions.WaitForGC(handler);

				await view.AttachAndRun(async () =>
				{
					view.LoadUrl(url);
					Assert.Equal(url, await nativeDelegate.Finished.Task.WaitAsync(RequestHeadersTimeout));
					Assert.Single(server.RequestsFor("/native"));
				});
			});
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static (MauiWKWebView View, WeakReference Handler) CreateNativeViewWithWeakHandler(WKWebViewConfiguration? configuration = null)
		{
			var handler = new WebViewHandler();
			var view = configuration is null ? new MauiWKWebView(handler) :
				new MauiWKWebView(CoreGraphics.CGRect.Empty, handler, configuration);
			return (view, new WeakReference(handler));
		}

		[Fact]
		public async Task NativeManagedWebViewLoadsRegisteredSchemeAfterHandlerCollection()
		{
			const string scheme = "maui-test";
			const string url = scheme + "://bundle/page";
			await InvokeOnMainThreadAsync(async () =>
			{
				using var schemeHandler = new BundleSchemeHandler();
				using var configuration = new WKWebViewConfiguration();
				configuration.SetUrlSchemeHandler(schemeHandler, scheme);
				var (platformView, handler) = CreateNativeViewWithWeakHandler(configuration);
				using var view = platformView;
				using var nativeDelegate = new StandaloneNavigationDelegate();
				view.NavigationDelegate = nativeDelegate;
				await AssertionExtensions.WaitForGC(handler);

				await view.AttachAndRun(async () =>
				{
					view.LoadUrl(url);
					Assert.Equal(url, await nativeDelegate.Finished.Task.WaitAsync(RequestHeadersTimeout));
					Assert.Equal("custom scheme", (await view.EvaluateJavaScriptAsync("document.body.innerText")).ToString());
				});
			});
		}

		static async Task AssertNativeManagedBundleLoad(WebViewHandler handler, bool useAbsoluteUrl)
		{
			using var view = new MauiWKWebView(handler);
			using var nativeDelegate = new StandaloneNavigationDelegate();
			view.NavigationDelegate = nativeDelegate;
			var expected = NSBundle.MainBundle.GetUrlForResource("index", "html", "HybridTestRoot").AbsoluteString;

			await view.AttachAndRun(async () =>
			{
				view.LoadUrl(useAbsoluteUrl ? expected : "HybridTestRoot/index.html");
				Assert.Equal(expected, await nativeDelegate.Finished.Task.WaitAsync(RequestHeadersTimeout));
			});
			GC.KeepAlive(handler);
		}

		sealed class StandaloneNavigationDelegate : WKNavigationDelegate
		{
			public TaskCompletionSource<string?> Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

			public override void DidFinishNavigation(WKWebView webView, WKNavigation? navigation) =>
				Finished.TrySetResult(webView.Url?.AbsoluteString);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ProvisionalHeaderLoadStopsOnlyWhenReplacementIsAccepted(bool cancel)
		{
			SetupBuilder();
			var firstRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var finishFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			using var server = new LoopbackHttpServer(async (request, token) =>
			{
				if (request.Path == "/first")
				{
					firstRequested.TrySetResult();
					await finishFirst.Task.WaitAsync(token);
				}
				return LoopbackHttpResponse.Html(request.Path);
			});
			var firstUrl = $"{server.Origin}/first";
			var replacementUrl = $"{server.Origin}/replacement";
			var webView = CreateWebViewWithHeaders(firstUrl);
			var firstLoaded = cancel ? WaitForNavigatedAsync(webView, firstUrl) : null;

			await AttachAndRun<WebViewHandler>(webView, async _ =>
			{
				await firstRequested.Task.WaitAsync(RequestHeadersTimeout);
				var replacementPolicy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var replacementNavigatingCount = 0;
				var destination = firstLoaded ?? WaitForNavigatedAsync(webView, replacementUrl);
				webView.Navigating += (_, args) =>
				{
					if (args.Url != replacementUrl)
						return;

					replacementNavigatingCount++;
					args.Cancel = cancel;
					replacementPolicy.TrySetResult();
				};
				webView.Source = new UrlWebViewSource
				{
					Url = replacementUrl,
					Headers = new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue },
				};

				await replacementPolicy.Task.WaitAsync(RequestHeadersTimeout);
				if (cancel)
					finishFirst.SetResult();
				await destination;
				await AssertPageTextAsync(webView, cancel ? "/first" : "/replacement");
				Assert.Equal(1, replacementNavigatingCount);
				AssertAllCarryHeader(server.RequestsFor("/first"), expectedCount: 1);
				if (cancel)
					Assert.Empty(server.RequestsFor("/replacement"));
				else
					AssertAllCarryHeader(server.RequestsFor("/replacement"), expectedCount: 1);
			});
		}

		[Fact]
		public async Task VetoedHeaderRefreshDoesNotStopProvisionalHeaderLoad()
		{
			SetupBuilder();
			var nextRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var finishNext = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			using var server = new LoopbackHttpServer(async (request, token) =>
			{
				if (request.Path == "/next")
				{
					nextRequested.TrySetResult();
					await finishNext.Task.WaitAsync(token);
				}
				return LoopbackHttpResponse.Html(request.Path);
			});
			var firstUrl = $"{server.Origin}/first";
			var nextUrl = $"{server.Origin}/next";
			var webView = CreateWebViewWithHeaders(firstUrl);
			var first = WaitForNavigatedAsync(webView, firstUrl);
			await AttachAndRun<WebViewHandler>(webView, async _ =>
			{
				await first;
				var next = WaitForNavigatedAsync(webView, nextUrl);
				webView.Source = new UrlWebViewSource
				{
					Url = nextUrl,
					Headers = new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue },
				};
				await nextRequested.Task.WaitAsync(RequestHeadersTimeout);

				var refresh = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				webView.Navigating += (_, args) =>
				{
					if (args.NavigationEvent == WebNavigationEvent.Refresh)
					{
						args.Cancel = true;
						refresh.TrySetResult();
					}
				};
				webView.Reload();
				await refresh.Task.WaitAsync(RequestHeadersTimeout);
				finishNext.SetResult();

				await next;
				await AssertPageTextAsync(webView, "/next");
				AssertAllCarryHeader(server.RequestsFor("/first"), expectedCount: 1);
				AssertAllCarryHeader(server.RequestsFor("/next"), expectedCount: 1);
			});
		}

		[Fact]
		public async Task BackFromRefreshNavigatingSupersedesLegacyHeaderRefresh()
		{
			if (OperatingSystem.IsIOSVersionAtLeast(27) || OperatingSystem.IsMacCatalystVersionAtLeast(27))
				return;

			SetupBuilder();
			var pendingRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var finishPending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			using var server = new LoopbackHttpServer(async (request, token) =>
			{
				if (request.Path == "/pending")
				{
					pendingRequested.TrySetResult();
					await finishPending.Task.WaitAsync(token);
				}
				return LoopbackHttpResponse.Html(request.Path);
			});
			var backUrl = $"{server.Origin}/back";
			var currentUrl = $"{server.Origin}/current";
			var webView = CreateWebViewWithHeaders(backUrl);
			var source = (UrlWebViewSource)webView.Source;
			var first = WaitForNavigatedAsync(webView, backUrl);

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await first;
				var current = WaitForNavigatedAsync(webView, currentUrl);
				source.Url = currentUrl;
				await current;
				Assert.True(handler.PlatformView.CanGoBack);

				source.Url = $"{server.Origin}/pending";
				await pendingRequested.Task.WaitAsync(RequestHeadersTimeout);

				var back = WaitForNavigatedAsync(webView, backUrl);
				var refreshCount = 0;
				webView.Navigating += (_, args) =>
				{
					if (args.NavigationEvent == WebNavigationEvent.Refresh)
					{
						refreshCount++;
						webView.GoBack();
					}
				};

				webView.Reload();
				await back;
				Assert.Equal(1, refreshCount);
				await AssertPageTextAsync(webView, "/back");
				Assert.Single(server.RequestsFor("/current"));
			});
		}

		[Fact]
		public async Task ReplacementSourceKeepsHeadersBeforeFirstPolicy()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(HeaderGatedRoutes);
			var url = $"{server.Origin}/protected";
			var webView = new WebView { WidthRequest = 100, HeightRequest = 100 };

			await AttachAndRun<WebViewHandler>(webView, async _ =>
			{
				var loaded = WaitForNavigatedAsync(webView, url);
				webView.Source = new UrlWebViewSource
				{
					Url = $"{server.Origin}/obsolete",
					Headers = new Dictionary<string, string> { [RequestHeaderName] = "obsolete" },
				};
				webView.Source = new UrlWebViewSource
				{
					Url = url,
					Headers = new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue },
				};

				await loaded;
				await AssertPageTextAsync(webView, "authorized");
				AssertAllCarryHeader(server.RequestsFor("/protected"), expectedCount: 1);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task IndependentNativeRequestKeepsHeadersUsedByPreviousSource(bool sameOrigin, bool provisional)
		{
			SetupBuilder();

			var sourceRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			using var source = new LoopbackHttpServer(async (request, token) =>
			{
				if (provisional && request.Path == "/protected")
				{
					sourceRequested.TrySetResult();
					await Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, token);
				}
				return HeaderGatedRoutes(request);
			});
			using var second = new LoopbackHttpServer(HeaderGatedRoutes);
			var destination = sameOrigin ? source : second;
			var webView = CreateWebViewWithHeaders($"{source.Origin}/protected");
			var sourceReady = provisional ? sourceRequested.Task : WaitForNavigatedAsync(webView, $"{source.Origin}/protected");

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await sourceReady.WaitAsync(RequestHeadersTimeout);
				var uri = $"{destination.Origin}/protected?native=1";
				var loaded = WaitForNavigatedAsync(webView, uri);
				using var nativeUrl = new NSUrl(uri);
				using var request = MauiWKWebView.CreateRequest(nativeUrl,
					new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue });
				handler.PlatformView.LoadRequest(request);

				await loaded;
				await AssertPageTextAsync(webView, "authorized");
				AssertAllCarryHeader(destination.RequestsFor("/protected"), expectedCount: sameOrigin ? 2 : 1);
				if (provisional)
					AssertAllCarryHeader(source.RequestsFor("/protected"), expectedCount: 1);
			});
		}

		[Fact]
		public async Task DirectRequestDelegateKeepsOriginalHeadersForReload()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(HeaderGatedRoutes);
			var url = $"{server.Origin}/protected";
			var webView = new WebView { WidthRequest = 100, HeightRequest = 100 };
			var headers = new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue };

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				var loaded = WaitForNavigatedAsync(webView, url);
				Assert.Null(handler.RequestHeaders);
				((IWebViewRequestDelegate)handler.PlatformView).LoadUrl(url, headers);
				headers.Clear();
				await loaded;
				Assert.NotNull(handler.RequestHeaders);

				var reloaded = WaitForNavigatedAsync(webView, url);
				webView.Reload();
				await reloaded;
				AssertAllCarryHeader(server.RequestsFor("/protected"), expectedCount: 2);
			});
		}

		[Fact(DisplayName = "HTML content is restored after the web content process terminates")]
		public async Task HtmlContentIsRestoredAfterWebContentProcessTerminates()
		{
			SetupBuilder();

			var webView = new WebView
			{
				WidthRequest = 100,
				HeightRequest = 100,
				Source = new HtmlWebViewSource { Html = "<html><body><p id='content'>Issue39973</p></body></html>" }
			};

			var navigated = new TaskCompletionSource<WebNavigationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
			var terminated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			webView.Navigated += (_, e) => navigated.TrySetResult(e.Result);
			webView.ProcessTerminated += (_, _) => terminated.TrySetResult();

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				Assert.Equal(WebNavigationResult.Success, await navigated.Task.WaitAsync(TimeSpan.FromSeconds(5)));

				async Task KillAndAssertRestored()
				{
					terminated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					navigated = new TaskCompletionSource<WebNavigationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
					KillWebContentProcess(handler.PlatformView);

					await terminated.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(WebNavigationResult.Success, await navigated.Task.WaitAsync(TimeSpan.FromSeconds(5)));
					Assert.Equal("Issue39973", await webView.EvaluateJavaScriptAsync("document.getElementById('content').textContent"));
				}

				await KillAndAssertRestored();

				// Once the 30 second cooldown has passed, the next termination is recovered again
				var navigationDelegate = (MauiWebViewNavigationDelegate)handler.PlatformView.NavigationDelegate;
				navigationDelegate.LastProcessTerminationReload -= 30_000;
				await KillAndAssertRestored();

				// A second termination right after the reload must not reload again, so a page that keeps crashing can't loop
				terminated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				navigated = new TaskCompletionSource<WebNavigationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
				KillWebContentProcess(handler.PlatformView);

				await terminated.Task.WaitAsync(TimeSpan.FromSeconds(5));
				await Task.Delay(1000);
				Assert.False(navigated.Task.IsCompleted);
			});
		}

		[Fact(DisplayName = "HTML source keeps a page it navigated to after the web content process terminates")]
		public async Task HtmlSourceKeepsNavigatedPageAfterWebContentProcessTerminates()
		{
			SetupBuilder();

			var webView = new WebView
			{
				WidthRequest = 100,
				HeightRequest = 100,
				Source = new HtmlWebViewSource { Html = "<html><body><p id='content'>Issue39973</p></body></html>" }
			};

			var navigated = new TaskCompletionSource<WebNavigationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
			webView.Navigated += (_, e) => navigated.TrySetResult(e.Result);

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				Assert.Equal(WebNavigationResult.Success, await navigated.Task.WaitAsync(TimeSpan.FromSeconds(5)));

				// Leave the HTML document, as following a link does, while Source stays the HTML
				var page = NSBundle.MainBundle.GetUrlForResource("index", "html", "HybridTestRoot");
				navigated = new TaskCompletionSource<WebNavigationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
				handler.PlatformView.LoadFileUrl(page, page);
				Assert.Equal(WebNavigationResult.Success, await navigated.Task.WaitAsync(TimeSpan.FromSeconds(5)));

				navigated = new TaskCompletionSource<WebNavigationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
				KillWebContentProcess(handler.PlatformView);

				Assert.Equal(WebNavigationResult.Success, await navigated.Task.WaitAsync(TimeSpan.FromSeconds(5)));
				Assert.Equal(page.AbsoluteString, handler.PlatformView.Url?.AbsoluteString);
			});
		}

		[Fact(DisplayName = "URL source keeps its current page after the web content process terminates")]
		public async Task UrlSourceKeepsCurrentPageAfterWebContentProcessTerminates()
		{
			SetupBuilder();

			var webView = new WebView
			{
				WidthRequest = 100,
				HeightRequest = 100,
				Source = new UrlWebViewSource { Url = "HybridTestRoot/index.html" }
			};

			var navigated = new TaskCompletionSource<WebNavigationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
			webView.Navigated += (_, e) => navigated.TrySetResult(e.Result);

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				Assert.Equal(WebNavigationResult.Success, await navigated.Task.WaitAsync(TimeSpan.FromSeconds(5)));

				// Move to a new history entry, so reloading the source would lose it but reloading the current page keeps it
				await webView.EvaluateJavaScriptAsync("location.hash = 'second'");
				await AssertHelpers.AssertEventually(() => handler.PlatformView.Url?.Fragment == "second");

				navigated = new TaskCompletionSource<WebNavigationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
				KillWebContentProcess(handler.PlatformView);

				Assert.Equal(WebNavigationResult.Success, await navigated.Task.WaitAsync(TimeSpan.FromSeconds(5)));
				Assert.Equal("second", handler.PlatformView.Url?.Fragment);
			});
		}

		[Fact(DisplayName = "Evaluating JavaScript returns null when navigating to another site destroys the page running it")]
		public async Task EvaluateJavaScriptReturnsNullWhenNavigationDestroysPage()
		{
			SetupBuilder();

			var webView = new WebView
			{
				WidthRequest = 100,
				HeightRequest = 100,
				Source = new HtmlWebViewSource { Html = "<html><body>First</body></html>", BaseUrl = "https://first.example/" }
			};

			var navigated = new TaskCompletionSource<WebNavigationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
			webView.Navigated += (_, e) => navigated.TrySetResult(e.Result);

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				Assert.Equal(WebNavigationResult.Success, await navigated.Task.WaitAsync(TimeSpan.FromSeconds(5)));

				// The other site loads in a new web content process. The first page is still busy running the
				// script, so it cannot suspend, and WebKit destroys it after about 10 seconds, before the script
				// can return its result.
				webView.Source = new HtmlWebViewSource { Html = "<html><body>Second</body></html>", BaseUrl = "https://second.example/" };
				var result = await webView.EvaluateJavaScriptAsync("(function(){var start=Date.now();while(Date.now()-start<30000){}return 1;})()")
					.WaitAsync(TimeSpan.FromSeconds(60));

				Assert.Null(result);
			});
		}

		[Theory(DisplayName = "Evaluating JavaScript returns null only for a lost WebKit result")]
		[InlineData("WKErrorDomain", 5, true)]
		[InlineData("WKErrorDomain", 4, false)]
		[InlineData("WKErrorDomain", 1, false)]
		[InlineData("NSCocoaErrorDomain", 5, false)]
		public async Task EvaluateJavaScriptReturnsNullOnlyForLostResult(string domain, int code, bool resultLost)
		{
			using var error = new NSError(new NSString(domain), code);

			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<WebView>(_ => new FailingEvaluationWebViewHandler(error));
				});
			});

			var webView = new WebView
			{
				WidthRequest = 100,
				HeightRequest = 100,
			};

			await AttachAndRun(webView, async handler =>
			{
				Assert.IsType<FailingEvaluationWebViewHandler>(handler);

				var evaluation = webView.EvaluateJavaScriptAsync("1+1").WaitAsync(TimeSpan.FromSeconds(5));

				if (resultLost)
				{
					Assert.Null(await evaluation);
				}
				else
				{
					var exception = await Assert.ThrowsAsync<NSErrorException>(() => evaluation);
					Assert.Equal(domain, exception.Error.Domain);
					Assert.Equal((nint)code, exception.Error.Code);
				}
			});
		}

		sealed class FailingEvaluationWebViewHandler : WebViewHandler
		{
			readonly NSError _error;

			public FailingEvaluationWebViewHandler(NSError error)
			{
				_error = error;
			}

			protected override WebKit.WKWebView CreatePlatformView() => new FailingEvaluationWKWebView(this, _error);
		}

		sealed class FailingEvaluationWKWebView : MauiWKWebView
		{
			readonly NSError _error;

			public FailingEvaluationWKWebView(WebViewHandler handler, NSError error) : base(handler)
			{
				_error = error;
			}

			public override void EvaluateJavaScript(NSString javascript, WebKit.WKJavascriptEvaluationResult completionHandler)
			{
				completionHandler?.Invoke(null, _error);
			}
		}

		// WebKit SPI that ends the web content process, as iOS does when it reclaims memory from an idle app.
		// The shorter _killWebContentProcess does nothing on macOS 26, so Mac Catalyst needs this variant.
		static void KillWebContentProcess(WebKit.WKWebView webView)
		{
			var kill = new Selector("_killWebContentProcessAndResetState");
			Assert.True(webView.RespondsToSelector(kill));
			webView.PerformSelector(kill, null, 0);
		}
	}
}
