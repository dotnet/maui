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
			if (scope.Kind == XDataTypeScopeKind.ExplicitNull)
				return scope;
			if (DoesNotInheritDataType(node, context))
				return default;

			var target = GetParent(node);
			if (target is not null && DoesNotInheritDataType(target, context))
				return default;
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
		{
			var explicitScope = ResolveDataTypeNode(dataTypeNode, node, context);
			ReportTemplateDataTypeMismatch(node, dataTypeNode, explicitScope, context);
			return explicitScope;
		}

		var parent = GetParent(node);
		if (parent is null)
		{
			return default;
		}

		var parentScope = GetOrComputeScope(parent, context);
		if (parentScope.Kind == XDataTypeScopeKind.ExplicitNull)
			return parentScope;
		if (DoesNotInheritDataType(node, context))
		{
			// The node still gets a typed scope from its own BindingContext, if that is provable.
			parentScope = default;
		}
		if (parentScope.Kind is XDataTypeScopeKind.None or XDataTypeScopeKind.Resolved
			&& TryGetBindingContext(node, out var bindingContext))
		{
			if (TryInferBindingContextType(bindingContext!, parentScope, context, out var contextType)
				&& !contextType!.InheritsFrom(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindingBase")!, context))
			{
				return new(
					XDataTypeScopeKind.Resolved,
					contextType,
					node,
					bindingContext,
					contextType!.ToFQDisplayString(),
					XDataTypeResolutionError.None,
					CrossedTemplateBoundary: false,
					IsInferred: true);
			}

			return parentScope with { Kind = XDataTypeScopeKind.None, Type = null };
		}
		if (parentScope.Kind == XDataTypeScopeKind.None)
			return parentScope;

		var isDataTemplate = node.RepresentsType(XamlParser.MauiUri, "DataTemplate");
		if (isDataTemplate
			&& context.ProjectItem.InferDataTemplateDataType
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

		if (isDataTemplate && parentScope.Kind == XDataTypeScopeKind.Resolved
			&& context.ProjectItem.InferDataTemplateDataType
			&& DataTemplateDataTypeInference.IsItemsControlTemplate(node, parent, context))
		{
			return parentScope with { Kind = XDataTypeScopeKind.None, Type = null, CrossedTemplateBoundary = true };
		}

		return parentScope with
		{
			CrossedTemplateBoundary = parentScope.CrossedTemplateBoundary || isDataTemplate,
		};
	}

	static void ReportTemplateDataTypeMismatch(ElementNode node, INode dataTypeNode, XDataTypeScope explicitScope, SourceGenContext context)
	{
		if (!context.ProjectItem.InferDataTemplateDataType
			|| explicitScope.Kind != XDataTypeScopeKind.Resolved
			|| !node.RepresentsType(XamlParser.MauiUri, "DataTemplate")
			|| TryGetBindingContext(node, out _)
			|| GetParent(node) is not ElementNode owner
			|| !DataTemplateDataTypeInference.TryInfer(node, owner, GetOrComputeScope(owner, context), context, out var inferredType)
			|| SymbolEqualityComparer.Default.Equals(explicitScope.Type, inferredType)
			|| !node.TryGetPropertyName(owner, out var propertyName))
		{
			return;
		}

		context.ReportDiagnostic(Diagnostic.Create(
			Descriptors.TemplateDataTypeMismatch,
			LocationHelpers.LocationCreate(context.ProjectItem.RelativePath!, dataTypeNode as IXmlLineInfo ?? node, "x:DataType"),
			explicitScope.Type!.ToFQDisplayString(),
			inferredType!.ToFQDisplayString(),
			$"{owner.XmlType.Name}.{propertyName.LocalName}"));
	}

	static bool TryGetBindingContext(ElementNode node, out INode? value)
		=> node.Properties.TryGetValue(new XmlName("", "BindingContext"), out value)
			|| node.Properties.TryGetValue(new XmlName(null, "BindingContext"), out value)
			|| node.Properties.TryGetValue(new XmlName(XamlParser.MauiUri, "BindingContext"), out value);

	static bool TryInferBindingContextType(INode value, XDataTypeScope parentScope, SourceGenContext context, out ITypeSymbol? type)
	{
		type = null;
		if (parentScope.Kind == XDataTypeScopeKind.Resolved && !parentScope.CrossedTemplateBoundary
			&& parentScope.Type is not null
			&& DataTemplateDataTypeInference.TryGetItemsSourcePath(value, context, out var path)
			&& DataTemplateDataTypeInference.TryResolvePathType(parentScope.Type, path!, context, out type)
			&& IsUseful(type))
			return true;

		if (TryInferSourcedBindingContextType(value, context, out type))
			return true;

		if (value is MarkupNode markup
			&& MarkupExpressionParser.MatchMarkup(out var match, markup.MarkupString, out _)
			&& match is not null)
		{
			var expression = markup.MarkupString;
			value = new ExpandMarkupsVisitor(context).ParseExpression(ref expression, markup.NamespaceResolver, markup, markup, markup.Parent!) ?? value;
			if (value is ElementNode parsed)
				parsed.Parent = markup.Parent;
		}

		if (value is not ElementNode element)
			return false;

		if (TryInferConditionalValueType(element, context, out type, out var isConditional))
			return true;
		if (isConditional)
			return false;

		if (TryGetStaticResourceType(element, context, out type))
			return true;

		if (element.XmlType.NamespaceUri is XamlParser.X2006Uri or XamlParser.X2009Uri
			&& element.XmlType.Name is "Reference" or "ReferenceExtension"
			&& TryGetMarkupArgument(element, "Name", out var referenceName)
			&& element.Parent is ElementNode owner
			&& SetPropertyHelpers.FindNamedElementInEnclosingScopes(owner, referenceName!) is ElementNode referenced
			&& referenced.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var referenceType)
			&& referenceType is not null)
		{
			if (referenced.Properties.ContainsKey(XmlName.xFactoryMethod))
				return TryGetFactoryReturnType(referenced, referenceType, context, out type);
			if (IsValueProvider(referenceType) || !IsUseful(referenceType))
				return false;
			type = referenceType;
			return true;
		}

		if (element.XmlType.NamespaceUri is XamlParser.X2006Uri or XamlParser.X2009Uri
			&& element.XmlType.Name is "Static" or "StaticExtension")
		{
			var memberNode = element.Properties.TryGetValue(new XmlName("", "Member"), out var property)
				? property : element.CollectionItems.FirstOrDefault();
			if (memberNode is not ValueNode { Value: string member })
				return false;
			var dot = member.LastIndexOf('.');
			if (dot <= 0)
				return false;
			XmlType xmlType;
			try
			{
				xmlType = TypeArgumentsParser.ParseSingle(member.Substring(0, dot), element.NamespaceResolver, element);
			}
			catch (XamlParseException)
			{
				return false;
			}
			if (!xmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var declaringType)
				|| declaringType is null)
				return false;
			var name = member.Substring(dot + 1);
			type = declaringType.GetAllFields(name, context).FirstOrDefault(f => f.IsStatic)?.Type
				?? declaringType.GetAllProperties(name, context).FirstOrDefault(p => p.IsStatic)?.Type;
			return IsUseful(type);
		}

		return TryGetConstructedValueType(element, context, out type);
	}

	/// <summary>
	/// Resolves ordinary constructed values and typed markup results without evaluating user code.
	/// Factories, untyped providers and binding/resource instructions do not prove a source type.
	/// </summary>
	internal static bool TryGetConstructedValueType(ElementNode element, SourceGenContext context, out ITypeSymbol? type)
	{
		type = null;
		if (!element.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var elementType)
			|| elementType is null)
			return false;

		if (element.Properties.ContainsKey(XmlName.xFactoryMethod))
			return TryGetFactoryReturnType(element, elementType, context, out type);

		// On platform TFMs, <OnPlatform> is replaced by the branch selected for the target platform.
		if (IsOnPlatformElement(elementType, context)
			&& SimplifyOnPlatformVisitor.GetTargetPlatform(context.ProjectItem.TargetFramework) is string target)
		{
			return (SimplifyOnPlatformVisitor.GetOnNode(element, target) ?? SimplifyOnPlatformVisitor.GetDefault(element)) is ElementNode branch
				&& TryGetConstructedValueType(branch, context, out type);
		}

		ITypeSymbol valueType = elementType;
		if (elementType.IsValueProvider(context, out var providedType, out var providerInterface, out _, out _))
		{
			// Match the interface dispatch used by code emission, not a public ProvideValue overload.
			if (!SymbolEqualityComparer.Default.Equals(providerInterface?.OriginalDefinition,
				context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.IMarkupExtension`1")))
				return false;
			valueType = providedType;
		}

		if (!IsUseful(valueType) || IsBindingInstruction(valueType, context))
			return false;

		type = valueType;
		return true;
	}

	/// <summary>
	/// Mirrors x:FactoryMethod emission, which calls the first static method with the given name whose
	/// parameter count matches x:Arguments (argument types are only known during emission). The type is
	/// inferred only when every such candidate returns the same type.
	/// </summary>
	static bool TryGetFactoryReturnType(ElementNode element, ITypeSymbol elementType, SourceGenContext context, out ITypeSymbol? type)
	{
		type = null;
		if (element.Properties[XmlName.xFactoryMethod] is not ValueNode { Value: string methodName })
			return false;

		var argumentCount = element.Properties.TryGetValue(XmlName.xArguments, out var arguments)
			? arguments switch
			{
				ElementNode => 1,
				ListNode list => list.CollectionItems.Count,
				_ => 0,
			}
			: 0;

		foreach (var method in elementType.GetAllMethods(methodName, context))
		{
			if (!method.IsStatic || method.Parameters.Length != argumentCount)
				continue;
			if (type is null)
				type = method.ReturnType;
			else if (!SymbolEqualityComparer.Default.Equals(type, method.ReturnType))
			{
				type = null;
				return false;
			}
		}

		if (!IsUseful(type)
			|| type is not INamedTypeSymbol namedType
			|| namedType.IsGenericType && namedType.TypeArguments.Any(t => t.TypeKind == TypeKind.TypeParameter)
			|| IsValueProvider(namedType)
			|| namedType.TypeKind == TypeKind.Interface && namedType.ToFQDisplayString() is "global::Microsoft.Maui.Controls.Xaml.IMarkupExtension" or "global::Microsoft.Maui.Controls.Xaml.IValueProvider"
			|| SymbolEqualityComparer.Default.Equals(namedType.OriginalDefinition, context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.IMarkupExtension`1"))
			|| IsBindingInstruction(namedType, context))
		{
			type = null;
			return false;
		}
		return true;
	}

	static bool IsBindingInstruction(ITypeSymbol type, SourceGenContext context)
		=> type.InheritsFrom(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindingBase")!, context)
			|| type.InheritsFrom(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Internals.DynamicResource")!, context)
			|| type.InheritsFrom(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.RelativeBindingSource")!, context);

	static bool IsOnPlatformElement(ITypeSymbol type, SourceGenContext context)
		=> SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.OnPlatform`1"));

	/// <summary>
	/// Infers the value of <c>&lt;OnPlatform&gt;</c>, <c>{OnPlatform}</c> and <c>{OnIdiom}</c>.
	/// When the platform is fixed by the TFM, the branch the build selects is used. Otherwise every
	/// branch has to prove the same type, since the value is selected at runtime.
	/// <paramref name="isConditional"/> is true when the value is conditional but can't be inferred.
	/// </summary>
	static bool TryInferConditionalValueType(ElementNode element, SourceGenContext context, out ITypeSymbol? type, out bool isConditional)
	{
		type = null;
		isConditional = false;
		if (!element.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var elementType)
			|| elementType is null
			|| element.Properties.ContainsKey(XmlName.xFactoryMethod))
			return false;

		var target = SimplifyOnPlatformVisitor.GetTargetPlatform(context.ProjectItem.TargetFramework);
		if (IsOnPlatformElement(elementType, context))
		{
			// Without a platform TFM the OnPlatform<T> instance itself is assigned (see TryGetConstructedValueType).
			if (target is null)
				return false;
			isConditional = true;
			var branch = SimplifyOnPlatformVisitor.GetOnNode(element, target) ?? SimplifyOnPlatformVisitor.GetDefault(element);
			return branch is not null && TryInferBranchType(branch, element, context, out type);
		}

		var fqName = elementType.ToFQDisplayString();
		if (fqName is not ("global::Microsoft.Maui.Controls.Xaml.OnPlatformExtension" or "global::Microsoft.Maui.Controls.Xaml.OnIdiomExtension"))
			return false;

		isConditional = true;
		// A converter can change the provided value's type.
		if (element.Properties.Keys.Any(k => k.LocalName is "Converter" or "ConverterParameter"))
			return false;

		if (target is not null && fqName == "global::Microsoft.Maui.Controls.Xaml.OnPlatformExtension")
		{
			var selected = SimplifyOnPlatformVisitor.GetOnPlatformExtensionValue(element, target);
			return selected is not null && TryInferBranchType(selected, element, context, out type);
		}

		var branches = element.Properties.Values.Concat(element.CollectionItems.Take(1)).ToList();
		if (branches.Count == 0)
			return false;
		foreach (var branch in branches)
		{
			if (!TryInferBranchType(branch, element, context, out var branchType)
				|| (type is not null && !SymbolEqualityComparer.Default.Equals(type, branchType)))
			{
				type = null;
				return false;
			}
			type = branchType;
		}
		return true;
	}

	static bool TryInferBranchType(INode branch, ElementNode owner, SourceGenContext context, out ITypeSymbol? type)
	{
		type = null;
		// Bindings and dynamic resources are not applied when nested in a conditional value.
		var name = branch switch
		{
			ElementNode element => element.XmlType.Name,
			MarkupNode markup when MarkupExpressionParser.MatchMarkup(out var match, markup.MarkupString, out _) => match,
			_ => null,
		};
		if (name is null
			|| name.EndsWith("Binding", StringComparison.Ordinal)
			|| name.EndsWith("BindingExtension", StringComparison.Ordinal)
			|| name.StartsWith("DynamicResource", StringComparison.Ordinal)
			|| name.StartsWith("RelativeSource", StringComparison.Ordinal))
			return false;

		branch.Parent ??= owner;
		return TryInferBindingContextType(branch, default, context, out type);
	}

	static bool TryInferSourcedBindingContextType(INode value, SourceGenContext context, out ITypeSymbol? type)
	{
		type = null;
		if (value is MarkupNode markup
			&& MarkupExpressionParser.MatchMarkup(out var match, markup.MarkupString, out _)
			&& match == "Binding")
		{
			var expression = markup.MarkupString;
			value = new ExpandMarkupsVisitor(context).ParseExpression(ref expression, markup.NamespaceResolver, markup, markup, markup.Parent!) ?? value;
			if (value is ElementNode parsed)
				parsed.Parent = markup.Parent;
		}

		if (value is not ElementNode binding
			|| binding.XmlType.NamespaceUri is not (XamlParser.MauiUri or XamlParser.MauiGlobalUri)
			|| binding.XmlType.Name is not ("Binding" or "BindingExtension")
			|| !DataTemplateDataTypeInference.TryGetItemsSourcePath(binding, context, out var path, allowSource: true)
			|| !TryGetNodeProperty(binding, "Source", out var source)
			|| source is not ElementNode sourceElement)
			return false;

		ITypeSymbol? sourceType = null;
		sourceElement.Parent ??= binding;
		if (sourceElement.XmlType.NamespaceUri is not (XamlParser.MauiUri or XamlParser.MauiGlobalUri)
			|| sourceElement.XmlType.Name is not ("RelativeSource" or "RelativeSourceExtension"))
		{
			TryInferBindingContextType(sourceElement, default, context, out sourceType);
		}
		else if (!sourceElement.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var relativeType)
			|| relativeType?.ToFQDisplayString() != "global::Microsoft.Maui.Controls.Xaml.RelativeSourceExtension")
		{
			return false;
		}
		else if (TryGetNodeProperty(sourceElement, "AncestorType", out var ancestorType))
		{
			TryResolveXDataTypeNode(ancestorType!, sourceElement, context.Compilation, context.XmlnsCache, context.TypeCache, context, out sourceType);
		}
		else if (TryGetMarkupArgument(sourceElement, "Mode", out var mode))
		{
			if (mode == "Self" && binding.Parent is ElementNode target && target.XmlType.Name is not ("Setter" or "Style"))
			{
				target.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var selfType);
				sourceType = selfType;
			}
			else if (mode == "TemplatedParent")
			{
				for (var current = GetParent(binding); current is not null; current = GetParent(current))
				{
					if (current.XmlType.Name != "ControlTemplate")
						continue;
					if (TryGetNodeProperty(current, "TargetType", out var targetType))
						TryResolveXDataTypeNode(targetType!, current, context.Compilation, context.XmlnsCache, context.TypeCache, context, out sourceType);
					break;
				}
			}
		}

		return sourceType is not null
			&& DataTemplateDataTypeInference.TryResolvePathType(sourceType, path!, context, out type)
			&& IsUseful(type);
	}

	static bool TryGetNodeProperty(ElementNode node, string property, out INode? value)
		=> node.Properties.TryGetValue(new XmlName("", property), out value)
			|| node.Properties.TryGetValue(new XmlName(null, property), out value)
			|| node.Properties.TryGetValue(new XmlName(XamlParser.MauiUri, property), out value);

	internal static bool TryGetStaticResourceType(ElementNode node, SourceGenContext context, out ITypeSymbol? type)
	{
		type = null;
		if (node.XmlType.NamespaceUri is not (XamlParser.MauiUri or XamlParser.MauiGlobalUri)
			|| node.XmlType.Name is not ("StaticResource" or "StaticResourceExtension")
			|| !node.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var extensionType)
			|| extensionType?.ToFQDisplayString() != "global::Microsoft.Maui.Controls.Xaml.StaticResourceExtension"
			|| !TryGetMarkupArgument(node, "Key", out var key)
			|| KnownMarkups.GetResourceNodeIncludingLazy(node, context, key!) is not ElementNode resource)
			return false;

		return TryGetConstructedValueType(resource, context, out type);
	}

	static bool TryGetMarkupArgument(ElementNode node, string property, out string? value)
	{
		value = null;
		if (!node.Properties.TryGetValue(new XmlName("", property), out var argument)
			&& !node.Properties.TryGetValue(new XmlName(null, property), out argument))
			argument = node.CollectionItems.FirstOrDefault();
		if (argument is not ValueNode { Value: string text } || string.IsNullOrWhiteSpace(text))
			return false;
		value = text;
		return true;
	}

	static bool IsUseful(ITypeSymbol? symbol)
		=> symbol is not null && symbol.SpecialType != SpecialType.System_Object
			&& symbol.TypeKind is not (TypeKind.Dynamic or TypeKind.Error or TypeKind.TypeParameter);

	static bool IsValueProvider(INamedTypeSymbol symbol)
		=> symbol.AllInterfaces.Any(i => i.ToFQDisplayString() is "global::Microsoft.Maui.Controls.Xaml.IMarkupExtension" or "global::Microsoft.Maui.Controls.Xaml.IValueProvider");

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
			&& (node.Parent is ListNode listNode ? (INode)listNode : node).TryGetPropertyName(parentNode, out XmlName propertyName)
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

	internal static bool IsTypeExtension(INode node)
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
