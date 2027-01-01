#if NET
using System;
using System.Net;

namespace Microsoft.Maui.Handlers
{
	internal static class WebViewCookieHeader
	{
		internal static bool ContainsName(string header, string name)
		{
			var pairs = header.AsSpan();
			foreach (var range in pairs.Split(';'))
			{
				var pair = pairs[range];
				int equals = pair.IndexOf('=');
				if (equals >= 0 && pair[..equals].Trim().SequenceEqual(name.AsSpan()))
					return true;
			}

			return false;
		}

		internal static string GetNativeDomain(CookieContainer container, Uri? uri, Cookie cookie)
		{
			var domain = cookie.Domain;
			if (Uri.CheckHostName(domain) != UriHostNameType.Dns || domain[0] == '.')
				return domain;

			if (uri is not null && !string.Equals(uri.IdnHost, domain, StringComparison.OrdinalIgnoreCase) &&
				!string.Equals(uri.Host, domain, StringComparison.OrdinalIgnoreCase))
				return "." + domain;

			// Cookie doesn't expose whether Domain was set explicitly. Check whether
			// this same managed cookie applies to a child host, without any network I/O.
			var childUri = uri is null
				? new UriBuilder(cookie.Secure ? Uri.UriSchemeHttps : Uri.UriSchemeHttp, "m." + domain) { Path = cookie.Path }.Uri
				: new UriBuilder(uri) { Host = "m." + domain }.Uri;
			foreach (Cookie candidate in container.GetCookies(childUri))
			{
				if (ReferenceEquals(candidate, cookie))
					return "." + domain;
			}

			return domain;
		}

		internal static Cookie? Parse(Uri uri, string header)
		{
			var path = ReadOnlySpan<char>.Empty;
			var attributes = header.AsSpan();
			var record = header;
			int separator;
			while ((separator = attributes.IndexOf(';')) >= 0)
			{
				attributes = attributes[(separator + 1)..];
				int end = attributes.IndexOf(';');
				var attribute = (end < 0 ? attributes : attributes[..end]).Trim();
				int equals = attribute.IndexOf('=');
				if (equals < 0)
					continue;

				var name = attribute[..equals].TrimEnd();
				if (!name.Equals("Path", StringComparison.OrdinalIgnoreCase))
					continue;
				var value = attribute[(equals + 1)..].Trim();
				if (value.Contains(',') && value[0] == '/')
				{
					path = value;
					int offset = header.Length - attributes.Length;
					// Android supplies a single record. Prevent the .NET list parser from
					// taking a literal path comma as the start of a second record.
					record = string.Concat(header.AsSpan(0, offset), " Path=/", header.AsSpan(end < 0 ? header.Length : offset + end));
				}
			}

			var parser = new CookieContainer(1, 1, int.MaxValue);
			try
			{
				parser.SetCookies(uri, record);
			}
			catch (CookieException)
			{
				return null;
			}
			var cookies = parser.GetCookies(uri);
			if (cookies.Count != 1)
				return null;
			var cookie = cookies[0];
			if (!path.IsEmpty)
				cookie.Path = path.ToString();
			// Chromium serializes both scopes with Domain; only domain cookies have a leading dot.
			return cookie;
		}
	}
}
#endif
