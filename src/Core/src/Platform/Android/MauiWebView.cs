using System;
using System.Collections.Generic;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Webkit;

namespace Microsoft.Maui.Platform
{
	public class MauiWebView : WebView, IWebViewDelegate, IWebViewRequestDelegate
	{
		public const string AssetBaseUrl = "file:///android_asset/";

		readonly WebViewHandler _handler;
		bool _hasSwipeViewParent;
		float _lastTouchY;
		volatile bool _detachPending;
		string? _approvedIndependentUrl;
		WebNavigationEvent? _independentNavigationEvent;
		int? _decidingNavigationVersion;
		int? _deferredLayoutNavigationVersion;
		// Advances on every load this view starts while it is not the handler's platform view. Such loads never
		// advance NavigationVersion, so this is what tells a secondary load it was replaced from its own Navigating.
		int _independentLoadVersion;

		internal bool DefersLayoutPage(IWebView webView) =>
			_decidingNavigationVersion == _handler.NavigationVersion ||
			(_deferredLayoutNavigationVersion == _handler.NavigationVersion &&
				webView is IWebViewSourceChangeState { QueuedSourceChanges: not null });

		internal void EndLayoutPageDeferral() => _deferredLayoutNavigationVersion = null;

		internal bool IsIndependentView(WebViewHandler handler) =>
			ReferenceEquals(_handler, handler) && ((IElementHandler)handler).PlatformView is WebView attachedView &&
			!ReferenceEquals(attachedView, this) && attachedView.IsAlive() && this.IsAlive();

		internal int IndependentLoadVersion => _independentLoadVersion;

		internal WebNavigationEvent IndependentNavigationEvent => _independentNavigationEvent ?? _handler.CurrentNavigationEvent;

		internal void ApproveIndependentNavigation(string? url) => _approvedIndependentUrl = url;

		internal bool TakeIndependentNavigationApproval(string? url)
		{
			var approvedUrl = _approvedIndependentUrl;
			_approvedIndependentUrl = null;
			return approvedUrl is not null && string.Equals(approvedUrl, url, StringComparison.Ordinal);
		}

		// Tracks whether about:blank was loaded synthetically for layout (null source).
		// MauiWebViewClient clears this entry from the native back stack once the real URL loads,
		// preventing CanGoBack() returning true unexpectedly. Fixes #35788.
		internal bool IsLoadingForLayout { get; set; }

		internal bool NeedsLayoutPage() => !CanGoBack() && !CanGoForward();

		public MauiWebView(WebViewHandler handler, Context context) : base(context)
		{
			_handler = handler ?? throw new ArgumentNullException(nameof(handler));

			// Pre-register the JS bridge BEFORE any page loads.
			// Android WebView only exposes addJavascriptInterface bindings for pages that
			// start loading AFTER the call is made.  If Attach is deferred to
			// OnAttachedToWindow, cold-start apps (e.g. the Sandbox) load their page before
			// the view enters the window hierarchy, so the bridge is invisible to JS.
			// Attach is idempotent, so later calls from OnAttachedToWindow are safe no-ops.
			RefreshViewWebViewScrollCapture.Attach(this);
		}

		protected override void OnSizeChanged(int width, int height, int oldWidth, int oldHeight)
		{
			base.OnSizeChanged(width, height, oldWidth, oldHeight);
		}

		protected override void OnAttachedToWindow()
		{
			_detachPending = false;

			base.OnAttachedToWindow();

			_hasSwipeViewParent = ((View)this).GetParentOfType<IMauiSwipeView>() is not null;

			if (RefreshViewWebViewScrollCapture.IsInsideMauiSwipeRefreshLayout(this))
			{
				RefreshViewWebViewScrollCapture.Attach(this);
				// If a page has already loaded before this WebView was placed inside a
				// RefreshView (late-attach), OnPageFinished already fired with IsAttached=false
				// and the observer was never injected. Re-inject it now so inner-scroll can
				// correctly prevent pull-to-refresh.
				if (!string.IsNullOrEmpty(Url))
				{
					RefreshViewWebViewScrollCapture.InjectObserver(this);
				}
			}
			else
			{
				// Not inside a RefreshView — remove the bridge that was pre-registered
				// in the constructor so it is not exposed to untrusted page content
				// loaded in standalone WebViews.
				RefreshViewWebViewScrollCapture.Detach(this);
			}
		}

