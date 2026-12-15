using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Foundation;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Platform;
using Microsoft.Maui.Storage;
using UIKit;
using WebKit;
using RectangleF = CoreGraphics.CGRect;

namespace Microsoft.Maui.Handlers
{
	public partial class HybridWebViewHandler : ViewHandler<IHybridWebView, WKWebView>
	{
		private const string ScriptMessageHandlerName = "webwindowinterop";
		SchemeHandler? _schemeHandler;
		IDisposable? _binaryLoadingObserver;

		protected override WKWebView CreatePlatformView()
		{
			var config = new WKWebViewConfiguration();

			// By default, setting inline media playback to allowed, including autoplay
			// and picture in picture, since these things MUST be set during the webview
			// creation, and have no effect if set afterwards.
			// A custom handler factory delegate could be set to disable these defaults
			// but if we do not set them here, they cannot be changed once the
			// handler's platform view is created, so erring on the side of wanting this
			// capability by default.
			if (OperatingSystem.IsMacCatalystVersionAtLeast(10) || OperatingSystem.IsIOSVersionAtLeast(10))
			{
				config.AllowsPictureInPictureMediaPlayback = true;
				config.AllowsInlineMediaPlayback = true;
				config.MediaTypesRequiringUserActionForPlayback = WKAudiovisualMediaTypes.None;
			}

			config.DefaultWebpagePreferences!.AllowsContentJavaScript = true;

			config.UserContentController.AddScriptMessageHandler(new WebViewScriptMessageHandler(this), ScriptMessageHandlerName);

			// iOS WKWebView doesn't allow handling 'http'/'https' schemes, so we use the fake 'app' scheme
			_schemeHandler = new SchemeHandler(this);
			config.SetUrlSchemeHandler(_schemeHandler, urlScheme: "app");

			// Invoke the WebViewInitializing event to allow custom configuration of the web view
			var initializingArgs = new WebViewInitializationStartedEventArgs(config);
			VirtualView?.WebViewInitializationStarted(initializingArgs);

			var webview = new MauiHybridWebView(this, RectangleF.Empty, config)
			{
				BackgroundColor = UIColor.Clear,
				AutosizesSubviews = true
			};

			if (DeveloperTools.Enabled)
			{
				// Legacy Developer Extras setting.
				config.Preferences.SetValueForKey(NSObject.FromObject(true)!, new NSString("developerExtrasEnabled"));

				if (OperatingSystem.IsIOSVersionAtLeast(16, 4) || OperatingSystem.IsMacCatalystVersionAtLeast(16, 6))
				{
					// Enable Developer Extras for iOS builds for 16.4+ and Mac Catalyst builds for 16.6 (macOS 13.5)+
					webview.SetValueForKey(NSObject.FromObject(true)!, new NSString("inspectable"));
				}
			}

			// Invoke the WebViewInitialized event to signal that the web view has been initialized
			var initializedArgs = new WebViewInitializationCompletedEventArgs(webview, config);
			VirtualView?.WebViewInitializationCompleted(initializedArgs);

			return webview;
		}

		internal static void EvaluateJavaScript(IHybridWebViewHandler handler, IHybridWebView hybridWebView, EvaluateJavaScriptAsyncRequest request)
		{
			handler.PlatformView.EvaluateJavaScript(request);
		}

		internal static void MapFlowDirection(IHybridWebViewHandler handler, IHybridWebView hybridWebView)
		{
			// Update the WKWebView itself so SemanticContentAttribute is set correctly
			handler.PlatformView?.UpdateFlowDirection(hybridWebView);

			// Also update the internal ScrollView so the scrollbar aligns with the flow direction
			var scrollView = handler.PlatformView?.ScrollView;
			if (scrollView == null)
				return;

			scrollView.UpdateFlowDirectionForScrollView(hybridWebView);
		}

		public static void MapSendRawMessage(IHybridWebViewHandler handler, IHybridWebView hybridWebView, object? arg)
		{
			if (arg is not HybridWebViewRawMessage hybridWebViewRawMessage || handler.PlatformView is not IHybridPlatformWebView hybridPlatformWebView)
			{
				return;
			}

			hybridPlatformWebView.SendRawMessage(hybridWebViewRawMessage.Message ?? "");
		}

		private void MessageReceived(string? source, string message)
		{
			if (!Uri.TryCreate(source, UriKind.Absolute, out var sourceUri) ||
				!AppOriginUri.IsBaseOf(sourceUri))
			{
				MauiContext?.CreateLogger<HybridWebViewHandler>()?.LogDebug("Ignoring web message from an unrecognized source.");
				return;
			}

			MessageReceived(message);
		}

