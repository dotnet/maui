#if NET
using System;
using System.Collections.Generic;
using System.Net;

namespace Microsoft.Maui.Handlers
{
	internal sealed class WebViewCookieReconciler
	{
		readonly Dictionary<Cookie, (Cookie Baseline, bool PreserveHttpOnly)> _synced = new(ReferenceEqualityComparer.Instance);
		WeakReference<CookieContainer>? _container;

		public void Sync<TStore>(CookieContainer container, Uri uri, List<Cookie>? nativeCookies, TStore store,
			bool completeSnapshot = true, bool reseedWithoutSnapshot = false, string? legacyCookieHeader = null)
			where TStore : IStore
		{
			if (_container is null || !_container.TryGetTarget(out var previous) || !ReferenceEquals(container, previous))
			{
				_synced.Clear();
				_container = new(container);
			}

			// CookieContainer can evict a live entry. Only expiry of the tracked object
			// (not its absence, or its original expiry elapsing) requests native deletion.
			var allCookies = container.GetAllCookies();
			var liveCookies = new HashSet<Cookie>(allCookies, ReferenceEqualityComparer.Instance);
			foreach (var (managed, (baseline, _)) in _synced)
			{
				if (!managed.Expired && liveCookies.Contains(managed))
					continue;

				if (managed.Expired && managed.Expires != baseline.Expires &&
					!HasReplacement(allCookies, baseline, container, store))
				{
					var native = nativeCookies is null ? null : Find(nativeCookies, baseline, StringComparison.Ordinal);
					bool deleted = store.TryDelete(native ?? baseline);
					if (nativeCookies is not null)
					{
						for (int i = nativeCookies.Count - 1; i >= 0; i--)
						{
							if (Matches(nativeCookies[i], baseline, StringComparison.Ordinal))
								nativeCookies.RemoveAt(i);
						}
					}
					if (!deleted)
						continue;
				}

				_synced.Remove(managed);
			}

			foreach (Cookie managed in container.GetCookies(uri))
			{
				var domain = store.GetNativeDomain(container, uri, managed);
				var identity = domain == managed.Domain ? managed : Copy(managed, domain);
				var native = nativeCookies is null ? null : Find(nativeCookies, identity, StringComparison.Ordinal);
				var tracked = _synced.TryGetValue(managed, out var entry);
				var baseline = entry.Baseline;
				bool preserveHttpOnly = !tracked || managed.HttpOnly != baseline.HttpOnly
					? managed.HttpOnly : entry.PreserveHttpOnly;
				var changed = !tracked || !SameContent(managed, baseline) || !Matches(identity, baseline, StringComparison.Ordinal);
				if (changed)
				{
					if (native is null || !SameContent(managed, native))
						store.Write(identity);
				}
				else if (native is not null)
				{
					if (native.Value.Length > container.MaxCookieSize)
					{
						store.LogRejectedCookie();
						continue;
					}

					managed.Value = native.Value;
					managed.Expires = native.Expires;
					managed.HttpOnly = preserveHttpOnly || native.HttpOnly;
					managed.Secure = native.Secure;
					if (preserveHttpOnly && !native.HttpOnly)
					{
						var renewed = Copy(native);
						renewed.HttpOnly = true;
						store.Write(renewed);
					}
				}
				else if (nativeCookies is not null && completeSnapshot)
				{
					managed.Expired = true;
					_synced.Remove(managed);
					continue;
				}
				else if (nativeCookies is null && (reseedWithoutSnapshot ||
					(legacyCookieHeader is not null && !WebViewCookieHeader.ContainsName(legacyCookieHeader, managed.Name))))
				{
					store.Write(identity);
				}

				if (changed || !SameContent(managed, baseline))
					_synced[managed] = (Copy(managed, domain), preserveHttpOnly);
			}

			if (nativeCookies is null)
				return;

			foreach (var native in nativeCookies)
			{
				// The managed collection can collapse native case and domain variants.
				// Prefer a host-only cookie when both variants arrive together.
				bool isDomainCookie = native.Domain.Length > 0 && native.Domain[0] == '.';
				if ((isDomainCookie && HasHostCookie(nativeCookies, native)) ||
					HasManagedCollision(container.GetAllCookies(), native))
					continue;

				try
				{
					var value = WebViewCookieHeader.MaskValueCommas(native.Value);
					var path = native.Path;
					if (path.Length > 0 && path[0] == '/' && path.AsSpan().Contains(',') && !path.AsSpan().ContainsAny('"', ';'))
						path = "\"" + path + "\"";

					var cookie = new Cookie(native.Name, value, path)
					{
						HttpOnly = native.HttpOnly,
						Secure = native.Secure,
						Expires = native.Expires,
					};
					if (isDomainCookie)
						cookie.Domain = native.Domain;

					container.Add(uri, cookie);
					if (Find(container.GetAllCookies(), native, StringComparison.Ordinal, path) is { } imported)
					{
						if (path != native.Path)
						{
							// CookieContainer indexes quoted and unquoted paths equivalently.
							imported.Path = native.Path;
						}
						if (value != native.Value)
							imported.Value = native.Value;
						_synced[imported] = (Copy(native), false);
					}
				}
				catch (CookieException)
				{
					store.LogRejectedCookie();
				}
			}
		}

