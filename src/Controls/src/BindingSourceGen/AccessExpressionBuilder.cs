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
			ConditionalAccess { Part: AttachedPropertyAccess attached } => $"(({attached.PropertyType.GlobalName}?){previousExpression}?.GetValue({attached.FieldExpression}))",
			ConditionalAccess conditionalAccess => ExtendExpression($"{previousExpression}?", conditionalAccess.Part, sourceExpression, formatArgument),
			IndexAccess index => FormatIndexAccess(previousExpression, index),
			MemberAccess { Kind: AccessorKind.Field, IsGetterAccessible: false } memberAccess => $"{CreateUnsafeFieldAccessorMethodName(memberAccess.MemberName)}({previousExpression})",
			MemberAccess { Kind: AccessorKind.Property, IsGetterAccessible: false } memberAccess => $"{CreateUnsafePropertyAccessorGetMethodName(memberAccess.MemberName)}({previousExpression})",
			MemberAccess memberAccess => $"{previousExpression}.{memberAccess.MemberName}",
			AttachedPropertyAccess attached => $"(({attached.PropertyType}){previousExpression}.GetValue({attached.FieldExpression}))",
			MethodCall method => $"{previousExpression}.{method.MethodName}{method.TypeArguments}({(method.Arguments.Length == 0 ? "" : string.Join(", ", method.Arguments.Select(argument => formatArgument?.Invoke(argument) ?? ArgumentExpression(argument, sourceExpression))))})",
			_ => throw new NotSupportedException($"Unsupported path part type: {nextPart.GetType()}"),
		};

	internal static string FormatIndexAccess(string receiver, IndexAccess index, Func<string, string>? convert = null)
	{
		var value = index.NamedArgumentExpression ?? (index.Index switch
		{
			int numeric => numeric.ToString(System.Globalization.CultureInfo.InvariantCulture),
			EnumIndex enumIndex => enumIndex.FullyQualifiedEnumValue,
			string text => Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(text, quote: true),
			_ => throw new NotSupportedException($"Unsupported index value: {index.Index.GetType()}"),
		});
		if (convert is not null)
			value = convert(value);
		var argument = index.ArgumentName is { } name ? $"{name}: {value}" : value;
		return $"{receiver}[{argument}{index.CallerArguments}]";
	}

	internal static string QualifiedExtensionExpression(string type, MethodCall method, string receiver, IEnumerable<string> arguments)
		=> $"{type}.{method.MethodName}{method.TypeArguments}({string.Join(", ", arguments.Prepend(receiver))})";

	internal static string ArgumentExpression(MethodArgument argument, string sourceExpression)
	{
		var expression = argument.Constant ?? argument.Path.Aggregate(sourceExpression,
			(previous, part) => ExtendExpression(previous, part, sourceExpression));
		return $"({argument.ParameterType})({expression})";
	}

	private static string CastTargetName(TypeDescription targetType)
		=> targetType.IsValueType ? $"{targetType.GlobalName}?" : targetType.GlobalName;
}