		protected override void OnDetachedFromWindow()
		{
			if (RefreshViewWebViewScrollCapture.IsAttached(this))
			{
				_detachPending = true;
#pragma warning disable CA1422 // Validate platform compatibility
				new Handler(Looper.MainLooper!).Post(() =>
#pragma warning restore CA1422 // Validate platform compatibility
				{
					if (_detachPending)
					{
						_detachPending = false;
						RefreshViewWebViewScrollCapture.Detach(this);
					}
				});
			}

			base.OnDetachedFromWindow();
			_hasSwipeViewParent = false;
		}

		public override bool OnTouchEvent(MotionEvent? e)
		{
			if (e is null)
			{
				return false;
			}

			switch (e.Action)
			{
				case MotionEventActions.Down:
					_lastTouchY = e.GetY();
					if (!_hasSwipeViewParent && Parent is not null)
					{
						Parent.RequestDisallowInterceptTouchEvent(CanScrollVertically(-1) || CanScrollVertically(1));
					}
					break;

				case MotionEventActions.Move:
					// Do not request disallow intercept when inside a SwipeView — that would set
					// FLAG_DISALLOW_INTERCEPT on the SwipeView and prevent it from detecting
					// swipe gestures
					if (!_hasSwipeViewParent && Parent is not null)
					{
						float currentTouchY = e.GetY();
						float deltaY = currentTouchY - _lastTouchY;
						_lastTouchY = currentTouchY;

						if (deltaY != 0)
						{
							int scrollDirection = deltaY < 0 ? 1 : -1;
							Parent.RequestDisallowInterceptTouchEvent(CanScrollVertically(scrollDirection));
						}
					}
					break;

				case MotionEventActions.Up:
				case MotionEventActions.Cancel:
					Parent?.RequestDisallowInterceptTouchEvent(false);
					break;
			}

			return base.OnTouchEvent(e);
		}

		void IWebViewDelegate.LoadHtml(string? html, string? baseUrl)
		{
			_approvedIndependentUrl = null;
			if (ReferenceEquals(((IElementHandler)_handler).PlatformView, this))
			{
				var navigationVersion = _handler.BeginNavigation();
				_handler.CurrentNavigationEvent = WebNavigationEvent.NewPage;
				_handler.RequestHeaders?.BeginOtherNavigation();
				if (_decidingNavigationVersion is not null)
				{
					// Return the obsolete policy decision before asking Chromium to replace its load.
					Post(() =>
					{
						if (this.IsAlive() && ReferenceEquals(((IElementHandler)_handler).PlatformView, this) &&
							_handler.NavigationVersion == navigationVersion)
							LoadDataWithBaseURL(baseUrl ?? AssetBaseUrl, html ?? string.Empty, "text/html", "UTF-8", null);
					});
					return;
				}
			}
			else
			{
				_independentLoadVersion++;
				_independentNavigationEvent = WebNavigationEvent.NewPage;
			}

			LoadDataWithBaseURL(baseUrl ?? AssetBaseUrl, html ?? string.Empty, "text/html", "UTF-8", null);
		}

		void IWebViewDelegate.LoadUrl(string? url) => LoadUrlCore(url, null);

		void IWebViewRequestDelegate.LoadUrl(string? url, IReadOnlyDictionary<string, string>? headers) => LoadUrlCore(url, headers);

