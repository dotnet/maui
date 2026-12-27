using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Microsoft.Maui.Controls.BindingSourceGen;

public class TrackingNames
{
	public const string BindingsWithDiagnostics = nameof(BindingsWithDiagnostics);
	public const string Bindings = nameof(Bindings);
}

[Generator(LanguageNames.CSharp)]
public class BindingSourceGenerator : IIncrementalGenerator
{
	public void Initialize(IncrementalGeneratorInitializationContext context)
	{
		var bindingsWithDiagnostics = context.SyntaxProvider.CreateSyntaxProvider(
			predicate: static (node, _) => IsSetBindingMethod(node) || IsCreateMethod(node),
			transform: static (ctx, t) => GetBindingForGeneration(ctx, t)
		)
		.WithTrackingName(TrackingNames.BindingsWithDiagnostics);

		context.RegisterSourceOutput(bindingsWithDiagnostics, (spc, bindingWithDiagnostic) =>
		{
			foreach (var diagnostic in bindingWithDiagnostic.Diagnostics)
			{
				spc.ReportDiagnostic(Diagnostic.Create(diagnostic.Descriptor, diagnostic.Location?.ToLocation()));
			}
		});

		var bindings = bindingsWithDiagnostics
			.Where(static binding => !binding.HasDiagnostics)
			.Select(static (binding, t) => binding.Value)
			.WithTrackingName(TrackingNames.Bindings);

		context.RegisterPostInitializationOutput(spc =>
		{
			spc.AddSource("GeneratedBindingInterceptorsCommon.g.cs", BindingCodeWriter.GenerateCommonCode());
		});

		context.RegisterImplementationSourceOutput(bindings, (spc, binding) =>
		{
			var location = binding.SimpleLocation;
			if (location == null)
			{
				throw new InvalidOperationException("Location cannot be null");
			}

			var stableLocationId = CreateStableLocationId(location);
			var hintName = CreateHintName(stableLocationId, location);
			var methodNamePrefix = binding.MethodType switch
			{
				InterceptedMethodType.SetBinding => "SetBinding",
				InterceptedMethodType.Create => "Create",
				_ => throw new NotSupportedException()
			};

			var code = BindingCodeWriter.GenerateBinding(binding, $"{methodNamePrefix}{stableLocationId}");
			spc.AddSource(hintName, code);
		});
	}

	private static string CreateHintName(string stableLocationId, SimpleLocation location)
	{
		return $"BindingSourceGen-{stableLocationId}-{location.Line}-{location.Column}.g.cs";
	}

	private static string CreateStableLocationId(SimpleLocation location)
	{
		return ComputeStableHash($"{location.FilePath}|{location.Line}|{location.Column}");
	}

	private static string ComputeStableHash(string text)
	{
		const ulong offsetBasis = 14695981039346656037;
		const ulong prime = 1099511628211;

		unchecked
		{
			var hash = offsetBasis;
			foreach (var character in text)
			{
				hash ^= character;
				hash *= prime;
			}

			return hash.ToString("x16");
		}
	}

	private static bool IsSetBindingMethod(SyntaxNode node)
	{
		return node is InvocationExpressionSyntax invocation
			&& GetInvokedMethodName(invocation.Expression)?.Identifier.Text == "SetBinding"
			&& invocation.ArgumentList.Arguments.Count >= 2
			&& invocation.ArgumentList.Arguments[1].Expression is not LiteralExpressionSyntax
			&& invocation.ArgumentList.Arguments[1].Expression is not ObjectCreationExpressionSyntax;
	}

	internal static SimpleNameSyntax? GetInvokedMethodName(ExpressionSyntax expression)
	{
		return expression switch
		{
			MemberAccessExpressionSyntax memberAccess => memberAccess.Name,
			MemberBindingExpressionSyntax memberBinding => memberBinding.Name,
			_ => null
		};
	}

