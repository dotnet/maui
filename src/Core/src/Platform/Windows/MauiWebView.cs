using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Windows.ApplicationModel;

namespace Microsoft.Maui.Platform
{
	public partial class MauiWebView : WebView2, IWebViewDelegate, IWebViewRequestDelegate
	{
		readonly WeakReference<WebViewHandler> _handler;
		int _loadVersion;
		bool _disconnected;
		bool _hasMappedSource;
		bool _loadHasHeaders;

		[Obsolete("Constructor is no longer used, please use an overloaded version.")]
#pragma warning disable CS8618
		public MauiWebView()
		{
			SetupPlatformEvents();
		}
#pragma warning restore CS8618

		public MauiWebView(WebViewHandler handler)
		{
			ArgumentNullException.ThrowIfNull(handler, nameof(handler));
			_handler = new WeakReference<WebViewHandler>(handler);

			SetupPlatformEvents();
		}

		// Arbitrary local host name for virtual folder mapping
		const string LocalHostName = "appdir";
		const string LocalScheme = $"https://{LocalHostName}/";

		// Script to insert a <base> tag into an HTML document
		const string BaseInsertionScript = @"
			var head = document.getElementsByTagName('head')[0];
			var bases = head.getElementsByTagName('base');
			if(bases.length == 0) {
				head.innerHTML = 'baseTag' + head.innerHTML;
			}";

		// Allow for packaged/unpackaged app support
		static string ApplicationPath => AppInfoUtils.IsPackagedApp
			? Package.Current.InstalledLocation.Path
			: AppContext.BaseDirectory;

		public async void LoadHtml(string? html, string? baseUrl)
		{
			var version = ++_loadVersion;
			_loadHasHeaders = false;
			var view = GetVirtualView();
			if (_disconnected)
				return;

			bool nativeManaged = _handler is not null && _handler.TryGetTarget(out var handler) &&
				((IElementHandler)handler).PlatformView is WebView2 attachedView && !ReferenceEquals(attachedView, this);

			var mapBaseDirectory = false;
			if (string.IsNullOrEmpty(baseUrl))
			{
				baseUrl = LocalScheme;
				mapBaseDirectory = true;
			}

			await EnsureCoreWebView2Async();
			if (nativeManaged ? _disconnected || _loadVersion != version :
				!IsCurrentLoad(version, view, allowDuringCreation: true, allowStandalone: true))
				return;

			var coreWebView = GetCoreWebView2ForNavigation();
			if (coreWebView is null)
				return;

			if (mapBaseDirectory)
			{
				coreWebView.SetVirtualHostNameToFolderMapping(
					LocalHostName,
					ApplicationPath,
					Web.WebView2.Core.CoreWebView2HostResourceAccessKind.DenyCors);
			}

			// Insert script to set the base tag
			var script = GetBaseTagInsertionScript(baseUrl);
			var htmlWithScript = $"{script}\n{html}";

			NavigateToString(htmlWithScript);
		}

		public void LoadUrl(string? url) => LoadUrlAsync(url, null).FireAndForget();

		void IWebViewRequestDelegate.LoadUrl(string? url, IReadOnlyDictionary<string, string>? headers) =>
			LoadUrlAsync(url, headers).FireAndForget();

