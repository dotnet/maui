using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.Maui.Graphics;
using static Microsoft.Maui.Controls.SourceGen.GeneratorHelpers;

namespace Microsoft.Maui.Controls.SourceGen.TypeConverters;

/// <summary>
/// Compiles solid color strings handled by <c>BrushTypeConverter</c>: named colors use the cached immutable
/// <c>Brush.X</c> brushes, other colors <c>new SolidColorBrush(...)</c>. Gradients and other strings fall back to the runtime converter.
/// </summary>
class BrushConverter : ISGTryTypeConverter
{
	public bool TryConvert(string value, ITypeSymbol toType, SourceGenContext context, out string code)
	{
		code = string.Empty;

		var solidColorBrushType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.SolidColorBrush");
		if (solidColorBrushType is null || !context.Compilation.HasImplicitConversion(solidColorBrushType, toType))
			return false;

		// Keep in sync with BrushTypeConverter.ConvertFrom. The runtime uses culture-sensitive prefix checks,
		// so only printable ASCII is compiled, for which they behave like ordinal comparisons.
		var strValue = value.Trim();
		if (!IsPrintableAscii(strValue)
			|| strValue.IndexOf("gradient", StringComparison.OrdinalIgnoreCase) >= 0)
			return false;

		// "rgb..."/"hsl..." strings are parsed as colors; other strings only when they contain no '.'
		// (otherwise the runtime either parses "Color.X" or returns a brush without a color).
		var isColorFunction = strValue.StartsWith("rgb", StringComparison.Ordinal)
			|| strValue.StartsWith("hsl", StringComparison.Ordinal);
		if (!isColorFunction && strValue.IndexOf('.') >= 0)
			return false;

		if (TryGetNamedColorField(strValue, context) is { } colorsField
			&& GetCachedBrush(colorsField.Name, solidColorBrushType, context) is { } cachedBrush)
		{
			// Named colors share the cached immutable brush (e.g. Brush.Transparent) instead of allocating one per element.
			code = $"{cachedBrush.ContainingType.ToFQDisplayString()}.{cachedBrush.Name}";
			return true;
		}

		if (!TryGetColor(strValue, context, out var color))
			return false;

		code = $"new {solidColorBrushType.ToFQDisplayString()}({color})";
		return true;
	}

	static IPropertySymbol? GetCachedBrush(string colorName, INamedTypeSymbol solidColorBrushType, SourceGenContext context)
		=> context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Brush")
			?.GetMembers(colorName)
			.OfType<IPropertySymbol>()
			.FirstOrDefault(p => p.IsStatic && p.IsPublic() && SymbolEqualityComparer.Default.Equals(p.Type, solidColorBrushType));

	// Same results as Color.Parse, which creates a new Color for parsed values and returns the shared Colors field for names.
	static bool TryGetColor(string value, SourceGenContext context, out string color)
	{
		color = string.Empty;
		var colorType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Graphics.Color");
		if (colorType is null)
			return false;

		if (ColorUtils.TryParse(value, out float red, out float green, out float blue, out float alpha))
		{
			color = $"new {colorType.ToFQDisplayString()}({FormatInvariant(red)}f, {FormatInvariant(green)}f, {FormatInvariant(blue)}f, {FormatInvariant(alpha)}f) /* {value.Replace("*/", "* /")} */";
			return true;
		}

		var colorsField = TryGetNamedColorField(value, context);
		if (colorsField is null)
			return false;

		color = $"{colorsField.ContainingType.ToFQDisplayString()}.{colorsField.Name}";
		return true;
	}

	// Named colors are only reached when ColorUtils can't parse the value, so check that first.
	static IFieldSymbol? TryGetNamedColorField(string value, SourceGenContext context)
	{
		if (ColorUtils.TryParse(value, out _, out _, out _, out _))
			return null;

		var colorType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Graphics.Color");
		return context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Graphics.Colors")
			?.GetMembers()
			.OfType<IFieldSymbol>()
			.FirstOrDefault(f => f.IsPublic() && f.IsStatic && f.IsReadOnly
				&& SymbolEqualityComparer.Default.Equals(f.Type, colorType)
				&& string.Equals(f.Name, value, StringComparison.OrdinalIgnoreCase));
	}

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
