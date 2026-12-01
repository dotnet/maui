namespace Microsoft.Maui.Controls.BindingSourceGen;

using Microsoft.CodeAnalysis.CSharp;

using static Microsoft.Maui.Controls.BindingSourceGen.UnsafeAccessorsMethodName;


public static class AccessExpressionBuilder
{
	/// <summary>
	/// Extends an expression by accessing the next part of a binding path.
	/// This is used for getter paths (reading values), not for setter assignments.
	/// </summary>
	public static string ExtendExpression(string previousExpression, IPathPart nextPart)
		=> nextPart switch
		{
			Cast { TargetType: var targetType } => $"({previousExpression} as {CastTargetName(targetType)})",
			ConditionalAccess conditionalAccess => ExtendExpression(previousExpression: $"{previousExpression}?", conditionalAccess.Part),
			IndexAccess { Index: int numericIndex } => $"{previousExpression}[{numericIndex}]",
			IndexAccess { Index: EnumIndex enumIndex } => $"{previousExpression}[{EscapeEnumValue(enumIndex.FullyQualifiedEnumValue)}]",
			IndexAccess { Index: string stringIndex } => $"{previousExpression}[{SymbolDisplay.FormatLiteral(stringIndex, quote: true)}]",
			MemberAccess { Kind: AccessorKind.Field, IsGetterAccessible: false } memberAccess => $"{CreateUnsafeFieldAccessorMethodName(memberAccess.MemberName)}({previousExpression})",
			MemberAccess { Kind: AccessorKind.Property, IsGetterAccessible: false } memberAccess => $"{CreateUnsafePropertyAccessorGetMethodName(memberAccess.MemberName)}({previousExpression})",
			MemberAccess memberAccess => $"{previousExpression}.{EscapeMemberName(memberAccess.MemberName)}",
			_ => throw new NotSupportedException($"Unsupported path part type: {nextPart.GetType()}"),
		};

	internal static string EscapeMemberName(string name)
		=> SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : $"@{name}";

	static string EscapeEnumValue(string fullyQualifiedValue)
	{
		var memberStart = fullyQualifiedValue.LastIndexOf('.') + 1;
		return fullyQualifiedValue.Substring(0, memberStart) + EscapeMemberName(fullyQualifiedValue.Substring(memberStart));
	}

	private static string CastTargetName(TypeDescription targetType)
		=> targetType.IsValueType ? $"{targetType.GlobalName}?" : targetType.GlobalName;
}