		protected override void ConnectHandler(WKWebView platformView)
		{
			base.ConnectHandler(platformView);
			ConfigureBinaryNavigationObserver();

			using var nsUrl = new NSUrl(new Uri(AppOriginUri, "/").ToString());
			using var request = new NSUrlRequest(nsUrl);

			platformView.LoadRequest(request);
		}

		void ConfigureBinaryNavigationObserver()
		{
			if ((VirtualView as IHybridWebViewBinary)?.BinaryInvoker is null)
			{
				_binaryLoadingObserver?.Dispose();
				_binaryLoadingObserver = null;
				return;
			}
			if (_binaryLoadingObserver is not null || PlatformView is not { } platformView)
				return;
			_binaryLoadingObserver = KeyValueObservation.ObserveLoading(platformView, () =>
			{
				if (platformView.IsLoading)
				{
					ResetBinaryInvocation();
					_schemeHandler?.StopAll();
				}
			});
		}

		protected override void DisconnectHandler(WKWebView platformView)
		{
			_binaryLoadingObserver?.Dispose();
			_binaryLoadingObserver = null;
			ResetBinaryInvocation(disconnected: true);
			_schemeHandler?.StopAll();
			_schemeHandler = null;
			platformView.Configuration.UserContentController.RemoveScriptMessageHandler(ScriptMessageHandlerName);

			base.DisconnectHandler(platformView);
		}


		private sealed class WebViewScriptMessageHandler : NSObject, IWKScriptMessageHandler
		{
			private readonly WeakReference<HybridWebViewHandler?> _webViewHandler;

			public WebViewScriptMessageHandler(HybridWebViewHandler webViewHandler)
			{
				_webViewHandler = new(webViewHandler);
			}

			private HybridWebViewHandler? Handler => _webViewHandler is not null && _webViewHandler.TryGetTarget(out var h) ? h : null;

			public void DidReceiveScriptMessage(WKUserContentController userContentController, WKScriptMessage message)
			{
				ArgumentNullException.ThrowIfNull(message);
				Handler?.MessageReceived(message.FrameInfo.Request.Url?.AbsoluteString, ((NSString)message.Body).ToString());
			}
		}

		private class SchemeHandler : NSObject, IWKUrlSchemeHandler
		{
			private readonly WeakReference<HybridWebViewHandler?> _webViewHandler;
			// Pending managed responses own their lifetime. Native interceptors can complete
			// directly without notifying us, so sweep their unowned entries as the table grows.
			readonly Dictionary<nint, WeakReference<WebViewRequestLifetime>> _requests = new();
			int _pruneRequestsAt = 32;

			public SchemeHandler(HybridWebViewHandler webViewHandler)
			{
				_webViewHandler = new(webViewHandler);
			}

			private HybridWebViewHandler? Handler => _webViewHandler is not null && _webViewHandler.TryGetTarget(out var h) ? h : null;

