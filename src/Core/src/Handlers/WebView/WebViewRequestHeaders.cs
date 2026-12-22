using System;
using System.Collections.Generic;

namespace Microsoft.Maui.Handlers
{
	/// <summary>
	/// Headers given to <see cref="IWebViewRequestDelegate.LoadUrl"/> and the only origin they may be sent to:
	/// the origin (scheme, host and port) of the URL they were given with. A redirect to another origin,
	/// https to http included, must not carry them.
	/// </summary>
	internal sealed class WebViewRequestHeaderScope
	{
		public WebViewRequestHeaderScope(string? url, IReadOnlyDictionary<string, string> headers)
		{
			Origin = GetOrigin(url);
			Headers = headers;
		}

		/// <summary><c>scheme://host:port</c> in lower case, or null when the URL is not http(s): then no URL is allowed.</summary>
		public string? Origin { get; }

		public IReadOnlyDictionary<string, string> Headers { get; }

		internal static IReadOnlyDictionary<string, string>? Snapshot(IReadOnlyDictionary<string, string>? headers)
		{
			if (headers is not { Count: > 0 })
				return null;

			// HTTP field names are case-insensitive. Use the same single value for the request and its scope.
			var snapshot = new Dictionary<string, string>(headers.Count, StringComparer.OrdinalIgnoreCase);
			foreach (var header in headers)
				snapshot[header.Key] = header.Value;

			return snapshot;
		}

		/// <summary>Whether the headers may be sent to <paramref name="url"/>.</summary>
		public bool IsAllowed(string? url) =>
			Origin is not null && string.Equals(GetOrigin(url), Origin, StringComparison.Ordinal);

		/// <summary>Whether this scope sent a header with this name and value.</summary>
		public bool Owns(string name, string? value)
		{
			foreach (var header in Headers)
			{
				if (string.Equals(header.Key, name, StringComparison.OrdinalIgnoreCase))
					return string.Equals(header.Value, value, StringComparison.Ordinal);
			}

			return false;
		}

		/// <summary>The origin of an http(s) URL as <c>scheme://host:port</c> in lower case; null for anything else.</summary>
		public static string? GetOrigin(string? url)
		{
			if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
				(uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
				uri.Host.Length == 0)
			{
				return null;
			}

			return $"{uri.Scheme}://{uri.IdnHost.ToLowerInvariant()}:{uri.Port}";
		}
	}

	/// <summary>
	/// What a web view did with the headers of <see cref="IWebViewRequestDelegate.LoadUrl"/>: every scope it sent
	/// (to recognize those headers on a later request, such as a redirect, a reload or a back navigation) and the
	/// scope of the current page (for <c>Reload()</c>). The platform handlers call it where their engine reports
	/// a commit, a redirect or the headers of a request.
	/// </summary>
	internal sealed class WebViewRequestHeaders
	{
		internal const int MaxScopes = 16;

		readonly List<WebViewRequestHeaderScope> _scopes = new();
		Dictionary<nint, (string? Url, WebViewRequestHeaderScope Scope)>? _appleHistoryScopes;
		WebViewRequestHeaderScope? _pending;
		string? _pendingUrl;
		ulong? _pendingNavigationId;
		string? _navigationUrl;
		string? _windowsRequestMarker;
		WebViewRequestHeaderScope? _current;
		bool _otherNavigation;

		public WebViewRequestHeaderScope? PendingScope => _pending;

		public void OnWindowsNavigationStarting(WebViewRequestHeaderScope? pendingScope, ulong navigationId, string? url, bool isRedirected, bool canceled)
		{
			// Navigating can synchronously start a replacement even when its URL is unchanged.
			if (ReferenceEquals(pendingScope, _pending))
				OnNavigationStarting(navigationId, url, isRedirected, canceled);
		}

		/// <summary>A request from <see cref="IWebViewRequestDelegate.LoadUrl"/> is about to be loaded.</summary>
		public void BeginRequest(string? url, IReadOnlyDictionary<string, string>? headers)
		{
			_otherNavigation = false;
			if (headers is null || headers.Count == 0)
			{
				ClearPending();
				return;
			}

			_pending = RememberScope(url, headers);
			_windowsRequestMarker = null;
			_pendingUrl = NormalizeUrl(url);
			_pendingNavigationId = null;
			_navigationUrl = null;
		}

		internal string BeginWindowsRequest(string url, IReadOnlyDictionary<string, string> headers)
		{
			BeginRequest(url, headers);
			return _windowsRequestMarker = Guid.NewGuid().ToString("N");
		}

