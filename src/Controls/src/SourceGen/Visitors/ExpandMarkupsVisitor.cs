using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls.SourceGen;

internal sealed record ParentContextSource(bool HasArguments);

class ExpandMarkupsVisitor(SourceGenContext context) : IXamlNodeVisitor
{
	record XmlLineInfoProvider(IXmlLineInfo XmlLineInfo) : IXmlLineInfoProvider
	{
	}

	internal record SGContextProvider(SourceGenContext Context)
	{
	}

	public static readonly IList<XmlName> Skips =
	[
		XmlName.xKey,
		XmlName.xTypeArguments,
		XmlName.xFactoryMethod,
		XmlName.xName,
	];

	SourceGenContext Context { get; } = context;
	public TreeVisitingMode VisitingMode => TreeVisitingMode.BottomUp;
	public bool StopOnDataTemplate => false;
	public bool StopOnResourceDictionary => false;
	public bool VisitNodeOnDataTemplate => true;
	public bool StopOnStyle => false;
	public bool SkipChildren(INode node, INode parentNode) => false;
	public bool IsResourceDictionary(ElementNode node) => node.IsResourceDictionary(Context);
	public bool IsStyle(ElementNode node) => node.IsStyle(Context);

	public void Visit(ValueNode node, INode parentNode)
	{
		// Skip escaped values (e.g., Text="{}{Foo}" - the {} prefix means "treat as literal")
		if (node.IsEscaped)
			return;

		// Handle C# expressions in element content (e.g., CDATA or plain text)
		// Example: <Label.IsVisible><![CDATA[{A && B}]]></Label.IsVisible>
		if (node.Value is not string valueString)
			return;

		var trimmed = valueString.Trim();
		if (trimmed.Length < 3 || trimmed[0] != '{' || trimmed[trimmed.Length - 1] != '}')
			return;

		// Check if this is in a property context
		if (!node.TryGetPropertyName(parentNode, out var propertyName))
			return;
		if (Skips.Contains(propertyName))
			return;

		// A trailing ", BindBack=Method" clause is not part of the C# expression
		string? bindBack = null;
		if (CSharpExpressionHelpers.TrySplitBindBack(trimmed, out var withoutBindBack, out var splitBindBack)
			&& CSharpExpressionHelpers.IsExpression(withoutBindBack, name => TryResolveMarkupExtensionType(name, node.NamespaceResolver)))
		{
			trimmed = withoutBindBack;
			bindBack = splitBindBack;
		}

		// Check if it's a C# expression
		if (CSharpExpressionHelpers.IsExpression(trimmed, name => TryResolveMarkupExtensionType(name, node.NamespaceResolver)))
		{
			// Async lambda event handlers are not supported
			if (CSharpExpressionHelpers.IsAsyncLambdaEventHandler(trimmed))
			{
				var location = LocationHelpers.LocationCreate(Context.ProjectItem.RelativePath!, node, trimmed);
				Context.ReportDiagnostic(Diagnostic.Create(Descriptors.AsyncLambdaNotSupported, location));
				return;
			}

			// Extract expression code - single quotes are always transformed to double quotes
			var expressionCode = CSharpExpressionHelpers.GetExpressionCode(trimmed);
			ResolveExpressionContext(parentNode, out var thisType, out var dataType);
			// Resolve xmlns prefixes (e.g., local:Helper → fully qualified) before ABP syntax (e.g., target.(Grid.Row) → Grid.GetRow(target)).
			expressionCode = CSharpExpressionHelpers.ResolveXmlnsPrefixes(expressionCode, node.NamespaceResolver, Context, dataType, thisType);
			if (ReportStandaloneAttachedProperty(node, expressionCode))
				return;
			expressionCode = CSharpExpressionHelpers.TransformAttachedProperties(expressionCode);
			node.Value = new Expression(expressionCode, bindBack);
		}
	}

