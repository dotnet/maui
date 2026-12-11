using System;
using Android.Graphics;
using Android.Webkit;

namespace Microsoft.Maui.Platform
{
	public class MauiWebViewClient : WebViewClient
	{
		WebNavigationResult _navigationResult;
		WeakReference<WebViewHandler?> _handler;
		string? _lastUrlNavigatedCancel;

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
			var virtualView = elementHandler.VirtualView;
			var navigationVersion = handler.NavigationVersion;
			if (handler.NavigatingCanceled(url))
				return true;

			if (view is null || request is null || !request.IsForMainFrame)
				return false;

			if (!ReferenceEquals(elementHandler.PlatformView, view) || !ReferenceEquals(elementHandler.VirtualView, virtualView) ||
				navigationVersion != handler.NavigationVersion)
				return true;

			// IsRedirect needs Android 7 (API 24). Before that, a redirect looks like a link and is not checked.
			var isRedirect = OperatingSystem.IsAndroidVersionAtLeast(24) && request.IsRedirect;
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
			if (elementHandler.VirtualView is not IWebView virtualView || !ReferenceEquals(elementHandler.PlatformView, view))
				return;

			// A new top-level document was committed, after any redirect.
			handler.RequestHeaders?.OnAndroidPageStarted(url);

			if (!string.IsNullOrWhiteSpace(url))
			{
				handler.SyncPlatformCookiesToVirtualView(url);
			}

			var navigationVersion = handler.NavigationVersion;
			var cancel = false;

			if (!GetValidUrl(url).Equals(handler.UrlCanceled, StringComparison.OrdinalIgnoreCase))
				cancel = NavigatingCanceled(url);

			if (!ReferenceEquals(elementHandler.PlatformView, view) ||
				!ReferenceEquals(elementHandler.VirtualView, virtualView) || handler.NavigationVersion != navigationVersion)
				return;

			handler.UrlCanceled = null;

			if (cancel)
			{
				_navigationResult = WebNavigationResult.Cancel;
				view?.StopLoading();
			}
			else
			{
				_navigationResult = WebNavigationResult.Success;
				base.OnPageStarted(view, url, favicon);
			}
		}

		public override void OnPageFinished(WebView? view, string? url)
		{
			if (!_handler.TryGetTarget(out var handler) || handler.VirtualView == null || string.IsNullOrWhiteSpace(url))
			{
				return;
			}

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
					handler?.PlatformView?.UpdateCanGoBackForward(handler.VirtualView);
				}

				handler!.VirtualView.Navigated(handler.CurrentNavigationEvent, GetValidUrl(url), _navigationResult);
			}
			else if (isLayoutLoad && (_navigationResult == WebNavigationResult.Failure || _navigationResult == WebNavigationResult.Cancel))
			{
				// Navigation failed or canceled — reset the layout flag so a subsequent successful load
				// does not incorrectly trigger ClearHistory() (#35788).
				mauiWebView!.IsLoadingForLayout = false;
			}

			handler.SyncPlatformCookiesToVirtualView(url);

			handler?.PlatformView?.UpdateCanGoBackForward(handler.VirtualView);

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
			if (request != null && _handler.TryGetTarget(out var handler) && request.Url?.ToString() == handler?.PlatformView.Url)
			{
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

		bool NavigatingCanceled(string? url) =>
			!_handler.TryGetTarget(out var handler) || handler.NavigatingCanceled(url);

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
		}
	}
}