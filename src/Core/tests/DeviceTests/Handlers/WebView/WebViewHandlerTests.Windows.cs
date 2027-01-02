using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Xunit;
using WBorder = Microsoft.UI.Xaml.Controls.Border;

namespace Microsoft.Maui.DeviceTests
{
	public partial class WebViewHandlerTests
	{
		[Fact]
		public Task CaptureAsyncIncludesWebViewContent() =>
			InvokeOnMainThreadAsync(() =>
			{
				var webView = new WebViewStub { Width = 160, Height = 120 };
				return AttachAndRun(webView, async handler =>
				{
					var navigated = new TaskCompletionSource<WebNavigationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
					webView.NavigatedDelegate = (_, _, result) => navigated.TrySetResult(result);
					webView.Source = new HtmlWebViewSourceStub { Html = "<body style='background:lime'></body>" };
					handler.UpdateValue(nameof(IWebView.Source));
					Assert.Equal(WebNavigationResult.Success, await navigated.Task.WaitAsync(TimeSpan.FromSeconds(10)));

					var screenshot = await webView.CaptureAsync();
					Assert.NotNull(screenshot);
					using var stream = new MemoryStream();
					await screenshot.CopyToAsync(stream);
					stream.Position = 0;
					using var input = stream.AsRandomAccessStream();
					var decoder = await global::Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(input);
					var pixels = (await decoder.GetPixelDataAsync()).DetachPixelData();
					var center = 4 * (decoder.PixelHeight / 2 * decoder.PixelWidth + decoder.PixelWidth / 2);
					Assert.True(pixels[center + 1] > 200 && pixels[center] < 50 && pixels[center + 2] < 50,
						"Expected the green HTML background at the center of the screenshot.");
				});
			});

		[Fact]
		public Task ExplicitSizeCanExceedParentConstraints() =>
			InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler(new WebViewStub { Width = 300, Height = 250 });