		internal async Task LoadUrlAsync(string? url, IReadOnlyDictionary<string, string>? headers)
		{
			var version = ++_loadVersion;
			WebViewHandler? handler = null;
			try
			{
				if (_disconnected)
					return;

				_handler?.TryGetTarget(out handler);
				var view = ((IElementHandler?)handler)?.VirtualView as IWebView;
				var headerSnapshot = WebViewRequestHeaderScope.Snapshot(headers);
				_loadHasHeaders = headerSnapshot is not null;
				var uri = new Uri(url ?? string.Empty, UriKind.RelativeOrAbsolute);
				var attachedView = ((IElementHandler?)handler)?.PlatformView as WebView2;
				bool isLocal = IsLocalAppDirUrl(url ?? string.Empty);
				bool isHostless = uri.IsAbsoluteUri && uri.Host.Length == 0;
				bool isHttp = uri.IsAbsoluteUri && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
				bool allowDuringCreation = headerSnapshot is null && view is not null &&
					(view.Cookies is null || isHostless);
				bool nativeManaged = headerSnapshot is null && view is not null && attachedView is not null &&
					!ReferenceEquals(attachedView, this);
				// WebView2 accepts custom hostless schemes and a native view can outlive its weak handler.
				bool ownerCollected = _handler is not null && handler is null;
				bool allowStandaloneNavigation = view is null && headerSnapshot is null &&
					(isHostless || (ownerCollected && (isLocal || (uri.IsAbsoluteUri && !uri.IsFile))));

				bool OwnsSecondaryLoad() =>
					!_disconnected && _loadVersion == version &&
					ReferenceEquals(((IElementHandler?)handler)?.PlatformView, attachedView) &&
					ReferenceEquals(((IElementHandler?)handler)?.VirtualView, view);

				if (isLocal)
				{
					await EnsureCoreWebView2Async();
					if (nativeManaged ? !OwnsSecondaryLoad() :
						!IsCurrentLoad(version, view, allowDuringCreation, allowStandalone: allowStandaloneNavigation))
						return;

					var coreWebView = GetCoreWebView2ForNavigation();
					if (coreWebView is null)
						return;

					coreWebView.SetVirtualHostNameToFolderMapping(
						LocalHostName,
						ApplicationPath,
						Web.WebView2.Core.CoreWebView2HostResourceAccessKind.DenyCors);

					if (!uri.IsAbsoluteUri)
						uri = new Uri(LocalScheme + url, UriKind.RelativeOrAbsolute);
				}

				if (handler is not null && headerSnapshot is not null && !IsUriWithLocalScheme(uri))
				{
					await EnsureCoreWebView2Async();
					if (!IsCurrentLoad(version, view))
						return;

					var coreWebView = GetCoreWebView2ForNavigation();
					if (coreWebView is null)
						return;

					await handler.SyncPlatformCookies(uri.AbsoluteUri, () => IsCurrentLoad(version, view));
					if (!IsCurrentLoad(version, view))
						return;

					NavigateWithRequestHeaders(handler, coreWebView, uri.AbsoluteUri, headerSnapshot);
				}
				else
				{
					if (nativeManaged)
					{
						if ((isLocal || isHttp) && view?.Cookies is not null)
							await handler!.SyncPlatformCookies(uri.AbsoluteUri, OwnsSecondaryLoad);

						if (OwnsSecondaryLoad())
							Source = uri;
						return;
					}

					if (handler is not null && !allowStandaloneNavigation)
						await handler.SyncPlatformCookies(uri.AbsoluteUri, () => IsCurrentLoad(version, view));

					if (allowStandaloneNavigation && uri.Scheme == "data")
					{
						await EnsureCoreWebView2Async();
						if (IsCurrentLoad(version, view, allowStandalone: true))
							GetCoreWebView2ForNavigation()?.Navigate(uri.AbsoluteUri);
						return;
					}

					if (!IsCurrentLoad(version, view, allowDuringCreation, allowStandalone: allowStandaloneNavigation))
						return;

					handler?.RequestHeaders?.BeginOtherNavigation();
					Source = uri;
				}
			}
			catch (Exception exc)
			{
				if (_loadVersion == version)
					_loadHasHeaders = false;

				var logger = handler?.MauiContext?.CreateLogger<WebViewHandler>() ??
					IPlatformApplication.Current?.Services.CreateLogger<WebViewHandler>();
				if (logger is not null)
					logger.LogWarning(exc, "Failed to load the WebView URL.");
				else
					Trace.TraceWarning("Failed to load the WebView URL: {0}", exc);
			}
		}