	private static bool IsCreateMethod(SyntaxNode node)
	{
		return node is InvocationExpressionSyntax invocation
			&& invocation.Expression is MemberAccessExpressionSyntax method
			&& method.Name.Identifier.Text == "Create"
			&& invocation.ArgumentList.Arguments.Count >= 1
			&& invocation.ArgumentList.Arguments[0].Expression is not LiteralExpressionSyntax
			&& invocation.ArgumentList.Arguments[0].Expression is not ObjectCreationExpressionSyntax
			&& GetTypeNameFromExpression(method.Expression) switch
			{
				"Binding" => true,
				"BindingBase" => true,
				_ => false
			};
	}

	private static string GetTypeNameFromExpression(ExpressionSyntax expression)
	{
		// Handle simple identifiers (Binding.Create)
		if (expression is IdentifierNameSyntax identifier)
		{
			return identifier.Identifier.Text;
		}

		// Handle qualified names (Microsoft.Maui.Controls.Binding.Create)
		if (expression is MemberAccessExpressionSyntax memberAccess)
		{
			return memberAccess.Name.Identifier.Text;
		}

		return string.Empty;
	}

	private static Result<BindingInvocationDescription> GetBindingForGeneration(GeneratorSyntaxContext context, CancellationToken t)
	{
		var enabledNullable = IsNullableContextEnabled(context);

		var invocation = (InvocationExpressionSyntax)context.Node;
		var methodName = GetInvokedMethodName(invocation.Expression);
		if (methodName is null)
		{
			return Result<BindingInvocationDescription>.Failure(DiagnosticsFactory.UnableToResolvePath(invocation.GetLocation()));
		}

		var invocationParser = new InvocationParser(context);
		var interceptedMethodTypeResult = invocationParser.ParseInvocation(invocation, t);

		if (interceptedMethodTypeResult.HasDiagnostics)
		{
			return Result<BindingInvocationDescription>.Failure(interceptedMethodTypeResult.Diagnostics);
		}

#pragma warning disable RSEXPERIMENTAL002
		var interceptableLocation = context.SemanticModel.GetInterceptableLocation(invocation, t);
#pragma warning restore RSEXPERIMENTAL002

		var sourceCodeLocation = SourceCodeLocation.CreateFrom(methodName.GetLocation());


		if (interceptableLocation == null || sourceCodeLocation == null)
		{
			return Result<BindingInvocationDescription>.Failure(DiagnosticsFactory.UnableToResolvePath(invocation.GetLocation()));
		}

		var lambdaResult = GetLambda(invocation, interceptedMethodTypeResult.Value);
		if (lambdaResult.HasDiagnostics)
		{
			return Result<BindingInvocationDescription>.Failure(lambdaResult.Diagnostics);
		}

		var lambdaParamTypeResult = GetLambdaParameterType(lambdaResult.Value, context.SemanticModel, t);
		if (lambdaParamTypeResult.HasDiagnostics)
		{
			return Result<BindingInvocationDescription>.Failure(lambdaParamTypeResult.Diagnostics);
		}

		var lambdaReturnTypeResult = GetLambdaReturnType(lambdaResult.Value, context.SemanticModel, t);
		if (lambdaReturnTypeResult.HasDiagnostics)
		{
			return Result<BindingInvocationDescription>.Failure(lambdaReturnTypeResult.Diagnostics);
		}

		var pathParser = new PathParser(context, enabledNullable);
		var pathParseResult = pathParser.ParsePath(lambdaResult.Value.ExpressionBody);
		if (pathParseResult.HasDiagnostics)
		{
			return Result<BindingInvocationDescription>.Failure(pathParseResult.Diagnostics);
		}

		var path = pathParseResult.Value;
		var setterOptions = path.Any(IndexAccess.HasUnnameableEnumKey)
			? new SetterOptions(IsWritable: false)
			: DeriveSetterOptions(lambdaResult.Value.ExpressionBody, lambdaReturnTypeResult.Value, context.SemanticModel, enabledNullable);

		var binding = new BindingInvocationDescription(
			InterceptableLocation: new InterceptableLocationRecord(interceptableLocation.Version, interceptableLocation.Data),
			SimpleLocation: sourceCodeLocation.ToSimpleLocation(),
			SourceType: lambdaParamTypeResult.Value.CreateTypeDescription(enabledNullable),
			PropertyType: lambdaReturnTypeResult.Value.CreateTypeDescription(enabledNullable),
			Path: new EquatableArray<IPathPart>([.. path]),
			SetterOptions: setterOptions,
			NullableContextEnabled: enabledNullable,
			MethodType: interceptedMethodTypeResult.Value,
			IsPublic: true);
		return Result<BindingInvocationDescription>.Success(binding);
	}

