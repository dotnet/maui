using System;
using System.Collections.Generic;
using System.IO;
using Android.Content;
using Android.Graphics;
using Android.Runtime;
using Android.Webkit;
using Java.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Maui;
using Microsoft.Maui.Platform;
using AWebView = Android.Webkit.WebView;

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
	internal class WebKitWebViewClient : WebViewClient
	{
		// Using an IP address means that WebView doesn't wait for any DNS resolution,
		// making it substantially faster. Note that this isn't real HTTP traffic, since
		// we intercept all the requests within this origin.
		private static readonly string AppOrigin = $"https://{BlazorWebView.AppHostAddress}/";

		private static readonly Uri AppOriginUri = new(AppOrigin);

		// Single startup script that:
		//  - Is idempotent (guarded by window.__BlazorStarting) so running it again in the same page is safe.
		//  - Sets up window.external.sendMessage/receiveMessage for the Blazor interop bridge.
		//  - Listens for the native 'capturePort' message that delivers the native WebMessagePort.
		//  - Calls Blazor.start() only after the native port is captured, ensuring window.external.sendMessage
		//    has a live port before Blazor sends any messages.
		//  - Calls Blazor.start() once the DOM is ready, without waiting for images and other content to load.
		//  - Sets window.__BlazorStarted after the Blazor.start() Promise resolves (used by test helpers as a readiness signal).
		//  - Logs startup failures without discarding the captured native port because Blazor may already be attached.
		//  - Dispatches native→JS messages (arriving on that port) directly to window.external.__callback.
		//  - Validates the origin of 'capturePort': only processes messages from the native PostWebMessage API
		//    (event.source === null), skipping messages from subframes or other JS contexts.
		private const string BlazorInitScript = """
			(function () {
				if (window.__BlazorStarting) { return 'false'; }
				window.__BlazorStarting = true;

				function waitFor(eventName) {
					return new Promise(function (resolve) {
						window.addEventListener(eventName, resolve, { once: true });
					});
				}

				// document.readyState does not tell whether DOMContentLoaded has already been dispatched.
				var domReady = performance.timing.domContentLoadedEventStart ? Promise.resolve() : waitFor('DOMContentLoaded');

				window.external = window.external || {};
				window.external.sendMessage = function (message) {
					if (window.__nativePort) {
						window.__nativePort.postMessage(message);
					}
				};
				window.external.receiveMessage = function (callback) {
					window.external.__callback = callback;
				};

				if (window.__BlazorMessageHandler) {
					window.removeEventListener('message', window.__BlazorMessageHandler, false);
				}

				window.__BlazorMessageHandler = function (event) {
					// Only process messages from the native PostWebMessage API.
					// Native messages have event.source === null; messages from subframes
					// or other JS contexts have event.source set to the sending window.
					if (event.source !== null) { return; }

					if (event.data === 'capturePort') {
						if (event.ports && event.ports[0] && !window.__nativePort) {
							window.__nativePort = event.ports[0];
							domReady.then(function () {
								// blazor.webview.js can still be loading, for example when its script tag is async.
								if (!window.Blazor && document.readyState !== 'complete') {
									return waitFor('load');
								}
							}).then(function () {
								return Blazor.start();
							}).then(function () {
								window.__BlazorStarted = true;
							}, function (err) {
								console.error('Blazor.start() failed:', err);
							});
						}
					}
				};

				window.addEventListener('message', window.__BlazorMessageHandler, false);

				return 'true';
			})();
			""";

		private const ActivityFlags AllowedIntentFlags =
			ActivityFlags.ExcludeStoppedPackages |
			ActivityFlags.ClearTop |
			ActivityFlags.SingleTop |
			ActivityFlags.NewTask |
			ActivityFlags.MultipleTask |
			ActivityFlags.NewDocument |
			ActivityFlags.RetainInRecents |
			ActivityFlags.LaunchAdjacent;

		private readonly BlazorWebViewHandler? _webViewHandler;
		// Android does not store WebResourceResponse instances returned from ShouldInterceptRequest in Chromium's
		// HTTP cache. Keep explicitly cacheable static responses in a bounded per-WebView cache instead.
		private readonly StaticContentResponseCache _staticContentResponseCache = new();

		public WebKitWebViewClient(BlazorWebViewHandler webViewHandler)
		{
			ArgumentNullException.ThrowIfNull(webViewHandler);
			_webViewHandler = webViewHandler;
		}

		protected WebKitWebViewClient(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
		{
			// This constructor is called whenever the .NET proxy was disposed, and it was recreated by Java. It also
			// happens when overridden methods are called between execution of this constructor and the one above.
			// because of these facts, we have to check all methods below for null field references and properties.
		}

		public override bool ShouldOverrideUrlLoading(AWebView? view, IWebResourceRequest? request)
			=> ShouldOverrideUrlLoadingCore(request) || base.ShouldOverrideUrlLoading(view, request);

		private bool ShouldOverrideUrlLoadingCore(IWebResourceRequest? request)
		{
			if (_webViewHandler is null || !Uri.TryCreate(request?.Url?.ToString(), UriKind.RelativeOrAbsolute, out var uri))
			{
				return false;
			}

			// This method never gets called for navigation to a new window ('_blank'),
			// so we know we can safely invoke the UrlLoading event.
			var callbackArgs = UrlLoadingEventArgs.CreateWithDefaultLoadingStrategy(uri, AppOriginUri);
			_webViewHandler.UrlLoading(callbackArgs);
			_webViewHandler.Logger.NavigationEvent(uri, callbackArgs.UrlLoadingStrategy);

			if (callbackArgs.UrlLoadingStrategy == UrlLoadingStrategy.OpenExternally)
			{
				_webViewHandler.Logger.LaunchExternalBrowser(uri);
				try
				{
					var intent = CreateIntentForExternalUri(uri);
					_webViewHandler.Context.StartActivity(intent);
				}
				catch (Java.Lang.Throwable ex) when (IsJavaException<URISyntaxException>(ex, "java.net.URISyntaxException"))
				{
					// This can occur if there is a problem with the URI formatting given its specified scheme.
					// Other platforms will silently ignore formatting issues, so we do the same here.
				}
				catch (Java.Lang.Throwable ex) when (IsJavaException<ActivityNotFoundException>(ex, "android.content.ActivityNotFoundException"))
				{
					// Do nothing if there is no activity to handle the intent. This is consistent with the
					// behavior on other platforms when a URL with an unknown scheme is clicked.
				}
				return true;
			}

			return callbackArgs.UrlLoadingStrategy != UrlLoadingStrategy.OpenInWebView;
		}

		// The runtime can surface a Java exception through a base wrapper type (for example
		// Java.Lang.RuntimeException for android.content.ActivityNotFoundException), so also match the Java class.
		private static bool IsJavaException<TException>(Java.Lang.Throwable exception, string javaClassName)
			where TException : Java.Lang.Throwable
			=> exception is TException || string.Equals(exception.Class?.Name, javaClassName, StringComparison.Ordinal);

		internal static Intent CreateIntentForExternalUri(Uri uri)
		{
			var intent = Intent.ParseUri(uri.OriginalString, IntentUriType.Scheme) ??
				throw new URISyntaxException(uri.OriginalString, "Unable to create an intent from the URI.");

			if (uri.Scheme.Equals("intent", StringComparison.OrdinalIgnoreCase) ||
				uri.Scheme.Equals("android-app", StringComparison.OrdinalIgnoreCase))
			{
				// Keep structured intent URIs implicit and limited to handlers that accept browser navigation.
				intent.AddCategory(Intent.CategoryBrowsable);
				intent.SetComponent(null);
				intent.Selector = null;
				var allowedFlags = AllowedIntentFlags;
				if (OperatingSystem.IsAndroidVersionAtLeast(28))
					allowedFlags |= ActivityFlags.MatchExternal;
				intent.SetFlags(intent.Flags & allowedFlags);
			}

			return intent;
		}

		public override WebResourceResponse? ShouldInterceptRequest(AWebView? view, IWebResourceRequest? request)
		{
			if (request is null)
			{
				throw new ArgumentNullException(nameof(request));
			}

			var requestUri = request?.Url?.ToString();

			var logger = _webViewHandler?.Logger;

			logger?.LogDebug("Intercepting request for {Url}.", requestUri);

			if (view is not null && request is not null && !string.IsNullOrEmpty(requestUri))
			{
				// 1. Check if the app wants to modify or override the request
				var response = WebRequestInterceptingWebView.TryInterceptResponseStream(_webViewHandler, view, request, requestUri, logger);
				if (response is not null)
				{
					return response;
				}

				// 2. Check if the request is for a Blazor resource
				response = GetResponse(request, requestUri, _webViewHandler?.Logger);
				if (response is not null)
				{
					return response;
				}
			}

			// 3. Otherwise, we let the request go through as is
			logger?.LogDebug("Request for {Url} was not handled.", requestUri);

			// Return null (what Android's default implementation returns) instead of calling base: this runs on a
			// WebView thread, and the handler can dispose this client on the UI thread while the request is in flight,
			// so calling into the disposed Java peer would throw ObjectDisposedException and crash the app.
			return null;
		}

		private WebResourceResponse? GetResponse(IWebResourceRequest request, string requestUri, ILogger? logger)
		{
			if (!Uri.TryCreate(requestUri, UriKind.Absolute, out var uri) || !AppOriginUri.IsBaseOf(uri))
			{
				return null;
			}

			StaticContentCacheRequestBehavior? cacheRequestBehavior = null;
			if (_staticContentResponseCache.TryGet(requestUri, out var cachedResponse))
			{
				cacheRequestBehavior = StaticContentResponseCachePolicy.GetRequestBehavior(request.Method, request.RequestHeaders);
				if (cacheRequestBehavior == StaticContentCacheRequestBehavior.Default)
				{
					var cachedRequestUri = QueryStringHelper.RemovePossibleQueryString(requestUri);
					logger?.HandlingWebRequest(cachedRequestUri);
					logger?.ResponseContentBeingSent(cachedRequestUri, cachedResponse.StatusCode);
					return CreateWebResourceResponse(cachedResponse);
				}

				if (cacheRequestBehavior == StaticContentCacheRequestBehavior.Refresh)
				{
					_staticContentResponseCache.Remove(requestUri);
				}
			}

			var allowFallbackOnHostPage = AppOriginUri.IsBaseOfPage(requestUri);
			var originalRequestUri = requestUri;
			requestUri = QueryStringHelper.RemovePossibleQueryString(requestUri);

			logger?.HandlingWebRequest(requestUri);

			// This runs on a WebView thread, so the handler can disconnect on the UI thread at any point below.
			var webviewManager = _webViewHandler?.WebviewManager;
			if (requestUri != null &&
				webviewManager != null &&
				webviewManager.TryGetResponseContentInternal(requestUri, allowFallbackOnHostPage, out var statusCode, out var statusMessage, out var content, out var headers))
			{
				var contentType = headers["Content-Type"];

				// Android WebView writes the mimeType argument as the Content-Type header and then appends every
				// entry of responseHeaders, so leaving Content-Type in the map sends it twice ("text/css, text/css").
				headers.Remove("Content-Type");

				// By default local caching is disabled so that user scripts are always re-executed. Applications can
				// opt specific resources into caching via BlazorWebView.StaticContentCacheControlProvider.
				// The original (unstripped) URI is passed so the provider can act on query strings (e.g. img.png?v=2).
				// See https://github.com/dotnet/maui/issues/8279
				// The typed VirtualView property throws once the handler has disconnected; use the nullable interface property.
				var blazorWebView = ((IViewHandler?)_webViewHandler)?.VirtualView as IBlazorWebView;
				var cacheControlOverride = StaticContentCacheControl.ResolveOverride(blazorWebView, originalRequestUri, contentType, logger);
				if (cacheControlOverride is not null)
				{
					headers["Cache-Control"] = cacheControlOverride;
				}

				logger?.ResponseContentBeingSent(requestUri, statusCode);

				if (statusCode == 200 &&
					headers.TryGetValue("Cache-Control", out var cacheControl) &&
					StaticContentResponseCachePolicy.TryGetCacheLifetime(cacheControl, out var cacheLifetime))
				{
					cacheRequestBehavior ??= StaticContentResponseCachePolicy.GetRequestBehavior(request.Method, request.RequestHeaders);
					if (cacheRequestBehavior != StaticContentCacheRequestBehavior.Disabled)
					{
						if (StaticContentResponseBuffer.TryBuffer(content, originalRequestUri, logger, out var cachedContent, out var responseContent))
						{
							var responseToCache = new StaticContentResponse(
								originalRequestUri,
								contentType,
								statusCode,
								statusMessage,
								headers,
								cachedContent,
								StaticContentResponseCachePolicy.GetExpiration(cacheLifetime));

							_staticContentResponseCache.Set(responseToCache);
						}

						return new WebResourceResponse(contentType, "UTF-8", statusCode, statusMessage, headers, responseContent);
					}
				}

				return new WebResourceResponse(contentType, "UTF-8", statusCode, statusMessage, headers, content);
			}
			else
			{
				logger?.ResponseContentNotFound(requestUri ?? string.Empty);
			}

			return null;
		}

		private static WebResourceResponse CreateWebResourceResponse(StaticContentResponse response)
			=> new(
				response.ContentType,
				"UTF-8",
				response.StatusCode,
				response.StatusMessage,
				new Dictionary<string, string>(response.Headers, StringComparer.OrdinalIgnoreCase),
				new MemoryStream(response.Content, writable: false));

		public override void OnPageStarted(AWebView? view, string? url, Bitmap? favicon)
		{
			base.OnPageStarted(view, url, favicon);

			// Sets up the connection to the page while the page loads, so that Blazor can start when the DOM is ready.
			RunBlazorStartupScripts(view, url);
		}

		public override void OnPageFinished(AWebView? view, string? url)
		{
			base.OnPageFinished(view, url);

			// Needed if the scripts ran in OnPageStarted before the WebView had switched to the new document, which
			// resets all the document state. Otherwise this does nothing.
			RunBlazorStartupScripts(view, url);

			_webViewHandler?.UpdateBackNavigationState();
		}

		public override void DoUpdateVisitedHistory(AWebView? view, string? url, bool isReload)
		{
			base.DoUpdateVisitedHistory(view, url, isReload);
			// Covers Blazor client-side (SPA) navigations that use pushState/replaceState.
			// DoUpdateVisitedHistory fires for pushState on all supported Android API levels (24+).
			// replaceState does not add a new history entry so CanGoBack() is unaffected by it.
			_webViewHandler?.UpdateBackNavigationState();
		}

		private void RunBlazorStartupScripts(AWebView? view, string? url)
		{
			if (view == null || url == null || !AppOriginUri.IsBaseOfPage(url))
			{
				return;
			}

			_webViewHandler?.Logger.RunningBlazorStartupScripts();

			view.EvaluateJavascript(BlazorInitScript, new JavaScriptValueCallback(result =>
			{
				// The init script returns 'true' if it performed first-time setup, or
				// 'false' if it was a no-op (it already ran in this page). Only create the
				// native MessageChannel when setup actually ran.
				if (result?.ToString() == "\"true\"")
				{
					_webViewHandler?.WebviewManager?.SetUpMessageChannel();
					_webViewHandler?.Logger.BlazorStartupScriptsSubmitted();
				}
			}));
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				_staticContentResponseCache.Clear();
			}

			base.Dispose(disposing);
		}

		private class JavaScriptValueCallback : Java.Lang.Object, IValueCallback
		{
			private readonly Action<Java.Lang.Object?> _callback;

			public JavaScriptValueCallback(Action<Java.Lang.Object?> callback)
			{
				ArgumentNullException.ThrowIfNull(callback);
				_callback = callback;
			}

			public void OnReceiveValue(Java.Lang.Object? value)
			{
				_callback(value);
			}
		}
	}
}
