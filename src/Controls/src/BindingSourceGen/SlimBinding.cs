using System;
using System.CodeDom.Compiler;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Microsoft.Maui.Controls.BindingSourceGen;

/// <summary>How a slim binding takes the getter of a <c>SetBinding</c> call.</summary>
internal enum SlimGetter
{
	/// <summary>The getter returns the type of the property, or converts to a getter of that type by reference.</summary>
	AsIs,

	/// <summary>A lambda calls the getter and converts its value implicitly.</summary>
	Converted,

	/// <summary>A lambda calls the getter and converts its value with a user-defined operator, which isn't called for null.</summary>
	ConvertedPreservingNull,

	/// <summary>A lambda formats the value of the getter with the <c>stringFormat</c> of the call (see <see cref="SlimStringFormat"/>).</summary>
	Formatted,
}

/// <summary>The slim binding that a <c>SetBinding</c> call creates instead of a <c>TypedBinding</c>.</summary>
/// <param name="ValueType">The type of the target property.</param>
/// <param name="Mode">The mode in which the binding updates the target property, which selects its class.</param>
/// <param name="Getter">How the binding takes the getter of the call.</param>
/// <param name="HasSource">
/// Whether the call passes a source, which a <c>SourcedBindingSlim</c> applies the binding to unless it is null.
/// </param>
/// <param name="SetterCastsValue">
/// Whether the setter casts the value of the target back to the type of the getter, and skips a value of another type, as
/// a <c>TypedBinding</c> that can't convert it does.
/// </param>
/// <param name="FormattedValue">The interpolated string that formats <c>getter(source)</c>, for a <see cref="SlimGetter.Formatted"/> getter.</param>
/// <param name="HasConverter">
/// Whether the call passes a converter, which a <c>ConverterBindingSlim</c> applies between the getter and setter, which read
/// and write the getter's type, and the target property.
/// </param>
internal sealed record SlimBindingDescription(TypeDescription ValueType, string Mode, SlimGetter Getter, bool HasSource = false, bool SetterCastsValue = false,
	string? FormattedValue = null, bool HasConverter = false);

/// <summary>The slim bindings that both source generators create: <c>OneWayBindingSlim</c> and the other modes.</summary>
public static class SlimBinding
{
	/// <summary>Whether the referenced Microsoft.Maui.Controls has the slim bindings.</summary>
	public static bool IsAvailable(Compilation compilation)
		=> compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Internals.OneWayBindingSlim`2") is not null;

	/// <summary>Whether the referenced Microsoft.Maui.Controls has the slim bindings with an explicit source.</summary>
	public static bool IsSourceAvailable(Compilation compilation)
		=> compilation.GetTypeByMetadataName(SourcedTypeName) is not null;

	/// <summary>The metadata name of the binding that applies a slim binding to an explicit source.</summary>
	public const string SourcedTypeName = "Microsoft.Maui.Controls.Internals.SourcedBindingSlim";

	/// <summary>Whether the referenced Microsoft.Maui.Controls has the slim bindings with a value converter.</summary>
	public static bool IsConverterAvailable(Compilation compilation)
		=> compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Internals.ConverterBindingSlim`3") is not null;

	/// <summary>
	/// Returns the expression of the binding to assign: <paramref name="binding"/> applied to <paramref name="source"/>, or to
	/// the binding context when the source is null at runtime, as a <c>TypedBinding</c> with a null <c>Source</c> is.
	/// </summary>
	/// <param name="sourceVariable">A name for the source that is unused in the scope of the expression.</param>
	public static string Sourced(string binding, string source, string sourceVariable)
		=> $"{source} is {{ }} {sourceVariable} ? new global::{SourcedTypeName}({binding}, {sourceVariable}) : {binding}";

	/// <summary>
	/// Returns <c>T</c> when the field holds a <c>BindableProperty&lt;T&gt;</c>, which stores its values unboxed: its type, its
	/// <c>[BindableProperty&lt;T&gt;]</c> attribute or its initializer says so. A slim binding can only be assigned to such a
	/// property, so a type inferred from a nongeneric <c>Create</c> or from the CLR property doesn't qualify.
	/// </summary>
	/// <returns><see langword="null"/> when the property can't take a slim binding.</returns>
	public static ITypeSymbol? GetValueType(IFieldSymbol field, Compilation compilation, CancellationToken t = default)
	{
		return TargetTypedBinding.GetTargetPropertyType(field, compilation, t) is { Source: TargetPropertyTypeSource.Known or TargetPropertyTypeSource.Attribute or TargetPropertyTypeSource.TypedInitializer } result
			? result.Type
			: null;
	}

