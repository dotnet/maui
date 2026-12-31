#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
#if WINDOWS || ANDROID
using Microsoft.Maui.Hosting;
#endif
#if ANDROID
using Microsoft.Maui.Platform;
#endif
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	// Regression coverage for https://github.com/dotnet/maui/issues/7920: UrlWebViewSource.Headers go through the
	// Source, the handler and the native web view to a real server. Two loopback servers on different ports are two
	// origins, and each records the requests it received, so the tests see the headers the native engine actually
	// sent, after its own redirect and reload handling.
	public partial class WebViewTests
	{
		// Not Authorization: WebKit already removes Authorization on a cross-origin redirect, any other header it keeps.
		const string RequestHeaderName = "X-Maui-Test-Token";
		const string RequestHeaderValue = "issue-7920";

		static readonly TimeSpan RequestHeadersTimeout = TimeSpan.FromSeconds(20);

#if WINDOWS
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NativeManagedWebViewLoadsPlainUrlAfterHandlerCollection(bool useAppDirectory)
		{
			SetupBuilder();
			using var server = new LoopbackHttpServer(_ => LoopbackHttpResponse.Html("ready"));
			var url = useAppDirectory ? "HybridTestRoot/index.html" : $"{server.Origin}/native";
			var expected = useAppDirectory ? $"https://appdir/{url}" : url;

			await InvokeOnMainThreadAsync(async () =>
			{
				var (view, handler) = CreateNativeViewWithWeakHandler();
				try
				{
					await AssertionExtensions.WaitForGC(handler);
					await view.AttachAndRun(async () =>
					{
						var previousSource = view.Source;
						await view.LoadUrlAsync(url, new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue });
						Assert.Equal(previousSource, view.Source);

						var navigated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
						view.NavigationCompleted += (_, args) => navigated.TrySetResult(args.IsSuccess);
						view.LoadUrl(url);
						Assert.True(await navigated.Task.WaitAsync(RequestHeadersTimeout));
						Assert.Equal(new Uri(expected), view.Source);
					}, MauiContext);
				}
				finally
				{
					view.Close();
				}
			});
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static (Platform.MauiWebView View, WeakReference Handler) CreateNativeViewWithWeakHandler()
		{
			var handler = new WebViewHandler();
			return (new Platform.MauiWebView(handler), new WeakReference(handler));
		}

		[Fact]
		public async Task NativeManagedWebViewHandsOffHostedCustomSchemeAfterHandlerCollection()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var (view, handler) = CreateNativeViewWithWeakHandler();
				try
				{
					await AssertionExtensions.WaitForGC(handler);
					var uri = new Uri("maui-test://bundle/index.html");
					await view.LoadUrlAsync(uri.AbsoluteUri, null);
					Assert.Equal(uri, view.Source);
				}
				finally
				{
					view.Close();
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
				Assert.IsType<ConstructionLoadWebViewHandler>(handler);
				Assert.Null(webView.Source);
				await loaded;
				await AssertPageTextAsync(webView, "constructor load");
			});
		}

		[Fact]
		public async Task HostlessFileSourceIsSetDuringCreatePlatformViewWithCookies()
		{
			var url = new Uri(System.IO.Path.Combine(AppContext.BaseDirectory, "HybridTestRoot", "index.html"));
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<WebView>(_ => new ConstructionLoadWebViewHandler(url.AbsoluteUri))));

			var webView = new WebView { Cookies = new CookieContainer(), WidthRequest = 100, HeightRequest = 100 };
			await AttachAndRun(webView, handler =>
			{
				Assert.Null(webView.Source);
				Assert.Equal(url, Assert.IsType<ConstructionLoadWebViewHandler>(handler).SourceDuringCreation);
				return Task.CompletedTask;
			});
		}

		sealed class ConstructionLoadWebViewHandler(string url) : WebViewHandler
		{
			public Uri? SourceDuringCreation { get; private set; }

			protected override Microsoft.UI.Xaml.Controls.WebView2 CreatePlatformView()
			{
				var view = new Platform.MauiWebView(this);
				view.LoadUrl(url);
				SourceDuringCreation = view.Source;
				return view;
			}
		}

		[Fact]
		public async Task DirectRequestDelegateSnapshotsHeadersBeforeInitialization()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(HeaderGatedRoutes);
			var url = $"{server.Origin}/protected";
			var webView = new WebView { WidthRequest = 100, HeightRequest = 100 };
			var headers = new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue };

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				Assert.Null(handler.PlatformView.CoreWebView2);
				var loaded = WaitForNavigatedAsync(webView, url);
				((IWebViewRequestDelegate)handler.PlatformView).LoadUrl(url, headers);
				headers.Clear();
				await loaded;

				var reloaded = WaitForNavigatedAsync(webView, url);
				webView.Reload();
				await reloaded;
				var requests = server.RequestsFor("/protected");
				AssertAllCarryHeader(requests, expectedCount: 2);
				Assert.All(requests, request => Assert.Null(request.GetHeader(Platform.MauiWebView.NavigationRequestMarkerHeader)));
			});
		}

		[Fact]
		public async Task FirstHeaderBearingRequestAlsoSendsCookies()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(request =>
				request.GetHeader(RequestHeaderName) == RequestHeaderValue &&
				request.GetHeader("Cookie")?.Contains("MauiSession=ready", StringComparison.Ordinal) == true
					? LoopbackHttpResponse.Html("authorized")
					: LoopbackHttpResponse.Unauthorized());

			var pageUrl = $"{server.Origin}/session";
			var webView = CreateWebViewWithHeaders(pageUrl);
			webView.Cookies = new CookieContainer();
			webView.Cookies.Add(new Uri(pageUrl), new Cookie("MauiSession", "ready", "/"));
			var loaded = WaitForNavigatedAsync(webView, pageUrl);

			await AttachAndRun<WebViewHandler>(webView, async _ =>
			{
				await loaded;
				await AssertPageTextAsync(webView, "authorized");
				var request = Assert.Single(server.RequestsFor("/session"));
				Assert.Equal(RequestHeaderValue, request.GetHeader(RequestHeaderName));
				Assert.Contains("MauiSession=ready", request.GetHeader("Cookie"), StringComparison.Ordinal);
			});
		}

		[Fact]
		public async Task PendingWindowsCookieSyncUsesReplacementContainer()
		{
			SetupBuilder();

			var uri = new Uri($"https://{Guid.NewGuid():N}.example.test/");
			const string cookieName = "MauiReplacement";
			var original = new CookieContainer();
			original.Add(uri, new Cookie(cookieName, "original", "/"));
			var replacement = new CookieContainer();
			replacement.Add(uri, new Cookie(cookieName, "replacement", "/"));
			var webView = new WebView { Cookies = original, WidthRequest = 100, HeightRequest = 100 };

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				var platformView = handler.PlatformView;
				await platformView.EnsureCoreWebView2Async();
				var sync = handler.SyncPlatformCookies(uri.AbsoluteUri);
				Assert.False(sync.IsCompleted, "Cookie synchronization must still be waiting for WebView2.");
				webView.Cookies = replacement;

				await sync;
				var cookies = await platformView.CoreWebView2.CookieManager.GetCookiesAsync(uri.AbsoluteUri);
				Assert.Equal("replacement", Assert.Single(cookies, cookie => cookie.Name == cookieName).Value);
			});
		}

		[Fact]
		public async Task ReplacedWindowsLoadDoesNotSynchronizeAbandonedCookies()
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
				var platform = Assert.IsType<Platform.MauiWebView>(handler.PlatformView);
				await platform.EnsureCoreWebView2Async();
				var abandonedLoad = platform.LoadUrlAsync(abandoned.AbsoluteUri,
					new Dictionary<string, string> { [RequestHeaderName] = "obsolete" });
				Assert.False(abandonedLoad.IsCompleted, "The abandoned load must still be waiting for WebView2 cookies.");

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
				var cookies = await platform.CoreWebView2.CookieManager.GetCookiesAsync(abandoned.AbsoluteUri);
				Assert.DoesNotContain(cookies, cookie => cookie.Name == cookieName);
				AssertAllCarryHeader(server.RequestsFor(replacement.AbsolutePath), expectedCount: 2);
			});
		}

		[Fact]
		public async Task DisconnectedWindowsCookieSyncDoesNotAffectHandlerReuse()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(request => LoopbackHttpResponse.Html(request.Path));
			var pathPrefix = $"/{Guid.NewGuid():N}";
			var abandoned = new Uri($"{server.Origin}{pathPrefix}/abandoned");
			var replacement = new Uri($"{server.Origin}{pathPrefix}/replacement");
			var oldJar = new CookieContainer();
			var newJar = new CookieContainer();
			var firstView = new WebView { Cookies = oldJar };
			var secondView = new WebView { Cookies = newJar };
			var obsoleteName = $"MauiObsolete{Guid.NewGuid():N}";
			var abandonedName = $"MauiOldNative{Guid.NewGuid():N}";
			var preloadName = $"MauiNewNative{Guid.NewGuid():N}";
			oldJar.Add(abandoned, new Cookie(obsoleteName, "obsolete", abandoned.AbsolutePath));

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<WebViewHandler>(firstView);
				var firstPlatform = handler.PlatformView;
				var profileObserver = new Microsoft.UI.Xaml.Controls.WebView2();
				var host = new Microsoft.UI.Xaml.Controls.Grid { Width = 100, Height = 100 };
				host.Children.Add(firstPlatform);
				host.Children.Add(profileObserver);
				var elementHandler = (IElementHandler)handler;
				try
				{
					await host.AttachAndRun(async () =>
					{
						await firstPlatform.EnsureCoreWebView2Async();
						var firstCore = firstPlatform.CoreWebView2;
						var firstManager = firstCore.CookieManager;
						// Keep the original native profile alive when DisconnectHandler closes the first view.
						await profileObserver.EnsureCoreWebView2Async(firstCore.Environment);
						var observerManager = profileObserver.CoreWebView2.CookieManager;
						firstManager.AddOrUpdateCookie(firstManager.CreateCookie(abandonedName, "native", abandoned.Host, abandoned.AbsolutePath));
						Assert.Contains(await observerManager.GetCookiesAsync(abandoned.AbsoluteUri), cookie => cookie.Name == abandonedName);

						var sync = handler.SyncPlatformCookies(abandoned.AbsoluteUri);
						Assert.False(sync.IsCompleted, "Cookie synchronization must still be waiting for WebView2.");
						elementHandler.DisconnectHandler();
						handler.SetVirtualView(secondView);
						var secondPlatform = handler.PlatformView;
						host.Children.Remove(firstPlatform);
						host.Children.Add(secondPlatform);
						await secondPlatform.EnsureCoreWebView2Async();
						Assert.NotSame(firstCore, secondPlatform.CoreWebView2);
						await sync.WaitAsync(RequestHeadersTimeout);

						Assert.Null(oldJar.GetCookies(abandoned)[abandonedName]);
						Assert.Empty(newJar.GetCookies(abandoned));
						var platformCookies = await observerManager.GetCookiesAsync(abandoned.AbsoluteUri);
						var preserved = Assert.Single(platformCookies, cookie => cookie.Name == abandonedName);
						Assert.Equal("native", preserved.Value);
						observerManager.DeleteCookie(preserved);
						Assert.DoesNotContain(platformCookies, cookie => cookie.Name == obsoleteName);
						var secondManager = secondPlatform.CoreWebView2.CookieManager;
						secondManager.AddOrUpdateCookie(secondManager.CreateCookie(preloadName, "preloaded", replacement.Host, replacement.AbsolutePath));

						var loaded = WaitForNavigatedAsync(secondView, replacement.AbsoluteUri);
						secondView.Source = new UrlWebViewSource
						{
							Url = replacement.AbsoluteUri,
							Headers = new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue },
						};
						await loaded;
						Assert.Equal("preloaded", newJar.GetCookies(replacement)[preloadName]?.Value);

						var reloaded = WaitForNavigatedAsync(secondView, replacement.AbsoluteUri);
						secondView.Reload();
						await reloaded;
						var requests = server.RequestsFor(replacement.AbsolutePath);
						AssertAllCarryHeader(requests, expectedCount: 2);
						Assert.All(requests, request => Assert.Contains($"{preloadName}=preloaded", request.GetHeader("Cookie"), StringComparison.Ordinal));
					}, MauiContext);
				}
				finally
				{
					try
					{
						elementHandler.DisconnectHandler();
					}
					finally
					{
						profileObserver.Close();
					}
				}
			});
		}

		[Fact]
		public async Task SameUrlIframeDoesNotSharePendingWindowsSourceHeaders()
		{
			SetupBuilder();

			var topLevelRequest = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var iframeRequest = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var finishTopLevel = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			using var server = new LoopbackHttpServer(async (request, cancellationToken) =>
			{
				if (request.Path == "/start-iframe")
				{
					await topLevelRequest.Task.WaitAsync(RequestHeadersTimeout, cancellationToken);
					return LoopbackHttpResponse.Html("");
				}

				if (request.Path != "/private")
					return LoopbackHttpResponse.Html("public");

				if (request.GetHeader("Sec-Fetch-Dest") == "iframe")
				{
					iframeRequest.TrySetResult();
					return LoopbackHttpResponse.Html("iframe");
				}

				topLevelRequest.TrySetResult();
				await finishTopLevel.Task.WaitAsync(RequestHeadersTimeout, cancellationToken);
				return LoopbackHttpResponse.Html("top level");
			});
			var publicUrl = $"{server.Origin}/public";
			var privateUrl = $"{server.Origin}/private";
			var webView = new WebView { Source = publicUrl, WidthRequest = 100, HeightRequest = 100 };
			var publicLoaded = WaitForNavigatedAsync(webView, publicUrl);

			await AttachAndRun<WebViewHandler>(webView, async _ =>
			{
				await publicLoaded;
				await webView.EvaluateJavaScriptAsync(
					"fetch('/start-iframe').then(() => { document.body.appendChild(document.createElement('iframe')).src = '/private'; }); 'armed';");
				var privateLoaded = WaitForNavigatedAsync(webView, privateUrl);
				webView.Source = new UrlWebViewSource
				{
					Url = privateUrl,
					Headers = new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue },
				};
				try
				{
					await topLevelRequest.Task.WaitAsync(RequestHeadersTimeout);
					await iframeRequest.Task.WaitAsync(RequestHeadersTimeout);
				}
				finally
				{
					finishTopLevel.TrySetResult();
				}

				await privateLoaded;
				var requests = server.RequestsFor("/private");
				Assert.Equal(2, requests.Count);
				Assert.Equal(RequestHeaderValue, requests[0].GetHeader(RequestHeaderName));
				Assert.Equal("iframe", requests[1].GetHeader("Sec-Fetch-Dest"));
				Assert.Null(requests[1].GetHeader(RequestHeaderName));
				Assert.All(requests, request => Assert.Null(request.GetHeader(Platform.MauiWebView.NavigationRequestMarkerHeader)));
			});
		}

		[Fact]
		public async Task WindowsHeaderEventsDoNotRetainRemovedWebView()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<WebView, WebViewHandler>();
				handlers.AddHandler<VerticalStackLayout, LayoutHandler>();
			}));

			using var server = new LoopbackHttpServer(HeaderGatedRoutes);
			var host = new VerticalStackLayout();
			await CreateHandlerAndAddToWindow<LayoutHandler>(host, async _ =>
			{
				var (core, references) = await LoadAndRemoveWebView(host, $"{server.Origin}/protected");
				AssertAllCarryHeader(server.RequestsFor("/protected"), expectedCount: 1);
				await AssertionExtensions.WaitForGC(references);
				Assert.Empty(host.Children);
				GC.KeepAlive(core);
				GC.KeepAlive(host);
			});
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static async Task<(Microsoft.Web.WebView2.Core.CoreWebView2, WeakReference[])> LoadAndRemoveWebView(
			VerticalStackLayout host, string url)
		{
			var view = CreateWebViewWithHeaders(url);
			HandlerProperties.SetDisconnectPolicy(view, HandlerDisconnectPolicy.Manual);
			var navigated = WaitForNavigatedAsync(view, url);
			host.Children.Add(view);
			await navigated;

			var handler = Assert.IsType<WebViewHandler>(view.Handler);
			var core = Assert.IsType<Microsoft.Web.WebView2.Core.CoreWebView2>(handler.PlatformView.CoreWebView2);
			var references = new[] { new WeakReference(view), new WeakReference(handler) };
			Assert.True(host.Children.Remove(view));
			Assert.Same(handler, view.Handler);
			return (core, references);
		}
