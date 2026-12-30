#nullable enable
using System;
using System.Collections.Generic;
using System.Net;

namespace Microsoft.Maui.Handlers
{
	internal sealed class WebViewCookieSyncState
	{
		readonly Dictionary<(string Domain, string Path, string Name), (string Value, int ContainerVersion)> _synced = new();
		WeakReference<CookieContainer>? _container;
		int _containerVersion;

		static string NormalizeDomain(string? domain) =>
			(domain ?? string.Empty).TrimStart('.').ToLowerInvariant();

		public void UseContainer(CookieContainer container)
		{
			if (_container is null)
				_container = new WeakReference<CookieContainer>(container);
			else if (!_container.TryGetTarget(out var previous) || !ReferenceEquals(container, previous))
			{
				// Keep the known identities for removals, but don't compare new app values against the old jar.
				_containerVersion++;
				_container.SetTarget(container);
			}
		}

		public static bool MatchesIdentity(Cookie cookie, string domain, string path, string name) =>
			cookie.Name == name && cookie.Path == path &&
			string.Equals(cookie.Domain.TrimStart('.'), domain.TrimStart('.'), StringComparison.OrdinalIgnoreCase);

		public static bool AppliesToUri(Uri uri, string domain, string path, bool secure)
		{
			if (secure && uri.Scheme != Uri.UriSchemeHttps)
				return false;

			var host = uri.IdnHost;
			if (!string.Equals(host, domain.TrimStart('.'), StringComparison.OrdinalIgnoreCase) &&
				!(domain.Length > 0 && domain[0] == '.' && host.EndsWith(domain, StringComparison.OrdinalIgnoreCase)))
				return false;

			if (path.Length == 0)
				path = "/";

			var requestPath = uri.AbsolutePath;
			return requestPath.StartsWith(path, StringComparison.Ordinal) &&
				(requestPath.Length == path.Length || path[path.Length - 1] == '/' || requestPath[path.Length] == '/');
		}

		public bool WasSynced(string? domain, string path, string name) =>
			_synced.ContainsKey((NormalizeDomain(domain), path, name));

		public void Record(string? domain, string path, string name, string value) =>
			_synced[(NormalizeDomain(domain), path, name)] = (value, _containerVersion);

		public void Forget(string? domain, string path, string name) =>
			_synced.Remove((NormalizeDomain(domain), path, name));

		public bool AppChanged(Cookie cookie) =>
			!_synced.TryGetValue((NormalizeDomain(cookie.Domain), cookie.Path, cookie.Name), out var record) ||
			record.ContainerVersion != _containerVersion || record.Value != cookie.Value;

		public bool ShouldPushToPlatform(Cookie cookie, string? platformValue) =>
			platformValue is null || (platformValue != cookie.Value && AppChanged(cookie));

		public CookieSyncResult ResolveContainerCookie(Cookie cookie, bool existsOnPlatform)
		{
			if (AppChanged(cookie))
				return CookieSyncResult.Keep;

			return existsOnPlatform ? CookieSyncResult.TakePlatformValue : CookieSyncResult.Expire;
		}
	}

	internal enum CookieSyncResult
	{
		Keep,
		TakePlatformValue,
		Expire,
	}
}
