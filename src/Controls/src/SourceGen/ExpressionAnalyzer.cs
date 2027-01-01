using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Microsoft.Maui.Controls.SourceGen;

/// <summary>
/// Represents a handler for INPC subscription in a TypedBinding.
/// </summary>
internal readonly struct BindingHandler
{
	/// <summary>The expression to get the parent object (e.g., "vm => vm" or "vm => vm.User").</summary>
	public string ParentExpression { get; }

	/// <summary>The property name to subscribe to (e.g., "Name").</summary>
	public string PropertyName { get; }

	/// <summary>The index access used to resolve the indexer's notification name.</summary>
	public string? IndexerAccess { get; }

	public BindingHandler(string parentExpression, string propertyName, string? indexerAccess = null)
	{
		ParentExpression = parentExpression;
		PropertyName = propertyName;
		IndexerAccess = indexerAccess;
	}
}

/// <summary>
/// Represents a local value that needs to be captured before creating a binding.
/// </summary>
internal readonly struct LocalCapture
{
	/// <summary>The capture variable name (e.g., "__capture_TaxRate").</summary>
	public string CaptureVariable { get; }

	/// <summary>The member name being captured (e.g., "TaxRate" or "GetMultiplier").</summary>
	public string MemberName { get; }

	/// <summary>The full invocation expression (e.g., "TaxRate" or "GetMultiplier()").</summary>
	public string InvocationExpression { get; }

	public bool EvaluateInGetter { get; }

	public LocalCapture(string captureVariable, string memberName, string invocationExpression, bool evaluateInGetter)
	{
		CaptureVariable = captureVariable;
		MemberName = memberName;
		InvocationExpression = invocationExpression;
		EvaluateInGetter = evaluateInGetter;
	}
}

/// <summary>
/// Result of expression analysis including handlers and local captures.
/// </summary>
internal readonly struct ExpressionAnalysisResult
{
	/// <summary>Handlers for INPC subscription.</summary>
	public List<BindingHandler> Handlers { get; }

	/// <summary>Local values that need to be captured.</summary>
	public List<LocalCapture> Captures { get; }

	/// <summary>The transformed expression with this.X replaced by __capture_X.</summary>
	public string TransformedExpression { get; }

	/// <summary>Whether this expression has any binding properties (needs TypedBinding).</summary>
	public bool HasBindingProperties => Handlers.Count > 0;

	/// <summary>Whether this expression has local captures.</summary>
	public bool HasLocalCaptures => Captures.Count > 0;

	/// <summary>
	/// Whether this expression is a simple property chain that can have a setter generated.
	/// True for expressions like "Name" or "User.DisplayName" (no operators, method calls, or captures).
	/// </summary>
	public bool IsSettable { get; }

	public string SourceParameterName { get; }
	public string RootParameterName { get; }
	public string? CancellationTokenParameterName { get; }

	public ExpressionAnalysisResult(List<BindingHandler> handlers, List<LocalCapture> captures, string transformedExpression, bool isSettable = false,
		string sourceParameterName = "__source", string rootParameterName = "__root", string? cancellationTokenParameterName = null)
	{
		Handlers = handlers;
		Captures = captures;
		TransformedExpression = transformedExpression;
		IsSettable = isSettable;
		SourceParameterName = sourceParameterName;
		RootParameterName = rootParameterName;
		CancellationTokenParameterName = cancellationTokenParameterName;
	}
}

