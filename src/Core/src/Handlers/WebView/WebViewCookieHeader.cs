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
			int firstSeparator = attributes.IndexOf(';');
			var pair = firstSeparator < 0 ? attributes : attributes[..firstSeparator];
			int valueStart = pair.IndexOf('=') + 1;
			if (valueStart == 0)
				return null;
			var name = pair[..(valueStart - 1)].Trim();
			var value = pair[valueStart..].Trim();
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

				var attributeName = attribute[..equals].TrimEnd();
				if (!attributeName.Equals("Path", StringComparison.OrdinalIgnoreCase))
					continue;
				var attributeValue = attribute[(equals + 1)..].Trim();
				if (attributeValue.Contains(',') && attributeValue[0] == '/')
				{
					path = attributeValue;
					int offset = header.Length - attributes.Length;
					// Android supplies a single record. Prevent the .NET list parser from
					// taking a literal path comma as the start of a second record.
					record = string.Concat(header.AsSpan(0, offset), " Path=/", header.AsSpan(end < 0 ? header.Length : offset + end));
				}
			}

			string? literalValue = null;
			if (value.Contains(',') && value[0] != '"')
			{
				literalValue = value.ToString();
				record = string.Concat(record.AsSpan(0, valueStart), MaskValueCommas(literalValue),
					firstSeparator < 0 ? ReadOnlySpan<char>.Empty : record.AsSpan(firstSeparator));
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
			if (!name.SequenceEqual(cookie.Name.AsSpan()))
				return null;
			if (literalValue is not null)
				cookie.Value = literalValue;
			if (!path.IsEmpty)
				cookie.Path = path.ToString();
			// Chromium serializes both scopes with Domain; only domain cookies have a leading dot.
			return cookie;
		}

		// Validate the rest of an unquoted value without treating its commas as delimiters.
		internal static string MaskValueCommas(string value) => value.Length > 0 && value[0] == '"' ? value : value.Replace(',', '_');
	}
}
#endif