	public void Visit(MarkupNode markupnode, INode parentNode)
	{
		if (!markupnode.TryGetPropertyName(parentNode, out var propertyName))
			return;
		if (Skips.Contains(propertyName))
			return;
		if (parentNode is not ElementNode parentElement || parentElement.SkipProperties.Contains(propertyName))
			return;

		var markupString = markupnode.MarkupString;
		INode? node = null;

		// Get thisType and dataType for ambiguity checking and expression scope resolution
		ResolveExpressionContext(parentElement, out var thisType, out var dataType);

		// Check if this is a C# expression (consolidates all detection logic)
		var classification = CSharpExpressionHelpers.ClassifyExpression(
			markupString,
			name => TryResolveMarkupExtensionType(name, markupnode.NamespaceResolver),
			name => CanResolveAsProperty(name, thisType, dataType));

		// In element form this can also be a C# identifier, including a globally imported static member.
		var isParentContextSource = Context.ProjectItem.EnablePreviewFeatures
			&& propertyName.LocalName == "Source"
			&& CSharpExpressionHelpers.IsBareIdentifier(markupString)
			&& CSharpExpressionHelpers.ParseBareIdentifier(markupString) is (null, "ParentContext")
			&& markupnode.NamespaceResolver.LookupNamespace("") is XamlParser.MauiUri or XamlParser.MauiGlobalUri
			&& parentElement.XmlType.TryResolveTypeSymbol(null, Context.Compilation, Context.XmlnsCache, Context.TypeCache, out var parentType)
			&& SymbolEqualityComparer.Default.Equals(parentType, Context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.BindingExtension"))
			&& !TryResolveMarkupExtensionType("ParentContext", markupnode.NamespaceResolver)
			&& (thisType is null || !MemberResolver.HasMember(thisType, "ParentContext", includeMethods: false, Context.Compilation));

		// A trailing ", BindBack=Method" clause is not part of the C# expression
		string? bindBack = null;
		if (CSharpExpressionHelpers.TrySplitBindBack(markupString, out var withoutBindBack, out var splitBindBack))
		{
			var bindBackClassification = CSharpExpressionHelpers.ClassifyExpression(
				withoutBindBack,
				name => TryResolveMarkupExtensionType(name, markupnode.NamespaceResolver),
				name => CanResolveAsProperty(name, thisType, dataType));
			if (bindBackClassification.IsExpression)
			{
				classification = bindBackClassification;
				markupString = withoutBindBack;
				bindBack = splitBindBack;
			}
		}

		// Report ambiguity warning if both markup extension and property exist
		if (classification.IsAmbiguous && classification.Name != null)
		{
			var location = LocationHelpers.LocationCreate(Context.ProjectItem.RelativePath!, markupnode, markupString);
			Context.ReportDiagnostic(Diagnostic.Create(
				Descriptors.AmbiguousExpressionOrMarkup,
				location,
				classification.Name));
		}

		if (classification.IsExpression && !isParentContextSource)
		{
			// Async lambda event handlers are not supported
			if (CSharpExpressionHelpers.IsAsyncLambdaEventHandler(markupString))
			{
				var location = LocationHelpers.LocationCreate(Context.ProjectItem.RelativePath!, markupnode, markupString);
				Context.ReportDiagnostic(Diagnostic.Create(Descriptors.AsyncLambdaNotSupported, location));
				return;
			}
			else
			{
				// Extract expression code - single quotes are always transformed to double quotes
				var expressionCode = CSharpExpressionHelpers.GetExpressionCode(markupString);
				// Resolve xmlns prefixes before ABP syntax so prefixed ABPs become fully qualified type names.
				expressionCode = CSharpExpressionHelpers.ResolveXmlnsPrefixes(expressionCode, markupnode.NamespaceResolver, Context, dataType, thisType);
				if (ReportStandaloneAttachedProperty(markupnode, expressionCode))
					return;
				expressionCode = CSharpExpressionHelpers.TransformAttachedProperties(expressionCode);
				node = new ValueNode(new Expression(expressionCode, bindBack), markupnode.NamespaceResolver, markupnode.LineNumber, markupnode.LinePosition);
			}
		}

		// If not an expression, parse as markup extension
		node ??= ParseExpression(ref markupString, markupnode.NamespaceResolver, markupnode, markupnode, parentNode);

		// x:DataType only accepts {x:Type} or {x:Null}; like the runtime inflator, leave any other markup unexpanded so it is never instantiated
		if (propertyName == XmlName.xDataType && node is ElementNode
			&& !node.RepresentsType(XamlParser.X2009Uri, "TypeExtension")
			&& !node.RepresentsType(XamlParser.X2009Uri, "NullExtension"))
			return;

		if (node != null)
		{
			parentElement.Properties[propertyName] = node;
			node.Parent = parentNode;
		}
	}

	void ResolveExpressionContext(INode parentNode, out ITypeSymbol? thisType, out ITypeSymbol? dataType)
	{
		thisType = Context.RootType;
		dataType = null;

		var elementNode = parentNode as ElementNode ?? (parentNode as ListNode)?.Parent as ElementNode;
		if (elementNode == null)
			return;

		if (thisType == null)
		{
			var rootElement = GetRootElement(elementNode);
			if (rootElement?.XmlType.TryResolveTypeSymbol(null, Context.Compilation, Context.XmlnsCache, Context.TypeCache, out var resolvedThisType) == true)
				thisType = resolvedThisType;
		}

		XDataTypeResolver.TryGetXDataType(elementNode, Context, out dataType);
	}

	/// <summary>
	/// Checks if a bare identifier can be resolved as a property on thisType or dataType.
	/// </summary>
	bool CanResolveAsProperty(string name, ITypeSymbol? thisType, ITypeSymbol? dataType)
	{
		if (thisType != null && MemberResolver.HasMember(thisType, name, includeMethods: false, Context.Compilation))
			return true;
		if (dataType != null && MemberResolver.HasMember(dataType, name, includeMethods: false, Context.Compilation))
			return true;
		return false;
	}

	/// <summary>
	/// Gets the root element (page/view) from an element node.
	/// </summary>
	static ElementNode? GetRootElement(ElementNode node)
	{
		ElementNode current = node;
		while (true)
		{
			var parent = current.Parent;
			if (parent is null)
				return current;
			if (parent is ElementNode parentElement)
				current = parentElement;
			else if (parent is ListNode listNode && listNode.Parent is ElementNode listParent)
				current = listParent;
			else
				return current;
		}
	}

	bool ReportStandaloneAttachedProperty(IXmlLineInfo lineInfo, string expressionCode)
	{
		if (!CSharpExpressionHelpers.TryGetStandaloneAttachedProperty(expressionCode, Context.Compilation, out var attachedProperty))
			return false;

		var location = LocationHelpers.LocationCreate(Context.ProjectItem.RelativePath!, lineInfo, attachedProperty);
		Context.ReportDiagnostic(Diagnostic.Create(
			Descriptors.MemberResolution,
			location,
			$"Standalone attached property expression '{attachedProperty}' is not supported. Use a target such as 'this.{attachedProperty}' or 'element.{attachedProperty}'."));
		return true;
	}

	bool TryResolveMarkupExtensionType(string name, IXmlNamespaceResolver nsResolver)
		=> TryResolveMarkupExtensionType(name, nsResolver, Context);

	internal static bool TryResolveMarkupExtensionType(string name, IXmlNamespaceResolver nsResolver, SourceGenContext context)
	{
		// Try to resolve FooExtension first, then Foo
		var namespaceUri = nsResolver.LookupNamespace("") ?? "";

		var xmlTypeExt = new XmlType(namespaceUri, name + "Extension", null);
		if (xmlTypeExt.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out _))
			return true;

		var xmlType = new XmlType(namespaceUri, name, null);
		if (xmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out _))
			return true;

