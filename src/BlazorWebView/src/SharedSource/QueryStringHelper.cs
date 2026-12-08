// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the Apache License, Version 2.0. See License.txt in the project root for license information.

#nullable enable

using System;

namespace Microsoft.AspNetCore.Components.WebView
{
	internal static class QueryStringHelper
	{
		public static string RemovePossibleQueryString(string? url)
		{
			if (string.IsNullOrEmpty(url))
			{
				return string.Empty;
			}
			var indexOfQueryString = url.IndexOf('?', StringComparison.Ordinal);
			var indexOfFragment = url.IndexOf('#', StringComparison.Ordinal);
			var indexOfSuffix = indexOfQueryString == -1
				? indexOfFragment
				: indexOfFragment == -1 ? indexOfQueryString : Math.Min(indexOfQueryString, indexOfFragment);
			return (indexOfSuffix == -1)
				? url
				: url.Substring(0, indexOfSuffix);
		}
	}
}
