using Microsoft.Maui.Graphics;

namespace Microsoft.Maui
{
	internal static class InputBorderValueExtensions
	{
		/// <summary>The thickness used when a custom border is requested but <see cref="IInputBorder.StrokeThickness"/> is not set.</summary>
		internal const double DefaultStrokeThickness = 1d;

		/// <summary>
		/// Returns <see langword="true"/> when at least one border member is set, meaning the native border must be replaced.
		/// </summary>
		internal static bool HasCustomBorder(this IInputBorder border) =>
			border.GetStroke() is not null ||
			border.GetStrokeThickness() is not null ||
			border.GetCornerRadius() is not null;

		/// <summary>Gets the stroke, treating empty paints as unset.</summary>
		internal static Paint? GetStroke(this IInputBorder border)
		{
			var stroke = border.Stroke;
			return stroke.IsNullOrEmpty() ? null : stroke;
		}

		/// <summary>Gets the stroke thickness, treating negative and non-finite values as unset.</summary>
		internal static double? GetStrokeThickness(this IInputBorder border)
		{
			var thickness = border.StrokeThickness;

			if (thickness is not double value || double.IsNaN(value) || double.IsInfinity(value) || value < 0)
				return null;

			return value;
		}

		/// <summary>Gets the corner radius, treating a radius with any negative or non-finite corner as unset.</summary>
		internal static CornerRadius? GetCornerRadius(this IInputBorder border)
		{
			var radius = border.CornerRadius;

			if (radius is not CornerRadius value || !IsValid(value.TopLeft) || !IsValid(value.TopRight) || !IsValid(value.BottomLeft) || !IsValid(value.BottomRight))
				return null;

			return value;

			static bool IsValid(double corner) => !double.IsNaN(corner) && !double.IsInfinity(corner) && corner >= 0;
		}

		/// <summary>
		/// Gets the thickness to draw once a custom border is active: the set value, otherwise
		/// <see cref="DefaultStrokeThickness"/>.
		/// </summary>
		internal static double GetEffectiveStrokeThickness(this IInputBorder border) =>
			border.GetStrokeThickness() ?? DefaultStrokeThickness;

		/// <summary>
		/// Gets the corner radius to draw once a custom border is active: the set value, otherwise <paramref name="platformDefault"/>.
		/// </summary>
		internal static CornerRadius GetEffectiveCornerRadius(this IInputBorder border, double platformDefault) =>
			border.GetCornerRadius() ?? new CornerRadius(platformDefault);
	}
}
