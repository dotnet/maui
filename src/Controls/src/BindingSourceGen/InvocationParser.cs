using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Microsoft.Maui.Controls.BindingSourceGen;

internal class InvocationParser
{
	private readonly GeneratorSyntaxContext _context;

	internal InvocationParser(GeneratorSyntaxContext context)
	{
		_context = context;
	}

	private class InterceptedMethodsNames
	{
		internal const string SetBinding = nameof(SetBinding);
		internal const string Create = nameof(Create);
	}

	internal Result<InterceptedMethodType> ParseInvocation(InvocationExpressionSyntax invocationSyntax, CancellationToken t)
	{
		var methodName = BindingSourceGenerator.GetInvokedMethodName(invocationSyntax.Expression)?.Identifier.Text;

		return methodName switch
		{
			InterceptedMethodsNames.SetBinding => VerifyCorrectOverloadSetBinding(invocationSyntax, t),
			InterceptedMethodsNames.Create => VerifyCorrectOverloadBindingCreate(invocationSyntax, t),
			_ => throw new NotSupportedException()
		};
	}

	private Result<InterceptedMethodType> VerifyCorrectOverloadBindingCreate(InvocationExpressionSyntax invocation, CancellationToken t)
	{
		var symbol = _context.SemanticModel.GetSymbolInfo(invocation.Expression).Symbol;
		if (symbol is not null)
		{
			// If the symbol is available, ensure it is the expected method.
			if (symbol is not IMethodSymbol methodSymbol
				|| methodSymbol.Name != "Create"
				|| (methodSymbol.ContainingType?.Name != "Binding" && methodSymbol.ContainingType?.Name != "BindingBase")
				|| methodSymbol.ContainingType?.ContainingNamespace.ToDisplayString() is not "Microsoft.Maui.Controls")
			{
				return Result<InterceptedMethodType>.Failure(DiagnosticsFactory.SuboptimalSetBindingOverload(invocation.GetLocation()));
			}
		}
		else
		{
			// It is not possible to resolve the method symbol when the bindable object (the first argument or the object that the extension method
			// is called on) is referenced by a field that will be generated via XamlG based on the x:Name attributes. In that case, this source generator
			// cannot see the outputs of the other source generator and we have incomplete information about the method invocation and we can only work with
			// the syntax tree and not the semantic model.
			var argumentsList = invocation.ArgumentList.Arguments;

			var firstArgument = argumentsList[0].Expression; // Guaranteed to have at least one argument (checked by the caller)
			if (firstArgument is not LambdaExpressionSyntax)
			{
				return Result<InterceptedMethodType>.Failure(DiagnosticsFactory.GetterIsNotLambda(firstArgument.GetLocation()));
			}
		}

		return Result<InterceptedMethodType>.Success(InterceptedMethodType.Create);
	}

	private Result<InterceptedMethodType> VerifyCorrectOverloadSetBinding(InvocationExpressionSyntax invocation, CancellationToken t)
	{
		var symbol = _context.SemanticModel.GetSymbolInfo(invocation.Expression).Symbol;
		if (symbol is not null)
		{
			if (symbol is not IMethodSymbol methodSymbol
				|| methodSymbol.Kind != SymbolKind.Method
				|| methodSymbol.Name != "SetBinding"
				|| !methodSymbol.IsGenericMethod
				|| methodSymbol.TypeParameters.Length != 2
				|| (methodSymbol.Parameters.Length != 9 && !(methodSymbol.Parameters.Length == 10 && methodSymbol.Parameters[2].Name == BindBackParameterName))
				|| methodSymbol.ContainingType?.Name != "BindableObjectExtensions"
				|| methodSymbol.ContainingType?.ContainingNamespace.ToDisplayString() is not "Microsoft.Maui.Controls")
			{
				// ignore this method invocation
				return Result<InterceptedMethodType>.Failure(DiagnosticsFactory.SuboptimalSetBindingOverload(invocation.GetLocation()));
			}
		}
		else
		{
			// It is not possible to resolve the method symbol when the bindable object (the first argument or the object that the extension method
			// is called on) is referenced by a field that will be generated via XamlG based on the x:Name attributes. In that case, this source generator
			// cannot see the outputs of the other source generator and we have incomplete information about the method invocation and we can only work with
			// the syntax tree and not the semantic model.

			var argumentsList = invocation.ArgumentList.Arguments;
			if (argumentsList.Count < 2)
			{
				return Result<InterceptedMethodType>.Failure(DiagnosticsFactory.SuboptimalSetBindingOverload(invocation.GetLocation()));
			}

			var secondArgument = argumentsList[1].Expression;
			if (secondArgument is not LambdaExpressionSyntax)
			{
				var secondArgumentType = _context.SemanticModel.GetTypeInfo(secondArgument, cancellationToken: t).Type;
				return secondArgumentType switch
				{
					{ Name: "Func", ContainingNamespace.Name: "System" } => Result<InterceptedMethodType>.Failure(DiagnosticsFactory.GetterIsNotLambda(secondArgument.GetLocation())),
					_ => Result<InterceptedMethodType>.Failure(DiagnosticsFactory.SuboptimalSetBindingOverload(secondArgument.GetLocation())),
				};
			}
		}

		return Result<InterceptedMethodType>.Success(InterceptedMethodType.SetBinding);
	}