#endif

#if ANDROID
		[Fact]
		public async Task SecondPlainAndroidWebViewAllowsNativeLinkNavigation()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(request => LoopbackHttpResponse.Html(
				request.Path == "/first" ? "<a href='/next'>Next</a>" : "next"));
			var firstUrl = $"{server.Origin}/first";
			var nextUrl = $"{server.Origin}/next";
			var webView = new WebView { WidthRequest = 100, HeightRequest = 100 };
			var firstLoaded = WaitForNavigatedAsync(webView, firstUrl);
			var nextLoaded = WaitForNavigatedAsync(webView, nextUrl);

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				using var view = new global::Android.Webkit.WebView(handler.PlatformView.Context!);
				using var client = new MauiWebViewClient(handler);
				view.SetWebViewClient(client);
				view.Settings!.JavaScriptEnabled = true;
				try
				{
					view.LoadUrl(firstUrl);
					await firstLoaded;
					view.EvaluateJavascript("document.querySelector('a').click()", null);
					await nextLoaded;
					Assert.Single(server.RequestsFor("/next"));
				}
				finally
				{
					// Detach the client before it is disposed: a late WebView callback
					// (e.g. OnReceivedError once the loopback server closes) must not
					// reach a client whose managed peer is already gone.
					view.StopLoading();
					view.SetWebViewClient(null!);
					view.Destroy();
				}
			});
		}

		[Fact]
		public async Task ReentrantUrlSourceWinsDuringInitialNavigation()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(HeaderGatedRoutes);
			var obsoleteUrl = $"{server.Origin}/obsolete";
			var replacementUrl = $"{server.Origin}/protected";
			var webView = new WebView { WidthRequest = 100, HeightRequest = 100 };
			var replacement = new UrlWebViewSource
			{
				Url = replacementUrl,
				Headers = new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue },
			};
			webView.Navigating += (_, args) =>
			{
				if (args.Url == obsoleteUrl && !ReferenceEquals(webView.Source, replacement))
					webView.Source = replacement;
			};
			var loaded = WaitForNavigatedAsync(webView, replacementUrl);

			await AttachAndRun<WebViewHandler>(webView, async _ =>
			{
				webView.Source = new UrlWebViewSource
				{
					Url = obsoleteUrl,
					Headers = new Dictionary<string, string> { [RequestHeaderName] = "obsolete" },
				};

				await loaded;
				await AssertPageTextAsync(webView, "authorized");
				Assert.Empty(server.RequestsFor("/obsolete"));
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
				((IWebViewRequestDelegate)handler.PlatformView).LoadUrl(url, headers);
				await loaded;
				headers.Clear();

				var reloaded = WaitForNavigatedAsync(webView, url);
				webView.Reload();
				await reloaded;
				AssertAllCarryHeader(server.RequestsFor("/protected"), expectedCount: 2);
			});
		}

		[Fact]
		public async Task ReentrantHtmlSourceWinsOverObsoleteRedirect()
		{
			SetupBuilder();

			using var target = new LoopbackHttpServer(_ => LoopbackHttpResponse.Html("obsolete"));
			var redirectUrl = $"{target.Origin}/obsolete";
			using var source = new LoopbackHttpServer(request => request.Path == "/redirect"
				? LoopbackHttpResponse.Redirect(redirectUrl)
				: LoopbackHttpResponse.NotFound());
			var replacementUrl = $"{source.Origin}/replacement";
			var webView = CreateWebViewWithHeaders($"{source.Origin}/redirect");
			webView.Navigating += (_, args) =>
			{
				if (args.Url == redirectUrl)
					webView.Source = new HtmlWebViewSource { BaseUrl = replacementUrl, Html = "<html><body>replacement</body></html>" };
			};
			var loaded = WaitForNavigatedAsync(webView, replacementUrl);

			await AttachAndRun<WebViewHandler>(webView, async _ =>
			{
				await loaded;
				await AssertPageTextAsync(webView, "replacement");
				Assert.NotEmpty(source.RequestsFor("/redirect"));
				Assert.Empty(target.RequestsFor("/obsolete"));
			});
		}