	private static bool IsNullableContextEnabled(GeneratorSyntaxContext context)
	{
		NullableContext nullableContext = context.SemanticModel.GetNullableContext(context.Node.Span.Start);
		return (nullableContext & NullableContext.Enabled) == NullableContext.Enabled;
	}

	private static Result<LambdaExpressionSyntax> GetLambda(InvocationExpressionSyntax invocation, InterceptedMethodType methodType)
	{
		var argumentList = invocation.ArgumentList.Arguments;
		var expression = methodType switch
		{
			InterceptedMethodType.SetBinding => argumentList[1].Expression,
			InterceptedMethodType.Create => argumentList[0].Expression,
			_ => throw new NotSupportedException()
		};

		if (expression is not LambdaExpressionSyntax lambda)
		{
			return Result<LambdaExpressionSyntax>.Failure(DiagnosticsFactory.GetterIsNotLambda(expression.GetLocation()));
		}

		// We only support static lambdas
		if (!lambda.Modifiers.Any(SyntaxKind.StaticKeyword))
		{
			return Result<LambdaExpressionSyntax>.Failure(DiagnosticsFactory.LambdaIsNotStatic(lambda.GetLocation()));
		}

		return Result<LambdaExpressionSyntax>.Success(lambda);
	}

	private static Result<ITypeSymbol> GetLambdaReturnType(LambdaExpressionSyntax lambda, SemanticModel semanticModel, CancellationToken t)
	{
		if (lambda.Body is not ExpressionSyntax lambdaBody)
		{
			return Result<ITypeSymbol>.Failure(DiagnosticsFactory.GetterLambdaBodyIsNotExpression(lambda.Body.GetLocation()));
		}

		var lambdaResultType = semanticModel.GetTypeInfo(lambdaBody, t).Type;
		if (lambdaResultType == null || lambdaResultType is IErrorTypeSymbol)
		{
			// Try to infer the type from known patterns (e.g., RelayCommand, ObservableProperty)
			if (lambdaBody is MemberAccessExpressionSyntax memberAccess)
			{
				var memberName = memberAccess.Name.Identifier.Text;
				var expressionType = semanticModel.GetTypeInfo(memberAccess.Expression).Type;

				if (expressionType != null)
				{
					// Check for RelayCommand-generated properties
					if (expressionType.TryGetRelayCommandPropertyType(memberName, semanticModel.Compilation, out var commandType) &&
						commandType != null)
					{
						return Result<ITypeSymbol>.Success(commandType);
					}

					// Check for ObservableProperty-generated properties
					if (expressionType.TryGetObservablePropertyType(memberName, semanticModel.Compilation, out var propertyType) &&
						propertyType != null)
					{
						return Result<ITypeSymbol>.Success(propertyType);
					}
				}
			}

			return Result<ITypeSymbol>.Failure(DiagnosticsFactory.LambdaResultCannotBeResolved(lambdaBody.GetLocation()));
		}

		return Result<ITypeSymbol>.Success(lambdaResultType);
	}

	private static Result<ITypeSymbol> GetLambdaParameterType(LambdaExpressionSyntax lambda, SemanticModel semanticModel, CancellationToken t)
	{
		if (semanticModel.GetSymbolInfo(lambda, t).Symbol is not IMethodSymbol lambdaSymbol)
		{
			return Result<ITypeSymbol>.Failure(DiagnosticsFactory.GetterIsNotLambda(lambda.GetLocation()));
		}

		var parameters = lambdaSymbol.Parameters;
		if (parameters.Length == 0 || parameters[0].Type is IErrorTypeSymbol)
		{
			return Result<ITypeSymbol>.Failure(DiagnosticsFactory.LambdaParameterCannotBeResolved(lambda.GetLocation()));
		}

		var lambdaParamType = parameters[0].Type;
		if (!lambdaParamType.IsAccessible())
		{
			return Result<ITypeSymbol>.Failure(DiagnosticsFactory.UnaccessibleTypeUsedAsLambdaParameter(lambda.GetLocation()));
		}

		return Result<ITypeSymbol>.Success(lambdaParamType);
	}

