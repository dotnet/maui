using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Microsoft.Maui.Controls.BindingSourceGen;

/// <summary>Instruments the dependencies read by an explicit async expression, including reads after an await.</summary>
public static class AsyncBindingExpression
{
	public const string ContextParameterName = "__mauiAsyncContext";
	public const string GeneratedPropertyRead = "MauiGeneratedPropertyRead";

	public static CSharpSyntaxNode Rewrite(ExpressionSyntax expression, SemanticModel semanticModel, string contextName, string? taskResultType = null)
		=> new DependencyRewriter(semanticModel, contextName, expression).RewriteBody(taskResultType);

	/// <summary>Finds patterns with implicit member reads in code whose dependencies the binding observes.</summary>
	public static SyntaxNode? FindUntrackedPattern(ExpressionSyntax expression)
		=> expression.DescendantNodesAndSelf(static node => node switch
		{
			AnonymousFunctionExpressionSyntax callback => !IsStaticCallback(callback.Modifiers),
			LocalFunctionStatementSyntax callback => !IsStaticCallback(callback.Modifiers),
			_ => true,
		}).FirstOrDefault(static node =>
			node is PropertyPatternClauseSyntax { Subpatterns.Count: > 0 } or PositionalPatternClauseSyntax or ListPatternSyntax);

	static bool IsStaticCallback(SyntaxTokenList modifiers) => modifiers.Any(SyntaxKind.StaticKeyword);

	sealed class DependencyRewriter(SemanticModel model, string contextName, ExpressionSyntax expression) : CSharpSyntaxRewriter
	{
		const int PublicProperties = 512; // DynamicallyAccessedMemberTypes.PublicProperties
		readonly Stack<string?> _conditionalReceivers = new();
		HashSet<string>? _identifiers;
		List<StatementSyntax>? _indexReaders;
		readonly INamedTypeSymbol? _reflectionType = model.Compilation.GetTypeByMetadataName("System.Type");
		readonly bool _canReadIndex = model.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Internals.AsyncBindingContext")
			?.GetMembers("ReadIndex").Length > 0;
		readonly bool _canReadIndexedType = model.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Internals.AsyncBindingContext")
			?.GetMembers("ReadIndex").OfType<IMethodSymbol>().Any(static method => method.Arity == 2) == true;
		readonly bool _canWrapMissingIndex = model.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Internals.AsyncBindingContext")
			?.GetMembers("WrapMissingIndexException").Length > 0;
		bool _trackDependencies = true;

		public CSharpSyntaxNode RewriteBody(string? taskResultType)
		{
			var body = (ExpressionSyntax)Visit(expression)!;
			if (taskResultType is not null)
				body = SyntaxFactory.ParseExpression($"global::System.Threading.Tasks.Task.FromResult<{taskResultType}>({body})");
			return _indexReaders is null ? body : SyntaxFactory.Block(_indexReaders.Append(SyntaxFactory.ReturnStatement(body)));
		}

		public override SyntaxNode? VisitParenthesizedLambdaExpression(ParenthesizedLambdaExpressionSyntax node)
			=> VisitCallback(node.Modifiers, () => node.ExpressionBody is { } body && RewriteVoidConditional(body) is { } conditional
				? ((ParenthesizedLambdaExpressionSyntax)base.VisitParenthesizedLambdaExpression(node)!).WithBody(SyntaxFactory.Block(conditional))
				: base.VisitParenthesizedLambdaExpression(node));

		public override SyntaxNode? VisitSimpleLambdaExpression(SimpleLambdaExpressionSyntax node)
			=> VisitCallback(node.Modifiers, () => node.ExpressionBody is { } body && RewriteVoidConditional(body) is { } conditional
				? ((SimpleLambdaExpressionSyntax)base.VisitSimpleLambdaExpression(node)!).WithBody(SyntaxFactory.Block(conditional))
				: base.VisitSimpleLambdaExpression(node));

		public override SyntaxNode? VisitAnonymousMethodExpression(AnonymousMethodExpressionSyntax node)
			=> VisitCallback(node.Modifiers, () => base.VisitAnonymousMethodExpression(node));

		public override SyntaxNode? VisitLocalFunctionStatement(LocalFunctionStatementSyntax node)
			=> VisitCallback(node.Modifiers, () => base.VisitLocalFunctionStatement(node));

		SyntaxNode? VisitCallback(SyntaxTokenList modifiers, Func<SyntaxNode?> visit)
		{
			// Static callbacks cannot capture the outer getter's binding context.
			var trackDependencies = _trackDependencies;
			_trackDependencies &= !IsStaticCallback(modifiers);
			try
			{
				return visit();
			}
			finally
			{
				_trackDependencies = trackDependencies;
			}
		}

		public override SyntaxNode? VisitExpressionStatement(ExpressionStatementSyntax node)
			=> RewriteVoidConditional(node.Expression) is { } conditional
				? SyntaxFactory.Block(conditional).WithTriviaFrom(node)
				: base.VisitExpressionStatement(node);

		IfStatementSyntax? RewriteVoidConditional(ExpressionSyntax expression)
		{
			if (expression is not ConditionalAccessExpressionSyntax conditional
				|| model.GetTypeInfo(conditional).Type?.SpecialType != SpecialType.System_Void)
				return null;

			var receiver = (ExpressionSyntax)Visit(conditional.Expression)!;
			var local = ReserveConditionalReceiver(conditional);
			_conditionalReceivers.Push(local);
			StatementSyntax branch = RewriteVoidConditional(conditional.WhenNotNull)
				?? (StatementSyntax)SyntaxFactory.ExpressionStatement((ExpressionSyntax)Visit(conditional.WhenNotNull)!);
			_conditionalReceivers.Pop();
			return SyntaxFactory.IfStatement(SyntaxFactory.ParseExpression($"({receiver}) is {{ }} {local}"),
				branch);
		}

