using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Foundation;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using WebKit;

namespace Microsoft.Maui.Handlers
{
	public partial class WebViewHandler : ViewHandler<IWebView, WKWebView>
	{
		readonly HashSet<string> _loadedCookies = new HashSet<string>();
		(WeakReference<CookieContainer> Jar, string Host, List<NativeCookieEntry> Cookies)? _nativeCookiesBeforeNavigation;

		internal int SourceVersion { get; private set; }

		protected virtual float MinimumSize => 44f;

		WKUIDelegate? _delegate;

		protected override WKWebView CreatePlatformView() =>
			new MauiWKWebView(this);

		private protected override void OnDisconnecting()
		{
			if (PlatformView is MauiWKWebView view)
				view.DisconnectRequestLoads();
			ClearRequestHeaders();
			_lastCleanedUrl = null;
			_headerRetryUrl = null;
			_headerRetryInterruptPending = false;
			_nativeCookiesBeforeNavigation = null;
			base.OnDisconnecting();
		}

		public static void MapWKUIDelegate(IWebViewHandler handler, IWebView webView)
		{
			if (handler is WebViewHandler platformHandler)
			{
				handler.PlatformView.UIDelegate = platformHandler._delegate ??= new MauiWebViewUIDelegate(handler);
			}
		}

		static void MapBackground(IWebViewHandler handler, IWebView webView)
		{
			handler.PlatformView.Opaque = webView.Background is null;
			handler.PlatformView.UpdateBackground(webView);
		}

		public static void MapSource(IWebViewHandler handler, IWebView webView)
		{
			var webViewHandler = handler as WebViewHandler;
			var replacesNavigation = webView.Source is not null;
			var mauiWebView = handler.PlatformView as MauiWKWebView;
			var invalidatesLoad = replacesNavigation || mauiWebView?.HasPendingHeaderLoad == true;
			if (webViewHandler is not null && invalidatesLoad)
				++webViewHandler.SourceVersion;

			// A Source can produce no navigation. Let an actual delegate load supersede a pending plain URL.
			if (invalidatesLoad && mauiWebView is not { HasPendingUrlLoad: true, HasPendingHeaderLoad: false })
				mauiWebView?.InvalidatePendingLoad(replacesNavigation: false);
			IWebViewDelegate? webViewDelegate = handler.PlatformView as IWebViewDelegate;

			handler.PlatformView?.UpdateSource(webView, webViewDelegate);
		}

		public static void MapUserAgent(IWebViewHandler handler, IWebView webView)
		{
			handler.PlatformView?.UpdateUserAgent(webView);
		}

		public static void MapGoBack(IWebViewHandler handler, IWebView webView, object? arg)
		{
			if (handler.PlatformView is { CanGoBack: true } platformView)
			{
				(platformView as MauiWKWebView)?.InvalidatePendingReload();
				if (platformView.NavigationDelegate is MauiWebViewNavigationDelegate mauiDelegate)
					mauiDelegate.CurrentNavigationEvent = WebNavigationEvent.Back;

				if (TryNavigateWithHistoryScope(handler, webView, platformView, platformView.BackForwardList.BackItem))
					return;
			}

			handler.PlatformView?.UpdateGoBack(webView);
		}

		public static void MapGoForward(IWebViewHandler handler, IWebView webView, object? arg)
		{
			if (handler.PlatformView is { CanGoForward: true } platformView)
			{
				(platformView as MauiWKWebView)?.InvalidatePendingReload();
				if (platformView.NavigationDelegate is MauiWebViewNavigationDelegate mauiDelegate)
					mauiDelegate.CurrentNavigationEvent = WebNavigationEvent.Forward;

				if (TryNavigateWithHistoryScope(handler, webView, platformView, platformView.BackForwardList.ForwardItem))
					return;
			}

			handler.PlatformView?.UpdateGoForward(webView);
		}

		static bool TryNavigateWithHistoryScope(IWebViewHandler handler, IWebView view, WKWebView platformView, WKBackForwardListItem? item)
		{
			if (!MauiWKWebView.SupportsNavigationIdentity || platformView is not MauiWKWebView webView || item is null ||
				handler is not WebViewHandler platformHandler ||
				platformHandler.RequestHeaders?.GetAppleHistoryScope((nint)item.Handle, item.Url?.AbsoluteString) is not { } scope)
				return false;

			// Bind the scope to the actual history navigation, not to an arbitrary request for the same URL.
			webView.TrackNavigation(webView.GoTo(item), scope, fromSource: false);
			webView.UpdateCanGoBackForward(view);
			return true;
		}