#endif

#if ANDROID || IOS || MACCATALYST
		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, true, false)]
		[InlineData(false, false, true)]
		[InlineData(false, true, true)]
		[InlineData(true, true, true)]
		public async Task NavigatingAllowsLinkUnlessSourceIsReplaced(bool replaceSource, bool useHeaders, bool withHistory)
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(request => LoopbackHttpResponse.Html(request.Path == "/start"
				? "<a href='/link'>Continue</a>"
				: request.Path));
			var previousUrl = $"{server.Origin}/previous";
			var startUrl = $"{server.Origin}/start";
			var linkUrl = $"{server.Origin}/link";
			var replacementUrl = $"{server.Origin}/replacement";
			var startSource = new UrlWebViewSource
			{
				Url = startUrl,
				Headers = useHeaders ? new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue } : null,
			};
			var firstUrl = withHistory ? previousUrl : startUrl;
			var webView = new WebView
			{
				Source = withHistory ? new UrlWebViewSource { Url = previousUrl } : startSource,
				WidthRequest = 100,
				HeightRequest = 100,
			};
			var firstLoaded = WaitForNavigatedAsync(webView, firstUrl);

			await AttachAndRun<WebViewHandler>(webView, async _ =>
			{
				await firstLoaded;
				if (withHistory)
				{
					var startLoaded = WaitForNavigatedAsync(webView, startUrl);
					webView.Source = startSource;
					await startLoaded;
				}
				Assert.Equal(withHistory, webView.CanGoBack);

				webView.Navigating += (_, args) =>
				{
					if (args.Url == linkUrl)
						webView.Source = replaceSource ? new UrlWebViewSource { Url = replacementUrl } : null;
				};

				var loaded = WaitForNavigatedAsync(webView, replaceSource ? replacementUrl : linkUrl);
				await webView.EvaluateJavaScriptAsync("document.querySelector('a').click(); 'clicked';");
				await loaded;

				await AssertPageTextAsync(webView, replaceSource ? "/replacement" : "/link");
				if (replaceSource)
					Assert.Empty(server.RequestsFor("/link"));
				else
					Assert.Null(webView.Source);
			});
		}