		public override SyntaxNode? VisitConditionalAccessExpression(ConditionalAccessExpressionSyntax node)
		{
			var receiver = (ExpressionSyntax)Visit(node.Expression)!;
			var resultType = model.GetTypeInfo(node).Type;
			// A sibling generator can define the receiver after this semantic model was built.
			if (resultType is null or IErrorTypeSymbol
				&& node.WhenNotNull is MemberAccessExpressionSyntax
				&& GetReadType(node.WhenNotNull) is { TypeKind: not (TypeKind.Error or TypeKind.Dynamic) } propertyType)
			{
				if (propertyType.IsReferenceType)
					resultType = propertyType.WithNullableAnnotation(NullableAnnotation.Annotated);
				else if (propertyType is INamedTypeSymbol { IsValueType: true, IsRefLikeType: false, SpecialType: not SpecialType.System_Void } valueType
					&& !ContainsAnonymousType(valueType))
					resultType = valueType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T
						? valueType : model.Compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(valueType);
			}
			var containsAnonymousType = resultType is not null && ContainsAnonymousType(resultType);
			var needsAnonymousLift = containsAnonymousType && resultType is { IsValueType: true }
				&& !SymbolEqualityComparer.Default.Equals(resultType, model.GetTypeInfo(node.WhenNotNull).Type);
			if (resultType is null or { TypeKind: TypeKind.Error } or { SpecialType: SpecialType.System_Void } || needsAnonymousLift)
			{
				_conditionalReceivers.Push(null);
				var statement = (ExpressionSyntax)Visit(node.WhenNotNull)!;
				_conditionalReceivers.Pop();
				var receiverType = GetReadType(node.Expression);
				if (!IsReflectionType(receiverType))
				{
					if (node.WhenNotNull is InvocationExpressionSyntax { Expression: MemberBindingExpressionSyntax method })
						receiver = Track(receiver, method.Name.Identifier.ValueText);
					else if (node.WhenNotNull is MemberBindingExpressionSyntax member
						&& (model.GetSymbolInfo(member).Symbol is IPropertySymbol or IFieldSymbol
							|| IsGeneratedPropertyRead(member, member.Name, receiverType)
							|| LookupInstanceRead(member, member.Name, receiverType) is not null))
						receiver = Track(receiver, member.Name.Identifier.ValueText);
				}
				return node.WithExpression(receiver).WithWhenNotNull(statement);
			}

			var local = ReserveConditionalReceiver(node);
			_conditionalReceivers.Push(local);
			var branch = (ExpressionSyntax)Visit(node.WhenNotNull)!;
			_conditionalReceivers.Pop();
			if (containsAnonymousType)
				return SyntaxFactory.ParseExpression($"(({receiver}) is {{ }} {local} ? ({branch}) : default)");
			var format = SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
				SymbolDisplayFormat.FullyQualifiedFormat.MiscellaneousOptions | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
			var typeName = resultType.ToDisplayString(format);
			return SyntaxFactory.ParseExpression($"(({receiver}) is {{ }} {local} ? ({typeName})({branch}) : default({typeName}))");
		}

		string ReserveConditionalReceiver(ConditionalAccessExpressionSyntax node)
			=> ReserveIdentifier($"__mauiConditional{node.SpanStart}");

		string ReserveIdentifier(string name)
		{
			if (_identifiers is null)
			{
				var scope = expression.Ancestors().FirstOrDefault(static node => node is LambdaExpressionSyntax or MethodDeclarationSyntax)
					?? expression;
				_identifiers = new HashSet<string>(scope.DescendantTokens().Where(static token => token.IsKind(SyntaxKind.IdentifierToken))
					.Select(static token => token.ValueText), StringComparer.Ordinal);
			}
			while (!_identifiers.Add(name))
				name += "_";
			return name;
		}

		public override SyntaxNode? VisitMemberBindingExpression(MemberBindingExpressionSyntax node)
			=> _conditionalReceivers.Peek() is { } receiver
				? SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
					IsReflectionType(model.GetSymbolInfo(node).Symbol?.ContainingType)
						? SyntaxFactory.IdentifierName(receiver)
						: Track(SyntaxFactory.IdentifierName(receiver), node.Name.Identifier.ValueText), (SimpleNameSyntax)Visit(node.Name)!)
				: base.VisitMemberBindingExpression(node);