		internal static void MapFlowDirection(IWebViewHandler handler, IWebView webView)
		{
			// Update the WKWebView itself so SemanticContentAttribute is set correctly
			handler.PlatformView?.UpdateFlowDirection(webView);

			// Also update the internal ScrollView so the scrollbar aligns with the flow direction
			var scrollView = handler.PlatformView?.ScrollView;
			if (scrollView == null)
				return;

			scrollView.UpdateFlowDirectionForScrollView(webView);
		}

		public static void MapReload(IWebViewHandler handler, IWebView webView, object? arg) =>
			ReloadAsync(handler, webView).FireAndForget(handler);

		internal static async Task ReloadAsync(IWebViewHandler handler, IWebView webView)
		{
			var platformHandler = handler as WebViewHandler;
			IElementHandler elementHandler = handler;
			if (platformHandler == null || elementHandler.PlatformView is not WKWebView platformView)
			{
				return;
			}

			var mauiWebView = platformView as MauiWKWebView;
			var url = mauiWebView?.CurrentUrl;
			// A native reload cannot replace the first URL load while it is still waiting for cookies.
			if (mauiWebView is not null && url is null && mauiWebView.HasPendingUrlLoad)
				return;

			var version = mauiWebView?.BeginReload() ?? 0;
			bool IsCurrentReload() =>
				ReferenceEquals(elementHandler.PlatformView, platformView) && ReferenceEquals(elementHandler.VirtualView, webView) &&
				(mauiWebView is null || mauiWebView.IsCurrentReload(version));

			try
			{
				if (url != null)
				{
					CookieContainer? cookieJar;
					bool cookiesSynced;
					do
					{
						cookieJar = webView.Cookies;
						cookiesSynced = await platformHandler.SyncPlatformCookiesAsync(url, IsCurrentReload);
						if (!IsCurrentReload())
							return;
					}
					while (!cookiesSynced || !ReferenceEquals(cookieJar, webView.Cookies));
				}
			}
			catch (Exception exc)
			{
				handler.MauiContext?.CreateLogger<WebViewHandler>()?.LogWarning(exc, "Syncing Existing Cookies Failed");
			}

			if (!IsCurrentReload())
				return;

			if (platformView.NavigationDelegate is MauiWebViewNavigationDelegate mauiDelegate)
				mauiDelegate.CurrentNavigationEvent = WebNavigationEvent.Refresh;

			if (!(platformView is IWebViewDelegate && WebViewExtensions.IsHtmlSource(webView.Source)) &&
				platformHandler.ReloadWithRequestHeaders())
				return;

			platformView.UpdateReload(webView);
		}

		public static void MapEval(IWebViewHandler handler, IWebView webView, object? arg)
		{
			if (arg is not string script)
				return;

			handler.PlatformView?.Eval(webView, script);
		}

		public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
		{
			var size = base.GetDesiredSize(widthConstraint, heightConstraint);

			var set = false;

			var width = size.Width;
			var height = size.Height;

			if (width == 0)
			{
				if (widthConstraint <= 0 || double.IsInfinity(widthConstraint))
				{
					width = MinimumSize;
					set = true;
				}
			}

			if (height == 0)
			{
				if (heightConstraint <= 0 || double.IsInfinity(heightConstraint))
				{
					height = MinimumSize;
					set = true;
				}
			}

			if (set)
				size = new Size(width, height);

			return size;
		}

		internal async Task ProcessNavigatedAsync(string url, Func<bool>? ownsSecondaryNavigation = null)
		{
			if (VirtualView == null)
				return;

			try
			{
				if (VirtualView.Cookies != null)
					await SyncPlatformCookiesToVirtualViewAsync(url, ownsSecondaryNavigation);
			}
			catch
			{
				MauiContext?.CreateLogger<WebViewHandler>()?.LogWarning("Failed to Sync Cookies");
			}

			if (ownsSecondaryNavigation is null)
				PlatformView?.UpdateCanGoBackForward(VirtualView);
		}

