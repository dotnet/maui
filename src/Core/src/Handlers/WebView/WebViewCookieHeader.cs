#if NET
using System;
using System.Net;

namespace Microsoft.Maui.Handlers
{
	internal static class WebViewCookieHeader
	{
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
			return cookie;
		}
	}
}
#endif
