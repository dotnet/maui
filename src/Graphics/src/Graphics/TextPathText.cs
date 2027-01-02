#if !NETSTANDARD
#nullable enable
using System;

namespace Microsoft.Maui.Graphics
{
	static class TextPathText
	{
		/// <summary>
		/// Validates <see cref="ITextPathService.GetTextPath"/> arguments and returns the single line to convert,
		/// or an empty string when there is nothing to draw.
		/// </summary>
		internal static string Prepare(string? text, float fontSize, TextPathOrigin origin)
		{
			if (!float.IsFinite(fontSize) || fontSize <= 0)
				throw new ArgumentOutOfRangeException(nameof(fontSize), fontSize, "Font size must be a positive finite number.");

			if (origin is not (TextPathOrigin.TopLeft or TextPathOrigin.Baseline))
				throw new ArgumentOutOfRangeException(nameof(origin), origin, "Unknown text path origin.");

			if (string.IsNullOrWhiteSpace(text))
				return string.Empty;

			// Multiline layout is out of scope. ReplaceLineEndings returns the same instance when there is nothing to replace.
			return text.ReplaceLineEndings(" ");
		}
	}
}
#endif
