using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Microsoft.Maui.Controls.SourceGen;

/// <summary>
/// Converts a value to the type of the bindable property it is written to, at compile time, when the runtime
/// (<c>BindableProperty.TryConvert</c>) would apply exactly the same conversion. The value then reaches
/// <c>SetValue</c> as an instance of the property type, so the runtime takes its exact-type path and doesn't
/// look up the conversion with reflection, and a strict <c>BindableProperty&lt;T&gt;</c> accepts it.
/// </summary>
/// <remarks>
/// The runtime order is mirrored: the value is kept when its type is the property type; then
/// <c>SimpleConvertTypes</c> (numeric widening and <c>ToString()</c> of primitives); then the known type converters
/// (left to the runtime); then assignability (nothing to convert); then implicit operators, first those of the
/// value's type, then those of the property type. Anything else is left to the runtime unchanged.
/// </remarks>
static class TargetTypeConversion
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

	/// <summary>
	/// Returns an expression that converts <paramref name="expression"/>, whose static type is <paramref name="fromType"/>,
	/// to <paramref name="toType"/>, or <see langword="null"/> when the value doesn't need a conversion or the conversion
	/// is left to the runtime. A <see langword="null"/> value stays <see langword="null"/>, as at runtime.
	/// </summary>
	public static string? TryConvert(string expression, ITypeSymbol? fromType, ITypeSymbol? toType, Compilation compilation, bool forBinding = false)
	{
		var kind = Classify(fromType, toType, compilation, out var op);
		// Returning false from a typed getter applies fallback, not the existing target value.
		// Leave operators that may return null to the binding's runtime conversion.
		if (forBinding && kind == Kind.UserDefined && !op!.ReturnType.IsValueType && !IsColorToBrush(fromType!, toType!))
			return null;

		var to = toType?.ToFQDisplayString();
		switch (kind)
		{
			case Kind.Numeric:
				return $"({to}){expression}";
			case Kind.ToStringCall:
				return $"{expression}.ToString()";
			case Kind.UserDefined when fromType!.IsValueType:
				return $"({to})({op!.Parameters[0].Type.ToFQDisplayString()}){expression}";
			case Kind.UserDefined:
				// A switch arm scopes its pattern variable, so several conversions can share a statement.
				return $"({expression} switch {{ {fromType!.ToFQDisplayString()} __xsgValue => ({to})({op!.Parameters[0].Type.ToFQDisplayString()})__xsgValue, _ => null }})";
			default:
				return null;
		}
	}

	// Color is immutable, and its Brush operator returns a Brush for every Color.
	static bool IsColorToBrush(ITypeSymbol fromType, ITypeSymbol toType)
		=> fromType.ToFQDisplayString() == "global::Microsoft.Maui.Graphics.Color"
			&& toType.ToFQDisplayString() == "global::Microsoft.Maui.Controls.Brush";

	internal static string? TryConvertThemeValue(string expression, ITypeSymbol fromType, ITypeSymbol? toType, Compilation compilation)
	{
		// A theme binding must see updates to a resource's state on every theme application.
		if (toType is null)
			return null;
		if (fromType.SpecialType == SpecialType.System_Object)
			return TryConvertObject(expression, toType, compilation, forTheme: true);
		return IsColorToBrush(fromType, toType) ? TryConvert(expression, fromType, toType, compilation) : null;
	}

	/// <summary>
	/// For a value whose type is only known at runtime (for example a <c>StaticResource</c> defined in another file),
	/// returns an expression that applies the implicit operators of <paramref name="toType"/> to the types they accept,
	/// and leaves every other value, including <see langword="null"/>, unchanged for the runtime.
	/// </summary>
	public static string? TryConvertObject(string expression, ITypeSymbol? toType, Compilation compilation, bool forTheme = false)
	{
		if (toType is null || IsKnownTypeConverterTarget(toType) || toType.SpecialType == SpecialType.System_Object)
			return null;

		var to = toType.ToFQDisplayString();
		var arms = new List<(ITypeSymbol type, IMethodSymbol op)>();
		foreach (var op in GetImplicitOperators(toType, toType))
		{
			var parameterType = op.Parameters[0].Type;
			if (forTheme && !IsColorToBrush(parameterType, toType))
				continue;
			if (parameterType.TypeKind is TypeKind.Interface or TypeKind.TypeParameter
				|| parameterType.SpecialType == SpecialType.System_Object
				|| parameterType is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T }
				|| !parameterType.IsPublicOrVisibleInternal([]))
				continue;

			// The runtime picks the operator of the value's type first: only an arm that the runtime also takes is kept.
			if (Classify(parameterType, toType, compilation, out var chosen) != Kind.UserDefined || !SymbolEqualityComparer.Default.Equals(chosen, op))
				continue;

			arms.Add((parameterType, op));
		}

		// A more derived parameter type would have to come first; such operators don't exist in practice.
		for (int i = 0; i < arms.Count; i++)
			for (int j = 0; j < arms.Count; j++)
				if (i != j && compilation.ClassifyCommonConversion(arms[i].type, arms[j].type) is { IsIdentity: false, IsImplicit: true, IsUserDefined: false })
					return null;

		if (arms.Count == 0)
			return null;

		var code = new System.Text.StringBuilder();
		code.Append('(').Append(expression).Append(" switch { ");
		foreach (var (type, _) in arms)
			code.Append(type.ToFQDisplayString()).Append(" __xsgValue => (object)(").Append(to).Append(")__xsgValue, ");
		code.Append("var __xsgValue => __xsgValue })");
		return code.ToString();
	}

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
		var name = underlying.ToFQDisplayString().Replace("global::", "");
		return Array.IndexOf(s_knownTypeConverterTargets, name) != -1;
	}

	static bool IsNullableValueType(ITypeSymbol type)
		=> type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };

	static bool IsWrappedValue(ITypeSymbol type)
	{
		for (var t = type as INamedTypeSymbol; t is not null; t = t.BaseType)
		{
			var definition = t.OriginalDefinition.ToFQDisplayString();
			if (definition is "global::Microsoft.Maui.Controls.OnPlatform<T>" or "global::Microsoft.Maui.Controls.OnIdiom<T>")
				return true;
		}
		return false;
	}
}
