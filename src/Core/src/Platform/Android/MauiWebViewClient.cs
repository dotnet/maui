using System;
using System.Runtime.CompilerServices;
using Android.Graphics;
using Android.Webkit;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Platform
{
	public class MauiWebViewClient : WebViewClient
	{
		WebNavigationResult _navigationResult;
		WeakReference<WebViewHandler?> _handler;
		ConditionalWeakTable<WebView, LayoutNavigationApproval>? _layoutNavigationApprovals;
		string? _lastUrlNavigatedCancel;
		WebViewRequestHeaderScope? _startedHeaderScope;

		sealed record LayoutNavigationApproval(string Url, int NavigationVersion);

		public MauiWebViewClient(WebViewHandler handler)
		{
			_ = handler ?? throw new ArgumentNullException(nameof(handler));

			_handler = new WeakReference<WebViewHandler?>(handler);
			_navigationResult = WebNavigationResult.Success;
		}
		public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request)
		{
			var url = request?.Url?.ToString();
			if (!_handler.TryGetTarget(out var handler) || handler is null)
				return true;

			IElementHandler elementHandler = handler;
			if (elementHandler.PlatformView is not WebView platformView || !platformView.IsAlive())
				return true;

			var virtualView = elementHandler.VirtualView;
			var navigationVersion = handler.NavigationVersion;
			var sourceVersion = handler.SourceVersion;
			if (view is MauiWebView independent && independent.IsIndependentView(handler))
			{
				bool isMainFrame = request?.IsForMainFrame == true;
				if (isMainFrame)
					independent.ApproveIndependentNavigation(null);
				if (virtualView is not IWebView webView || string.IsNullOrWhiteSpace(url))
					return true;

				handler.SyncPlatformCookies(url);
				var independentLoadVersion = independent.IndependentLoadVersion;
				if (webView.Navigating(independent.IndependentNavigationEvent, url))
					return true;

				// A load the app started on this view from Navigating replaces this navigation.
				if (independent.IndependentLoadVersion != independentLoadVersion ||
					!ReferenceEquals(elementHandler.PlatformView, platformView) ||
					!ReferenceEquals(elementHandler.VirtualView, virtualView) ||
					!handler.IsCurrentSecondaryNavigation(webView, navigationVersion, sourceVersion) ||
					!independent.IsIndependentView(handler))
					return true;

				if (isMainFrame)
					independent.ApproveIndependentNavigation(url);
				return false;
			}

			if (view is MauiWebView && !ReferenceEquals(platformView, view))
				return true;

			// IsRedirect needs Android 7 (API 24). Before that, a redirect looks like a link and is not checked.
			var isMainFrameNavigation = request?.IsForMainFrame == true;
			var isRedirect = OperatingSystem.IsAndroidVersionAtLeast(24) && request?.IsRedirect == true;
			if (isMainFrameNavigation && view is not null && !ReferenceEquals(platformView, view))
				_layoutNavigationApprovals?.Remove(view);

			bool canceled = isMainFrameNavigation && view is MauiWebView attached
				? attached.IsNavigationCanceledWithLayoutPageDeferral(url, navigationVersion)
				: handler.NavigatingCanceled(url);
			if (canceled)
				return true;

			if (view is null || request is null || !request.IsForMainFrame)
				return false;

			if (!ReferenceEquals(elementHandler.PlatformView, platformView) || !ReferenceEquals(elementHandler.VirtualView, virtualView))
				return true;

			if (!ReferenceEquals(platformView, view))
			{
				if (virtualView is not IWebView secondaryView ||
					!handler.IsCurrentSecondaryNavigation(secondaryView, navigationVersion, sourceVersion))
					return true;

				// The primary layout load invalidated the shared Navigating marker. Preserve
				// the decision for this secondary view's page-start callback instead.
				if (navigationVersion != handler.NavigationVersion && url is not null)
					(_layoutNavigationApprovals ??= new()).AddOrUpdate(view, new(url, handler.NavigationVersion));
				return false;
			}

			if (navigationVersion != handler.NavigationVersion)
				return true;

			if (!isRedirect)
			{
				handler.RequestHeaders?.BeginOtherNavigation();
				return false;
			}

			// Android sends the headers of LoadUrl(url, headers) to the target of a redirect, also on another origin.
			// The redirect is dropped and its target loaded without them. Only GET: a 307 keeps the method and body,
			// LoadUrl cannot. Navigating was raised above for this URL and is not raised again by OnPageStarted.
			var requestHeaders = handler.RequestHeaders;
			requestHeaders?.OnAndroidRedirect(url);
			if (string.Equals(request.Method, "GET", StringComparison.OrdinalIgnoreCase) &&
				requestHeaders?.MustDropOnRedirect(url) == true)
			{
				view.LoadUrl(url!);
				return true;
			}

			return false;
		}

		public override void OnPageStarted(WebView? view, string? url, Bitmap? favicon)
		{
			RefreshViewWebViewScrollCapture.Reset(view);

			if (!_handler.TryGetTarget(out var handler) || handler is null)
				return;

			IElementHandler elementHandler = handler;
			if (elementHandler.VirtualView is not IWebView virtualView)
				return;

			if (elementHandler.PlatformView is not WebView attachedView || !attachedView.IsAlive())
				return;

			if (!ReferenceEquals(attachedView, view) && view is MauiWebView independent)
			{
				if (!independent.IsIndependentView(handler))
					return;

				var version = handler.NavigationVersion;
				var sourceVersion = handler.SourceVersion;
				if (!string.IsNullOrWhiteSpace(url))
					handler.SyncPlatformCookiesToVirtualView(url);

				bool canceled = !independent.TakeIndependentNavigationApproval(url) &&
					(string.IsNullOrWhiteSpace(url) || virtualView.Navigating(independent.IndependentNavigationEvent, url));
				if (!ReferenceEquals(elementHandler.PlatformView, attachedView) ||
					!ReferenceEquals(elementHandler.VirtualView, virtualView) ||
					!handler.IsCurrentSecondaryNavigation(virtualView, version, sourceVersion) ||
					!independent.IsIndependentView(handler))
					return;

				_navigationResult = canceled ? WebNavigationResult.Cancel : WebNavigationResult.Success;
				if (canceled)
					independent.StopLoading();
				else
					base.OnPageStarted(view, url, favicon);
				return;
			}

			if (!string.IsNullOrWhiteSpace(url))
			{
				handler.SyncPlatformCookiesToVirtualView(url);
			}

			var navigationVersion = handler.NavigationVersion;
			var isAttachedView = ReferenceEquals(attachedView, view);
			var startedHeaderScope = isAttachedView ? handler.RequestHeaders?.PendingScope : null;
			var cancel = false;
			bool approved = view is not null && !ReferenceEquals(attachedView, view) &&
				_layoutNavigationApprovals?.TryGetValue(view, out var approval) == true &&
				_layoutNavigationApprovals.Remove(view) && approval.NavigationVersion == navigationVersion &&
				string.Equals(approval.Url, url, StringComparison.Ordinal);

			if (!approved && !GetValidUrl(url).Equals(handler.UrlCanceled, StringComparison.OrdinalIgnoreCase))
				cancel = NavigatingCanceled(url);

			if (!ReferenceEquals(elementHandler.PlatformView, attachedView) ||
				!ReferenceEquals(elementHandler.VirtualView, virtualView) || handler.NavigationVersion != navigationVersion)
				return;

			if (ReferenceEquals(attachedView, view) && view is MauiWebView mauiWebView && !IsBlankNavigation(url))
				mauiWebView.EndLayoutPageDeferral();

			if (!approved)
				handler.UrlCanceled = null;

			if (cancel)
			{
				_navigationResult = WebNavigationResult.Cancel;
				view?.StopLoading();
			}
			else
			{
				if (isAttachedView)
					_startedHeaderScope = startedHeaderScope;

				_navigationResult = WebNavigationResult.Success;
				base.OnPageStarted(view, url, favicon);
			}
		}

		public override void OnPageCommitVisible(WebView? view, string? url)
		{
			// A custom client can start a replacement before forwarding this document's commit.
			if (view is not null && _handler.TryGetTarget(out var handler) && handler is not null &&
				ReferenceEquals(((IElementHandler)handler).PlatformView, view) &&
				handler.RequestHeaders?.OnAndroidPageCommitted(url, _startedHeaderScope) == true)
				_startedHeaderScope = null;

			base.OnPageCommitVisible(view, url);
		}

		public override void OnPageFinished(WebView? view, string? url)
		{
			if (!_handler.TryGetTarget(out var handler) || handler is null || string.IsNullOrWhiteSpace(url))
			{
				return;
			}

			IElementHandler elementHandler = handler;
			if (elementHandler.PlatformView is not WebView attachedView || !attachedView.IsAlive() ||
				elementHandler.VirtualView is not IWebView virtualView ||
				(!ReferenceEquals(attachedView, view) && view is MauiWebView secondary && !secondary.IsIndependentView(handler)))
				return;

			var version = handler.NavigationVersion;
			var cookieJar = virtualView.Cookies;
			bool navigate = _navigationResult != WebNavigationResult.Failure || !GetValidUrl(url).Equals(_lastUrlNavigatedCancel, StringComparison.OrdinalIgnoreCase);
			_lastUrlNavigatedCancel = _navigationResult == WebNavigationResult.Cancel ? url : null;

			var mauiWebView = view as MauiWebView;
			bool isLayoutLoad = mauiWebView?.IsLoadingForLayout == true;

			// Skip Navigated event for about:blank to prevent unwanted events when Source is null
			if (navigate && !IsBlankNavigation(url))
			{
				// Clear the synthetic about:blank entry (loaded for layout, see #32030) now that
				// the real URL is current. ClearHistory() removes all entries except the current
				// page, ensuring CanGoBack() is already false when Navigated fires (#35788).
				if (isLayoutLoad)
				{
					mauiWebView!.ClearHistory();
					mauiWebView!.IsLoadingForLayout = false;
					// Called BEFORE Navigated fires so user handlers observe CanGoBack=false immediately.
					handler.PlatformView?.UpdateCanGoBackForward(virtualView);
				}

				var navigationEvent = !ReferenceEquals(attachedView, view) && mauiWebView is not null
					? mauiWebView.IndependentNavigationEvent : handler.CurrentNavigationEvent;
				virtualView.Navigated(navigationEvent, GetValidUrl(url), _navigationResult);
			}
			else if (isLayoutLoad && (_navigationResult == WebNavigationResult.Failure || _navigationResult == WebNavigationResult.Cancel))
			{
				// Navigation failed or canceled — reset the layout flag so a subsequent successful load
				// does not incorrectly trigger ClearHistory() (#35788).
				mauiWebView!.IsLoadingForLayout = false;
			}

			if (ReferenceEquals(elementHandler.PlatformView, attachedView) &&
				ReferenceEquals(elementHandler.VirtualView, virtualView) && handler.NavigationVersion == version)
			{
				if (ReferenceEquals(attachedView, view) || ReferenceEquals(virtualView.Cookies, cookieJar))
					handler.SyncPlatformCookiesToVirtualView(url);
				if (ReferenceEquals(attachedView, view) || view is not MauiWebView)
					handler.PlatformView?.UpdateCanGoBackForward(virtualView);
			}

			// Only inject the scroll-capture observer when the WebView is hosted inside
			// a RefreshView – avoids unnecessary JS overhead for standalone WebViews.
			if (view is not null &&
				RefreshViewWebViewScrollCapture.IsAttached(view) &&
				RefreshViewWebViewScrollCapture.IsInsideMauiSwipeRefreshLayout(view))
			{
				RefreshViewWebViewScrollCapture.InjectObserver(view);
			}

			base.OnPageFinished(view, url);
		}

		public override void OnReceivedError(WebView? view, IWebResourceRequest? request, WebResourceError? error)
		{
			if (request != null && _handler.TryGetTarget(out var handler) && handler is not null &&
				(ReferenceEquals(((IElementHandler)handler).PlatformView, view)
					? request.Url?.ToString() == view?.Url
					: request.IsForMainFrame && (view is MauiWebView independent
						? independent.IsIndependentView(handler)
						: request.Url?.ToString() == view?.Url)))
			{
				(view as MauiWebView)?.ApproveIndependentNavigation(null);
				if (view is not null)
					_layoutNavigationApprovals?.Remove(view);
				_navigationResult = WebNavigationResult.Failure;

				if (error?.ErrorCode == ClientError.Timeout)
				{
					_navigationResult = WebNavigationResult.Timeout;
				}
			}

			base.OnReceivedError(view, request, error);
		}

		// The render process was observed to crash or killed by the system.
		[System.Runtime.Versioning.SupportedOSPlatform("android26.0")]
		public override bool OnRenderProcessGone(WebView? view, RenderProcessGoneDetail? detail)
		{
			if (_handler.TryGetTarget(out var handler))
			{
				handler.VirtualView.ProcessTerminated(new WebProcessTerminatedEventArgs(view, detail));
			}

			return base.OnRenderProcessGone(view, detail);
		}

		bool NavigatingCanceled(string? url, bool checkLegacyCookieHeader = false) =>
			!_handler.TryGetTarget(out var handler) || handler.NavigatingCanceled(url, isSourceLoad: false, checkLegacyCookieHeader);

		static bool IsBlankNavigation(string? url)
		{
			// Null/empty URLs are handled by the early return in OnPageFinished,
			// so we only need to check for the explicit "about:blank" URL
			if (string.IsNullOrWhiteSpace(url))
			{
				return false;
			}

			// Check if URL is about:blank (case insensitive)
			return string.Equals(url.Trim(), "about:blank", StringComparison.OrdinalIgnoreCase);
		}

		static string GetValidUrl(string? url)
		{
			if (string.IsNullOrEmpty(url))
			{
				return string.Empty;
			}

			return url;
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				Disconnect();
			}

			base.Dispose(disposing);
		}

		internal void Disconnect()
		{
			_handler.SetTarget(null);
			_layoutNavigationApprovals = null;
			_startedHeaderScope = null;
		}
	}
}