using System;

namespace Microsoft.Maui
{
	/// <summary>
	/// Convenience extensions so we have a single place to accommodate the fact we have to support .NET Standard 2.0
	/// </summary>
	internal static class StringExtensions
	{
		public static bool ContainsChar(this string toSearch, char character)
		{
			return toSearch.Contains(character, StringComparison.Ordinal);
		}

		public static int IndexOfChar(this string toSearch, char character)
		{
			return toSearch.IndexOf(character, StringComparison.Ordinal);
		}
	}
}