/// <summary>
/// Analyzes C# expressions to extract property access paths for INPC handlers.
/// </summary>
internal static class ExpressionAnalyzer
{
	sealed class PageCaptureRewriter(ITypeSymbol? rootType, ITypeSymbol? dataType, string? cancellationTokenParameterName, bool preserveCallbackScope, Compilation? compilation,
		string sourceParameterName, string rootParameterName)
		: CSharpSyntaxRewriter
	{
		readonly Dictionary<(string Expression, bool InGetter), LocalCapture> _capturesByExpression = new();
		readonly HashSet<string> _captureVariables = new(StringComparer.Ordinal);
		readonly HashSet<string>? _legacyExplicitCaptures = cancellationTokenParameterName is null && !preserveCallbackScope ? new(StringComparer.Ordinal) : null;
		bool _captureBareMethods;
		public List<LocalCapture> Captures { get; } = [];
		public HashSet<string> MemberNames { get; } = new(StringComparer.Ordinal);

		public string Rewrite(string expression)
		{
			var syntax = cancellationTokenParameterName is not null
				? SetPropertyHelpers.ParseBindingExpression(expression)
				: SyntaxFactory.ParseExpression(expression);
			foreach (var token in syntax.DescendantTokens())
				if (token.IsKind(SyntaxKind.IdentifierToken))
					_captureVariables.Add(token.ValueText);
			var rewritten = Visit(syntax)!;
			if (rootType is not null)
			{
				// Explicit page captures are evaluated before implicit ones.
				_captureBareMethods = true;
				rewritten = Visit(rewritten)!;
			}
			if (cancellationTokenParameterName is not null and not "ct")
			{
				var references = rewritten.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Where(IsFreeCancellationToken);
				rewritten = rewritten.ReplaceNodes(references, (identifier, _) =>
					SyntaxFactory.IdentifierName(cancellationTokenParameterName).WithTriviaFrom(identifier));
			}
			return rewritten.ToFullString();
		}

		public override SyntaxNode? VisitInvocationExpression(InvocationExpressionSyntax node)
		{
			var name = node.Expression switch
			{
				MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } member when !_captureBareMethods => member.Name,
				IdentifierNameSyntax identifier when _captureBareMethods && rootType is not null
					&& !CSharpExpressionHelpers.HasEnclosingLocalOrParameter(identifier)
					&& (dataType is null || !HasMethod(dataType, identifier.Identifier.ValueText))
					&& HasMethod(rootType, identifier.Identifier.ValueText) => identifier,
				_ => null
			};
			if (name is null)
				return base.VisitInvocationExpression(node);

			var invocation = name.ToString() + node.ArgumentList;
			if (_legacyExplicitCaptures is { } explicitCaptures && explicitCaptures.Contains(name.Identifier.ValueText)
				&& (_captureBareMethods || !_capturesByExpression.ContainsKey((invocation, false))))
				return node.WithArgumentList((ArgumentListSyntax)Visit(node.ArgumentList)!);

			var inGetter = (cancellationTokenParameterName is not null && (node.ArgumentList.Arguments.Any(static argument => SetPropertyHelpers.HasAwaitOperand(argument.Expression))
				|| NeedsGetterScope(invocation, dataType, compilation, sourceParameterName, rootParameterName)))
				|| (preserveCallbackScope && node.ArgumentList.DescendantNodes().OfType<IdentifierNameSyntax>().Any(identifier =>
					identifier.Parent is not (NameColonSyntax or MemberBindingExpressionSyntax)
					&& !(identifier.Parent is MemberAccessExpressionSyntax member && member.Name == identifier)
					&& CSharpExpressionHelpers.HasEnclosingLocalOrParameter(identifier)
					&& !CSharpExpressionHelpers.HasEnclosingLocalOrParameter(identifier, node)));
			var capture = GetCapture(name.Identifier.ValueText, invocation, inGetter);
			if (!capture.EvaluateInGetter)
				return SyntaxFactory.IdentifierName(capture.CaptureVariable).WithTriviaFrom(node);

			return node.WithExpression(SyntaxFactory.MemberAccessExpression(
				SyntaxKind.SimpleMemberAccessExpression, SyntaxFactory.IdentifierName(rootParameterName), name.WithoutTrivia()))
				.WithArgumentList((ArgumentListSyntax)Visit(node.ArgumentList)!)
				.WithTriviaFrom(node);
		}

		public override SyntaxNode? VisitMemberAccessExpression(MemberAccessExpressionSyntax node)
		{
			if (_captureBareMethods || node.Expression is not ThisExpressionSyntax || node.Name is not IdentifierNameSyntax identifier)
				return base.VisitMemberAccessExpression(node);

			var capture = GetCapture(identifier.Identifier.ValueText, identifier.Identifier.Text, inGetter: false);
			return SyntaxFactory.IdentifierName(capture.CaptureVariable).WithTriviaFrom(node);
		}

