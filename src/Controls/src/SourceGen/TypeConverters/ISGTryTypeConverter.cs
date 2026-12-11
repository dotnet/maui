using Microsoft.CodeAnalysis;

namespace Microsoft.Maui.Controls.SourceGen.TypeConverters;

/// <summary>
/// A source generator converter that compiles only the strings for which it can reproduce the
/// runtime type converter's result exactly. For any other string the caller emits the runtime
/// type converter call, so behavior (including runtime exceptions) is unchanged.
/// </summary>
interface ISGTryTypeConverter
{
	/// <summary>
	/// Tries to convert a XAML string value to a C# expression.
	/// </summary>
	/// <param name="value">The raw string value from XAML.</param>
	/// <param name="toType">The target type of the conversion.</param>
	/// <param name="context">The source generation context.</param>
	/// <param name="code">The generated C# expression when the conversion succeeds.</param>
	/// <returns><see langword="true"/> if the value was compiled; <see langword="false"/> to fall back to the runtime type converter.</returns>
	bool TryConvert(string value, ITypeSymbol toType, SourceGenContext context, out string code);
}
