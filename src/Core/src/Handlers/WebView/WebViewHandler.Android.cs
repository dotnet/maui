using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using Android.Views;
using Android.Webkit;
using AndroidX.WebKit;
using Microsoft.Extensions.Logging;
using static Android.Views.ViewGroup;
using AWebView = Android.Webkit.WebView;

namespace Microsoft.Maui.Handlers
{
	public partial class WebViewHandler : ViewHandler<IWebView, AWebView>
	{
		internal const string AssetBaseUrl = "file:///android_asset/";

		bool _firstRun = true;
		WebViewCookieReconciler? _cookieReconciler;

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
			platformView.ReapplyAppCompatNightMode();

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
			_firstRun = true;
			base.SetVirtualView(view);
			// At this time all the mappers were already called
			_firstRun = false;
			ProcessSourceWhenReady(this, VirtualView);
		}

		protected override void DisconnectHandler(AWebView platformView)
		{
			_cookieReconciler = null;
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
			if (handler is WebViewHandler w)
				w.CurrentNavigationEvent = WebNavigationEvent.Refresh;

			handler.PlatformView.UpdateReload(webView);

			string? url = handler.PlatformView.Url?.ToString();

			if (url == null)
				return;

			if (handler is WebViewHandler platformHandler)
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

		protected internal bool NavigatingCanceled(string? url)
			=> NavigatingCanceled(url, isSourceLoad: false);

		internal bool NavigatingCanceled(string? url, bool isSourceLoad, bool checkLegacyCookieHeader = false)
		{
			if (VirtualView == null || string.IsNullOrWhiteSpace(url))
				return true;

			SyncPlatformCookies(url, isSourceLoad, checkLegacyCookieHeader);
			bool cancel = VirtualView.Navigating(CurrentNavigationEvent, url);

			// if the user disconnects from the handler we want to exit
			if (!PlatformView.IsAlive())
				return true;

			PlatformView?.UpdateCanGoBackForward(VirtualView);

			UrlCanceled = cancel ? null : url;

			return cancel;
		}

		static void ProcessSourceWhenReady(IWebViewHandler handler, IWebView webView)
		{
			//We want to load the source after making sure the mapper for settings was called already
			var platformHandler = handler as WebViewHandler;
			if (platformHandler == null || platformHandler._firstRun)
				return;

			IWebViewDelegate? webViewDelegate = handler.PlatformView as IWebViewDelegate;
			handler.PlatformView?.UpdateSource(webView, webViewDelegate);
		}

		internal void SyncPlatformCookiesToVirtualView(string url) => SyncPlatformCookies(url);

		void SyncPlatformCookies(string url, bool isSourceLoad = false, bool checkLegacyCookieHeader = false)
		{
			var uri = CreateUriForCookies(url);

			if (uri == null)
				return;

			var myCookieJar = VirtualView?.Cookies;

			if (myCookieJar == null)
				return;

			var cookieManager = CookieManager.Instance;

			if (cookieManager == null)
				return;

			cookieManager.SetAcceptCookie(true);
			var store = new AndroidCookieStore(this, cookieManager, uri.Scheme == Uri.UriSchemeHttps);
			List<Cookie>? nativeCookies = null;
			bool completeSnapshot = true;
			if (WebViewFeature.IsFeatureSupported(WebViewFeature.GetCookieInfo) &&
				CookieManagerCompat.GetCookieInfo(cookieManager, uri.AbsoluteUri) is { } headers)
			{
				nativeCookies = new();
				foreach (var header in headers)
				{
					if (WebViewCookieHeader.Parse(uri, header) is { } cookie)
					{
						nativeCookies.Add(cookie);
						continue;
					}
					completeSnapshot = false;
					store.LogRejectedCookie();
				}
			}

			// Before a native navigation, reseed only names absent from the legacy header.
			// A present name cannot identify the cookie's scope or be used for readback.
			string? legacyCookieHeader = nativeCookies is null && checkLegacyCookieHeader
				? cookieManager.GetCookie(uri.AbsoluteUri) ?? string.Empty
				: null;
			(_cookieReconciler ??= new()).Sync(myCookieJar, uri, nativeCookies, store, completeSnapshot, isSourceLoad, legacyCookieHeader);
		}

		readonly struct AndroidCookieStore(WebViewHandler handler, CookieManager manager, bool isHttps) : WebViewCookieReconciler.IStore
		{
			public void Write(Cookie cookie) => Set(cookie, delete: false);

			public string GetNativeDomain(CookieContainer container, Uri? uri, Cookie cookie) =>
				WebViewCookieHeader.GetNativeDomain(container, uri, cookie);

			public bool TryDelete(Cookie cookie)
			{
				Set(cookie, delete: true);
				if (!WebViewFeature.IsFeatureSupported(WebViewFeature.GetCookieInfo))
					return true;

				var uri = new UriBuilder(Uri.UriSchemeHttps, cookie.Domain.TrimStart('.')) { Path = cookie.Path }.Uri;
				if (CookieManagerCompat.GetCookieInfo(manager, uri.AbsoluteUri) is not { } headers)
					return false;

				foreach (var header in headers)
				{
					// A rejected record can only prevent confirmation if it might be the target.
					var pair = header.AsSpan();
					int separator = pair.IndexOf(';');
					if (separator >= 0)
						pair = pair[..separator];
					int equals = pair.IndexOf('=');
					if (equals < 0 || !pair[..equals].Trim().SequenceEqual(cookie.Name.AsSpan()))
						continue;

					if (WebViewCookieHeader.Parse(uri, header) is not { } remaining ||
						WebViewCookieReconciler.Matches(remaining, cookie, StringComparison.Ordinal))
						return false;
				}
				return true;
			}

			void Set(Cookie cookie, bool delete)
			{
				// A non-Secure replacement may still be overwriting a Secure cookie.
				var url = new UriBuilder(delete || cookie.Secure || isHttps ? Uri.UriSchemeHttps : Uri.UriSchemeHttp, cookie.Domain.TrimStart('.')).Uri.AbsoluteUri;
				var attributes = $"; Path={cookie.Path}";
				if (cookie.Domain.Length > 0 && cookie.Domain[0] == '.')
					attributes += $"; Domain={cookie.Domain}";
				if (cookie.Secure)
					attributes += "; Secure";
				if (cookie.HttpOnly)
					attributes += "; HttpOnly";
				if (delete)
					attributes += "; Max-Age=0";
				else if (cookie.Expires != DateTime.MinValue)
					attributes += "; Expires=" + cookie.Expires.ToUniversalTime().ToString("R", CultureInfo.InvariantCulture);

				manager.SetCookie(url, $"{cookie.Name}={(delete ? string.Empty : cookie.Value)}{attributes}");
			}

			public void LogRejectedCookie() =>
				handler.MauiContext?.CreateLogger<WebViewHandler>()?.LogWarning("A WebView cookie could not be imported into the managed cookie container.");
		}

		static Uri? CreateUriForCookies(string url)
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
