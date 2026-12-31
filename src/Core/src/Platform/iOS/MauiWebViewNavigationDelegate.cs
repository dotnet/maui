using System;
using Foundation;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using WebKit;

namespace Microsoft.Maui.Platform
{
	// Use interface instead of base class here
	// https://developer.apple.com/documentation/webkit/wknavigationdelegate/1455641-webview?language=objc#discussion
	// The newer policy method is implemented in the base class
	// and the doc remarks state the older policy method is not called
	// if the newer one is implemented, but the new one is v13+
	// so we'd like to stick with the older one for now
	public class MauiWebViewNavigationDelegate : NSObject, IWKNavigationDelegate
	{
		readonly WeakReference<IWebViewHandler> _handler;
		WebNavigationEvent _lastEvent;

		public MauiWebViewNavigationDelegate(IWebViewHandler handler)
		{
			_ = handler ?? throw new ArgumentNullException(nameof(handler));
			_handler = new WeakReference<IWebViewHandler>(handler);
		}

		[Export("webView:didFinishNavigation:")]
		public virtual void DidFinishNavigation(WKWebView webView, WKNavigation navigation)
		{
			var handler = Handler;

			if (handler is null || !handler.IsConnected())
				return;

			var platformView = handler?.PlatformView;
			var virtualView = handler?.VirtualView;

			if (platformView is null || virtualView is null)
				return;

			platformView.UpdateCanGoBackForward(virtualView);

			if (webView.IsLoading)
				return;

			var url = GetCurrentUrl();

			virtualView.Navigated(_lastEvent, url, WebNavigationResult.Success);

			// ProcessNavigatedAsync calls UpdateCanGoBackForward
			if (handler is WebViewHandler webViewHandler)
				webViewHandler.ProcessNavigatedAsync(url).FireAndForget();
			else
				platformView.UpdateCanGoBackForward(virtualView);
		}

		[Export("webView:didFailNavigation:withError:")]
		public virtual void DidFailNavigation(WKWebView webView, WKNavigation navigation, NSError error)
		{
			var handler = Handler;

			if (handler is null || !handler.IsConnected())
				return;

			var platformView = handler?.PlatformView;
			var virtualView = handler?.VirtualView;

			if (platformView is null || virtualView is null)
				return;

			var url = GetCurrentUrl();

			virtualView.Navigated(_lastEvent, url, WebNavigationResult.Failure);

			platformView.UpdateCanGoBackForward(virtualView);
		}

		[Export("webView:didFailProvisionalNavigation:withError:")]
		public virtual void DidFailProvisionalNavigation(WKWebView webView, WKNavigation navigation, NSError error)
		{
			var handler = Handler;

			if (handler is null || !handler.IsConnected())
				return;

			var platformView = handler?.PlatformView;
			var virtualView = handler?.VirtualView;

			if (platformView is null || virtualView is null)
				return;

			var url = GetCurrentUrl();

			virtualView.Navigated(_lastEvent, url, WebNavigationResult.Failure);

			platformView.UpdateCanGoBackForward(virtualView);
		}

