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

		internal static Paint? GetDrawableStroke(this IInputBorder border)
		{
			var stroke = border.GetStroke();
			if (stroke is not GradientPaint gradient)
				return stroke;

			var stops = gradient.GradientStops;
			var coloredCount = 0;
			Color? firstColor = null;
			foreach (var stop in stops)
			{
				if (stop?.Color is not { } color)
					continue;

				firstColor ??= color;
				coloredCount++;
			}

			if (coloredCount == 0)
				return null;
			if (coloredCount == 1)
				return new SolidPaint(firstColor);
			if (coloredCount == stops.Length)
				return stroke;

			// Don't change the caller's paint as its unresolved stops may be populated later.
			var coloredStops = new PaintGradientStop[coloredCount];
			var index = 0;
			foreach (var stop in stops)
			{
				if (stop?.Color is not null)
					coloredStops[index++] = stop;
			}

			return gradient switch
			{
				LinearGradientPaint linear => new LinearGradientPaint(coloredStops, linear.StartPoint, linear.EndPoint),
				RadialGradientPaint radial => new RadialGradientPaint(coloredStops, radial.Center, radial.Radius),
				_ => stroke,
			};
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
