using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Foundation;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using WebKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class WebViewHandlerTests
	{
		WKWebView GetNativeWebView(WebViewHandler webViewHandler) =>
			webViewHandler.PlatformView;

		string GetNativeSource(WebViewHandler webViewHandler) =>
			GetNativeWebView(webViewHandler).Url.AbsoluteString;

		[Theory]
		[InlineData("WebKitErrorDomain", 102, true)]
		[InlineData("NSURLErrorDomain", -999, true)]
		[InlineData("NSURLErrorDomain", 102, false)]
		[InlineData("WebKitErrorDomain", -999, false)]
		[InlineData("NSURLErrorDomain", -1009, false)]
		public async Task HeaderRetrySuppressesOnlyItsCancellationError(string domain, int code, bool suppressDuringRetry)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var failures = 0;
				var webView = new WebViewStub
				{
					NavigatedDelegate = (_, _, result) =>
					{
						if (result == WebNavigationResult.Failure)
							failures++;
					}
				};
				var handler = CreateHandler(webView);
				try
				{
					var platformView = handler.PlatformView;
					var navigationDelegate = Assert.IsType<MauiWebViewNavigationDelegate>(platformView.NavigationDelegate);
					using var errorDomain = new NSString(domain);
					using var error = new NSError(errorDomain, code);

					navigationDelegate.DidFailProvisionalNavigation(platformView, null, error);
					Assert.Equal(1, failures);

					var headers = new Dictionary<string, string> { ["X-Maui-Test"] = "test" };
					handler.GetOrCreateRequestHeaders().BeginAppleRequest("https://first.example/", headers);
					using var destination = new NSUrl("https://second.example/");
					using var request = MauiWKWebView.CreateRequest(destination, headers);
					var (cancel, retry) = handler.CheckLeakedRequestHeaders(request);
					using var clean = retry;
					Assert.True(cancel);
					Assert.NotNull(clean);

					navigationDelegate.DidFailProvisionalNavigation(platformView, null, error);
					Assert.Equal(suppressDuringRetry ? 1 : 2, failures);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task SecondaryViewReportsFailuresWithoutChangingPrimaryHeaderScope()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var results = new List<WebNavigationResult>();
				var webView = new WebViewStub
				{
					NavigatedDelegate = (_, _, result) => results.Add(result),
				};
				var handler = CreateHandler(webView);
				try
				{
					const string primaryUrl = "https://primary.example/";
					var headers = new Dictionary<string, string> { ["X-Maui-Test"] = "primary" };
					var state = handler.GetOrCreateRequestHeaders();
					var scope = state.BeginAppleRequest(primaryUrl, headers);
					state.OnCommitted(primaryUrl, scope);

					using var secondaryView = new MauiWKWebView(handler);
					var navigationDelegate = Assert.IsType<MauiWebViewNavigationDelegate>(secondaryView.NavigationDelegate);
					using var errorDomain = new NSString("NSURLErrorDomain");
					using var error = new NSError(errorDomain, -1009);
					navigationDelegate.DidFailProvisionalNavigation(secondaryView, null, error);
					navigationDelegate.DidFailNavigation(secondaryView, null, error);

					Assert.Equal(new[] { WebNavigationResult.Failure, WebNavigationResult.Failure }, results);
					Assert.Same(scope.Headers, state.GetReloadHeaders(primaryUrl));
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task ApplePolicyUsesTheIssuingNavigationWhileAnotherIsProvisional()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler(new WebViewStub { NavigatingDelegate = (_, _) => true });
				try
				{
					var platformView = Assert.IsType<MauiWKWebView>(handler.PlatformView);
					handler.GetOrCreateRequestHeaders();
					var headers = new Dictionary<string, string> { ["X-Maui-Test"] = "value" };
					using var firstUrl = new NSUrl("https://first.example/");
					using var firstRequest = MauiWKWebView.CreateRequest(firstUrl, headers);
					var first = Assert.IsType<WKNavigation>(platformView.LoadRequest(firstRequest));
					platformView.OnProvisionalNavigationStarted(first);

					using var replacementUrl = new NSUrl("https://second.example/");
					using var replacementRequest = MauiWKWebView.CreateRequest(replacementUrl, headers);
					var replacement = Assert.IsType<WKNavigation>(platformView.LoadRequest(replacementRequest));

					var replacementScope = platformView.GetHeaderPolicyScope(replacementRequest, replacement, out _);
					Assert.NotNull(replacementScope);
					Assert.True(replacementScope.IsAllowed(replacementUrl.AbsoluteString));
					var provisionalScope = platformView.GetHeaderPolicyScope(replacementRequest, first, out _);
					Assert.NotNull(provisionalScope);
					Assert.False(provisionalScope.IsAllowed(replacementUrl.AbsoluteString));
					var legacyScope = platformView.GetHeaderPolicyScope(replacementRequest, null, out _);
					if (OperatingSystem.IsIOSVersionAtLeast(27) || OperatingSystem.IsMacCatalystVersionAtLeast(27))
						Assert.Same(provisionalScope, legacyScope);
					else
					{
						Assert.Same(replacementScope, legacyScope);
						Assert.Null(platformView.GetHeaderPolicyScope(replacementRequest, null, out _));
					}
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Theory(DisplayName = "HtmlWebViewSource BaseUrl With A Scheme Is The Document Base URL")]
		[InlineData("https://example.com/")]
		[InlineData("https://example.com/content/")]
		public async Task HtmlSourceBaseUrlWithSchemeIsDocumentBaseUrl(string baseUrl)
		{
			var documentBaseUrl = await LoadHtmlAndGetDocumentBaseUrl(baseUrl);

			Assert.Equal(baseUrl, documentBaseUrl);
		}

		[Fact(DisplayName = "HtmlWebViewSource BaseUrl That Is A File Path Stays A File URL")]
		public async Task HtmlSourceBaseUrlFilePathStaysFileUrl()
		{
			var bundlePath = NSBundle.MainBundle.BundlePath;

			var documentBaseUrl = await LoadHtmlAndGetDocumentBaseUrl(bundlePath);

			Assert.Equal(new NSUrl(bundlePath, true).AbsoluteString, documentBaseUrl);
		}

		async Task<string> LoadHtmlAndGetDocumentBaseUrl(string baseUrl)
		{
			var pageLoadTimeout = TimeSpan.FromSeconds(30);
			string documentBaseUrl = null;

			await InvokeOnMainThreadAsync(async () =>
			{
				var webView = new WebViewStub()
				{
					Width = 100,
					Height = 100,
				};

				var handler = CreateHandler(webView);

				await AttachAndRun(webView, async (handler) =>
				{
					var tcsLoaded = new TaskCompletionSource<bool>();
					using var ctsTimeout = new CancellationTokenSource(pageLoadTimeout);
					ctsTimeout.Token.Register(() => tcsLoaded.TrySetException(new TimeoutException("Failed to load HTML")));

					webView.NavigatedDelegate = (evnt, url, result) =>
					{
						if (result == WebNavigationResult.Success)
							tcsLoaded.TrySetResult(true);
					};

					webView.Source = new HtmlWebViewSourceStub
					{
						Html = "<html><body><p>BaseUrl</p></body></html>",
						BaseUrl = baseUrl,
					};
					handler.UpdateValue(nameof(IWebView.Source));

					Assert.True(await tcsLoaded.Task, "HTML Source Failed to Load");

					var result = await handler.PlatformView.EvaluateJavaScriptAsync("document.baseURI");
					documentBaseUrl = result?.ToString();
				});
			});

			return documentBaseUrl;
		}
	}
}