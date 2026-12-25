namespace Microsoft.Maui.Controls.BindingSourceGen;

using Microsoft.CodeAnalysis.CSharp;
using static Microsoft.Maui.Controls.BindingSourceGen.UnsafeAccessorsMethodName;


public static class AccessExpressionBuilder
{
	/// <summary>
	/// Extends an expression by accessing the next part of a binding path.
	/// </summary>
	public static string ExtendExpression(string previousExpression, IPathPart nextPart)
		=> nextPart switch
		{
			Cast { TargetType: var targetType } => $"({previousExpression} as {CastTargetName(targetType)})",
			ConditionalAccess conditionalAccess => ExtendExpression(previousExpression: $"{previousExpression}?", conditionalAccess.Part),
			IndexAccess indexAccess => $"{previousExpression}[{FormatIndex(indexAccess.Index)}]",
			MemberAccess { Kind: AccessorKind.Field, IsGetterAccessible: false } memberAccess => $"{CreateUnsafeFieldAccessorMethodName(memberAccess.MemberName)}({previousExpression})",
			MemberAccess { Kind: AccessorKind.Property, IsGetterAccessible: false } memberAccess => $"{CreateUnsafePropertyAccessorGetMethodName(memberAccess.MemberName)}({previousExpression})",
			MemberAccess memberAccess => $"{previousExpression}.{memberAccess.MemberName}",
			_ => throw new NotSupportedException($"Unsupported path part type: {nextPart.GetType()}"),
		};

	private static string FormatIndex(object index) =>
		index switch
		{
			EnumIndex { FullyQualifiedEnumValue: string enumValue } => enumValue,
			string stringIndex => SyntaxFactory.Literal(stringIndex).Text,
			char charIndex => SyntaxFactory.Literal(charIndex).Text,
			bool boolIndex => boolIndex ? "true" : "false",
			int numericIndex => SyntaxFactory.Literal(numericIndex).Text,
			uint numericIndex => SyntaxFactory.Literal(numericIndex).Text,
			long numericIndex => SyntaxFactory.Literal(numericIndex).Text,
			ulong numericIndex => SyntaxFactory.Literal(numericIndex).Text,
			float numericIndex when float.IsNaN(numericIndex) => "float.NaN",
			float.PositiveInfinity => "float.PositiveInfinity",
			float.NegativeInfinity => "float.NegativeInfinity",
			float numericIndex => SyntaxFactory.Literal(numericIndex).Text,
			double numericIndex when double.IsNaN(numericIndex) => "double.NaN",
			double.PositiveInfinity => "double.PositiveInfinity",
			double.NegativeInfinity => "double.NegativeInfinity",
			double numericIndex => $"{SyntaxFactory.Literal(numericIndex).Text}D",
			decimal numericIndex => SyntaxFactory.Literal(numericIndex).Text,
			_ => throw new NotSupportedException($"Unsupported index type: {index.GetType()}"),
		};

	private static string CastTargetName(TypeDescription targetType)
		=> targetType.IsValueType ? $"{targetType.GlobalName}?" : targetType.GlobalName;
}
