using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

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

	public BindingHandler(string parentExpression, string propertyName)
	{
		ParentExpression = parentExpression;
		PropertyName = propertyName;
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
	private static List<LocalCapture> CaptureLocalMethods(ref string expression, ITypeSymbol rootType, ITypeSymbol? dataType, HashSet<string> alreadyCaptured, string? bindingContextReceiver)
	{
		var captures = new List<LocalCapture>();
		var capturedInvocations = new HashSet<string>(StringComparer.Ordinal);
		var methodIndexes = new Dictionary<string, int>(StringComparer.Ordinal);
		List<int>? liveMethodStarts = null;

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

				// Explicit .Method() calls already have a receiver and never enter this branch.
				if (dataType != null && HasMethod(dataType, methodName))
					continue;

				// Check if method exists on rootType (local page/view method)
				if (HasMethod(rootType, methodName))
				{
					if (HasBindingContextArgument(invocation, bindingContextReceiver))
					{
						(liveMethodStarts ??= new List<int>()).Add(identifier.SpanStart);
						continue;
					}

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

		if (liveMethodStarts != null)
		{
			for (int i = liveMethodStarts.Count - 1; i >= 0; i--)
				expression = expression.Insert(liveMethodStarts[i], "this.");
		}

		return captures;
	}

	private static bool HasBindingContextArgument(InvocationExpressionSyntax invocation, string? bindingContextReceiver)
		=> bindingContextReceiver != null && invocation.ArgumentList.Arguments
			.SelectMany(argument => argument.Expression.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
			.Any(identifier => identifier.Identifier.Text == bindingContextReceiver);

	private static bool IsUnqualifiedIdentifier(IdentifierNameSyntax identifier)
		=> !(identifier.Parent is MemberAccessExpressionSyntax memberAccess && memberAccess.Name == identifier)
			&& identifier.Parent is not MemberBindingExpressionSyntax
			&& identifier.Parent is not AliasQualifiedNameSyntax
			&& identifier.Parent is not NameColonSyntax;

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
	public static ExpressionAnalysisResult Analyze(string expression, string sourceParameterName = "__source", ITypeSymbol? dataType = null, ITypeSymbol? rootType = null, Compilation? compilation = null)
	{
		var captures = new List<LocalCapture>();
		var transformedExpression = expression;

		if (string.IsNullOrWhiteSpace(expression))
			return new ExpressionAnalysisResult(new List<BindingHandler>(), captures, expression);

		// Keep explicitly prefixed occurrences distinct from bare identifiers through capture replacement.
		string? bindingContextReceiver = null;
		if (dataType != null && expression.IndexOf('.') >= 0)
		{
			bindingContextReceiver = "__bindingContext";
			while (expression.IndexOf(bindingContextReceiver, StringComparison.Ordinal) >= 0)
				bindingContextReceiver += "_";
		}
		transformedExpression = CSharpExpressionHelpers.StripBindingContextDotPrefixes(transformedExpression, out var forcedMembers, receiver: bindingContextReceiver);
		if (forcedMembers == null)
			bindingContextReceiver = null;

		// Strip BindingContext. prefix (e.g., "BindingContext.Name" -> "Name")
		if (transformedExpression.TrimStart().StartsWith("BindingContext.", StringComparison.Ordinal))
		{
			var trimmed = transformedExpression.TrimStart();
			transformedExpression = trimmed.Substring("BindingContext.".Length);
		}
		if (compilation != null)
			transformedExpression = CSharpExpressionHelpers.TransformQuotesWithSemantics(transformedExpression, compilation, dataType, rootType);

		// Find all this.X patterns and replace with __capture_X
		var matches = ThisPrefixPattern.Matches(transformedExpression);
		var seenCaptures = new HashSet<string>();
		HashSet<int>? liveMethodStarts = null;
		if (bindingContextReceiver != null && matches.Count != 0)
		{
			// Keep calls with explicit BindingContext arguments in the getter, not in initialization-time captures.
			foreach (var invocation in SyntaxFactory.ParseExpression(transformedExpression).DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
			{
				if (invocation.Expression is MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } access
					&& HasBindingContextArgument(invocation, bindingContextReceiver))
					(liveMethodStarts ??= new HashSet<int>()).Add(access.SpanStart);
			}
		}

		foreach (Match match in matches)
		{
			if (liveMethodStarts?.Contains(match.Index) == true)
				continue;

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
			var localMethodCaptures = CaptureLocalMethods(ref transformedExpression, rootType, dataType, seenCaptures, bindingContextReceiver);
			foreach (var capture in localMethodCaptures)
			{
				captures.Add(capture);
				transformedExpression = transformedExpression.Replace(capture.OriginalExpression, capture.CaptureVariable);
			}
		}

		// Handlers come from the expression without the explicit BindingContext receiver.
		var handlerExpression = bindingContextReceiver == null ? transformedExpression
			: transformedExpression.Replace(bindingContextReceiver + ".", "");
		HashSet<int>? staticInvocationReceivers = null;
		if (dataType != null)
		{
			var expressionBeforeTransform = transformedExpression;
			(transformedExpression, staticInvocationReceivers) = TransformRootIdentifiers(
				transformedExpression, sourceParameterName, dataType, seenCaptures, bindingContextReceiver, compilation, rootType);
			if (bindingContextReceiver != null)
			{
				transformedExpression = transformedExpression.Replace(bindingContextReceiver + ".", sourceParameterName + ".");
				staticInvocationReceivers = MapPositionsAfterRemoval(staticInvocationReceivers, expressionBeforeTransform, bindingContextReceiver + ".");
			}
		}

		var handlers = ExtractHandlers(handlerExpression, sourceParameterName, dataType, staticInvocationReceivers);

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

				var chain = GetHandlerChain(h, sourceParameterName);
				if (forcedMembers != null && chain.Count > 0 && forcedMembers.Contains(GetIdentifierValue(chain[0])))
					return true;

				if (IsStaticTypeHandler(h, sourceParameterName, dataType, rootType, compilation))
					return false;

				if (chain.Count >= 2 && GetTypeAccessedThroughSameNamedMember(dataType, GetIdentifierValue(chain[0]), GetIdentifierValue(chain[1])) != null)
					return false;

				if (h.ParentExpression == sourceParameterName)
					return MemberResolver.HasMember(dataType, h.PropertyName, includeMethods: false, compilation);

				if (h.ParentExpression.Contains("__capture_"))
					return false;

				if (!h.ParentExpression.StartsWith(sourcePrefix, StringComparison.Ordinal))
					return true;

				var afterSource = h.ParentExpression.Substring(sourcePrefix.Length);
				var dotIdx = afterSource.IndexOf('.');
				var rootIdent = dotIdx >= 0 ? afterSource.Substring(0, dotIdx).TrimEnd('?') : afterSource;
				return MemberResolver.HasMember(dataType, GetIdentifierValue(rootIdent), includeMethods: false, compilation);
			}).ToList();

			// Explicit BindingContext references (e.g. ".GetName()" in a page call) still depend on the source,
			// even when no property handler survives the filtering.
			if (handlers.Count == 0 && bindingContextReceiver != null)
				handlers.Add(new BindingHandler(sourceParameterName, "."));
		}

		// Determine if this is a simple settable property chain (no captures, just member access)
		var isSettable = captures.Count == 0 && IsSimplePropertyChain(expression);

		return new ExpressionAnalysisResult(handlers, captures, transformedExpression, isSettable);
	}

	private static string GetIdentifierValue(string text)
		=> text.IndexOf('@') >= 0 || text.IndexOf('\\') >= 0 ? SyntaxFactory.ParseToken(text).ValueText : text;

	// Maps positions in text to the same identifiers after every occurrence of removed is deleted.
	private static HashSet<int>? MapPositionsAfterRemoval(HashSet<int>? positions, string text, string removed)
	{
		if (positions == null)
			return null;

		var removals = new List<int>();
		for (var index = text.IndexOf(removed, StringComparison.Ordinal); index >= 0; index = text.IndexOf(removed, index + removed.Length, StringComparison.Ordinal))
			removals.Add(index);

		var mapped = new HashSet<int>();
		foreach (var position in positions)
			mapped.Add(position - removed.Length * removals.Count(index => index + removed.Length <= position));
		return mapped;
	}

	private static bool IsStaticTypeHandler(BindingHandler handler, string sourceParameterName, ITypeSymbol dataType, ITypeSymbol? rootType, Compilation? compilation)
	{
		if (compilation == null)
			return false;

		var chain = GetHandlerChain(handler, sourceParameterName);
		if (chain.Count == 0)
			return false;

		var rootIdentifier = chain[0];
		if (MemberResolver.HasMember(dataType, GetIdentifierValue(rootIdentifier), includeMethods: false, compilation))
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

		foreach (var segment in handler.ParentExpression.Substring(sourcePrefix.Length).Split('.'))
			chain.Add(segment.TrimEnd('?'));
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
	private static (string Expression, HashSet<int>? StaticInvocationReceivers) TransformRootIdentifiers(
		string expression, string sourceParameterName, ITypeSymbol dataType, HashSet<string> capturedIdentifiers,
		string? bindingContextReceiver, Compilation? compilation, ITypeSymbol? rootType, bool resolveMixedOverloads = true)
	{
		// Parse as an expression and walk the syntax tree
		var tree = CSharpSyntaxTree.ParseText(expression, new CSharpParseOptions(kind: SourceCodeKind.Script));
		var root = tree.GetRoot();

		// Find all root identifiers that are directly on the DataType
		var identifiersToTransform = new List<(int start, int length, string replacement)>();
		var interpolationsToParenthesize = new HashSet<TextSpan>();
		HashSet<int>? staticInvocationReceivers = null;

		foreach (var node in root.DescendantNodes())
		{
			if (node is IdentifierNameSyntax identifier)
			{
				var identifierText = identifier.Identifier.Text;
				var identifierName = identifier.Identifier.ValueText;

				// Skip if it's a captured variable
				if (identifierText == bindingContextReceiver || identifierName.StartsWith("__capture_", StringComparison.Ordinal))
					continue;

				if (!IsUnqualifiedIdentifier(identifier))
					continue;

				// Skip if it's part of this.X (already handled as capture)
				if (capturedIdentifiers.Contains(identifierName))
					continue;

				// "Color Color": Size.Large can access the type even if Size is also a DataType member.
				if (identifier.Parent is MemberAccessExpressionSyntax typeAccess && typeAccess.Expression == identifier)
				{
					var accessedType = GetTypeAccessedThroughSameNamedMember(dataType, identifierName, typeAccess.Name.Identifier.Text);
					if (accessedType == null && resolveMixedOverloads && compilation is CSharpCompilation csharpCompilation
						&& typeAccess.Parent is InvocationExpressionSyntax call && call.Expression == typeAccess)
					{
						accessedType = ResolveMixedStaticOverload(call, typeAccess.Name.Identifier.ValueText, identifierName,
							sourceParameterName, dataType, capturedIdentifiers, csharpCompilation, rootType);
						if (accessedType != null)
							(staticInvocationReceivers ??= new()).Add(identifier.SpanStart);
					}

					if (accessedType != null)
					{
						identifiersToTransform.Add((identifier.SpanStart, identifier.Span.Length, accessedType.ToFQDisplayString()));
						// The ':' of "global::" would end an interpolation hole's expression; parenthesize the hole.
						if (identifier.FirstAncestorOrSelf<InterpolationSyntax>() is InterpolationSyntax interpolation)
							interpolationsToParenthesize.Add(interpolation.Expression.Span);
						continue;
					}
				}

				// Check if this is a root-level invocation (not already prefixed)
				// e.g., GetDisplayName() should become __source.GetDisplayName()
				if (identifier.Parent is InvocationExpressionSyntax invocation && invocation.Expression == identifier)
				{
					// This is a standalone method call - check if method exists on DataType
					if (MemberResolver.HasMember(dataType, identifierName, includeMethods: true, compilation))
					{
						identifiersToTransform.Add((identifier.SpanStart, identifier.Span.Length, $"{sourceParameterName}.{identifierText}"));
					}
					continue;
				}

				// Check if this identifier exists on the DataType
				if (MemberResolver.HasMember(dataType, identifierName, includeMethods: true, compilation))
				{
					identifiersToTransform.Add((identifier.SpanStart, identifier.Span.Length, $"{sourceParameterName}.{identifierText}"));
				}
			}
		}

		foreach (var span in interpolationsToParenthesize)
		{
			identifiersToTransform.Add((span.Start, 0, "("));
			identifiersToTransform.Add((span.End, 0, ")"));
		}

		// Apply transformations in reverse order to preserve positions; at the same position, apply a
		// replacement before an insertion so "(" ends up in front of the replaced identifier.
		var result = expression;
		foreach (var (start, length, replacement) in identifiersToTransform.OrderByDescending(t => t.start).ThenByDescending(t => t.length))
		{
			result = result.Substring(0, start) + replacement + result.Substring(start + length);
		}

		return (result, staticInvocationReceivers);
	}

	/// <summary>
	/// Implements the C# "Color Color" rule: when <paramref name="name"/> is a DataType property or field whose type
	/// is also named <paramref name="name"/>, and <paramref name="memberName"/> is a static member or nested type of
	/// that type (e.g. Size.Large), returns the type so the access binds to it rather than to the instance.
	/// </summary>
	private static ITypeSymbol? GetTypeAccessedThroughSameNamedMember(ITypeSymbol dataType, string name, string memberName)
	{
		var memberType = GetInstanceMemberType(dataType, name);
		if (memberType == null || memberType.Name != name || memberType.TypeKind == TypeKind.Error)
			return null;

		for (var candidate = memberType; candidate != null; candidate = candidate.BaseType)
		{
			var accessed = candidate.GetMembers(memberName);
			if (!accessed.IsEmpty)
				return accessed.All(m => m.IsStatic || m is ITypeSymbol) ? memberType : null;
		}

		return null;
	}

	private static ITypeSymbol? ResolveMixedStaticOverload(InvocationExpressionSyntax call, string methodName, string receiverName,
		string sourceParameterName, ITypeSymbol dataType, HashSet<string> capturedIdentifiers, CSharpCompilation compilation, ITypeSymbol? rootType)
	{
		var type = GetInstanceMemberType(dataType, receiverName);
		if (type == null || type.Name != receiverName || type.TypeKind == TypeKind.Error)
			return null;

		var members = type.GetMembers(methodName);
		for (var current = type.BaseType; members.IsEmpty && current != null; current = current.BaseType)
			members = current.GetMembers(methodName);
		if (!members.Any(m => m is IMethodSymbol { IsStatic: true }) || !members.Any(m => m is IMethodSymbol { IsStatic: false }))
			return null;

		var (rewrittenCall, _) = TransformRootIdentifiers(call.ToString(), sourceParameterName, dataType,
			capturedIdentifiers, bindingContextReceiver: null, compilation, rootType, resolveMixedOverloads: false);
		var prefix = sourceParameterName + ".";
		if (!rewrittenCall.StartsWith(prefix, StringComparison.Ordinal))
			return null;

		// Give Roslyn a value and a type with the same name so it can select the actual overload.
		var containingNamespace = MemberResolver.GetContainingNamespace(rootType);
		var probeNamespace = string.IsNullOrEmpty(containingNamespace) ? "__MauiXamlOverloadProbe" : containingNamespace + ".__MauiXamlOverloadProbe";
		var probe = CSharpSyntaxTree.ParseText($$"""
			namespace {{probeNamespace}}
			{
				using {{receiverName}} = {{type.ToFQDisplayString()}};
				static class Probe
				{
					static void Bind({{dataType.ToFQDisplayString()}} {{sourceParameterName}}, {{receiverName}} {{receiverName}})
					{
						{{rewrittenCall.Substring(prefix.Length)}};
					}
				}
			}
			""", compilation.SyntaxTrees.FirstOrDefault()?.Options as CSharpParseOptions);

		var probeCall = probe.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>().FirstOrDefault();
		if (probeCall == null)
			return null;

		var model = compilation.AddSyntaxTrees(probe).GetSemanticModel(probe);
		return model.GetSymbolInfo(probeCall).Symbol is IMethodSymbol { IsStatic: true }
			&& !model.GetDiagnostics(probeCall.Span).Any(d => d.Severity == DiagnosticSeverity.Error)
			? type : null;
	}

	private static ITypeSymbol? GetInstanceMemberType(ITypeSymbol type, string name)
	{
		for (var current = type; current != null; current = current.BaseType)
		{
			if (GetDeclaredInstanceMemberType(current) is { } declared)
				return declared;
		}

		if (type.TypeKind == TypeKind.Interface)
		{
			foreach (var inherited in type.AllInterfaces)
			{
				if (GetDeclaredInstanceMemberType(inherited) is { } declared)
					return declared;
			}
		}

		return null;

		ITypeSymbol? GetDeclaredInstanceMemberType(ITypeSymbol declaringType)
		{
			foreach (var member in declaringType.GetMembers(name))
			{
				if (member is IPropertySymbol { IsStatic: false } property)
					return property.Type;
				if (member is IFieldSymbol { IsStatic: false } field)
					return field.Type;
			}
			return null;
		}
	}

	/// <summary>
	/// Extracts all property access handlers from an expression.
	/// </summary>
	/// <param name="expression">The C# expression (e.g., "User.Address.City")</param>
	/// <param name="sourceParameterName">The lambda parameter name (e.g., "__source")</param>
	/// <param name="dataType">The source type used to identify equivalent subscription paths.</param>
	/// <param name="staticInvocationReceivers">Positions of receivers resolved to static method calls.</param>
	/// <returns>List of handlers for INPC subscription</returns>
	public static List<BindingHandler> ExtractHandlers(string expression, string sourceParameterName = "__source", ITypeSymbol? dataType = null,
		HashSet<int>? staticInvocationReceivers = null)
	{
		var handlers = new List<BindingHandler>();

		if (string.IsNullOrWhiteSpace(expression))
			return handlers;

		// Parse as an expression
		var tree = CSharpSyntaxTree.ParseText(expression, new CSharpParseOptions(kind: SourceCodeKind.Script));
		var root = tree.GetRoot();

		// Find all member access expressions (including null-conditional `?.X` member bindings)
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
			var chain = BuildPropertyChain(memberAccess, staticInvocationReceivers);
			if (chain.Count > 0)
			{
				AddHandlersForChain(handlers, chain, sourceParameterName);
			}
		}

		// Handle bare identifiers (e.g., just "Name") that are not part of a member access or alias qualifier
		foreach (var identifier in identifiers)
		{
			// Skip if this identifier is part of a member access, a null-conditional member binding (`?.Name`), or a global:: alias
			if (identifier.Parent is MemberAccessExpressionSyntax || identifier.Parent is MemberBindingExpressionSyntax || identifier.Parent is AliasQualifiedNameSyntax)
				continue;

			// Skip if this identifier is the method name in an invocation
			// e.g., GetDisplayName in "GetDisplayName()" - parent chain: IdentifierName -> InvocationExpression
			if (identifier.Parent is InvocationExpressionSyntax)
				continue;

			// This is a standalone identifier - add handler for it
			handlers.Add(new BindingHandler(sourceParameterName, identifier.Identifier.ValueText));
		}

		// If no handlers were found but expression is non-empty, add a "." handler
		// This handles cases like method calls: {.GetDisplayName()} should subscribe to BindingContext
		if (handlers.Count == 0 && !string.IsNullOrWhiteSpace(expression))
		{
			handlers.Add(new BindingHandler(sourceParameterName, "."));
		}

		// Deduplicate handlers (same parent + property)
		return DeduplicateHandlers(handlers, sourceParameterName, dataType);
	}

	/// <summary>
	/// Returns the body of the part getter lambda emitted for a handler.
	/// TypedBinding stops subscribing at the first part that evaluates to null, and skips parts that
	/// aren't INotifyPropertyChanged. Members reached through `?.` are expected to be null, and a null
	/// part on one path (e.g. A in "A?.Name ?? B?.Name") must not prevent subscribing to another path.
	/// So nested parts are read null-safely, and a null intermediate yields a non-null object that
	/// doesn't implement INotifyPropertyChanged, which TypedBinding skips instead of stopping.
	/// Use a `{ }` pattern for a `?.` receiver to unwrap Nullable&lt;T&gt; as C# does. For an ordinary
	/// `.` receiver, `is var` preserves the declared type for accesses such as explicit `.Value`.
	/// e.g. "__source.A.B" becomes
	/// "__source.A is var __p0 &amp;&amp; (object?)__p0 != null &amp;&amp; __p0!.B is var __p1 &amp;&amp; (object?)__p1 != null ? __p1! : (object)\"\"".
	/// </summary>
	public static string GetHandlerPartGetterBody(BindingHandler handler, string sourceParameterName = "__source")
	{
		var parent = handler.ParentExpression;
		if (!parent.StartsWith(sourceParameterName + ".", StringComparison.Ordinal))
			return parent;

		var members = parent.Substring(sourceParameterName.Length + 1).Split('.');
		var sb = new StringBuilder();
		var current = sourceParameterName;
		for (var i = 0; i < members.Length; i++)
		{
			if (i > 0)
				sb.Append(" && ");
			var member = members[i];
			var isConditionalReceiver = member.EndsWith("?", StringComparison.Ordinal);
			sb.Append(current).Append(i > 0 ? "!." : ".")
				.Append(member, 0, isConditionalReceiver ? member.Length - 1 : member.Length)
				.Append(isConditionalReceiver ? " is { } __p" : " is var __p").Append(i);
			current = "__p" + i;
			if (!isConditionalReceiver)
				sb.Append(" && (object?)").Append(current).Append(" != null");
		}
		sb.Append(" ? ").Append(current).Append("! : (object)\"\"");
		return sb.ToString();
	}

	private static string GetHandlerKey(BindingHandler handler, string sourceParameterName, ITypeSymbol? dataType)
	{
		var prefix = sourceParameterName + ".";
		if (dataType == null || handler.ParentExpression.IndexOf('?') < 0
			|| !handler.ParentExpression.StartsWith(prefix, StringComparison.Ordinal))
			return handler.ParentExpression + "|" + handler.PropertyName;

		var key = new StringBuilder(sourceParameterName);
		ITypeSymbol? currentType = dataType;
		foreach (var segment in handler.ParentExpression.Substring(prefix.Length).Split('.'))
		{
			var name = segment.TrimEnd('?');
			currentType = currentType?.GetAllMembers(name, context: null).FirstOrDefault() switch
			{
				IPropertySymbol property => property.Type,
				IFieldSymbol field => field.Type,
				_ => null
			};
			key.Append('.').Append(name);
			if (segment.EndsWith("?", StringComparison.Ordinal))
			{
				// Only reference receivers have equivalent ordinary and conditional accesses.
				if (currentType?.IsReferenceType != true)
					key.Append('?');
				if (currentType is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
					currentType = nullable.TypeArguments[0];
			}
		}
		return key.Append('|').Append(handler.PropertyName).ToString();
	}

	/// <summary>
	/// Recursively collects all MemberAccessExpressionSyntax, MemberBindingExpressionSyntax and IdentifierNameSyntax nodes.
	/// </summary>
	private static void CollectExpressions(SyntaxNode node, List<ExpressionSyntax> memberAccesses, List<IdentifierNameSyntax> identifiers)
	{
		if (node is MemberAccessExpressionSyntax or MemberBindingExpressionSyntax)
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
	/// Builds a property chain from a member access or null-conditional member binding expression.
	/// Returns the chain from root to leaf, preserving the access operator before each member.
	/// </summary>
	private static List<(string Name, bool IsConditional)> BuildPropertyChain(ExpressionSyntax memberAccess, HashSet<int>? staticInvocationReceivers)
	{
		var chain = new List<(string Name, bool IsConditional)>();
		ExpressionSyntax? current = memberAccess;

		while (true)
		{
			if (current is MemberAccessExpressionSyntax ma)
			{
				// Only include if accessing a simple name (property/field)
				if (ma.Name is SimpleNameSyntax simpleName)
				{
					chain.Insert(0, (simpleName.Identifier.Text, false));
				}
				current = ma.Expression;
			}
			else if (current is MemberBindingExpressionSyntax mb)
			{
				chain.Insert(0, (mb.Name.Identifier.Text, true));
				current = GetMemberBindingTarget(mb);
			}
			else
			{
				break;
			}
		}

		// The root should be an identifier (the first property after the source) or global::Namespace root
		if (current is IdentifierNameSyntax rootIdentifier)
		{
			if (staticInvocationReceivers?.Contains(rootIdentifier.SpanStart) == true)
				return [];
			chain.Insert(0, (rootIdentifier.Identifier.Text, false));
		}
		else if (current is AliasQualifiedNameSyntax aliasQualified)
		{
			chain.Insert(0, (aliasQualified.ToString(), false));
		}
		else if (current is ThisExpressionSyntax)
		{
			chain.Clear();
		}

		return chain;
	}

	/// <summary>
	/// Returns the expression a null-conditional member binding (`?.Name`) is applied to,
	/// i.e. the Expression of the closest enclosing ConditionalAccessExpression whose WhenNotNull contains it.
	/// For "A?.B?.C", `.C` binds to `.B`, and `.B` binds to `A`.
	/// </summary>
	private static ExpressionSyntax? GetMemberBindingTarget(MemberBindingExpressionSyntax memberBinding)
	{
		SyntaxNode child = memberBinding;
		for (var parent = memberBinding.Parent; parent is not null; child = parent, parent = parent.Parent)
		{
			if (parent is ConditionalAccessExpressionSyntax conditionalAccess && conditionalAccess.WhenNotNull == child)
				return conditionalAccess.Expression;
		}
		return null;
	}

	/// <summary>
	/// Adds handlers for each level of a property chain.
	/// </summary>
	private static void AddHandlersForChain(List<BindingHandler> handlers, List<(string Name, bool IsConditional)> chain, string sourceParameterName)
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
			var (propertyName, isConditional) = chain[i];
			handlers.Add(new BindingHandler(parentPath, GetIdentifierValue(propertyName)));

			// Build up the parent path for the next level
			parentPath += (isConditional && i > 0 ? "?." : ".") + propertyName;
		}
	}

	/// <summary>
	/// Removes duplicate subscriptions while preserving the first handler's getter semantics.
	/// </summary>
	private static List<BindingHandler> DeduplicateHandlers(List<BindingHandler> handlers, string sourceParameterName, ITypeSymbol? dataType)
	{
		var seen = new HashSet<string>();
		var result = new List<BindingHandler>();

		foreach (var handler in handlers)
		{
			if (seen.Add(GetHandlerKey(handler, sourceParameterName, dataType)))
			{
				result.Add(handler);
			}
		}

		return result;
	}
}
