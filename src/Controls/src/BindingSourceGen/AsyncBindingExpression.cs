using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Microsoft.Maui.Controls.BindingSourceGen;

/// <summary>Instruments the dependencies read by an explicit async expression, including reads after an await.</summary>
public static class AsyncBindingExpression
{
	public const string ContextParameterName = "__mauiAsyncContext";

	public static ExpressionSyntax Rewrite(ExpressionSyntax expression, SemanticModel semanticModel, string contextName)
		=> (ExpressionSyntax)new DependencyRewriter(semanticModel, contextName).Visit(expression)!;

	sealed class DependencyRewriter(SemanticModel model, string contextName) : CSharpSyntaxRewriter
	{
		readonly Stack<string> _conditionalReceivers = new();

		public override SyntaxNode? VisitConditionalAccessExpression(ConditionalAccessExpressionSyntax node)
		{
			var receiver = (ExpressionSyntax)Visit(node.Expression)!;
			var local = $"__mauiConditional{node.SpanStart}";
			_conditionalReceivers.Push(local);
			var branch = (ExpressionSyntax)Visit(node.WhenNotNull)!;
			_conditionalReceivers.Pop();
			var resultType = model.GetTypeInfo(node).Type!;
			var format = SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
				SymbolDisplayFormat.FullyQualifiedFormat.MiscellaneousOptions | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
			var typeName = resultType.ToDisplayString(format);
			return SyntaxFactory.ParseExpression($"(({receiver}) is {{ }} {local} ? ({typeName})({branch}) : default({typeName}))");
		}

		public override SyntaxNode? VisitMemberBindingExpression(MemberBindingExpressionSyntax node)
			=> SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
				Track(SyntaxFactory.IdentifierName(_conditionalReceivers.Peek()), node.Name.Identifier.ValueText), node.Name);

		public override SyntaxNode? VisitElementBindingExpression(ElementBindingExpressionSyntax node)
			=> SyntaxFactory.ElementAccessExpression(Track(SyntaxFactory.IdentifierName(_conditionalReceivers.Peek()), "Item[]"),
				(BracketedArgumentListSyntax)Visit(node.ArgumentList)!);

		public override SyntaxNode? VisitMemberAccessExpression(MemberAccessExpressionSyntax node)
		{
			var symbol = model.GetSymbolInfo(node).Symbol;
			if (symbol is INamedTypeSymbol type)
				return SyntaxFactory.ParseExpression(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).WithTriviaFrom(node);
			if (symbol is { IsStatic: true, ContainingType: { } containingType })
				return SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
					SyntaxFactory.ParseExpression(containingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)),
					(SimpleNameSyntax)Visit(node.Name)!).WithTriviaFrom(node);

			var receiver = (ExpressionSyntax)Visit(node.Expression)!;
			if (symbol is IPropertySymbol or IFieldSymbol or IMethodSymbol)
				receiver = Track(receiver, symbol.Name);
			return node.WithExpression(receiver).WithName((SimpleNameSyntax)Visit(node.Name)!);
		}

		public override SyntaxNode? VisitIdentifierName(IdentifierNameSyntax node)
		{
			if (node.Parent is MemberAccessExpressionSyntax { Name: var name } && ReferenceEquals(name, node))
				return node;
			var symbol = model.GetSymbolInfo(node).Symbol;
			if (symbol is INamedTypeSymbol type)
				return SyntaxFactory.ParseName(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).WithTriviaFrom(node);
			if (symbol is { IsStatic: true, ContainingType: { } containingType })
				return SyntaxFactory.ParseExpression($"{containingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{node.Identifier}").WithTriviaFrom(node);
			return node;
		}

		public override SyntaxNode? VisitElementAccessExpression(ElementAccessExpressionSyntax node)
		{
			var rewritten = (ElementAccessExpressionSyntax)base.VisitElementAccessExpression(node)!;
			return rewritten.WithExpression(Track(rewritten.Expression, "Item[]"));
		}

		public override SyntaxNode? VisitInvocationExpression(InvocationExpressionSyntax node)
			=> node.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" }
				? node
				: base.VisitInvocationExpression(node);

		ExpressionSyntax Track(ExpressionSyntax receiver, string propertyName)
			=> SyntaxFactory.InvocationExpression(
				SyntaxFactory.ParseExpression($"{contextName}.Listen"),
				SyntaxFactory.ArgumentList(SyntaxFactory.SeparatedList(new[]
				{
					SyntaxFactory.Argument(receiver.WithoutTrivia()),
					SyntaxFactory.Argument(SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(propertyName))),
				})));
	}
}
