using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Microsoft.Maui.Controls.BindingSourceGen;

/// <summary>
/// Converts the value of a binding to the type of its target property, in the generated code, when the runtime would
/// apply exactly the same conversion to the value (<c>BindableProperty.TryConvert</c>), and converts the value of the
/// target back to the type of the source as the runtime would (<c>BindingExpressionHelper.TryConvert</c>).
/// </summary>
/// <remarks>
/// The runtime order is mirrored: the value is kept when its type is the property type; then
/// <c>SimpleConvertTypes</c> (numeric widening and <c>ToString()</c> of primitives); then the known type converters
/// (left to the runtime); then assignability (nothing to convert); then implicit operators or, when the app doesn't
/// look them up with reflection, type converters; then <c>ToStringValueConverter</c> for a <see cref="string"/> property.
/// Of the implicit operators only Color to Brush is converted: <c>BrushTypeConverter</c> applies the same operator.
/// Anything else is left to the runtime.
/// </remarks>
public static class TargetTypeConversion
{
	// BindableProperty.SimpleConvertTypes, without the targets that Convert.ChangeType rejects at runtime
	// (char to floating point and decimal), which C# would accept.
	static readonly Dictionary<SpecialType, SpecialType[]> s_simpleConvertTypes = new()
	{
		[SpecialType.System_SByte] = [SpecialType.System_String, SpecialType.System_Int16, SpecialType.System_Int32, SpecialType.System_Int64, SpecialType.System_Single, SpecialType.System_Double, SpecialType.System_Decimal],
		[SpecialType.System_Byte] = [SpecialType.System_String, SpecialType.System_Int16, SpecialType.System_UInt16, SpecialType.System_Int32, SpecialType.System_UInt32, SpecialType.System_UInt64, SpecialType.System_Single, SpecialType.System_Double, SpecialType.System_Decimal],
		[SpecialType.System_Int16] = [SpecialType.System_String, SpecialType.System_Int32, SpecialType.System_Int64, SpecialType.System_Single, SpecialType.System_Double, SpecialType.System_Decimal],
		[SpecialType.System_UInt16] = [SpecialType.System_String, SpecialType.System_Int32, SpecialType.System_UInt32, SpecialType.System_Int64, SpecialType.System_UInt64, SpecialType.System_Single, SpecialType.System_Double, SpecialType.System_Decimal],
		[SpecialType.System_Int32] = [SpecialType.System_String, SpecialType.System_Int64, SpecialType.System_Single, SpecialType.System_Double, SpecialType.System_Decimal],
		[SpecialType.System_UInt32] = [SpecialType.System_String, SpecialType.System_Int64, SpecialType.System_UInt64, SpecialType.System_Single, SpecialType.System_Double, SpecialType.System_Decimal],
		[SpecialType.System_Int64] = [SpecialType.System_String, SpecialType.System_Single, SpecialType.System_Double, SpecialType.System_Decimal],
		[SpecialType.System_Char] = [SpecialType.System_String, SpecialType.System_UInt16, SpecialType.System_Int32, SpecialType.System_UInt32, SpecialType.System_Int64, SpecialType.System_UInt64],
		[SpecialType.System_Single] = [SpecialType.System_String, SpecialType.System_Double],
		[SpecialType.System_UInt64] = [SpecialType.System_String, SpecialType.System_Single, SpecialType.System_Double, SpecialType.System_Decimal],
		[SpecialType.System_Double] = [SpecialType.System_String],
		[SpecialType.System_Boolean] = [SpecialType.System_String],
	};

	// BindableProperty.KnownTypeConverters: the runtime converts to these with a type converter, so they are left to it.
	static readonly string[] s_knownTypeConverterTargets =
	[
		"System.Uri",
		"Microsoft.Maui.Easing",
		"Microsoft.Maui.Graphics.Color",
		"Microsoft.Maui.Controls.ImageSource",
		"System.DateTime",
		"System.TimeSpan",
	];

	const string CurrentCulture = "global::System.Globalization.CultureInfo.CurrentCulture";
	const string ConversionExceptionFilter = "when (__exception is global::System.InvalidCastException or global::System.FormatException or global::System.InvalidOperationException or global::System.OverflowException)";

