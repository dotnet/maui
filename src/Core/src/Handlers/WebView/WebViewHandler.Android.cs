using System;
using System.Collections.Generic;
using System.Net;
using Android.Views;
using Android.Webkit;
using static Android.Views.ViewGroup;
using AWebView = Android.Webkit.WebView;

namespace Microsoft.Maui.Handlers
{
	public partial class WebViewHandler : ViewHandler<IWebView, AWebView>
	{
		internal const string AssetBaseUrl = "file:///android_asset/";

		bool _firstRun = true;
		readonly HashSet<string> _loadedCookies = new HashSet<string>();

		internal int SourceVersion { get; private set; }
		internal int NavigationVersion { get; private set; }

		internal WebNavigationEvent _eventState;

		protected internal string? UrlCanceled { get; set; }

		public override bool NeedsContainer => true;

		protected override void SetupContainer()
		{
			base.SetupContainer();
			// Native parent clipping rejects off-screen WebView drawing without an empty Skia clip.
			if (ContainerView is WrapperView wrapper)
				wrapper.SetClipChildren(true);
		}

		protected override void RemoveContainer()
		{
			// Disconnect clears the platform view before removing the container.
			WrapperView.RemoveContainer(((ViewHandler)this).PlatformView, Context, ContainerView, () => ContainerView = null);
		}

		MauiWebViewClient? _webViewClient;
		MauiWebChromeClient? _webChromeClient;

		protected override AWebView CreatePlatformView()
		{
			var platformView = new MauiWebView(this, Context!)
			{
				LayoutParameters = new LayoutParams(LayoutParams.MatchParent, LayoutParams.MatchParent)
			};

			platformView.Settings.JavaScriptEnabled = true;
			platformView.Settings.DomStorageEnabled = true;
			platformView.Settings.SetSupportMultipleWindows(true);

			if (OperatingSystem.IsAndroidVersionAtLeast(23) && Context?.ApplicationInfo?.Flags.HasFlag(global::Android.Content.PM.ApplicationInfoFlags.HardwareAccelerated) == false)
			{
				platformView.SetLayerType(global::Android.Views.LayerType.Software, null);
			}

			// Create web clients once and store references
			_webViewClient = new MauiWebViewClient(this);
			platformView.SetWebViewClient(_webViewClient);

			_webChromeClient = new MauiWebChromeClient(this);
			platformView.SetWebChromeClient(_webChromeClient);

			return platformView;
		}

		internal WebNavigationEvent CurrentNavigationEvent
		{
			get => _eventState;
			set => _eventState = value;
		}

		public override void SetVirtualView(IView view)
		{
			if (!ReferenceEquals(((IElementHandler)this).VirtualView, view) && ((IElementHandler)this).PlatformView is MauiWebView platformView)
				platformView.EndLayoutPageDeferral();

			_firstRun = true;
			base.SetVirtualView(view);
			// At this time all the mappers were already called
			_firstRun = false;
			ProcessSourceWhenReady(this, VirtualView);
		}

		protected override void DisconnectHandler(AWebView platformView)
		{
			ClearRequestHeaders();

			// WebView.WebViewClient / WebView.WebChromeClient getters are only available on API 26+.
			// On older API levels we fall back to the cached references we set in CreatePlatformView.
			global::Android.Webkit.WebViewClient? currentWebViewClient = null;
			WebChromeClient? currentWebChromeClient = null;

			if (OperatingSystem.IsAndroidVersionAtLeast(26))
			{
				currentWebViewClient = platformView.WebViewClient;
				currentWebChromeClient = platformView.WebChromeClient;
			}

			// Reset layout flag so a stale true value does not trigger ClearHistory()
			// if this handler is re-connected (e.g., Shell tab switch). (#35788)
			if (platformView is MauiWebView mauiWebView)
			{
				mauiWebView.IsLoadingForLayout = false;
				mauiWebView.EndLayoutPageDeferral();
			}

			platformView.SetWebViewClient(null!);
			platformView.SetWebChromeClient(null);
			platformView.StopLoading();
			ContainerView?.RemoveFromParent();
			HasContainer = false;

			if (platformView.Parent is ViewGroup parent)
				parent.RemoveView(platformView);
			platformView.RemoveAllViews();

			// Disconnect/dispose the clients that were actually active
			if (OperatingSystem.IsAndroidVersionAtLeast(26))
			{
				(currentWebViewClient as MauiWebViewClient)?.Disconnect();
				(currentWebChromeClient as MauiWebChromeClient)?.Disconnect();
			}

			// Also clean up originals if they were replaced by a custom handler
			if (!ReferenceEquals(currentWebViewClient, _webViewClient))
			{
				if (OperatingSystem.IsAndroidVersionAtLeast(26))
				{
					_webViewClient?.Disconnect();
				}

				_webViewClient?.Dispose();
			}

			if (!ReferenceEquals(currentWebChromeClient, _webChromeClient))
			{
				if (OperatingSystem.IsAndroidVersionAtLeast(26))
				{
					_webChromeClient?.Disconnect();
				}

				_webChromeClient?.Dispose();
			}

			(currentWebViewClient as IDisposable)?.Dispose();
			(currentWebChromeClient as IDisposable)?.Dispose();

			_webViewClient = null;
			_webChromeClient = null;

			base.DisconnectHandler(platformView);
			platformView.Destroy();
		}