	/// <summary>
	/// Writes <c>new …{Mode}BindingSlim&lt;<paramref name="typeArguments"/>&gt;(…)</c> with the arguments that the mode takes,
	/// followed by <paramref name="close"/>: a OneWayToSource binding doesn't read the source, a OneTime or OneWayToSource
	/// binding doesn't observe it, and only a TwoWay or OneWayToSource binding writes to it.
	/// </summary>
	/// <param name="appendSetter">Writes the setter, followed by the terminator that it's given.</param>
	/// <param name="appendSubscriber">Writes the <c>listenerCount</c> and <c>subscriber</c> arguments.</param>
	/// <param name="converter">
	/// The expressions of the converter and its parameter, for a <c>ConverterBindingSlim</c> of the mode, whose
	/// <paramref name="typeArguments"/> are the source, the getter's and the property's types; <see langword="null"/> for the
	/// binding of the mode, whose <paramref name="typeArguments"/> are the source and the property's types.
	/// </param>
	public static void AppendNew(IndentedTextWriter code, string mode, string typeArguments, string getter,
		Action<string> appendSetter, Action appendSubscriber, string close, (string Converter, string Parameter)? converter = null)
	{
		var reads = mode != "OneWayToSource";
		var writes = mode is "TwoWay" or "OneWayToSource";
		var observes = mode is "TwoWay" or "OneWay";

		if (converter is { } c)
		{
			code.WriteLine($"new global::Microsoft.Maui.Controls.Internals.ConverterBindingSlim<{typeArguments}>(");
			code.Indent++;
			code.WriteLine($"mode: global::Microsoft.Maui.Controls.BindingMode.{mode},");
			code.WriteLine($"converter: {c.Converter},");
			code.WriteLine($"converterParameter: {c.Parameter},");
		}
		else
		{
			code.WriteLine($"new global::Microsoft.Maui.Controls.Internals.{mode}BindingSlim<{typeArguments}>(");
			code.Indent++;
		}
		if (reads)
			code.WriteLine($"getter: {getter}{(writes || observes ? "," : close)}");
		if (writes)
		{
			code.Write("setter: ");
			appendSetter(observes ? "," : close);
		}
		if (observes)
		{
			appendSubscriber();
			code.WriteLine(close);
		}
		code.Indent--;
	}

	/// <summary>
	/// Returns the slim binding that a <c>SetBinding</c> call creates: one that passes nothing but a getter, a setter, a source
	/// and a mode that the generator can resolve, to a property whose value type the getter converts to implicitly.
	/// </summary>
	/// <param name="valueType">The type of the value of the getter.</param>
	/// <returns><see langword="null"/> when the call creates a <c>TypedBinding</c>.</returns>
	internal static SlimBindingDescription? Describe(InvocationExpressionSyntax invocation, ITypeSymbol valueType, SemanticModel semanticModel, bool enabledNullable, CancellationToken t)
	{
		var compilation = semanticModel.Compilation;
		if (!IsAvailable(compilation)
			|| semanticModel.GetOperation(invocation, t) is not IInvocationOperation { TargetMethod.TypeArguments.Length: 2 } call
			|| !SymbolEqualityComparer.Default.Equals(call.TargetMethod.TypeArguments[1], valueType))
			return null;

		ITypeSymbol? targetType = null;
		IFieldSymbol? field = null;
		string? mode = null;
		var hasSource = false;
		var hasSetter = false;
		var hasConverter = false;
		var hasConverterParameter = false;
		string? stringFormat = null;
		foreach (var argument in call.Arguments)
		{
			switch (argument.Parameter?.Name)
			{
				case "self" or "getter":
					break;
				case "setter":
					hasSetter = true;
					break;
				case "targetProperty":
					(targetType, field) = GetTargetProperty(argument.Value, compilation, t);
					break;
				case "mode" when argument.ArgumentKind != ArgumentKind.DefaultValue:
					// A mode that isn't a constant needs a TypedBinding, which resolves it when it's applied.
					if (argument.Value.ConstantValue is not { HasValue: true, Value: int value } || value is < 0 or > 4)
						return null;
					// Null for BindingMode.Default, which resolves to the default mode of the property.
					mode = BindablePropertyDefaultBindingMode.ToName(value);
					break;
				// A source that isn't a literal null wraps the binding.
				case "source" when argument.ArgumentKind != ArgumentKind.DefaultValue && !IsDefaultNull(argument):
					if (!IsSourceAvailable(compilation))
						return null;
					hasSource = true;
					break;
				// A converter that isn't a literal null is applied by a ConverterBindingSlim.
				case "converter" when argument.ArgumentKind != ArgumentKind.DefaultValue && !IsDefaultNull(argument):
					if (!IsConverterAvailable(compilation))
						return null;
					hasConverter = true;
					break;
				case "converterParameter" when argument.ArgumentKind != ArgumentKind.DefaultValue && !IsDefaultNull(argument):
					hasConverterParameter = true;
					break;
				// A constant string format is compiled into the getter.
				case "stringFormat" when argument.Value.ConstantValue is { HasValue: true, Value: string format }:
					stringFormat = format;
					break;
				// A string format that isn't a constant, a fallback or a target-null value needs a TypedBinding. A literal null is
				// the default of the parameter.
				default:
					if (argument.ArgumentKind != ArgumentKind.DefaultValue && !IsDefaultNull(argument))
						return null;
					break;
			}
		}

		// A parameter is only passed to a converter.
		if (targetType is null || !compilation.IsSymbolAccessibleWithin(targetType, compilation.Assembly) || (hasConverterParameter && !hasConverter))
			return null;

		mode ??= field is null ? null : BindablePropertyDefaultBindingMode.Get(field, compilation);
		if (mode is null)
			return null;

		// The converter converts the value of the getter to the property's type, and back to the getter's type for the setter.
		// The runtime formats the converted value, which a getter of the source's value can't. A OneWayToSource binding doesn't
		// format.
		if (hasConverter)
		{
			return stringFormat is null || mode == "OneWayToSource"
				? new SlimBindingDescription(targetType.WithNullableAnnotation(targetType.IsReferenceType ? NullableAnnotation.Annotated : targetType.NullableAnnotation)
					.CreateTypeDescription(enabledNullable), mode, SlimGetter.AsIs, hasSource, HasConverter: true)
				: null;
		}

		// The format applies to the values that a binding writes to its target: a OneWayToSource binding ignores it, and a
		// TwoWay binding, which would write the formatted value back, needs a TypedBinding. The runtime converts the formatted
		// string to a property of another type.
		if (stringFormat is not null && mode != "OneWayToSource")
		{
			return mode is "OneWay" or "OneTime"
				&& targetType.SpecialType is SpecialType.System_String or SpecialType.System_Object
				&& SlimStringFormat.TryCompile(stringFormat, valueType, "getter(source)") is { } formatted
				? new SlimBindingDescription(targetType.WithNullableAnnotation(NullableAnnotation.NotAnnotated).CreateTypeDescription(enabledNullable),
					mode, SlimGetter.Formatted, hasSource, FormattedValue: formatted)
				: null;
		}

		if (SymbolEqualityComparer.Default.Equals(valueType, targetType))
			return new SlimBindingDescription(valueType.CreateTypeDescription(enabledNullable), mode, SlimGetter.AsIs, hasSource);

		var conversion = compilation.ClassifyCommonConversion(valueType, targetType);
		if (!conversion.IsImplicit)
			return null;

		// A value of the target is written back when it's an instance of the getter's type, or null, which is what a
		// TypedBinding takes without converting it. The caller's setter delegate takes only the getter's type.
		if (mode is not ("OneWay" or "OneTime"))
		{
			return !hasSetter && WritesBackByReference(valueType, conversion)
				? new SlimBindingDescription(targetType.WithNullableAnnotation(valueType.NullableAnnotation).CreateTypeDescription(enabledNullable), mode, SlimGetter.AsIs, hasSource, SetterCastsValue: true)
				: null;
		}

		// A Func<TSource, TValue> is a Func<TSource, TProperty> when TValue converts to TProperty by reference.
		var getter = valueType.IsReferenceType && conversion.IsReference ? SlimGetter.AsIs
			: valueType.IsReferenceType && conversion.IsUserDefined ? SlimGetter.ConvertedPreservingNull
			: SlimGetter.Converted;
		var type = targetType.WithNullableAnnotation(getter == SlimGetter.ConvertedPreservingNull ? NullableAnnotation.Annotated : valueType.NullableAnnotation);
		return new SlimBindingDescription(type.CreateTypeDescription(enabledNullable), mode, getter, hasSource);
	}