	/// <summary>
	/// Returns the conversion of <paramref name="expression"/>, whose static type is <paramref name="fromType"/>, to
	/// <paramref name="toType"/> as the runtime would, and its counterpart for the value <c>targetValue</c> that the
	/// binding writes back, or <see langword="null"/> when the conversion is left to the runtime.
	/// </summary>
	public static BindingConversion? TryCreate(string expression, ITypeSymbol fromType, ITypeSymbol toType, Compilation compilation)
	{
		var from = fromType.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToFQName();
		switch (Classify(fromType, toType, compilation, out var op))
		{
			case Kind.Upcast:
				// The runtime converts the value of the target back with Convert.ChangeType: left to it.
				return new BindingConversion(expression, BindingWriteBack.Unsupported, null);
			case Kind.Numeric:
				// Convert.ChangeType(value, sourceType, culture), which the runtime applies to the value of the target.
				return new BindingConversion($"({toType.ToFQName()}){expression}", BindingWriteBack.Statements, $$"""
					try
					{
						value = global::System.Convert.To{{GetConvertMethodSuffix(fromType)}}(targetValue);
					}
					catch (global::System.Exception __exception) {{ConversionExceptionFilter}}
					{
						return;
					}
					""");
			case Kind.ToStringCall:
				// The runtime parses the text with Convert.ChangeType(value, sourceType, culture), except a number that
				// is still being typed.
				var partialNumber = fromType.SpecialType is SpecialType.System_Single or SpecialType.System_Double
					? $$"""
						if (targetValue.EndsWith({{CurrentCulture}}.NumberFormat.NumberDecimalSeparator, global::System.StringComparison.Ordinal)
							|| (targetValue.StartsWith("-0") && double.TryParse(targetValue, global::System.Globalization.NumberStyles.Any, {{CurrentCulture}}, out var __negativeZero) && __negativeZero == 0.0))
						{
							return;
						}

						"""
					: "";
				return new BindingConversion($"{expression}.ToString()", BindingWriteBack.Statements, $$"""
					if (targetValue is null)
					{
						return;
					}

					{{partialNumber}}try
					{
						value = global::System.Convert.To{{GetConvertMethodSuffix(fromType)}}(targetValue, {{CurrentCulture}});
					}
					catch (global::System.Exception __exception) {{ConversionExceptionFilter}}
					{
						return;
					}
					""");
			case Kind.UserDefined when IsColorToBrush(fromType, toType):
				// The operator returns the default brush for a null color; the runtime keeps null. A brush isn't converted
				// back to a color: only null is written back.
				return new BindingConversion(
					$"({expression} switch {{ {from} __value => ({toType.ToFQName()})({op!.Parameters[0].Type.ToFQName()})__value, _ => null }})",
					BindingWriteBack.Statements, NullOnlyWriteBack);
			case Kind.None when toType.SpecialType == SpecialType.System_String && IsToStringValueConverterSource(fromType, compilation):
				var formattable = ImplementsInterface(fromType, compilation.GetTypeByMetadataName("System.IFormattable"));
				string Format(string value) => formattable
					? $"((global::System.IFormattable){value}).ToString(null, global::System.Globalization.CultureInfo.CurrentUICulture)"
					: $"{value}.ToString()";
				if (!fromType.IsValueType)
					return new BindingConversion($"({expression} switch {{ {from} __value => {Format("__value")}, _ => null }})", BindingWriteBack.Statements, NullOnlyWriteBack);

				// Convert.ChangeType parses text only to the primitive types (handled above), decimal and DateTime: an enum,
				// for example, is never converted back.
				return new BindingConversion(Format(expression),
					fromType.SpecialType is SpecialType.System_Decimal or SpecialType.System_DateTime ? BindingWriteBack.Unsupported : BindingWriteBack.Never, null);
			default:
				return null;
		}
	}

	// Convert.ChangeType has no conversion from a brush or a string to these types: only null is written back.
	const string NullOnlyWriteBack = """
		if (targetValue is not null)
		{
			return;
		}

		value = null!;
		""";

	static string GetConvertMethodSuffix(ITypeSymbol type) => type.SpecialType switch
	{
		SpecialType.System_Boolean => "Boolean",
		SpecialType.System_SByte => "SByte",
		SpecialType.System_Byte => "Byte",
		SpecialType.System_Int16 => "Int16",
		SpecialType.System_UInt16 => "UInt16",
		SpecialType.System_Int32 => "Int32",
		SpecialType.System_UInt32 => "UInt32",
		SpecialType.System_Int64 => "Int64",
		SpecialType.System_UInt64 => "UInt64",
		SpecialType.System_Char => "Char",
		SpecialType.System_Single => "Single",
		SpecialType.System_Double => "Double",
		SpecialType.System_Decimal => "Decimal",
		_ => throw new ArgumentOutOfRangeException(nameof(type)),
	};