			// The `async void` is intentional here, as this is an event handler that represents the start
			// of a request for some data from the webview. Once the task is complete, the `IWKUrlSchemeTask`
			// object is used to send the response back to the webview.
			[Export("webView:startURLSchemeTask:")]
			[SupportedOSPlatform("ios11.0")]
			public async void StartUrlSchemeTask(WKWebView webView, IWKUrlSchemeTask urlSchemeTask)
			{
				if (Handler is null || Handler is IViewHandler ivh && ivh.VirtualView is null)
				{
					return;
				}

				var url = urlSchemeTask.Request.Url.AbsoluteString;
				if (string.IsNullOrEmpty(url))
				{
					return;
				}

				var logger = Handler.MauiContext?.CreateLogger<HybridWebViewHandler>();
				var taskHandle = urlSchemeTask.Handle;
				var cancellation = IsBinaryRequest(new Uri(url)) ? new CancellationTokenSource() : null;
				var lifetime = new WebViewRequestLifetime(
					callback => webView.InvokeOnMainThread(callback),
					() =>
					{
						_requests.Remove(taskHandle);
						try
						{ cancellation?.Cancel(); }
						catch (AggregateException exception)
						{
							logger?.LogError(exception, "A binary scheme request cancellation callback failed.");
						}
						cancellation?.Dispose();
					});
				if (_requests.Count >= _pruneRequestsAt)
				{
					foreach (var pair in _requests)
						if (!pair.Value.TryGetTarget(out _))
							_requests.Remove(pair.Key);
					_pruneRequestsAt = Math.Max(32, _requests.Count * 2);
				}
				if (_requests.TryGetValue(taskHandle, out var previous) && previous.TryGetTarget(out var oldLifetime))
					oldLifetime.Stop();
				_requests[taskHandle] = new(lifetime);

				try
				{
					logger?.LogDebug("Intercepting request for {Url}.", url);

					// 1. First check if the app wants to modify or override the request.
					if (!IsBinaryRequest(new Uri(url)) &&
						WebRequestInterceptingWebView.TryInterceptResponseStream(Handler, webView, urlSchemeTask, url, logger, lifetime))
					{
						return;
					}

					// 2. If this is an app request, then assume the request is for a local resource.
					if (new Uri(url) is Uri uri && AppOriginUri.IsBaseOf(uri))
					{
						logger?.LogDebug("Request for {Url} will be handled by .NET MAUI.", url);

						// 2.a. Check if the request is for a local resource
						var (bytes, contentType, statusCode) = await GetResponseBytesAsync(url, urlSchemeTask.Request, logger, cancellation?.Token ?? default);
						using var responseBytes = bytes;

						// 2.b. Return the response header
						using var dic = new NSMutableDictionary<NSString, NSString>();
						if (contentType is not null)
						{
							dic[(NSString)"Content-Type"] = (NSString)contentType;
						}
						if (bytes?.Length > 0)
						{
							// Disable local caching which would otherwise prevent user scripts from executing correctly.
							dic[(NSString)"Cache-Control"] = (NSString)"no-cache, max-age=0, must-revalidate, no-store";
							dic[(NSString)"Content-Length"] = (NSString)bytes.Length.ToString(CultureInfo.InvariantCulture);
						}

						using var response = new NSHttpUrlResponse(urlSchemeTask.Request.Url, statusCode, "HTTP/1.1", dic);
						lifetime.Invoke(() => urlSchemeTask.DidReceiveResponse(response));

						// 2.c. Return the body
						if (bytes?.Length > 0)
						{
							lifetime.Invoke(() => urlSchemeTask.DidReceiveData(bytes));
						}

						// 2.d. Finish the task
						lifetime.Invoke(urlSchemeTask.DidFinish, complete: true);
					}

					// 3. If the request is not handled by the app nor is it a local source, then we let the WKWebView
					//    handle the request as it would normally do. This means that it will try to load the resource
					//    from the internet or from the local cache.

					logger?.LogDebug("Request for {Url} was not handled.", url);
					lifetime.Stop();
				}
				catch (Exception exception)
				{
					logger?.LogError(exception, "Failed to complete request for {Url}.", url);
					using var domain = new NSString("NSURLErrorDomain");
					using var error = new NSError(domain, -1);
					lifetime.Invoke(() => urlSchemeTask.DidFailWithError(error), complete: true);
				}
			}