	/// <summary>
	/// Whether a binding can write a value of the target back to a source of type <paramref name="valueType"/> by casting it:
	/// the value converts to the target by reference, and the runtime converts a value of the target to the source type only
	/// when it's an instance of it, or null. It converts other values to a string or a primitive type.
	/// </summary>
	public static bool WritesBackByReference(ITypeSymbol valueType, CommonConversion conversion)
		=> conversion.IsImplicit && conversion.IsReference
			&& valueType is { IsReferenceType: true, SpecialType: not SpecialType.System_String }
			&& valueType.TypeKind is not (TypeKind.TypeParameter or TypeKind.Error or TypeKind.Dynamic);

	// Whether the argument is a constant null, such as `converter: null`, for a parameter whose default value is null.
	static bool IsDefaultNull(IArgumentOperation argument)
		=> argument.Parameter is { HasExplicitDefaultValue: true, ExplicitDefaultValue: null }
			&& argument.Value.ConstantValue is { HasValue: true, Value: null };

	// The value type of the target property, and its field, which a BindableProperty<T> that isn't a field doesn't have.
	static (ITypeSymbol? Type, IFieldSymbol? Field) GetTargetProperty(IOperation argument, Compilation compilation, CancellationToken t)
	{
		while (argument is IConversionOperation { IsImplicit: true } conversion)
			argument = conversion.Operand;

		if (argument is IFieldReferenceOperation { Field: { IsStatic: true, IsReadOnly: true } field })
			return GetValueType(field, compilation, t) is { } fieldType ? (fieldType, field) : (null, null);

		return argument.Type is INamedTypeSymbol { IsGenericType: true } property
			&& property.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::Microsoft.Maui.Controls.BindableProperty<T>"
			&& property.TypeArguments[0] is { TypeKind: not (TypeKind.TypeParameter or TypeKind.Error or TypeKind.Dynamic) } type
			? (type, null)
			: (null, null);
	}
}
