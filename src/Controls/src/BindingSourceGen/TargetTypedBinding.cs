using System;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Microsoft.Maui.Controls.BindingSourceGen;

/// <summary>
/// The <c>TypedBinding</c> that a <c>SetBinding</c> call creates when the value of the getter is converted, in the
/// generated code, to the type of the target property: the runtime doesn't box a value of another type and convert it
/// on every update, and a <c>BindableProperty&lt;T&gt;</c> target takes the value unboxed.
/// </summary>
/// <param name="TargetType">The type argument of the binding: the type of the target property.</param>
/// <param name="Value">The value of the binding, an expression of <c>getter(source)</c>.</param>
/// <param name="Guard">
/// The condition under which the call creates the binding, or <see langword="null"/> when it always does. Otherwise the
/// call creates the <c>TypedBinding</c> of the type of the getter.
/// </param>
public sealed record TargetTypedBindingDescription(string TargetType, string Value, string? Guard);

/// <summary>Where the type of the target property of a <c>SetBinding</c> call comes from.</summary>
public enum TargetPropertyTypeSource
{
	/// <summary>The field is a <c>BindableProperty&lt;T&gt;</c>.</summary>
	Known,

	/// <summary>The type is inferred from the initializer of a nongeneric field in this compilation.</summary>
	Initializer,

	/// <summary>The type of the CLR property (or static <c>Get</c> method) that the field backs, by naming convention.</summary>
	Guessed,
}

static class TargetTypedBinding
{
	enum Mode
	{
		Default,
		TwoWay,
		OneWay,
		OneWayToSource,
		OneTime,
	}

	/// <summary>
	/// Returns the binding of the type of the target property that the call creates, or <see langword="null"/> when the
	/// call keeps creating the binding of the type of the getter.
	/// </summary>
	public static TargetTypedBindingDescription? Describe(InvocationExpressionSyntax invocation, ITypeSymbol valueType, SemanticModel semanticModel, CancellationToken t)
	{
		if (!IsUsable(valueType) || semanticModel.GetOperation(invocation, t) is not IInvocationOperation operation)
			return null;

		// A converter, a string format, a target null value and a fallback value see or replace the value of the source. The
		// mode is null when it isn't a constant.
		Mode? mode = Mode.Default;
		foreach (var argument in operation.Arguments)
		{
			var isDefault = argument.ArgumentKind == ArgumentKind.DefaultValue;
			var constant = argument.Value.ConstantValue;
			switch (argument.Parameter?.Name)
			{
				case "mode":
					mode = isDefault ? Mode.Default
						: constant is { HasValue: true, Value: int modeValue } && Enum.IsDefined(typeof(Mode), modeValue) ? (Mode)modeValue
						: null;
					break;
				case "converter" or "stringFormat" or "targetNullValue" or "fallbackValue":
					if (!isDefault && constant is not { HasValue: true, Value: null })
						return null;
					break;
			}
		}

		var compilation = semanticModel.Compilation;
		if (compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Internals.TypedBindingBase") is not { } typedBindingBase
			|| typedBindingBase.GetMembers("CanUseGeneratedConversion").Length == 0
			|| semanticModel.GetSymbolInfo(invocation.ArgumentList.Arguments[0].Expression, t).Symbol is not IFieldSymbol { IsStatic: true, IsReadOnly: true } property
			|| GetTargetPropertyType(property, compilation, t) is not var (targetType, source)
			|| !compilation.IsSymbolAccessibleWithin(targetType, compilation.Assembly))
			return null;

		// The binding of the type of the getter already has the type of the target property.
		if (SymbolEqualityComparer.Default.Equals(valueType.WithNullableAnnotation(NullableAnnotation.NotAnnotated), targetType.WithNullableAnnotation(NullableAnnotation.NotAnnotated))
			|| TargetTypeConversion.TryCreate("getter(source)", valueType, targetType, compilation) is not { } convertedValue)
			return null;

		var guards = new System.Collections.Generic.List<string>();
		// A nongeneric readonly field can still be reassigned in its declaring type's static constructor.
		if (source is TargetPropertyTypeSource.Initializer or TargetPropertyTypeSource.Guessed)
			guards.Add($"bindableProperty.ReturnType == typeof({targetType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)})");
		guards.Add("global::Microsoft.Maui.Controls.Internals.TypedBindingBase.CanUseGeneratedConversion(bindableProperty)");

		// Keep runtime write-back conversion so it reports rejected values with the binding's diagnostic context.
		if (mode is not (Mode.OneWay or Mode.OneTime))
		{
			if (mode is not Mode.Default and not null)
				return null;
			guards.Add("!ShouldUseSetter(mode, bindableProperty)");
		}

		return new TargetTypedBindingDescription(
			targetType.WithNullableAnnotation(targetType.IsValueType ? targetType.NullableAnnotation : NullableAnnotation.Annotated)
				.ToDisplayString(ITypeSymbolExtensions.FullyQualifiedNullableFormat),
			convertedValue,
			guards.Count == 0 ? null : string.Join(" && ", guards));
	}