		public override SyntaxNode? VisitElementBindingExpression(ElementBindingExpressionSyntax node)
		{
			if (_conditionalReceivers.Peek() is not { } receiver)
				return base.VisitElementBindingExpression(node);

			var access = SyntaxFactory.ElementAccessExpression(
				Track(SyntaxFactory.IdentifierName(receiver), GetIndexerDependency(node, node.ArgumentList)),
				(BracketedArgumentListSyntax)Visit(node.ArgumentList)!);
			return node.Parent is ConditionalAccessExpressionSyntax conditional
				? RewriteIndexAccess(node, node.ArgumentList, access, conditional.Expression)
				: access;
		}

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
			var receiverType = GetReadType(node.Expression);
			if (symbol is null
				&& model.GetTypeInfo(node.Expression).Type is null or IErrorTypeSymbol)
				symbol = LookupInstanceRead(node, node.Name, receiverType);
			if (symbol is IPropertySymbol or IFieldSymbol or IMethodSymbol
				&& !IsReflectionType(receiverType)
				&& receiverType is not { IsValueType: true }
				&& !UsesPreservedConditionalReceiver(node.Expression))
				receiver = Track(receiver, symbol.Name, required: symbol is not IMethodSymbol { MethodKind: MethodKind.ReducedExtension }
					&& receiverType is { IsReferenceType: true });
			else if (_trackDependencies && symbol is null && receiverType?.TypeKind == TypeKind.Dynamic
				&& !UsesPreservedConditionalReceiver(node.Expression))
			{
				// Bind the tracking call statically, but keep the caller's member access dynamic.
				var tracked = Track(SyntaxFactory.ParseExpression($"(object?)({receiver})"), node.Name.Identifier.ValueText);
				receiver = SyntaxFactory.ParseExpression($"((dynamic){tracked})");
			}
			else if (_trackDependencies && IsGeneratedPropertyRead(node, node.Name, receiverType)
				&& !UsesPreservedConditionalReceiver(node.Expression))
				receiver = Track(receiver, node.Name.Identifier.ValueText, required: true);
			if (symbol is IMethodSymbol { ReducedFrom: { } extension } method
				&& extension.Parameters[0].RefKind == RefKind.None
				&& model.GetTypeInfo(node).ConvertedType is INamedTypeSymbol { DelegateInvokeMethod: { } invoke } delegateType
				&& !ContainsAnonymousType(delegateType))
				return RewriteExtensionMethodGroup(node, receiver, method, extension, delegateType, invoke);
			return node.WithExpression(receiver).WithName((SimpleNameSyntax)Visit(node.Name)!);
		}

		bool IsGeneratedPropertyRead(ExpressionSyntax node, SimpleNameSyntax name, ITypeSymbol? receiverType)
			=> GetGeneratedPropertyType(node, name, receiverType) is not null;

		ISymbol? LookupInstanceRead(ExpressionSyntax node, SimpleNameSyntax name, ITypeSymbol? receiverType)
			=> receiverType is { TypeKind: not TypeKind.Error } && name is IdentifierNameSyntax
				? model.LookupSymbols(node.SpanStart, receiverType, name.Identifier.ValueText)
					.FirstOrDefault(static candidate => candidate is IPropertySymbol { IsStatic: false } or IFieldSymbol { IsStatic: false })
				: null;

		ITypeSymbol? GetGeneratedPropertyType(ExpressionSyntax node, SimpleNameSyntax name, ITypeSymbol? receiverType)
			=> name is IdentifierNameSyntax && receiverType is { IsReferenceType: true, TypeKind: not TypeKind.Error }
				&& model.GetSymbolInfo(node) is { Symbol: null, CandidateReason: CandidateReason.None }
				&& receiverType.TryGetObservablePropertyType(name.Identifier.ValueText, model.Compilation, out var propertyType)
				&& propertyType is { TypeKind: not TypeKind.Error } ? propertyType : null;

		ITypeSymbol? GetReadType(ExpressionSyntax node)
		{
			var type = model.GetTypeInfo(node).Type;
			if (type is not (null or IErrorTypeSymbol))
				return type;
			if (node is ParenthesizedExpressionSyntax parenthesized)
				return GetReadType(parenthesized.Expression);
			var (receiver, name) = node switch
			{
				MemberAccessExpressionSyntax member => (member.Expression, member.Name),
				MemberBindingExpressionSyntax binding => (binding.Ancestors().OfType<ConditionalAccessExpressionSyntax>()
					.FirstOrDefault(conditional => conditional.WhenNotNull.Span.Contains(binding.Span))?.Expression, binding.Name),
				_ => (null, null),
			};
			if (receiver is not null && name is not null && GetReadType(receiver) is { TypeKind: not TypeKind.Error } receiverType)
				return GetGeneratedPropertyType(node, name, receiverType)
					?? (LookupInstanceRead(node, name, receiverType) switch
					{
						IPropertySymbol property => property.Type,
						IFieldSymbol field => field.Type,
						_ => type,
					});
			return type;
		}

		ExpressionSyntax RewriteExtensionMethodGroup(MemberAccessExpressionSyntax node, ExpressionSyntax receiver,
			IMethodSymbol method, IMethodSymbol extension, INamedTypeSymbol delegateType, IMethodSymbol invoke)
		{
			var format = SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
				SymbolDisplayFormat.FullyQualifiedFormat.MiscellaneousOptions | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
			string Type(ITypeSymbol type) => type.ToDisplayString(format);
			string Modifier(RefKind kind) => kind switch
			{
				RefKind.Ref => "ref ",
				RefKind.Out => "out ",
				RefKind.In or RefKind.RefReadOnlyParameter => "in ",
				_ => "",
			};
			var inferTypeArguments = method.TypeArguments.Any(ContainsAnonymousType);
			var typeArguments = method.IsGenericMethod && !inferTypeArguments ? $"<{string.Join(", ", method.TypeArguments.Select(Type))}>" : "";
			var receiverName = $"{contextName}ExtensionReceiver{node.SpanStart}";
			var parameterNames = invoke.Parameters.Select((_, index) => $"{receiverName}_{index}").ToArray();
			var parameters = invoke.Parameters.Select((parameter, index) =>
				$"{(parameter.RefKind == RefKind.RefReadOnlyParameter ? "ref readonly " : Modifier(parameter.RefKind))}{Type(parameter.Type)} {parameterNames[index]}");
			var arguments = method.Parameters.Select((parameter, index) => parameter.RefKind != RefKind.None
				? $"{Modifier(parameter.RefKind)}{parameterNames[index]}"
				: ContainsAnonymousType(parameter.Type) ? parameterNames[index] : $"({Type(parameter.Type)}){parameterNames[index]}");
			var receiverType = (method.IsGenericMethod ? extension.Construct(method.TypeArguments.ToArray()) : extension).Parameters[0].Type;
			var delegateName = Type(delegateType);
			var callArguments = string.Join(", ", new[] { receiverName }.Concat(arguments));
			var returnsRef = invoke.ReturnsByRef || invoke.ReturnsByRefReadonly ? "ref " : "";
			var forwarder = $"({string.Join(", ", parameters)}) => {returnsRef}{Type(extension.ContainingType)}.@{method.Name}{typeArguments}({callArguments})";
			// Bind the receiver now, not when the forwarded delegate is invoked.
			if (ContainsAnonymousType(receiverType))
				return SyntaxFactory.ParseExpression(
					$"(({receiver}) switch {{ var {receiverName} => ({delegateName})({forwarder}) }})").WithTriviaFrom(node);
			return SyntaxFactory.ParseExpression($"""
				((global::System.Func<{Type(receiverType)}, {delegateName}>)(static ({receiverName}) => {forwarder}))({receiver})
				""").WithTriviaFrom(node);
		}

		public override SyntaxNode? VisitArgument(ArgumentSyntax node)
		{
			var rewritten = (ArgumentSyntax)base.VisitArgument(node)!;
			if (node is { Parent: TupleExpressionSyntax tuple, NameColon: null }
				&& node.Expression is IdentifierNameSyntax identifier
				&& rewritten.Expression is not IdentifierNameSyntax
				&& model.GetTypeInfo(tuple).Type is INamedTypeSymbol { IsTupleType: true } tupleType
				&& tupleType.TupleElements[tuple.Arguments.IndexOf(node)] is { } element
				&& !SymbolEqualityComparer.Default.Equals(element, element.CorrespondingTupleField))
			{
				return rewritten.WithNameColon(SyntaxFactory.NameColon(identifier.WithoutTrivia()));
			}
			return rewritten;
		}

		public override SyntaxNode? VisitAnonymousObjectMemberDeclarator(AnonymousObjectMemberDeclaratorSyntax node)
		{
			var rewritten = (AnonymousObjectMemberDeclaratorSyntax)base.VisitAnonymousObjectMemberDeclarator(node)!;
			if (node is { NameEquals: null, Expression: IdentifierNameSyntax identifier }
				&& rewritten.Expression is not IdentifierNameSyntax)
			{
				return rewritten.WithNameEquals(SyntaxFactory.NameEquals(identifier.WithoutTrivia()));
			}
			return rewritten;
		}

		public override SyntaxNode? VisitIdentifierName(IdentifierNameSyntax node)
		{
			if (node.Parent is MemberAccessExpressionSyntax { Name: var name } && ReferenceEquals(name, node))
				return node;
			var symbol = model.GetSymbolInfo(node).Symbol;
			// Contextual var can represent types that cannot be named in generated code.
			if (node.IsVar && (node.Parent is DeclarationExpressionSyntax { Designation: ParenthesizedVariableDesignationSyntax }
				|| (symbol is not INamedTypeSymbol { Name: "var" } && model.GetAliasInfo(node) is null)))
				return node;
			if (symbol is ILocalSymbol { IsConst: true } local && model.GetConstantValue(node) is { HasValue: true } constant)
			{
				var literal = FormatConstant(constant.Value);
				return SyntaxFactory.ParseExpression($"(({local.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)})({literal}))").WithTriviaFrom(node);
			}
			if (symbol is INamedTypeSymbol type)
				return SyntaxFactory.ParseName(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).WithTriviaFrom(node);
			if (symbol is { IsStatic: true, ContainingType: { } containingType }
				and not IMethodSymbol { MethodKind: MethodKind.LocalFunction })
				return SyntaxFactory.ParseExpression($"{containingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{node.Identifier}").WithTriviaFrom(node);
			return node;
		}

		public override SyntaxNode? VisitQualifiedName(QualifiedNameSyntax node)
			=> model.GetSymbolInfo(node).Symbol is INamedTypeSymbol type ? Qualify(type, node) : base.VisitQualifiedName(node);

		public override SyntaxNode? VisitAliasQualifiedName(AliasQualifiedNameSyntax node)
			=> model.GetSymbolInfo(node).Symbol is INamedTypeSymbol type ? Qualify(type, node) : base.VisitAliasQualifiedName(node);

		public override SyntaxNode? VisitGenericName(GenericNameSyntax node)
		{
			var rewritten = (GenericNameSyntax)base.VisitGenericName(node)!;
			if (node.Parent is MemberAccessExpressionSyntax { Name: var name } && name == node
				|| node.Parent is MemberBindingExpressionSyntax or QualifiedNameSyntax or AliasQualifiedNameSyntax)
				return rewritten;
			var symbol = model.GetSymbolInfo(node).Symbol;
			if (symbol is INamedTypeSymbol type)
				return Qualify(type, node);
			if (symbol is IMethodSymbol { IsStatic: true, MethodKind: not MethodKind.LocalFunction, ContainingType: { } owner })
				return SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, Qualify(owner, node), rewritten).WithTriviaFrom(node);
			return rewritten;
		}

		static NameSyntax Qualify(INamedTypeSymbol type, SyntaxNode node)
			=> SyntaxFactory.ParseName(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).WithTriviaFrom(node);

		static bool ContainsAnonymousType(ITypeSymbol type) => type switch
		{
			INamedTypeSymbol { IsAnonymousType: true } => true,
			INamedTypeSymbol named => named.TypeArguments.Any(ContainsAnonymousType)
				|| named.ContainingType is { } containingType && ContainsAnonymousType(containingType),
			IArrayTypeSymbol array => ContainsAnonymousType(array.ElementType),
			_ => false,
		};

		static string FormatConstant(object? value)
		{
			var culture = System.Globalization.CultureInfo.InvariantCulture;
			return value switch
			{
				null => "null",
				float number when float.IsNaN(number) => "global::System.Single.NaN",
				float number when float.IsPositiveInfinity(number) => "global::System.Single.PositiveInfinity",
				float number when float.IsNegativeInfinity(number) => "global::System.Single.NegativeInfinity",
				float number => number.ToString("R", culture) + "F",
				double number when double.IsNaN(number) => "global::System.Double.NaN",
				double number when double.IsPositiveInfinity(number) => "global::System.Double.PositiveInfinity",
				double number when double.IsNegativeInfinity(number) => "global::System.Double.NegativeInfinity",
				double number => number.ToString("R", culture) + "D",
				decimal number => number.ToString(culture) + "M",
				_ => SymbolDisplay.FormatPrimitive(value, quoteStrings: true, useHexadecimalNumbers: false)
					?? throw new InvalidOperationException($"Unsupported binding constant type: {value.GetType()}."),
			};
		}

		public override SyntaxNode? VisitElementAccessExpression(ElementAccessExpressionSyntax node)
		{
			var rewritten = (ElementAccessExpressionSyntax)base.VisitElementAccessExpression(node)!;
			var receiverType = model.GetTypeInfo(node.Expression).Type;
			if (receiverType is { IsValueType: true } || UsesPreservedConditionalReceiver(node.Expression))
				return rewritten;

			rewritten = rewritten.WithExpression(Track(rewritten.Expression, GetIndexerDependency(node, node.ArgumentList),
				required: receiverType is { IsReferenceType: true }));
			return RewriteIndexAccess(node, node.ArgumentList, rewritten, node.Expression);
		}

		ExpressionSyntax RewriteIndexAccess(ExpressionSyntax node, BracketedArgumentListSyntax arguments,
			ElementAccessExpressionSyntax rewritten, ExpressionSyntax receiver)
		{
			if (!_canReadIndex || !_trackDependencies || model.GetTypeInfo(receiver).Type is not { IsReferenceType: true } receiverType
				|| arguments.Arguments.Count != 1 || arguments.Arguments[0].NameColon is not null)
				return rewritten;

			var resultType = model.GetTypeInfo(node).Type;
			if (resultType is null or { IsRefLikeType: true } or IPointerTypeSymbol or IFunctionPointerTypeSymbol
				|| !(IsAwaitedRead(node, resultType.IsReferenceType) || IsReadAfterAwait(node, receiver, resultType, receiverType is IArrayTypeSymbol)))
				return rewritten;

			var symbol = model.GetSymbolInfo(node).Symbol;
			var keyType = symbol switch
			{
				IPropertySymbol { ReturnsByRef: false, ReturnsByRefReadonly: false } indexer when indexer.Parameters.Length == 1
					&& indexer.Parameters[0] is { RefKind: RefKind.None, IsParams: false } parameter => parameter.Type,
				null when receiverType is IArrayTypeSymbol { Rank: 1, IsSZArray: true }
					&& model.GetTypeInfo(arguments.Arguments[0].Expression).ConvertedType is { SpecialType: SpecialType.System_Int32 } indexType => indexType,
				_ => null,
			};
			if (keyType is null or { IsRefLikeType: true } or IPointerTypeSymbol or IFunctionPointerTypeSymbol)
				return rewritten;

			// Evaluate the receiver and key outside the helper so only the access itself can signal a missing path.
			var format = SymbolDisplayFormat.FullyQualifiedFormat.AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
			var receiverName = $"{contextName}IndexReceiver{node.SpanStart}";
			var keyName = $"{contextName}IndexKey{node.SpanStart}";
			var key = rewritten.ArgumentList.Arguments[0].Expression.ToString();
			var annotation = GetIndexAnnotation(resultType, symbol);
			string typeArguments;
			if (ContainsAnonymousType(receiverType) || ContainsAnonymousType(resultType) || ContainsAnonymousType(keyType))
			{
				typeArguments = "";
				if (!ContainsAnonymousType(keyType))
					// Keep the indexer's implicit key conversion without naming the receiver or result types.
					key = $"global::System.ValueTuple.Create<{keyType.ToDisplayString(format)}>({key}).Item1";
				else if (!SymbolEqualityComparer.Default.Equals(model.GetTypeInfo(arguments.Arguments[0].Expression).Type, keyType))
					return rewritten;
			}
			else
			{
				var receiverTypeName = receiverType.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(format);
				var keyTypeName = keyType.ToDisplayString(format);
				if (annotation != 0 && _canWrapMissingIndex)
				{
					// Keep the indexer's contract on a direct call, not on an unannotated Func return.
					var reader = ReserveIdentifier($"{contextName}ReadIndex{node.SpanStart}");
					receiverName = ReserveIdentifier(receiverName);
					keyName = ReserveIdentifier(keyName);
					var exception = ReserveIdentifier($"{contextName}IndexError{node.SpanStart}");
					var missing = ReserveIdentifier($"{contextName}MissingIndex{node.SpanStart}");
					var flags = annotation.ToString(System.Globalization.CultureInfo.InvariantCulture);
					(_indexReaders ??= []).Add(SyntaxFactory.ParseStatement($$"""
						[return: global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(
							(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes)({{flags}}))]
						static {{resultType.ToDisplayString(format)}} {{reader}}({{receiverTypeName}} {{receiverName}}, {{keyTypeName}} {{keyName}})
						{
							try { return {{receiverName}}[{{keyName}}]; }
							catch (global::System.Exception {{exception}}) when (
								global::Microsoft.Maui.Controls.Internals.AsyncBindingContext.WrapMissingIndexException({{exception}}) is { } {{missing}})
							{
								throw {{missing}};
							}
						}
						"""));
					return SyntaxFactory.ParseExpression($"{reader}({rewritten.Expression}!, {key})").WithTriviaFrom(node);
				}
				typeArguments = _canReadIndexedType && annotation == PublicProperties
					&& resultType.NullableAnnotation != NullableAnnotation.Annotated
					? $"<{receiverTypeName}, {keyTypeName}>"
					: $"<{receiverTypeName}, {keyTypeName}, {resultType.ToDisplayString(format)}>";
			}
			return SyntaxFactory.ParseExpression($"""
				{contextName}.ReadIndex{typeArguments}(
					{rewritten.Expression}!, {key}, static ({receiverName}, {keyName}) => {receiverName}[{keyName}])
				""").WithTriviaFrom(node);
		}

		int GetIndexAnnotation(ITypeSymbol resultType, ISymbol? indexer)
		{
			if (!SymbolEqualityComparer.Default.Equals(resultType, _reflectionType) || indexer is not IPropertySymbol property)
				return 0;

			return ReadAnnotation(property.GetMethod?.GetReturnTypeAttributes() ?? []) ?? ReadAnnotation(property.GetAttributes()) ?? 0;

			static int? ReadAnnotation(ImmutableArray<AttributeData> attributes)
			{
				foreach (var attribute in attributes)
					if (attribute.AttributeClass?.ToDisplayString() is "System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembersAttribute"
						&& attribute.ConstructorArguments.Length == 1 && attribute.ConstructorArguments[0].Value is int value)
						return value;
				return null;
			}
		}

		static bool IsReadAfterAwait(ExpressionSyntax node, ExpressionSyntax receiver, ITypeSymbol resultType, bool isArray)
		{
			while (receiver is not AwaitExpressionSyntax)
			{
				var inner = receiver switch
				{
					ParenthesizedExpressionSyntax parenthesized => parenthesized.Expression,
					PostfixUnaryExpressionSyntax suppress when suppress.IsKind(SyntaxKind.SuppressNullableWarningExpression) => suppress.Operand,
					MemberAccessExpressionSyntax member => member.Expression,
					ElementAccessExpressionSyntax index => index.Expression,
					InvocationExpressionSyntax invocation => invocation.Expression,
					ConditionalAccessExpressionSyntax conditional => conditional.Expression,
					_ => null,
				};
				if (inner is null)
					return false;
				receiver = inner;
			}

			// A helper call returns a value; it cannot replace an array element used as a variable.
			while (node.Parent is ParenthesizedExpressionSyntax
				or PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression })
				node = (ExpressionSyntax)node.Parent;
			while (node.Parent is ArgumentSyntax { Parent: TupleExpressionSyntax tuple })
				node = tuple;

			return node.Parent switch
			{
				AssignmentExpressionSyntax assignment when assignment.Left == node => false,
				ArgumentSyntax { RefKindKeyword.RawKind: not 0 } or RefExpressionSyntax => false,
				PrefixUnaryExpressionSyntax unary when unary.IsKind(SyntaxKind.PreIncrementExpression)
					|| unary.IsKind(SyntaxKind.PreDecrementExpression) || unary.IsKind(SyntaxKind.AddressOfExpression) => false,
				PostfixUnaryExpressionSyntax unary when unary.IsKind(SyntaxKind.PostIncrementExpression)
					|| unary.IsKind(SyntaxKind.PostDecrementExpression) => false,
				MemberAccessExpressionSyntax member when isArray && resultType.IsValueType && member.Expression == node => false,
				ConditionalAccessExpressionSyntax conditional when isArray && resultType.IsValueType && conditional.Expression == node => false,
				_ => true,
			};
		}

		bool IsAwaitedRead(ExpressionSyntax expression, bool canFollowMemberAccess)
		{
			while (expression.Parent is ExpressionSyntax parent
				&& (parent is ParenthesizedExpressionSyntax
					or PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression }
					or ConditionalAccessExpressionSyntax
					|| parent is MemberAccessExpressionSyntax member && member.Expression == expression
						&& (canFollowMemberAccess || IsTaskConfigureAwait(member))
					|| IsTaskConfigureAwait(expression)))
				expression = parent;
			return expression.Parent is AwaitExpressionSyntax;
		}

		bool IsTaskConfigureAwait(ExpressionSyntax expression)
			=> expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait" }
				or MemberBindingExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait" }
			&& expression.Parent is InvocationExpressionSyntax invocation && invocation.Expression == expression
			&& model.GetSymbolInfo(invocation).Symbol is IMethodSymbol
			{
				ContainingType: { MetadataName: "Task" or "Task`1" or "ValueTask" or "ValueTask`1" } owner,
			} && owner.ContainingNamespace.ToDisplayString() == "System.Threading.Tasks";

		public override SyntaxNode? VisitInvocationExpression(InvocationExpressionSyntax node)
		{
			if (node.GetAnnotations(GeneratedPropertyRead).FirstOrDefault()?.Data is { } propertyName)
			{
				var receiver = (ExpressionSyntax)Visit(node.ArgumentList.Arguments[0].Expression)!;
				return SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, Track(receiver, propertyName, required: true),
					SyntaxFactory.IdentifierName("@" + propertyName));
			}
			if (model.GetSymbolInfo(node).Symbol is IMethodSymbol { ReducedFrom: not null } reduced
				&& reduced.GetConstructedReducedFrom() is { } extension)
			{
				SimpleNameSyntax? name = null;
				ExpressionSyntax? receiver = null;
				ITypeSymbol? receiverType = null;
				if (node.Expression is MemberAccessExpressionSyntax access)
				{
					name = access.Name;
					receiver = (ExpressionSyntax)Visit(access.Expression)!;
					receiverType = model.GetTypeInfo(access.Expression).Type;
				}
				else if (node.Expression is MemberBindingExpressionSyntax member && _conditionalReceivers.Peek() is { } local)
				{
					name = member.Name;
					receiver = SyntaxFactory.IdentifierName(local);
				}
				if (name is not null && receiver is not null)
				{
					var format = SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
						SymbolDisplayFormat.FullyQualifiedFormat.MiscellaneousOptions | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
					TypeSyntax TypeName(ITypeSymbol type) => SyntaxFactory.ParseTypeName(type.ToDisplayString(format));
					var receiverParameter = extension.Parameters[0];
					var receiverArgument = SyntaxFactory.Argument(receiver);
					if (receiverParameter.RefKind == RefKind.Ref)
						receiverArgument = receiverArgument.WithRefKindKeyword(SyntaxFactory.Token(SyntaxKind.RefKeyword));
					else
					{
						var formalType = receiverParameter.Type;
						var tracked = formalType.IsRefLikeType || receiverType is { IsRefLikeType: true } || IsReflectionType(receiverType ?? formalType)
							? receiver : Track(receiver, extension.Name);
						if (receiverParameter.RefKind == RefKind.None && formalType.CanBeReferencedByName && !ContainsAnonymousType(formalType)
							&& !SymbolEqualityComparer.Default.Equals(receiverType, formalType))
						{
							// The lowered static call also sees ordinary overloads that extension lookup skipped.
							tracked = SyntaxFactory.CastExpression(
								TypeName(formalType),
								SyntaxFactory.ParenthesizedExpression(tracked.WithoutTrivia()));
						}
						receiverArgument = receiverArgument.WithExpression(tracked);
					}
					var methodName = reduced.IsGenericMethod && name is IdentifierNameSyntax
						&& reduced.TypeArguments.All(static type => type.CanBeReferencedByName && !ContainsAnonymousType(type))
							? SyntaxFactory.GenericName(name.Identifier, SyntaxFactory.TypeArgumentList(
								SyntaxFactory.SeparatedList(reduced.TypeArguments.Select(TypeName))))
							: (SimpleNameSyntax)Visit(name)!;
					var arguments = (ArgumentListSyntax)Visit(node.ArgumentList)!;
					var operation = model.GetOperation(node) as IInvocationOperation;
					var expanded = operation?.Arguments.FirstOrDefault(static argument => argument.ArgumentKind is ArgumentKind.ParamArray or ArgumentKind.ParamCollection);
					var expandedCount = expanded?.Value switch
					{
						IArrayCreationOperation { Initializer.ElementValues.Length: var count } => count,
						ICollectionExpressionOperation collection => collection.Elements.Length,
						_ => 0,
					};
					var explicitCount = arguments.Arguments.Count - expandedCount;
					for (var i = 0; i < explicitCount; i++)
					{
						var original = node.ArgumentList.Arguments[i];
						var argument = arguments.Arguments[i];
						var type = model.GetTypeInfo(original.Expression);
						if (original.RefKindKeyword.RawKind == 0 && type.ConvertedType is { CanBeReferencedByName: true } converted
							&& !ContainsAnonymousType(converted) && !SymbolEqualityComparer.Default.Equals(type.Type, converted))
						{
							var expression = argument.Expression.WithoutTrivia();
							var conversion = model.GetConversion(original.Expression);
							var convertedExpression = conversion.IsUserDefined
								? SyntaxFactory.ParseExpression($"global::System.ValueTuple.Create<{TypeName(converted)}>({expression}).Item1")
								: (ExpressionSyntax)SyntaxFactory.CastExpression(TypeName(converted), SyntaxFactory.ParenthesizedExpression(expression));
							arguments = arguments.WithArguments(arguments.Arguments.Replace(argument,
								argument.WithExpression(convertedExpression.WithTriviaFrom(argument.Expression))));
						}
					}
					if (expanded?.Parameter is { Type: { } paramsType } parameter && !ContainsAnonymousType(paramsType))
					{
						// A normal-form params argument preserves the selected extension overload.
						var elements = arguments.Arguments.Skip(explicitCount).Select(static argument => argument.Expression);
						ExpressionSyntax value = paramsType is IArrayTypeSymbol
							? SyntaxFactory.ArrayCreationExpression((ArrayTypeSyntax)TypeName(paramsType),
								SyntaxFactory.InitializerExpression(SyntaxKind.ArrayInitializerExpression, SyntaxFactory.SeparatedList(elements)))
							: SyntaxFactory.CastExpression(TypeName(paramsType),
								SyntaxFactory.CollectionExpression(SyntaxFactory.SeparatedList<CollectionElementSyntax>(elements.Select(SyntaxFactory.ExpressionElement))));
						arguments = arguments.WithArguments(SyntaxFactory.SeparatedList(arguments.Arguments.Take(explicitCount).Append(NamedArgument(parameter, value))));
					}
					arguments = AddImplicitArguments(arguments, operation?.Arguments ?? [], callerInformationOnly: false);
					return SyntaxFactory.InvocationExpression(
						SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
							Qualify(extension.ContainingType, name), methodName),
						arguments.WithArguments(arguments.Arguments.Insert(0, receiverArgument))).WithTriviaFrom(node);
				}
			}
			if (node.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" }
				&& model.GetConstantValue(node) is { HasValue: true, Value: string constantName })
				return SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(constantName)).WithTriviaFrom(node);
			var rewritten = (InvocationExpressionSyntax)base.VisitInvocationExpression(node)!;
			return model.GetOperation(node) is IInvocationOperation invocation
				? rewritten.WithArgumentList(AddImplicitArguments(rewritten.ArgumentList, invocation.Arguments, callerInformationOnly: true))
				: rewritten;
		}

		public override SyntaxNode? VisitObjectCreationExpression(ObjectCreationExpressionSyntax node)
		{
			var rewritten = (ObjectCreationExpressionSyntax)base.VisitObjectCreationExpression(node)!;
			if (model.GetOperation(node) is not IObjectCreationOperation operation)
				return rewritten;
			var arguments = AddImplicitArguments(rewritten.ArgumentList ?? SyntaxFactory.ArgumentList(), operation.Arguments, callerInformationOnly: true);
			return rewritten.ArgumentList is not null || arguments.Arguments.Count != 0
				? rewritten.WithArgumentList(arguments)
				: rewritten;
		}

		public override SyntaxNode? VisitImplicitObjectCreationExpression(ImplicitObjectCreationExpressionSyntax node)
		{
			var rewritten = (ImplicitObjectCreationExpressionSyntax)base.VisitImplicitObjectCreationExpression(node)!;
			return model.GetOperation(node) is IObjectCreationOperation operation
				? rewritten.WithArgumentList(AddImplicitArguments(rewritten.ArgumentList, operation.Arguments, callerInformationOnly: true))
				: rewritten;
		}

		static ArgumentSyntax NamedArgument(IParameterSymbol parameter, ExpressionSyntax expression)
			=> SyntaxFactory.Argument(SyntaxFactory.NameColon(SyntaxFactory.IdentifierName("@" + parameter.Name)), default, expression);

		static ArgumentListSyntax AddImplicitArguments(ArgumentListSyntax arguments, ImmutableArray<IArgumentOperation> implicitArguments, bool callerInformationOnly)
		{
			var format = SymbolDisplayFormat.FullyQualifiedFormat.AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
			foreach (var optional in implicitArguments)
			{
				if (optional is not { ArgumentKind: ArgumentKind.DefaultValue, Parameter: { } parameter }
					|| ContainsAnonymousType(parameter.Type) || (callerInformationOnly && !parameter.GetAttributes().Any(static attribute =>
						attribute.AttributeClass?.ToDisplayString() is "System.Runtime.CompilerServices.CallerArgumentExpressionAttribute"
							or "System.Runtime.CompilerServices.CallerMemberNameAttribute" or "System.Runtime.CompilerServices.CallerFilePathAttribute"
							or "System.Runtime.CompilerServices.CallerLineNumberAttribute")))
					continue;
				var type = parameter.Type.ToDisplayString(format);
				var value = optional.Value.ConstantValue;
				var text = !value.HasValue || value.Value is null ? $"default({type})"
					: value.Value is DateTime date ? $"new global::System.DateTime({date.Ticks}L)"
					: $"({type})({FormatConstant(value.Value)})";
				arguments = arguments.AddArguments(NamedArgument(parameter, SyntaxFactory.ParseExpression(text)));
			}
			return arguments;
		}

		string GetIndexerDependency(ExpressionSyntax node, BracketedArgumentListSyntax arguments)
		{
			var name = model.GetSymbolInfo(node).Symbol.GetIndexerName();
			var argument = arguments.Arguments.Count == 1 ? model.GetConstantValue(arguments.Arguments[0].Expression) : default;
			var index = argument.HasValue ? Convert.ToString(argument.Value, System.Globalization.CultureInfo.InvariantCulture) : null;
			return $"{name}[{index}]";
		}

		bool IsReflectionType(ITypeSymbol? type)
		{
			// Listen has no DynamicallyAccessedMembers return contract.
			for (; type is not null; type = type.BaseType)
				if (SymbolEqualityComparer.Default.Equals(type, _reflectionType))
					return true;
			return false;
		}

		bool UsesPreservedConditionalReceiver(ExpressionSyntax receiver)
		{
			if (_conditionalReceivers.Count == 0 || _conditionalReceivers.Peek() is not null)
				return false;
			while (receiver is MemberAccessExpressionSyntax or InvocationExpressionSyntax or ElementAccessExpressionSyntax)
				receiver = receiver switch
				{
					MemberAccessExpressionSyntax access => access.Expression,
					InvocationExpressionSyntax invocation => invocation.Expression,
					ElementAccessExpressionSyntax element => element.Expression,
					_ => receiver,
				};
			return receiver is MemberBindingExpressionSyntax or ElementBindingExpressionSyntax;
		}

		ExpressionSyntax Track(ExpressionSyntax receiver, string propertyName, bool required = false)
			=> !_trackDependencies ? receiver : SyntaxFactory.InvocationExpression(
				SyntaxFactory.ParseExpression($"{contextName}.{(required ? "ListenRequired" : "Listen")}"),
				SyntaxFactory.ArgumentList(SyntaxFactory.SeparatedList(new[]
				{
					SyntaxFactory.Argument(receiver.WithoutTrivia()),
					SyntaxFactory.Argument(SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(propertyName))),
				})));
	}
}