		public static void MapSource(IWebViewHandler handler, IWebView webView)
		{
			if (handler is WebViewHandler webViewHandler)
				++webViewHandler.SourceVersion;

			ProcessSourceWhenReady(handler, webView);
		}

		public static void MapUserAgent(IWebViewHandler handler, IWebView webView)
		{
			handler.PlatformView.UpdateUserAgent(webView);
		}

		public static void MapWebViewSettings(IWebViewHandler handler, IWebView webView)
		{
			handler.PlatformView.UpdateSettings(webView, true, true);
		}

		public static void MapGoBack(IWebViewHandler handler, IWebView webView, object? arg)
		{
			if (handler.PlatformView.CanGoBack() && handler is WebViewHandler w)
				w.CurrentNavigationEvent = WebNavigationEvent.Back;

			handler.PlatformView.UpdateGoBack(webView);
		}

		public static void MapGoForward(IWebViewHandler handler, IWebView webView, object? arg)
		{
			if (handler.PlatformView.CanGoForward() && handler is WebViewHandler w)
				w.CurrentNavigationEvent = WebNavigationEvent.Forward;

			handler.PlatformView.UpdateGoForward(webView);
		}

		public static void MapReload(IWebViewHandler handler, IWebView webView, object? arg)
		{
			var platformView = handler.PlatformView;
			if (handler is WebViewHandler w)
				w.CurrentNavigationEvent = WebNavigationEvent.Refresh;

			if (handler is not WebViewHandler reloader || !reloader.ReloadWithRequestHeaders())
				platformView.UpdateReload(webView);

			if (handler is WebViewHandler platformHandler &&
				ReferenceEquals(((IElementHandler)platformHandler).PlatformView, platformView) &&
				ReferenceEquals(((IElementHandler)platformHandler).VirtualView, webView) &&
				platformView.IsAlive() && platformView.Url is { } url)
				platformHandler.SyncPlatformCookies(url);
		}

		public static void MapEval(IWebViewHandler handler, IWebView webView, object? arg)
		{
			if (arg is not string script)
				return;

			handler.PlatformView?.Eval(webView, script);
		}

		public static void MapEvaluateJavaScriptAsync(IWebViewHandler handler, IWebView webView, object? arg)
		{
			if (arg is EvaluateJavaScriptAsyncRequest request)
			{
				handler.PlatformView.EvaluateJavaScript(request);
			}
		}

		// Reload() of a page loaded with UrlWebViewSource.Headers, still on their origin: the request is sent again with
		// them. A native reload drops them after a redirect. Loading the current URL again replaces its history entry.
		bool ReloadWithRequestHeaders()
		{
			IElementHandler handler = this;
			var view = handler.VirtualView;
			if (handler.PlatformView is not AWebView platformView || platformView.Url is not { } url ||
				RequestHeaders is not { } state || state.GetReloadHeaders(url) is not { } headers)
				return false;

			var sourceVersion = SourceVersion;
			var navigationVersion = BeginNavigation();
			if (NavigatingCanceled(url) || SourceVersion != sourceVersion || NavigationVersion != navigationVersion ||
				!ReferenceEquals(handler.PlatformView, platformView) || !ReferenceEquals(handler.VirtualView, view) ||
				!platformView.IsAlive())
				return true;

			state.BeginRequest(url, headers);
			platformView.LoadUrl(url, new Dictionary<string, string>(headers));
			return true;
		}

		protected internal bool NavigatingCanceled(string? url)
		{
			IElementHandler handler = this;
			if (handler.VirtualView is not IWebView virtualView || string.IsNullOrWhiteSpace(url))
				return true;

			var platformView = handler.PlatformView as AWebView;
			var navigationVersion = NavigationVersion;
			SyncPlatformCookies(url);
			bool cancel = virtualView.Navigating(CurrentNavigationEvent, url);

			if (handler.PlatformView is not AWebView currentPlatformView || !currentPlatformView.IsAlive())
				return true;

			if (!OwnsNavigation())
				return cancel;

			platformView?.UpdateCanGoBackForward(virtualView);
			if (OwnsNavigation())
				UrlCanceled = cancel ? null : url;

			return cancel;

			bool OwnsNavigation() => ReferenceEquals(handler.PlatformView, platformView) &&
				ReferenceEquals(handler.VirtualView, virtualView) && NavigationVersion == navigationVersion;
		}

		internal int BeginNavigation() => ++NavigationVersion;

