namespace Microsoft.Maui.Controls.BindingSourceGen;

using static Microsoft.Maui.Controls.BindingSourceGen.UnsafeAccessorsMethodName;


public static class AccessExpressionBuilder
{
	/// <summary>
	/// Extends an expression by accessing the next part of a binding path.
	/// This is used for getter paths (reading values), not for setter assignments.
	/// </summary>
	public static string ExtendExpression(string previousExpression, IPathPart nextPart, string sourceExpression = "source")
		=> ExtendExpression(previousExpression, nextPart, sourceExpression, null);

	internal static string ExtendExpression(string previousExpression, IPathPart nextPart, string sourceExpression, Func<MethodArgument, string>? formatArgument)
		=> nextPart switch
		{
			Cast { TargetType: var targetType } => $"({previousExpression} as {CastTargetName(targetType)})",
			ConditionalAccess conditionalAccess => ExtendExpression($"{previousExpression}?", conditionalAccess.Part, sourceExpression, formatArgument),
			IndexAccess { Index: int numericIndex } => $"{previousExpression}[{numericIndex}]",
			IndexAccess { Index: EnumIndex enumIndex } => $"{previousExpression}[{enumIndex.FullyQualifiedEnumValue}]",
			IndexAccess { Index: string stringIndex } => $"{previousExpression}[{Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(stringIndex, quote: true)}]",
			MemberAccess { Kind: AccessorKind.Field, IsGetterAccessible: false } memberAccess => $"{CreateUnsafeFieldAccessorMethodName(memberAccess.MemberName)}({previousExpression})",
			MemberAccess { Kind: AccessorKind.Property, IsGetterAccessible: false } memberAccess => $"{CreateUnsafePropertyAccessorGetMethodName(memberAccess.MemberName)}({previousExpression})",
			MemberAccess memberAccess => $"{previousExpression}.{memberAccess.MemberName}",
			MethodCall method => $"{previousExpression}.{method.MethodName}{method.TypeArguments}({(method.Arguments.Length == 0 ? "" : string.Join(", ", method.Arguments.Select(argument => formatArgument?.Invoke(argument) ?? ArgumentExpression(argument, sourceExpression))))})",
			_ => throw new NotSupportedException($"Unsupported path part type: {nextPart.GetType()}"),
		};

	internal static string ArgumentExpression(MethodArgument argument, string sourceExpression)
	{
		var expression = argument.Constant ?? argument.Path.Aggregate(sourceExpression,
			(previous, part) => ExtendExpression(previous, part, sourceExpression));
		return $"({argument.ParameterType})({expression})";
	}

	private static string CastTargetName(TypeDescription targetType)
		=> targetType.IsValueType ? $"{targetType.GlobalName}?" : targetType.GlobalName;
}
