#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Microsoft.Maui
{
	static class WebUtils
	{
		static readonly char[] s_queryOrFragmentDelimiters = new[] { '?', '#' };

		internal static string RemovePossibleQueryString(string? url)
		{
			if (string.IsNullOrEmpty(url))
			{
				return string.Empty;
			}

			var indexOfQueryString = url.IndexOfAny(s_queryOrFragmentDelimiters);
			return (indexOfQueryString == -1)
				? url
				: url.Substring(0, indexOfQueryString);
		}

		/// <summary>
		/// Resolves a request URI against an app origin to produce a validated relative path.
		/// </summary>
		internal static string? ResolveRelativePath(Uri appOriginUri, Uri requestUri)
		{
			if (!appOriginUri.IsBaseOf(requestUri))
				return null;

			var relativePath = appOriginUri.MakeRelativeUri(requestUri).ToString();

			if (!Storage.FileSystemUtils.IsValidRelativePath(relativePath))
				return null;

			return relativePath ?? string.Empty;
		}

		internal static Dictionary<string, string> ParseQueryString(Uri uri, bool includeFragment = true)
		{
			var parameters = new Dictionary<string, string>(StringComparer.Ordinal);

			if (uri == null)
				return parameters;

			// Note: Uri.Query starts with a '?'
			if (!string.IsNullOrEmpty(uri.Query))
				UnpackParameters(uri.Query.AsSpan(1), parameters);

			if (includeFragment)
			{
				// Note: Uri.Fragment starts with a '#'
				if (!string.IsNullOrEmpty(uri.Fragment))
					UnpackParameters(uri.Fragment.AsSpan(1), parameters);
			}

			return parameters;
		}

		// The following method is a port of the logic found in https://source.dot.net/#Microsoft.AspNetCore.WebUtilities/src/Shared/QueryStringEnumerable.cs
		// but refactored such that it:
		//
		// 1. avoids the IEnumerable overhead that isn't needed (the ASP.NET logic was clearly designed that way to offer a public API whereas we don't need that)
		// 2. avoids the use of unsafe code
		internal static void UnpackParameters(ReadOnlySpan<char> query, Dictionary<string, string> parameters)
		{
			Span<char> stackBuffer = stackalloc char[256];

			while (!query.IsEmpty)
			{
				int delimeterIndex = query.IndexOf('&');
				ReadOnlySpan<char> segment;

				if (delimeterIndex >= 0)
				{
					segment = query.Slice(0, delimeterIndex);
					query = query.Slice(delimeterIndex + 1);
				}
				else
				{
					segment = query;
					query = default;
				}

				// If it's nonempty, emit it
				if (!segment.IsEmpty)
				{
					var equalIndex = segment.IndexOf('=');

					if (equalIndex >= 0)
					{
						var name = Uri.UnescapeDataString(segment.Slice(0, equalIndex));
						var value = segment.Slice(equalIndex + 1);

						if (value.Contains('+'))
						{
							var buffer = value.Length <= stackBuffer.Length ? stackBuffer.Slice(0, value.Length) : new char[value.Length];
							value.Replace(buffer, '+', ' ');
							parameters[name] = Uri.UnescapeDataString(buffer);
						}
						else
						{
							parameters[name] = Uri.UnescapeDataString(value);
						}
					}
					else
					{
						parameters[Uri.UnescapeDataString(segment)] = string.Empty;
					}
				}
			}
		}

		internal static Uri EscapeUri(Uri uri)
		{
			if (uri == null)
				throw new ArgumentNullException(nameof(uri));

			var idn = new global::System.Globalization.IdnMapping();
			return new Uri(uri.Scheme + "://" + idn.GetAscii(uri.Authority) + uri.PathAndQuery + uri.Fragment);
		}

		internal static bool CanHandleCallback(Uri expectedUrl, Uri callbackUrl)
		{
			if (expectedUrl is null || callbackUrl is null ||
				!expectedUrl.IsAbsoluteUri || !callbackUrl.IsAbsoluteUri)
				return false;

			if (!callbackUrl.Scheme.Equals(expectedUrl.Scheme, StringComparison.OrdinalIgnoreCase))
				return false;

			if (!string.IsNullOrEmpty(expectedUrl.Host))
			{
				if (!callbackUrl.Host.Equals(expectedUrl.Host, StringComparison.OrdinalIgnoreCase))
					return false;

				if (callbackUrl.Port != expectedUrl.Port)
					return false;
			}

			if (!string.IsNullOrEmpty(expectedUrl.AbsolutePath) && expectedUrl.AbsolutePath != "/" &&
				!callbackUrl.AbsolutePath.Equals(expectedUrl.AbsolutePath, StringComparison.Ordinal))
				return false;

			return true;
		}

#if __IOS__ || __TVOS__ || __MACOS__
        internal static Foundation.NSUrl GetNativeUrl(Uri uri)
        {
            try
            {
                return new Foundation.NSUrl(uri.OriginalString);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Unable to create a native URL from the original value ({ex.GetType().Name}); retrying with the absolute value.");
                return new Foundation.NSUrl(uri.AbsoluteUri);
            }
        }
#endif
	}
}
