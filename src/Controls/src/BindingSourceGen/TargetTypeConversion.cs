using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Microsoft.Maui.Controls.BindingSourceGen;

/// <summary>
/// Converts the value of a binding to the type of its target property, in the generated code, when the runtime would
/// apply exactly the same conversion to the value (<c>BindableProperty.TryConvert</c>).
/// </summary>
/// <remarks>
/// The runtime order is mirrored: the value is kept when its type is the property type; then
/// <c>SimpleConvertTypes</c> (numeric widening and <c>ToString()</c> of primitives); then the known type converters
/// (left to the runtime, except <c>ImageSourceConverter</c>, which reads a string with the same
/// <c>ImageSource.FromFileOrUri</c> as the string operator); then assignability (nothing to convert); then implicit operators
/// or, when the app doesn't look them up with reflection, type converters; then <c>ToStringValueConverter</c> for a
/// <see cref="string"/> property. Of the implicit operators only Color to Brush is converted: <c>BrushTypeConverter</c>
/// applies the same operator. The runtime keeps null in both. Anything else is left to the runtime.
/// </remarks>
public static class TargetTypeConversion
{
	/// <summary>
	/// Whether C# converts a value of type <paramref name="from"/> to <paramref name="to"/> implicitly as the runtime would,
	/// including with a user-defined operator of either type. A value type boxes to a reference type such as <c>object</c>,
	/// as it would in a <c>TypedBinding</c>, but not after an operator.
	/// </summary>
	public static bool CanUseSlimConversion(ITypeSymbol from, ITypeSymbol to, Compilation compilation)
	{
		if (from.TypeKind is TypeKind.Dynamic or TypeKind.Error or TypeKind.TypeParameter
			|| to.TypeKind is TypeKind.Dynamic or TypeKind.Error or TypeKind.TypeParameter)
			return false;

		var conversion = compilation.ClassifyCommonConversion(from, to);
		if (!conversion.IsImplicit
			|| ((conversion.IsIdentity || conversion.IsReference) && !HasCompatibleUpcastNullability(from, to)))
			return false;

		// An operator can have standard conversions on either side; neither may box. An operator of a reference type can
		// turn null into a value, as Color to Brush does, where the runtime keeps null: a TypedBinding converts those.
		return conversion.MethodSymbol is not { } op
			|| (!op.Parameters[0].Type.IsReferenceType && !(op.ReturnType.IsValueType && to.IsReferenceType));
	}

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

	/// <summary>
	/// Returns the conversion of <paramref name="expression"/>, whose static type is <paramref name="fromType"/>, to
	/// <paramref name="toType"/> as the runtime would, or <see langword="null"/> when the conversion is left to the runtime.
	/// </summary>
	public static string? TryCreate(string expression, ITypeSymbol fromType, ITypeSymbol toType, Compilation compilation)
	{
		var from = fromType.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToFQName();
		// ImageSourceConverter reads a string with ImageSource.FromFileOrUri, as the operator does; the runtime keeps null.
		if (IsStringToImageSource(fromType, toType))
			return $"({expression} switch {{ string __value => ({toType.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToFQName()})__value, _ => null }})";

		switch (Classify(fromType, toType, compilation, out var op))
		{
			case Kind.Upcast:
				return expression;
			case Kind.Numeric:
				return $"({toType.ToFQName()}){expression}";
			case Kind.ToStringCall:
				return $"{expression}.ToString()";
			case Kind.UserDefined when IsColorToBrush(fromType, toType):
				// The operator returns the default brush for a null color; the runtime keeps null.
				return $"({expression} switch {{ {from} __value => ({toType.ToFQName()})({op!.Parameters[0].Type.ToFQName()})__value, _ => null }})";
			case Kind.None when toType.SpecialType == SpecialType.System_String && IsToStringValueConverterSource(fromType, compilation):
				return fromType.TypeKind == TypeKind.Enum
					? $"{expression}.ToString()"
					: $"{expression}.ToString(null, global::System.Globalization.CultureInfo.CurrentUICulture)";
			default:
				return null;
		}
	}

	// The runtime's ToStringValueConverter applies when none of the conversions before it does.
	static bool IsToStringValueConverterSource(ITypeSymbol type, Compilation compilation)
	{
		// User formatting must run in the runtime conversion path, not in the binding getter.
		if (type.TypeKind != TypeKind.Enum && type.SpecialType is not (SpecialType.System_Decimal or SpecialType.System_DateTime))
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

	static bool IsStringToImageSource(ITypeSymbol fromType, ITypeSymbol toType)
		=> fromType.SpecialType == SpecialType.System_String
			&& toType.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToFQName() == "global::Microsoft.Maui.Controls.ImageSource";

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
		{
			// A nonsealed reference type can hide a runtime subtype that needs to be unwrapped.
			return (fromType.IsValueType || fromType.IsSealed) && HasCompatibleUpcastNullability(fromType, toType)
				? Kind.Upcast : Kind.None;
		}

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

	// Roslyn classifies reference and boxing conversions without checking nested nullable annotations.
	static bool HasCompatibleUpcastNullability(ITypeSymbol fromType, ITypeSymbol toType)
	{
		if (toType is INamedTypeSymbol { IsGenericType: false, ContainingType: null })
			return true;

		bool Matches(ITypeSymbol type) => SymbolEqualityComparer.Default.Equals(type, toType) && NestedNullabilityAgrees(type, toType);

		for (var type = fromType; type is not null; type = type.BaseType)
			if (Matches(type))
				return true;

		return fromType.AllInterfaces.Any(Matches);
	}

	// Whether the nested annotations of two equal types agree, as the compiler checks them: an oblivious annotation, such as
	// that of a type argument of an attribute read from metadata, agrees with any.
	static bool NestedNullabilityAgrees(ITypeSymbol a, ITypeSymbol b)
	{
		if (a is IArrayTypeSymbol arrayA && b is IArrayTypeSymbol arrayB)
			return Agrees(arrayA.ElementNullableAnnotation, arrayB.ElementNullableAnnotation)
				&& NestedNullabilityAgrees(arrayA.ElementType, arrayB.ElementType);

		if (a is not INamedTypeSymbol namedA || b is not INamedTypeSymbol namedB)
			return true;

		for (var i = 0; i < namedA.TypeArguments.Length; i++)
		{
			if (!Agrees(namedA.TypeArgumentNullableAnnotations[i], namedB.TypeArgumentNullableAnnotations[i])
				|| !NestedNullabilityAgrees(namedA.TypeArguments[i], namedB.TypeArguments[i]))
				return false;
		}

		return namedA.ContainingType is not { } containingA || namedB.ContainingType is not { } containingB
			|| NestedNullabilityAgrees(containingA, containingB);

		static bool Agrees(NullableAnnotation x, NullableAnnotation y)
			=> x == y || x == NullableAnnotation.None || y == NullableAnnotation.None;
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
		=> type.AllInterfaces.Any(static i => i.ToFQName() == "global::Microsoft.Maui.Controls.IWrappedValue");

	static string ToFQName(this ISymbol symbol) => symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
}