#endif

#if ANDROID
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ClearingSourceContentDoesNotCancelAcceptedLink(bool customHtml)
		{
			using var server = new LoopbackHttpServer(request => LoopbackHttpResponse.Html(
				request.Path == "/first" ? "<a href='/next'>Continue</a>" : "next"));
			var firstUrl = $"{server.Origin}/first";
			var nextUrl = $"{server.Origin}/next";
			var urlSource = new UrlWebViewSource { Url = firstUrl };
			var htmlSource = new HtmlWebViewSource { BaseUrl = firstUrl, Html = "<a href='/next'>Continue</a>" };
			var webView = new WebView { WidthRequest = 100, HeightRequest = 100 };
			webView.Source = customHtml ? htmlSource : urlSource;

			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<WebView>(_ => customHtml ? new NullHtmlNoOpHandler() : new WebViewHandler())));

			webView.Navigating += (_, args) =>
			{
				if (args.Url != nextUrl)
					return;

				if (customHtml)
					htmlSource.Html = null;
				else
					urlSource.Url = null;
			};

			var first = WaitForNavigatedAsync(webView, firstUrl);
			await AttachAndRun(webView, async handler =>
			{
				if (customHtml)
					Assert.IsType<NullHtmlNoOpHandler>(handler);

				await first;
				var next = WaitForNavigatedAsync(webView, nextUrl);
				await webView.EvaluateJavaScriptAsync("document.querySelector('a').click(); 'clicked';");
				await next;
				await AssertPageTextAsync(webView, "next");
				Assert.Null(customHtml ? htmlSource.Html : urlSource.Url);
			});
		}

		sealed class NullHtmlNoOpHandler : WebViewHandler
		{
			protected override global::Android.Webkit.WebView CreatePlatformView()
			{
				var view = new NullHtmlNoOpWebView(this, Context!);
				view.SetWebViewClient(new MauiWebViewClient(this));
				return view;
			}
		}

		sealed class NullHtmlNoOpWebView(WebViewHandler handler, global::Android.Content.Context context)
			: MauiWebView(handler, context), IWebViewDelegate
		{
			void IWebViewDelegate.LoadHtml(string? html, string? baseUrl)
			{
				if (html is not null)
					LoadDataWithBaseURL(baseUrl, html, "text/html", "UTF-8", null);
			}

			void IWebViewDelegate.LoadUrl(string? url)
			{
				if (url is not null)
					LoadUrl(url);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CancelingLinkWhileClearingSourceReplaysMapping(bool hasCustomMapping)
		{
			int clearMappings = 0;
			if (hasCustomMapping)
			{
				var mapper = new PropertyMapper<IWebView, IWebViewHandler>(WebViewHandler.Mapper);
				mapper.AppendToMapping(nameof(IWebView.Source), (handler, view) =>
				{
					if (view.Source is null)
					{
						++clearMappings;
						handler.PlatformView.LoadDataWithBaseURL("about:blank", "<p>placeholder</p>", "text/html", "UTF-8", null);
					}
				});
				EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
					handlers.AddHandler<WebView>(_ => new WebViewHandler(mapper))));
			}
			else
			{
				SetupBuilder();
			}

			using var server = new LoopbackHttpServer(request => LoopbackHttpResponse.Html(request.Path == "/start"
				? "<a href='/link'>Continue</a>"
				: request.Path));
			var startUrl = $"{server.Origin}/start";
			var linkUrl = $"{server.Origin}/link";
			var webView = new WebView
			{
				Source = new UrlWebViewSource { Url = startUrl },
				WidthRequest = 100,
				HeightRequest = 100,
			};
			var loaded = WaitForNavigatedAsync(webView, startUrl);

			await AttachAndRun(webView, async attachedHandler =>
			{
				var handler = Assert.IsType<WebViewHandler>(attachedHandler);
				await loaded;
				Assert.False(handler.PlatformView.CanGoBack());
				Assert.False(handler.PlatformView.CanGoForward());

				webView.Navigating += (_, args) =>
				{
					if (args.Url == linkUrl)
					{
						webView.Source = null;
						args.Cancel = true;
					}
				};

				await webView.EvaluateJavaScriptAsync("document.querySelector('a').click(); 'clicked';");
				// MAUI deliberately suppresses Navigated for the synthetic layout page.
				await AssertHelpers.AssertEventually(() => handler.PlatformView.Url == "about:blank",
					timeout: (int)RequestHeadersTimeout.TotalMilliseconds, message: "The canceled link did not leave the layout page visible.");
				Assert.Null(webView.Source);
				Assert.Empty(server.RequestsFor("/link"));
				if (hasCustomMapping)
				{
					Assert.Equal(2, clearMappings);
					await AssertHelpers.AssertEventually(async () =>
						(await webView.EvaluateJavaScriptAsync("document.body?.innerText"))?.Trim() == "placeholder",
						timeout: (int)RequestHeadersTimeout.TotalMilliseconds, message: "The custom Source placeholder was not displayed.");
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ClearingSourceOutsideNavigatingRequestsLayoutPage(bool clearFromPropertyChanged)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<WebView>(_ => new RecordingWebViewHandler())));

			const string url = "https://example.test/plain";
			var webView = new WebView { WidthRequest = 100, HeightRequest = 100 };
			await AttachAndRun<RecordingWebViewHandler>(webView, handler =>
			{
				var platformView = Assert.IsType<RecordingMauiWebView>(handler.PlatformView);
				Assert.False(platformView.CanGoBack());
				Assert.False(platformView.CanGoForward());

				if (clearFromPropertyChanged)
				{
					webView.PropertyChanged += (_, args) =>
					{
						if (args.PropertyName == nameof(WebView.Source) && webView.Source is not null)
							webView.Source = null;
					};
				}

				webView.Source = new UrlWebViewSource { Url = url };
				if (!clearFromPropertyChanged)
					webView.Source = null;

				Assert.Null(webView.Source);
				Assert.Equal(new[] { url, "about:blank" }, platformView.PlainLoads.TakeLast(2));
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ClearingSourceDuringNavigatingDoesNotCancelPlainLoad(bool withHistory)
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(request => LoopbackHttpResponse.Html(request.Path));
			var firstUrl = $"{server.Origin}/first";
			var secondUrl = $"{server.Origin}/second";
			var nextUrl = $"{server.Origin}/next";
			var webView = new WebView
			{
				WidthRequest = 100,
				HeightRequest = 100,
			};

			await AttachAndRun<WebViewHandler>(webView, async _ =>
			{
				if (withHistory)
				{
					var firstLoaded = WaitForNavigatedAsync(webView, firstUrl);
					webView.Source = new UrlWebViewSource { Url = firstUrl };
					await firstLoaded;
					var secondLoaded = WaitForNavigatedAsync(webView, secondUrl);
					webView.Source = new UrlWebViewSource { Url = secondUrl };
					await secondLoaded;
				}
				Assert.Equal(withHistory, webView.CanGoBack);

				webView.Navigating += (_, args) =>
				{
					if (args.Url == nextUrl)
						webView.Source = null;
				};

				var loaded = WaitForNavigatedAsync(webView, nextUrl);
				webView.Source = new UrlWebViewSource { Url = nextUrl };
				await loaded;
				Assert.Null(webView.Source);
				await AssertPageTextAsync(webView, "/next");
			});
		}

		[Fact]
		public async Task ClearingSourceDuringRedirectDoesNotCancelAcceptedNavigation()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(request => request.Path == "/start"
				? LoopbackHttpResponse.Redirect("/destination")
				: LoopbackHttpResponse.Html("redirect destination"));
			var startUrl = $"{server.Origin}/start";
			var destinationUrl = $"{server.Origin}/destination";
			var webView = new WebView { WidthRequest = 100, HeightRequest = 100 };

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				int redirectDecisions = 0;
				bool hadHistoryAtRedirect = false;
				webView.Navigating += (_, args) =>
				{
					if (args.Url == destinationUrl)
					{
						++redirectDecisions;
						hadHistoryAtRedirect = handler.PlatformView.CanGoBack() || handler.PlatformView.CanGoForward();
						webView.Source = null;
					}
				};

				var loaded = WaitForNavigatedAsync(webView, destinationUrl);
				webView.Source = new UrlWebViewSource { Url = startUrl };
				await loaded;
				Assert.Equal(1, redirectDecisions);
				Assert.False(hadHistoryAtRedirect);
				Assert.Null(webView.Source);
				await AssertPageTextAsync(webView, "redirect destination");
			});
		}
