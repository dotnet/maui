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
				|| (methodSymbol.Parameters.Length != 9 && !(methodSymbol.Parameters.Length == 10 && IsSetterParameter(methodSymbol.Parameters[2].Name)))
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

	internal static bool IsSetterParameter(string? name) => name is "setter" or "asyncSetter";

	internal static int GetBindBackArity(ExpressionSyntax expression) => UnwrapBindBackArgument(expression) switch
	{
		ParenthesizedLambdaExpressionSyntax lambda => lambda.ParameterList.Parameters.Count,
		AnonymousMethodExpressionSyntax method => method.ParameterList?.Parameters.Count ?? 0,
		_ => 0,
	};

	/// <summary>
	/// Whether the invocation calls the overload with an explicit <c>setter</c> delegate after the getter.
	/// </summary>
	internal bool HasBindBack(InvocationExpressionSyntax invocation, InterceptedMethodType methodType, CancellationToken t)
	{
		if (_context.SemanticModel.GetSymbolInfo(invocation.Expression, t).Symbol is IMethodSymbol methodSymbol)
		{
			return methodSymbol.Parameters.Any(p => IsSetterParameter(p.Name));
		}

		// Without the method symbol (see VerifyCorrectOverloadSetBinding), recognize the overload from the syntax: either a
		// named setter argument, or an expression in the position right after the getter that selects the delegate
		// overload rather than the BindingMode overload.
		var argument = GetBindBackArgument(invocation, methodType);
		return argument is not null && (argument.NameColon is not null || IsBindBackDelegate(argument.Expression, t));
	}

	internal ITypeSymbol? GetBindBackValueType(InvocationExpressionSyntax invocation, InterceptedMethodType methodType, CancellationToken t)
	{
		var semanticModel = _context.SemanticModel;
		if (semanticModel.GetSymbolInfo(invocation.Expression, t).Symbol is IMethodSymbol { TypeArguments.Length: 2 } bindingMethod)
		{
			return bindingMethod.TypeArguments[1] is IErrorTypeSymbol ? null : bindingMethod.TypeArguments[1];
		}

		var explicitType = BindingSourceGenerator.GetInvokedMethodName(invocation.Expression) is GenericNameSyntax { TypeArgumentList.Arguments.Count: 2 } name
			? name.TypeArgumentList.Arguments[1]
			: null;
		if (explicitType is null && GetBindBackArgument(invocation, methodType) is { Expression: var expression })
		{
			// Explicit lambda parameter types contribute exact inference bounds even when the x:Name receiver is missing.
			explicitType = UnwrapBindBackArgument(expression) switch
			{
				ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 2 } lambda => lambda.ParameterList.Parameters[1].Type,
				AnonymousMethodExpressionSyntax { ParameterList.Parameters.Count: 2 } method => method.ParameterList.Parameters[1].Type,
				_ => null
			};

			// A typed Action supplies the value-type bound even without a resolved receiver.
			if (explicitType is null
				&& semanticModel.GetTypeInfo(UnwrapBindBackArgument(expression), t).Type is INamedTypeSymbol actionType
				&& SymbolEqualityComparer.Default.Equals(actionType.OriginalDefinition, semanticModel.Compilation.GetTypeByMetadataName("System.Action`2"))
				&& actionType.TypeArguments[1] is not IErrorTypeSymbol)
			{
				return actionType.TypeArguments[1];
			}
		}

		return explicitType is not null && semanticModel.GetTypeInfo(explicitType, t).Type is { } valueType && valueType is not IErrorTypeSymbol
			? valueType
			: null;
	}

	internal static ArgumentSyntax? GetBindBackArgument(InvocationExpressionSyntax invocation, InterceptedMethodType methodType)
	{
		var arguments = invocation.ArgumentList.Arguments;
		foreach (var argument in arguments)
		{
			if (IsSetterParameter(argument.NameColon?.Name.Identifier.ValueText))
				return argument;
		}

		var setterIndex = methodType == InterceptedMethodType.SetBinding ? 2 : 1;
		return arguments.Count > setterIndex && arguments[setterIndex].NameColon is null
			? arguments[setterIndex]
			: null;
	}

	private static ExpressionSyntax UnwrapBindBackArgument(ExpressionSyntax expression)
	{
		while (true)
		{
			if (expression is ParenthesizedExpressionSyntax parenthesized)
				expression = parenthesized.Expression;
			else if (expression is PostfixUnaryExpressionSyntax suppression && suppression.IsKind(SyntaxKind.SuppressNullableWarningExpression))
				expression = suppression.Operand;
			else
				return expression;
		}
	}

	private bool IsBindBackDelegate(ExpressionSyntax expression, CancellationToken t)
	{
		expression = UnwrapBindBackArgument(expression);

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
