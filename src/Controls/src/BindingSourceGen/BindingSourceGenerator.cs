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

		if (lambdaResult.Value.ExpressionBody is not { } lambdaBody)
		{
			return Result<BindingInvocationDescription>.Failure(DiagnosticsFactory.GetterLambdaBodyIsNotExpression(lambdaResult.Value.Body.GetLocation()));
		}

		// A slim binding calls the getter as is, so it only needs to observe the path of `path ?? value` when the value
		// doesn't read the source.
		var getterParameter = context.SemanticModel.GetSymbolInfo(lambdaResult.Value, t).Symbol is IMethodSymbol { Parameters.Length: 1 } getterMethod ? getterMethod.Parameters[0] : null;
		var pathBody = StripParentheses(lambdaBody) is BinaryExpressionSyntax coalesce && coalesce.IsKind(SyntaxKind.CoalesceExpression)
			&& getterParameter is not null && !Reads(coalesce.Right, getterParameter, context.SemanticModel, t)
			? coalesce.Left
			: lambdaBody;

		var hasBindBack = invocationParser.HasBindBack(invocation, interceptedMethodTypeResult.Value, t);
		var lambdaSymbol = context.SemanticModel.GetSymbolInfo(lambdaResult.Value, t).Symbol as IMethodSymbol;
		var isAsyncLambda = lambdaResult.Value.Modifiers.Any(SyntaxKind.AsyncKeyword);
		var hasToken = lambdaSymbol?.Parameters.Length == 2;
		INamedTypeSymbol? bindBackType = null;
		var getterReturnType = lambdaSymbol?.ReturnType;
		ArgumentSyntax? bindBackArgument = null;
		if (hasBindBack)
		{
			var method = context.SemanticModel.GetSymbolInfo(invocation, t).Symbol as IMethodSymbol;
			if (method is null && interceptedMethodTypeResult.Value == InterceptedMethodType.SetBinding
				&& invocation.Expression is MemberAccessExpressionSyntax access)
			{
				// The x:Name field can be generated later. Bind the same overload with a typed receiver
				// instead of using the unrelated delegate type chosen by error recovery.
				var extension = SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
					SyntaxFactory.ParseExpression("global::Microsoft.Maui.Controls.BindableObjectExtensions"), access.Name);
				var receiver = SyntaxFactory.Argument(SyntaxFactory.ParseExpression("default(global::Microsoft.Maui.Controls.BindableObject)!"));
				var call = invocation.WithExpression(extension)
					.WithArgumentList(invocation.ArgumentList.WithArguments(invocation.ArgumentList.Arguments.Insert(0, receiver)));
				method = context.SemanticModel.GetSpeculativeSymbolInfo(invocation.SpanStart, call, SpeculativeBindingOption.BindAsExpression).Symbol as IMethodSymbol;
			}
			bindBackType = method?.Parameters.FirstOrDefault(p => InvocationParser.IsSetterParameter(p.Name))?.Type as INamedTypeSymbol;
			if (method?.Parameters.FirstOrDefault(static p => p.Name == "getter")?.Type is INamedTypeSymbol { DelegateInvokeMethod: { } getter })
				getterReturnType = getter.ReturnType;
			if (bindBackType is null && (bindBackArgument = InvocationParser.GetBindBackArgument(invocation, interceptedMethodTypeResult.Value)) is { } argument)
			{
				var info = context.SemanticModel.GetTypeInfo(argument.Expression, t);
				var arity = InvocationParser.GetBindBackArity(argument.Expression);
				bindBackType = info.ConvertedType is INamedTypeSymbol { DelegateInvokeMethod: { } invoke } converted
					&& (arity == 0 || invoke.Parameters.Length == arity)
						? converted : info.Type as INamedTypeSymbol;
			}
		}
		var bindBackInvoke = bindBackType?.DelegateInvokeMethod;
		if (bindBackInvoke is null)
			bindBackType = null;
		var bindBackHasToken = bindBackInvoke is not null ? bindBackInvoke.Parameters.Length == 3
			: bindBackArgument is not null && InvocationParser.GetBindBackArity(bindBackArgument.Expression) == 3;
		var bindBackReturnsTask = bindBackInvoke is not null ? !bindBackInvoke.ReturnsVoid
			: bindBackArgument?.NameColon?.Name.Identifier.ValueText == "asyncSetter";
		if (!isAsyncLambda && getterReturnType is not null && bindBackInvoke is { Parameters.Length: >= 2 }
			&& AsyncBindingType.Get(getterReturnType).Kind is "Task" or "ValueTask"
			&& !context.SemanticModel.Compilation.ClassifyConversion(getterReturnType, bindBackInvoke.Parameters[1].Type).IsImplicit)
			return Result<BindingInvocationDescription>.Failure(DiagnosticsFactory.AsyncGetterRequiresAwait(lambdaResult.Value.GetLocation()));

		if (isAsyncLambda || hasToken)
		{
			if (lambdaResult.Value.ExpressionBody is not { } expression || lambdaSymbol is null || getterReturnType is null)
				return Result<BindingInvocationDescription>.Failure(DiagnosticsFactory.GetterLambdaBodyIsNotExpression(lambdaResult.Value.Body.GetLocation()));
			if (lambdaSymbol.Parameters.Length is < 1 or > 2
				|| (hasToken && lambdaSymbol.Parameters[1].Type.ToDisplayString() != "System.Threading.CancellationToken"))
				return Result<BindingInvocationDescription>.Failure(DiagnosticsFactory.LambdaParameterCannotBeResolved(lambdaResult.Value.GetLocation()));

			if (AsyncBindingExpression.FindUntrackedPattern(expression) is { } pattern)
				return Result<BindingInvocationDescription>.Failure(DiagnosticsFactory.AsyncGetterUsesUnsupportedPattern(pattern.GetLocation()));

			ITypeSymbol? result = getterReturnType;
			if (isAsyncLambda)
			{
				result = result is INamedTypeSymbol { Name: "AsyncBindingResult", Arity: 1 } bindingResult
					&& SymbolEqualityComparer.Default.Equals(bindingResult.OriginalDefinition,
						context.SemanticModel.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Internals.AsyncBindingResult`1"))
					? bindingResult.TypeArguments[0]
					: AsyncBindingType.Get(result).ResultType;
			}
			if (result is null)
				return Result<BindingInvocationDescription>.Failure(DiagnosticsFactory.LambdaResultCannotBeResolved(expression.GetLocation()));
			if (isAsyncLambda && bindBackInvoke is { Parameters.Length: >= 2 }
				&& !context.SemanticModel.Compilation.ClassifyConversion(result, bindBackInvoke.Parameters[1].Type).IsImplicit)
				return Result<BindingInvocationDescription>.Failure(DiagnosticsFactory.AsyncSetterRequiresAwaitedValue(
					InvocationParser.GetBindBackArgument(invocation, interceptedMethodTypeResult.Value)?.GetLocation() ?? expression.GetLocation()));
			var contextParameter = AsyncBindingExpression.ContextParameterName;
			while (lambdaResult.Value.DescendantTokens().Any(token => token.ValueText == contextParameter))
				contextParameter += "_";
			var cancellationParameter = "__mauiCancellationToken";
			while (lambdaResult.Value.DescendantTokens().Any(token => token.ValueText == cancellationParameter))
				cancellationParameter += "_";
			var updatedMemorySafetyRules = MemorySafetyOptions.From(context.SemanticModel.Compilation).UpdatedRules;
			bool IsFoldedNameOf(SyntaxNode node) => node.Ancestors().Any(ancestor =>
				ancestor is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } } nameOf
				&& context.SemanticModel.GetConstantValue(nameOf, t) is { HasValue: true, Value: string });

			foreach (var node in expression.DescendantNodesAndSelf())
			{
				var symbol = context.SemanticModel.GetSymbolInfo(node, t).Symbol;
				if (symbol is ITypeParameterSymbol parameter
					&& !SymbolEqualityComparer.Default.Equals(parameter, lambdaParamTypeResult.Value)
					&& !SymbolEqualityComparer.Default.Equals(parameter, lambdaSymbol.ReturnType)
					&& !parameter.Locations.Any(location => location.SourceTree == expression.SyntaxTree && expression.Span.Contains(location.SourceSpan))
					&& !IsFoldedNameOf(node))
					return Result<BindingInvocationDescription>.Failure(DiagnosticsFactory.AsyncGetterUsesUnboundTypeParameter(node.GetLocation()));
				if (node is SimpleNameSyntax && symbol is IMethodSymbol { MethodKind: MethodKind.LocalFunction } localFunction
					&& !localFunction.Locations.Any(location => location.SourceTree == expression.SyntaxTree && expression.Span.Contains(location.SourceSpan))
					&& !IsFoldedNameOf(node))
					return Result<BindingInvocationDescription>.Failure(DiagnosticsFactory.AsyncGetterUsesEnclosingLocalFunction(node.GetLocation()));
				if (updatedMemorySafetyRules && symbol?.RequiresUnsafeContextToRead() == true
					&& !PathParser.IsInUnsafeExpression(node))
					return Result<BindingInvocationDescription>.Failure(DiagnosticsFactory.MemberRequiresUnsafeContext(node.GetLocation()));
				if (symbol is IPropertySymbol { GetMethod: { } getter } && !getter.IsAccessible())
					return Result<BindingInvocationDescription>.Failure(DiagnosticsFactory.UnaccessiblePropertyInPath(node.GetLocation()));
				if (symbol is IFieldSymbol field && !field.IsAccessible())
					return Result<BindingInvocationDescription>.Failure(DiagnosticsFactory.UnaccessibleFieldInPath(node.GetLocation()));
				if (symbol is IMethodSymbol { MethodKind: MethodKind.Ordinary } method && !method.IsAccessible())
					return Result<BindingInvocationDescription>.Failure(DiagnosticsFactory.UnableToResolvePath(node.GetLocation()));
			}
			return Result<BindingInvocationDescription>.Success(new BindingInvocationDescription(
				new InterceptableLocationRecord(interceptableLocation.Version, interceptableLocation.Data),
				sourceCodeLocation.ToSimpleLocation(), lambdaParamTypeResult.Value.CreateTypeDescription(enabledNullable),
				getterReturnType.CreateTypeDescription(enabledNullable), new EquatableArray<IPathPart>([]),
				new SetterOptions(false), enabledNullable, interceptedMethodTypeResult.Value, HasBindBack: hasBindBack)
			{
				AsyncResultType = result.CreateTypeDescription(enabledNullable),
				AsyncExpression = AsyncBindingExpression.Rewrite(expression, context.SemanticModel, contextParameter,
					taskResultType: isAsyncLambda ? null : result.CreateTypeDescription(enabledNullable).ToString()).NormalizeWhitespace().ToFullString(),
				AsyncContextParameterName = contextParameter,
				GetterIsAsync = isAsyncLambda,
				GetterHasCancellationToken = hasToken,
				GetterParameterName = "@" + lambdaSymbol.Parameters[0].Name,
				CancellationTokenParameterName = hasToken ? "@" + lambdaSymbol.Parameters[1].Name : cancellationParameter,
				BindBackDelegateType = bindBackType?.CreateTypeDescription(enabledNullable).ToString(),
				BindBackHasCancellationToken = bindBackHasToken,
				BindBackReturnsTask = bindBackReturnsTask,
			});
		}

		var setterValueType = hasBindBack
			? invocationParser.GetBindBackValueType(invocation, interceptedMethodTypeResult.Value, t)
			: null;
		var lambdaReturnTypeResult = setterValueType is not null
			? Result<ITypeSymbol>.Success(setterValueType)
			: GetLambdaReturnType(lambdaBody, context.SemanticModel, t);
		if (lambdaReturnTypeResult.HasDiagnostics)
		{
			return Result<BindingInvocationDescription>.Failure(lambdaReturnTypeResult.Diagnostics);
		}

		var requirements = PathParser.RequiresCallerScope(pathBody, context.SemanticModel, t)
			? PathParser.GetInheritableRequirements(pathBody, context.SemanticModel, t)
			: new EquatableArray<string>([]);
		var pathParser = new PathParser(context, enabledNullable) { ArgumentsInheritRequirements = requirements is not null };
		var pathParseResult = pathParser.ParsePath(pathBody);
		if (pathParseResult.HasDiagnostics)
		{
			return Result<BindingInvocationDescription>.Failure(pathParseResult.Diagnostics);
		}

		var setterOptions = DeriveSetterOptions(lambdaBody, context.SemanticModel, enabledNullable);
		if (hasBindBack || pathBody != lambdaBody)
		{
			// The setter delegate writes the value, and `path ?? value` can't be assigned.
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
			GetterIsParameterMemberChain: !pathParser.HasUnsafeReads && requirements is not null
				&& IsParameterMemberChain(lambdaResult.Value, context.SemanticModel, t))
		{
			Requirements = requirements ?? new EquatableArray<string>([]),
			GetterConversionSourceType = context.SemanticModel.GetConversion(lambdaBody, t).IsUserDefined
				? context.SemanticModel.GetTypeInfo(lambdaBody, t).Type?.CreateTypeDescription(enabledNullable)
				: null,
			// A slim binding calls the getter as is, which must not throw for a null object of its path, as the path that a
			// TypedBinding reads doesn't.
			SlimBinding = interceptedMethodTypeResult.Value == InterceptedMethodType.SetBinding
				&& !bindBackHasToken && !bindBackReturnsTask
				&& !sourceTypeDescription.IsGenericParameter && !propertyTypeDescription.IsGenericParameter
				&& !DereferencesAnObjectThatCanBeNull(pathBody, getterParameter, context.SemanticModel, t)
				? SlimBinding.Describe(invocation, lambdaReturnTypeResult.Value, context.SemanticModel, enabledNullable, t)
				: null,
			CanEmitOptionalUnsafeAccessors = MemorySafetyOptions.From(context.SemanticModel.Compilation) is not
				{ UpdatedRules: true, AllowUnsafe: false },
			BindBackDelegateType = bindBackType?.CreateTypeDescription(enabledNullable).ToString(),
			BindBackHasCancellationToken = bindBackHasToken,
			BindBackReturnsTask = bindBackReturnsTask,
			GetterReturnType = hasBindBack && getterReturnType is { TypeKind: not TypeKind.Error } returnType
				? returnType.CreateTypeDescription(enabledNullable) : null,
		};

		if (pathParser.ValidateUnsafeMembers(binding) is { } unsafeMemberDiagnostic)
		{
			return Result<BindingInvocationDescription>.Failure(unsafeMemberDiagnostic);
		}

		// Only a slim binding calls the getter as is; the other bindings read the path.
		if (pathBody != lambdaBody && binding.SlimBinding is null)
		{
			return Result<BindingInvocationDescription>.Failure(DiagnosticsFactory.UnableToResolvePath(lambdaBody.GetLocation()));
		}

		static ExpressionSyntax StripParentheses(ExpressionSyntax expression)
		{
			while (expression is ParenthesizedExpressionSyntax parenthesized)
				expression = parenthesized.Expression;
			return expression;
		}

		// Whether the path accesses a member or an element of an object that can be null, according to the nullable analysis,
		// without a conditional access. The binding context itself is never null when the getter is called.
		static bool DereferencesAnObjectThatCanBeNull(ExpressionSyntax path, IParameterSymbol? parameter, SemanticModel model, CancellationToken cancellationToken)
		{
			foreach (var node in path.DescendantNodesAndSelf())
			{
				var receiver = node switch
				{
					MemberAccessExpressionSyntax member when member.IsKind(SyntaxKind.SimpleMemberAccessExpression) => member.Expression,
					ElementAccessExpressionSyntax element => element.Expression,
					_ => null,
				};
				if (receiver is null)
					continue;

				receiver = StripParentheses(receiver);
				var symbol = model.GetSymbolInfo(receiver, cancellationToken).Symbol;
				if (symbol is ITypeSymbol or INamespaceSymbol || (parameter is not null && SymbolEqualityComparer.Default.Equals(symbol, parameter)))
					continue;
				var type = model.GetTypeInfo(receiver, cancellationToken);
				if (type.Type is not { IsValueType: true } && type.Nullability.FlowState != NullableFlowState.NotNull)
					return true;
			}
			return false;
		}

		static bool Reads(ExpressionSyntax expression, IParameterSymbol parameter, SemanticModel model, CancellationToken cancellationToken)
			=> expression.DescendantNodesAndSelf().Any(node => node is IdentifierNameSyntax identifier
				&& SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(identifier, cancellationToken).Symbol, parameter));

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
					case ElementAccessExpressionSyntax element when IsSupportedIndex(element, element.Expression, element.ArgumentList.Arguments):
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
						parenthesized.Expression is not ConditionalAccessExpressionSyntax grouped || parenthesized.Parent == lambda
						|| PathParser.IsDereferencedConditionalResult(grouped, model):
						expression = parenthesized.Expression;
						break;
					case IdentifierNameSyntax identifier when model.GetSymbolInfo(identifier, cancellationToken).Symbol is IParameterSymbol parameter:
						return lambda.Span.Contains(parameter.DeclaringSyntaxReferences[0].Span);
					default:
						return false;
				}

				bool IsSupportedConditionalBranch(ExpressionSyntax branch) => branch switch
				{
					MemberBindingExpressionSyntax binding => model.GetSymbolInfo(binding, cancellationToken).Symbol
						is { ContainingType.IsExtension: false } symbol && symbol.IsGetterAccessible(),
					ElementBindingExpressionSyntax binding => PathParser.GetConditionalBindingReceiver(binding) is { } receiver
						&& IsSupportedIndex(binding, receiver, binding.ArgumentList.Arguments),
					MemberAccessExpressionSyntax member => IsSupportedConditionalBranch(member.Expression),
					InvocationExpressionSyntax call => call.Expression is MemberBindingExpressionSyntax
						|| call.Expression is MemberAccessExpressionSyntax access && IsSupportedConditionalBranch(access.Expression),
					ConditionalAccessExpressionSyntax nested => IsSupportedConditionalBranch(nested.Expression)
						&& IsSupportedConditionalBranch(nested.WhenNotNull),
					_ => false,
				};

				bool IsSupportedIndex(ExpressionSyntax element, ExpressionSyntax receiver, SeparatedSyntaxList<ArgumentSyntax> arguments)
				{
					if (arguments.Count != 1)
						return false;

					var indexType = model.GetTypeInfo(arguments[0].Expression, cancellationToken);
					if (arguments[0].NameColon is null && indexType.ConvertedType?.TypeKind != TypeKind.Enum &&
						indexType.Type?.SpecialType is not (SpecialType.System_Int32 or SpecialType.System_String))
						return false;

					return model.GetTypeInfo(receiver, cancellationToken).Type is IArrayTypeSymbol ||
						model.GetSymbolInfo(element, cancellationToken).Symbol is IPropertySymbol { ContainingType.IsExtension: false } indexer &&
						indexer.IsGetterAccessible();
				}
			}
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

	private static Result<ITypeSymbol> GetLambdaReturnType(ExpressionSyntax lambdaBody, SemanticModel semanticModel, CancellationToken t)
	{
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