		// Reload() of a page loaded with request headers, still on their origin: the request is sent again with them,
		// so that Reload() behaves the same on every platform. Loading the current URL again replaces its history entry.
		internal bool ReloadWithRequestHeaders()
		{
			if (PlatformView is not MauiWKWebView webView || webView.Url is not { } nsUrl)
				return false;

			var url = nsUrl.AbsoluteString;
			if (RequestHeaders?.GetReloadHeaders(url) is not { } headers)
				return false;

			webView.LoadRequestWithHeaders(this, MauiWKWebView.CreateRequest(nsUrl, headers), headers, isReload: true);
			return true;
		}

		// URL last loaded again without leaked request headers: if WebKit still sends them, the load is stopped
		// instead of being retried forever.
		string? _lastCleanedUrl;

		/// <summary>
		/// What to do with a top-level request that carries request headers which must not go to its origin:
		/// <c>(true, request)</c> to cancel it and load <c>request</c> (the same request without them), <c>(true, null)</c>
		/// to only cancel it, <c>(false, null)</c> when it carries none. WebKit removes <c>Authorization</c> on a
		/// redirect to another origin, but keeps the other headers.
		/// </summary>
		internal (bool Cancel, NSUrlRequest? Retry) CheckLeakedRequestHeaders(NSUrlRequest request, WebViewRequestHeaderScope? issuingScope = null)
		{
			var url = request.Url?.AbsoluteString;
			if (RequestHeaders is not { } state || request.Headers is not { Count: > 0 } headers || request.Url is not { } nsUrl)
			{
				_lastCleanedUrl = null;
				return (false, null);
			}

			var pairs = new List<KeyValuePair<string, string>>();
			foreach (var header in headers)
			{
				if (header.Key.ToString() is not { } name)
				{
					MauiContext?.CreateLogger<WebViewHandler>()?.LogWarning("A native request header name could not be read: the load was stopped.");
					_lastCleanedUrl = null;
					return (true, null);
				}

				pairs.Add(new(name, header.Value?.ToString() ?? string.Empty));
			}

			var leaked = state.FindLeakedHeaders(url, pairs, issuingScope);
			if (leaked.Count == 0)
			{
				_lastCleanedUrl = null;
				return (false, null);
			}

			if (_lastCleanedUrl == url)
			{
				MauiContext?.CreateLogger<WebViewHandler>()?.LogWarning("Request headers could not be removed from the request for {Url}: the load was stopped.", url);
				_lastCleanedUrl = null;
				return (true, null);
			}

			// A new request, not a mutable copy: setting Headers on a copy merges them with the old ones.
			var clean = new NSMutableUrlRequest(nsUrl, request.CachePolicy, request.TimeoutInterval)
			{
				HttpMethod = request.HttpMethod,
				MainDocumentURL = request.MainDocumentURL,
			};
			if (request.Body is { } body)
				clean.Body = body;

			var kept = new NSMutableDictionary();
			foreach (var header in headers)
			{
				if (header.Key.ToString() is { } name &&
					!leaked.Contains(name, StringComparer.OrdinalIgnoreCase))
					kept[header.Key] = header.Value;
			}
			clean.Headers = kept;

			_lastCleanedUrl = url;
			_headerRetryUrl = clean.Url?.AbsoluteString;
			_headerRetryInterruptPending = true;
			return (true, clean);
		}

		// URL of the request loaded again without leaked headers, until DecidePolicy sees it: Navigating was already
		// raised for it.
		string? _headerRetryUrl;

		// The request cancelled for leaked headers can end in didFailProvisionalNavigation: that failure is ours.
		bool _headerRetryInterruptPending;

		/// <summary>Whether <paramref name="request"/> is the request loaded again without leaked headers.</summary>
		internal bool TryConsumeHeaderRetry(NSUrlRequest request)
		{
			if (_headerRetryUrl is not { } retryUrl)
				return false;

			_headerRetryUrl = null;
			return string.Equals(retryUrl, request.Url?.AbsoluteString, StringComparison.Ordinal);
		}

		/// <summary>Whether <paramref name="error"/> reports the request cancelled for leaked headers.</summary>
		internal bool IsInterruptedByHeaderRetry(NSError error)
		{
			if (!_headerRetryInterruptPending)
				return false;

			// WebKit reports a navigation cancelled by policy as "frame load interrupted" (102), and one replaced
			// by a new load as cancelled (-999).
			var interrupted =
				(error.Domain == "WebKitErrorDomain" && error.Code == 102) ||
				(error.Domain == "NSURLErrorDomain" && error.Code == -999);
			if (interrupted)
				_headerRetryInterruptPending = false;

			return interrupted;
		}