			private async Task<(NSData? ResponseBytes, string? ContentType, int StatusCode)> GetResponseBytesAsync(string url, NSUrlRequest request, ILogger? logger, CancellationToken cancellationToken)
			{
				if (Handler is null)
				{
					return (null, ContentType: null, StatusCode: 404);
				}

				url = WebUtils.RemovePossibleQueryString(url);

				if (new Uri(url) is Uri uri && AppOriginUri.IsBaseOf(uri))
				{
					var relativePath = WebUtils.ResolveRelativePath(AppOriginUri, uri);
					if (relativePath is null)
					{
						logger?.LogDebug("Request for {Url} resolved to an invalid path.", url);
						return (null, ContentType: null, StatusCode: 404);
					}

					var bundleRootDir = Path.Combine(NSBundle.MainBundle.ResourcePath!, Handler.VirtualView.HybridRoot!);

					// 1.a. Try the special "_framework/hybridwebview.js" path
					if (relativePath == InvokeDotNetBinaryPath)
					{
						var headers = new List<KeyValuePair<string, string>>();
						if (request.Headers is { } nativeHeaders)
							foreach (var header in nativeHeaders)
								headers.Add(new KeyValuePair<string, string>(header.Key.ToString() ?? "", header.Value.ToString() ?? ""));
						// Empty NSData has a null pointer and cannot be exposed through AsStream.
						using var body = request.Body switch
						{
							{ Length: 0 } => Stream.Null,
							{ } data => data.AsStream(),
							_ => request.BodyStream is { } input ? new AppleBinaryBodyStream(input) : null
						};
						var bytes = await Handler.InvokeDotNetBinaryAsync(headers, request.HttpMethod,
							IsBinaryAppDocument(request.MainDocumentURL?.AbsoluteString) &&
							IsBinaryAppDocument(Handler.PlatformView?.Url?.AbsoluteString),
							fragmented: false, body, cancellationToken);
						return (NSData.FromArray(bytes), "application/octet-stream", 200);
					}

					if (relativePath == HybridWebViewDotJsPath)
					{
						logger?.LogDebug("Request for {Url} will return the hybrid web view script.", url);
						using var jsStream = Handler.GetHybridScriptStream();
						if (jsStream is not null)
						{
							return (NSData.FromStream(jsStream), ContentType: "application/javascript", StatusCode: 200);
						}
					}

					// 1.b. Try special InvokeDotNet path
					if (relativePath == InvokeDotNetPath)
					{
						logger?.LogDebug("Request for {Url} will be handled by the .NET method invoker.", url);

						// Only accept requests that have the expected headers
						if (!HasExpectedHeaders(request.Headers))
						{
							logger?.LogError("InvokeDotNet endpoint missing or invalid request header");
							return (null, null, StatusCode: 400);
						}

						// Only accept POST requests
						if (!string.Equals(request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase))
						{
							logger?.LogError("InvokeDotNet endpoint only accepts POST requests. Received: {Method}", request.HttpMethod);
							return (null, null, StatusCode: 405);
						}

						// Read the request body
						Stream requestBody;
						if (request.Body is NSData bodyData && bodyData.Length > 0)
						{
							requestBody = bodyData.AsStream();
						}
						else
						{
							logger?.LogError("InvokeDotNet request body is empty");
							return (null, null, StatusCode: 400);
						}

						// Invoke the method
						var contentBytes = await Handler.InvokeDotNetAsync(streamBody: requestBody);
						if (contentBytes is not null)
						{
							return (NSData.FromArray(contentBytes), "application/json", StatusCode: 200);
						}
					}

					string contentType;

					// 2. If nothing found yet, try to get static content from the asset path
					if (string.IsNullOrEmpty(relativePath))
					{
						relativePath = Handler.VirtualView.DefaultFile;
						contentType = "text/html";
					}
					else
					{
						if (!ContentTypeProvider.TryGetContentType(relativePath, out contentType!))
						{
							contentType = "text/plain";
							logger?.LogWarning("Could not determine content type for '{relativePath}'", relativePath);
						}
					}

					var assetPath = FileSystemUtils.Combine(bundleRootDir, relativePath!);
					if (assetPath is not null)
					{
						assetPath = FileSystemUtils.NormalizePath(assetPath);
					}

					if (assetPath is not null && File.Exists(assetPath))
					{
						// 2.a. If something was found, return the content
						logger?.LogDebug("Request for {Url} will return an app package file.", url);

						return (NSData.FromFile(assetPath), contentType, StatusCode: 200);
					}
				}

				// 2.b. Otherwise, return a 404
				logger?.LogDebug("Request for {Url} could not be fulfilled.", url);
				return (null, ContentType: null, StatusCode: 404);
			}

			[Export("webView:stopURLSchemeTask:")]
			public void StopUrlSchemeTask(WKWebView webView, IWKUrlSchemeTask urlSchemeTask)
			{
				if (_requests.Remove(urlSchemeTask.Handle, out var reference) && reference.TryGetTarget(out var lifetime))
					lifetime.Stop();
			}

			internal void StopAll()
			{
				var requests = new List<WebViewRequestLifetime>();
				foreach (var reference in _requests.Values)
					if (reference.TryGetTarget(out var lifetime))
						requests.Add(lifetime);
				_requests.Clear();
				foreach (var lifetime in requests)
					lifetime.Stop();
			}

			sealed class AppleBinaryBodyStream : Stream
			{
				readonly NSInputStream _input;
				internal AppleBinaryBodyStream(NSInputStream input)
				{
					_input = input;
					_input.Open();
				}

				public override int Read(byte[] buffer, int offset, int count)
				{
					var read = _input.Read(buffer, offset, (nuint)count);
					if (read < 0)
						throw new IOException("Could not read binary request body.");
					return checked((int)read);
				}

				protected override void Dispose(bool disposing)
				{
					if (disposing)
						_input.Close();
					base.Dispose(disposing);
				}

				public override bool CanRead => true;
				public override bool CanSeek => false;
				public override bool CanWrite => false;
				public override long Length => throw new NotSupportedException();
				public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
				public override void Flush() => throw new NotSupportedException();
				public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
				public override void SetLength(long value) => throw new NotSupportedException();
				public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
			}
		}
	}
}
