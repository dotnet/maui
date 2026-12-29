#nullable enable
using System;
using System.Collections.Generic;
using System.Net;

namespace Microsoft.Maui.Handlers
{
	internal sealed class WebViewCookieSyncState
	{
		readonly Dictionary<(string Domain, string Name), string> _synced = new();

		static string NormalizeDomain(string? domain) =>
			(domain ?? string.Empty).TrimStart('.').ToLowerInvariant();

		public bool WasSynced(string? domain, string name) =>
			_synced.ContainsKey((NormalizeDomain(domain), name));

		public void Record(string? domain, string name, string value) =>
			_synced[(NormalizeDomain(domain), name)] = value;

		public void Forget(string? domain, string name) =>
			_synced.Remove((NormalizeDomain(domain), name));

		public bool AppChanged(Cookie cookie) =>
			!_synced.TryGetValue((NormalizeDomain(cookie.Domain), cookie.Name), out var value) || value != cookie.Value;

		public bool ShouldDeleteFromPlatform(string? domain, string name) =>
			WasSynced(domain, name);

		public bool ShouldPushToPlatform(Cookie cookie, string? platformValue) =>
			platformValue is null || (platformValue != cookie.Value && AppChanged(cookie));

		public CookieSyncResult ResolveContainerCookie(Cookie cookie, bool existsOnPlatform)
		{
			if (!existsOnPlatform)
				return WasSynced(cookie.Domain, cookie.Name) ? CookieSyncResult.Expire : CookieSyncResult.Keep;

			return AppChanged(cookie) ? CookieSyncResult.Keep : CookieSyncResult.TakePlatformValue;
		}
	}

	internal enum CookieSyncResult
	{
		Keep,
		TakePlatformValue,
		Expire,
	}
}