		/// <summary>A new top-level document was committed, after any redirect.</summary>
		internal void OnRequestHeadersCommitted(string? url, WebViewRequestHeaderScope? scope)
		{
			RequestHeaders?.OnCommitted(url, scope);
			_headerRetryInterruptPending = false;
		}

		internal async Task FirstLoadUrlAsync(string url)
		{
			try
			{
				var request = new NSUrlRequest(new NSUrl(CreateAbsoluteRequestUri(url).AbsoluteUri));

				if (HasCookiesToLoad(url) && !(OperatingSystem.IsIOSVersionAtLeast(11) || OperatingSystem.IsTvOSVersionAtLeast(11) || OperatingSystem.IsMacCatalyst()))
					return;

				await SyncPlatformCookiesAsync(url);
				PlatformView?.LoadRequest(request);
			}
			catch (UriFormatException)
			{
				// If we got a format exception trying to parse the URI, it might be because
				// someone is passing in a local bundled file page. If we can find a better way
				// to detect that scenario, we should use it; until then, we'll fall back to 
				// local file loading here and see if that works:
				if (!LoadFile(url))
				{
					MauiContext?.CreateLogger<WebViewHandler>()?.LogWarning($"Unable to Load Url {url}");
				}
			}
			catch (Exception)
			{
				MauiContext?.CreateLogger<WebViewHandler>()?.LogWarning($"Unable to Load Url {url}");
			}
		}

		internal bool HasCookiesToLoad(string url)
		{
			var uri = CreateUriForCookies(url);

			if (uri == null)
				return false;

			var myCookieJar = VirtualView.Cookies;

			if (myCookieJar == null)
				return false;

			var cookies = myCookieJar.GetCookies(uri);

			if (cookies == null)
				return false;

			return cookies.Count > 0;
		}

		internal async Task SyncPlatformCookiesToVirtualViewAsync(string url, Func<bool>? ownsNavigation = null)
		{
			if (string.IsNullOrWhiteSpace(url))
				return;

			IElementHandler handler = this;
			if (handler.PlatformView is not WKWebView platformView ||
				handler.VirtualView is not IWebView { Cookies: { } myCookieJar } virtualView)
				return;

			var uri = CreateUriForCookies(url);

			if (uri == null)
				return;

			var navigationVersion = CookieNavigationVersion(platformView);
			bool IsCurrentLoad() => OwnsCookieSync(platformView, virtualView, myCookieJar, navigationVersion) &&
				(ownsNavigation?.Invoke() ?? true);
			if (!IsCurrentLoad())
				return;
			var cookies = myCookieJar.GetCookies(uri);
			var retrieveCurrentWebCookies = await GetCookiesFromPlatformStore(platformView, uri.Host);
			if (!IsCurrentLoad())
				return;

			var previousCookies = _nativeCookiesBeforeNavigation is { } snapshot &&
				snapshot.Jar.TryGetTarget(out var previousJar) && ReferenceEquals(previousJar, myCookieJar) &&
				string.Equals(snapshot.Host, uri.Host, StringComparison.OrdinalIgnoreCase)
				? snapshot.Cookies : null;

			// A response can set a cookie for another path on the same host.
			var managedCookies = myCookieJar.GetAllCookies();
			foreach (var nscookie in retrieveCurrentWebCookies)
			{
				var cookie = FindManagedCookie(myCookieJar, managedCookies, nscookie, StringComparison.Ordinal);
				// Outbound sync did not publish managed cookies outside the request's path or scheme.
				// Only a native change should replace one of those managed values.
				if (!CookieAppliesToRequest(nscookie, uri) &&
					(previousCookies is not null ? CookieWasUnchanged(previousCookies, nscookie) : cookie is not null))
					continue;

				if (cookie is not null)
				{
					cookie.Value = nscookie.Cookie.Value;
					cookie.HttpOnly = nscookie.Cookie.IsHttpOnly;
					cookie.Secure = nscookie.Cookie.IsSecure;
					cookie.Expires = GetCookieExpiration(nscookie.Cookie);
					continue;
				}

				// CookieContainer cannot hold names that differ only by case. Keep its
				// existing spelling if that exact cookie still exists in WebKit.
				var alias = FindManagedCookie(myCookieJar, managedCookies, nscookie, StringComparison.OrdinalIgnoreCase);
				if (alias is null || FindNativeCookie(retrieveCurrentWebCookies, alias, GetNativeCookieDomain(myCookieJar, alias)) is null)
					ImportCookie(myCookieJar, uri, nscookie);
			}

			foreach (Cookie cookie in cookies)
			{
				if (FindNativeCookie(retrieveCurrentWebCookies, cookie, GetNativeCookieDomain(myCookieJar, cookie)) is null)
					cookie.Expired = true;
			}

			await SyncPlatformCookiesAsync(url, IsCurrentLoad);
		}

