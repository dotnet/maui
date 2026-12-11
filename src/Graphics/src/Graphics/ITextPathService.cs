#nullable enable
namespace Microsoft.Maui.Graphics
{
	/// <summary>
	/// Converts a single line of text into a vector <see cref="PathF"/> made of glyph outlines.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The returned path is a new instance owned by the caller. Draw it with the existing canvas APIs, for example
	/// <see cref="ICanvas.FillPath(PathF, WindingMode)"/>, <see cref="ICanvas.DrawPath(PathF)"/> or
	/// <see cref="ICanvas.ClipPath(PathF, WindingMode)"/>. Use <see cref="WindingMode.NonZero"/> when filling or clipping,
	/// so that glyph counters (such as the inside of "O") and overlapping contours are handled as the font intends.
	/// </para>
	/// <para>
	/// The native <c>PlatformTextPathService</c> uses the same font lookup as the platform canvas.
	/// Use a font name recognized by the platform; aliases registered through <c>ConfigureFonts</c>
	/// are not resolved. Glyph shapes, fallback fonts and metrics can differ between platforms.
	/// </para>
	/// </remarks>
	public interface ITextPathService
	{
		/// <summary>
		/// Creates a path containing the outlines of the glyphs used to render <paramref name="text"/> on a single line.
		/// </summary>
		/// <param name="text">
		/// The text to convert. Line terminators are treated as spaces; text is never wrapped or split into multiple lines.
		/// </param>
		/// <param name="font">The font to use, or <see langword="null"/> to use the platform default font.</param>
		/// <param name="fontSize">
		/// The font size, in the same units as <see cref="ICanvas.FontSize"/>. Accessibility font scaling is not applied.
		/// </param>
		/// <param name="origin">The point of the line that is placed at (0,0) in the returned path.</param>
		/// <returns>
		/// A new path. It is empty when <paramref name="text"/> is <see langword="null"/>, empty or only white space.
		/// Glyphs that do not expose vector outlines (for example bitmap color emoji) contribute no geometry.
		/// </returns>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="fontSize"/> is not a positive finite number, or <paramref name="origin"/> is not a defined value.
		/// </exception>
		PathF GetTextPath(string? text, IFont? font, float fontSize, TextPathOrigin origin = TextPathOrigin.TopLeft);
	}
}