		IWebView? GetVirtualView() =>
			_handler is not null && _handler.TryGetTarget(out var handler) ? ((IElementHandler)handler).VirtualView as IWebView : null;

		bool IsCurrentLoad(int version, IWebView? view, bool allowDuringCreation = false, bool allowStandalone = false)
		{
			if (_disconnected || _loadVersion != version)
				return false;

			if (_handler is null)
				return true;

			var standalone = allowStandalone && view is null;
			if (!_handler.TryGetTarget(out var handler))
				return standalone;

			IElementHandler elementHandler = handler;
			return OwnsLoad(elementHandler, view, allowDuringCreation) ||
				(standalone && (ReferenceEquals(elementHandler.PlatformView, this) ||
					elementHandler is { VirtualView: null, PlatformView: null }));
		}

		bool OwnsLoad(IElementHandler handler, IWebView? view, bool allowDuringCreation) =>
			view is not null && ReferenceEquals(handler.VirtualView, view) &&
			(ReferenceEquals(handler.PlatformView, this) ||
				(allowDuringCreation && handler.PlatformView is null &&
					handler is IElementHandlerStateExhibitor { State: ElementHandlerState.Connecting }));

		internal void Connect() => _disconnected = false;

		internal void Disconnect()
		{
			_disconnected = true;
			_hasMappedSource = false;
			_loadHasHeaders = false;
			++_loadVersion;
		}

		internal void OnSourceMapped(bool hasSource)
		{
			// Clearing Source leaves legacy loads alone and must not cancel a custom handler's initial load.
			if (!hasSource && _hasMappedSource && _loadHasHeaders)
				++_loadVersion;

			_hasMappedSource = hasSource;
		}

		/// <summary>
		/// Reload() of a page loaded with request headers, still on their origin: the request is sent again with them.
		/// WebView2 drops them on the reload of the first page of the view. Loading the current URL again replaces its
		/// history entry, as a reload does.
		/// </summary>
		internal bool ReloadWithRequestHeaders()
		{
			if (_handler is null || !_handler.TryGetTarget(out var handler) || CoreWebView2 is not { } coreWebView)
				return false;

			var url = coreWebView.Source;
			if (handler.RequestHeaders is not { } state || state.GetReloadHeaders(url) is not { } headers)
				return false;

			NavigateWithRequestHeaders(handler, coreWebView, url, headers);
			return true;
		}

		internal const string NavigationRequestMarkerHeader = "X-Maui-WebView-Navigation";

		static void NavigateWithRequestHeaders(WebViewHandler handler, CoreWebView2 webView, string url, IReadOnlyDictionary<string, string> headers)
		{
			handler.EnsureRequestHeaderEvents(webView);
			var marker = handler.GetOrCreateRequestHeaders().BeginWindowsRequest(url, headers);
			// WebView2 forwards the headers of this native request across redirects. Supply only an opaque
			// marker here; the resource callback removes it and applies the caller's headers only on their origin.
			var request = webView.Environment.CreateWebResourceRequest(url, "GET", null,
				$"{NavigationRequestMarkerHeader}: {marker}\r\n");
			webView.NavigateWithWebResourceRequest(request);
		}

		CoreWebView2? GetCoreWebView2ForNavigation()
		{
			var coreWebView = CoreWebView2;
			if (coreWebView is null)
			{
				IPlatformApplication.Current?.Services.CreateLogger<MauiWebView>()?.LogError(
					"WebView2 initialization completed without an active CoreWebView2. Navigation was not performed.");
			}
			return coreWebView;
		}

		void SetupPlatformEvents()
		{
			NavigationStarting += (sender, args) =>
			{
				var coreWebView = GetCoreWebView2ForNavigation();
				if (coreWebView is null)
					return;

				// Auto map local virtual app dir host, e.g. if navigating back to local site from a link to an external site
				if (IsUriWithLocalScheme(args?.Uri) ||
					IsWebView2DataUriWithBaseUrl(args?.Uri))
				{
					coreWebView.SetVirtualHostNameToFolderMapping(
						LocalHostName,
						ApplicationPath,
						Web.WebView2.Core.CoreWebView2HostResourceAccessKind.DenyCors);
				}
				// Auto unmap local virtual app dir host if navigating to any other potentially unsafe domain
				else
				{
					coreWebView.ClearVirtualHostNameToFolderMapping(LocalHostName);
				}
			};
		}

