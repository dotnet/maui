using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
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
	/// <summary>The original expression in the XAML (e.g., "this.TaxRate" or "this.GetMultiplier()").</summary>
	public string OriginalExpression { get; }

	/// <summary>The capture variable name (e.g., "__capture_TaxRate").</summary>
	public string CaptureVariable { get; }

	/// <summary>The member name being captured (e.g., "TaxRate" or "GetMultiplier").</summary>
	public string MemberName { get; }

	/// <summary>The full invocation expression (e.g., "TaxRate" or "GetMultiplier()").</summary>
	public string InvocationExpression { get; }

	public LocalCapture(string originalExpression, string captureVariable, string memberName, string? invocationExpression = null)
	{
		OriginalExpression = originalExpression;
		CaptureVariable = captureVariable;
		MemberName = memberName;
		InvocationExpression = invocationExpression ?? memberName;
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

	public ExpressionAnalysisResult(List<BindingHandler> handlers, List<LocalCapture> captures, string transformedExpression, bool isSettable = false)
	{
		Handlers = handlers;
		Captures = captures;
		TransformedExpression = transformedExpression;
		IsSettable = isSettable;
	}
}

/// <summary>
/// Analyzes C# expressions to extract property access paths for INPC handlers.
/// </summary>
internal static class ExpressionAnalyzer
{
	// Pattern to match this.PropertyName
	private static readonly Regex ThisPrefixPattern = new Regex(
		@"\bthis\.(\w+)",
		RegexOptions.Compiled);

	/// <summary>
	/// Checks if the match is followed by a method call (opening parenthesis).
	/// </summary>
	private static bool IsMethodCall(Match match, string text)
	{
		var afterMatch = match.Index + match.Length;
		while (afterMatch < text.Length && char.IsWhiteSpace(text[afterMatch]))
			afterMatch++;
		return afterMatch < text.Length && text[afterMatch] == '(';
	}

	/// <summary>
	/// Extracts the full method invocation including arguments (e.g., "this.GetMultiplier()" or "this.Calculate(x, y)").
	/// </summary>
	private static (string fullExpression, string invocationPart) ExtractMethodInvocation(Match match, string text)
	{
		var memberName = match.Groups[1].Value;
		var afterMatch = match.Index + match.Length;

		// Skip whitespace
		while (afterMatch < text.Length && char.IsWhiteSpace(text[afterMatch]))
			afterMatch++;

		if (afterMatch >= text.Length || text[afterMatch] != '(')
		{
			// Not a method call, shouldn't happen but handle gracefully
			return (match.Value, memberName);
		}

		// Find the matching closing parenthesis
		var parenStart = afterMatch;
		var depth = 1;
		var pos = parenStart + 1;

		while (pos < text.Length && depth > 0)
		{
			var c = text[pos];
			if (c == '(')
				depth++;
			else if (c == ')')
				depth--;
			else if (c == '\'' || c == '"')
			{
				// Skip string literals
				var quote = c;
				pos++;
				while (pos < text.Length && text[pos] != quote)
				{
					if (text[pos] == '\\')
						pos++; // Skip escaped char
					pos++;
				}
			}
			pos++;
		}

		// Cap pos to text.Length to handle unterminated strings gracefully
		if (pos > text.Length)
			pos = text.Length;

		// Extract the full expression and invocation part
		var fullExpression = text.Substring(match.Index, pos - match.Index);
		var invocationPart = memberName + text.Substring(parenStart, pos - parenStart);

		return (fullExpression, invocationPart);
	}

