namespace Microsoft.Maui
{
	internal static class CornerRadiusExtensions
	{
		/// <summary>Whether all four corners have the same radius.</summary>
		internal static bool IsUniform(this CornerRadius radius) =>
			radius.TopLeft == radius.TopRight &&
			radius.TopLeft == radius.BottomLeft &&
			radius.TopLeft == radius.BottomRight;

		/// <summary>Whether every corner asks for the platform default (a negative radius).</summary>
		internal static bool IsPlatformDefault(this CornerRadius radius) =>
			radius.TopLeft < 0 &&
			radius.TopRight < 0 &&
			radius.BottomLeft < 0 &&
			radius.BottomRight < 0;

		/// <summary>
		/// Whether the radius can be drawn as a single native radius: the corners are uniform, or every
		/// corner asks for the platform default, even if the negative values differ.
		/// </summary>
		internal static bool IsUniformOrPlatformDefault(this CornerRadius radius) =>
			radius.IsUniform() || radius.IsPlatformDefault();

		/// <summary>Replaces every corner that asks for the platform default (a negative radius) with <paramref name="defaultRadius"/>.</summary>
		internal static CornerRadius WithPlatformDefault(this CornerRadius radius, double defaultRadius) =>
			new CornerRadius(
				radius.TopLeft < 0 ? defaultRadius : radius.TopLeft,
				radius.TopRight < 0 ? defaultRadius : radius.TopRight,
				radius.BottomLeft < 0 ? defaultRadius : radius.BottomLeft,
				radius.BottomRight < 0 ? defaultRadius : radius.BottomRight);
	}
}
