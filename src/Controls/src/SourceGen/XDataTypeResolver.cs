using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Microsoft.CodeAnalysis;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls.SourceGen;

/// <summary>
/// Helper to resolve x:DataType from XAML element tree.
/// Extracted from KnownMarkups.BindingMarkup for reuse in expression resolution.
/// </summary>
internal static class XDataTypeResolver
{
	/// <summary>
	/// Resolves and propagates x:DataType for the connected XAML tree.
	/// </summary>
	public static void Precompute(INode node, SourceGenContext context)
	{
		var root = node;
		while (root.Parent is not null)
			root = root.Parent;

		root.Accept(new PrecomputeVisitor(context), root.Parent);
	}

	/// <summary>
	/// Tries to get the precomputed x:DataType scope for an element.
	/// </summary>
	/// <param name="node">The element node to start from</param>
	/// <param name="context">The source generation context</param>
	/// <param name="dataTypeSymbol">The resolved type symbol if found</param>
	/// <returns>True if x:DataType was found and resolved</returns>
	public static bool TryGetXDataType(
		ElementNode node,
		SourceGenContext context,
		out ITypeSymbol? dataTypeSymbol,
		bool reportDiagnostics = false)
	{
		dataTypeSymbol = null;

		var scope = GetScope(node, context);

		if (reportDiagnostics
			&& (scope.CrossedTemplateBoundary || scope.Kind == XDataTypeScopeKind.Unresolved))
		{
			var location = LocationHelpers.LocationCreate(context.ProjectItem.RelativePath!, node, "x:DataType");
			if (scope.CrossedTemplateBoundary)
				context.ReportDiagnostic(Diagnostic.Create(Descriptors.BindingWithXDataTypeFromOuterScope, location));

			if (scope.Kind == XDataTypeScopeKind.Unresolved)
			{
				switch (scope.Error)
				{
					case XDataTypeResolutionError.TypeResolution:
						context.ReportDiagnostic(Diagnostic.Create(
							Descriptors.TypeResolution,
							location,
							scope.TypeName ?? scope.Declaration?.XmlType.Name ?? "x:DataType"));
						break;
					case XDataTypeResolutionError.Parse:
						context.ReportDiagnostic(Diagnostic.Create(
							Descriptors.XamlParserError,
							location,
							"Cannot parse x:DataType value"));
						break;
					case XDataTypeResolutionError.TypeExtension:
						context.ReportDiagnostic(Diagnostic.Create(
							Descriptors.XamlParserError,
							location,
							"Binding with x:DataType TypeExtension which cannot be resolved"));
						break;
					case XDataTypeResolutionError.Unsupported:
						context.ReportDiagnostic(Diagnostic.Create(
							Descriptors.XamlParserError,
							location,
							$"dataTypeNode is not a supported x:DataType value, got {scope.DeclarationValue} instead"));
						break;
				}
			}
		}

		if (scope.Kind != XDataTypeScopeKind.Resolved)
			return false;

		dataTypeSymbol = scope.Type;
		return dataTypeSymbol is not null;
	}

	/// <summary>
	/// Resolves an x:DataType property value node (ValueNode, MarkupNode, or TypeExtension ElementNode) to a type symbol.
	/// </summary>
	public static bool TryResolveXDataTypeNode(
		INode dataTypeNode,
		ElementNode scopeNode,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		SourceGenContext? context,
		out ITypeSymbol? dataTypeSymbol)
	{
		dataTypeSymbol = null;

		if (IsNullExtension(dataTypeNode))
			return false;

		// TypeExtension: check context cache first (when already created), otherwise parse before CreateValuesVisitor runs.
		if (dataTypeNode is ElementNode typeElement
			&& (typeElement.RepresentsType(XamlParser.X2009Uri, "TypeExtension")
				|| typeElement.RepresentsType(XamlParser.X2006Uri, "TypeExtension")
				|| typeElement.RepresentsType(XamlParser.X2009Uri, "Type")
				|| typeElement.RepresentsType(XamlParser.X2006Uri, "Type")))
		{
			var ctx = context;
			while (ctx is not null)
			{
				if (ctx.Types.TryGetValue(dataTypeNode, out dataTypeSymbol))
					return true;
				ctx = ctx.ParentContext;
			}

			XmlType? typeExtensionXmlType;
			try
			{
				typeExtensionXmlType = TypeArgumentsParser.ParseTypeExtension(typeElement, dataTypeNode as IXmlLineInfo);
			}
			catch (XamlParseException)
			{
				return false;
			}

			if (typeExtensionXmlType is not null
				&& typeExtensionXmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out INamedTypeSymbol? typeExtensionSymbol))
			{
				dataTypeSymbol = typeExtensionSymbol;
				return true;
			}

			return false;
		}

		// ValueNode with type name string or unexpanded MarkupNode (e.g., {x:Type local:MyViewModel}).
		string? dataTypeName = dataTypeNode switch
		{
			ValueNode valueNode => valueNode.Value as string,
			MarkupNode markupNode => markupNode.MarkupString,
			_ => null,
		};
		if (dataTypeName is null)
			return false;