	/// <summary>
	/// Finds bare method calls (without 'this.' prefix) that exist on rootType but not on dataType,
	/// and returns captures for them.
	/// </summary>
	private static List<LocalCapture> CaptureLocalMethods(string expression, ITypeSymbol rootType, ITypeSymbol? dataType, HashSet<string> alreadyCaptured)
	{
		var captures = new List<LocalCapture>();
		var capturedInvocations = new HashSet<string>(StringComparer.Ordinal);
		var methodIndexes = new Dictionary<string, int>(StringComparer.Ordinal);

		// Parse as an expression and walk the syntax tree
		var tree = CSharpSyntaxTree.ParseText(expression, new CSharpParseOptions(kind: SourceCodeKind.Script));
		var root = tree.GetRoot();

		foreach (var node in root.DescendantNodes())
		{
			// Look for standalone method invocations (not member access like obj.Method())
			if (node is InvocationExpressionSyntax invocation &&
				invocation.Expression is IdentifierNameSyntax identifier)
			{
				var methodName = identifier.Identifier.Text;

				// Skip if this method name was captured via this.Method() syntax
				if (alreadyCaptured.Contains(methodName))
					continue;

				// Skip if this is a method on the DataType (will be transformed to __source.X)
				if (dataType != null && HasMethod(dataType, methodName))
					continue;

				// Check if method exists on rootType (local page/view method)
				if (HasMethod(rootType, methodName))
				{
					// Extract the full invocation text including arguments
					var invocationText = invocation.ToString();

					// Skip if this exact invocation was already captured
					if (!capturedInvocations.Add(invocationText))
						continue;

					// Use per-method indexed capture variable
					// e.g., GetA() -> __capture_GetA, GetB() -> __capture_GetB, GetA() again -> __capture_GetA_1
					if (!methodIndexes.TryGetValue(methodName, out var index))
					{
						index = 0;
						methodIndexes[methodName] = 1;
					}
					else
					{
						methodIndexes[methodName] = index + 1;
					}

					var captureVar = index == 0
						? $"__capture_{methodName}"
						: $"__capture_{methodName}_{index}";

					// The invocation expression is the full call (e.g., "GetMultiplier()")
					captures.Add(new LocalCapture(invocationText, captureVar, methodName, invocationText));
				}
			}
		}

		// Mark method names as captured for downstream processing
		foreach (var capture in captures)
		{
			alreadyCaptured.Add(capture.MemberName);
		}

		return captures;
	}