		LocalCapture GetCapture(string memberName, string memberExpression, bool inGetter)
		{
			if (!_captureBareMethods)
				_legacyExplicitCaptures?.Add(memberName);
			var key = (memberExpression, inGetter);
			if (!_capturesByExpression.TryGetValue(key, out var capture))
			{
				var captureVariable = $"__capture_{memberName}";
				var index = 0;
				while (!_captureVariables.Add(captureVariable))
				{
					captureVariable = $"__capture_{memberName}_{++index}";
				}
				capture = new LocalCapture(captureVariable, memberName, memberExpression, inGetter);
				_capturesByExpression.Add(key, capture);
				Captures.Add(capture);
				MemberNames.Add(memberName);
			}
			return capture;
		}
	}

	static bool NeedsGetterScope(string invocation, ITypeSymbol? dataType, Compilation? compilation, string sourceParameterName, string rootParameterName)
	{
		var pageCall = rootParameterName + "." + invocation;
		if (SyntaxFactory.ParseExpression(pageCall).DescendantNodes().OfType<IdentifierNameSyntax>().Any(IsFreeCancellationToken))
			return true;

		return dataType is not null && TransformRootIdentifiers(pageCall, sourceParameterName, dataType, [rootParameterName, "ct"], compilation) != pageCall;
	}

	static bool IsFreeCancellationToken(IdentifierNameSyntax identifier)
		=> identifier.Identifier.ValueText == "ct"
			&& identifier.Parent is not (NameColonSyntax or NameEqualsSyntax or MemberBindingExpressionSyntax or QualifiedNameSyntax or AliasQualifiedNameSyntax)
			&& !(identifier.Parent is MemberAccessExpressionSyntax member && member.Name == identifier)
			&& !SyntaxFacts.IsInTypeOnlyContext(identifier)
			&& !CSharpExpressionHelpers.HasEnclosingLocalOrParameter(identifier);

	/// <summary>
	/// Checks if a type has a method with the given name.
	/// </summary>
	internal static bool HasMethod(ITypeSymbol type, string methodName)
	{
		var currentType = type;
		while (currentType != null)
		{
			foreach (var member in currentType.GetMembers(methodName))
			{
				if (member is IMethodSymbol)
					return true;
			}
			currentType = currentType.BaseType;
		}

		if (type.TypeKind == TypeKind.Interface)
		{
			foreach (var interfaceType in type.AllInterfaces)
			{
				foreach (var member in interfaceType.GetMembers(methodName))
				{
					if (member is IMethodSymbol)
						return true;
				}
			}
		}

		return false;
	}

	/// <summary>
	/// Analyzes an expression for mixed local+binding scenarios.
	/// </summary>
	/// <param name="expression">The C# expression (e.g., "Price * this.TaxRate")</param>
	/// <param name="sourceParameterName">The lambda parameter name (e.g., "__source")</param>
	/// <param name="dataType">Optional DataType symbol to filter handlers (only include members on this type)</param>
	/// <param name="rootType">Optional root type (page/view) to identify local members that need capturing</param>
	/// <returns>Analysis result with handlers, captures, and transformed expression</returns>
	public static ExpressionAnalysisResult Analyze(string expression, string sourceParameterName = "__source", ITypeSymbol? dataType = null, ITypeSymbol? rootType = null, Compilation? compilation = null, string? cancellationTokenParameterName = null, bool preserveCallbackScope = false, string rootParameterName = "__root")
	{
		var transformedExpression = expression;

		if (string.IsNullOrWhiteSpace(expression))
			return new ExpressionAnalysisResult([], [], expression);

		// Handle special prefixes first
		// Strip leading dot prefix (e.g., ".Name" -> "Name")
		if (transformedExpression.TrimStart().StartsWith(".", StringComparison.Ordinal)
			&& !transformedExpression.TrimStart().StartsWith("..", StringComparison.Ordinal))
		{
			var trimmed = transformedExpression.TrimStart();
			transformedExpression = trimmed.Substring(1); // Remove the leading dot
		}

		// Strip BindingContext. prefix (e.g., "BindingContext.Name" -> "Name")
		if (transformedExpression.TrimStart().StartsWith("BindingContext.", StringComparison.Ordinal))
		{
			var trimmed = transformedExpression.TrimStart();
			transformedExpression = trimmed.Substring("BindingContext.".Length);
		}

		var hasCancellationToken = cancellationTokenParameterName is not null;
		var rewriter = new PageCaptureRewriter(rootType, dataType, cancellationTokenParameterName, preserveCallbackScope || hasCancellationToken, compilation, sourceParameterName, rootParameterName);
		if (rootType is not null || hasCancellationToken || transformedExpression.Contains("this"))
			transformedExpression = rewriter.Rewrite(transformedExpression);
		var captures = rewriter.Captures;
		var seenCaptures = rewriter.MemberNames;

		if (cancellationTokenParameterName is not null)
		{
			// A bare source member can share a name with an explicit page capture.
			seenCaptures.Clear();
			seenCaptures.Add(cancellationTokenParameterName);
			seenCaptures.Add(rootParameterName);
		}
		else if (preserveCallbackScope)
			seenCaptures.Add(rootParameterName);

		// Extract handlers from the transformed expression (which no longer has this.X)
		var handlers = ExtractHandlers(transformedExpression, sourceParameterName, dataType is null ? null : chain =>
		{
			var owner = sourceParameterName;
			foreach (var part in chain)
				owner = AppendPathSegment(owner, part);
			return SetPropertyHelpers.TryGetOwnerExpression(owner, dataType, context: null, compilation, out _, out var ownerType, sourceParameterName)
				&& ownerType is { IsReferenceType: true };
		});

		// Filter handlers to only include:
		// 1. Top-level handlers (parent == __source) where property exists on DataType.
		// 2. Nested handlers (parent != __source) whose chain root identifier is a member of DataType.
		//    Chains rooted at a static type (e.g. Colors.Goldenrod, DateTime.Now, Math.Max(...))
		//    or at a local capture (__capture_*) must NOT produce INPC subscriptions — those names
		//    do not exist on the DataType and would emit invalid getter lambdas like
		//    `static __source => __source.Colors`.
		if (dataType != null)
		{
			var sourcePrefix = sourceParameterName + ".";
			handlers = handlers.Where(h =>
			{
				if (h.PropertyName == ".")
					return true;

				if (IsStaticTypeHandler(h, sourceParameterName, dataType, rootType, compilation))
					return false;

				// Method names are kept: a notification named after a method refreshes its result.
				if (h.ParentExpression == sourceParameterName)
					return MemberResolver.HasMember(dataType, h.PropertyName, includeMethods: true, compilation);

				if (h.ParentExpression.Contains("__capture_"))
					return false;

				if (!h.ParentExpression.StartsWith(sourcePrefix, StringComparison.Ordinal))
					return true;

				var afterSource = h.ParentExpression.Substring(sourcePrefix.Length);
				var rootIdent = SyntaxFactory.ParseTokens(afterSource).FirstOrDefault().ValueText;
				return MemberResolver.HasMember(dataType, rootIdent, includeMethods: true, compilation);
			}).ToList();
		}

		// Transform the expression to prefix root identifiers that are on DataType with __source.
		// This handles complex expressions like "(Price * __capture_TaxRate).ToString()" -> "(__source.Price * __capture_TaxRate).ToString()"
		if (dataType != null)
		{
			transformedExpression = TransformRootIdentifiers(transformedExpression, sourceParameterName, dataType, seenCaptures, compilation);
			handlers = handlers.Select(handler => new BindingHandler(
				TransformRootIdentifiers(handler.ParentExpression, sourceParameterName, dataType, seenCaptures, compilation),
				handler.PropertyName,
				handler.IndexerAccess is { } access
					? TransformRootIdentifiers(access, sourceParameterName, dataType, seenCaptures, compilation)
					: null)).ToList();
		}

		// Determine if this is a simple settable property chain (no captures, just member access)
		var isSettable = captures.Count == 0 && IsSimplePropertyChain(expression);

		return new ExpressionAnalysisResult(handlers, captures, transformedExpression, isSettable, sourceParameterName, rootParameterName, cancellationTokenParameterName);
	}

	private static bool IsStaticTypeHandler(BindingHandler handler, string sourceParameterName, ITypeSymbol dataType, ITypeSymbol? rootType, Compilation? compilation)
	{
		if (compilation == null)
			return false;

		var chain = GetHandlerChain(handler, sourceParameterName);
		if (chain.Count == 0)
			return false;

		var rootIdentifier = chain[0];
		if (MemberResolver.HasMember(dataType, rootIdentifier, includeMethods: false, compilation))
			return false;

		for (var i = chain.Count; i >= 1; i--)
		{
			if (MemberResolver.ResolvesToType(compilation, string.Join(".", chain.Take(i)), MemberResolver.GetContainingNamespace(rootType)))
				return true;
		}

		return false;
	}

	private static List<string> GetHandlerChain(BindingHandler handler, string sourceParameterName)
	{
		var chain = new List<string>();
		if (handler.ParentExpression == sourceParameterName)
		{
			chain.Add(handler.PropertyName);
			return chain;
		}

		var sourcePrefix = sourceParameterName + ".";
		if (!handler.ParentExpression.StartsWith(sourcePrefix, StringComparison.Ordinal))
			return chain;

		chain.AddRange(handler.ParentExpression.Substring(sourcePrefix.Length).Split('.').Select(static part => part.TrimEnd('?')));
		chain.Add(handler.PropertyName);
		return chain;
	}

	/// <summary>
	/// Checks if the expression is a simple property chain (e.g., "Name" or "User.DisplayName").
	/// Returns false for expressions with operators, method calls, or other complex constructs.
	/// </summary>
	/// <param name="expression">The expression to check</param>
	private static bool IsSimplePropertyChain(string expression)
	{
		var trimmed = expression.Trim();

		// Strip leading prefixes that we normalize
		if (trimmed.StartsWith(".", StringComparison.Ordinal) && !trimmed.StartsWith("..", StringComparison.Ordinal))
			trimmed = trimmed.Substring(1);
		if (trimmed.StartsWith("BindingContext.", StringComparison.Ordinal))
			trimmed = trimmed.Substring("BindingContext.".Length);

		// Parse and check the syntax
		var tree = CSharpSyntaxTree.ParseText(trimmed, new CSharpParseOptions(kind: SourceCodeKind.Script));
		var root = tree.GetRoot();

		// Get the expression (skip compilation unit wrapper)
		var expr = root.DescendantNodes().OfType<ExpressionSyntax>().FirstOrDefault();
		if (expr == null)
			return false;

		return IsSettableExpression(expr);
	}

	/// <summary>
	/// Recursively checks if an expression is a simple settable property chain.
	/// </summary>
	/// <param name="node">The syntax node to check</param>
	internal static bool IsSettableExpression(SyntaxNode node)
	{
		return node switch
		{
			// Simple identifier: "Name"
			IdentifierNameSyntax => true,
			// Member access: "User.Name" - check both parts
			MemberAccessExpressionSyntax memberAccess =>
				IsSettableExpression(memberAccess.Expression) && memberAccess.Name is IdentifierNameSyntax,
			ElementAccessExpressionSyntax elementAccess =>
				IsSettableExpression(elementAccess.Expression) && IsSupportedIndex(elementAccess.ArgumentList),
			// Null-conditional access: "User?.Name" - settable in C# 13+ (guaranteed on .NET 10+)
			ConditionalAccessExpressionSyntax conditionalAccess =>
				IsSettableExpression(conditionalAccess.Expression) && IsSettableWhenAccessed(conditionalAccess.WhenNotNull),
			// Anything else (operators, method calls, etc.) is not settable
			_ => false
		};
	}

	/// <summary>
	/// Checks if the WhenNotNull part of a conditional access is settable.
	/// </summary>
	private static bool IsSettableWhenAccessed(ExpressionSyntax whenNotNull)
	{
		return whenNotNull switch
		{
			// .Name
			MemberBindingExpressionSyntax memberBinding => memberBinding.Name is IdentifierNameSyntax,
			// .Nested.Name
			MemberAccessExpressionSyntax memberAccess =>
				IsSettableWhenAccessed(memberAccess.Expression) && memberAccess.Name is IdentifierNameSyntax,
			ElementAccessExpressionSyntax elementAccess =>
				IsSettableWhenAccessed(elementAccess.Expression) && IsSupportedIndex(elementAccess.ArgumentList),
			ElementBindingExpressionSyntax elementBinding => IsSupportedIndex(elementBinding.ArgumentList),
			ConditionalAccessExpressionSyntax conditionalAccess =>
				IsSettableWhenAccessed(conditionalAccess.Expression) && IsSettableWhenAccessed(conditionalAccess.WhenNotNull),
			_ => false
		};
	}

	internal static bool IsSupportedIndex(BracketedArgumentListSyntax arguments)
		=> arguments.Arguments.Count == 1 && arguments.Arguments[0].Expression is
			(LiteralExpressionSyntax { Token.Value: int or string }
			or PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.UnaryMinusExpression, Operand: LiteralExpressionSyntax { Token.Value: int or 2147483648U } });

	/// <summary>
	/// Transforms root identifiers that are on the DataType to use the source parameter prefix.
	/// </summary>
	internal static string TransformRootIdentifiers(string expression, string sourceParameterName, ITypeSymbol dataType, HashSet<string> capturedIdentifiers, Compilation? compilation)
	{
		// Parse as an expression and walk the syntax tree
		var tree = CSharpSyntaxTree.ParseText(expression, new CSharpParseOptions(kind: SourceCodeKind.Script));
		var root = tree.GetRoot();

		// Find all root identifiers that are directly on the DataType
		var identifiersToTransform = new List<(int start, int length, string replacement)>();

		foreach (var node in root.DescendantNodes())
		{
			if (node is GenericNameSyntax generic
				&& generic.Parent is InvocationExpressionSyntax invocationWithTypeArguments
				&& invocationWithTypeArguments.Expression == generic
				&& !CSharpExpressionHelpers.HasEnclosingLocalOrParameter(generic)
				&& MemberResolver.HasMember(dataType, generic.Identifier.Text, includeMethods: true, compilation))
			{
				identifiersToTransform.Add((generic.Identifier.SpanStart, generic.Identifier.Span.Length,
					$"{sourceParameterName}.{generic.Identifier.Text}"));
			}
			if (node is IdentifierNameSyntax identifier)
			{
				var identifierName = identifier.Identifier.Text;

				if (CSharpExpressionHelpers.HasEnclosingLocalOrParameter(identifier))
					continue;

				// Skip if it's a captured variable
				if (identifierName.StartsWith("__capture_", StringComparison.Ordinal))
					continue;

				// Skip if it's part of this.X (already handled as capture)
				if (capturedIdentifiers.Contains(identifierName))
					continue;

				// Skip if it's the right side of a member access (e.g., User.Name - skip "Name")
				if (identifier.Parent is MemberAccessExpressionSyntax memberAccess && memberAccess.Name == identifier)
					continue;
				if (identifier.Parent is MemberBindingExpressionSyntax)
					continue;

				if (identifier.Ancestors().Any(static ancestor => ancestor is TypeArgumentListSyntax))
					continue;

				// Skip if it's part of a global:: alias-qualified name
				if (identifier.Parent is AliasQualifiedNameSyntax)
					continue;

				// Skip if it's a named-argument label (e.g., Format(local:Name) - skip "local")
				if (identifier.Parent is NameColonSyntax nameColon && nameColon.Name == identifier)
					continue;

				// Check if this is a root-level invocation (not already prefixed)
				// e.g., GetDisplayName() should become __source.GetDisplayName()
				if (identifier.Parent is InvocationExpressionSyntax invocation && invocation.Expression == identifier)
				{
					// This is a standalone method call - check if method exists on DataType
					if (MemberResolver.HasMember(dataType, identifierName, includeMethods: true, compilation))
					{
						identifiersToTransform.Add((identifier.SpanStart, identifier.Span.Length, $"{sourceParameterName}.{identifierName}"));
					}
					continue;
				}

				// Check if this identifier exists on the DataType
				if (MemberResolver.HasMember(dataType, identifierName, includeMethods: true, compilation))
				{
					identifiersToTransform.Add((identifier.SpanStart, identifier.Span.Length, $"{sourceParameterName}.{identifierName}"));
				}
			}
		}

		// Apply transformations in reverse order to preserve positions
		var result = expression;
		foreach (var (start, length, replacement) in identifiersToTransform.OrderByDescending(t => t.start))
		{
			result = result.Substring(0, start) + replacement + result.Substring(start + length);
		}

		return result;
	}

	/// <summary>
	/// Extracts all property access handlers from an expression.
	/// </summary>
	/// <param name="expression">The C# expression (e.g., "User.Address.City")</param>
	/// <param name="sourceParameterName">The lambda parameter name (e.g., "__source")</param>
	/// <param name="isReferenceReceiver">Checks whether a flattened conditional receiver is a reference type.</param>
	/// <returns>List of handlers for INPC subscription</returns>
	public static List<BindingHandler> ExtractHandlers(string expression, string sourceParameterName = "__source", Func<List<string>, bool>? isReferenceReceiver = null)
	{
		var handlers = new List<BindingHandler>();

		if (string.IsNullOrWhiteSpace(expression))
			return handlers;

		// Parse as an expression
		var tree = CSharpSyntaxTree.ParseText(expression, new CSharpParseOptions(kind: SourceCodeKind.Script));
		var root = tree.GetRoot();

		// Find all member access expressions
		var memberAccesses = new List<ExpressionSyntax>();
		var identifiers = new List<IdentifierNameSyntax>();
		CollectExpressions(root, memberAccesses, identifiers);

		// Build handlers from member access chains
		// For "User.Address.City", we want:
		// - (vm => vm, "User")
		// - (vm => vm.User, "Address")
		// - (vm => vm.User.Address, "City")

		foreach (var memberAccess in memberAccesses)
		{
			var chain = BuildPropertyChain(memberAccess, preserveConditionalAccess: true, isReferenceReceiver);
			if (chain.Count > 0)
			{
				AddHandlersForChain(handlers, chain, sourceParameterName);
			}
		}

		// Handle bare identifiers (e.g., just "Name") that are not part of a member access or alias qualifier
		foreach (var identifier in identifiers)
		{
			// Skip if this identifier is part of a member access expression or global:: alias
			if (identifier.Parent is MemberAccessExpressionSyntax or MemberBindingExpressionSyntax or AliasQualifiedNameSyntax)
				continue;

			// A bare method call refreshes when a notification names the method (like WinUI x:Bind function bindings)
			// e.g., GetDisplayName in "GetDisplayName()" - parent chain: IdentifierName -> InvocationExpression
			if (identifier.Parent is InvocationExpressionSyntax invocation)
			{
				if (invocation.Expression == identifier)
					handlers.Add(new BindingHandler(sourceParameterName, identifier.Identifier.Text));
				continue;
			}

			// This is a standalone identifier - add handler for it
			handlers.Add(new BindingHandler(sourceParameterName, identifier.Identifier.Text));
		}

		foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
		{
			if (invocation.Expression is GenericNameSyntax method)
				handlers.Add(new BindingHandler(sourceParameterName, method.Identifier.Text));
		}

		// If no handlers were found but expression is non-empty, add a "." handler
		// This handles cases like method calls: {.GetDisplayName()} should subscribe to BindingContext
		if (handlers.Count == 0 && !string.IsNullOrWhiteSpace(expression))
		{
			handlers.Add(new BindingHandler(sourceParameterName, "."));
		}

		// Deduplicate handlers (same parent + property)
		return DeduplicateHandlers(handlers);
	}

	/// <summary>
	/// Recursively collects all MemberAccessExpressionSyntax and IdentifierNameSyntax nodes.
	/// </summary>
	private static void CollectExpressions(SyntaxNode node, List<ExpressionSyntax> memberAccesses, List<IdentifierNameSyntax> identifiers)
	{
		if (node is MemberAccessExpressionSyntax or ElementAccessExpressionSyntax or ConditionalAccessExpressionSyntax)
		{
			memberAccesses.Add((ExpressionSyntax)node);
		}
		else if (node is IdentifierNameSyntax identifier
			&& identifier.Parent is not AliasQualifiedNameSyntax
			&& identifier.Parent is not NameColonSyntax)
		{
			identifiers.Add(identifier);
		}

		foreach (var child in node.ChildNodes())
		{
			CollectExpressions(child, memberAccesses, identifiers);
		}
	}

	/// <summary>
	/// Builds a property chain from a member access expression.
	/// Returns the chain from root to leaf (e.g., ["User", "Address", "City"]).
	/// </summary>
	internal static List<string> BuildPropertyChain(ExpressionSyntax expression, bool preserveConditionalAccess = false, Func<List<string>, bool>? isReferenceReceiver = null)
	{
		var chain = new List<string>();
		if (!Append(expression, relative: false))
			chain.Clear();
		return chain;

		bool Append(ExpressionSyntax node, bool relative)
		{
			switch (node)
			{
				case MemberAccessExpressionSyntax member when !member.Name.Identifier.IsMissing && Append(member.Expression, relative):
					// These members can belong to the lifted nullable result, not the last member in the chain.
					if (member.Name.Identifier.ValueText is "Value" or "HasValue"
						&& member.Expression is ParenthesizedExpressionSyntax
						&& chain.Any(static part => part.StartsWith("?", StringComparison.Ordinal))
						&& !(isReferenceReceiver?.Invoke(chain) ?? false))
						return false;
					chain.Add(member.Name.Identifier.Text);
					return true;
				// Roslyn can synthesize a missing receiver when recovering from a leading dot.
				case IdentifierNameSyntax identifier when !relative && !identifier.Identifier.IsMissing:
					chain.Add(identifier.Identifier.Text);
					return true;
				case AliasQualifiedNameSyntax alias when !relative:
					chain.Add(alias.ToString());
					return true;
				case ElementAccessExpressionSyntax element when IsSupportedIndex(element.ArgumentList) && Append(element.Expression, relative):
					chain.Add(element.ArgumentList.ToString());
					return true;
				case ConditionalAccessExpressionSyntax conditional when Append(conditional.Expression, relative):
					var first = chain.Count;
					if (!Append(conditional.WhenNotNull, relative: true))
						return false;
					if (preserveConditionalAccess)
						chain[first] = "?" + chain[first];
					return true;
				case MemberBindingExpressionSyntax member when relative && !member.Name.Identifier.IsMissing:
					chain.Add(member.Name.Identifier.Text);
					return true;
				case ElementBindingExpressionSyntax element when relative && IsSupportedIndex(element.ArgumentList):
					chain.Add(element.ArgumentList.ToString());
					return true;
				// A method call is a segment of the chain, so a member of its result is observed on the result.
				case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.IsMissing: false } method } invocation
					when Append(method.Expression, relative):
					chain.Add(method.Name.ToString() + invocation.ArgumentList);
					return true;
				case InvocationExpressionSyntax { Expression: SimpleNameSyntax { Identifier.IsMissing: false } method } invocation when !relative:
					chain.Add(method.ToString() + invocation.ArgumentList);
					return true;
				case InvocationExpressionSyntax { Expression: MemberBindingExpressionSyntax { Name.Identifier.IsMissing: false } method } invocation when relative:
					chain.Add(method.Name.ToString() + invocation.ArgumentList);
					return true;
				case PostfixUnaryExpressionSyntax suppression when suppression.IsKind(SyntaxKind.SuppressNullableWarningExpression):
					return Append(suppression.Operand, relative);
				case ParenthesizedExpressionSyntax parenthesized:
					// Listeners can safely skip owners that are absent, even across a parenthesis boundary.
					return Append(parenthesized.Expression, relative);
				default:
					return false;
			}
		}
	}

	/// <summary>
	/// Adds handlers for each level of a property chain.
	/// </summary>
	private static void AddHandlersForChain(List<BindingHandler> handlers, List<string> chain, string sourceParameterName)
	{
		if (chain.Count == 0)
			return;

		// Build handlers for each level
		// Chain: ["User", "Address", "City"]
		// Handlers:
		//   - parent: __source, property: "User"
		//   - parent: __source.User, property: "Address"
		//   - parent: __source.User.Address, property: "City"

		var parentPath = sourceParameterName;
		for (int i = 0; i < chain.Count; i++)
		{
			var segment = chain[i];
			var isConditional = segment.StartsWith("?", StringComparison.Ordinal);
			var propertyName = isConditional ? segment.Substring(1) : segment;
			if (propertyName.StartsWith("[", StringComparison.Ordinal))
			{
				var argument = SyntaxFactory.ParseExpression("value" + propertyName)
					.DescendantNodes().OfType<ArgumentSyntax>().Single().Expression;
				var index = argument is LiteralExpressionSyntax literal
					? literal.Token.Value
					: -Convert.ToInt64(((LiteralExpressionSyntax)((PrefixUnaryExpressionSyntax)argument).Operand).Token.Value, System.Globalization.CultureInfo.InvariantCulture);
				handlers.Add(new BindingHandler(parentPath, "Item", propertyName));
				handlers.Add(new BindingHandler(parentPath, $"Item[{index}]", propertyName));
				parentPath = AppendPathSegment(parentPath, segment);
				continue;
			}
			// A notification named after a method refreshes its result.
			if (SyntaxFactory.ParseExpression(propertyName) is InvocationExpressionSyntax { Expression: SimpleNameSyntax method })
				propertyName = method.Identifier.Text;
			handlers.Add(new BindingHandler(parentPath, propertyName));

			// Build up the parent path for the next level
			parentPath = AppendPathSegment(parentPath, segment);
		}
	}

	private static string AppendPathSegment(string path, string segment)
		=> segment[0] switch
		{
			'[' => path + segment,
			'?' when segment[1] == '[' => path + segment,
			'?' => path + "?." + segment.Substring(1),
			_ => path + "." + segment
		};

	/// <summary>
	/// Removes duplicate handlers (same parent expression and property name).
	/// </summary>
	private static List<BindingHandler> DeduplicateHandlers(List<BindingHandler> handlers)
	{
		var seen = new HashSet<(string Parent, string Name, string? Indexer)>();
		var result = new List<BindingHandler>();

		foreach (var handler in handlers)
		{
			var key = (handler.ParentExpression, handler.PropertyName, handler.IndexerAccess);
			if (seen.Add(key))
			{
				result.Add(handler);
			}
		}

		return result;
	}
}