		// Determines whether a URL should be served from the local app directory,
		// which is mapped to the "appdir" virtual host. Relative URLs are always
		// treated as local; absolute URLs are only local when their parsed host is
		// exactly "appdir" over https. This mirrors the decision made in LoadUrl and
		// is exposed as an internal helper so the classification can be unit tested
		// without spinning up a live WebView2.
		internal static bool IsLocalAppDirUrl(string? url)
		{
			if (!Uri.TryCreate(url, UriKind.RelativeOrAbsolute, out var uri))
				return false;

			// Relative URLs stay local and are later rebased onto the appdir host.
			// Absolute URLs reuse the already-parsed Uri (no second parse).
			return !uri.IsAbsoluteUri || IsUriWithLocalScheme(uri);
		}

		// String entry point used by the NavigationStarting handler (args.Uri is a
		// string) and by tests. Parses once, then delegates to the Uri-based check.
		internal static bool IsUriWithLocalScheme(string? uri) =>
			Uri.TryCreate(uri, UriKind.Absolute, out var parsed) && IsUriWithLocalScheme(parsed);

		// Core check on an already-parsed Uri. "appdir" is an arbitrary placeholder
		// virtual host that is mapped to the app directory via
		// SetVirtualHostNameToFolderMapping, so only the exact host "appdir" serves
		// local content. Returns true only when the URI is absolute, its scheme is
		// https, it carries no user info, and its host is exactly "appdir". Matching
		// the parsed host - rather than a raw string prefix - prevents unrelated hosts
		// such as "appdir.example.com" (subdomain) or "appdir@host.example.com" (where
		// "appdir" is the userinfo and the real host is host.example.com) from being
		// treated as local content. Any userinfo is rejected as well: the appdir
		// virtual host has no user-info component, so a URL that carries one (e.g.
		// "user:pass@appdir") is never a valid local URL. The comparison is
		// case-insensitive to mirror WebView2, which canonicalizes host names
		// case-insensitively (e.g. "APPDIR" == "appdir"); System.Uri already
		// lower-cases Host, so this is belt-and-suspenders. A trailing dot
		// ("appdir.") is intentionally a different host and is not treated as local,
		// which also matches WebView2.
		static bool IsUriWithLocalScheme(Uri uri) =>
			uri.IsAbsoluteUri &&
			uri.Scheme == Uri.UriSchemeHttps &&
			string.IsNullOrEmpty(uri.UserInfo) &&
			string.Equals(uri.Host, LocalHostName, StringComparison.OrdinalIgnoreCase);

		static bool IsWebView2DataUriWithBaseUrl(string? uri)
		{
			// WebView2 sends the web page with inserted base tag as data URI
			const string dataUriBase64 = "data:text/html;charset=utf-8;base64,";
			if (uri == null ||
				uri.StartsWith(
					dataUriBase64,
					StringComparison.OrdinalIgnoreCase) == false)
				return false;

			string decodedHtml = Encoding.UTF8.GetString(
				Convert.FromBase64String(
					uri.Substring(dataUriBase64.Length)));

			var localSchemeScript = GetBaseTagInsertionScript(LocalScheme);
			return decodedHtml.Contains(
				localSchemeScript,
				StringComparison.OrdinalIgnoreCase);
		}

		static string GetBaseTagInsertionScript(string baseUrl)
		{
			var baseTag = $"<base href=\"{baseUrl}\"></base>";
			return $"<script>{BaseInsertionScript.Replace("baseTag", baseTag, StringComparison.Ordinal)}</script>";
		}
	}
}