		void LoadUrlCore(string? url, IReadOnlyDictionary<string, string>? headers)
		{
			IElementHandler handler = _handler;
			var view = handler.VirtualView;
			var platformView = handler.PlatformView;
			var version = _handler.SourceVersion;
			if (!ReferenceEquals(platformView, this))
			{
				var independentNavigationVersion = _handler.NavigationVersion;
				var independentLoadVersion = ++_independentLoadVersion;
				_approvedIndependentUrl = null;
				if (headers is not { Count: > 0 } && view is IWebView nativeManagedView &&
					platformView is WebView attachedView && attachedView.IsAlive() && !string.IsNullOrWhiteSpace(url))
				{
					if (nativeManagedView.Cookies is not null && WebViewHandler.CreateUriForCookies(url) is { } uri &&
						(uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
						_handler.SyncPlatformCookies(url);

					if (!nativeManagedView.Navigating(IndependentNavigationEvent, url) &&
						_independentLoadVersion == independentLoadVersion &&
						ReferenceEquals(handler.PlatformView, attachedView) && ReferenceEquals(handler.VirtualView, view) &&
						_handler.IsCurrentSecondaryNavigation(nativeManagedView, independentNavigationVersion, version) &&
						attachedView.IsAlive() && this.IsAlive())
					{
						var requestUrl = ResolveUrl(url);
						_independentNavigationEvent = WebNavigationEvent.NewPage;
						ApproveIndependentNavigation(requestUrl);
						LoadUrl(requestUrl);
					}
				}

				return;
			}

			if (string.IsNullOrWhiteSpace(url))
				return;

			var navigationVersion = _handler.BeginNavigation();
			var headerSnapshot = headers is { Count: > 0 } ? new Dictionary<string, string>(headers) : null;
			bool canceled = headerSnapshot is null
				? IsNavigationCanceledWithLayoutPageDeferral(url, navigationVersion)
				: _handler.NavigatingCanceled(url);

			if (!ReferenceEquals(handler.PlatformView, this) || !ReferenceEquals(handler.VirtualView, view) ||
				_handler.NavigationVersion != navigationVersion)
				return;

			if (!canceled && (headerSnapshot is null || _handler.SourceVersion == version))
			{
				_handler.CurrentNavigationEvent = WebNavigationEvent.NewPage;
				var requestUrl = ResolveUrl(url);

				if (headerSnapshot is not null)
				{
					// Android itself sends the headers to the target of any redirect: MauiWebViewClient.ShouldOverrideUrlLoading
					// keeps them on the origin of url.
					_handler.GetOrCreateRequestHeaders().BeginRequest(requestUrl, headerSnapshot);
					LoadUrl(requestUrl, headerSnapshot);
				}
				else
				{
					_handler.RequestHeaders?.BeginOtherNavigation();
					LoadUrl(requestUrl);
				}
			}
		}

		internal bool IsNavigationCanceledWithLayoutPageDeferral(string? url, int navigationVersion)
		{
			IElementHandler handler = _handler;
			var view = handler.VirtualView;
			var sourceVersion = _handler.SourceVersion;
			var sourceChanges = view as IWebViewSourceChangeState;
			bool hadQueuedSourceChange = sourceChanges?.QueuedSourceChanges is { Count: > 0 };
			var previousVersion = _decidingNavigationVersion;
			_decidingNavigationVersion = navigationVersion;
			bool canceled;
			try
			{
				canceled = _handler.NavigatingCanceled(url);
			}
			finally
			{
				_decidingNavigationVersion = previousVersion;
			}

			if (ReferenceEquals(handler.PlatformView, this) && ReferenceEquals(handler.VirtualView, view) &&
				_handler.NavigationVersion == navigationVersion)
			{
				if (canceled && _handler.SourceVersion != sourceVersion && view is IWebView { Source: null } && NeedsLayoutPage())
				{
					EndLayoutPageDeferral();
					_handler.UpdateValue(nameof(IWebView.Source));
				}
				else if (!canceled && !hadQueuedSourceChange && sourceChanges?.QueuedSourceChanges is { ClearsSource: true })
					_deferredLayoutNavigationVersion = navigationVersion;
			}

			return canceled;
		}

		static string ResolveUrl(string? url) =>
			url is not null && !url.StartsWith("/", StringComparison.InvariantCultureIgnoreCase) &&
			!Uri.TryCreate(url, UriKind.Absolute, out _) ? AssetBaseUrl + url : url ?? string.Empty;

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				_approvedIndependentUrl = null;
				_detachPending = false;
				RefreshViewWebViewScrollCapture.Detach(this);
			}

			base.Dispose(disposing);
		}
	}
}