		// Native delegate loads advance NavigationVersion; a Source update can leave the same page in place.
		int CookieNavigationVersion(WKWebView platformView) =>
			platformView is MauiWKWebView mauiWebView ? mauiWebView.NavigationVersion : SourceVersion;

		bool OwnsCookieSync(WKWebView platformView, IWebView virtualView, CookieContainer cookieJar, int navigationVersion)
		{
			IElementHandler handler = this;
			return ReferenceEquals(handler.PlatformView, platformView) && ReferenceEquals(handler.VirtualView, virtualView) &&
				ReferenceEquals(virtualView.Cookies, cookieJar) && CookieNavigationVersion(platformView) == navigationVersion;
		}

		/// <returns>False if the load or cookie container changed before synchronization completed.</returns>
		internal async Task<bool> SyncPlatformCookiesAsync(string url, Func<bool>? isCurrentLoad = null)
		{
			var uri = CreateUriForCookies(url);

			if (uri == null)
				return true;

			IElementHandler handler = this;
			if (handler.PlatformView is not WKWebView platformView ||
				handler.VirtualView is not IWebView { Cookies: { } myCookieJar } virtualView)
				return true;

			var navigationVersion = CookieNavigationVersion(platformView);
			bool IsCurrentLoad() => OwnsCookieSync(platformView, virtualView, myCookieJar, navigationVersion) &&
				(isCurrentLoad?.Invoke() ?? true);

			if (!IsCurrentLoad())
				return false;

			var retrieveCurrentWebCookies = await GetCookiesFromPlatformStore(platformView, uri.Host);
			if (!IsCurrentLoad())
				return false;

			InitialCookiePreloadIfNecessary(myCookieJar, uri, retrieveCurrentWebCookies);
			var cookies = myCookieJar.GetCookies(uri);

			List<NSHttpCookie> deleteCookies = new List<NSHttpCookie>();
			foreach (var cookie in retrieveCurrentWebCookies)
			{
				// Do not delete a native name spelling that the managed jar cannot represent separately.
				if (!CookieAppliesToRequest(cookie, uri) ||
					FindManagedCookie(myCookieJar, cookies, cookie, StringComparison.OrdinalIgnoreCase) is not null)
					continue;

				deleteCookies.Add(cookie.Cookie);
			}

			List<Cookie> cookiesToSet = new List<Cookie>();
			foreach (Cookie cookie in cookies)
			{
				bool changeCookie = true;
				var domain = GetNativeCookieDomain(myCookieJar, cookie);

				// This code is used to only push updates to cookies that have changed.
				// This doesn't quite work on on iOS 10 if we have to delete any cookies.
				// I haven't found a way on iOS 10 to remove individual cookies. 
				// The trick we use on Android with writing a cookie that expires doesn't work
				// So on iOS10 if the user wants to remove any cookies we just delete 
				// the cookie for the entire domain inside of DeleteCookies and then rewrite
				// all the cookies
				if (OperatingSystem.IsIOSVersionAtLeast(11) || OperatingSystem.IsTvOSVersionAtLeast(11) || OperatingSystem.IsMacCatalyst() || deleteCookies.Count == 0)
				{
					if (FindNativeCookie(retrieveCurrentWebCookies, cookie, domain) is { } nsCookie &&
						nsCookie.Value == cookie.Value && nsCookie.IsSecure == cookie.Secure && nsCookie.IsHttpOnly == cookie.HttpOnly)
					{
						changeCookie = false;
					}
					cookies = container.GetCookies(uri);
				}

				if (changeCookie)
					cookiesToSet.Add(domain == cookie.Domain ? cookie : new Cookie(cookie.Name, cookie.Value, cookie.Path, domain)
					{
						Expires = cookie.Expires,
						Secure = cookie.Secure,
						HttpOnly = cookie.HttpOnly,
					});
			}

			await SetCookie(platformView, cookiesToSet, IsCurrentLoad);
			if (!IsCurrentLoad())
				return false;

			await DeleteCookies(platformView, deleteCookies, IsCurrentLoad);
			if (!IsCurrentLoad())
				return false;

			if (cookiesToSet.Count != 0 || deleteCookies.Count != 0)
				retrieveCurrentWebCookies = await GetCookiesFromPlatformStore(platformView, uri.Host);
			if (!IsCurrentLoad())
				return false;

			var jarReference = _nativeCookiesBeforeNavigation?.Jar ?? new WeakReference<CookieContainer>(myCookieJar);
			jarReference.SetTarget(myCookieJar);
			_nativeCookiesBeforeNavigation = (jarReference, uri.Host, retrieveCurrentWebCookies);
			return true;
		}

