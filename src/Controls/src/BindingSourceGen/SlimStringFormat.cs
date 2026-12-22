using System;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Microsoft.Maui.Controls.BindingSourceGen;

/// <summary>
/// Compiles the <c>StringFormat</c> of a binding into the getter of a slim binding: an interpolated string that formats the
/// value as <c>string.Format(format, value)</c> does in <c>BindingBase.GetSourceValue</c>, with the current culture, and
/// formats null as an empty string.
/// </summary>
/// <remarks>
/// The runtime catches a <see cref="FormatException"/>, logs it and gives the target the unformatted value, which a getter
/// that returns a string can't. Only a format that can't throw is compiled: a single item <c>{0}</c>, with an optional
/// alignment and a format clause that the value's type accepts. A value of a type that may be <see cref="IFormattable"/> at
/// runtime takes a format clause only when its type is known: the clause is checked by formatting a sample value of that
/// type here, since numeric, date and enumeration types reject a format regardless of the value. Anything else keeps a
/// <c>TypedBinding</c>.
/// </remarks>
public static class SlimStringFormat
{
	/// <summary>
	/// Returns an interpolated string expression that formats <paramref name="value"/>, of type <paramref name="valueType"/>, as
	/// <c>string.Format(<paramref name="format"/>, value)</c> would, or <see langword="null"/> when the format could throw.
	/// </summary>
	public static string? TryCompile(string format, ITypeSymbol valueType, string value)
	{
		var code = new StringBuilder("$\"");
		var literal = new StringBuilder();
		var items = 0;
		for (var i = 0; i < format.Length; i++)
		{
			var c = format[i];
			if (c == '}')
			{
				if (i + 1 < format.Length && format[i + 1] == '}')
				{
					literal.Append('}');
					i++;
					continue;
				}
				return null;
			}
			if (c != '{')
			{
				literal.Append(c);
				continue;
			}
			if (i + 1 < format.Length && format[i + 1] == '{')
			{
				literal.Append('{');
				i++;
				continue;
			}

			var end = format.IndexOf('}', i + 1);
			if (end < 0 || ++items > 1 || !TryParseItem(format.Substring(i + 1, end - i - 1), out var alignment, out var clause)
				|| (clause is not null && !AcceptsFormat(valueType, clause)))
				return null;

			AppendLiteral(code, literal);
			code.Append('{').Append(NeedsParentheses(value) ? $"({value})" : value);
			if (alignment is not null)
				code.Append(',').Append(alignment);
			if (clause is not null)
				code.Append(':').Append(clause);
			code.Append('}');
			i = end;
		}

		if (items != 1)
			return null;

		AppendLiteral(code, literal);
		return code.Append('"').ToString();
	}

	// "0", "0,-10", "0:N2" or "0,5:N2". The runtime accepts more (spaces, leading zeros), which keeps a TypedBinding.
	static bool TryParseItem(string item, out string? alignment, out string? clause)
	{
		alignment = null;
		clause = null;
		var colon = item.IndexOf(':');
		if (colon >= 0)
		{
			clause = item.Substring(colon + 1);
			item = item.Substring(0, colon);
			// The format clause is copied into a C# interpolated string, where these would need escaping.
			if (clause.Length == 0 || clause.IndexOfAny(['{', '"', '\\']) >= 0 || HasControlCharacter(clause))
				return false;
		}

		var comma = item.IndexOf(',');
		if (comma >= 0)
		{
			alignment = item.Substring(comma + 1);
			item = item.Substring(0, comma);
			var digits = alignment.StartsWith("-", StringComparison.Ordinal) ? alignment.Substring(1) : alignment;
			// The runtime rejects a width of a million or more.
			if (digits.Length is 0 or > 6 || !AllDigits(digits))
				return false;
		}

		return item == "0";
	}

	static bool AcceptsFormat(ITypeSymbol type, string clause)
	{
		if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
			type = nullable.TypeArguments[0];

		if (type.TypeKind == TypeKind.Enum)
			return clause.Length == 1 && "GgDdXxFf".IndexOf(clause[0]) >= 0;

		if (GetSample(type) is { } sample)
		{
			try
			{
				_ = string.Format(CultureInfo.InvariantCulture, "{0:" + clause + "}", sample);
				return true;
			}
			catch (FormatException)
			{
				return false;
			}
		}

		// A type that isn't IFormattable, and has no subtype that could be, ignores the format.
		return type.SpecialType == SpecialType.System_String
			|| (type.IsSealed || type.IsValueType) && type.TypeKind is TypeKind.Class or TypeKind.Struct
				&& !type.AllInterfaces.Any(static i => i.ToDisplayString() == "System.IFormattable");
	}

	static object? GetSample(ITypeSymbol type)
	{
		var name = type.SpecialType switch
		{
			SpecialType.System_Boolean or SpecialType.System_Char or SpecialType.System_SByte or SpecialType.System_Byte
				or SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Int32 or SpecialType.System_UInt32
				or SpecialType.System_Int64 or SpecialType.System_UInt64 or SpecialType.System_Single or SpecialType.System_Double
				or SpecialType.System_Decimal or SpecialType.System_DateTime => "System." + type.MetadataName,
			_ when type is INamedTypeSymbol { ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true }, Name: "DateTimeOffset" or "TimeSpan" or "Guid" or "DateOnly" or "TimeOnly" } named
				&& named.ContainingAssembly.Identity.Name is "System.Runtime" or "System.Private.CoreLib" or "mscorlib" or "netstandard"
				=> "System." + named.Name,
			_ => null,
		};
		// A type that the generator's runtime doesn't have keeps a TypedBinding.
		return name is not null && Type.GetType(name) is { } runtimeType ? Activator.CreateInstance(runtimeType) : null;
	}

	static void AppendLiteral(StringBuilder code, StringBuilder literal)
	{
		if (literal.Length == 0)
			return;
		var quoted = SymbolDisplay.FormatLiteral(literal.ToString(), quote: true);
		code.Append(quoted.Substring(1, quoted.Length - 2).Replace("{", "{{").Replace("}", "}}"));
		literal.Clear();
	}

	// An expression that contains a ':' or a '?' would end the interpolation hole early.
	static bool NeedsParentheses(string value)
	{
		foreach (var c in value)
			if (!(char.IsLetterOrDigit(c) || c is '_' or '.'))
				return true;
		return false;
	}

	static bool AllDigits(string text)
	{
		foreach (var c in text)
			if (c is < '0' or > '9')
				return false;
		return true;
	}

	static bool HasControlCharacter(string text)
	{
		foreach (var c in text)
			if (char.IsControl(c))
				return true;
		return false;
	}
}