		void ClearPending()
		{
			_pending = null;
			_pendingUrl = null;
			_pendingNavigationId = null;
			_navigationUrl = null;
			_windowsRequestMarker = null;
		}

		public void Clear()
		{
			ClearPending();
			_current = null;
			_otherNavigation = false;
			_scopes.Clear();
			_appleHistoryScopes = null;
		}

		// The URL as it is requested: absolute, without the fragment, which is not sent.
		internal static string? NormalizeUrl(string? url)
		{
			if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
				return url;

			if (uri.HostNameType == UriHostNameType.Dns && !string.Equals(uri.Host, uri.IdnHost, StringComparison.Ordinal))
				uri = new UriBuilder(uri) { Host = uri.IdnHost }.Uri;

			return uri.GetLeftPart(UriPartial.Query);
		}

		/// <summary>
		/// A top-level navigation is starting (Windows). The first non-redirected navigation to the URL of the pending
		/// request is bound to it by <paramref name="navigationId"/>; redirects keep the same id. The pending headers are
		/// dropped when their navigation is canceled or a different navigation replaces it, so that they cannot reach a
		/// later request that is not part of it, such as a link on the page still displayed.
		/// </summary>
		public void OnNavigationStarting(ulong navigationId, string? url, bool isRedirected, bool canceled)
		{
			if (_pending is null)
				return;

			if (_pendingNavigationId is null)
			{
				// Not ours yet: a navigation started before ours (or not to its URL) leaves the request pending.
				if (isRedirected || !string.Equals(NormalizeUrl(url), _pendingUrl, StringComparison.Ordinal))
					return;

				_pendingNavigationId = navigationId;
			}
			else if (_pendingNavigationId != navigationId)
			{
				// Another top-level navigation replaces ours.
				if (!isRedirected)
					ClearPending();
				return;
			}

			if (canceled)
			{
				ClearPending();
				return;
			}

			// The request this navigation sends next: the first one, or the target of its redirect.
			_navigationUrl = NormalizeUrl(url);
		}

		/// <summary>
		/// A top-level navigation completed, failed or was stopped (Windows). The pending headers of that navigation are
		/// dropped; a newer request, not yet bound or bound to another navigation, is kept.
		/// </summary>
		public void OnNavigationCompleted(ulong navigationId)
		{
			if (_pendingNavigationId == navigationId)
				ClearPending();
		}

		// WebKit reports a navigation identity at commit. Keep its header scope separate from
		// the origin-only pending state used by the other platforms.
		public WebViewRequestHeaderScope BeginAppleRequest(string? url, IReadOnlyDictionary<string, string> headers) =>
			RememberScope(url, headers);

		internal bool HasAppleHistoryScopes => _appleHistoryScopes is { Count: > 0 };

		internal void RememberAppleHistoryScope(nint item, string? url, WebViewRequestHeaderScope scope) =>
			(_appleHistoryScopes ??= new())[item] = (NormalizeUrl(url), scope);

		internal WebViewRequestHeaderScope? GetAppleHistoryScope(nint item, string? url) =>
			_appleHistoryScopes?.TryGetValue(item, out var entry) == true && entry.Url is not null &&
				string.Equals(entry.Url, NormalizeUrl(url), StringComparison.Ordinal) ? entry.Scope : null;

		internal void PruneAppleHistoryScopes(HashSet<nint> liveItems)
		{
			if (_appleHistoryScopes is not { } historyScopes)
				return;

			foreach (var item in historyScopes.Keys)
			{
				if (!liveItems.Contains(item))
					historyScopes.Remove(item);
			}
		}

		WebViewRequestHeaderScope RememberScope(string? url, IReadOnlyDictionary<string, string> headers)
		{
			var scope = new WebViewRequestHeaderScope(url, headers);
			_scopes.Add(scope);
			if (_scopes.Count > MaxScopes)
				_scopes.RemoveAt(0);

			return scope;
		}

		/// <summary>A navigation not started by LoadUrl, reload or back (a link, a script, a plain Source): its redirects are not ours.</summary>
		public void BeginOtherNavigation()
		{
			ClearPending();
			_otherNavigation = true;
		}

		/// <summary>A new top-level document was committed (after any redirect).</summary>
		public void OnCommitted(string? url)
		{
			OnCommitted(url, _pending);
			ClearPending();
			_otherNavigation = false;
		}

		public void OnCommitted(string? url, WebViewRequestHeaderScope? scope) =>
			_current = scope is not null && scope.IsAllowed(url) ? scope : null;