		void InitialCookiePreloadIfNecessary(CookieContainer myCookieJar, Uri uri, List<NativeCookieEntry> existingCookies)
		{
			// Pre ios 11 we sync cookies after navigated
			if (!(OperatingSystem.IsIOSVersionAtLeast(11) || OperatingSystem.IsTvOSVersionAtLeast(11) || OperatingSystem.IsMacCatalyst()))
				return;

			if (!_loadedCookies.Add(uri.Host))
				return;

			var cookies = myCookieJar.GetAllCookies();
			foreach (var nscookie in existingCookies)
			{
				if (FindManagedCookie(myCookieJar, cookies, nscookie, StringComparison.OrdinalIgnoreCase) is null)
					ImportCookie(myCookieJar, uri, nscookie);
			}
		}

		readonly record struct NativeCookieEntry(NSHttpCookie Cookie, string Name, string Domain, string Path);

		static Cookie? FindManagedCookie(CookieContainer jar, CookieCollection cookies, NativeCookieEntry nativeCookie, StringComparison nameComparison)
		{
			for (var i = 0; i < cookies.Count; i++)
			{
				var cookie = cookies[i];
				if (string.Equals(cookie.Name, nativeCookie.Name, nameComparison) &&
					string.Equals(cookie.Path, nativeCookie.Path, StringComparison.Ordinal) &&
					cookie.Domain.AsSpan().TrimStart('.').Equals(nativeCookie.Domain.AsSpan().TrimStart('.'), StringComparison.OrdinalIgnoreCase) &&
					string.Equals(GetNativeCookieDomain(jar, cookie), nativeCookie.Domain, StringComparison.OrdinalIgnoreCase))
					return cookie;
			}

			return null;
		}

		static NSHttpCookie? FindNativeCookie(List<NativeCookieEntry> cookies, Cookie managedCookie, string domain)
		{
			for (var i = 0; i < cookies.Count; i++)
			{
				var nativeCookie = cookies[i];
				if (string.Equals(managedCookie.Name, nativeCookie.Name, StringComparison.Ordinal) &&
					string.Equals(domain, nativeCookie.Domain, StringComparison.OrdinalIgnoreCase) &&
					string.Equals(managedCookie.Path, nativeCookie.Path, StringComparison.Ordinal))
					return nativeCookie.Cookie;
			}

			return null;
		}

		static string GetNativeCookieDomain(CookieContainer jar, Cookie cookie)
		{
			var domain = cookie.Domain;
			if (Uri.CheckHostName(domain) != UriHostNameType.Dns || domain[0] == '.')
				return domain;

			// Cookie.Domain retains its original spelling. The container's lookup is
			// what distinguishes an implicit host from an explicit domain without a dot.
			var port = -1;
			if (cookie.Port.AsSpan().Trim('"').Trim() is { IsEmpty: false } ports)
			{
				var separator = ports.IndexOfAny(',', ' ');
				var firstPort = separator < 0 ? ports : ports[..separator];
				if (int.TryParse(firstPort, out var parsedPort) && parsedPort is >= 0 and <= 65535)
					port = parsedPort;
			}

			var childUri = new UriBuilder(Uri.UriSchemeHttps, $"maui-cookie-scope.{domain}", port, cookie.Path.Trim('"')).Uri;
			var matches = jar.GetCookies(childUri);
			for (var i = 0; i < matches.Count; i++)
			{
				if (ReferenceEquals(matches[i], cookie))
					return $".{domain}";
			}

			return domain;
		}