	internal const string BindBackParameterName = "bindBack";

	/// <summary>
	/// Whether the invocation calls the overload with a <c>bindBack</c> setter delegate after the getter.
	/// </summary>
	internal bool HasBindBack(InvocationExpressionSyntax invocation, InterceptedMethodType methodType, CancellationToken t)
	{
		if (_context.SemanticModel.GetSymbolInfo(invocation.Expression, t).Symbol is IMethodSymbol methodSymbol)
		{
			return methodSymbol.Parameters.Any(p => p.Name == BindBackParameterName);
		}

		// Without the method symbol (see VerifyCorrectOverloadSetBinding), recognize the overload from the syntax: either a
		// named bindBack argument, or an expression in the position right after the getter that selects the delegate
		// overload rather than the BindingMode overload.
		var arguments = invocation.ArgumentList.Arguments;
		if (arguments.Any(a => a.NameColon?.Name.Identifier.Text == BindBackParameterName))
		{
			return true;
		}

		var bindBackIndex = methodType == InterceptedMethodType.SetBinding ? 2 : 1;
		if (arguments.Count <= bindBackIndex || arguments[bindBackIndex].NameColon is not null)
		{
			return false;
		}

		return IsBindBackDelegate(arguments[bindBackIndex].Expression, t);
	}

	private bool IsBindBackDelegate(ExpressionSyntax expression, CancellationToken t)
	{
		while (true)
		{
			if (expression is ParenthesizedExpressionSyntax parenthesized)
				expression = parenthesized.Expression;
			else if (expression is PostfixUnaryExpressionSyntax suppression && suppression.IsKind(SyntaxKind.SuppressNullableWarningExpression))
				expression = suppression.Operand;
			else
				break;
		}

		// Null can select the delegate overload but cannot convert to BindingMode. A bare default
		// can convert to either and must keep selecting the existing BindingMode overload.
		if (expression is AnonymousFunctionExpressionSyntax || expression.IsKind(SyntaxKind.NullLiteralExpression))
		{
			return true;
		}

		// In the absence of a target type the branches may not have a type of their own.
		if (expression is ConditionalExpressionSyntax conditional)
			return IsBindBackDelegate(conditional.WhenTrue, t) || IsBindBackDelegate(conditional.WhenFalse, t);
		if (expression is SwitchExpressionSyntax switchExpression)
			return switchExpression.Arms.Any(arm => IsBindBackDelegate(arm.Expression, t));

		var symbolInfo = _context.SemanticModel.GetSymbolInfo(expression, t);
		return (expression is not InvocationExpressionSyntax && (symbolInfo.Symbol is IMethodSymbol || symbolInfo.CandidateSymbols.Any(s => s is IMethodSymbol)))
			|| _context.SemanticModel.GetTypeInfo(expression, t).Type?.TypeKind == TypeKind.Delegate;
	}
}