		XmlType? dataType;
		try
		{
			dataType = TypeArgumentsParser.ParseSingle(dataTypeName, scopeNode.NamespaceResolver, dataTypeNode as IXmlLineInfo);
		}
		catch (XamlParseException)
		{
			return false;
		}

		if (dataType is null)
			return false;

		if (!dataType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out INamedTypeSymbol? symbol))
			return false;

		dataTypeSymbol = symbol;
		return true;
	}

	internal static XDataTypeScope GetScope(ElementNode node, SourceGenContext context)
	{
		if (!context.TryGetXDataTypeScope(node, out var scope))
		{
			scope = ComputeScope(node, context);
			context.XDataTypeScopes[node] = scope;
		}

		if (!node.Properties.ContainsKey(XmlName.xDataType) && IsBindingContextBinding(node))
		{
			if (DoesNotInheritDataType(node, context))
				return default;

			var target = GetParent(node);
			var outer = target is null ? null : GetParent(target);
			if (outer is null || !context.TryGetXDataTypeScope(outer, out scope))
				return default;
		}

		return scope;
	}

	static XDataTypeScope ComputeScope(ElementNode node, SourceGenContext context)
	{
		if (context.TryGetXDataTypeScope(node, out var scope))
			return scope;

		if (node.Properties.TryGetValue(XmlName.xDataType, out var dataTypeNode))
			return ResolveDataTypeNode(dataTypeNode, node, context);

		var parent = GetParent(node);
		if (parent is null)
		{
			return default;
		}

		var parentScope = GetOrComputeScope(parent, context);
		if (parentScope.Kind == XDataTypeScopeKind.None
			|| DoesNotInheritDataType(node, context))
		{
			return default;
		}

		var isDataTemplate = node.RepresentsType(XamlParser.MauiUri, "DataTemplate");
		if (isDataTemplate
			&& DataTemplateDataTypeInference.TryInfer(node, parent, parentScope, context, out var inferredType))
		{
			return new(
				XDataTypeScopeKind.Resolved,
				inferredType,
				Declaration: node,
				DeclarationValue: null,
				TypeName: inferredType!.ToFQDisplayString(),
				XDataTypeResolutionError.None,
				CrossedTemplateBoundary: false,
				IsInferred: true);
		}

		return parentScope with
		{
			CrossedTemplateBoundary = parentScope.CrossedTemplateBoundary || isDataTemplate,
		};
	}

	static XDataTypeScope GetOrComputeScope(ElementNode node, SourceGenContext context)
	{
		if (!context.TryGetXDataTypeScope(node, out var scope))
		{
			scope = ComputeScope(node, context);
			context.XDataTypeScopes[node] = scope;
		}

		return scope;
	}

	static XDataTypeScope ResolveDataTypeNode(INode dataTypeNode, ElementNode owner, SourceGenContext context)
	{
		if (IsNullExtension(dataTypeNode))
		{
			return new(
				XDataTypeScopeKind.ExplicitNull,
				Type: null,
				Declaration: owner,
				DeclarationValue: dataTypeNode,
				TypeName: null,
				Error: XDataTypeResolutionError.None,
				CrossedTemplateBoundary: false);
		}

		var typeName = GetTypeName(dataTypeNode);
		if (TryResolveXDataTypeNode(
			dataTypeNode,
			owner,
			context.Compilation,
			context.XmlnsCache,
			context.TypeCache,
			context,
			out var type))
		{
			return new(
				XDataTypeScopeKind.Resolved,
				type,
				owner,
				dataTypeNode,
				typeName,
				XDataTypeResolutionError.None,
				CrossedTemplateBoundary: false);
		}

		var error = IsTypeExtension(dataTypeNode)
			? XDataTypeResolutionError.TypeExtension
			: XDataTypeResolutionError.TypeResolution;
		if (dataTypeNode is not ValueNode && dataTypeNode is not MarkupNode && dataTypeNode is not ElementNode)
		{
			error = XDataTypeResolutionError.Unsupported;
		}
		else
		{
			try
			{
				switch (dataTypeNode)
				{
					case ElementNode typeElement when IsTypeExtension(typeElement):
						TypeArgumentsParser.ParseTypeExtension(typeElement, dataTypeNode as IXmlLineInfo);
						break;
					case ValueNode { Value: string value }:
						TypeArgumentsParser.ParseSingle(value, owner.NamespaceResolver, dataTypeNode as IXmlLineInfo);
						break;
					case MarkupNode markup:
						TypeArgumentsParser.ParseSingle(markup.MarkupString, owner.NamespaceResolver, dataTypeNode as IXmlLineInfo);
						break;
					default:
						error = XDataTypeResolutionError.Unsupported;
						break;
				}
			}
			catch (XamlParseException)
			{
				error = XDataTypeResolutionError.Parse;
			}
		}

		return new(
			XDataTypeScopeKind.Unresolved,
			Type: null,
			Declaration: owner,
			DeclarationValue: dataTypeNode,
			TypeName: typeName,
			Error: error,
			CrossedTemplateBoundary: false);
	}

	private static bool IsBindingContextBinding(ElementNode elementNode)
	{
		return GetParent(elementNode) is ElementNode parentNode
			&& elementNode.TryGetPropertyName(parentNode, out var propertyName)
			&& propertyName.NamespaceURI == ""
			&& propertyName.LocalName == "BindingContext";
	}

	private static bool DoesNotInheritDataType(ElementNode node, SourceGenContext context)
	{
		return GetParent(node) is ElementNode parentNode
			&& parentNode.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out INamedTypeSymbol? parentTypeSymbol)
			&& parentTypeSymbol is not null
			&& node.TryGetPropertyName(parentNode, out XmlName propertyName)
			&& parentTypeSymbol.GetAllProperties(propertyName.LocalName, context).FirstOrDefault() is IPropertySymbol propertySymbol
			&& propertySymbol.GetAttributes().Any(a => a.AttributeClass?.ToFQDisplayString() == "global::Microsoft.Maui.Controls.Xaml.DoesNotInheritDataTypeAttribute");
	}

	static bool IsNullExtension(INode node)
	{
		if (node.RepresentsType(XamlParser.X2009Uri, "NullExtension")
			|| node.RepresentsType(XamlParser.X2006Uri, "NullExtension")
			|| node.RepresentsType(XamlParser.X2009Uri, "Null")
			|| node.RepresentsType(XamlParser.X2006Uri, "Null"))
		{
			return true;
		}

		return node is MarkupNode markup
			&& TryGetMarkupExtensionType(markup, out var namespaceUri, out var name)
			&& (namespaceUri == XamlParser.X2009Uri || namespaceUri == XamlParser.X2006Uri)
			&& (name == "Null" || name == "NullExtension");
	}

	static bool IsTypeExtension(ElementNode node)
		=> node.RepresentsType(XamlParser.X2009Uri, "TypeExtension")
		|| node.RepresentsType(XamlParser.X2006Uri, "TypeExtension")
		|| node.RepresentsType(XamlParser.X2009Uri, "Type")
		|| node.RepresentsType(XamlParser.X2006Uri, "Type");

	static bool IsTypeExtension(INode node)
		=> node is ElementNode element && IsTypeExtension(element)
		|| node is MarkupNode markup
			&& TryGetMarkupExtensionType(markup, out var namespaceUri, out var name)
			&& (namespaceUri == XamlParser.X2009Uri || namespaceUri == XamlParser.X2006Uri)
			&& (name == "Type" || name == "TypeExtension");

	static bool TryGetMarkupExtensionType(MarkupNode node, out string? namespaceUri, out string? name)
	{
		namespaceUri = null;
		name = null;
		if (!MarkupExpressionParser.MatchMarkup(out var match, node.MarkupString, out _)
			|| match is null)
		{
			return false;
		}

		var parts = match.Split(':');
		if (parts.Length > 2)
			return false;

		var prefix = parts.Length == 2 ? parts[0] : "";
		name = parts[parts.Length - 1];
		namespaceUri = node.NamespaceResolver.LookupNamespace(prefix);
		return namespaceUri is not null && name is not null;
	}

	static string? GetTypeName(INode node)
	{
		return node switch
		{
			ValueNode { Value: string value } => value,
			MarkupNode markup => markup.MarkupString,
			ElementNode typeElement when IsTypeExtension(typeElement)
				&& (typeElement.Properties.TryGetValue(new XmlName("", "TypeName"), out var typeNode)
					|| typeElement.Properties.TryGetValue(new XmlName(null, "TypeName"), out typeNode))
				=> (typeNode as ValueNode)?.Value as string,
			ElementNode typeElement when IsTypeExtension(typeElement) && typeElement.CollectionItems.Count == 1
				=> (typeElement.CollectionItems[0] as ValueNode)?.Value as string,
			_ => null,
		};
	}

	private static ElementNode? GetParent(ElementNode node)
	{
		var parent = node.Parent;
		if (parent is ListNode listNode)
			return listNode.Parent as ElementNode;
		if (parent is ElementNode elementNode)
			return elementNode;
		return null;
	}

	sealed class PrecomputeVisitor(SourceGenContext context) : IXamlNodeVisitor
	{
		public TreeVisitingMode VisitingMode => TreeVisitingMode.TopDown;
		public bool StopOnDataTemplate => false;
		public bool StopOnResourceDictionary => false;
		public bool VisitNodeOnDataTemplate => true;
		public bool StopOnStyle => false;
		public bool SkipChildren(INode node, INode parentNode) => false;
		public bool IsResourceDictionary(ElementNode node) => false;
		public bool IsStyle(ElementNode node) => false;

		public void Visit(ElementNode node, INode parentNode)
		{
			context.XDataTypeScopes[node] = ComputeScope(node, context);
		}

		public void Visit(RootNode node, INode parentNode) => Visit((ElementNode)node, parentNode);
		public void Visit(ValueNode node, INode parentNode) { }
		public void Visit(MarkupNode node, INode parentNode) { }
		public void Visit(ListNode node, INode parentNode) { }
	}
}
