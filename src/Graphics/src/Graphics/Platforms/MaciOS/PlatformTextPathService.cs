#nullable enable
using System;
using CoreGraphics;
using CoreText;
using Foundation;

namespace Microsoft.Maui.Graphics.Platform
{
	/// <summary>
	/// An Apple platform implementation of <see cref="ITextPathService"/> based on CoreText glyph runs and outlines.
	/// </summary>
	/// <remarks>
	/// Fonts are resolved by name with the same rules as <see cref="PlatformCanvas"/>, and bold and italic are applied as
	/// symbolic traits. Use the service registered in a .NET MAUI app to resolve <c>ConfigureFonts</c> aliases and numeric weights.
	/// </remarks>
	public sealed class PlatformTextPathService : ITextPathService
	{
		/// <inheritdoc/>
		public PathF GetTextPath(string? text, IFont? font, float fontSize, TextPathOrigin origin = TextPathOrigin.TopLeft)
		{
			var line = TextPathText.Prepare(text, fontSize, origin);
			if (line.Length == 0)
				return new PathF();

			// Both factories create a new CTFont owned by this method.
			using var requestedFont = font?.ToCTFont(fontSize) ?? FontExtensions.GetDefaultCTFont(fontSize);

			var traits = (CTFontSymbolicTraits)0;
			if (font?.Weight >= FontWeights.Bold)
				traits |= CTFontSymbolicTraits.Bold;
			if (font?.StyleType is FontStyleType.Italic or FontStyleType.Oblique)
				traits |= CTFontSymbolicTraits.Italic;

			// Returns null when the family has no face with the requested traits; the requested font is used instead.
			using var styledFont = traits == 0 ? null : requestedFont.WithSymbolicTraits(fontSize, traits, traits);

			return CreateTextPath(line, styledFont ?? requestedFont, origin);
		}

		/// <summary>Converts a prepared, non-empty single line. The caller keeps ownership of <paramref name="font"/>.</summary>
		internal static PathF CreateTextPath(string line, CTFont font, TextPathOrigin origin)
		{
			var path = new PathF();

			using var attributedString = new NSAttributedString(line, new CTStringAttributes { Font = font });
			using var ctLine = new CTLine(attributedString);

			// CoreText uses a y-up coordinate space with the baseline at y = 0.
			nfloat baseline = 0;
			if (origin == TextPathOrigin.TopLeft)
			{
				ctLine.GetTypographicBounds(out var ascent, out _, out _);
				baseline = ascent;
			}

			var converter = new GraphicsExtensions.PathConverter(path);
			foreach (var run in ctLine.GetGlyphRuns())
			{
				using (run)
				{
					AppendRun(run, font, baseline, converter);
				}
			}

			return path;
		}

		static void AppendRun(CTRun run, CTFont font, nfloat baseline, GraphicsExtensions.PathConverter converter)
		{
			var glyphs = run.GetGlyphs();
			if (glyphs.Length == 0)
				return;

			var positions = run.GetPositions();

			// Runs can use a fallback font for characters that the requested font does not contain.
			// GetAttributes() wraps a new NSDictionary peer, and its Font getter returns a new CTFont
			// wrapper; this method owns and releases both. CTStringAttributes itself is not disposable.
			var attributes = run.GetAttributes();
			CTFont? attributedFont = null;

			try
			{
				attributedFont = attributes?.Font;
				var runFont = attributedFont ?? font;

				for (var i = 0; i < glyphs.Length && i < positions.Length; i++)
				{
					// Flip the y-up glyph outline and place it on the baseline in the top-left based PathF space.
					var transform = new CGAffineTransform(1, 0, 0, -1, positions[i].X, baseline - positions[i].Y);

					// Glyphs without vector outlines (for example bitmap emoji) return null.
					using var glyphPath = runFont.GetPathForGlyph(glyphs[i], ref transform);
					if (glyphPath is null || glyphPath.IsEmpty)
						continue;

					glyphPath.Apply(converter.ApplyCGPathFunction);
				}
			}
			finally
			{
				if (attributedFont is not null && !ReferenceEquals(attributedFont, font))
					attributedFont.Dispose();

				attributes?.Dictionary.Dispose();
			}
		}
	}
}