	/// <summary>
	/// Checks if a type has a method with the given name.
	/// </summary>
	private static bool HasMethod(ITypeSymbol type, string methodName)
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
	public static ExpressionAnalysisResult Analyze(string expression, string sourceParameterName = "__source", ITypeSymbol? dataType = null, ITypeSymbol? rootType = null, Compilation? compilation = null, bool hasCancellationToken = false)
	{
		var captures = new List<LocalCapture>();
		var transformedExpression = expression;

		if (string.IsNullOrWhiteSpace(expression))
			return new ExpressionAnalysisResult(new List<BindingHandler>(), captures, expression);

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

		// Find all this.X patterns and replace with __capture_X
		var matches = ThisPrefixPattern.Matches(transformedExpression);
		var seenCaptures = new HashSet<string>();

		foreach (Match match in matches)
		{
			var memberName = match.Groups[1].Value;
			if (!seenCaptures.Add(memberName))
				continue;

			var captureVar = $"__capture_{memberName}";

			// Check if this is a method call - if so, extract the full invocation including arguments
			if (IsMethodCall(match, transformedExpression))
			{
				var invocation = ExtractMethodInvocation(match, transformedExpression);
				captures.Add(new LocalCapture(invocation.fullExpression, captureVar, memberName, invocation.invocationPart));
			}
			else
			{
				captures.Add(new LocalCapture(match.Value, captureVar, memberName));
			}
		}

		// Replace this.X(...) or this.X with __capture_X in the expression
		foreach (var capture in captures)
		{
			transformedExpression = transformedExpression.Replace(capture.OriginalExpression, capture.CaptureVariable);
		}

		// Capture bare local method calls (without 'this.' prefix) that exist on rootType but not on dataType
		if (rootType != null)
		{
			var localMethodCaptures = CaptureLocalMethods(transformedExpression, rootType, dataType, seenCaptures);
			foreach (var capture in localMethodCaptures)
			{
				captures.Add(capture);
				transformedExpression = transformedExpression.Replace(capture.OriginalExpression, capture.CaptureVariable);
			}
		}

		if (hasCancellationToken)
			seenCaptures.Add("ct");

		// Extract handlers from the transformed expression (which no longer has this.X)
		var handlers = ExtractHandlers(transformedExpression, sourceParameterName);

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

		return new ExpressionAnalysisResult(handlers, captures, transformedExpression, isSettable);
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

		chain.AddRange(handler.ParentExpression.Substring(sourcePrefix.Length).Split('.').Select(segment => segment.TrimEnd('?')));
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
	private static bool IsSettableExpression(SyntaxNode node)
	{
		return node switch
		{
			// Simple identifier: "Name"
			IdentifierNameSyntax => true,
			// Member access: "User.Name" - check both parts
			MemberAccessExpressionSyntax memberAccess =>
				IsSettableExpression(memberAccess.Expression) && memberAccess.Name is IdentifierNameSyntax,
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
			_ => false
		};
	}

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
				&& MemberResolver.HasMember(dataType, generic.Identifier.Text, includeMethods: true, compilation))
			{
				identifiersToTransform.Add((generic.Identifier.SpanStart, generic.Identifier.Span.Length,
					$"{sourceParameterName}.{generic.Identifier.Text}"));
			}
			if (node is IdentifierNameSyntax identifier)
			{
				var identifierName = identifier.Identifier.Text;

				// Skip if it's a captured variable
				if (identifierName.StartsWith("__capture_", StringComparison.Ordinal))
					continue;

				// Skip if it's part of this.X (already handled as capture)
				if (capturedIdentifiers.Contains(identifierName))
					continue;

				// Member names following either "." or "?." are not root identifiers.
				if ((identifier.Parent is MemberAccessExpressionSyntax memberAccess && memberAccess.Name == identifier)
					|| identifier.Parent is MemberBindingExpressionSyntax)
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
	/// <returns>List of handlers for INPC subscription</returns>
	public static List<BindingHandler> ExtractHandlers(string expression, string sourceParameterName = "__source")
	{
		var handlers = new List<BindingHandler>();

		if (string.IsNullOrWhiteSpace(expression))
			return handlers;

		// Parse as an expression
		var tree = CSharpSyntaxTree.ParseText(expression, new CSharpParseOptions(kind: SourceCodeKind.Script));
		var root = tree.GetRoot();

		// Find all member access expressions
		var memberAccesses = new List<MemberAccessExpressionSyntax>();
		var identifiers = new List<IdentifierNameSyntax>();
		CollectExpressions(root, memberAccesses, identifiers);

		// Build handlers from member access chains
		// For "User.Address.City", we want:
		// - (vm => vm, "User")
		// - (vm => vm.User, "Address")
		// - (vm => vm.User.Address, "City")

		foreach (var conditionalAccess in root.DescendantNodes().OfType<ConditionalAccessExpressionSyntax>())
		{
			if (conditionalAccess.Parent is ConditionalAccessExpressionSyntax parent && parent.WhenNotNull == conditionalAccess)
				continue;
			CollectConditionalHandlers(conditionalAccess, null, handlers, sourceParameterName);
		}

		foreach (var memberAccess in memberAccesses)
		{
			var chain = BuildPropertyChain(memberAccess);
			if (chain.Count > 0)
			{
				AddHandlersForChain(handlers, chain, sourceParameterName);
			}
		}

		// Conditional argument paths are not MemberAccessExpressionSyntax chains. Observe their
		// receivers and leaves independently, just as for non-conditional argument paths.
		foreach (var conditional in root.DescendantNodes().OfType<ConditionalAccessExpressionSyntax>())
		{
			if (TryBuildArgumentChain(conditional, out var chain))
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

	private static void CollectConditionalHandlers(ConditionalAccessExpressionSyntax access, List<string>? receiver, List<BindingHandler> handlers, string sourceParameterName)
	{
		var chain = new List<string>();
		if (!AppendConditionalPath(access.Expression, receiver, chain))
			return;

		AddHandlersForChain(handlers, chain, sourceParameterName);
		// Keep the conditional operator in each deeper owner expression, including for nullable structs.
		chain[chain.Count - 1] += "?";
		if (access.WhenNotNull is ConditionalAccessExpressionSyntax nested)
		{
			CollectConditionalHandlers(nested, chain, handlers, sourceParameterName);
			return;
		}

		var leaf = new List<string>();
		if (AppendConditionalPath(access.WhenNotNull, chain, leaf))
			AddHandlersForChain(handlers, leaf, sourceParameterName);
	}

	private static bool AppendConditionalPath(ExpressionSyntax expression, List<string>? receiver, List<string> chain)
	{
		switch (expression)
		{
			case IdentifierNameSyntax identifier:
				chain.Add(identifier.Identifier.Text);
				return true;
			case ParenthesizedExpressionSyntax parenthesized:
				return AppendConditionalPath(parenthesized.Expression, receiver, chain);
			case MemberBindingExpressionSyntax { Name: IdentifierNameSyntax bindingName } when receiver is not null:
				chain.AddRange(receiver);
				chain.Add(bindingName.Identifier.Text);
				return true;
			case MemberAccessExpressionSyntax { Name: IdentifierNameSyntax memberName } member:
				if (!AppendConditionalPath(member.Expression, receiver, chain))
					return false;
				chain.Add(memberName.Identifier.Text);
				return true;
			case InvocationExpressionSyntax invocation when invocation.ArgumentList.Arguments.Count == 0:
				if (!AppendConditionalPath(invocation.Expression, receiver, chain))
					return false;
				chain[chain.Count - 1] += "()";
				return true;
			default:
				return false;
		}
	}

	private static bool TryBuildArgumentChain(ExpressionSyntax expression, out List<string> chain)
	{
		chain = new List<string>();
		switch (expression)
		{
			case IdentifierNameSyntax identifier:
				chain.Add(identifier.Identifier.Text);
				return true;
			case MemberBindingExpressionSyntax member:
				chain.Add(member.Name.Identifier.Text);
				return true;
			case MemberAccessExpressionSyntax member when TryBuildArgumentChain(member.Expression, out chain):
				chain.Add(member.Name.Identifier.Text);
				return true;
			case ConditionalAccessExpressionSyntax conditional when TryBuildArgumentChain(conditional.Expression, out chain)
				&& TryBuildArgumentChain(conditional.WhenNotNull, out var suffix):
				chain.AddRange(suffix);
				return true;
			case ParenthesizedExpressionSyntax parenthesized:
				return TryBuildArgumentChain(parenthesized.Expression, out chain);
			case InvocationExpressionSyntax { Expression: SimpleNameSyntax method } invocation:
				chain.Add(method + invocation.ArgumentList.ToString());
				return true;
			case InvocationExpressionSyntax { Expression: MemberBindingExpressionSyntax method } invocation:
				chain.Add(method.Name + invocation.ArgumentList.ToString());
				return true;
			case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax method } invocation
				when TryBuildArgumentChain(method.Expression, out chain):
				chain.Add(method.Name + invocation.ArgumentList.ToString());
				return true;
			case ElementAccessExpressionSyntax element when TryBuildArgumentChain(element.Expression, out chain):
				chain.Add(element.ArgumentList.ToString());
				return true;
			case ElementBindingExpressionSyntax element:
				chain.Add(element.ArgumentList.ToString());
				return true;
			default:
				return false;
		}
	}

	/// <summary>
	/// Recursively collects all MemberAccessExpressionSyntax and IdentifierNameSyntax nodes.
	/// </summary>
	private static void CollectExpressions(SyntaxNode node, List<MemberAccessExpressionSyntax> memberAccesses, List<IdentifierNameSyntax> identifiers)
	{
		if (node is MemberAccessExpressionSyntax memberAccess)
		{
			memberAccesses.Add(memberAccess);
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
	private static List<string> BuildPropertyChain(ExpressionSyntax expression)
	{
		var chain = new List<string>();
		ExpressionSyntax current = expression;

		while (true)
		{
			if (current is MemberAccessExpressionSyntax ma)
			{
				// Only include if accessing a simple name (property/field)
				if (ma.Name is SimpleNameSyntax simpleName)
				{
					chain.Insert(0, simpleName.Identifier.Text);
				}
				current = ma.Expression;
			}
			else if (current is InvocationExpressionSyntax invocation)
			{
				if (invocation.Expression is MemberAccessExpressionSyntax { Name: SimpleNameSyntax methodName } methodAccess)
				{
					chain.Insert(0, methodName + invocation.ArgumentList.ToString());
					current = methodAccess.Expression;
				}
				else if (invocation.Expression is SimpleNameSyntax methodIdentifier)
				{
					chain.Insert(0, methodIdentifier + invocation.ArgumentList.ToString());
					return chain;
				}
				else
				{
					return new List<string>();
				}
			}
			else if (current is ElementAccessExpressionSyntax element)
			{
				chain.Insert(0, element.ArgumentList.ToString());
				current = element.Expression;
			}
			else
			{
				// Conditional chains are built with their explicit receivers above.
				if (current is MemberBindingExpressionSyntax or ConditionalAccessExpressionSyntax)
					return new List<string>();
				break;
			}
		}

		// The root should be an identifier (the first property after the source) or global::Namespace root
		if (current is IdentifierNameSyntax rootIdentifier)
		{
			chain.Insert(0, rootIdentifier.Identifier.Text);
		}
		else if (current is AliasQualifiedNameSyntax aliasQualified)
		{
			chain.Insert(0, aliasQualified.ToString());
		}
		else
		{
			return new List<string>();
		}

		return chain;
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
			if (segment.StartsWith("[", StringComparison.Ordinal))
			{
				var index = SyntaxFactory.ParseExpression("source" + segment) as ElementAccessExpressionSyntax;
				var indexName = index is null ? segment : "[" + string.Join(",",
					index.ArgumentList.Arguments.Select(static argument => argument.Expression is LiteralExpressionSyntax literal
						? literal.Token.ValueText : argument.Expression.ToString())) + "]";
				handlers.Add(new BindingHandler(parentPath, indexName, parentPath + segment));
				parentPath += segment;
				continue;
			}
			var propertyName = SyntaxFactory.ParseExpression(segment.TrimEnd('?')) is InvocationExpressionSyntax { Expression: SimpleNameSyntax method }
				? method.Identifier.Text
				: segment.TrimEnd('?');
			handlers.Add(new BindingHandler(parentPath.TrimEnd('?'), propertyName));

			// Build up the parent path for the next level
			parentPath = parentPath + "." + segment;
		}
	}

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
