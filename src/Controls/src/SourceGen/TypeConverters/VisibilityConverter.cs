using System;
using Microsoft.CodeAnalysis;

namespace Microsoft.Maui.Controls.SourceGen.TypeConverters;

/// <summary>
/// Compiles strings handled by <c>VisualElement.VisibilityConverter</c> to <see langword="bool"/> literals.
/// </summary>
class VisibilityConverter : ISGTryTypeConverter
{
	public bool TryConvert(string value, ITypeSymbol toType, SourceGenContext context, out string code)
	{
		code = string.Empty;

		if (!IsBoolean(toType))
			return false;

		// Keep in sync with VisualElement.VisibilityConverter.ConvertFrom
		var strValue = value.Trim();
		if (strValue.Equals(bool.TrueString, StringComparison.OrdinalIgnoreCase)
			|| strValue.Equals("visible", StringComparison.OrdinalIgnoreCase))
		{
			code = "true";
			return true;
		}

		if (strValue.Equals(bool.FalseString, StringComparison.OrdinalIgnoreCase)
			|| strValue.Equals("hidden", StringComparison.OrdinalIgnoreCase)
			|| strValue.Equals("collapse", StringComparison.OrdinalIgnoreCase))
		{
			code = "false";
			return true;
		}

		return false;
	}

	static bool IsBoolean(ITypeSymbol type)
		=> type.SpecialType == SpecialType.System_Boolean
			|| type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
				&& nullable.TypeArguments[0].SpecialType == SpecialType.System_Boolean;
}