		// https://stackoverflow.com/questions/37509990/migrating-from-uiwebview-to-wkwebview
		[Export("webView:decidePolicyForNavigationAction:decisionHandler:")]
		public virtual void DecidePolicy(WKWebView webView, WKNavigationAction navigationAction, Action<WKNavigationActionPolicy> decisionHandler)
		{
			var handler = Handler;

			if (handler is null || !handler.IsConnected())
			{
				decisionHandler.Invoke(WKNavigationActionPolicy.Cancel);
				return;
			}

			var platformView = handler?.PlatformView;
			var virtualView = handler?.VirtualView;

			if (platformView is null || virtualView is null)
			{
				decisionHandler.Invoke(WKNavigationActionPolicy.Cancel);
				return;
			}

			var navEvent = WebNavigationEvent.NewPage;
			var navigationType = navigationAction.NavigationType;

			switch (navigationType)
			{
				case WKNavigationType.LinkActivated:
					navEvent = WebNavigationEvent.NewPage;
					break;
				case WKNavigationType.FormSubmitted:
					navEvent = WebNavigationEvent.NewPage;
					break;
				case WKNavigationType.BackForward:
					navEvent = CurrentNavigationEvent;
					break;
				case WKNavigationType.Reload:
					navEvent = WebNavigationEvent.Refresh;
					break;
				case WKNavigationType.FormResubmitted:
					navEvent = WebNavigationEvent.NewPage;
					break;
				case WKNavigationType.Other:
					navEvent = WebNavigationEvent.NewPage;
					break;
			}

			_lastEvent = navEvent;

			var request = navigationAction.Request;
			var lastUrl = request.Url?.ToString() ?? string.Empty;

			bool cancel = virtualView.Navigating(navEvent, lastUrl);
			platformView.UpdateCanGoBackForward(virtualView);

			void Decide()
			{
				// Handle target="_blank" links - when TargetFrame is null, the link is meant to open in a new window
				if (navigationAction.TargetFrame == null)
				{
					// If navigation was not cancelled, load the request in the same WebView
					if (!cancel)
						webView?.LoadRequest(navigationAction.Request);

					// Always cancel the original navigation since we're handling it ourselves
					decisionHandler(WKNavigationActionPolicy.Cancel);
				}
				else
				{
					decisionHandler(cancel ? WKNavigationActionPolicy.Cancel : WKNavigationActionPolicy.Allow);
				}
			}

			if (!cancel && handler is WebViewHandler webViewHandler && virtualView.Cookies is not null &&
				(navigationAction.TargetFrame?.MainFrame ?? true) &&
				request.Url?.Scheme is "http" or "https" && request.Url.AbsoluteString is { } requestUrl)
			{
				SyncCookiesThenDecide(webViewHandler, requestUrl, Decide);
				return;
			}

			Decide();
		}

		static async void SyncCookiesThenDecide(WebViewHandler handler, string url, Action decide)
		{
			try
			{
				await handler.SyncPlatformCookiesToVirtualViewAsync(url);
			}
			catch (Exception exc)
			{
				handler.MauiContext?.CreateLogger<WebViewHandler>()?.LogWarning(exc, "Failed to Sync Cookies");
			}

			decide();
		}

		// Implementing this turns off WebKit's own reload, which leaves HTML sources blank; UpdateReload restores them.
		[Export("webViewWebContentProcessDidTerminate:")]
		void ContentProcessDidTerminate(WKWebView webView)
		{
			var handler = Handler;

			if (handler is null || !handler.IsConnected() || handler.VirtualView is not IWebView virtualView)
				return;

			virtualView.ProcessTerminated(new WebProcessTerminatedEventArgs(webView));

			// The app's ProcessTerminated handler may have disconnected the handler or swapped its views.
			if (!handler.IsConnected() || handler.VirtualView != virtualView || handler.PlatformView != webView)
				return;

			// Reload at most once per 30 seconds so a page that keeps crashing the process can't loop.
			var now = Environment.TickCount64;
			if (now - LastProcessTerminationReload < 30_000)
				return;

			LastProcessTerminationReload = now;

			// Restore an HTML source only while its document is shown; a page the user moved on to reloads itself.
			if (webView is MauiWKWebView { HtmlUrl: { } htmlUrl } && webView.Url?.AbsoluteString?.Split('#')[0] is { } url && url != htmlUrl)
				webView.Reload();
			else
				webView.UpdateReload(virtualView);
		}

		string GetCurrentUrl()
		{
			return Handler?.PlatformView?.Url?.AbsoluteUrl?.ToString() ?? string.Empty;
		}

		internal WebNavigationEvent CurrentNavigationEvent
		{
			get;
			set;
		}

		internal long? LastProcessTerminationReload { get; set; }

		IWebViewHandler? Handler
		{
			get
			{
				if (_handler.TryGetTarget(out var handler))
				{
					return handler;
				}

				return null;
			}
		}
	}
}