using System;
using System.Collections.Generic;
using System.IO;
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
		readonly WebViewCookieSyncState _cookieSyncState = new();
		readonly SemaphoreSlim _cookieSyncLock = new(1, 1);

		protected virtual float MinimumSize => 44f;

		WKUIDelegate? _delegate;

		protected override WKWebView CreatePlatformView() =>
			new MauiWKWebView(this);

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
			IWebViewDelegate? webViewDelegate = handler.PlatformView as IWebViewDelegate;

			handler.PlatformView?.UpdateSource(webView, webViewDelegate);
		}

		public static void MapUserAgent(IWebViewHandler handler, IWebView webView)
		{
			handler.PlatformView?.UpdateUserAgent(webView);
		}

		public static void MapGoBack(IWebViewHandler handler, IWebView webView, object? arg)
		{
			if (handler.PlatformView.CanGoBack && handler.PlatformView.NavigationDelegate is MauiWebViewNavigationDelegate mauiDelegate)
				mauiDelegate.CurrentNavigationEvent = WebNavigationEvent.Back;

			handler.PlatformView?.UpdateGoBack(webView);
		}

		public static void MapGoForward(IWebViewHandler handler, IWebView webView, object? arg)
		{
			if (handler.PlatformView.CanGoForward && handler.PlatformView.NavigationDelegate is MauiWebViewNavigationDelegate mauiDelegate)
				mauiDelegate.CurrentNavigationEvent = WebNavigationEvent.Forward;

			handler.PlatformView?.UpdateGoForward(webView);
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

		public static async void MapReload(IWebViewHandler handler, IWebView webView, object? arg)
		{
			var platformHandler = handler as WebViewHandler;
			if (platformHandler == null)
			{
				return;
			}

			try
			{
				var url = ((MauiWKWebView)handler.PlatformView).CurrentUrl;

				if (url != null)
					await platformHandler.SyncPlatformCookiesAsync(url);
			}
			catch (Exception exc)
			{
				handler.MauiContext?.CreateLogger<WebViewHandler>()?.LogWarning(exc, "Syncing Existing Cookies Failed");
			}

			if (handler.PlatformView.NavigationDelegate is MauiWebViewNavigationDelegate mauiDelegate)
				mauiDelegate.CurrentNavigationEvent = WebNavigationEvent.Refresh;

			handler.PlatformView?.UpdateReload(webView);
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

		internal async Task ProcessNavigatedAsync(string url)
		{
			if (VirtualView == null)
				return;

			try
			{
				if (VirtualView.Cookies != null)
					await SyncPlatformCookiesToVirtualViewAsync(url);
			}
			catch
			{
				MauiContext?.CreateLogger<WebViewHandler>()?.LogWarning("Failed to Sync Cookies");
			}

			PlatformView?.UpdateCanGoBackForward(VirtualView);
		}

		internal async Task FirstLoadUrlAsync(string url)
		{
			try
			{
				var uri = new Uri(url);

				var safeHostUri = new Uri($"{uri.Scheme}://{uri.Authority}", UriKind.Absolute);
				var safeRelativeUri = new Uri($"{uri.PathAndQuery}{uri.Fragment}", UriKind.Relative);
				var request = new NSUrlRequest(new NSUrl(new Uri(safeHostUri, safeRelativeUri).AbsoluteUri));

				if (HasCookiesToLoad(url) && !(OperatingSystem.IsIOSVersionAtLeast(11) || OperatingSystem.IsTvOSVersionAtLeast(11)))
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

		internal Task SyncPlatformCookiesToVirtualViewAsync(string url) =>
			SyncCookiesAsync(url, readBack: true);

		internal Task SyncPlatformCookiesAsync(string url) =>
			SyncCookiesAsync(url, readBack: false);

		static NSHttpCookie? FindPlatformCookie(List<NSHttpCookie> platformCookies, Cookie cookie)
		{
			foreach (var platformCookie in platformCookies)
			{
				if (WebViewCookieSyncState.MatchesIdentity(cookie, platformCookie.Domain, platformCookie.Path, platformCookie.Name))
					return platformCookie;
			}

			return null;
		}

		static Cookie? FindContainerCookie(CookieCollection cookies, NSHttpCookie platformCookie, StringComparison nameComparison = StringComparison.Ordinal)
		{
			foreach (Cookie cookie in cookies)
			{
				if (!cookie.Expired && WebViewCookieSyncState.MatchesIdentity(cookie, platformCookie.Domain, platformCookie.Path, platformCookie.Name, nameComparison))
					return cookie;
			}

			return null;
		}

		static DateTime GetCookieExpiration(NSHttpCookie? cookie) =>
			cookie?.ExpiresDate is NSDate date ? DateTime.SpecifyKind(date.ToDateTime(), DateTimeKind.Utc) : DateTime.MinValue;

		async Task SyncCookiesAsync(string url, bool readBack)
		{
			var uri = CreateUriForCookies(url);
			var platformView = PlatformView;
			var virtualView = VirtualView;
			var container = virtualView?.Cookies;
			if (uri is null || platformView is null || container is null)
				return;

			await _cookieSyncLock.WaitAsync();

			try
			{
				bool IsCurrent() => ReferenceEquals(platformView, PlatformView) && ReferenceEquals(virtualView, VirtualView) &&
					ReferenceEquals(container, virtualView?.Cookies);

				if (!IsCurrent())
					return;

				var platformCookies = await GetCookiesFromPlatformStore(platformView, uri);
				if (!IsCurrent())
					return;

				_cookieSyncState.UseContainer(container);
				var cookies = container.GetCookies(uri);
				if (_loadedCookies.Add(uri.Host) || readBack)
				{
					foreach (var native in platformCookies)
					{
						// CookieContainer.Add can replace a cookie even if its name casing differs.
						if (FindContainerCookie(cookies, native, StringComparison.OrdinalIgnoreCase) is null &&
							!_cookieSyncState.WasSynced(native.Domain, native.Path, native.Name))
						{
							var cookie = new Cookie(native.Name, native.Value, native.Path)
							{
								Secure = native.IsSecure,
								HttpOnly = native.IsHttpOnly,
								Expires = GetCookieExpiration(native),
							};
							if (native.Domain.StartsWith(".", StringComparison.Ordinal))
								cookie.Domain = native.Domain;
							container.Add(uri, cookie);
						}
					}
					cookies = container.GetCookies(uri);
				}

				List<Cookie> cookiesToSet = new();
				foreach (Cookie cookie in cookies)
				{
					if (cookie.Expired)
						continue;

					var native = FindPlatformCookie(platformCookies, cookie);
					var nativeExpires = GetCookieExpiration(native);
					if (readBack)
					{
						switch (_cookieSyncState.ResolveContainerCookie(cookie, native is not null))
						{
							case CookieSyncResult.Expire:
								cookie.Expired = true;
								_cookieSyncState.Forget(cookie.Domain, cookie.Path, cookie.Name);
								continue;
							case CookieSyncResult.TakePlatformValue:
								cookie.Value = native!.Value;
								cookie.Expires = nativeExpires;
								break;
						}
					}

					if (_cookieSyncState.ShouldPushToPlatform(cookie, native?.Value, nativeExpires))
						cookiesToSet.Add(cookie);
				}

				List<NSHttpCookie> deleteCookies = new();
				foreach (var native in platformCookies)
				{
					if (_cookieSyncState.WasSynced(native.Domain, native.Path, native.Name) && FindContainerCookie(cookies, native) is null)
						deleteCookies.Add(native);
				}

				await SetCookie(platformView, cookiesToSet);
				if (!IsCurrent())
					return;
				await DeleteCookies(platformView, deleteCookies);
				if (!IsCurrent())
					return;

				foreach (var deleted in deleteCookies)
					_cookieSyncState.Forget(deleted.Domain, deleted.Path, deleted.Name);

				var currentCookies = await GetCookiesFromPlatformStore(platformView, uri);
				if (!IsCurrent())
					return;

				foreach (var current in currentCookies)
				{
					if (FindContainerCookie(cookies, current) is { } match &&
						WebViewCookieSyncState.HasSameContent(match, current.Value, GetCookieExpiration(current)))
						_cookieSyncState.Record(current.Domain, current.Path, current.Name, match.Value, match.Expires);
				}
			}
			finally
			{
				_cookieSyncLock.Release();
			}
		}

		static async Task<List<NSHttpCookie>> GetCookiesFromPlatformStore(WKWebView platformView, Uri uri)
		{
			NSHttpCookie[]? _initialCookiesLoaded = null;

			if (OperatingSystem.IsIOSVersionAtLeast(11))
			{
				_initialCookiesLoaded = await platformView.Configuration.WebsiteDataStore.HttpCookieStore.GetAllCookiesAsync();
			}
			else
			{
				// TODO: Implement EvaluateJavaScriptAsync.
			}

			_initialCookiesLoaded ??= Array.Empty<NSHttpCookie>();

			List<NSHttpCookie> existingCookies = new List<NSHttpCookie>();

			foreach (var cookie in _initialCookiesLoaded)
			{
				if (WebViewCookieSyncState.AppliesToUri(uri, cookie.Domain, cookie.Path, cookie.IsSecure))
					existingCookies.Add(cookie);
			}

			return existingCookies;
		}

		static async Task SetCookie(WKWebView platformView, List<Cookie> cookies)
		{
			if (OperatingSystem.IsIOSVersionAtLeast(11))
			{
				foreach (var cookie in cookies)
					await platformView.Configuration.WebsiteDataStore.HttpCookieStore.SetCookieAsync(new NSHttpCookie(cookie));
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

		static async Task DeleteCookies(WKWebView platformView, List<NSHttpCookie> cookies)
		{
			if (OperatingSystem.IsIOSVersionAtLeast(11))
			{
				foreach (var cookie in cookies)
					await platformView.Configuration.WebsiteDataStore.HttpCookieStore.DeleteCookieAsync(cookie);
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