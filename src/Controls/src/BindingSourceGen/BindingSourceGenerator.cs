using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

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
		var bindingInterceptorsEnabled = context.AnalyzerConfigOptionsProvider
			.Select(static (options, _) => IsBindingInterceptorsEnabled(options.GlobalOptions));

		var bindingsWithDiagnostics = context.SyntaxProvider.CreateSyntaxProvider(
			predicate: static (node, _) => IsSetBindingMethod(node) || IsCreateMethod(node),
			transform: static (ctx, t) => GetBindingForGeneration(ctx, t)
		)
		.WithTrackingName(TrackingNames.BindingsWithDiagnostics);

		var enabledBindingsWithDiagnostics = bindingsWithDiagnostics
			.Combine(bindingInterceptorsEnabled)
			.Where(static input => input.Right)
			.Select(static (input, _) => input.Left);

		var memorySafety = context.CompilationProvider
			.Select(static (compilation, _) => MemorySafetyOptions.From(compilation));

		context.RegisterSourceOutput(enabledBindingsWithDiagnostics.Combine(memorySafety), static (spc, input) =>
		{
			var (bindingWithDiagnostic, safety) = input;
			foreach (var diagnostic in bindingWithDiagnostic.Diagnostics)
			{
				spc.ReportDiagnostic(Diagnostic.Create(diagnostic.Descriptor, diagnostic.Location?.ToLocation()));
			}

			if (!bindingWithDiagnostic.HasDiagnostics
				&& !CanDeclareUnsafeAccessors(bindingWithDiagnostic.Value, safety)
				&& bindingWithDiagnostic.Value.SimpleLocation is { } location)
			{
				var position = new LinePosition(location.Line - 1, location.Column - 1);
				spc.ReportDiagnostic(Diagnostic.Create(
					DiagnosticsFactory.UnsafeAccessorsRequireUnsafeCode(null).Descriptor,
					Location.Create(location.FilePath, default, new LinePositionSpan(position, position))));
			}
		});

		var bindings = enabledBindingsWithDiagnostics
			.Where(static binding => !binding.HasDiagnostics)
			.Select(static (binding, t) => binding.Value)
			.WithTrackingName(TrackingNames.Bindings);

		context.RegisterPostInitializationOutput(static spc =>
		{
			spc.AddSource("GeneratedBindingInterceptorsCommon.g.cs", BindingCodeWriter.GenerateCommonCode());
		});

		context.RegisterImplementationSourceOutput(bindings.Combine(memorySafety), static (spc, input) =>
		{
			var (binding, safety) = input;
			if (!CanDeclareUnsafeAccessors(binding, safety))
			{
				return;
			}

			if (safety.UpdatedRules && binding.AcceptsUnsafeContextObligations)
			{
				// The generated unsafe block requires AllowUnsafeBlocks. Without it, the caller's own unsafe(...)
				// expression already fails to compile (CS0227).
				if (!safety.AllowUnsafe)
				{
					return;
				}

				binding = binding with { UnsafeAccessorMode = UnsafeAccessorDeclarationMode.Unsafe };
			}
			else if (safety.UpdatedRules)
			{
				binding = binding with { UnsafeAccessorMode = UnsafeAccessorDeclarationMode.Safe };
			}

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

	// With the updated memory safety rules, an extern UnsafeAccessor must be marked safe or unsafe, and
	// either marker requires AllowUnsafeBlocks. Without it, no accessor declaration compiles.
	static bool CanDeclareUnsafeAccessors(BindingInvocationDescription binding, MemorySafetyOptions safety)
		=> !safety.UpdatedRules || safety.AllowUnsafe || !BindingCodeWriter.RequiresUnsafeAccessors(binding);

	static bool IsBindingInterceptorsEnabled(AnalyzerConfigOptions options) =>
		!options.TryGetValue("build_property._MauiBindingInterceptorsSupport", out var value)
		|| !string.Equals(value, "false", StringComparison.OrdinalIgnoreCase);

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

		var hasBindBack = invocationParser.HasBindBack(invocation, interceptedMethodTypeResult.Value, t);
		var setterValueType = hasBindBack
			? invocationParser.GetBindBackValueType(invocation, interceptedMethodTypeResult.Value, t)
			: null;
		var lambdaReturnTypeResult = setterValueType is not null
			? Result<ITypeSymbol>.Success(setterValueType)
			: GetLambdaReturnType(lambdaResult.Value, context.SemanticModel, t);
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

		var setterOptions = DeriveSetterOptions(lambdaResult.Value.ExpressionBody, context.SemanticModel, enabledNullable);
		if (hasBindBack)
		{
			// The setter delegate writes the value; the getter's path is never assigned.
			setterOptions = setterOptions with { IsWritable = false };
		}
		else if (setterOptions.IsWritable && pathParser.SetterMutatesTemporaryOrReadOnlyField(pathParseResult.Value))
		{
			setterOptions = setterOptions with { IsWritable = false };
		}

		var sourceTypeDescription = lambdaParamTypeResult.Value.CreateTypeDescription(enabledNullable);
		var propertyTypeDescription = lambdaReturnTypeResult.Value.CreateTypeDescription(enabledNullable);
		var targetTypedBinding = interceptedMethodTypeResult.Value == InterceptedMethodType.SetBinding
			&& !hasBindBack && !sourceTypeDescription.IsGenericParameter && !propertyTypeDescription.IsGenericParameter
			? TargetTypedBinding.Describe(invocation, lambdaReturnTypeResult.Value, context.SemanticModel, t)
			: null;

		var binding = new BindingInvocationDescription(
			InterceptableLocation: new InterceptableLocationRecord(interceptableLocation.Version, interceptableLocation.Data),
			SimpleLocation: sourceCodeLocation.ToSimpleLocation(),
			SourceType: sourceTypeDescription,
			PropertyType: propertyTypeDescription,
			Path: new EquatableArray<IPathPart>([.. pathParseResult.Value]),
			SetterOptions: setterOptions,
			NullableContextEnabled: enabledNullable,
			MethodType: interceptedMethodTypeResult.Value,
			IsPublic: true,
			AcceptsUnsafeContextObligations: pathParser.AcceptsUnsafeContextObligations,
			HasBindBack: hasBindBack,
			TargetTypedBinding: targetTypedBinding,
			HasReadOnlySetterMarker: !setterOptions.IsWritable && !hasBindBack
				&& context.SemanticModel.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Internals.TypedBinding`2")
					?.GetMembers("ReadOnlySetter").Length > 0,
			GetterIsParameterMemberChain: !pathParser.HasUnsafeReads && IsParameterMemberChain(lambdaResult.Value, context.SemanticModel, t));

		if (pathParser.ValidateUnsafeMembers(binding) is { } unsafeMemberDiagnostic)
		{
			return Result<BindingInvocationDescription>.Failure(unsafeMemberDiagnostic);
		}

		static bool IsParameterMemberChain(LambdaExpressionSyntax lambda, SemanticModel model, CancellationToken cancellationToken)
		{
			var expression = lambda.ExpressionBody;
			while (true)
			{
				switch (expression)
				{
					case MemberAccessExpressionSyntax member:
						expression = member.Expression;
						break;
					case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax call }:
						expression = call.Expression;
						break;
					case ElementAccessExpressionSyntax element when IsSupportedIndex(element):
						expression = element.Expression;
						break;
					case CastExpressionSyntax cast when model.GetTypeInfo(cast.Type, cancellationToken).Type is { IsReferenceType: true } target
						&& model.ClassifyConversion(cast.Expression, target) is { IsUserDefined: false } conversion
						&& (conversion.IsReference || conversion.IsIdentity):
						expression = cast.Expression;
						break;
					case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AsExpression)
						&& model.GetTypeInfo(binary, cancellationToken).Type is { IsReferenceType: true }:
						expression = binary.Left;
						break;
					case ConditionalAccessExpressionSyntax conditional when IsSupportedConditionalBranch(conditional.WhenNotNull):
						expression = conditional.Expression;
						break;
					case ParenthesizedExpressionSyntax parenthesized when
						parenthesized.Expression is not ConditionalAccessExpressionSyntax || parenthesized.Parent == lambda:
						expression = parenthesized.Expression;
						break;
					case IdentifierNameSyntax identifier when model.GetSymbolInfo(identifier, cancellationToken).Symbol is IParameterSymbol parameter:
						return lambda.Span.Contains(parameter.DeclaringSyntaxReferences[0].Span)
							&& !lambda.ExpressionBody!.DescendantNodesAndSelf().Any(node =>
								(node is MemberAccessExpressionSyntax or MemberBindingExpressionSyntax or InvocationExpressionSyntax
									or ElementAccessExpressionSyntax or ElementBindingExpressionSyntax)
								&& RequiresCallerScope(model.GetSymbolInfo(node, cancellationToken).Symbol));
					default:
						return false;
				}

				bool IsSupportedConditionalBranch(ExpressionSyntax branch) => branch switch
				{
					MemberBindingExpressionSyntax binding => model.GetSymbolInfo(binding, cancellationToken).Symbol
						is { ContainingType.IsExtension: false } symbol && symbol.IsGetterAccessible(),
					MemberAccessExpressionSyntax member => IsSupportedConditionalBranch(member.Expression),
					InvocationExpressionSyntax call => call.Expression is MemberBindingExpressionSyntax
						|| call.Expression is MemberAccessExpressionSyntax access && IsSupportedConditionalBranch(access.Expression),
					ConditionalAccessExpressionSyntax nested => IsSupportedConditionalBranch(nested.Expression)
						&& IsSupportedConditionalBranch(nested.WhenNotNull),
					_ => false,
				};

				bool IsSupportedIndex(ElementAccessExpressionSyntax element)
				{
					var arguments = element.ArgumentList.Arguments;
					if (arguments.Count != 1)
						return false;

					var indexType = model.GetTypeInfo(arguments[0].Expression, cancellationToken);
					if (indexType.ConvertedType?.TypeKind != TypeKind.Enum &&
						(arguments[0].NameColon is not null ||
							indexType.Type?.SpecialType is not (SpecialType.System_Int32 or SpecialType.System_String)))
						return false;

					return model.GetTypeInfo(element.Expression, cancellationToken).Type is IArrayTypeSymbol ||
						model.GetSymbolInfo(element, cancellationToken).Symbol is IPropertySymbol { ContainingType.IsExtension: false } indexer &&
						indexer.IsGetterAccessible();
				}
			}

			static bool RequiresCallerScope(ISymbol? symbol)
				=> HasRequirement(symbol) || HasRequirement((symbol as IPropertySymbol)?.GetMethod)
					|| HasRequirement(symbol?.ContainingType);

			static bool HasRequirement(ISymbol? symbol)
				=> symbol?.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() is
					"System.Diagnostics.CodeAnalysis.RequiresUnreferencedCodeAttribute" or
					"System.Diagnostics.CodeAnalysis.RequiresDynamicCodeAttribute") == true;
		}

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

	private static SetterOptions DeriveSetterOptions(ExpressionSyntax? lambdaBodyExpression, SemanticModel semanticModel, bool enabledNullable)
	{
		if (lambdaBodyExpression is null)
		{
			return new SetterOptions(IsWritable: false, AcceptsNullValue: false);
		}
		else if (lambdaBodyExpression is IdentifierNameSyntax identifier)
		{
			var symbol = semanticModel.GetSymbolInfo(identifier).Symbol;
			return new SetterOptions(IsWritable(symbol), AcceptsNullValue(symbol, enabledNullable));
		}
		else if (lambdaBodyExpression is ElementAccessExpressionSyntax elementAccess)
		{
			var symbol = semanticModel.GetSymbolInfo(elementAccess).Symbol;
			return new SetterOptions(IsWritable(symbol), AcceptsNullValue(symbol, enabledNullable));
		}
		else if (lambdaBodyExpression is ElementBindingExpressionSyntax elementBinding)
		{
			var symbol = semanticModel.GetSymbolInfo(elementBinding).Symbol;
			return new SetterOptions(IsWritable(symbol), AcceptsNullValue(symbol, enabledNullable));
		}

		var nestedExpression = lambdaBodyExpression switch
		{
			MemberAccessExpressionSyntax memberAccess => memberAccess.Name,
			ConditionalAccessExpressionSyntax conditionalAccess => conditionalAccess.WhenNotNull,
			MemberBindingExpressionSyntax memberBinding => memberBinding.Name,
			BinaryExpressionSyntax binary when binary.Kind() == SyntaxKind.AsExpression => binary.Left,
			CastExpressionSyntax cast => cast.Expression,
			ParenthesizedExpressionSyntax parenthesized => parenthesized.Expression,
			UnsafeExpressionSyntax unsafeExpression => unsafeExpression.Expression,
			_ => null,
		};

		return DeriveSetterOptions(nestedExpression, semanticModel, enabledNullable);

		static bool IsWritable(ISymbol? symbol)
			=> symbol switch
			{
				IPropertySymbol { OriginalDefinition.SetMethod.IsInitOnly: true } => false,
				IPropertySymbol propertySymbol => propertySymbol.SetMethod != null,
				IFieldSymbol fieldSymbol => !fieldSymbol.IsReadOnly,
				_ => true,
			};

		static bool AcceptsNullValue(ISymbol? symbol, bool enabledNullable)
			=> symbol switch
			{
				IPropertySymbol propertySymbol => propertySymbol.Type.IsTypeNullable(enabledNullable),
				IFieldSymbol fieldSymbol => fieldSymbol.Type.IsTypeNullable(enabledNullable),
				_ => false,
			};
	}
}

internal readonly record struct MemorySafetyOptions(bool UpdatedRules, bool AllowUnsafe)
{
	const string UpdatedMemorySafetyRulesFeature = "updated-memory-safety-rules";

	public static MemorySafetyOptions From(Compilation compilation)
		=> new(UsesUpdatedRules(compilation), compilation.Options is CSharpCompilationOptions { AllowUnsafe: true });

	static bool UsesUpdatedRules(Compilation compilation)
	{
		// IModuleSymbol.MemorySafetyRulesVersion reflects both the feature flag and the compilation option, but it
		// is not available in the Roslyn version this generator references.
		if (typeof(IModuleSymbol).GetProperty("MemorySafetyRulesVersion")?.GetValue(compilation.SourceModule) is { } version)
		{
			return Convert.ToInt32(version, System.Globalization.CultureInfo.InvariantCulture) >= 2;
		}

		return compilation.SyntaxTrees.FirstOrDefault()?.Options.Features.ContainsKey(UpdatedMemorySafetyRulesFeature) == true;
	}
}