		static DateTime GetCookieExpiration(NSHttpCookie cookie) =>
			cookie.ExpiresDate is { } expires ? (DateTime)expires : DateTime.MinValue;

		static bool CookieWasUnchanged(List<NativeCookieEntry> previousCookies, NativeCookieEntry current)
		{
			foreach (var previous in previousCookies)
			{
				if (string.Equals(previous.Name, current.Name, StringComparison.Ordinal) &&
					string.Equals(previous.Domain, current.Domain, StringComparison.OrdinalIgnoreCase) &&
					string.Equals(previous.Path, current.Path, StringComparison.Ordinal))
				{
					return previous.Cookie.Value == current.Cookie.Value &&
						previous.Cookie.IsHttpOnly == current.Cookie.IsHttpOnly &&
						previous.Cookie.IsSecure == current.Cookie.IsSecure &&
						GetCookieExpiration(previous.Cookie) == GetCookieExpiration(current.Cookie);
				}
			}

			return false;
		}

		static void ImportCookie(CookieContainer jar, Uri uri, NativeCookieEntry nativeCookie)
		{
			var cookie = new Cookie(nativeCookie.Name, nativeCookie.Cookie.Value, nativeCookie.Path)
			{
				Secure = nativeCookie.Cookie.IsSecure,
				HttpOnly = nativeCookie.Cookie.IsHttpOnly,
				Expires = GetCookieExpiration(nativeCookie.Cookie),
			};
			if (nativeCookie.Domain.Length != 0 && nativeCookie.Domain[0] == '.')
				cookie.Domain = nativeCookie.Domain;

			// Preload also imports cookies for paths other than the one about to load.
			var cookieUri = new UriBuilder(uri.Scheme, uri.Host, uri.Port, nativeCookie.Path).Uri;
			jar.Add(cookieUri, cookie);
		}

		static async Task<List<NativeCookieEntry>> GetCookiesFromPlatformStore(WKWebView platformView, string host)
		{
			NSHttpCookie[]? _initialCookiesLoaded = null;

			if (OperatingSystem.IsIOSVersionAtLeast(11) || OperatingSystem.IsMacCatalyst())
			{
				_initialCookiesLoaded = await platformView.Configuration.WebsiteDataStore.HttpCookieStore.GetAllCookiesAsync();
			}
			else
			{
				// TODO: Implement EvaluateJavaScriptAsync.
			}

			_initialCookiesLoaded ??= Array.Empty<NSHttpCookie>();

			List<NativeCookieEntry> existingCookies = new();

			foreach (var cookie in _initialCookiesLoaded)
			{
				var domain = cookie.Domain;
				if (CookieMatchesHost(domain, host))
					existingCookies.Add(new(cookie, cookie.Name, domain, cookie.Path));
			}

			return existingCookies;
		}

		static bool CookieAppliesToRequest(NativeCookieEntry cookie, Uri uri) =>
			(!cookie.Cookie.IsSecure || uri.Scheme == Uri.UriSchemeHttps) && CookieMatchesPath(cookie.Path, uri.AbsolutePath);

		static bool CookieMatchesPath(string cookiePath, string path) =>
			path.StartsWith(cookiePath, StringComparison.Ordinal) &&
			(path.Length == cookiePath.Length || (cookiePath.Length != 0 && cookiePath[^1] == '/') || path[cookiePath.Length] == '/');

		internal static bool CookieMatchesHost(string domain, string host)
		{
			if (domain.Length != 0 && domain[0] == '.')
				return domain.Length > 1 && (host.AsSpan().Equals(domain.AsSpan(1), StringComparison.OrdinalIgnoreCase) ||
					host.EndsWith(domain, StringComparison.OrdinalIgnoreCase));

			return string.Equals(host, domain, StringComparison.OrdinalIgnoreCase);
		}