		public bool OnAndroidPageCommitted(string? url, WebViewRequestHeaderScope? startedScope)
		{
			// The same URL can be loaded again before the previous document's commit is forwarded.
			if (_pending is not null &&
				(!ReferenceEquals(startedScope, _pending) ||
					!string.Equals(NormalizeUrl(url), _navigationUrl ?? _pendingUrl, StringComparison.Ordinal)))
				return false;

			OnCommitted(url);
			return true;
		}

		public void OnAndroidRedirect(string? url)
		{
			if (_pending is not null)
				_navigationUrl = NormalizeUrl(url);
		}

		public void OnWindowsContentLoading(ulong navigationId, string? url)
		{
			if (_pendingNavigationId == navigationId)
				OnCommitted(url);
			else
				OnCommitted(url, null);
		}

		/// <summary>
		/// The headers to add to a top-level document request for <paramref name="url"/> while the LoadUrl navigation is
		/// in progress (same-origin redirects included); null for any other request. For engines where the headers are
		/// added to each request by the app (Windows).
		/// </summary>
		/// <remarks>
		/// The caller must establish that the request is for a top-level document. Its URL must also match
		/// the navigation they are bound to (see <see cref="OnNavigationStarting"/>) or its latest redirect.
		/// </remarks>
		public IReadOnlyDictionary<string, string>? GetPendingHeaders(string? url) =>
			_pending is { } scope &&
			_navigationUrl is not null &&
			string.Equals(NormalizeUrl(url), _navigationUrl, StringComparison.Ordinal) &&
			scope.IsAllowed(url)
				? scope.Headers
				: null;

		// The native request marker identifies the request independently of navigation-event ordering.
		internal IReadOnlyDictionary<string, string>? GetWindowsRequestHeaders(string? url, string? requestMarker) =>
			_windowsRequestMarker is not null && string.Equals(_windowsRequestMarker, requestMarker, StringComparison.Ordinal) &&
			_pending is { } scope && scope.IsAllowed(url)
				? scope.Headers
				: null;

		/// <summary>
		/// Whether a top-level redirect to <paramref name="url"/> must be loaded again without headers. For engines that
		/// do not expose the headers of the redirected request (Android): it applies to the LoadUrl navigation, and to the
		/// reload or back navigation of a page loaded with headers, not to links.
		/// </summary>
		public bool MustDropOnRedirect(string? url) =>
			!_otherNavigation && (_pending ?? _current) is { } scope && !scope.IsAllowed(url);

		/// <summary>
		/// The names of the headers in <paramref name="requestHeaders"/> that a scope sent and that must not go to
		/// <paramref name="url"/>. Only the issuing scope can authorize a matching header when historical scopes disagree.
		/// For engines that expose the headers of the redirected request (iOS, Mac Catalyst).
		/// </summary>
		public IReadOnlyList<string> FindLeakedHeaders(string? url, IEnumerable<KeyValuePair<string, string>> requestHeaders,
			WebViewRequestHeaderScope? issuingScope = null)
		{
			if (_scopes.Count == 0 && !HasAppleHistoryScopes)
				return Array.Empty<string>();

			List<string>? leaked = null;
			foreach (var header in requestHeaders)
			{
				if (issuingScope?.Owns(header.Key, header.Value) == true)
				{
					if (!issuingScope.IsAllowed(url))
						(leaked ??= new List<string>()).Add(header.Key);
					continue;
				}

				// A series of uncommitted requests can evict the displayed page from recent history.
				if (_current?.Owns(header.Key, header.Value) == true)
				{
					(leaked ??= new List<string>()).Add(header.Key);
					continue;
				}

				if (IsRemembered(header.Key, header.Value))
					(leaked ??= new List<string>()).Add(header.Key);
			}

			return (IReadOnlyList<string>?)leaked ?? Array.Empty<string>();

			bool IsRemembered(string name, string value)
			{
				foreach (var scope in _scopes)
				{
					if (scope.Owns(name, value))
						return true;
				}

				if (_appleHistoryScopes is { } historyScopes)
				{
					foreach (var entry in historyScopes.Values)
					{
						if (entry.Scope.Owns(name, value))
							return true;
					}
				}

				return false;
			}
		}

		/// <summary>
		/// The headers <c>Reload()</c> sends again for <paramref name="pageUrl"/>: those of the current page when it was
		/// loaded by LoadUrl and is still on their origin; otherwise null (native reload).
		/// </summary>
		public IReadOnlyDictionary<string, string>? GetReloadHeaders(string? pageUrl) =>
			_current is { } scope && scope.IsAllowed(pageUrl) ? scope.Headers : null;
	}
}