	/// <summary>Infers the type of the bindable property that <paramref name="field"/> holds.</summary>
	public static (ITypeSymbol Type, TargetPropertyTypeSource Source)? GetTargetPropertyType(IFieldSymbol field, Compilation compilation, CancellationToken t)
	{
		if (field.Type is INamedTypeSymbol { IsGenericType: true } fieldType
			&& fieldType.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::Microsoft.Maui.Controls.BindableProperty<T>")
			return IsUsable(fieldType.TypeArguments[0]) ? (fieldType.TypeArguments[0], TargetPropertyTypeSource.Known) : null;

		if (field.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) != "global::Microsoft.Maui.Controls.BindableProperty")
			return null;

		if (GetTypeFromInitializer(field, compilation, depth: 0, t) is { } created)
			return (created, TargetPropertyTypeSource.Initializer);

		// Only a field of a referenced assembly is guessed: its initializer isn't available.
		if (field.DeclaringSyntaxReferences.Length != 0)
			return null;

		const string suffix = "Property";
		if (!field.Name.EndsWith(suffix, StringComparison.Ordinal) || field.Name.Length == suffix.Length)
			return null;

		var name = field.Name.Substring(0, field.Name.Length - suffix.Length);
		for (var type = field.ContainingType; type is not null; type = type.BaseType)
		{
			foreach (var member in type.GetMembers(name))
				if (member is IPropertySymbol { IsStatic: false, IsIndexer: false } property)
					return IsUsable(property.Type) ? (property.Type, TargetPropertyTypeSource.Guessed) : null;
			foreach (var member in type.GetMembers($"Get{name}"))
				if (member is IMethodSymbol { IsStatic: true, Parameters.Length: 1, ReturnsVoid: false } getter)
					return IsUsable(getter.ReturnType) ? (getter.ReturnType, TargetPropertyTypeSource.Guessed) : null;
		}

		return null;
	}

	static bool IsUsable(ITypeSymbol type)
		=> type.TypeKind is not (TypeKind.TypeParameter or TypeKind.Error or TypeKind.Dynamic)
			&& (type switch
			{
				INamedTypeSymbol named => !named.IsUnboundGenericType && named.TypeArguments.All(IsUsable)
					&& (named.ContainingType is null || IsUsable(named.ContainingType)),
				IArrayTypeSymbol array => IsUsable(array.ElementType),
				_ => true,
			});

	// BindableProperty.Create*(name, typeof(X), ...), BindableProperty<T>.Create*(...) and XPropertyKey.BindableProperty.
	static ITypeSymbol? GetTypeFromInitializer(IFieldSymbol field, Compilation compilation, int depth, CancellationToken t)
	{
		if (depth > 1 || field.DeclaringSyntaxReferences.Length != 1
			|| field.DeclaringSyntaxReferences[0].GetSyntax(t) is not VariableDeclaratorSyntax { Initializer.Value: { } initializer }
			|| !compilation.ContainsSyntaxTree(initializer.SyntaxTree))
			return null;

		var operation = compilation.GetSemanticModel(initializer.SyntaxTree).GetOperation(initializer, t);
		while (operation is IConversionOperation conversion)
			operation = conversion.Operand;

		switch (operation)
		{
			case IPropertyReferenceOperation { Property.Name: "BindableProperty", Instance: IFieldReferenceOperation keyField }
				when keyField.Field.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::Microsoft.Maui.Controls.BindablePropertyKey":
				return GetTypeFromInitializer(keyField.Field, compilation, depth + 1, t);
			case IInvocationOperation invocation when invocation.TargetMethod.Name.StartsWith("Create", StringComparison.Ordinal):
				var containingType = invocation.TargetMethod.ContainingType;
				var name = containingType.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
				if (name == "global::Microsoft.Maui.Controls.BindableProperty<T>")
					return IsUsable(containingType.TypeArguments[0]) ? containingType.TypeArguments[0] : null;
				if (name != "global::Microsoft.Maui.Controls.BindableProperty")
					return null;
				var returnType = invocation.Arguments.FirstOrDefault(a => a.Parameter?.Name == "returnType")?.Value;
				while (returnType is IConversionOperation typeConversion)
					returnType = typeConversion.Operand;
				return returnType is ITypeOfOperation { TypeOperand: var type } && IsUsable(type) ? type : null;
			default:
				return null;
		}
	}
}
