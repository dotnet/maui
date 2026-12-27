using Microsoft.Maui.Graphics;

namespace Microsoft.Maui
{
	/// <summary>
	/// Provides control over the border that a text input or picker control draws around (or under) its content.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Every member returns <see langword="null"/> by default, which means "use the native platform look":
	/// when all members are <see langword="null"/> the control keeps its platform-default border, underline and focus line.
	/// </para>
	/// <para>
	/// As soon as any member returns a value, the platform border is replaced by one drawn by .NET MAUI.
	/// Members that are still <see langword="null"/> then fall back to a platform default
	/// (the theme border color, a thickness of 1 and the native corner radius).
	/// A <see cref="StrokeThickness"/> of 0 removes the border, underline and focus line entirely.
	/// </para>
	/// </remarks>
	public interface IInputBorder
	{
		/// <summary>
		/// Gets the paint used for the border, or <see langword="null"/> to use the platform default.
		/// </summary>
		Paint? Stroke => null;

		/// <summary>
		/// Gets the border thickness in device-independent units, or <see langword="null"/> to use the platform default.
		/// </summary>
		/// <remarks>A value of 0 removes the platform border, underline and focus line.</remarks>
		double? StrokeThickness => null;

		/// <summary>
		/// Gets the radius of each corner of the border and background, or <see langword="null"/> to use the platform default.
		/// </summary>
		CornerRadius? CornerRadius => null;
	}
}