#endif

		[Fact(DisplayName = "UrlWebViewSource Headers authorize a header-gated page and are sent again on Reload")]
		public async Task UrlWebViewSourceHeadersReachHeaderGatedPage()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(HeaderGatedRoutes);
			var pageUrl = $"{server.Origin}/protected";

			// The source is set before the handler exists, as an app does in XAML.
			var webView = CreateWebViewWithHeaders(pageUrl);
			var loaded = WaitForNavigatedAsync(webView, pageUrl);

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await loaded;
				AssertAllCarryHeader(server.RequestsFor("/protected"), expectedCount: 1);
				await AssertAuthorizedPageAsync();

				var reloaded = WaitForNavigatedAsync(webView, pageUrl);
				webView.Reload();
				await reloaded;

				AssertAllCarryHeader(server.RequestsFor("/protected"), expectedCount: 2);
				await AssertAuthorizedPageAsync();
			});

			async Task AssertAuthorizedPageAsync()
			{
				var text = await webView.EvaluateJavaScriptAsync("document.getElementById('authorization-result')?.textContent");
				Assert.Equal("authorized", text);
			}
		}

		[Fact]
		public async Task SourceHeadersAreNotSentWithSameOriginSubresourcesOrLink()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(request => request.Path switch
			{
				"/source" when request.GetHeader(RequestHeaderName) == RequestHeaderValue =>
					LoopbackHttpResponse.Html("<img src='/image'><a href='/next'>next</a>"),
				"/next" => LoopbackHttpResponse.Html("next"),
				_ => LoopbackHttpResponse.NotFound(),
			});
			var sourceUrl = $"{server.Origin}/source";
			var nextUrl = $"{server.Origin}/next";
			var webView = CreateWebViewWithHeaders(sourceUrl);
			var loaded = WaitForNavigatedAsync(webView, sourceUrl);

			await AttachAndRun<WebViewHandler>(webView, async _ =>
			{
				await loaded;
				AssertAllCarryHeader(server.RequestsFor("/source"), expectedCount: 1);
				await AssertHelpers.AssertEventually(() => server.RequestsFor("/image").Count > 0);
				AssertNoneCarryHeader(server.RequestsFor("/image"));

				var next = WaitForNavigatedAsync(webView, nextUrl);
				await webView.EvaluateJavaScriptAsync("document.querySelector('a').click(); 'clicked';");
				await next;
				Assert.Null(Assert.Single(server.RequestsFor("/next")).GetHeader(RequestHeaderName));

				var reloaded = WaitForNavigatedAsync(webView, nextUrl);
				webView.Reload();
				await reloaded;
				var linkRequests = server.RequestsFor("/next");
				Assert.Equal(2, linkRequests.Count);
				AssertNoneCarryHeader(linkRequests);
			});
		}

		[Fact(DisplayName = "UrlWebViewSource Headers follow a same-origin redirect and are sent again on Reload")]
		public async Task UrlWebViewSourceHeadersFollowSameOriginRedirect()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(HeaderGatedRoutes);
			var finalUrl = $"{server.Origin}/protected";

			var webView = CreateWebViewWithHeaders($"{server.Origin}/redirect-same-origin");
			var loaded = WaitForNavigatedAsync(webView, finalUrl);

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await loaded;
				await AssertPageTextAsync(webView, "authorized");
				AssertAllCarryHeader(server.RequestsFor("/redirect-same-origin"), expectedCount: 1);
				AssertAllCarryHeader(server.RequestsFor("/protected"), expectedCount: 1);

				// The page is still on the origin of the source: Reload() sends the headers again.
				var reloaded = WaitForNavigatedAsync(webView, finalUrl);
				webView.Reload();
				await reloaded;

				await AssertPageTextAsync(webView, "authorized");
				AssertAllCarryHeader(server.RequestsFor("/protected"), expectedCount: 2);
			});
		}

		[Fact]
		public async Task ReloadingHeaderSourceDoesNotAddHistoryEntries()
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(request => LoopbackHttpResponse.Html(request.Path));
			var firstUrl = $"{server.Origin}/first";
			var secondUrl = $"{server.Origin}/second";
			var webView = CreateWebViewWithHeaders(secondUrl);
			var headerSource = webView.Source;
			webView.Source = new UrlWebViewSource { Url = firstUrl };
			var firstLoaded = WaitForNavigatedAsync(webView, firstUrl);

			await AttachAndRun<WebViewHandler>(webView, async _ =>
			{
				await firstLoaded;
				var secondLoaded = WaitForNavigatedAsync(webView, secondUrl);
				webView.Source = headerSource;
				await secondLoaded;

				for (int i = 0; i < 2; i++)
				{
					var reloaded = WaitForNavigatedAsync(webView, secondUrl);
					webView.Reload();
					await reloaded;
					Assert.True(webView.CanGoBack);
					Assert.False(webView.CanGoForward);
				}
				AssertAllCarryHeader(server.RequestsFor("/second"), expectedCount: 3);

				var wentBack = WaitForNavigatedAsync(webView, firstUrl);
				webView.GoBack();
				await wentBack;
				Assert.False(webView.CanGoBack);
				Assert.True(webView.CanGoForward);
				await AssertPageTextAsync(webView, "/first");

				var wentForward = WaitForNavigatedAsync(webView, secondUrl);
				webView.GoForward();
				await wentForward;
				Assert.True(webView.CanGoBack);
				Assert.False(webView.CanGoForward);
				await AssertPageTextAsync(webView, "/second");
			});
		}

		[Fact(DisplayName = "UrlWebViewSource Headers are not sent to the target of a cross-origin redirect, nor on its Reload")]
		public async Task UrlWebViewSourceHeadersDoNotFollowCrossOriginRedirect()
		{
			SetupBuilder();

			using var other = new LoopbackHttpServer(request =>
				request.Path == "/landing" ? LoopbackHttpResponse.Html("landing") : LoopbackHttpResponse.NotFound());
			using var server = new LoopbackHttpServer(request =>
				request.Path == "/redirect-cross-origin"
					? LoopbackHttpResponse.Redirect($"{other.Origin}/landing")
					: HeaderGatedRoutes(request));

			var finalUrl = $"{other.Origin}/landing";

			var webView = CreateWebViewWithHeaders($"{server.Origin}/redirect-cross-origin");
			var loaded = WaitForNavigatedAsync(webView, finalUrl);

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await loaded;
				await AssertPageTextAsync(webView, "landing");

				// The origin of the source got the headers, the other origin never did.
				AssertAllCarryHeader(server.RequestsFor("/redirect-cross-origin"), expectedCount: 1);
				Assert.NotEmpty(other.RequestsFor("/landing"));
				AssertNoneCarryHeader(other.Requests);

				// The page is on another origin: Reload() is a plain reload, still without the headers.
				var landingRequests = other.RequestsFor("/landing").Count;
				var reloaded = WaitForNavigatedAsync(webView, finalUrl);
				webView.Reload();
				await reloaded;

				await AssertPageTextAsync(webView, "landing");
				Assert.True(other.RequestsFor("/landing").Count > landingRequests, "Reload() did not reach the server.");
				AssertNoneCarryHeader(other.Requests);

				// Reload() reloaded the landing page, it did not go back through the redirect.
				Assert.Single(server.RequestsFor("/redirect-cross-origin"));
#if WINDOWS
				Assert.All(server.Requests.Concat(other.Requests),
					request => Assert.Null(request.GetHeader(Platform.MauiWebView.NavigationRequestMarkerHeader)));
#endif
			});
		}

		// /protected answers 200 only with the header; /redirect-same-origin redirects to it.
		static LoopbackHttpResponse HeaderGatedRoutes(RecordedRequest request) => request.Path switch
		{
			"/protected" => request.GetHeader(RequestHeaderName) == RequestHeaderValue
				? LoopbackHttpResponse.Html("<p id='authorization-result'>authorized</p>")
				: LoopbackHttpResponse.Unauthorized(),
			"/redirect-same-origin" => LoopbackHttpResponse.Redirect("/protected"),
			_ => LoopbackHttpResponse.NotFound(),
		};

		static WebView CreateWebViewWithHeaders(string url) => new()
		{
			WidthRequest = 100,
			HeightRequest = 100,
			Source = new UrlWebViewSource
			{
				Url = url,
				Headers = new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue },
			},
		};

		// Completes on the first successful navigation to url (path compared, query ignored). Created before the
		// navigation starts. Other navigations, such as the cancelled first leg of a redirect, are ignored.
		static Task WaitForNavigatedAsync(WebView webView, string url)
		{
			var expected = new Uri(url).GetLeftPart(UriPartial.Path);
			var navigated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

			void OnNavigated(object? sender, WebNavigatedEventArgs e)
			{
				if (e.Result != WebNavigationResult.Success ||
					!Uri.TryCreate(e.Url, UriKind.Absolute, out var actual) ||
					!string.Equals(actual.GetLeftPart(UriPartial.Path), expected, StringComparison.OrdinalIgnoreCase))
				{
					return;
				}

				webView.Navigated -= OnNavigated;
				navigated.TrySetResult();
			}

			webView.Navigated += OnNavigated;
			return navigated.Task.WaitAsync(RequestHeadersTimeout);
		}

		static async Task AssertPageTextAsync(WebView webView, string expected)
		{
			var text = await webView.EvaluateJavaScriptAsync("document.body.innerText");
			Assert.Equal(expected, text?.Trim());
		}

		static void AssertAllCarryHeader(IReadOnlyList<RecordedRequest> requests, int expectedCount)
		{
			Assert.Equal(expectedCount, requests.Count);
			Assert.All(requests, request => Assert.Equal(RequestHeaderValue, request.GetHeader(RequestHeaderName)));
		}

		static void AssertNoneCarryHeader(IReadOnlyList<RecordedRequest> requests) =>
			Assert.All(requests, request => Assert.Null(request.GetHeader(RequestHeaderName)));