		static async Task SetCookie(WKWebView platformView, List<Cookie> cookies, Func<bool> isCurrentLoad)
		{
			if (OperatingSystem.IsIOSVersionAtLeast(11) || OperatingSystem.IsMacCatalyst())
			{
				foreach (var cookie in cookies)
				{
					if (!isCurrentLoad())
						return;
					await platformView.Configuration.WebsiteDataStore.HttpCookieStore.SetCookieAsync(new NSHttpCookie(cookie));
				}
			}
			else
			{
				platformView.Configuration.UserContentController.RemoveAllUserScripts();

				if (cookies.Count > 0)
				{
					WKUserScript wKUserScript = new WKUserScript(new NSString(GetCookieString(cookies)), WKUserScriptInjectionTime.AtDocumentStart, false);

					platformView.Configuration.UserContentController.AddUserScript(wKUserScript);
				}
			}
		}

		static async Task DeleteCookies(WKWebView platformView, List<NSHttpCookie> cookies, Func<bool> isCurrentLoad)
		{
			if (OperatingSystem.IsIOSVersionAtLeast(11) || OperatingSystem.IsMacCatalyst())
			{
				foreach (var cookie in cookies)
				{
					if (!isCurrentLoad())
						return;
					await platformView.Configuration.WebsiteDataStore.HttpCookieStore.DeleteCookieAsync(cookie);
				}
			}
			else
			{
				var wKWebsiteDataStore = WKWebsiteDataStore.DefaultDataStore;

				// This is the only way I've found to delete cookies on pre ios 11
				// I tried to set an expired cookie but it doesn't delete the cookie
				// So, just deleting the whole domain is the best option I've found
				WKWebsiteDataStore
					.DefaultDataStore
					.FetchDataRecordsOfTypes(WKWebsiteDataStore.AllWebsiteDataTypes, (NSArray records) =>
					{
						if (!isCurrentLoad())
							return;

						for (nuint i = 0; i < records.Count; i++)
						{
							var record = records.GetItem<WKWebsiteDataRecord>(i);
							if (record is null)
								continue;

							foreach (var deleteme in cookies)
							{
								if (record.DisplayName is { } displayName &&
									(displayName.Contains(deleteme.Domain, StringComparison.Ordinal) || deleteme.Domain.Contains(displayName, StringComparison.Ordinal)))
								{
									WKWebsiteDataStore.DefaultDataStore.RemoveDataOfTypes(record.DataTypes,
										  new[] { record }, () => { });

									break;
								}

							}
						}
					});
			}
		}

		static string GetCookieString(List<Cookie> existingCookies)
		{
			StringBuilder cookieBuilder = new StringBuilder();
			foreach (Cookie jCookie in existingCookies)
			{
				cookieBuilder.Append("document.cookie = '");
				cookieBuilder.Append(jCookie.Name);
				cookieBuilder.Append('=');

				if (jCookie.Expired)
				{
					cookieBuilder.Append($"; Max-Age=0");
					cookieBuilder.Append($"; expires=Sun, 31 Dec 2000 00:00:00 UTC");
				}
				else
				{
					cookieBuilder.Append(jCookie.Value);
					cookieBuilder.Append($"; Max-Age={jCookie.Expires.Subtract(DateTime.UtcNow).TotalSeconds}");
				}

				if (!String.IsNullOrWhiteSpace(jCookie.Domain))
				{
					cookieBuilder.Append($"; Domain={jCookie.Domain}");
				}
				if (!String.IsNullOrWhiteSpace(jCookie.Domain))
				{
					cookieBuilder.Append($"; Path={jCookie.Path}");
				}
				if (jCookie.Secure)
				{
					cookieBuilder.Append($"; Secure");
				}
				if (jCookie.HttpOnly)
				{
					cookieBuilder.Append($"; HttpOnly");
				}

				cookieBuilder.Append("';");
			}

			return cookieBuilder.ToString();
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

		bool LoadFile(string url)
		{
			if (PlatformView is null)
			{
				return false;
			}

			return PlatformView.LoadFile(url, MauiContext?.CreateLogger<WebViewHandler>());
		}

		public static void MapEvaluateJavaScriptAsync(IWebViewHandler handler, IWebView webView, object? arg)
		{
			if (arg is EvaluateJavaScriptAsyncRequest request)
			{
				if (handler.PlatformView == null)
				{
					request.SetCanceled();
					return;
				}

				handler.PlatformView.EvaluateJavaScript(request);
			}
		}
	}
}