		internal bool IsCurrentSecondaryNavigation(IWebView view, int navigationVersion, int sourceVersion) =>
			NavigationVersion == navigationVersion ||
			// A single Source clear can start a synthetic layout page, not replace the secondary navigation.
			(view.Source is null && SourceVersion == sourceVersion + 1 &&
				NavigationVersion == navigationVersion + 1 &&
				((IElementHandler)this).PlatformView is MauiWebView { IsLoadingForLayout: true });

		static void ProcessSourceWhenReady(IWebViewHandler handler, IWebView webView)
		{
			//We want to load the source after making sure the mapper for settings was called already
			var platformHandler = handler as WebViewHandler;
			if (platformHandler == null || platformHandler._firstRun)
				return;

			var platformView = handler.PlatformView;
			// Clearing Source inside Navigating must not replace an otherwise accepted navigation.
			if (webView.Source is null && platformView is MauiWebView pendingView && pendingView.DefersLayoutPage(webView))
				return;

			var webViewDelegate = platformView as IWebViewDelegate;
			// A source can deliver no content, or a custom delegate can decline to load it.
			// The built-in delegate versions its own loads; only the layout page starts here.
			if (webView.Source is null &&
				platformView is MauiWebView mauiWebView && mauiWebView.NeedsLayoutPage())
			{
				platformHandler.BeginNavigation();
			}

			platformView?.UpdateSource(webView, webViewDelegate);
		}

		internal void SyncPlatformCookiesToVirtualView(string url)
		{
			var myCookieJar = VirtualView.Cookies;

			if (myCookieJar == null)
				return;

			var uri = CreateUriForCookies(url);

			if (uri == null)
				return;

			var cookies = myCookieJar.GetCookies(uri);
			var retrieveCurrentWebCookies = GetCookiesFromPlatformStore(url);

			if (retrieveCurrentWebCookies == null)
				return;

			foreach (Cookie cookie in cookies)
			{
				var platformCookie = retrieveCurrentWebCookies[cookie.Name];

				if (platformCookie == null)
					cookie.Expired = true;
				else
					cookie.Value = platformCookie.Value;
			}

			SyncPlatformCookies(url);
		}

		internal void SyncPlatformCookies(string url)
		{
			var uri = CreateUriForCookies(url);

			if (uri == null)
				return;

			var myCookieJar = VirtualView.Cookies;

			if (myCookieJar == null)
				return;

			InitialCookiePreloadIfNecessary(url);
			var cookies = myCookieJar.GetCookies(uri);

			if (cookies == null)
				return;

			var retrieveCurrentWebCookies = GetCookiesFromPlatformStore(url);

			if (retrieveCurrentWebCookies == null)
				return;

			var cookieManager = CookieManager.Instance;

			if (cookieManager == null)
				return;

			cookieManager.SetAcceptCookie(true);
			for (var i = 0; i < cookies.Count; i++)
			{
				var cookie = cookies[i];
				var cookieString = cookie.HttpOnly ? $"{cookie}; HttpOnly" : cookie.ToString();
				cookieManager.SetCookie(cookie.Domain, cookieString);
			}

			foreach (Cookie cookie in retrieveCurrentWebCookies)
			{
				if (cookies[cookie.Name] != null)
					continue;

				var cookieString = $"{cookie.Name}=; max-age=0;expires=Sun, 31 Dec 2017 00:00:00 UTC";
				cookieManager.SetCookie(cookie.Domain, cookieString);
			}
		}

		void InitialCookiePreloadIfNecessary(string url)
		{
			var myCookieJar = VirtualView.Cookies;

			if (myCookieJar == null)
				return;

			var uri = CreateUriForCookies(url);

			if (uri == null)
				return;

			if (!_loadedCookies.Add(uri.Host))
				return;

			var cookies = myCookieJar.GetCookies(uri);

			if (cookies != null)
			{
				var existingCookies = GetCookiesFromPlatformStore(url);

				if (existingCookies != null)
				{
					foreach (Cookie cookie in existingCookies)
					{
						if (cookies[cookie.Name] == null)
							myCookieJar.Add(cookie);
					}
				}
			}
		}

		static CookieCollection? GetCookiesFromPlatformStore(string url)
		{
			CookieContainer existingCookies = new CookieContainer();
			var cookieManager = CookieManager.Instance;

			if (cookieManager == null)
				return null;

			var currentCookies = cookieManager.GetCookie(url);

			var uri = CreateUriForCookies(url);

			if (uri == null)
				return null;

			if (currentCookies != null)
			{
				foreach (var cookie in currentCookies.Split(';'))
					existingCookies.SetCookies(uri, cookie);
			}

			return existingCookies.GetCookies(uri);
		}

		internal static Uri? CreateUriForCookies(string? url)
		{
			if (url == null)
				return null;

			Uri? uri;

			if (url.Length > 2000)
				url = url.Substring(0, 2000);

			if (Uri.TryCreate(url, UriKind.Absolute, out uri))
			{
				if (string.IsNullOrWhiteSpace(uri.Host))
					return null;

				return uri;
			}

			return null;
		}
	}
}