#if IOS || MACCATALYST
		// WebKit replays a history item's original request, custom headers included. Once enough newer header-bearing
		// pages have evicted the item's scope from the recent-request cache, only the scope DidCommitNavigation tied to
		// the back/forward item can tell that a cross-origin redirect of that replay leaks the header.
		[Fact]
		public async Task RevisitedHistoryItemDoesNotLeakEvictedHeadersOnCrossOriginRedirect()
		{
			SetupBuilder();

			const string firstPageValue = "history-page-a";
			using var other = new LoopbackHttpServer(request =>
				request.Path == "/landing" ? LoopbackHttpResponse.Html("landing") : LoopbackHttpResponse.NotFound());
			var firstPageRequests = 0;
			using var server = new LoopbackHttpServer(request =>
			{
				if (request.Path != "/a")
					return LoopbackHttpResponse.Html(request.Path);

				// The first visit commits A; the revisit is the network load that leaves the origin.
				return System.Threading.Interlocked.Increment(ref firstPageRequests) == 1
					? LoopbackHttpResponse.Html("a")
					: LoopbackHttpResponse.Redirect($"{other.Origin}/landing");
			});

			static UrlWebViewSource HeaderSource(string url, string value) => new()
			{
				Url = url,
				Headers = new Dictionary<string, string> { [RequestHeaderName] = value },
			};

			var firstUrl = $"{server.Origin}/a";
			var webView = new WebView
			{
				WidthRequest = 100,
				HeightRequest = 100,
				Source = HeaderSource(firstUrl, firstPageValue),
			};
			var firstLoaded = WaitForNavigatedAsync(webView, firstUrl);

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await firstLoaded;
				Assert.Equal(firstPageValue, Assert.Single(server.RequestsFor("/a")).GetHeader(RequestHeaderName));

				// Each newer page carries its own header value, so A's scope leaves the recent-request cache.
				for (int i = 0; i < Microsoft.Maui.Handlers.WebViewRequestHeaders.MaxScopes; i++)
				{
					var url = $"{server.Origin}/p{i}";
					var loaded = WaitForNavigatedAsync(webView, url);
					webView.Source = HeaderSource(url, $"history-page-{i}");
					await loaded;
				}

				var history = handler.PlatformView.BackForwardList;
				var firstItem = Assert.Single(history.BackList, item => item.Url?.AbsoluteString == firstUrl);
				var landed = WaitForNavigatedAsync(webView, $"{other.Origin}/landing");
				handler.PlatformView.GoTo(firstItem);
				await landed;

				await AssertPageTextAsync(webView, "landing");
				Assert.True(server.RequestsFor("/a").Count > 1, "Revisiting A did not reach the server.");
				Assert.NotEmpty(other.RequestsFor("/landing"));
				AssertNoneCarryHeader(other.Requests);
			});
		}