				AssertWithinTolerance(new Size(300, 250), handler.GetDesiredSize(200, 150));
			});

		[Theory(DisplayName = "Native View Bounding Box is not empty")]
		[InlineData(1)]
		[InlineData(100)]
		[InlineData(1000)]
		public override Task ReturnsNonEmptyNativeBoundingBox(int size)
		{
			var webView = new WebViewStub { Width = size, Height = size };

			return InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler(webView);
				var wrapper = Assert.IsType<WrapperView>(webView.ToPlatform());

				// Give the wrapper a layout slot independent of the test window's client area.
				var host = new WBorder { Width = size, Height = size, Child = wrapper };
				return AttachAndRun(host, () =>
				{
					var expectedSize = new Size(size, size);
					AssertWithinTolerance(expectedSize, handler.GetDesiredSize(size, size));
					handler.PlatformArrange(new Rect(0, 0, size, size));

					AssertWithinTolerance(expectedSize, wrapper.GetBoundingBox().Size);
					AssertWithinTolerance(expectedSize, handler.PlatformView.GetBoundingBox().Size);
				});
			});
		}

		[Fact]
		public Task SettingShadowAfterNavigationKeepsWebViewWorking() =>
			InvokeOnMainThreadAsync(() =>
			{
				var webView = new WebViewStub { Width = 160, Height = 120 };

				return AttachAndRun(webView, async handler =>
				{
					var navigated = new TaskCompletionSource<WebNavigationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
					webView.NavigatedDelegate = (_, _, result) => navigated.TrySetResult(result);
					webView.Source = new HtmlWebViewSourceStub { Html = "<title>shadow test</title>" };
					handler.UpdateValue(nameof(IWebView.Source));
					Assert.Equal(WebNavigationResult.Success, await navigated.Task.WaitAsync(TimeSpan.FromSeconds(10)));

					var platformView = handler.PlatformView;
					var parent = platformView.Parent;
					webView.Shadow = new ShadowStub { Paint = new SolidPaint(Colors.Black), Radius = 10, Opacity = 1 };
					handler.UpdateValue(nameof(IView.Shadow));

					var wrapper = Assert.IsType<WrapperView>(platformView.Parent);
					Assert.Same(parent, wrapper);
					Assert.Same(webView.Shadow, wrapper.Shadow);
					Assert.Equal("\"shadow test\"", await platformView.CoreWebView2.ExecuteScriptAsync("document.title"));
				});
			});

		[Fact]
		public Task ReloadWithoutSourceIsANoOp() =>
			InvokeOnMainThreadAsync(() =>
			{
				var webView = new WebViewStub();

				return AttachAndRun(webView, handler =>
				{
					Assert.Null(handler.PlatformView.CoreWebView2);
					var navigationEvent = handler.CurrentNavigationEvent;

					handler.Invoke(nameof(IWebView.Reload), null);

					Assert.Null(handler.PlatformView.CoreWebView2);
					Assert.Equal(navigationEvent, handler.CurrentNavigationEvent);
				});
			});

		[Theory(DisplayName = "IsUriWithLocalScheme classifies URLs by parsed host")]
		[InlineData("https://appdir/index.html", true)]        // exact appdir host
		[InlineData("https://appdir/", true)]                   // appdir root
		[InlineData("https://APPDIR/index.html", true)]         // host match is case-insensitive
		[InlineData("http://appdir/index.html", false)]         // wrong scheme
		[InlineData("https://appdir.example.com/page.html", false)] // host merely starts with "appdir"
		[InlineData("https://appdir@host.example.com/page.html", false)] // "appdir" is userinfo, not host
		[InlineData("https://user:pass@appdir/index.html", false)] // host is appdir but carries credentials (no auth on a virtual host)
		[InlineData("https://example.com/index.html", false)]   // unrelated host
		[InlineData("index.html", false)]                        // relative URL is not an absolute appdir URL
		public void IsUriWithLocalSchemeClassifiesByParsedHost(string url, bool expected) =>
			Assert.Equal(expected, MauiWebView.IsUriWithLocalScheme(url));

		[Theory(DisplayName = "IsLocalAppDirUrl treats relative and appdir URLs as local")]
		[InlineData("index.html", true)]                         // relative URLs stay local
		[InlineData("assets/page.html", true)]                   // nested relative URLs stay local
		[InlineData("https://appdir/index.html", true)]          // true appdir URLs are local
		[InlineData("https://appdir.example.com/page.html", false)] // different host
		[InlineData("https://appdir@host.example.com/page.html", false)] // appdir as userinfo
		[InlineData("https://user:pass@appdir/index.html", false)] // appdir host but with credentials
		[InlineData("https://example.com/index.html", false)]    // external host
		public void IsLocalAppDirUrlClassifiesCorrectly(string url, bool expected) =>
			Assert.Equal(expected, MauiWebView.IsLocalAppDirUrl(url));

		[Fact]
		public async Task DisconnectCancelsPendingNavigatedNotification()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				const string url = "https://example.test/";
				var webView = new WebViewStub { Cookies = new CookieContainer() };
				var handler = CreateHandler(webView);
				await AttachAndRun(webView, async _ =>
				{
					await handler.PlatformView.EnsureCoreWebView2Async();
					var notifications = 0;
					webView.NavigatedDelegate = (_, _, _) => notifications++;

					await handler.SendNavigatedAsync(url, WebNavigationEvent.NewPage, WebNavigationResult.Success)
						.WaitAsync(TimeSpan.FromSeconds(10));
					Assert.Equal(1, notifications);

					var pending = handler.SendNavigatedAsync(url, WebNavigationEvent.NewPage, WebNavigationResult.Success);
					Assert.False(pending.IsCompleted);
					((IElementHandler)handler).DisconnectHandler();

					await pending.WaitAsync(TimeSpan.FromSeconds(10));
					Assert.Equal(1, notifications);
				});
			});
		}

		[Fact]
		public async Task SourceReplacementDuringInitializationWins()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				const string supersededUrl = "https://example.test/obsolete";
				var webView = new WebViewStub();
				var handler = CreateHandler(webView);
				var platformView = (MauiWebView)handler.PlatformView;

				await AttachAndRun(webView, async _ =>
				{
					Assert.Null(platformView.CoreWebView2);
					var navigated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					var attemptedSupersededNavigation = false;
					platformView.CoreWebView2Initialized += (_, args) =>
					{
						if (args.Exception is not null)
						{
							navigated.TrySetException(args.Exception);
							return;
						}

						platformView.CoreWebView2.NavigationStarting += (_, navigation) =>
						{
							if (navigation.Uri == supersededUrl)
							{
								attemptedSupersededNavigation = true;
								navigation.Cancel = true;
							}
						};
						platformView.CoreWebView2.NavigationCompleted += (_, _) => navigated.TrySetResult();
						webView.Source = new UrlWebViewSourceStub { Url = "about:blank" };
						handler.UpdateValue(nameof(IWebView.Source));
					};

					await platformView.LoadUrlAsync(supersededUrl, new Dictionary<string, string> { ["X-Maui-Test"] = "value" });
					await navigated.Task.WaitAsync(TimeSpan.FromSeconds(10));
					Assert.False(attemptedSupersededNavigation);
					Assert.Equal("about:blank", platformView.CoreWebView2.Source);
				});
			});
		}

		[Fact]
		public async Task ReplacingVirtualViewDuringInitializationCancelsPendingLoad()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				const string url = "https://example.test/obsolete";
				var webView = new WebViewStub();
				var replacement = new WebViewStub();
				var handler = CreateHandler(webView);

				await AttachAndRun(webView, async _ =>
				{
					var platformView = (MauiWebView)handler.PlatformView;
					Assert.Null(platformView.CoreWebView2);
					var attemptedNavigation = false;
					platformView.CoreWebView2Initialized += (_, args) =>
					{
						if (args.Exception is null)
						{
							platformView.CoreWebView2.NavigationStarting += (_, navigation) =>
							{
								if (navigation.Uri == url)
								{
									attemptedNavigation = true;
									navigation.Cancel = true;
								}
							};
							handler.SetVirtualView(replacement);
						}
					};

					await platformView.LoadUrlAsync(url, new Dictionary<string, string> { ["X-Maui-Test"] = "value" })
						.WaitAsync(TimeSpan.FromSeconds(10));

					Assert.Same(replacement, handler.VirtualView);
					Assert.Same(platformView, handler.PlatformView);
					Assert.False(attemptedNavigation);
					Assert.Null(handler.RequestHeaders?.PendingScope);
				});
			});
		}

		[Fact]
		public async Task ClearingSourceDuringInitializationKeepsPendingHtmlLoad()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var webView = new WebViewStub();
				var handler = CreateHandler(webView);
				var platformView = (MauiWebView)handler.PlatformView;

				await AttachAndRun(webView, async _ =>
				{
					Assert.Null(platformView.CoreWebView2);
					var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					platformView.CoreWebView2Initialized += (_, args) =>
					{
						if (args.Exception is not null)
						{
							loaded.TrySetException(args.Exception);
							return;
						}

						platformView.CoreWebView2.NavigationCompleted += (_, navigation) =>
						{
							if (navigation.IsSuccess)
								loaded.TrySetResult();
							else
								loaded.TrySetException(new InvalidOperationException(navigation.WebErrorStatus.ToString()));
						};
						webView.Source = null;
						handler.UpdateValue(nameof(IWebView.Source));
					};

					webView.Source = new HtmlWebViewSource { Html = "<body>pending HTML</body>" };
					handler.UpdateValue(nameof(IWebView.Source));
					await loaded.Task.WaitAsync(TimeSpan.FromSeconds(10));
					Assert.Equal("\"pending HTML\"", await platformView.ExecuteScriptAsync("document.body.innerText"));
				});
			});
		}

		[Fact]
		public async Task ClearingSourceDuringInitializationCancelsPendingLoad()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				const string url = "https://example.test/obsolete";
				var webView = new WebViewStub();
				var handler = CreateHandler(webView);
				var platformView = (MauiWebView)handler.PlatformView;

				await AttachAndRun(webView, async _ =>
				{
					Assert.Null(platformView.CoreWebView2);
					var source = new AwaitableRequestSource(url);
					webView.Source = source;
					var initialized = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					var attemptedNavigation = false;
					platformView.CoreWebView2Initialized += (_, args) =>
					{
						if (args.Exception is not null)
						{
							initialized.TrySetException(args.Exception);
							return;
						}

						platformView.CoreWebView2.NavigationStarting += (_, navigation) =>
						{
							if (navigation.Uri == url)
							{
								attemptedNavigation = true;
								navigation.Cancel = true;
							}
						};

						webView.Source = null;
						handler.UpdateValue(nameof(IWebView.Source));
						initialized.TrySetResult();
					};

					handler.UpdateValue(nameof(IWebView.Source));
					await initialized.Task.WaitAsync(TimeSpan.FromSeconds(10));
					await source.LoadTask.WaitAsync(TimeSpan.FromSeconds(10));
					Assert.False(attemptedNavigation);
					Assert.Null(handler.RequestHeaders?.PendingScope);
				});
			});
		}

		sealed class AwaitableRequestSource(string url) : IWebViewSource
		{
			public Task LoadTask { get; private set; } = Task.CompletedTask;

			public void Load(IWebViewDelegate webViewDelegate) =>
				LoadTask = ((MauiWebView)webViewDelegate).LoadUrlAsync(url, new Dictionary<string, string> { ["X-Maui-Test"] = "value" });
		}

		[Fact(DisplayName = "Local sub-resource from appdir host loads")]
		public async Task LocalSubResourceFromAppDirLoads()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var webView = new WebViewStub();
				var handler = CreateHandler(webView);
				var platformView = (MauiWebView)handler.PlatformView;

				await AttachAndRun(webView, async (_) =>
				{
					await platformView.EnsureCoreWebView2Async();

					var navigated = new TaskCompletionSource();
					platformView.CoreWebView2.NavigationCompleted += (_, _) => navigated.TrySetResult();

					// The page references appdir-subresource-test.js relative to the appdir
					// host; the script sets document.title when it successfully loads.
					((IWebViewDelegate)platformView).LoadUrl("https://appdir/appdir-subresource-test.html");

					await navigated.Task.WaitAsync(TimeSpan.FromSeconds(10));

					var title = await platformView.CoreWebView2.ExecuteScriptAsync("document.title");

					// ExecuteScriptAsync returns a JSON-encoded string (quotes included).
					Assert.Equal("\"subresource-loaded\"", title);
				});
			});
		}

		[Fact(DisplayName = "Non-appdir navigation does not receive local mapping")]
		public async Task NonAppDirNavigationDoesNotReceiveLocalMapping()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var webView = new WebViewStub();
				var handler = CreateHandler(webView);
				var platformView = (MauiWebView)handler.PlatformView;

				await AttachAndRun(webView, async (_) =>
				{
					await platformView.EnsureCoreWebView2Async();

					// 1. Load a local appdir page so the mapping is applied and the
					//    sub-resource loads.
					var appDirNavigated = new TaskCompletionSource();
					platformView.CoreWebView2.NavigationCompleted += (_, _) => appDirNavigated.TrySetResult();

					((IWebViewDelegate)platformView).LoadUrl("https://appdir/appdir-subresource-test.html");
					await appDirNavigated.Task.WaitAsync(TimeSpan.FromSeconds(10));

					Assert.Equal(
						"\"subresource-loaded\"",
						await platformView.CoreWebView2.ExecuteScriptAsync("document.title"));

					// 2. Navigate to a non-appdir page that references the appdir
					//    sub-resource. Because the parsed host is not "appdir", the
					//    NavigationStarting handler clears the mapping, so the script
					//    must NOT load and must not override the title. A cache-busting
					//    query ensures the request is not served from the cache populated
					//    in step 1 - only a live mapping could serve it.
					var otherNavigated = new TaskCompletionSource();
					platformView.CoreWebView2.NavigationCompleted += (_, _) => otherNavigated.TrySetResult();

					platformView.NavigateToString(
						"<html><head><title>non-appdir</title>" +
						"<script src=\"https://appdir/appdir-subresource-test.js?nocache=1\"></script>" +
						"</head><body><p>non-appdir</p></body></html>");
					await otherNavigated.Task.WaitAsync(TimeSpan.FromSeconds(10));

					// The mapping was cleared, so the appdir sub-resource failed to load
					// and the title kept its original value.
					Assert.Equal(
						"\"non-appdir\"",
						await platformView.CoreWebView2.ExecuteScriptAsync("document.title"));
				});
			});
		}

		// Verifies that DOM sub-resource loading and same-origin script access to the
		// appdir host both keep working with the DenyCors mapping. LoadHtml uses
		// NavigateToString, which produces a document with an opaque/null origin, so a
		// script fetch() of an https://appdir/ resource from that document is a
		// cross-origin request and does not complete (DOM sub-resources like
		// <script src> still load - this is the difference the existing sub-resource
		// test does not cover). This asserts the current behavior: the fetch does not
		// succeed.
		[Fact(DisplayName = "LoadHtml script fetch of appdir resource does not succeed")]
		public async Task LoadHtmlScriptFetchOfAppDirResourceDoesNotSucceed()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var webView = new WebViewStub();
				var handler = CreateHandler(webView);
				var platformView = (MauiWebView)handler.PlatformView;

				await AttachAndRun(webView, async (_) =>
				{
					await platformView.EnsureCoreWebView2Async();

					var navigated = new TaskCompletionSource();
					platformView.CoreWebView2.NavigationCompleted += (_, _) => navigated.TrySetResult();

					// null baseUrl => the appdir folder mapping is applied; NavigateToString
					// gives the document a null origin, so the absolute appdir fetch below is
					// cross-origin.
					var html =
						"<script>" +
						"  fetch('https://appdir/appdir-subresource-test.js')" +
						"    .then(function (r) { return r.ok ? r.text() : Promise.reject('status'); })" +
						"    .then(function () { document.title = 'fetch-ok'; })" +
						"    .catch(function () { document.title = 'fetch-failed'; });" +
						"</script>";
					((IWebViewDelegate)platformView).LoadHtml(html, null);

					await navigated.Task.WaitAsync(TimeSpan.FromSeconds(10));

					var title = await WaitForTitleAsync(
						platformView,
						TimeSpan.FromSeconds(5),
						"\"fetch-ok\"", "\"fetch-failed\"");

					// With the DenyCors mapping, a cross-origin fetch from the null-origin
					// document does not complete. (If this ever returns "fetch-ok", the
					// mapping is effectively Allow for the LoadHtml path.)
					Assert.Equal("\"fetch-failed\"", title);
				});
			});
		}

		// Confirms that a script fetch/XHR is a sub-resource request and does NOT raise
		// NavigationStarting (which only fires for document/frame navigations). This
		// matters because it means NavigationStarting is not a place where a fetch can
		// be influenced - only the folder-mapping access mode or a WebResourceRequested
		// filter can. A real appdir page is loaded first (document origin IS
		// https://appdir) so the fetch is same-origin and completes, isolating "does
		// fetch navigate?" from "does fetch complete?".
		[Fact(DisplayName = "Script fetch does not raise NavigationStarting")]
		public async Task ScriptFetchDoesNotRaiseNavigationStarting()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var webView = new WebViewStub();
				var handler = CreateHandler(webView);
				var platformView = (MauiWebView)handler.PlatformView;

				await AttachAndRun(webView, async (_) =>
				{
					await platformView.EnsureCoreWebView2Async();

					var navigated = new TaskCompletionSource();
					platformView.CoreWebView2.NavigationCompleted += (_, _) => navigated.TrySetResult();
					((IWebViewDelegate)platformView).LoadUrl("https://appdir/appdir-subresource-test.html");
					await navigated.Task.WaitAsync(TimeSpan.FromSeconds(10));

					var navStartUris = new List<string>();
					void OnNavStarting(CoreWebView2 s, CoreWebView2NavigationStartingEventArgs e) =>
						navStartUris.Add(e.Uri);
					platformView.CoreWebView2.NavigationStarting += OnNavStarting;

					try
					{
						// Same-origin fetch (document origin is https://appdir), so it
						// completes; we only care whether it triggers a navigation.
						await platformView.CoreWebView2.ExecuteScriptAsync(
							"fetch('https://appdir/appdir-subresource-test.js').then(function (r) { return r.text(); });");

						// Give any (unexpected) navigation time to surface.
						await Task.Delay(1500);
					}
					finally
					{
						platformView.CoreWebView2.NavigationStarting -= OnNavStarting;
					}

					// A fetch is a sub-resource request, not a navigation - NavigationStarting
					// must not fire for it.
					Assert.DoesNotContain(
						navStartUris,
						u => u.Contains("appdir-subresource-test.js", StringComparison.OrdinalIgnoreCase));
				});
			});
		}

		// Positive check: with the DenyCors mapping, a same-origin fetch from a real
		// https://appdir/ page still completes normally. The page loads over the appdir
		// host (so its origin IS https://appdir) and fetches another appdir file.
		[Fact(DisplayName = "Same-origin fetch from an appdir page succeeds")]
		public async Task SameOriginFetchFromAppDirPageSucceeds()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var webView = new WebViewStub();
				var handler = CreateHandler(webView);
				var platformView = (MauiWebView)handler.PlatformView;

				await AttachAndRun(webView, async (_) =>
				{
					await platformView.EnsureCoreWebView2Async();

					var navigated = new TaskCompletionSource();
					platformView.CoreWebView2.NavigationCompleted += (_, _) => navigated.TrySetResult();
					((IWebViewDelegate)platformView).LoadUrl("https://appdir/appdir-fetch-test.html");
					await navigated.Task.WaitAsync(TimeSpan.FromSeconds(10));

					var title = await WaitForTitleAsync(
						platformView,
						TimeSpan.FromSeconds(5),
						"\"same-origin-ok\"", "\"same-origin-failed\"");

					// The document's origin IS https://appdir, so a same-origin fetch of
					// another appdir file still works under DenyCors.
					Assert.Equal("\"same-origin-ok\"", title);
				});
			});
		}

		// Confirms the intended asymmetry: a nested browsing context whose origin is not
		// https://appdir cannot read appdir files via fetch/XHR under DenyCors, even
		// though the same appdir files load fine as same-origin fetches and as DOM
		// sub-resources. The parent page (real appdir origin) embeds a data: URL iframe
		// (opaque origin), the iframe fetches an appdir file cross-origin and reports the
		// outcome back via postMessage.
		[Fact(DisplayName = "Cross-origin iframe fetch of an appdir resource is denied")]
		public async Task CrossOriginIframeFetchOfAppDirResourceIsDenied()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var webView = new WebViewStub();
				var handler = CreateHandler(webView);
				var platformView = (MauiWebView)handler.PlatformView;

				await AttachAndRun(webView, async (_) =>
				{
					await platformView.EnsureCoreWebView2Async();

					const string parentUrl = "https://appdir/appdir-iframe-parent.html";
					var documentReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					ulong? navigationId = null;
					void OnNavigationStarting(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs args)
					{
						if (args.Uri == parentUrl)
							navigationId = args.NavigationId;
					}
					void OnDocumentReady(CoreWebView2 sender, CoreWebView2DOMContentLoadedEventArgs args)
					{
						if (args.NavigationId == navigationId)
							documentReady.TrySetResult();
					}

					platformView.CoreWebView2.NavigationStarting += OnNavigationStarting;
					platformView.CoreWebView2.DOMContentLoaded += OnDocumentReady;
					try
					{
						((IWebViewDelegate)platformView).LoadUrl(parentUrl);
						await documentReady.Task.WaitAsync(TimeSpan.FromSeconds(10));

						var title = await WaitForTitleAsync(
							platformView,
							TimeSpan.FromSeconds(8),
							"\"child:ok\"", "\"child:status\"", "\"child:denied\"");

						// The cross-origin (opaque-origin) iframe cannot read the appdir file
						// via fetch under DenyCors.
						Assert.Equal("\"child:denied\"", title);
					}
					finally
					{
						platformView.CoreWebView2.NavigationStarting -= OnNavigationStarting;
						platformView.CoreWebView2.DOMContentLoaded -= OnDocumentReady;
					}
				});
			});
		}

		// Polls document.title until it matches one of the expected JSON-encoded values or
		// the timeout elapses, then returns whatever the last observed value was.
		static async Task<string> WaitForTitleAsync(MauiWebView webView, TimeSpan timeout, params string[] until)
		{
			var deadline = DateTime.UtcNow + timeout;
			string title = null;
			while (DateTime.UtcNow < deadline)
			{
				title = await webView.CoreWebView2.ExecuteScriptAsync("document.title");
				foreach (var expected in until)
				{
					if (title == expected)
						return title;
				}
				await Task.Delay(200);
			}
			return title;
		}

		[Theory(DisplayName = "UrlSource Updates Correctly")]
		[InlineData("<h1>Old Source</h1><br>", "<p>New Source</p>\"")]
		[InlineData("<p>Old Source</p><br>", "<h1>New Source</h1>\"")]
		public async Task HtmlSourceUpdatesCorrectly(string oldSource, string newSource)
		{
			var pageLoadTimeout = TimeSpan.FromSeconds(2);

			await InvokeOnMainThreadAsync(async () =>
			{
				var webView = new WebViewStub()
				{
					Width = 100,
					Height = 100,
					Source = new HtmlWebViewSourceStub { Html = oldSource }
				};

				var handler = CreateHandler(webView);

				// Setup the view to be displayed/parented and run our tests on it
				await AttachAndRun(webView, async (handler) =>
				{
					// Wait for the page to load
					var tcsLoaded = new TaskCompletionSource<bool>();
					var ctsTimeout = new CancellationTokenSource(pageLoadTimeout);
					ctsTimeout.Token.Register(() => tcsLoaded.TrySetException(new TimeoutException($"Failed to load HTML")));

					webView.NavigatedDelegate = (evnt, url, result) =>
					{
						// Set success when we have a successful nav result
						if (result == WebNavigationResult.Success)
							tcsLoaded.TrySetResult(result == WebNavigationResult.Success);
					};

					// Load the new Source
					webView.Source = new HtmlWebViewSourceStub { Html = newSource };

					handler.UpdateValue(nameof(IWebView.Source));

					// If the new source is loaded without exceptions, the test has passed
					Assert.True(await tcsLoaded.Task);
				});
			});
		}

		[Fact(DisplayName = "Closing Window With WebView Doesnt Crash")]
		public async Task ClosingWindowWithWebViewDoesntCrash()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.Services.AddSingleton(typeof(UI.Xaml.Window), (services) => new UI.Xaml.Window());
			});

			var webView = new WebViewStub()
			{
				Source = new UrlWebViewSourceStub { Url = "https://dotnet.microsoft.com/" }
			};

			var handler = await CreateHandlerAsync(webView);

			await InvokeOnMainThreadAsync(async () =>
			{
				TaskCompletionSource navigationComplete = new TaskCompletionSource();
				handler.PlatformView.NavigationCompleted += (_, _) =>
				{
					navigationComplete?.SetResult();
				};

				await AttachAndRun(webView, async (handler) =>
				{
					await handler.PlatformView.OnLoadedAsync();
					await navigationComplete.Task;
					navigationComplete = null;
				});
			});
		}

		[Fact(DisplayName = "CanGoBack Is False After Navigating Back To The First Page (Issue #37534)")]
		public async Task CanGoBackIsFalseAfterReturningToFirstPage()
		{
			var pageLoadTimeout = TimeSpan.FromSeconds(5);

			await InvokeOnMainThreadAsync(async () =>
			{
				var webView = new WebViewStub()
				{
					Width = 100,
					Height = 100,
					Source = new HtmlWebViewSourceStub { Html = "<h1>Page 1</h1>" }
				};

				var handler = CreateHandler(webView);

				var platformView = handler.PlatformView;

				// Setup the view to be displayed/parented and run our tests on it
				await AttachAndRun(webView, async (handler) =>
				{
					async Task WaitForNavigationAsync(Action navigate)
					{
						var tcsNavigated = new TaskCompletionSource<bool>();
						using var ctsTimeout = new CancellationTokenSource(pageLoadTimeout);
						ctsTimeout.Token.Register(() => tcsNavigated.TrySetException(new TimeoutException("Failed to navigate")));

						webView.NavigatedDelegate = (evnt, url, result) =>
						{
							if (result == WebNavigationResult.Success)
								tcsNavigated.TrySetResult(true);
						};

						navigate();

						Assert.True(await tcsNavigated.Task);
					}

					// Wait for the first page to finish loading
					await WaitForNavigationAsync(() => { });

					// Navigate to a second page, creating back history
					await WaitForNavigationAsync(() =>
					{
						webView.Source = new HtmlWebViewSourceStub { Html = "<h1>Page 2</h1>" };
						handler.UpdateValue(nameof(IWebView.Source));
					});

					Assert.True(webView.CanGoBack, "CanGoBack should be true after navigating to a second page.");

					// Navigate back to the first page
					await WaitForNavigationAsync(() =>
					{
						handler.Invoke(nameof(IWebView.GoBack), null);
					});

					// Regression test for https://github.com/dotnet/maui/issues/37534:
					// CanGoBack should become false once there is no more back history left,
					// instead of remaining stale as true (which caused GoBack() to repeatedly
					// reload the same page instead of falling back to app-level navigation).
					Assert.False(webView.CanGoBack, "CanGoBack should be false once there is no more back history.");
				});
			});
		}

		WebView2 GetNativeWebView(WebViewHandler webViewHandler) =>
			webViewHandler.PlatformView;

		string GetNativeSource(WebViewHandler webViewHandler)
		{
			var plaformWebView = GetNativeWebView(webViewHandler);
			return plaformWebView.Source.AbsoluteUri;
		}
	}
}
