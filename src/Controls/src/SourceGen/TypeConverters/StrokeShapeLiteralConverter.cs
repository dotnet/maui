using System;
using System.Globalization;
using Microsoft.CodeAnalysis;
using static Microsoft.Maui.Controls.SourceGen.GeneratorHelpers;

namespace Microsoft.Maui.Controls.SourceGen.TypeConverters;

/// <summary>
/// Compiles the simple shapes handled by <c>StrokeShapeTypeConverter</c> (for example <c>RoundRectangle 20</c>).
/// Each use creates a new shape, as the runtime converter does. Shapes with point lists or path data fall back to the runtime converter.
/// </summary>
class StrokeShapeLiteralConverter : ISGTryTypeConverter
{
	public bool TryConvert(string value, ITypeSymbol toType, SourceGenContext context, out string code)
	{
		code = string.Empty;

		// Keep in sync with StrokeShapeTypeConverter.ConvertFrom. The runtime uses culture-sensitive
		// case-insensitive prefix checks, so only printable ASCII is compiled.
		var strValue = value.Trim();
		if (!IsPrintableAscii(strValue))
			return false;

		if (StartsWith(strValue, "Ellipse"))
			return TryCreate("Ellipse", null, toType, context, out code);

		if (StartsWith(strValue, "Line"))
			return !HasArguments(strValue) && TryCreate("Line", null, toType, context, out code);

		if (StartsWith(strValue, "Path"))
			return !HasArguments(strValue) && TryCreate("Path", null, toType, context, out code);

		if (StartsWith(strValue, "Polygon"))
			return !HasArguments(strValue) && TryCreate("Polygon", null, toType, context, out code);

		if (StartsWith(strValue, "Polyline"))
			return !HasArguments(strValue) && TryCreate("Polyline", null, toType, context, out code);

		if (StartsWith(strValue, "Rectangle"))
			return TryCreate("Rectangle", null, toType, context, out code);

		var cornerRadiusType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.CornerRadius");
		if (cornerRadiusType is null)
			return false;
		var cornerRadiusTypeName = cornerRadiusType.ToFQDisplayString();

		if (StartsWith(strValue, "RoundRectangle"))
		{
			var parts = strValue.Split([' '], 2);
			var cornerRadius = $"new {cornerRadiusTypeName}()";
			if (parts.Length > 1 && !TryConvertCornerRadius(parts[1], cornerRadiusTypeName, out cornerRadius))
				return false;

			return TryCreate("RoundRectangle", cornerRadius, toType, context, out code);
		}

		// The runtime accepts a plain number as the corner radius of a RoundRectangle (used by CSS).
		if (double.TryParse(strValue, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out double radius))
			return TryCreate("RoundRectangle", $"new {cornerRadiusTypeName}({FormatInvariant(radius)})", toType, context, out code);

		return false;
	}

	static bool TryCreate(string shapeName, string? cornerRadius, ITypeSymbol toType, SourceGenContext context, out string code)
	{
		code = string.Empty;
		var shapeType = context.Compilation.GetTypeByMetadataName($"Microsoft.Maui.Controls.Shapes.{shapeName}");
		if (shapeType is null || !context.Compilation.HasImplicitConversion(shapeType, toType))
			return false;

		code = cornerRadius is null
			? $"new {shapeType.ToFQDisplayString()}()"
			: $"new {shapeType.ToFQDisplayString()} {{ CornerRadius = {cornerRadius} }}";
		return true;
	}

	// Same results as CornerRadiusTypeConverter.ConvertFrom; returns false where the runtime would throw.
	static bool TryConvertCornerRadius(string value, string cornerRadiusTypeName, out string code)
	{
		code = string.Empty;
		var strValue = value.Trim();

		if (strValue.IndexOf(',') >= 0)
		{
			var parts = strValue.Split(',');
			if (parts.Length == 4
				&& TryParse(parts[0], out double tl)
				&& TryParse(parts[1], out double tr)
				&& TryParse(parts[2], out double bl)
				&& TryParse(parts[3], out double br))
			{
				code = New(tl, tr, bl, br);
				return true;
			}

			if (parts.Length > 1 && parts.Length < 4 && TryParse(parts[0], out double l))
			{
				code = New(l);
				return true;
			}
		}
		else if (strValue.IndexOf(' ') >= 0)
		{
			var parts = strValue.Split(' ');
			if (parts.Length == 2
				&& TryParse(parts[0], out double t)
				&& TryParse(parts[1], out double b))
			{
				code = New(t, b, b, t);
				return true;
			}

			if (parts.Length == 3
				&& TryParse(parts[0], out double tl)
				&& TryParse(parts[1], out double trbl)
				&& TryParse(parts[2], out double br))
			{
				code = New(tl, trbl, trbl, br);
				return true;
			}

			if (parts.Length == 4
				&& TryParse(parts[0], out tl)
				&& TryParse(parts[1], out double tr)
				&& TryParse(parts[2], out double bl)
				&& TryParse(parts[3], out br))
			{
				code = New(tl, tr, bl, br);
				return true;
			}
		}
		else if (TryParse(strValue, out double l))
		{
			code = New(l);
			return true;
		}

		return false;

		string New(params double[] values)
		{
			var args = new string[values.Length];
			for (var i = 0; i < values.Length; i++)
				args[i] = FormatInvariant(values[i]);
			return $"new {cornerRadiusTypeName}({string.Join(", ", args)})";
		}

		static bool TryParse(string s, out double result)
			=> double.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out result);
	}

	static bool StartsWith(string value, string prefix)
		=> value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);

	// The runtime splits on the first space and only uses the default shape when there is nothing after it.
	static bool HasArguments(string value)
		=> value.IndexOf(' ') >= 0;

	static bool IsPrintableAscii(string value)
	{
		foreach (var c in value)
		{
			if (c < 0x20 || c > 0x7E)
				return false;
		}
		return true;
	}
}