#endif

#if ANDROID
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SecondWebViewWithMauiClientAllowsNativeNavigation(bool withCookies)
		{
			SetupBuilder();

			using var server = new LoopbackHttpServer(request => LoopbackHttpResponse.Html(
				request.Path == "/first" ? "<a href='/next'>next</a>" : "ready"));
			var firstUrl = $"{server.Origin}/first";
			var nextUrl = $"{server.Origin}/next";
			var webView = new WebView { WidthRequest = 100, HeightRequest = 100 };
			var cookieName = $"MauiSecondary{Guid.NewGuid():N}";
			var firstUri = new Uri(firstUrl);
			if (withCookies)
			{
				webView.Cookies = new CookieContainer();
				webView.Cookies.Add(firstUri, new Cookie(cookieName, "old", "/"));
			}
			var navigating = new List<string>();
			webView.Navigating += (_, args) => navigating.Add(args.Url);

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<WebViewHandler>(webView);
				if (withCookies)
					handler.SyncPlatformCookies(firstUrl);
				using var view = new Platform.MauiWebView(handler, handler.MauiContext!.Context!);
				using var client = new Platform.MauiWebViewClient(handler);
				view.SetWebViewClient(client);
				view.Settings.JavaScriptEnabled = true;

				try
				{
					await view.AttachAndRun(async () =>
					{
						var first = WaitForNavigatedAsync(webView, firstUrl);
						view.LoadUrl(firstUrl);
						await first;

						if (withCookies)
						{
							Assert.Contains($"{cookieName}=old", Assert.Single(server.RequestsFor("/first")).GetHeader("Cookie"), StringComparison.Ordinal);
							webView.Cookies!.GetCookies(firstUri)[cookieName]!.Value = "updated";
						}

						var next = WaitForNavigatedAsync(webView, nextUrl);
						view.EvaluateJavascript("document.querySelector('a').click()", null);
						await next;
						if (withCookies)
							Assert.Contains($"{cookieName}=updated", Assert.Single(server.RequestsFor("/next")).GetHeader("Cookie"), StringComparison.Ordinal);
					});
				}
				finally
				{
					// The manually created view is not the handler's PlatformView, so
					// DisconnectHandler does not detach its client. Detach it here before
					// the using declarations dispose the client, otherwise a late
					// OnReceivedError on the Java client crashes the test process.
					view.StopLoading();
					view.SetWebViewClient(null!);
					view.Destroy();
					((IElementHandler)handler).DisconnectHandler();
				}
			});

			Assert.Equal(new[] { firstUrl, nextUrl }, navigating.Where(url => url == firstUrl || url == nextUrl));
		}

		[Fact]
		public async Task DisconnectingDuringHeaderRefreshDoesNotThrow()
		{
			SetupBuilder();
			using var server = new LoopbackHttpServer(HeaderGatedRoutes);
			var url = $"{server.Origin}/protected";
			var webView = CreateWebViewWithHeaders(url);
			var loaded = WaitForNavigatedAsync(webView, url);

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await loaded;
				webView.Navigating += (_, args) =>
				{
					if (args.NavigationEvent == WebNavigationEvent.Refresh)
						((IElementHandler)handler).DisconnectHandler();
				};

				webView.Reload();

				Assert.Null(((IElementHandler)handler).PlatformView);
			});
		}

		[Fact]
		public async Task CancelingHeaderRefreshDoesNotDispatchRequest()
		{
			SetupBuilder();
			using var server = new LoopbackHttpServer(HeaderGatedRoutes);
			var url = $"{server.Origin}/protected";
			var webView = CreateWebViewWithHeaders(url);
			var loaded = WaitForNavigatedAsync(webView, url);

			await AttachAndRun<WebViewHandler>(webView, async handler =>
			{
				await loaded;
				// Android may report page finished before it delivers the visual commit.
				await AssertHelpers.AssertEventually(() =>
					handler.RequestHeaders?.GetReloadHeaders(url)?.ContainsKey(RequestHeaderName) == true,
					timeout: (int)RequestHeadersTimeout.TotalMilliseconds, message: "The initial request headers were not committed.");
				int refreshes = 0;
				webView.Navigating += (_, args) =>
				{
					if (args.NavigationEvent == WebNavigationEvent.Refresh)
					{
						refreshes++;
						args.Cancel = true;
					}
				};

				webView.Reload();

				Assert.Equal(1, refreshes);
				Assert.Null(handler.RequestHeaders?.PendingScope);
				AssertAllCarryHeader(server.RequestsFor("/protected"), expectedCount: 1);
			});
		}

		[Fact]
		public async Task ReentrantRequestDelegateLoadKeepsNewRequest()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<WebView>(_ => new RecordingWebViewHandler())));

			const string oldUrl = "https://example.test/older";
			const string newUrl = "https://example.test/newer";
			var webView = new WebView { WidthRequest = 100, HeightRequest = 100 };

			await AttachAndRun<RecordingWebViewHandler>(webView, handler =>
			{
				var platformView = Assert.IsType<RecordingMauiWebView>(handler.PlatformView);
				var requestDelegate = (IWebViewRequestDelegate)platformView;
				webView.Navigating += (_, args) =>
				{
					if (args.Url == oldUrl)
						requestDelegate.LoadUrl(newUrl, new Dictionary<string, string> { [RequestHeaderName] = "new" });
				};

				requestDelegate.LoadUrl(oldUrl, new Dictionary<string, string> { [RequestHeaderName] = "old" });

				Assert.Equal(newUrl, handler.UrlCanceled);
				Assert.Equal(newUrl, platformView.RequestedUrl);
				Assert.Equal("new", platformView.RequestHeaders?[RequestHeaderName]);
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task StalePageCallbackDoesNotCommitSameUrlReplacementHeaders(bool replaceOnCommit)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<WebView>(_ => new RecordingWebViewHandler())));

			const string url = "https://example.test/initial";
			const string redirected = "https://example.test/final";
			var webView = new WebView { WidthRequest = 100, HeightRequest = 100 };
			await AttachAndRun<RecordingWebViewHandler>(webView, handler =>
			{
				var platform = Assert.IsType<RecordingMauiWebView>(handler.PlatformView);
				var source = (IWebViewRequestDelegate)platform;
				source.LoadUrl(url, new Dictionary<string, string> { [RequestHeaderName] = "first" });

				using var client = new ReplacingPageCallbackClient(handler, replaceOnCommit);
				client.OnPageStarted(platform, url, null);
				if (replaceOnCommit)
					client.OnPageCommitVisible(platform, url);

				var state = Assert.IsType<WebViewRequestHeaders>(handler.RequestHeaders);
				Assert.NotNull(state.PendingScope);
				Assert.Null(state.GetReloadHeaders(url));

				state.OnAndroidRedirect(redirected);
				client.OnPageStarted(platform, redirected, null);
				client.OnPageCommitVisible(platform, redirected);

				Assert.Null(state.PendingScope);
				Assert.Equal("replacement", state.GetReloadHeaders(redirected)?[RequestHeaderName]);
				return Task.CompletedTask;
			});
		}

		sealed class ReplacingPageCallbackClient(WebViewHandler handler, bool replaceOnCommit) : MauiWebViewClient(handler)
		{
			bool _replaced;

			public override void OnPageStarted(global::Android.Webkit.WebView? view, string? url, global::Android.Graphics.Bitmap? favicon)
			{
				if (!replaceOnCommit)
					Replace(view, url);

				base.OnPageStarted(view, url, favicon);
			}

			public override void OnPageCommitVisible(global::Android.Webkit.WebView? view, string? url)
			{
				if (replaceOnCommit)
					Replace(view, url);

				base.OnPageCommitVisible(view, url);
			}

			void Replace(global::Android.Webkit.WebView? view, string? url)
			{
				if (!_replaced && view is IWebViewRequestDelegate source)
				{
					_replaced = true;
					source.LoadUrl(url, new Dictionary<string, string> { [RequestHeaderName] = "replacement" });
				}
			}
		}

		[Fact]
		public async Task HeaderBearingSourceUsesNativeLoadUrlOverride()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<WebView>(_ => new RecordingWebViewHandler())));

			const string url = "https://example.test/override";
			var webView = new WebView { WidthRequest = 100, HeightRequest = 100 };

			await AttachAndRun<RecordingWebViewHandler>(webView, handler =>
			{
				webView.Source = new UrlWebViewSource
				{
					Url = url,
					Headers = new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue },
				};

				var platformView = Assert.IsType<RecordingMauiWebView>(handler.PlatformView);
				Assert.Equal(url, platformView.RequestedUrl);
				Assert.Equal(RequestHeaderValue, platformView.RequestHeaders?[RequestHeaderName]);
				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task HtmlSourceAbandonsPendingUrlHeadersBeforeReload()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<WebView>(_ => new RecordingWebViewHandler())));

			const string url = "https://example.test/abandoned";
			const string baseUrl = "https://example.test/html";
			var webView = new WebView { WidthRequest = 100, HeightRequest = 100 };

			await AttachAndRun<RecordingWebViewHandler>(webView, async handler =>
			{
				webView.Source = new UrlWebViewSource
				{
					Url = url,
					Headers = new Dictionary<string, string> { [RequestHeaderName] = RequestHeaderValue },
				};
				var state = Assert.IsType<WebViewRequestHeaders>(handler.RequestHeaders);
				Assert.NotNull(state.PendingScope);

				var loaded = WaitForNavigatedAsync(webView, baseUrl);
				webView.Source = new HtmlWebViewSource { Html = "<p>HTML document</p>", BaseUrl = baseUrl };
				Assert.Null(state.PendingScope);
				await loaded;
				await AssertPageTextAsync(webView, "HTML document");

				var reloaded = WaitForNavigatedAsync(webView, baseUrl);
				webView.Reload();
				await reloaded;
				await AssertPageTextAsync(webView, "HTML document");
				Assert.Equal(url, Assert.IsType<RecordingMauiWebView>(handler.PlatformView).RequestedUrl);
			});
		}

		sealed class RecordingWebViewHandler : WebViewHandler
		{
			protected override global::Android.Webkit.WebView CreatePlatformView()
			{
				var platformView = new RecordingMauiWebView(this, Context!);
				platformView.SetWebViewClient(new Platform.MauiWebViewClient(this));
				return platformView;
			}
		}

		sealed class RecordingMauiWebView(WebViewHandler handler, global::Android.Content.Context context) : Platform.MauiWebView(handler, context)
		{
			public string? RequestedUrl { get; private set; }
			public List<string> PlainLoads { get; } = new();
			public IDictionary<string, string>? RequestHeaders { get; private set; }

			public override void LoadUrl(string url)
			{
				PlainLoads.Add(url);
				if (url == "about:blank")
					base.LoadUrl(url);
			}

			public override void LoadUrl(string url, IDictionary<string, string>? additionalHttpHeaders)
			{
				RequestedUrl = url;
				RequestHeaders = additionalHttpHeaders;
			}
		}
#endif
	}
}