		return false;
	}

	public void Visit(ElementNode node, INode parentNode)
	{
	}

	public void Visit(RootNode node, INode parentNode)
	{
	}

	public void Visit(ListNode node, INode parentNode)
	{
	}

	internal INode? ParseExpression(ref string expression, IXmlNamespaceResolver nsResolver, IXmlLineInfo xmlLineInfo, INode node, INode parentNode)
	{
		// Capture the original expression so diagnostics point at the full markup, even after `expression` is consumed below.
		var originalExpression = expression;

		if (expression.StartsWith("{}", StringComparison.Ordinal))
			return new ValueNode(expression.Substring(2), null, xmlLineInfo?.LineNumber ?? -1, xmlLineInfo?.LinePosition ?? -1);

		if (expression.Length == 0 || expression[expression.Length - 1] != '}')
		{
			Context.ReportDiagnostic(Diagnostic.Create(Descriptors.ExpressionNotClosed, CreateExpressionLocation(xmlLineInfo, originalExpression)));
			return null;
		}

		if (!MarkupExpressionParser.MatchMarkup(out var match, expression, out var len))
		{
			Context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, CreateExpressionLocation(xmlLineInfo, originalExpression)));
			return null;
		}

		expression = expression.Substring(len).TrimStart();
		if (expression.Length == 0)
		{
			Context.ReportDiagnostic(Diagnostic.Create(Descriptors.ExpressionNotClosed, CreateExpressionLocation(xmlLineInfo, originalExpression)));
			return null;
		}
		var serviceProvider = new XamlServiceProvider(node, Context);
		serviceProvider.Add(typeof(IXmlNamespaceResolver), nsResolver);
		serviceProvider.Add(typeof(SGContextProvider), new SGContextProvider(Context));
		if (xmlLineInfo != null)
			serviceProvider.Add(typeof(IXmlLineInfoProvider), new XmlLineInfoProvider(xmlLineInfo));

		return new MarkupExpansionParser().Parse(match!, ref expression, serviceProvider);
	}

	// Builds a diagnostic location pointing at the offending expression using its line info,
	// instead of defaulting to the file root (1,1).
	Location? CreateExpressionLocation(IXmlLineInfo? xmlLineInfo, string text)
	{
		if (Context.ProjectItem.RelativePath is not string relativePath)
			return null;
		if (xmlLineInfo is null || !xmlLineInfo.HasLineInfo())
			return Location.Create(relativePath, new TextSpan(), new LinePositionSpan());
		return LocationHelpers.LocationCreate(relativePath, xmlLineInfo, text);
	}


	public class MarkupExpansionParser : MarkupExpressionParser, IExpressionParser<INode>
	{
		ElementNode? _node;
		static bool TryParseExplicitBindingPath(ref string remaining, bool first, out Property property)
		{
			property = default;
			var text = remaining.TrimStart();
			string? propertyName = null;
			if (text.StartsWith("Path", StringComparison.Ordinal))
			{
				var afterName = text.AsSpan(4).TrimStart();
				if (afterName.Length > 0 && afterName[0] == '=' && (afterName.Length == 1 || afterName[1] is not ('=' or '>')))
				{
					text = afterName.Slice(1).TrimStart().ToString();
					propertyName = "Path";
				}
			}
			if (propertyName is null && !first)
				return false;
			if (text.IndexOf("await", StringComparison.Ordinal) < 0)
				return false;

			// Commas in C# arguments belong to the expression, not to the markup.
			const string prefix = "async () => ";
			var normalized = CSharpExpressionHelpers.NormalizeBindingPathQuotes(text, out var offsets);
			var expression = (SyntaxFactory.ParseExpression(prefix + normalized, consumeFullText: false) as ParenthesizedLambdaExpressionSyntax)?.ExpressionBody;
			if (expression is null
				|| expression.ContainsDiagnostics
				|| (propertyName is null && expression is AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression, Left: IdentifierNameSyntax })
				|| !SetPropertyHelpers.HasBindingPathAwaitOperand(expression))
				return false;
			int end = expression.Span.End - prefix.Length;
			int originalEnd = end;
			// Quote normalization can change the length of the path, but must not change later arguments.
			if (offsets is not null)
				foreach (var (normalizedEnd, sourceEnd) in offsets)
				{
					if (normalizedEnd > end)
						break;
					originalEnd = end + sourceEnd - normalizedEnd;
				}
			var tail = text.Substring(originalEnd).TrimStart();
			if (tail.Length == 0 || tail[0] is not (',' or '}'))
				return false;
			property = new Property(tail[0] == '}', propertyName, expression.ToString(), null);
			remaining = tail.Substring(1);
			return true;
		}

		object IExpressionParser.Parse(string match, ref string remaining, IServiceProvider serviceProvider) => Parse(match, ref remaining, serviceProvider);

		public INode Parse(string match, ref string remaining, IServiceProvider serviceProvider)
		{
			if (serviceProvider.GetService(typeof(IXmlNamespaceResolver)) is not IXmlNamespaceResolver nsResolver)
				throw new ArgumentException();
			IXmlLineInfo? xmlLineInfo = null;
			if (serviceProvider.GetService(typeof(IXmlLineInfoProvider)) is IXmlLineInfoProvider xmlLineInfoProvider)
				xmlLineInfo = xmlLineInfoProvider.XmlLineInfo;
			var contextProvider = serviceProvider.GetService(typeof(SGContextProvider)) as SGContextProvider;

			var split = match.Split(':');
			if (split.Length > 2)
				throw new ArgumentException();

			var (prefix, name) = ParseName(match);

			var namespaceuri = nsResolver.LookupNamespace(prefix) ?? "";
			if (!string.IsNullOrEmpty(prefix) && string.IsNullOrEmpty(namespaceuri))
				throw new XamlParseException($"No xmlns declaration for prefix '{prefix}'.", xmlLineInfo);

			IList<XmlType>? typeArguments = null;
			var childnodes = new List<(XmlName, INode)>();
			var contentname = new XmlName(null, null);

			if (remaining.StartsWith("}", StringComparison.Ordinal))
			{
				remaining = remaining.Substring(1);
			}
			else
			{
				var isMauiBinding = name is "Binding" or "BindingExtension" or "TemplateBinding" or "TemplateBindingExtension"
					&& contextProvider is not null && IsMauiBindingExtension(namespaceuri, name, contextProvider.Context);
				Property parsed = new Property();
				do
				{
					try
					{
						parsed = isMauiBinding
							&& TryParseExplicitBindingPath(ref remaining, childnodes.Count == 0, out var explicitPath)
							? explicitPath : ParseProperty(serviceProvider, ref remaining);
					}

					catch (XamlParseException xpe)
					{
						if (contextProvider != null)
						{
							contextProvider.Context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, LocationHelpers.LocationCreate(contextProvider.Context.ProjectItem.RelativePath!, xmlLineInfo!, match), xpe.Message));
							return null!;
						}
						else
							throw;
					}
					XmlName childname;

					if (parsed.name == null)
					{
						childname = contentname;
					}
					else
					{
						var (propertyPrefix, propertyName) = ParseName(parsed.name);

						childname = XamlParser.ParsePropertyName(new XmlName(
							propertyPrefix == "" ? null : nsResolver.LookupNamespace(propertyPrefix),
							propertyName));

						if (childname.NamespaceURI == null && childname.LocalName == null)
							continue;
					}

					if (childname == XmlName.xTypeArguments)
					{
						typeArguments = parsed.value is ElementNode typeExtension
							? new[] { TypeArgumentsParser.ParseTypeExtension(typeExtension, xmlLineInfo) }
							: TypeArgumentsParser.ParseExpression(parsed.strValue, nsResolver, xmlLineInfo);
						childnodes.Add((childname, new ValueNode(typeArguments, nsResolver, xmlLineInfo?.LineNumber ?? -1, xmlLineInfo?.LinePosition ?? -1)));
					}
					else
					{
						var childnode = parsed.value as INode ?? new ValueNode(parsed.strValue, nsResolver, xmlLineInfo?.LineNumber ?? -1, xmlLineInfo?.LinePosition ?? -1);
						childnodes.Add((childname, childnode));
					}
				}
				while (!parsed.last);
			}


			// if (!(serviceProvider.GetService(typeof(IXamlTypeResolver)) is XamlTypeResolver typeResolver))
			// 	throw new NotSupportedException();

			var xmltype = new XmlType(namespaceuri, name + "Extension", typeArguments);

			if (!xmltype.TryResolveTypeSymbol(null, contextProvider!.Context.Compilation, contextProvider!.Context.XmlnsCache, contextProvider!.Context.TypeCache, out _))
			{
				xmltype = new XmlType(namespaceuri, name, typeArguments);
				if (name == "ParentContext"
					&& namespaceuri is XamlParser.MauiUri or XamlParser.MauiGlobalUri
					&& !xmltype.TryResolveTypeSymbol(null, contextProvider.Context.Compilation, contextProvider.Context.XmlnsCache, contextProvider.Context.TypeCache, out _))
				{
					return new ValueNode(new ParentContextSource(childnodes.Count > 0),
						nsResolver, xmlLineInfo?.LineNumber ?? -1, xmlLineInfo?.LinePosition ?? -1);
				}
			}

			if (xmltype == null)
				throw new NotSupportedException();


			_node = new ElementNode(xmltype, null, nsResolver, xmlLineInfo?.LineNumber ?? -1, xmlLineInfo?.LinePosition ?? -1);

			foreach (var (childname, childnode) in childnodes)
			{
				childnode.Parent = _node;

				if (childname == contentname)
				{
					//ContentProperty
					_node.CollectionItems.Add(childnode);
				}
				else
				{
					_node.Properties[childname] = childnode;
				}
			}

			return _node;
		}

		static bool IsMauiBindingExtension(string namespaceUri, string name, SourceGenContext context)
		{
			var xmlType = new XmlType(namespaceUri, name + "Extension", null);
			if (!xmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var type)
				&& !new XmlType(namespaceUri, name, null).TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out type))
				return false;

			return SymbolEqualityComparer.Default.Equals(type,
					context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.BindingExtension"))
				|| SymbolEqualityComparer.Default.Equals(type,
					context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.TemplateBindingExtension"));
		}
	}
}
