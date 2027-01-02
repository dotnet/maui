using System;
using System.Collections.Generic;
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
		nint _lastCommittedHistoryItem;

		internal bool IsRaisingNavigating { get; private set; }

		public MauiWebViewNavigationDelegate(IWebViewHandler handler)
		{
			_ = handler ?? throw new ArgumentNullException(nameof(handler));
			_handler = new WeakReference<IWebViewHandler>(handler);
		}

		[Export("webView:didFinishNavigation:")]
		public virtual void DidFinishNavigation(WKWebView webView, WKNavigation navigation)
		{
			var handler = Handler;

			if (handler is null || !CanHandleNavigation(handler, webView))
				return;

			if (handler.PlatformView != webView)
			{
				if (webView.IsLoading || handler.PlatformView is not { } attachedView || handler.VirtualView is not { } view)
					return;

				var secondaryUrl = GetUrl(webView);
				var secondary = webView as MauiWKWebView;
				var owner = handler as WebViewHandler;
				var loadVersion = secondary?.LoadVersion;
				var sourceVersion = owner?.SourceVersion;
				var cookieJar = view.Cookies;
				view.Navigated(_lastEvent, secondaryUrl, WebNavigationResult.Success);
				if (owner is not null && OwnsNavigation() &&
					attachedView.Configuration.WebsiteDataStore.Handle == webView.Configuration.WebsiteDataStore.Handle)
					owner.ProcessNavigatedAsync(secondaryUrl, OwnsNavigation).FireAndForget();

				bool OwnsNavigation() => owner is not null && handler.IsConnected() && !webView.IsLoading &&
					(secondary is null || secondary.IsIndependentView(owner)) &&
					string.Equals(GetUrl(webView), secondaryUrl, StringComparison.Ordinal) &&
					ReferenceEquals(handler.PlatformView, attachedView) && ReferenceEquals(handler.VirtualView, view) &&
					ReferenceEquals(view.Cookies, cookieJar) && owner.SourceVersion == sourceVersion && secondary?.LoadVersion == loadVersion;
				return;
			}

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
				webViewHandler.ProcessNavigatedAsync(url).FireAndForget(webViewHandler);
			else
				platformView.UpdateCanGoBackForward(virtualView);
		}

		[Export("webView:didFailNavigation:withError:")]
		public virtual void DidFailNavigation(WKWebView webView, WKNavigation navigation, NSError error)
		{
			var handler = Handler;

			if (handler is null || !CanHandleNavigation(handler, webView))
				return;

			if (handler.PlatformView != webView)
			{
				handler.VirtualView?.Navigated(_lastEvent, GetUrl(webView), WebNavigationResult.Failure);
				return;
			}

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

			if (handler is null || !CanHandleNavigation(handler, webView))
				return;

			if (handler.PlatformView != webView)
			{
				handler.VirtualView?.Navigated(_lastEvent, GetUrl(webView), WebNavigationResult.Failure);
				return;
			}

			(webView as MauiWKWebView)?.TakeHeaderScope(navigation);

			// The request cancelled in DecidePolicy to remove leaked request headers: it was replaced, not failed.
			if (handler is WebViewHandler webViewHandler && webViewHandler.IsInterruptedByHeaderRetry(error))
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
			var mauiWebView = webView as MauiWKWebView;

			if (handler is null || !CanHandleNavigation(handler, webView))
			{
				decisionHandler.Invoke(WKNavigationActionPolicy.Cancel);
				return;
			}

			var platformView = handler.PlatformView;
			var virtualView = handler.VirtualView;

			if (platformView is null || virtualView is null)
			{
				decisionHandler.Invoke(WKNavigationActionPolicy.Cancel);
				return;
			}

			var request = navigationAction.Request;
			var lastUrl = request.Url?.ToString() ?? string.Empty;
			var webViewHandler = platformView == webView ? handler as WebViewHandler : null;
			// A Source still waiting for cookies has not replaced the action being decided.
			var issuedSourceVersion = mauiWebView?.IssuedSourceVersion;
			WebViewRequestHeaderScope? issuingScope = null;
			WebNavigationEvent? approvedEvent = null;
			var navigationType = navigationAction.NavigationType;
			if (navigationAction.TargetFrame?.MainFrame == true && webViewHandler is not null && mauiWebView is not null &&
				navigationType is WKNavigationType.Other or WKNavigationType.BackForward or WKNavigationType.Reload)
			{
				WKNavigation? navigation = null;
#if IOS || MACCATALYST
				if (OperatingSystem.IsIOSVersionAtLeast(27) || OperatingSystem.IsMacCatalystVersionAtLeast(27))
					navigation = navigationAction.MainFrameNavigation;
#endif
				if (navigation is not null || navigationType == WKNavigationType.Other)
					issuingScope = mauiWebView.GetHeaderPolicyScope(request, navigation, out approvedEvent);
			}

			// The request loaded again without leaked request headers, in place of the one cancelled below:
			// Navigating was already raised for this URL, so it is not raised a second time.
			if (navigationAction.TargetFrame?.MainFrame == true && webViewHandler?.TryConsumeHeaderRetry(request) == true)
			{
				ReloadingWithRequestHeaders = false;
				DecideRequestHeaders(webView, webViewHandler, virtualView, issuedSourceVersion, request, null, supersedesReload: false, decisionHandler);
				return;
			}

			var navEvent = WebNavigationEvent.NewPage;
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
					// Reload() of a page loaded with request headers loads its URL again (WebViewHandler.MapReload).
					navEvent = approvedEvent ?? (ReloadingWithRequestHeaders ? WebNavigationEvent.Refresh : WebNavigationEvent.NewPage);
					break;
			}

			if (approvedEvent is null)
				ReloadingWithRequestHeaders = false;

			_lastEvent = navEvent;

			bool cancel = approvedEvent is null && RaiseNavigating(virtualView, navEvent, lastUrl);
			if (!handler.IsConnected() || handler.PlatformView != platformView || handler.VirtualView != virtualView ||
				issuedSourceVersion != mauiWebView?.IssuedSourceVersion)
			{
				decisionHandler(WKNavigationActionPolicy.Cancel);
				return;
			}

			if (platformView == webView)
				platformView.UpdateCanGoBackForward(virtualView);

			void Decide()
			{
				// If navigation was not cancelled, load the request in the same WebView
				if (!cancel)
					LoadPolicyRequest(webView, request);

					// Always cancel the original navigation since we're handling it ourselves
					decisionHandler(WKNavigationActionPolicy.Cancel);
				}
				else
				{
					decisionHandler(cancel ? WKNavigationActionPolicy.Cancel : WKNavigationActionPolicy.Allow);
				}
			}
			else if (!cancel && navigationAction.TargetFrame.MainFrame && webViewHandler is not null)
			{
				// Accepting a refresh must not retire a newer refresh still waiting for cookies.
				DecideRequestHeaders(webView, webViewHandler, virtualView, issuedSourceVersion, request, issuingScope,
					supersedesReload: navigationType == WKNavigationType.BackForward || navEvent != WebNavigationEvent.Refresh,
					decisionHandler);
			}
			else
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

		internal bool ApproveReplacement(MauiWKWebView webView, NSUrlRequest request, WebNavigationEvent navigationEvent)
		{
			if (Handler is not { } handler || !handler.IsConnected() || handler.PlatformView != webView ||
				handler.VirtualView is not { } view)
				return false;

			var version = webView.NavigationVersion;
			return !RaiseNavigating(view, navigationEvent, request.Url?.ToString() ?? string.Empty) &&
				handler.IsConnected() && handler.PlatformView == webView && handler.VirtualView == view &&
				webView.NavigationVersion == version && webView.NavigationDelegate == this;
		}

		bool RaiseNavigating(IWebView view, WebNavigationEvent navigationEvent, string url)
		{
			var wasRaisingNavigating = IsRaisingNavigating;
			IsRaisingNavigating = true;
			try
			{
				return view.Navigating(navigationEvent, url);
			}
			finally
			{
				IsRaisingNavigating = wasRaisingNavigating;
			}
		}

		// Request headers on their way to another origin (a redirect, or the reload or back navigation of a redirected
		// page): the request is cancelled and loaded again without them. Otherwise the navigation is allowed.
		static void DecideRequestHeaders(WKWebView webView, WebViewHandler handler, IWebView virtualView, int? issuedSourceVersion,
			NSUrlRequest request, WebViewRequestHeaderScope? issuingScope, bool supersedesReload, Action<WKNavigationActionPolicy> decisionHandler)
		{
			if (handler.CheckLeakedRequestHeaders(request, issuingScope) is not { Cancel: true } check)
			{
				if (supersedesReload)
					(webView as MauiWKWebView)?.InvalidatePendingReload();
				decisionHandler(WKNavigationActionPolicy.Allow);
				return;
			}

			decisionHandler(WKNavigationActionPolicy.Cancel);
			if (check.Retry is { } clean && handler.IsConnected() && handler.PlatformView == webView &&
				handler.VirtualView == virtualView &&
				issuedSourceVersion == (webView as MauiWKWebView)?.IssuedSourceVersion)
			{
				if (supersedesReload)
					(webView as MauiWKWebView)?.InvalidatePendingReload();
				LoadPolicyRequest(webView, clean);
			}
		}

		static void LoadPolicyRequest(WKWebView webView, NSUrlRequest request)
		{
			if (webView is MauiWKWebView mauiWebView)
				mauiWebView.LoadPolicyRequest(request);
			else
				webView.LoadRequest(request);
		}

		/// <summary>Set by WebViewHandler.MapReload when it loads the current URL again with its request headers.</summary>
		internal bool ReloadingWithRequestHeaders { get; set; }

		[Export("webView:didStartProvisionalNavigation:")]
		void DidStartProvisionalNavigation(WKWebView webView, WKNavigation navigation)
		{
			if (webView is MauiWKWebView mauiWebView && Handler is { } handler && handler.IsConnected() && handler.PlatformView == webView)
				mauiWebView.OnProvisionalNavigationStarted(navigation);
		}

		// A new top-level document was committed, after any redirect: tells which page was loaded with request headers.
		[Export("webView:didCommitNavigation:")]
		void DidCommitNavigation(WKWebView webView, WKNavigation navigation)
		{
			if (Handler is WebViewHandler handler && handler.IsConnected() && handler.PlatformView == webView)
			{
				var url = webView.Url?.AbsoluteString;
				var scope = (webView as MauiWKWebView)?.TakeHeaderScope(navigation);
				if (handler.RequestHeaders is { } state && (scope is not null || state.HasAppleHistoryScopes))
				{
					// WebKit can revisit a history item after its scope leaves the recent-request cache.
					var history = webView.BackForwardList;
					var liveItems = new HashSet<nint>();
					if (history.CurrentItem is { } current)
					{
						var item = (nint)current.Handle;
						liveItems.Add(item);
						if (scope is not null)
							state.RememberAppleHistoryScope(item, url, scope);
						else if (item != _lastCommittedHistoryItem)
							scope = state.GetAppleHistoryScope(item, url);

						_lastCommittedHistoryItem = item;
					}
					else
						_lastCommittedHistoryItem = 0;
					foreach (var item in history.BackList)
						liveItems.Add((nint)item.Handle);
					foreach (var item in history.ForwardList)
						liveItems.Add((nint)item.Handle);
					state.PruneAppleHistoryScopes(liveItems);
				}

				handler.OnRequestHeadersCommitted(url, scope);
			}
		}

		// Implementing this turns off WebKit's own reload, which leaves HTML sources blank; UpdateReload restores them.
		[Export("webViewWebContentProcessDidTerminate:")]
		void ContentProcessDidTerminate(WKWebView webView)
		{
			var handler = Handler;

			if (handler is null || !handler.IsConnected() || handler.VirtualView is not IWebView virtualView)
				return;

			var mauiWebView = webView as MauiWKWebView;
			var webViewHandler = handler as WebViewHandler;
			var navigationVersion = mauiWebView?.NavigationVersion ?? webViewHandler?.SourceVersion;
			virtualView.ProcessTerminated(new WebProcessTerminatedEventArgs(webView));

			// A replacement Source can still be waiting for cookie sync when the event returns.
			if (!handler.IsConnected() || handler.VirtualView != virtualView || handler.PlatformView != webView ||
				navigationVersion != (mauiWebView?.NavigationVersion ?? webViewHandler?.SourceVersion))
				return;

			// Reload at most once per 30 seconds so a page that keeps crashing the process can't loop.
			var now = Environment.TickCount64;
			if (now - LastProcessTerminationReload < 30_000)
				return;

			LastProcessTerminationReload = now;

			// Restore an HTML source only while its document is shown; a page the user moved on to reloads itself.
			bool movedOnFromHtml = mauiWebView is { HtmlUrl: { } htmlUrl } &&
				webView.Url?.AbsoluteString?.Split('#')[0] is { } url && url != htmlUrl;
			if ((movedOnFromHtml || !WebViewExtensions.IsHtmlSource(virtualView.Source)) &&
				webViewHandler is not null && webViewHandler.ReloadWithRequestHeaders())
				return;

			if (movedOnFromHtml)
				webView.Reload();
			else
				webView.UpdateReload(virtualView);
		}

		static bool CanHandleNavigation(IWebViewHandler handler, WKWebView webView) =>
			handler.IsConnected() &&
			(handler.PlatformView == webView || (webView is MauiWKWebView mauiWebView
				? mauiWebView.IsIndependentView(handler)
				: handler.PlatformView is not null));

		static string GetUrl(WKWebView? webView) => webView?.Url?.AbsoluteUrl?.ToString() ?? string.Empty;

		string GetCurrentUrl() => GetUrl(Handler?.PlatformView);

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