	// The runtime's ToStringValueConverter applies when none of the conversions before it does.
	static bool IsToStringValueConverterSource(ITypeSymbol type, Compilation compilation)
	{
		// A derived runtime type can declare an operator or a type converter.
		if (type.TypeKind is TypeKind.Error or TypeKind.TypeParameter or TypeKind.Dynamic or TypeKind.Interface or TypeKind.Pointer or TypeKind.FunctionPointer
			|| (!type.IsValueType && !type.IsSealed)
			|| type.SpecialType is SpecialType.System_Object or SpecialType.System_String
			|| IsNullableValueType(type) || IsWrappedValue(type) || type.TypeKind == TypeKind.Delegate)
			return false;

		var stringType = compilation.GetSpecialType(SpecialType.System_String);
		if (GetImplicitOperators(type, stringType).Any() || GetImplicitOperators(stringType, stringType).Any())
			return false;

		var typeConverterAttribute = compilation.GetTypeByMetadataName("System.ComponentModel.TypeConverterAttribute");
		for (var t = type; t is not null; t = t.BaseType)
			if (t.GetAttributes().Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, typeConverterAttribute)))
				return false;

		return true;
	}

	static bool ImplementsInterface(ITypeSymbol type, INamedTypeSymbol? @interface)
		=> @interface is not null && type.AllInterfaces.Contains(@interface, SymbolEqualityComparer.Default);

	// Color is immutable, and its Brush operator returns a Brush for every Color.
	static bool IsColorToBrush(ITypeSymbol fromType, ITypeSymbol toType)
		=> fromType.ToFQName() == "global::Microsoft.Maui.Graphics.Color"
			&& toType.ToFQName() == "global::Microsoft.Maui.Controls.Brush";

	enum Kind
	{
		None,
		Numeric,
		ToStringCall,
		// Already an instance of the target type: nothing to convert.
		Upcast,
		UserDefined,
	}

	static Kind Classify(ITypeSymbol? fromType, ITypeSymbol? toType, Compilation compilation, out IMethodSymbol? op)
	{
		op = null;
		if (fromType is null || toType is null
			|| fromType.TypeKind is TypeKind.Error or TypeKind.TypeParameter or TypeKind.Dynamic
			|| toType.TypeKind is TypeKind.Error or TypeKind.TypeParameter or TypeKind.Dynamic)
			return Kind.None;

		if (SymbolEqualityComparer.Default.Equals(fromType, toType))
			return Kind.None;

		// Nullable values, and OnPlatform<T>/OnIdiom<T> that the runtime unwraps, are left to the runtime.
		if (IsNullableValueType(fromType) || IsWrappedValue(fromType))
			return Kind.None;

		if (s_simpleConvertTypes.TryGetValue(fromType.SpecialType, out var simpleTargets) && Array.IndexOf(simpleTargets, toType.SpecialType) != -1)
			return toType.SpecialType == SpecialType.System_String ? Kind.ToStringCall : Kind.Numeric;

		if (IsKnownTypeConverterTarget(toType))
			return Kind.None;

		var conversion = compilation.ClassifyCommonConversion(fromType, toType);
		if (conversion.IsIdentity)
			return Kind.None;
		if (IsReferenceOrBoxing(conversion, fromType, toType))
			return Kind.Upcast;

		// The runtime doesn't convert reference values to value types with an operator: a null couldn't be stored.
		if (!fromType.IsValueType && toType.IsValueType)
			return Kind.None;

		// A derived runtime type can declare a different operator, or already be assignable to the target.
		if (!fromType.IsValueType && !fromType.IsSealed)
			return Kind.None;

		op = FindRuntimeImplicitOperator(fromType, toType, compilation);
		if (op is null)
			return Kind.None;

		// C# must pick the same operator when the value is first cast to its parameter type.
		var csharp = compilation.ClassifyCommonConversion(op.Parameters[0].Type, toType);
		if (!csharp.IsUserDefined || !csharp.IsImplicit || !SymbolEqualityComparer.Default.Equals(csharp.MethodSymbol, op))
		{
			op = null;
			return Kind.None;
		}

		return Kind.UserDefined;
	}

	// TypeConversionHelper.TryConvertUsingImplicitCastOperator: the operators of the value's type, unless it is string or
	// a simple type, then those of the target type; the parameter must accept the value and the result must be a target.
	static IMethodSymbol? FindRuntimeImplicitOperator(ITypeSymbol fromType, ITypeSymbol toType, Compilation compilation)
	{
		foreach (var onType in new[] { fromType, toType })
		{
			if (onType.SpecialType == SpecialType.System_String || s_simpleConvertTypes.ContainsKey(onType.SpecialType))
				continue;

			var candidates = GetImplicitOperators(onType, toType)
				.Where(m => IsAssignableFrom(m.Parameters[0].Type, fromType, compilation))
				.ToList();

			// The runtime first asks for an exact parameter match, and then takes the first assignable one; when there are
			// several assignable operators the order of reflection isn't something to rely on.
			var exact = candidates.Where(m => SymbolEqualityComparer.Default.Equals(m.Parameters[0].Type, fromType)).ToList();
			if (exact.Count == 1)
				return exact[0];
			if (exact.Count > 1)
				return null;
			if (candidates.Count == 1)
				return candidates[0];
			if (candidates.Count > 1)
				return null;
		}

		return null;
	}

	// Public static op_Implicit methods declared on the type or its base types (BindingFlags.FlattenHierarchy) that
	// return an instance of toType.
	static IEnumerable<IMethodSymbol> GetImplicitOperators(ITypeSymbol onType, ITypeSymbol toType)
	{
		for (var type = onType; type is not null; type = type.BaseType)
		{
			foreach (var member in type.GetMembers("op_Implicit"))
			{
				if (member is IMethodSymbol { MethodKind: MethodKind.Conversion, IsStatic: true, DeclaredAccessibility: Accessibility.Public, Parameters.Length: 1 } method
					&& IsAssignableTo(method.ReturnType, toType))
					yield return method;
			}
		}
	}

	// Type.IsAssignableFrom: identity, reference conversions and boxing; no numeric or user-defined conversions.
	static bool IsAssignableFrom(ITypeSymbol to, ITypeSymbol from, Compilation compilation)
	{
		if (SymbolEqualityComparer.Default.Equals(to, from))
			return true;
		var conversion = compilation.ClassifyCommonConversion(from, to);
		return conversion.IsIdentity || IsReferenceOrBoxing(conversion, from, to);
	}

	// CommonConversion doesn't tell boxing apart: an implicit conversion of a value type to a reference type that isn't
	// numeric, nullable or user-defined is one.
	static bool IsReferenceOrBoxing(CommonConversion conversion, ITypeSymbol from, ITypeSymbol to)
		=> conversion.IsImplicit && !conversion.IsUserDefined
			&& (conversion.IsReference || (from.IsValueType && !to.IsValueType && !conversion.IsNumeric && !conversion.IsNullable));

	static bool IsAssignableTo(ITypeSymbol type, ITypeSymbol toType)
	{
		for (var t = type; t is not null; t = t.BaseType)
			if (SymbolEqualityComparer.Default.Equals(t, toType))
				return true;
		return toType.TypeKind == TypeKind.Interface && type.AllInterfaces.Contains((INamedTypeSymbol)toType, SymbolEqualityComparer.Default);
	}

	static bool IsKnownTypeConverterTarget(ITypeSymbol type)
	{
		var underlying = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : type;
		var name = underlying.ToFQName().Replace("global::", "");
		return Array.IndexOf(s_knownTypeConverterTargets, name) != -1;
	}

	static bool IsNullableValueType(ITypeSymbol type)
		=> type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };

	static bool IsWrappedValue(ITypeSymbol type)
	{
		for (var t = type as INamedTypeSymbol; t is not null; t = t.BaseType)
		{
			var definition = t.OriginalDefinition.ToFQName();
			if (definition is "global::Microsoft.Maui.Controls.OnPlatform<T>" or "global::Microsoft.Maui.Controls.OnIdiom<T>")
				return true;
		}
		return false;
	}

	static string ToFQName(this ISymbol symbol) => symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
}

/// <summary>How a binding with a converted value updates its source.</summary>
public enum BindingWriteBack
{
	/// <summary>The conversion back isn't generated: only bindings that don't update their source are converted.</summary>
	Unsupported,

	/// <summary>The runtime never converts a value of the target type back to the source type: the source isn't updated.</summary>
	Never,

	/// <summary>Statements convert <c>targetValue</c> to <c>value</c>, or return when the source isn't updated.</summary>
	Statements,
}

/// <summary>A conversion of the value of a binding to the type of its target property, and back.</summary>
/// <param name="Value">The converted value.</param>
/// <param name="WriteBack">How the source is updated.</param>
/// <param name="WriteBackStatements">The statements of <see cref="BindingWriteBack.Statements"/>.</param>
public sealed record BindingConversion(string Value, BindingWriteBack WriteBack, string? WriteBackStatements);
