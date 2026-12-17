namespace Microsoft.Maui.Controls.BindingSourceGen;

using static Microsoft.Maui.Controls.BindingSourceGen.UnsafeAccessorsMethodName;


public static class AccessExpressionBuilder
{
	/// <summary>
	/// Extends an expression by accessing the next part of a binding path.
	/// This is used for getter paths (reading values), not for setter assignments.
	/// </summary>
	public static string ExtendExpression(string previousExpression, IPathPart nextPart, string sourceExpression = "source")
		=> nextPart switch
		{
			Cast { TargetType: var targetType } => $"({previousExpression} as {CastTargetName(targetType)})",
			ConditionalAccess { Part: AttachedPropertyAccess attached } => $"(({LiftedTypeName(attached.PropertyType)}){previousExpression}?.GetValue({attached.FieldExpression}))",
			ConditionalAccess conditionalAccess => ExtendExpression($"{previousExpression}?", conditionalAccess.Part, sourceExpression),
			IndexAccess { Index: int numericIndex } => $"{previousExpression}[{numericIndex}]",
			IndexAccess { Index: EnumIndex enumIndex } => $"{previousExpression}[{enumIndex.FullyQualifiedEnumValue}]",
			IndexAccess { Index: string stringIndex } => $"{previousExpression}[\"{stringIndex}\"]",
			MemberAccess { Kind: AccessorKind.Field, IsGetterAccessible: false } memberAccess => $"{CreateUnsafeFieldAccessorMethodName(memberAccess.MemberName)}({previousExpression})",
			MemberAccess { Kind: AccessorKind.Property, IsGetterAccessible: false } memberAccess => $"{CreateUnsafePropertyAccessorGetMethodName(memberAccess.MemberName)}({previousExpression})",
			MemberAccess memberAccess => $"{previousExpression}.{memberAccess.MemberName}",
			AttachedPropertyAccess attached => $"(({attached.PropertyType}){previousExpression}.GetValue({attached.FieldExpression}))",
			MethodCall method => $"{previousExpression}.{method.MethodName}{method.TypeArguments}({(method.Arguments.Length == 0 ? "" : string.Join(", ", method.Arguments.Select(argument => ArgumentExpression(argument, sourceExpression))))})",
			_ => throw new NotSupportedException($"Unsupported path part type: {nextPart.GetType()}"),
		};

	private static string ArgumentExpression(MethodArgument argument, string sourceExpression)
	{
		var expression = argument.Constant ?? argument.Path.Aggregate(sourceExpression,
			(previous, part) => ExtendExpression(previous, part, sourceExpression));
		return $"({argument.ParameterType})({expression})";
	}

	private static string LiftedTypeName(TypeDescription type)
		=> type.IsValueType && !type.IsNullable ? $"{type.GlobalName}?" : type.ToString();

	private static string CastTargetName(TypeDescription targetType)
		=> targetType.IsValueType ? $"{targetType.GlobalName}?" : targetType.GlobalName;
}
