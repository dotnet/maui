using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Microsoft.Maui.Controls.BindingSourceGen;

public class PathParser
{
	private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat
		.WithMiscellaneousOptions(SymbolDisplayFormat.FullyQualifiedFormat.MiscellaneousOptions | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
	private readonly SemanticModel _semanticModel;
	private readonly Location _location;
	private readonly bool _enabledNullable;
	private readonly bool _updatedMemorySafetyRules;
	private readonly List<(IPathPart Part, Location Location)> _unsafeReads = new();
	private readonly List<(IPathPart Part, Location Location)> _unsafeSetters = new();
	private readonly List<IPathPart> _readOnlyValueTypeFields = new();

	internal PathParser(GeneratorSyntaxContext context, bool enabledNullable)
		: this(context.SemanticModel, context.Node.GetLocation(), enabledNullable)
	{
	}

	private PathParser(SemanticModel semanticModel, Location location, bool enabledNullable)
	{
		_semanticModel = semanticModel;
		_location = location;
		_enabledNullable = enabledNullable;
		_updatedMemorySafetyRules = MemorySafetyOptions.From(semanticModel.Compilation).UpdatedRules;
	}

	/// <summary>Parses a semantically resolved method invocation for compiled XAML binding paths.</summary>
	public static Result<MethodCall> ParseInvocation(SemanticModel semanticModel, InvocationExpressionSyntax invocation)
	{
		var parser = new PathParser(semanticModel, invocation.GetLocation(), enabledNullable: true);
		var result = parser.HandleInvocationExpression(invocation);
		if (result.HasDiagnostics)
		{
			return Result<MethodCall>.Failure(result.Diagnostics);
		}
		if (parser._unsafeReads.Count > 0)
		{
			return Result<MethodCall>.Failure(DiagnosticsFactory.MemberRequiresUnsafeContext(parser._unsafeReads[0].Location));
		}
		return Result<MethodCall>.Success((MethodCall)Unwrap(result.Value[result.Value.Count - 1]));
	}

	/// <summary>
	/// Whether the path contains a member that requires an unsafe context and that the caller wrapped in an
	/// <c>unsafe(...)</c> expression. Generated code for such a binding must run in an unsafe context.
	/// </summary>
	internal bool AcceptsUnsafeContextObligations { get; private set; }

	internal bool HasUnsafeReads => _unsafeReads.Count != 0;

	/// <summary>
	/// Whether the generated binding declares the trimming and AOT requirements of every member the path reads, so
	/// annotated reads in method arguments don't have to stay in the caller's getter lambda.
	/// </summary>
	internal bool ArgumentsInheritRequirements { get; init; }

	// Generated getters, setters and UnsafeAccessors run outside the caller's unsafe context, so they would
	// silently discharge the obligations of members marked unsafe. Legacy rules do not enforce these obligations.
	// A member inside an unsafe(...) expression in the getter lambda is an explicit opt-in: the caller accepts its
	// obligations for every read and write the generated binding performs, at any later time and on any thread.
	private void TrackUnsafeMember(ISymbol? symbol, IPathPart part, SyntaxNode node)
	{
		// Tracked regardless of the unsafe opt-in: no binding may generate setters that write into read-only memory.
		if (symbol is IFieldSymbol { IsReadOnly: true, Type.IsValueType: true })
		{
			_readOnlyValueTypeFields.Add(part);
		}

		if (!_updatedMemorySafetyRules || symbol is null)
		{
			return;
		}

		var requiresUnsafeRead = symbol.RequiresUnsafeContextToRead();
		var requiresUnsafeWrite = symbol.RequiresUnsafeContextToWrite();
		if (!requiresUnsafeRead && !requiresUnsafeWrite)
		{
			return;
		}

		if (IsInUnsafeExpression(node))
		{
			AcceptsUnsafeContextObligations = true;
			return;
		}

		var location = node.GetLocation();
		if (requiresUnsafeRead)
		{
			_unsafeReads.Add((part, location));
		}

		if (requiresUnsafeWrite)
		{
			_unsafeSetters.Add((part, location));
		}
	}

	// Only an unsafe(...) expression within the binding's getter lambda counts. An enclosing unsafe block covers the
	// caller's lambda, but not the getters, setters and handlers the generator emits from the path.
	private static bool IsInUnsafeExpression(SyntaxNode node)
		=> node.Ancestors()
			.TakeWhile(static ancestor => ancestor is not (AnonymousFunctionExpressionSyntax or StatementSyntax or MemberDeclarationSyntax))
			.Any(static ancestor => ancestor.IsKind(SyntaxKind.UnsafeExpression));

	internal DiagnosticInfo? ValidateUnsafeMembers(BindingInvocationDescription binding)
	{
		// The final value is read only by the caller's getter lambda, which the compiler checks in the caller's
		// context. Other parts may be read by generated code; a member before a trailing cast is treated as read.
		var lastPart = binding.Path.Length > 0 ? Unwrap(binding.Path[binding.Path.Length - 1]) : null;
		foreach (var candidate in _unsafeReads)
		{
			if (!ReferenceEquals(candidate.Part, lastPart))
			{
				return DiagnosticsFactory.MemberRequiresUnsafeContext(candidate.Location);
			}
		}

		if (!binding.SetterOptions.IsWritable || _unsafeSetters.Count == 0)
		{
			return null;
		}

		if (!binding.NullableContextEnabled)
		{
			binding = new ReferenceTypesConditionalAccessTransformer().Transform(binding);
		}

		var parts = binding.Path.ToArray();
		for (int i = 0; i < parts.Length; i++)
		{
			if (i != parts.Length - 1 && !Setter.RequiresCopyBack(parts, i))
			{
				continue;
			}

			var part = Unwrap(parts[i]);
			foreach (var candidate in _unsafeSetters)
			{
				// Conditional-access transformation wraps the original part; record equality is not identity.
				if (ReferenceEquals(part, candidate.Part))
				{
					return DiagnosticsFactory.MemberRequiresUnsafeContext(candidate.Location);
				}
			}
		}

		return null;
	}

	// A generated setter assigns into the receiver of the last part. Value-type receivers are mutated in place
	// (fields and array elements through a ref, properties and indexers through copy-back), so the mutation
	// propagates outwards until it reaches a reference-type container. If it reaches a read-only field, the
	// setter would write to read-only memory through an UnsafeAccessor ref (or fail with CS1648). A method's
	// value-type result is a temporary and cannot be written back. Copy-back statements are also emitted for
	// value-type properties and indexers followed by a reference-type part, so each of them is checked too.
	internal bool SetterMutatesTemporaryOrReadOnlyField(IReadOnlyList<IPathPart> path)
		=> SetterMutatesNonVariable(path, _readOnlyValueTypeFields);

	public static bool SetterMutatesNonVariable(IReadOnlyList<IPathPart> path, IReadOnlyList<IPathPart>? readOnlyValueTypeFields = null)
	{
		for (int mutated = path.Count - 1; mutated > 0; mutated--)
		{
			if ((mutated == path.Count - 1 || Setter.RequiresCopyBack(path, mutated))
				&& ReceiverIsNonVariable(path, mutated, readOnlyValueTypeFields))
			{
				return true;
			}
		}

		return false;
	}

	private static bool ReceiverIsNonVariable(IReadOnlyList<IPathPart> path, int mutated, IReadOnlyList<IPathPart>? readOnlyValueTypeFields)
	{
		for (int i = mutated - 1; i >= 0; i--)
		{
			var part = Unwrap(path[i]);
			if (part is MethodCall { ResultType.IsValueType: true })
			{
				return true;
			}

			if (part is not (MemberAccess { IsValueType: true } or IndexAccess { IsValueType: true }))
			{
				return false;
			}

			if (readOnlyValueTypeFields is not null)
			{
				foreach (var readOnlyField in readOnlyValueTypeFields)
				{
					if (ReferenceEquals(part, readOnlyField))
					{
						return true;
					}
				}
			}
		}

		return false;
	}

	private static IPathPart Unwrap(IPathPart part)
		=> part is ConditionalAccess conditional ? conditional.Part : part;

	internal Result<List<IPathPart>> ParsePath(CSharpSyntaxNode? expressionSyntax)
	{
		return expressionSyntax switch
		{
			IdentifierNameSyntax _ => Result<List<IPathPart>>.Success(new List<IPathPart>()),
			MemberAccessExpressionSyntax memberAccess => HandleMemberAccessExpression(memberAccess),
			ElementAccessExpressionSyntax elementAccess => HandleElementAccessExpression(elementAccess),
			ElementBindingExpressionSyntax elementBinding => HandleElementBindingExpression(elementBinding),
			ConditionalAccessExpressionSyntax conditionalAccess => HandleConditionalAccessExpression(conditionalAccess),
			MemberBindingExpressionSyntax memberBinding => HandleMemberBindingExpression(memberBinding),
			InvocationExpressionSyntax invocation => HandleInvocationExpression(invocation),
			ParenthesizedExpressionSyntax parenthesized => ParsePath(parenthesized.Expression),
			UnsafeExpressionSyntax unsafeExpression => ParsePath(unsafeExpression.Expression),
			BinaryExpressionSyntax asExpression when asExpression.Kind() == SyntaxKind.AsExpression => HandleBinaryExpression(asExpression),
			CastExpressionSyntax castExpression => HandleCastExpression(castExpression),
			_ => HandleDefaultCase(),
		};
	}

	private Result<List<IPathPart>> HandleInvocationExpression(InvocationExpressionSyntax invocation)
	{
		if (_semanticModel.GetSymbolInfo(invocation).Symbol is not IMethodSymbol
			{
				MethodKind: MethodKind.Ordinary,
				IsStatic: false,
				ReturnsVoid: false,
				ReturnsByRef: false,
				ReturnsByRefReadonly: false,
			} method)
		{
			return HandleDefaultCase();
		}

		if (method.Parameters.Length != invocation.ArgumentList.Arguments.Count
			|| method.Parameters.Any(static p => p.RefKind != RefKind.None || p.IsParams || !IsClosedAndNameable(p.Type)))
		{
			return HandleDefaultCase();
		}

		var arguments = new List<MethodArgument>();
		for (int i = 0; i < method.Parameters.Length; i++)
		{
			var argument = invocation.ArgumentList.Arguments[i];
			if (argument.NameColon is not null || argument.RefKindKeyword != default
				|| _semanticModel.GetConversion(argument.Expression).IsUserDefined)
			{
				return HandleDefaultCase();
			}

			var parameterType = method.Parameters[i].Type.ToDisplayString(TypeFormat);
			var constant = _semanticModel.GetConstantValue(argument.Expression);
			if (constant.HasValue)
			{
				var constantType = _semanticModel.GetTypeInfo(argument.Expression).Type;
				if (constantType is not null && !IsClosedAndNameable(constantType))
				{
					return HandleDefaultCase();
				}
				arguments.Add(new MethodArgument(parameterType, default,
					FormatConstant(constant.Value, constantType)));
				continue;
			}

			if (!IsRootedArgumentPath(argument.Expression))
			{
				return HandleDefaultCase();
			}

			var argumentPath = ParsePath(argument.Expression);
			if (argumentPath.HasDiagnostics)
			{
				return argumentPath;
			}

			arguments.Add(new MethodArgument(parameterType, new EquatableArray<IPathPart>(argumentPath.Value.ToArray()))
			{
				RequiresCallerScope = !ArgumentsInheritRequirements && RequiresCallerScope(argument.Expression, _semanticModel),
				CanProbeReceiverBeforeCallerScopedRead = CanProbeReceiver(argument.Expression),
			});
		}

		var result = invocation.Expression switch
		{
			MemberAccessExpressionSyntax member => ParsePath(member.Expression),
			MemberBindingExpressionSyntax => Result<List<IPathPart>>.Success(new List<IPathPart>()),
			_ => HandleDefaultCase(),
		};
		if (result.HasDiagnostics)
		{
			return result;
		}

		if (!method.IsAccessible() || !method.TypeArguments.All(IsClosedAndNameable))
		{
			return HandleDefaultCase();
		}

		var name = invocation.Expression switch
		{
			MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
			MemberBindingExpressionSyntax member => member.Name.Identifier.Text,
			_ => throw new InvalidOperationException(),
		};
		var typeArguments = method.IsGenericMethod
			? $"<{string.Join(", ", method.TypeArguments.Select(static t => t.ToDisplayString(TypeFormat)))}>"
			: string.Empty;
		var extensionIsInGeneratedNamespace = method.ContainingType is { IsExtension: true, ContainingType.IsFileLocal: false }
			&& !RequiresScope(method)
			&& IsVisibleFromGeneratedNamespace(method.ContainingNamespace);
		var part = new MethodCall(
			name,
			method.ReturnType.CreateTypeDescription(_enabledNullable),
			typeArguments,
			new EquatableArray<MethodArgument>(arguments.ToArray()))
		{
			IsExtension = method.ContainingType.IsExtension,
			ExtensionIsGloballyImported = IsGloballyImportedExtension(method, invocation),
			FileLocalExtensionType = extensionIsInGeneratedNamespace || (!method.IsGenericMethod && invocation.Expression is MemberAccessExpressionSyntax)
				? GetQualifiedExtensionType(method, invocation, arguments, name + typeArguments) : null,
			ExtensionIsInGeneratedNamespace = extensionIsInGeneratedNamespace,
		};
		TrackUnsafeMember(method, part, invocation);
		result.Value.Add(invocation.Expression is MemberBindingExpressionSyntax ? new ConditionalAccess(part) : part);
		return Result<List<IPathPart>>.Success(result.Value);
	}

	static bool IsVisibleFromGeneratedNamespace(INamespaceSymbol extensionNamespace)
	{
		if (extensionNamespace.IsGlobalNamespace)
			return true;

		var name = extensionNamespace.ToDisplayString();
		return BindingCodeWriter.GeneratedNamespace.Equals(name, StringComparison.Ordinal)
			|| BindingCodeWriter.GeneratedNamespace.StartsWith(name + ".", StringComparison.Ordinal);
	}

	string? GetQualifiedExtensionType(IMethodSymbol method, InvocationExpressionSyntax invocation, List<MethodArgument> arguments, string methodName)
	{
		if (method.ContainingType is not { IsExtension: true, ContainingType: { IsFileLocal: false } container }
			|| arguments.Any(Getter.RequiresCallerScope)
			|| RequiresScope(method))
			return null;

		var receiver = invocation.Expression switch
		{
			MemberAccessExpressionSyntax access => access.Expression,
			MemberBindingExpressionSyntax binding => GetConditionalBindingReceiver(binding),
			_ => null,
		};
		if (receiver is null)
			return null;

		var typeName = container.ToDisplayString(TypeFormat);
		var qualifiedArguments = arguments.Select((argument, i) =>
			SyntaxFactory.Argument(SyntaxFactory.ParseExpression(argument.Constant is not null
				? AccessExpressionBuilder.ArgumentExpression(argument, "")
				: $"({argument.ParameterType})({invocation.ArgumentList.Arguments[i].Expression})")))
			.Prepend(SyntaxFactory.Argument(receiver));
		var qualified = SyntaxFactory.InvocationExpression(
			SyntaxFactory.ParseExpression($"{typeName}.{methodName}"),
			SyntaxFactory.ArgumentList(SyntaxFactory.SeparatedList(qualifiedArguments)));
		// The static form is only usable when it binds to the same extension, not a competing overload.
		var direct = _semanticModel.GetSpeculativeSymbolInfo(invocation.SpanStart, qualified, SpeculativeBindingOption.BindAsExpression).Symbol;
		return SymbolEqualityComparer.Default.Equals(direct, method)
			|| (direct is IMethodSymbol { IsStatic: true } implementation
				&& implementation.Locations.Any(location => location.IsInSource && method.Locations.Contains(location)))
			? typeName : null;
	}

	private static string FormatConstant(object? value, ITypeSymbol? type)
	{
		if (value is null)
		{
			return "null";
		}

		var literal = value switch
		{
			float number when float.IsNaN(number) => "float.NaN",
			float number when float.IsPositiveInfinity(number) => "float.PositiveInfinity",
			float number when float.IsNegativeInfinity(number) => "float.NegativeInfinity",
			double number when double.IsNaN(number) => "double.NaN",
			double number when double.IsPositiveInfinity(number) => "double.PositiveInfinity",
			double number when double.IsNegativeInfinity(number) => "double.NegativeInfinity",
			float number => SyntaxFactory.Literal(number).Text,
			double number => SyntaxFactory.Literal(number).Text,
			decimal number => SyntaxFactory.Literal(number).Text,
			long number => SyntaxFactory.Literal(number).Text,
			ulong number => SyntaxFactory.Literal(number).Text,
			uint number => SyntaxFactory.Literal(number).Text,
			_ => Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatPrimitive(value, quoteStrings: true, useHexadecimalNumbers: false)
				?? throw new NotSupportedException($"Unsupported constant type: {value.GetType()}"),
		};
		// Preserve boxing and overload semantics, including enum and small integral constants.
		return type is null ? literal : $"({type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)})({literal})";
	}

	private bool IsRootedArgumentPath(ExpressionSyntax expression)
	{
		// Argument reads are emitted outside the caller's type. Do not silently use a captured
		// value, a static member, or an inaccessible accessor instead of a source dependency.
		// Nested method arguments are checked by HandleInvocationExpression, which also
		// recognizes constants there. Indexer arguments still need the path checks here.
		foreach (var node in expression.DescendantNodesAndSelf(static node => node is not ArgumentListSyntax))
		{
			if (node is MemberAccessExpressionSyntax or MemberBindingExpressionSyntax or ElementAccessExpressionSyntax or ElementBindingExpressionSyntax)
			{
				var symbol = _semanticModel.GetSymbolInfo(node).Symbol;
				if (symbol is not null && (symbol.IsStatic || !symbol.IsGetterAccessible()))
				{
					return false;
				}
			}
		}

		return expression switch
		{
			IdentifierNameSyntax identifier => _semanticModel.GetSymbolInfo(identifier).Symbol is IParameterSymbol parameter
				&& parameter.Ordinal == 0
				&& parameter.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction },
			MemberAccessExpressionSyntax member => IsRootedArgumentPath(member.Expression),
			ElementAccessExpressionSyntax element => IsRootedArgumentPath(element.Expression),
			InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax member } => IsRootedArgumentPath(member.Expression),
			ConditionalAccessExpressionSyntax conditional => IsRootedArgumentPath(conditional.Expression),
			ParenthesizedExpressionSyntax parenthesized => IsRootedArgumentPath(parenthesized.Expression),
			UnsafeExpressionSyntax unsafeExpression => IsRootedArgumentPath(unsafeExpression.Expression),
			_ => false,
		};
	}

	// Generated code lives outside the user's type, so type arguments must not reference
	// type parameters, anonymous types, or types that are only accessible in the user's scope.
	private static bool IsClosedAndNameable(ITypeSymbol type) => type switch
	{
		IArrayTypeSymbol array => IsClosedAndNameable(array.ElementType),
		INamedTypeSymbol { IsAnonymousType: false, TypeKind: not TypeKind.Error } named =>
			named.IsAccessible() && named.TypeArguments.All(IsClosedAndNameable) && AreContainingTypesClosedAndNameable(named),
		_ => false,
	};

	private static bool AreContainingTypesClosedAndNameable(INamedTypeSymbol type)
	{
		for (INamedTypeSymbol? current = type.ContainingType; current is not null; current = current.ContainingType)
		{
			if (!current.IsAccessible() || !current.TypeArguments.All(IsClosedAndNameable))
			{
				return false;
			}
		}

		return true;
	}

	private Result<List<IPathPart>> HandleMemberAccessExpression(MemberAccessExpressionSyntax memberAccess)
	{
		var result = ParsePath(memberAccess.Expression);
		if (result.HasDiagnostics)
		{
			return result;
		}

		var member = EscapeMemberName(memberAccess.Name.Identifier);
		var typeInfo = _semanticModel.GetTypeInfo(memberAccess).Type;
		var symbol = _semanticModel.GetSymbolInfo(memberAccess).Symbol;

		// Handle known special cases when symbol or type are not resolved at compile time
		if (symbol == null || typeInfo == null)
		{
			// Try to infer from known patterns (e.g., RelayCommand properties)
			var expressionType = _semanticModel.GetTypeInfo(memberAccess.Expression).Type;
			if (expressionType != null && TryHandleSpecialCases(member, expressionType, out var specialCasePart) && specialCasePart != null)
			{
				result.Value.Add(specialCasePart);
				return Result<List<IPathPart>>.Success(result.Value);
			}

			return Result<List<IPathPart>>.Failure(DiagnosticsFactory.UnableToResolvePath(memberAccess.GetLocation()));
		}

		var isReferenceType = typeInfo.IsReferenceType;
		var accessorKind = symbol.ToAccessorKind();
		var memberType = typeInfo.CreateTypeDescription(_enabledNullable);
		var containgType = symbol.ContainingType.CreateTypeDescription(_enabledNullable);

		// For properties, we need to check both getter and setter accessibility
		// because the same path is used for both reading and writing.
		// Track which accessors are inaccessible so UnsafeAccessors can be generated as needed.
		bool isGetterAccessible = symbol.IsGetterAccessible();
		bool isSetterAccessible = symbol.IsSetterAccessible();

		IPathPart part = new MemberAccess(
			MemberName: member,
			IsValueType: !isReferenceType,
			ContainingType: containgType,
			MemberType: memberType,
			Kind: accessorKind,
			IsGetterAccessible: isGetterAccessible,
			IsSetterAccessible: isSetterAccessible)
		{
			IsExtension = symbol.ContainingType.IsExtension,
			ExtensionIsGloballyImported = IsGloballyImportedExtension(symbol, memberAccess),
			ExtensionResolvesInGeneratedCode = ExtensionPropertyResolvesInGeneratedCode(symbol, memberAccess),
			RequiresCallerGetter = !isGetterAccessible && symbol is IPropertySymbol propertySymbol
				&& (propertySymbol.GetMethod?.DeclaredAccessibility != Accessibility.Private
					|| propertySymbol.ReturnsByRef || propertySymbol.ReturnsByRefReadonly),
			GetterAccessedMembers = !isGetterAccessible
				? symbol switch
				{
					IPropertySymbol property => GetAccessedMembers(property.GetMethod?.GetReturnTypeAttributes() ?? [])
						?? GetAccessedMembers(property.GetAttributes()),
					IFieldSymbol field => GetAccessedMembers(field.GetAttributes()),
					_ => null,
				}
				: null,
		};

		TrackUnsafeMember(symbol, part, memberAccess.Name);
		result.Value.Add(part);
		return Result<List<IPathPart>>.Success(result.Value);
	}

	static int? GetAccessedMembers(IEnumerable<AttributeData> attributes)
	{
		foreach (var attribute in attributes)
		{
			if (attribute.AttributeClass?.ToDisplayString() == "System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembersAttribute"
				&& attribute.ConstructorArguments.Length == 1
				&& attribute.ConstructorArguments[0].Value is int members)
				return members;
		}

		return null;
	}

	private bool TryHandleSpecialCases(string memberName, ITypeSymbol expressionType, out IPathPart? pathPart)
	{
		pathPart = null;

		// Check for RelayCommand-generated properties
		if (expressionType.TryGetRelayCommandPropertyType(memberName, _semanticModel.Compilation, out var commandType)
			&& commandType != null)
		{
			var memberType = commandType.CreateTypeDescription(_enabledNullable);
			var containingType = expressionType.CreateTypeDescription(_enabledNullable);

			pathPart = new MemberAccess(
				MemberName: memberName,
				IsValueType: !commandType.IsReferenceType,
				ContainingType: containingType,
				MemberType: memberType,
				Kind: AccessorKind.Property,
				IsGetterAccessible: true, // Assume generated property is accessible
				IsSetterAccessible: false);  // Commands are typically read-only

			return true;
		}

		// Check for ObservableProperty-generated properties
		if (expressionType.TryGetObservablePropertyType(memberName, _semanticModel.Compilation, out var propertyType)
			&& propertyType != null)
		{
			var memberType = propertyType.CreateTypeDescription(_enabledNullable);
			var containingType = expressionType.CreateTypeDescription(_enabledNullable);

			pathPart = new MemberAccess(
				MemberName: memberName,
				IsValueType: !propertyType.IsReferenceType,
				ContainingType: containingType,
				MemberType: memberType,
				Kind: AccessorKind.Property,
				IsGetterAccessible: true, // Assume generated property is accessible
				IsSetterAccessible: true); // ObservableProperty properties have setters

			return true;
		}

		return false;
	}

	private Result<List<IPathPart>> HandleElementAccessExpression(ElementAccessExpressionSyntax elementAccess)
	{
		var result = ParsePath(elementAccess.Expression);
		if (result.HasDiagnostics)
		{
			return result;
		}

		var elementAccessSymbol = _semanticModel.GetSymbolInfo(elementAccess).Symbol;
		var elementType = _semanticModel.GetTypeInfo(elementAccess).Type;
		var receiverType = _semanticModel.GetTypeInfo(elementAccess.Expression).Type;

		var elementAccessResult = CreateIndexAccess(elementAccessSymbol, elementType, receiverType, elementAccess.ArgumentList.Arguments, elementAccess);
		if (elementAccessResult.HasDiagnostics)
		{
			return elementAccessResult;
		}
		result.Value.AddRange(elementAccessResult.Value);

		return Result<List<IPathPart>>.Success(result.Value);
	}

	private Result<List<IPathPart>> HandleConditionalAccessExpression(ConditionalAccessExpressionSyntax conditionalAccess)
	{
		var expressionResult = ParsePath(conditionalAccess.Expression);
		if (expressionResult.HasDiagnostics)
		{
			return expressionResult;
		}

		var whenNotNullResult = ParsePath(conditionalAccess.WhenNotNull);
		if (whenNotNullResult.HasDiagnostics)
		{
			return whenNotNullResult;
		}

		if (IsDereferencedConditionalResult(conditionalAccess, _semanticModel, out var defer) && whenNotNullResult.Value.All(part =>
			(part is ConditionalAccess optional ? optional.Part : part) is MemberAccess { IsExtension: false } or MethodCall or IndexAccess))
		{
			if (defer && whenNotNullResult.Value[0] is ConditionalAccess start)
			{
				whenNotNullResult.Value[0] = start with
				{
					DeferredReceiverLength = whenNotNullResult.Value.Count,
					DeferredReceiverType = _semanticModel.GetTypeInfo(conditionalAccess).Type!.CreateTypeDescription(_enabledNullable).GlobalName,
					DeferredReceiverIsReplayable = whenNotNullResult.Value.Count == 1
						&& start.Part is MemberAccess { IsGetterAccessible: true }
						&& !RequiresCallerScope(conditionalAccess, _semanticModel),
				};
			}
			else if (!defer)
			{
				for (int i = 0; i < whenNotNullResult.Value.Count; i++)
				{
					if (whenNotNullResult.Value[i] is ConditionalAccess { DeferredReceiverLength: 0 } optional)
						whenNotNullResult.Value[i] = optional with { ResultIsDereferenced = true };
				}
			}
		}

		expressionResult.Value.AddRange(whenNotNullResult.Value);

		return Result<List<IPathPart>>.Success(expressionResult.Value);
	}

	internal static bool IsDereferencedConditionalResult(ConditionalAccessExpressionSyntax conditional, SemanticModel model)
		=> IsDereferencedConditionalResult(conditional, model, out _);

	static bool IsDereferencedConditionalResult(ConditionalAccessExpressionSyntax conditional, SemanticModel model, out bool defer)
	{
		defer = false;
		SyntaxNode receiver = conditional;
		while (receiver.Parent is ParenthesizedExpressionSyntax parenthesized)
			receiver = parenthesized;

		if (receiver == conditional || model.GetTypeInfo(conditional).Type is not { IsReferenceType: true } receiverType)
			return false;

		if (receiver.Parent is ElementAccessExpressionSyntax element && element.Expression == receiver)
			return receiverType is IArrayTypeSymbol
				|| model.GetSymbolInfo(element).Symbol is IPropertySymbol { IsStatic: false, ContainingType.IsExtension: false };

		if (receiver.Parent is not MemberAccessExpressionSyntax member || member.Expression != receiver)
			return false;

		if (member.Parent is InvocationExpressionSyntax invocation && invocation.Expression == member
			&& model.GetSymbolInfo(invocation).Symbol is IMethodSymbol
				{ IsStatic: false, ContainingType.IsExtension: false, MethodKind: MethodKind.Ordinary })
		{
			defer = invocation.ArgumentList.Arguments.Count > 0;
			return true;
		}

		return model.GetSymbolInfo(member).Symbol is { IsStatic: false, ContainingType.IsExtension: false }
			and (IFieldSymbol or IPropertySymbol);
	}

	private Result<List<IPathPart>> HandleMemberBindingExpression(MemberBindingExpressionSyntax memberBinding)
	{
		var symbol = _semanticModel.GetSymbolInfo(memberBinding).Symbol;
		var member = EscapeMemberName(memberBinding.Name.Identifier);
		var typeInfo = _semanticModel.GetTypeInfo(memberBinding).Type;
		var isReferenceType = typeInfo?.IsReferenceType ?? false;
		IPathPart part = new MemberAccess(member, !isReferenceType, MemberType: typeInfo?.CreateTypeDescription(_enabledNullable))
		{
			IsExtension = symbol?.ContainingType.IsExtension == true,
			ExtensionIsGloballyImported = IsGloballyImportedExtension(symbol, memberBinding),
		};
		TrackUnsafeMember(symbol, part, memberBinding.Name);
		part = new ConditionalAccess(part);

		return Result<List<IPathPart>>.Success(new List<IPathPart>([new ConditionalAccess(part)]));
	}

	private bool IsGloballyImportedExtension(ISymbol? member, ExpressionSyntax expression)
	{
		if (member?.ContainingType is not { IsExtension: true, ContainingType: { } extensionClass })
			return false;

		var containingNamespace = _semanticModel.Compilation.GetCompilationNamespace(extensionClass.ContainingNamespace);
		return _semanticModel.GetImportScopes(expression.SpanStart).Any(scope => scope.Imports.Any(import =>
			(SymbolEqualityComparer.Default.Equals(import.NamespaceOrType, extensionClass)
				|| SymbolEqualityComparer.Default.Equals(import.NamespaceOrType, containingNamespace))
			&& import.DeclaringSyntaxReference?.GetSyntax() is UsingDirectiveSyntax directive
			&& directive.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword)));
	}

	bool ExtensionPropertyResolvesInGeneratedCode(ISymbol symbol, MemberAccessExpressionSyntax access)
	{
		if (symbol is not IPropertySymbol { ContainingType: { IsExtension: true, ContainingType.IsFileLocal: false } }
			|| !(IsGloballyImportedExtension(symbol, access)
				|| IsVisibleFromGeneratedNamespace(symbol.ContainingNamespace))
			|| _semanticModel.GetTypeInfo(access.Expression).Type is not { IsReferenceType: true } receiver
			|| !IsClosedAndNameable(receiver))
			return false;

		// An import or enclosing namespace makes the extension visible but does not guarantee
		// that overload resolution in the generated namespace selects the same property.
		var tree = CSharpSyntaxTree.ParseText($$"""
			namespace {{BindingCodeWriter.GeneratedNamespace}};
			file static class ExtensionPropertyProbe
			{
				static void Read({{receiver.ToDisplayString(TypeFormat)}} receiver) => _ = receiver.{{access.Name}};
			}
			""", (CSharpParseOptions)access.SyntaxTree.Options);
		var model = _semanticModel.Compilation.AddSyntaxTrees(tree).GetSemanticModel(tree);
		var lookup = tree.GetRoot().DescendantNodes().OfType<MemberAccessExpressionSyntax>().Single();
		var resolved = model.GetSymbolInfo(lookup).Symbol?.OriginalDefinition;
		var original = symbol.OriginalDefinition;
		return resolved is not null && (SymbolEqualityComparer.Default.Equals(resolved, original)
			|| resolved.Locations.Any(location => location.IsInSource && original.Locations.Contains(location)));
	}

	static string EscapeMemberName(SyntaxToken identifier)
		=> SyntaxFacts.GetKeywordKind(identifier.ValueText) == SyntaxKind.None ? identifier.ValueText : "@" + identifier.ValueText;

	private Result<List<IPathPart>> HandleElementBindingExpression(ElementBindingExpressionSyntax elementBinding)
	{
		var elementAccessSymbol = _semanticModel.GetSymbolInfo(elementBinding).Symbol;
		var elementType = _semanticModel.GetTypeInfo(elementBinding).Type;
		var receiverType = GetConditionalBindingReceiver(elementBinding) is { } receiver
			? _semanticModel.GetTypeInfo(receiver).Type
			: null;

		var elementAccessResult = CreateIndexAccess(elementAccessSymbol, elementType, receiverType, elementBinding.ArgumentList.Arguments, elementBinding);
		if (elementAccessResult.HasDiagnostics)
		{
			return elementAccessResult;
		}

		elementAccessResult.Value[0] = new ConditionalAccess(elementAccessResult.Value[0]);

		return Result<List<IPathPart>>.Success(elementAccessResult.Value);
	}

	internal static ExpressionSyntax? GetConditionalBindingReceiver(ExpressionSyntax binding)
	{
		for (SyntaxNode? current = binding; current?.Parent is ExpressionSyntax parent; current = parent)
			if (parent is ConditionalAccessExpressionSyntax owner && owner.WhenNotNull == current)
				return owner.Expression;

		return null;
	}

	private Result<List<IPathPart>> HandleBinaryExpression(BinaryExpressionSyntax asExpression)
	{
		var leftResult = ParsePath(asExpression.Left);
		if (leftResult.HasDiagnostics)
		{
			return leftResult;
		}

		var castTo = asExpression.Right;
		var typeInfo = _semanticModel.GetTypeInfo(castTo).Type;
		if (typeInfo == null)
		{
			return Result<List<IPathPart>>.Failure(DiagnosticsFactory.UnableToResolvePath(castTo.GetLocation()));
		}
		;

		leftResult.Value.Add(new Cast(typeInfo.CreateTypeDescription(_enabledNullable)));

		return Result<List<IPathPart>>.Success(leftResult.Value);
	}

	private Result<List<IPathPart>> HandleCastExpression(CastExpressionSyntax castExpression)
	{
		var result = ParsePath(castExpression.Expression);
		if (result.HasDiagnostics)
		{
			return result;
		}

		var typeInfo = _semanticModel.GetTypeInfo(castExpression.Type).Type;
		if (typeInfo == null)
		{
			return Result<List<IPathPart>>.Failure(DiagnosticsFactory.UnableToResolvePath(castExpression.GetLocation()));
		}
		;

		result.Value.Add(new Cast(typeInfo.CreateTypeDescription(_enabledNullable)) { IsExplicit = true });

		return Result<List<IPathPart>>.Success(result.Value);
	}

	private Result<List<IPathPart>> HandleDefaultCase()
	{
		return Result<List<IPathPart>>.Failure(DiagnosticsFactory.UnableToResolvePath(_location));
	}

	private Result<List<IPathPart>> CreateIndexAccess(
		ISymbol? elementAccessSymbol,
		ITypeSymbol? typeSymbol,
		ITypeSymbol? receiverType,
		SeparatedSyntaxList<ArgumentSyntax> argumentList,
		SyntaxNode node)
	{
		if (argumentList.Count != 1)
		{
			return Result<List<IPathPart>>.Failure(DiagnosticsFactory.UnableToResolvePath(node.GetLocation()));
		}

		var indexExpression = argumentList[0].Expression;
		object? indexValue = _semanticModel.GetConstantValue(indexExpression).Value;
		if (indexValue is null)
		{
			return Result<List<IPathPart>>.Failure(DiagnosticsFactory.UnableToResolvePath(indexExpression.GetLocation()));
		}

		var indexType = _semanticModel.GetTypeInfo(indexExpression);
		var constantValue = indexValue;
		if (indexType.ConvertedType is { TypeKind: TypeKind.Enum } enumType)
		{
			var literal = FormatConstant(indexValue, enumType);
			indexValue = new EnumIndex(literal) { NotificationValue = indexValue.ToString() };
		}

		var name = elementAccessSymbol.GetIndexerName();
		var isReferenceType = typeSymbol?.IsReferenceType ?? false;
		var isArrayElement = receiverType is IArrayTypeSymbol;
		var argumentName = argumentList[0].NameColon?.Name.Identifier.Text;
		var callerArguments = GetIndexerCallerArguments(node);
		var conversion = _semanticModel.GetConversion(indexExpression) is { IsUserDefined: true, MethodSymbol: { } method }
			&& (ArgumentsInheritRequirements || !RequiresScope(method)) ? method : null;
		IPathPart part = new IndexAccess(name, indexValue, !isReferenceType, IsArrayElement: isArrayElement, ResultType: typeSymbol?.CreateTypeDescription(_enabledNullable))
		{
			ArgumentName = argumentName,
			NamedArgumentExpression = indexValue is not EnumIndex
				&& (callerArguments is not null || argumentName is not null && indexValue is not (int or string))
				&& indexType.Type is { } constantType && IsClosedAndNameable(constantType)
				? FormatConstant(constantValue, constantType) : null,
			CallerArguments = callerArguments,
			UserDefinedConversionType = conversion is not null && indexType.ConvertedType is { } convertedType && IsClosedAndNameable(convertedType)
				? convertedType.CreateTypeDescription(_enabledNullable).ToString() : null,
			ConversionAccessedMembers = conversion is not null ? GetAccessedMembers(conversion.GetReturnTypeAttributes()) : null,
		};
		TrackUnsafeMember(elementAccessSymbol, part, node);

		return Result<List<IPathPart>>.Success(new List<IPathPart>([part]));

		static bool IsWithinFileLocalType(ITypeSymbol type)
		{
			for (var current = type as INamedTypeSymbol; current is not null; current = current.ContainingType)
			{
				if (current.IsFileLocal || current.TypeArguments.Any(IsWithinFileLocalType))
					return true;
			}

			return false;
		}
	}

	string? GetIndexerCallerArguments(SyntaxNode node)
	{
		if (_semanticModel.GetOperation(node) is not Microsoft.CodeAnalysis.Operations.IPropertyReferenceOperation { Property.IsIndexer: true } indexer)
			return null;

		string? arguments = null;
		foreach (var argument in indexer.Arguments)
		{
			if (argument is not { IsImplicit: true, Parameter: { } parameter }
				|| !parameter.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() is
					"System.Runtime.CompilerServices.CallerArgumentExpressionAttribute"
					or "System.Runtime.CompilerServices.CallerMemberNameAttribute"
					or "System.Runtime.CompilerServices.CallerFilePathAttribute"
					or "System.Runtime.CompilerServices.CallerLineNumberAttribute"))
				continue;

			var value = argument.Value is Microsoft.CodeAnalysis.Operations.IConversionOperation conversion ? conversion.Operand : argument.Value;
			if (value.ConstantValue is { HasValue: true, Value: { } constant })
				arguments += $", @{parameter.Name}: {FormatConstant(constant, parameter.Type)}";
		}

		return arguments;
	}

	internal static bool RequiresCallerScope(ExpressionSyntax expression, SemanticModel model, CancellationToken cancellationToken = default)
		=> EvaluatedMembers(expression, model, cancellationToken).Any(RequiresScope);

	/// <summary>
	/// Returns the trimming and AOT requirement attributes of the members that a binding path reads, including in method
	/// arguments, so the generated binding can declare them and read the path once, like a reflection binding.
	/// Returns <see langword="null"/> when a requirement can't be carried by the generated binding: the read then stays
	/// in the caller's getter lambda.
	/// </summary>
	internal static EquatableArray<string>? GetInheritableRequirements(ExpressionSyntax expression, SemanticModel model, CancellationToken cancellationToken = default)
	{
		var unreferencedCode = new List<string>();
		var dynamicCode = new List<string>();
		foreach (var symbol in EvaluatedMembers(expression, model, cancellationToken))
		{
			if (!RequiresScope(symbol))
				continue;

			// A requirement of the containing type applies to its static members.
			if (!HasRequirement(symbol) && !HasRequirement((symbol as IPropertySymbol)?.GetMethod)
				|| HasRequirement(symbol?.ContainingType))
				return null;

			foreach (var attribute in symbol!.GetAttributes().Concat((symbol as IPropertySymbol)?.GetMethod?.GetAttributes() ?? []))
			{
				var messages = attribute.AttributeClass?.ToDisplayString() switch
				{
					"System.Diagnostics.CodeAnalysis.RequiresUnreferencedCodeAttribute" => unreferencedCode,
					"System.Diagnostics.CodeAnalysis.RequiresDynamicCodeAttribute" => dynamicCode,
					_ => null,
				};
				if (messages is null)
					continue;
				if (attribute.ConstructorArguments.Length != 1 || attribute.ConstructorArguments[0].Value is not string message)
					return null;
				if (!messages.Contains(message))
					messages.Add(message);
			}
		}

		var requirements = new List<string>();
		if (unreferencedCode.Count > 0)
			requirements.Add($"[global::System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode({SymbolDisplay.FormatLiteral(string.Join(" ", unreferencedCode), quote: true)})]");
		if (dynamicCode.Count > 0)
			requirements.Add($"[global::System.Diagnostics.CodeAnalysis.RequiresDynamicCode({SymbolDisplay.FormatLiteral(string.Join(" ", dynamicCode), quote: true)})]");
		return new EquatableArray<string>(requirements.ToArray());
	}

	static IEnumerable<ISymbol?> EvaluatedMembers(ExpressionSyntax expression, SemanticModel model, CancellationToken cancellationToken)
	{
		if (model.GetConversion(expression, cancellationToken) is { IsUserDefined: true, MethodSymbol: { } returnConversion })
			yield return returnConversion;

		foreach (var node in EvaluatedNodes(expression, model, cancellationToken))
		{
			if (node is MemberAccessExpressionSyntax or MemberBindingExpressionSyntax or InvocationExpressionSyntax
				or ElementAccessExpressionSyntax or ElementBindingExpressionSyntax)
				yield return model.GetSymbolInfo(node, cancellationToken).Symbol;
			else if (node is ArgumentSyntax { Parent: BracketedArgumentListSyntax } argument
				&& model.GetConversion(argument.Expression, cancellationToken) is { IsUserDefined: true, MethodSymbol: { } conversion })
				yield return conversion;
		}
	}

	static IEnumerable<SyntaxNode> EvaluatedNodes(ExpressionSyntax expression, SemanticModel model, CancellationToken cancellationToken)
		=> expression.DescendantNodesAndSelf(node =>
			node is not InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } }
			|| model.GetOperation(node, cancellationToken) is not Microsoft.CodeAnalysis.Operations.INameOfOperation);

	static bool RequiresScope(ISymbol? symbol)
		=> HasRequirement(symbol) || HasRequirement((symbol as IPropertySymbol)?.GetMethod)
			|| HasRequirement(symbol?.ContainingType);

	static bool HasRequirement(ISymbol? symbol)
		=> symbol?.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() is
			"System.Diagnostics.CodeAnalysis.RequiresUnreferencedCodeAttribute" or
			"System.Diagnostics.CodeAnalysis.RequiresDynamicCodeAttribute") == true;

	bool CanProbeReceiver(ExpressionSyntax expression)
	{
		var receiver = expression switch
		{
			MemberAccessExpressionSyntax member => member.Expression,
			InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax member, ArgumentList.Arguments.Count: 0 } => member.Expression,
			_ => null,
		};
		return receiver is not null && RequiresScope(_semanticModel.GetSymbolInfo(expression).Symbol)
			&& !RequiresCallerScope(receiver, _semanticModel);
	}
}