		static bool HasReplacement<TStore>(CookieCollection cookies, Cookie baseline, CookieContainer container, TStore store)
			where TStore : IStore
		{
			foreach (Cookie cookie in cookies)
			{
				if (!cookie.Expired && cookie.Name == baseline.Name && cookie.Path == baseline.Path &&
					string.Equals(store.GetNativeDomain(container, null, cookie), baseline.Domain, StringComparison.OrdinalIgnoreCase))
					return true;
			}

			return false;
		}

		static Cookie? Find(IEnumerable<Cookie> cookies, Cookie identity, StringComparison nameComparison, string? path = null)
		{
			foreach (var cookie in cookies)
			{
				if (!cookie.Expired && Matches(cookie, identity, nameComparison, path))
					return cookie;
			}

			return null;
		}

		static bool HasHostCookie(List<Cookie> cookies, Cookie domainCookie)
		{
			foreach (var cookie in cookies)
			{
				if (cookie.Domain.Length > 0 && cookie.Domain[0] != '.' &&
					WebViewCookieSyncState.MatchesIdentity(cookie, domainCookie.Domain, domainCookie.Path, domainCookie.Name, StringComparison.OrdinalIgnoreCase))
					return true;
			}

			return false;
		}

		static bool HasManagedCollision(CookieCollection cookies, Cookie native)
		{
			foreach (Cookie cookie in cookies)
			{
				if (!cookie.Expired &&
					WebViewCookieSyncState.MatchesIdentity(cookie, native.Domain, native.Path, native.Name, StringComparison.OrdinalIgnoreCase))
					return true;
			}

			return false;
		}

		internal static bool Matches(Cookie cookie, Cookie identity, StringComparison nameComparison, string? path = null) =>
			string.Equals(cookie.Name, identity.Name, nameComparison) && cookie.Path == (path ?? identity.Path) &&
			string.Equals(cookie.Domain, identity.Domain, StringComparison.OrdinalIgnoreCase);

		static bool SameContent(Cookie left, Cookie right) =>
			WebViewCookieSyncState.HasSameContent(left, right.Value, right.Expires) &&
			left.HttpOnly == right.HttpOnly && left.Secure == right.Secure;

		static Cookie Copy(Cookie cookie, string? domain = null) => new(cookie.Name, cookie.Value, cookie.Path, domain ?? cookie.Domain)
		{
			HttpOnly = cookie.HttpOnly,
			Secure = cookie.Secure,
			Expires = cookie.Expires,
		};

		internal interface IStore
		{
			void Write(Cookie cookie);
			bool TryDelete(Cookie cookie);
			string GetNativeDomain(CookieContainer container, Uri? uri, Cookie cookie) => cookie.Domain;
			void LogRejectedCookie();
		}
	}
}
#endif
