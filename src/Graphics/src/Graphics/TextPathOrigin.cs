namespace Microsoft.Maui.Graphics
{
	/// <summary>
	/// Specifies which point of a line of text is placed at (0,0) in a path created by <see cref="ITextPathService"/>.
	/// </summary>
	/// <remarks>
	/// In both cases the horizontal origin is the start of the line's first advance. Glyph outlines can extend
	/// to the left of this point, above the top of the line or below the baseline.
	/// </remarks>
	public enum TextPathOrigin
	{
		/// <summary>The top of the line box, as reported by the native text layout.</summary>
		TopLeft = 0,

		/// <summary>The baseline of the line. Ascending glyph outlines have negative y coordinates.</summary>
		Baseline = 1,
	}
}