	private static SetterOptions DeriveSetterOptions(ExpressionSyntax? expression, ITypeSymbol valueType, SemanticModel semanticModel, bool enabledNullable)
	{
		bool hasTerminalCast = false;
		while (expression is not null)
		{
			if (expression is IdentifierNameSyntax or MemberAccessExpressionSyntax or MemberBindingExpressionSyntax
				or ElementAccessExpressionSyntax or ElementBindingExpressionSyntax)
			{
				var symbol = semanticModel.GetSymbolInfo(expression).Symbol;
				var targetType = symbol switch
				{
					IPropertySymbol property => property.Type,
					IFieldSymbol field => field.Type,
					_ when hasTerminalCast && semanticModel.GetOperation(expression) is IArrayElementReferenceOperation element => element.Type,
					_ => null,
				};
				var acceptsNull = targetType?.IsTypeNullable(enabledNullable) == true;
				var isWritable = IsWritable(symbol);
				if (hasTerminalCast && isWritable)
				{
					// The generated setter unwraps nullable values before assigning to a non-nullable target.
					var assignedType = !acceptsNull && valueType is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullableValue
						? nullableValue.TypeArguments[0]
						: valueType;
					isWritable = targetType is not null
						&& semanticModel.Compilation.ClassifyConversion(assignedType, targetType).IsImplicit
						&& (symbol is not IPropertySymbol { IsIndexer: true } || symbol.IsSetterAccessible())
						&& HasWritableReceiver(semanticModel.GetOperation(expression));
				}

				return new SetterOptions(isWritable, acceptsNull);
			}

			hasTerminalCast |= expression is CastExpressionSyntax || expression.IsKind(SyntaxKind.AsExpression);
			expression = expression switch
			{
				ConditionalAccessExpressionSyntax conditionalAccess => conditionalAccess.WhenNotNull,
				BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AsExpression) => binary.Left,
				CastExpressionSyntax cast => cast.Expression,
				ParenthesizedExpressionSyntax parenthesized => parenthesized.Expression,
				_ => null,
			};
		}

		return new SetterOptions(IsWritable: false);

		static bool IsWritable(ISymbol? symbol)
			=> symbol switch
			{
				IPropertySymbol { OriginalDefinition.SetMethod.IsInitOnly: true } => false,
				IPropertySymbol propertySymbol => propertySymbol.SetMethod != null,
				IFieldSymbol fieldSymbol => !fieldSymbol.IsReadOnly,
				_ => true,
			};

		static bool HasWritableReceiver(IOperation? target)
		{
			for (var receiver = GetReceiver(target); receiver?.Type?.IsValueType == true; receiver = GetReceiver(receiver))
			{
				if (receiver is IFieldReferenceOperation { Field.IsReadOnly: true }
					or IPropertyReferenceOperation { Property.SetMethod: null or { IsInitOnly: true } }
					|| receiver is IPropertyReferenceOperation property
						&& (property.Property.IsIndexer
							|| property.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T })
						&& !property.Property.IsSetterAccessible())
					return false;
			}

			return true;

			static IOperation? GetReceiver(IOperation? operation) => operation switch
			{
				IMemberReferenceOperation member => member.Instance,
				IArrayElementReferenceOperation element => element.ArrayReference,
				IConditionalAccessInstanceOperation instance => GetConditionalReceiver(instance),
				_ => null,
			};

			static IOperation? GetConditionalReceiver(IOperation instance)
			{
				for (var parent = instance.Parent; parent is not null; parent = parent.Parent)
				{
					if (parent is IConditionalAccessOperation conditional)
						return conditional.Operation;
				}
				return null;
			}
		}
	}
}
