// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

#nullable enable

namespace Microsoft.AspNetCore.Components.WebView
{
	internal static class QueryStringHelper
	{
		static readonly char[] s_queryOrFragmentDelimiters = new[] { '?', '#' };

		public static string RemovePossibleQueryString(string? url)
		{
			if (string.IsNullOrEmpty(url))
			{
				return string.Empty;
			}
			var delimiterIndex = url.IndexOfAny(s_queryOrFragmentDelimiters);
			return (delimiterIndex == -1)
				? url
				: url.Substring(0, delimiterIndex);
		}
	}
}
