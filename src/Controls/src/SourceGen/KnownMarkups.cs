using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.SourceGen.TypeConverters;
using Microsoft.Maui.Controls.Xaml;

using static System.String;

namespace Microsoft.Maui.Controls.SourceGen;

internal class KnownMarkups
{
	/// <summary>
	/// Looks up a markup property by local name. Attributes and markup-extension arguments are keyed with an empty
	/// or null namespace; property elements (e.g. <c>&lt;AppThemeBinding.Light&gt;</c>) are keyed with the element's namespace.
	/// </summary>
	internal static bool TryGetMarkupProperty(ElementNode node, string localName, out INode value)
		=> node.Properties.TryGetValue(new XmlName("", localName), out value)
			|| node.Properties.TryGetValue(new XmlName(null, localName), out value)
			|| (!IsNullOrEmpty(node.NamespaceURI) && node.Properties.TryGetValue(new XmlName(node.NamespaceURI, localName), out value));

	public static bool ProvideValueForNullExtension(ElementNode markupNode, IndentedTextWriter writer, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		returnType = context.Compilation.ObjectType;
		value = "(object)null!";
		return true;
	}

	public static bool ProvideValueForStaticExtension(ElementNode markupNode, IndentedTextWriter writer, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		returnType = context.Compilation.ObjectType;
		if (!TryGetMarkupProperty(markupNode, "Member", out INode? ntype))
		{
			if (markupNode.CollectionItems.Count == 0)
				throw new XamlParseException("Syntax for x:Static is [Member=][prefix:]typeName.staticMemberName", markupNode as IXmlLineInfo);

			ntype = markupNode.CollectionItems[0];
		}

		var member = (ntype as ValueNode)?.Value as string;

		if (IsNullOrEmpty(member) || !member!.Contains("."))
		{
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, LocationHelpers.LocationCreate(context.ProjectItem.RelativePath!, markupNode, member ?? string.Empty), "Syntax for x:Static is [Member=][prefix:]typeName.staticMemberName"));
			value = string.Empty;
			return false;
		}

#pragma warning disable CA1307 // Specify StringComparison for clarity - char overload doesn't support StringComparison
		var dotIdx = member.LastIndexOf('.');
#pragma warning restore CA1307 // Specify StringComparison for clarity
		var typename = member.Substring(0, dotIdx);
		var membername = member.Substring(dotIdx + 1);

		XmlType xmlType = TypeArgumentsParser.ParseSingle(typename, markupNode.NamespaceResolver, markupNode as IXmlLineInfo);
		if (!xmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var typeSymbol))
		{
			//fallback to guessing, if it's a clr-namespace
			if (xmlType.NamespaceUri.GetClrNamespace() is var ns && ns is not null)
			{
				value = $"global::{ns}.{xmlType.Name}.{membername}";
				return true;
			}

			//fallback to guessing for aggregated xmlns (e.g. the implicit/global one). the type could come
			//from another source generator, so defer its resolution to the C# compiler. only namespaces
			//of the current assembly can still gain types from other generators, and aggregated xmlns can
			//also point to other xmlns URIs, which aren't CLR namespaces: skip both
			var candidates = context.XmlnsCache.XmlnsDefinitions
				.Where(d => d.XmlNamespace == xmlType.NamespaceUri
					&& d.AssemblyName == context.Compilation.Assembly.Name
					&& GeneratorHelpers.IsValidClrNamespace(d.Target))
				.Select(d => d.Target)
				.Distinct()
				.ToList();
			if (candidates.Count == 1)
			{
				//a single candidate namespace: qualify fully, like the clr-namespace fallback
				value = $"global::{candidates[0]}.{xmlType.Name}.{membername}";
				return true;
			}
			if (candidates.Count > 1)
			{
				//multiple candidate namespaces: emit the name unqualified, plus marker lines that the
				//final code writers lift into using directives (see GeneratorHelpers.LiftFallbackUsings),
				//letting the C# compiler resolve (or report an ambiguity on) the name
				foreach (var candidate in candidates)
					writer.WriteLine($"{GeneratorHelpers.FallbackUsingMarker}{candidate}");
				value = $"{xmlType.Name}.{membername}";
				return true;
			}

			context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, LocationHelpers.LocationCreate(context.ProjectItem.RelativePath!, markupNode, member), $"x:Static: type '{typename}' not found"));
			value = string.Empty;
			return false;
		}

		var field = typeSymbol!.GetAllFields(membername, context).FirstOrDefault(f => f.IsStatic);
		var property = typeSymbol!.GetAllProperties(membername, context).FirstOrDefault(p => p.IsStatic);

		//TODO handle enums, or contstants
		if (field == null && property == null)
		{
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, LocationHelpers.LocationCreate(context.ProjectItem.RelativePath!, markupNode, member), $"x:Static: static field or property '{typeSymbol!.ToFQDisplayString()}.{membername}' not found"));
			value = string.Empty;
			return false;
		}
		if (field != null)
		{
			returnType = field.Type;
			value = field.ToFQDisplayString();
			return true;
		}
		if (property != null)
		{
			returnType = property.Type;
			value = property.ToFQDisplayString();
			return true;
		}

		//should never happen
		value = string.Empty;
		return false;
	}

	public static bool ProvideValueForTypeExtension(ElementNode node, IndentedTextWriter writer, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		returnType = context.Compilation.GetTypeByMetadataName("System.Type")!;

		if (!TryGetMarkupProperty(node, "TypeName", out INode? typeNameNode)
			&& !node.Properties.TryGetValue(new XmlName(XamlParser.MauiUri, "TypeName"), out typeNameNode)
			&& node.CollectionItems.Count == 1)
			typeNameNode = node.CollectionItems[0];

		if (typeNameNode is not ValueNode vn)
		{
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, null, $"invalid x:Type"));
			value = "default";
			return false;
		}

		var typeName = vn.Value as string;
		if (IsNullOrEmpty(typeName))
		{
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, null, $"invalid x:Type"));
			value = "default";
			return false;
		}
		XmlType xmlType = TypeArgumentsParser.ParseSingle(typeName, node.NamespaceResolver, node as IXmlLineInfo);
		if (xmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var typeSymbol))
		{
			context.Types[node] = typeSymbol!;
			value = $"typeof({typeSymbol!.ToFQDisplayString()})";
			return true;
		}

		//fallback to guessing, if it's a clr-namespace
		if (xmlType.NamespaceUri.GetClrNamespace() is var ns && ns is not null)
		{
			value = $"typeof(global::{ns}.{xmlType.Name})";
			return true;
		}

		context.ReportDiagnostic(Diagnostic.Create(Descriptors.TypeResolution, null, $"{typeName}"));
		value = "default";
		return false;
	}

	public static bool ProvideValueForRelativeSourceExtension(ElementNode markupNode, IndentedTextWriter writer, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		returnType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.RelativeBindingSource")!;

		// Get the Mode property value
		string? modeStr = null;
		if (markupNode.Properties.TryGetValue(new XmlName("", "Mode"), out INode? modeNode)
			|| markupNode.Properties.TryGetValue(new XmlName(null, "Mode"), out modeNode))
		{
			modeStr = (modeNode as ValueNode)?.Value as string;
		}
		else if (markupNode.CollectionItems.Count == 1)
		{
			// ContentProperty is Mode
			modeStr = (markupNode.CollectionItems[0] as ValueNode)?.Value as string;
		}
		if (modeStr is not null)
			context.RelativeSourceModes[markupNode] = modeStr;

		// Get the AncestorType property (which is an x:Type extension)
		ITypeSymbol? ancestorTypeSymbol = null;
		INode? ancestorTypeNode = null;
		if (!markupNode.Properties.TryGetValue(new XmlName("", "AncestorType"), out ancestorTypeNode)
			&& !markupNode.Properties.TryGetValue(new XmlName(null, "AncestorType"), out ancestorTypeNode))
			markupNode.Properties.TryGetValue(new XmlName(XamlParser.MauiUri, "AncestorType"), out ancestorTypeNode);

		if (ancestorTypeNode is not null)
		{
			if (ancestorTypeNode is ElementNode typeExtNode)
			{
				if (context.Types.TryGetValue(typeExtNode, out ancestorTypeSymbol))
				{
					// Type was already resolved by ProvideValueForTypeExtension
				}
				else
				{
					// x:Type extension not yet processed - resolve it now
					// This can happen when RelativeSource is processed before the x:Type child
					if (!typeExtNode.Properties.TryGetValue(new XmlName("", "TypeName"), out INode? typeNameNode)
						&& !typeExtNode.Properties.TryGetValue(new XmlName(null, "TypeName"), out typeNameNode)
						&& !typeExtNode.Properties.TryGetValue(new XmlName(XamlParser.MauiUri, "TypeName"), out typeNameNode)
						&& typeExtNode.CollectionItems.Count == 1)
						typeNameNode = typeExtNode.CollectionItems[0];

					if (typeNameNode is ValueNode vnTypeName)
					{
						var typeName = vnTypeName.Value as string;
						if (!IsNullOrEmpty(typeName))
						{
							XmlType xmlType = TypeArgumentsParser.ParseSingle(typeName!, typeExtNode.NamespaceResolver, typeExtNode as IXmlLineInfo);
							xmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var resolvedType);
							ancestorTypeSymbol = resolvedType;
							if (resolvedType is not null)
								context.Types[typeExtNode] = resolvedType;
						}
					}
				}
			}
			else if (ancestorTypeNode is ValueNode vnType)
			{
				// Try to parse as a type name directly (without x:Type).
				// Cache the resolved symbol in context.Types keyed by the ValueNode so that
				// TryGetRelativeSourceAncestorType can look it up without re-resolving.
				var typeName = vnType.Value as string;
				if (!IsNullOrEmpty(typeName))
				{
					XmlType xmlType = TypeArgumentsParser.ParseSingle(typeName!, markupNode.NamespaceResolver, markupNode as IXmlLineInfo);
					xmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var resolvedType);
					ancestorTypeSymbol = resolvedType;
					if (resolvedType is not null)
						context.Types[vnType] = resolvedType;
				}
			}
		}

		if (ancestorTypeSymbol is null && ancestorTypeNode is ValueNode { Value: string unresolvedType })
		{
			context.ReportConversionFailed((IXmlLineInfo)ancestorTypeNode, unresolvedType, Descriptors.TypeResolution);
			value = "default";
			return false;
		}

		// Get the AncestorLevel property (default is 1)
		int ancestorLevel = 1;
		if (markupNode.Properties.TryGetValue(new XmlName("", "AncestorLevel"), out INode? ancestorLevelNode)
			|| markupNode.Properties.TryGetValue(new XmlName(null, "AncestorLevel"), out ancestorLevelNode))
		{
			if (ancestorLevelNode is ValueNode vnLevel && int.TryParse(vnLevel.Value as string, out int level))
			{
				ancestorLevel = level;
			}
		}

		// Determine the actual mode
		if (ancestorTypeSymbol is not null)
		{
			string actualMode;
			if (modeStr == "FindAncestor" || modeStr == "FindAncestorBindingContext")
			{
				actualMode = $"global::Microsoft.Maui.Controls.RelativeBindingSourceMode.{modeStr}";
			}
			else
			{
				// When Mode is not explicitly FindAncestor or FindAncestorBindingContext,
				// determine based on whether the type is an Element
				var elementType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Element");
				if (elementType is not null && context.Compilation.HasImplicitConversion(ancestorTypeSymbol, elementType))
				{
					actualMode = "global::Microsoft.Maui.Controls.RelativeBindingSourceMode.FindAncestor";
				}
				else
				{
					actualMode = "global::Microsoft.Maui.Controls.RelativeBindingSourceMode.FindAncestorBindingContext";
				}
			}

			value = $"new global::Microsoft.Maui.Controls.RelativeBindingSource({actualMode}, typeof({ancestorTypeSymbol.ToFQDisplayString()}), {ancestorLevel})";
			return true;
		}
		else if (modeStr == "Self")
		{
			value = "global::Microsoft.Maui.Controls.RelativeBindingSource.Self";
			return true;
		}
		else if (modeStr == "TemplatedParent")
		{
			value = "global::Microsoft.Maui.Controls.RelativeBindingSource.TemplatedParent";
			return true;
		}
		else if (modeStr == "FindAncestor" || modeStr == "FindAncestorBindingContext")
		{
			// These modes require AncestorType
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, null, $"RelativeSource Mode '{modeStr}' requires AncestorType"));
			value = "default";
			return false;
		}
		else
		{
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, null, $"Invalid RelativeSource Mode '{modeStr ?? "(none)"}'"));
			value = "default";
			return false;
		}
	}

	public static bool ProvideValueForDynamicResourceExtension(ElementNode markupNode, IndentedTextWriter writer, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		returnType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Internals.DynamicResource")!;
		string? key = null;
		if (markupNode.CollectionItems.Count == 1)
			key = (markupNode.CollectionItems[0] as ValueNode)?.Value as string;
		else if (markupNode.Properties.TryGetValue(new XmlName("", "Key"), out var keyNode))
			key = (keyNode as ValueNode)?.Value as string;

		if (key is null)
		{
			// Nested markup must be evaluated before DynamicResourceExtension.ProvideValue.
			value = string.Empty;
			return false;
		}
		value = $"new global::Microsoft.Maui.Controls.Internals.DynamicResource(\"{CSharpExpressionHelpers.EscapeForString(key)}\")";
		return true;
	}

	internal static bool ProvideValueForStyleSheetExtension(ElementNode markupNode, IndentedTextWriter writer, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		returnType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.StyleSheets.StyleSheet")!;

		markupNode.Properties.TryGetValue(new XmlName("", "Source"), out INode? sourceNode);
		if (sourceNode == null)
			markupNode.Properties.TryGetValue(new XmlName(XamlParser.MauiUri, "Source"), out sourceNode);

		if (!markupNode.Properties.TryGetValue(new XmlName("", "Style"), out INode? styleNode) &&
			!markupNode.Properties.TryGetValue(new XmlName(XamlParser.MauiUri, "Style"), out styleNode) &&
			markupNode.CollectionItems.Count == 1)
			styleNode = markupNode.CollectionItems[0];

		if (sourceNode != null && styleNode != null)
			throw new XamlParseException("StyleSheet cannot specify both Source and inline content.", markupNode);

		if (sourceNode == null && styleNode == null)
			throw new XamlParseException("StyleSheet requires either Source or inline content.", markupNode);

		if (styleNode != null && styleNode is not ValueNode)
			throw new XamlParseException("StyleSheet inline content must be a literal.", (IXmlLineInfo)styleNode);

		if (sourceNode != null && sourceNode is not ValueNode)
			throw new XamlParseException("StyleSheet Source must be a literal.", (IXmlLineInfo)sourceNode);

		if (styleNode != null)
		{
			var styleContent = (styleNode as ValueNode)!.Value as string ?? "";
			if (context.ProjectItem.EnhancedCss && Css.CssCodeGenerator.CanEmitCompiledEnhancedCss(context.Compilation))
			{
				var enhanced = Css.CssParser.ParseEnhanced(styleContent, context.SourceProductionContext.CancellationToken);
				foreach (var diagnostic in enhanced.Diagnostics)
					context.ReportDiagnostic(Diagnostic.Create(Css.CssDiagnostics.GetDescriptor(diagnostic.Kind),
						LocationHelpers.LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)styleNode, ""), diagnostic.Message));
				value = Css.CssCodeGenerator.CanGuardCompiledEnhancedCss(context.Compilation)
					? Css.CssCodeGenerator.EmitCreateCompiledEnhanced(enhanced.Sheet, styleContent)
					: $"global::Microsoft.Maui.Controls.StyleSheets.StyleSheet.FromString({Css.CssCodeGenerator.Literal(styleContent)})";
				return true;
			}

			if (Css.CssCodeGenerator.CanEmitCompiledCss(context.Compilation))
			{
				var result = Css.CssParser.Parse(styleContent);
				foreach (var diagnostic in Css.CssParser.WithEnhancedCssHint(result.Diagnostics, styleContent, context.SourceProductionContext.CancellationToken))
					context.ReportDiagnostic(Diagnostic.Create(Css.CssDiagnostics.GetDescriptor(diagnostic.Kind),
						LocationHelpers.LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)styleNode, ""), diagnostic.Message));

				if (result.Rules != null && (!result.RequiresCssEnabled || Css.CssCodeGenerator.CanGuardCompiledCss(context.Compilation)))
				{
					value = Css.CssCodeGenerator.EmitCreateCompiled(result.Rules, result.RequiresCssEnabled);
					return true;
				}
			}

			// Escape quotes for verbatim string literal (@"") by doubling them
			value = $"global::Microsoft.Maui.Controls.StyleSheets.StyleSheet.FromString(@\"{styleContent.Replace("\"", "\"\"")}\")";
			return true;
		}
		else // sourceNode != null
		{
			var source = (string)(sourceNode as ValueNode)!.Value;
			if (!Uri.TryCreate(source, UriKind.Relative, out _))
			{
				context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, LocationHelpers.LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)sourceNode, source), $"StyleSheet Source '{source}' is not a valid relative URI."));
				value = "default";
				return false;
			}

			// Resolve the path at generation time because the runtime helpers are internal to Controls.
			// The root path matches the XamlResourceId path generated for this XAML file.
			var rootTargetPath = (context.ProjectItem.RelativePath ?? string.Empty).Replace('\\', '/');
			var resourcePath = $"\"{CSharpExpressionHelpers.EscapeForString(RDSourceConverter.GetResourcePath(source, rootTargetPath))}\"";
			var assembly = $"typeof({context.RootType.ToFQDisplayString()}).Assembly";

			var xmlLineInfo = (IXmlLineInfo)markupNode;
			var lineInfo = xmlLineInfo.HasLineInfo()
				? $"new global::Microsoft.Maui.Controls.Xaml.XamlLineInfo({xmlLineInfo.LineNumber}, {xmlLineInfo.LinePosition})"
				: "default(global::Microsoft.Maui.Controls.Xaml.XamlLineInfo)";
			value = $"global::Microsoft.Maui.Controls.StyleSheets.StyleSheet.FromResource({resourcePath}, {assembly}, {lineInfo})";
			return true;
		}
	}

	internal static bool TryResolveParentContext(
		ElementNode bindingNode,
		ParentContextSource parentContext,
		SourceGenContext context,
		out ILocalValue? ownerVariable,
		out ITypeSymbol? outerType,
		out string? error)
	{
		ownerVariable = null;
		outerType = null;
		error = null;
		if (!context.ProjectItem.EnablePreviewFeatures)
		{
			error = "The experimental 'ParentContext' source requires EnablePreviewFeatures=true.";
			return false;
		}
		if (parentContext.HasArguments)
		{
			error = "'ParentContext' does not support arguments in this prototype.";
			return false;
		}

		ElementNode? template = null;
		for (var node = bindingNode.Parent; node is not null; node = node.Parent)
		{
			if (node is ElementNode element
				&& element.XmlType.NamespaceUri is XamlParser.MauiUri or XamlParser.MauiGlobalUri
				&& element.XmlType.Name is "DataTemplate" or "ControlTemplate")
			{
				template = element;
				break;
			}
		}

		if (template?.XmlType.Name != "DataTemplate"
			|| template.Properties.ContainsKey(XmlName.xKey)
			|| template.Parent is not ElementNode owner
			|| !template.TryGetPropertyName(owner, out var property))
		{
			error = "'ParentContext' requires an inline DataTemplate assigned to a declaring element.";
			return false;
		}

		for (var scope = context; scope is not null && ownerVariable is null; scope = scope.ParentContext)
			scope.Variables.TryGetValue(owner, out ownerVariable);

		var bindableObject = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindableObject")!;
		var dataTemplate = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.DataTemplate")!;
		if (ownerVariable is null || !ownerVariable.Type.InheritsFrom(bindableObject, context))
		{
			error = "'ParentContext' requires an inline DataTemplate owned by a BindableObject.";
			return false;
		}

		var localName = property.LocalName;
		var field = ownerVariable.Type.GetBindableProperty(property.NamespaceURI, ref localName, out _, context, template);
		var propertyType = field?.GetBPTypeAndConverter(context)?.type
			?? ownerVariable.Type.GetAllProperties(localName, context).FirstOrDefault()?.Type;
		if (propertyType is null || !propertyType.InheritsFrom(dataTemplate, context))
		{
			error = "'ParentContext' requires an inline DataTemplate assigned to a DataTemplate property, not a resource.";
			return false;
		}

		var bindingScope = XDataTypeResolver.GetScope(bindingNode, context);
		if (bindingScope.Kind == XDataTypeScopeKind.ExplicitNull)
		{
			error = "'ParentContext' requires a compiled binding and cannot use x:DataType={x:Null}.";
			return false;
		}

		var sourceScope = bindingNode.Properties.ContainsKey(XmlName.xDataType)
			? bindingScope
			: XDataTypeResolver.GetScope(owner, context);
		if (sourceScope.Kind != XDataTypeScopeKind.Resolved || sourceScope.CrossedTemplateBoundary || sourceScope.Type is null)
		{
			error = "'ParentContext' requires a known x:DataType for the declaring element's BindingContext.";
			return false;
		}

		outerType = sourceScope.Type;
		return true;
	}

	/// <summary>The type that a compiled <c>{Binding}</c> reads, and where it comes from.</summary>
	/// <param name="DataType">The source type of the compiled binding, or <see langword="null"/> when it isn't compiled.</param>
	/// <param name="AncestorType">The type that a <c>RelativeSource</c> resolves to.</param>
	/// <param name="IsRelativeSourceType">Whether the source is a <c>RelativeSource</c> or the templated parent.</param>
	/// <param name="XReferenceType">The type of the element that <c>Source={x:Reference}</c> references.</param>
	/// <param name="XReferenceBindingContextType">The x:DataType of the binding context of the referenced element.</param>
	internal readonly record struct CompiledBindingSource(ITypeSymbol? DataType, ITypeSymbol? AncestorType, bool IsRelativeSourceType,
		ITypeSymbol? XReferenceType, ITypeSymbol? XReferenceBindingContextType);

	/// <summary>
	/// The type that <see cref="ProvideValueForBindingExtension"/> compiles a <c>{Binding}</c> against: its x:DataType, or the
	/// type of its <c>Source</c>.
	/// </summary>
	/// <param name="reportDiagnostics">Whether to report an x:DataType that can't be resolved.</param>
	internal static CompiledBindingSource GetCompiledBindingSource(ElementNode markupNode, SourceGenContext context, bool isTemplateBinding, bool reportDiagnostics)
	{
		// Determine the source type for compiled binding based on the binding's Source configuration:
		//
		// 1. RelativeSource with a resolvable AncestorType: use the AncestorType as the source
		//    type. The symbol is already registered in context.Types by
		//    ProvideValueForRelativeSourceExtension, enabling trim-safe TypedBinding generation.
		//
		// 2. RelativeSource without AncestorType (Self, TemplatedParent, or FindAncestor without
		//    a type): the binding source is resolved at runtime. Using x:DataType as the source
		//    type here would produce a compiled binding with an incorrect source type, leading to
		//    runtime failures. Fall through to the string-based Binding path instead.
		//
		// 3. x:Reference: resolve the referenced element's type and compile against it.
		//
		// 4. No explicit source: use x:DataType if available to produce a compiled TypedBinding.
		// isRelativeSourceType is true whenever the source type was requested, regardless of whether
		// the type resolved successfully. This prevents a BindingPropertyNotFound diagnostic from
		// firing on a path that was never compiled before — even when resolution fails.
		ITypeSymbol? dataTypeSymbol = null;
		var scope = XDataTypeResolver.GetScope(markupNode, context);
		var hasLocalDataType = markupNode.Properties.ContainsKey(XmlName.xDataType);
		ITypeSymbol? ancestorTypeSymbol = null;
		bool isRelativeSourceType = false;
		if (scope.Kind != XDataTypeScopeKind.ExplicitNull && !hasLocalDataType)
			TryGetRelativeSourceSourceType(markupNode, context, out ancestorTypeSymbol, out isRelativeSourceType);
		if (isTemplateBinding && scope.Kind != XDataTypeScopeKind.ExplicitNull && !hasLocalDataType)
		{
			ancestorTypeSymbol = TryGetControlTemplateTargetType(markupNode, context);
			isRelativeSourceType = true;
		}
		ITypeSymbol? xRefSourceType = null;
		ITypeSymbol? xRefBindingContextType = null;
		if (scope.Kind == XDataTypeScopeKind.ExplicitNull)
		{
			// Explicit null disables all compiled-binding inference.
		}
		else if (hasLocalDataType)
		{
			reportDiagnostics &= scope.DeclarationValue is ValueNode
				|| (scope.DeclarationValue is not null && XDataTypeResolver.IsTypeExtension(scope.DeclarationValue));
			XDataTypeResolver.TryGetXDataType(markupNode, context, out dataTypeSymbol, reportDiagnostics);
		}
		else if (ancestorTypeSymbol is not null)
		{
			dataTypeSymbol = ancestorTypeSymbol;
		}

		if (scope.Kind != XDataTypeScopeKind.ExplicitNull && !hasLocalDataType
			&& !isRelativeSourceType && !HasRelativeSourceBinding(markupNode))
		{
			xRefSourceType = TryResolveXReferenceSourceType(markupNode, context, out xRefBindingContextType);
			dataTypeSymbol = xRefSourceType;
			if (dataTypeSymbol is null)
			{
				if (TryGetProperty(markupNode, "Source", out var sourceNode))
				{
					if (sourceNode is ElementNode staticNode
						&& staticNode.XmlType.NamespaceUri is XamlParser.X2006Uri or XamlParser.X2009Uri
						&& staticNode.XmlType.Name is "Static" or "StaticExtension"
						&& context.Variables.TryGetValue(staticNode, out var staticValue)
						&& staticValue.Type.SpecialType != SpecialType.System_Object
						&& staticValue.Type.TypeKind is not (TypeKind.Dynamic or TypeKind.Error))
						dataTypeSymbol = staticValue.Type;
					else if (sourceNode is ElementNode valueNode)
					{
						if (!XDataTypeResolver.TryGetStaticResourceType(valueNode, context, out dataTypeSymbol))
							XDataTypeResolver.TryGetConstructedValueType(valueNode, context, out dataTypeSymbol);
					}
				}
				else
					XDataTypeResolver.TryGetXDataType(markupNode, context, out dataTypeSymbol, reportDiagnostics);
			}
		}

		return new CompiledBindingSource(dataTypeSymbol, ancestorTypeSymbol, isRelativeSourceType, xRefSourceType, xRefBindingContextType);
	}

	internal static bool ProvideValueForTemplateBindingExtension(ElementNode markupNode, IndentedTextWriter writer, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		return ProvideValueForBindingExtension(markupNode, writer, context, isTemplateBinding: true, getNodeValue, out returnType, out value);
	}

	internal static bool ProvideValueForBindingExtension(ElementNode markupNode, IndentedTextWriter writer, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		return ProvideValueForBindingExtension(markupNode, writer, context, isTemplateBinding: false, getNodeValue, out returnType, out value);
	}

	private static bool ProvideValueForBindingExtension(ElementNode markupNode, IndentedTextWriter writer, SourceGenContext context, bool isTemplateBinding, NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		returnType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindingBase")!;
		ITypeSymbol? dataTypeSymbol = null;
		bool bindBackErrorReported = false;

		context.Variables.TryGetValue(markupNode, out ILocalValue? extVariable);

		if (!isTemplateBinding && CompiledBindingMarkup.TryProvideSlimBinding(markupNode, writer, context, out var slimType, out value))
		{
			returnType = slimType;
			return true;
		}

		// When the extension isn't instantiated, convert its property values once and pass them directly.
		var inlinedValues = extVariable is InlinedBindingExtensionValue inlinedExtension
			? BindingExtensionInlining.GetPropertyExpressions(markupNode, inlinedExtension, writer, context)
			: null;

		if (extVariable is not null)
		{
			if (!isTemplateBinding && TryGetProperty(markupNode, "Source", out var parentSource)
				&& parentSource is ValueNode { Value: ParentContextSource parentContext })
			{
				value = "default(global::Microsoft.Maui.Controls.BindingBase)!";
				if (!TryResolveParentContext(markupNode, parentContext, context, out var owner, out var outerType, out _))
					return true; // The Source assignment already reported the diagnostic.

				if ((TryGetProperty(markupNode, "Path", out var pathNode)
						&& pathNode is not ValueNode { Value: string })
					|| (markupNode.CollectionItems.Count > 0
						&& (markupNode.CollectionItems.Count != 1 || markupNode.CollectionItems[0] is not ValueNode { Value: string })))
				{
					context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError,
						LocationHelpers.LocationCreate(context.ProjectItem.RelativePath!, markupNode, "Binding"),
						"'ParentContext' requires a literal binding path."));
					return true;
				}

				var path = GetBindingPath(markupNode);
				var isSelfPath = path.Trim('.', ' ').Length == 0;
				var sourcePath = isSelfPath ? "BindingContext" : $"BindingContext.{path}";
				var parentBinding = new CompiledBindingMarkup(markupNode, sourcePath, extVariable, context)
				{
					ReferencedBindingContextType = outerType,
					IsParentContextBinding = true,
					IsSourceSelfPath = isSelfPath,
					ParentContextPath = path,
				};
				if (parentBinding.TryCompileBinding(owner!.Type, false, out var compiled, out var diagnostic) && compiled is not null)
				{
					value = compiled;
					return true;
				}

				if (!parentBinding.ReportedBindBackError)
					context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError,
						LocationHelpers.LocationCreate(context.ProjectItem.RelativePath!, markupNode, "Binding"),
						$"Cannot compile ParentContext path '{path}': {diagnostic?.GetMessage() ?? "unsupported binding path"}"));
				return true;
			}

			var bindingSource = GetCompiledBindingSource(markupNode, context, isTemplateBinding, reportDiagnostics: true);
			dataTypeSymbol = bindingSource.DataType;
			var ancestorTypeSymbol = bindingSource.AncestorType;
			var isRelativeSourceType = bindingSource.IsRelativeSourceType;
			var xRefSourceType = bindingSource.XReferenceType;
			var xRefBindingContextType = bindingSource.XReferenceBindingContextType;

			// A leading attached property reads from a BindableObject even without an inferred source type.
			var inferredAttachedPropertySource = false;
			if (dataTypeSymbol is null && !isTemplateBinding
				&& GetBindingPath(markupNode).TrimStart('.', ' ').StartsWith("(", StringComparison.Ordinal))
			{
				dataTypeSymbol = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindableObject");
				inferredAttachedPropertySource = dataTypeSymbol is not null;
			}

			if (dataTypeSymbol is not null)
			{
				var path = GetBindingPath(markupNode);
				var compiledBindingMarkup = new CompiledBindingMarkup(markupNode, path, extVariable, context)
				{
					ReferencedBindingContextType = xRefBindingContextType,
					InlinedValues = inlinedValues,
					InferredAttachedPropertySource = inferredAttachedPropertySource,
				};
				if (compiledBindingMarkup.TryCompileBinding(dataTypeSymbol, isTemplateBinding, out string? newBindingExpression, out Diagnostic? propertyNotFoundDiagnostic) && newBindingExpression is not null)
				{
					value = newBindingExpression;
					return true;
				}
				bindBackErrorReported = compiledBindingMarkup.ReportedBindBackError;

				// Emit property-not-found diagnostic when the source type was known at compile time
				// but the binding path doesn't exist on that type. Specifically:
				// - x:DataType bindings: always emit (existing behavior).
				// - AncestorType bindings with a resolved type: emit only when the AncestorType is
				//   sealed. AncestorType matching is an `is`-style check, so the runtime ancestor may
				//   be a derived type that declares the missing property; for unsealed types, absence
				//   on the declared AncestorType doesn't prove the binding is broken. Also suppress
				//   when the AncestorType itself failed to resolve (ancestorTypeSymbol == null), since
				//   no type inference was possible.
				// - x:Reference bindings: emit only for a missing direct property on a known sealed type.
				if (propertyNotFoundDiagnostic is not null
					&& !inferredAttachedPropertySource
					&& (xRefSourceType is null || IsMissingDirectXReferenceProperty(markupNode, xRefSourceType, path, context))
					&& (!isRelativeSourceType || (ancestorTypeSymbol is not null && ancestorTypeSymbol.IsSealed)))
				{
					context.ReportDiagnostic(propertyNotFoundDiagnostic);
				}
			}
		}

		if (!bindBackErrorReported && SetPropertyHelpers.HasBindingPathAwaitOperand(SetPropertyHelpers.ParseBindingExpression(GetBindingPath(markupNode))))
		{
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError,
				LocationHelpers.LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)markupNode, "Binding"),
				"Explicit asynchronous bindings require a resolvable x:DataType and cannot fall back to a string-based binding."));
		}

		// BindBack only exists on compiled bindings; a string-based Binding would silently ignore it
		if (!isTemplateBinding && !bindBackErrorReported && markupNode.Properties.TryGetValue("BindBack", out var bindBackNode))
		{
			var bindBackName = bindBackNode is ValueNode { Value: string bindBackLiteral } ? bindBackLiteral.Trim() : "BindBack";
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.BindBackRequiresBinding, LocationHelpers.LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)bindBackNode, "BindBack"), bindBackName, $"{{Binding {GetBindingPath(markupNode)}}}"));
		}

		// fallback to the string-based binding
		var dataTypeExpression = dataTypeSymbol is not null
			? $"typeof({dataTypeSymbol.ToFQDisplayString()})"
			: "null";

		string expression;
		if (inlinedValues is not null)
		{
			value = CreateBindingFromInlinedValues(inlinedValues, isTemplateBinding);
			return true;
		}
		else if (extVariable != null)
		{
			var source = isTemplateBinding
			? "global::Microsoft.Maui.Controls.RelativeBindingSource.TemplatedParent"
			: $"{extVariable.ValueAccessor}.Source";

			expression = $"new global::Microsoft.Maui.Controls.Binding(" +
			   $"{extVariable.ValueAccessor}.Path, " +
			   $"{extVariable.ValueAccessor}.Mode, " +
			   $"{extVariable.ValueAccessor}.Converter, " +
			   $"{extVariable.ValueAccessor}.ConverterParameter, " +
			   $"{extVariable.ValueAccessor}.StringFormat, " +
			   $"{source}) ";
			if (isTemplateBinding)
			{
				// TemplateBindingExtension doesn't have all the same properties as BindingExtension
				value = expression;
				return true;
			}
			else
			{
				var objectInitializer = new StringBuilder()
					.Append($"{{ UpdateSourceEventName = {extVariable.ValueAccessor}.UpdateSourceEventName, ");
				if (markupNode.HasProperty("ConverterCulture"))
					objectInitializer.Append($"ConverterCulture = {extVariable.ValueAccessor}.ConverterCulture, ");
				objectInitializer
					.Append($"FallbackValue = {extVariable.ValueAccessor}.FallbackValue, ")
					.Append($"TargetNullValue = {extVariable.ValueAccessor}.TargetNullValue }}");

				value = expression + objectInitializer;
				return true;
			}
		}
		else //this is newer sourcegen, dependency first
		{
			if (getNodeValue is null)
				throw new ArgumentNullException(nameof(getNodeValue));

			string path = "\".\"";
			if (markupNode.Properties.TryGetValue(new XmlName(null, "Path"), out var pnode))
				path = getNodeValue(pnode, context.Compilation.GetTypeByMetadataName("System.String")!).ValueAccessor;
			else if (markupNode.CollectionItems.Count == 1)
				path = getNodeValue(markupNode.CollectionItems[0], context.Compilation.GetTypeByMetadataName("System.String")!).ValueAccessor;
			expression = $"new global::Microsoft.Maui.Controls.Binding({path}";
			if (markupNode.Properties.TryGetValue(new XmlName(null, "Mode"), out var modeNode))
				expression += $", mode: {getNodeValue(modeNode, context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindingMode")!).ValueAccessor}"; //FIXME
			if (markupNode.Properties.TryGetValue(new XmlName(null, "Converter"), out var converterNode))
				expression += $", converter: {getNodeValue(converterNode, context.Compilation.GetTypeByMetadataName("System.Object")!).ValueAccessor}";
			if (markupNode.Properties.TryGetValue(new XmlName(null, "ConverterParameter"), out var converterParameterNode))
				expression += $", converterParameter: {getNodeValue(converterParameterNode, context.Compilation.GetTypeByMetadataName("System.Object")!).ValueAccessor}";
			if (markupNode.Properties.TryGetValue(new XmlName(null, "StringFormat"), out var stringFormatNode))
				expression += $", stringFormat:{getNodeValue(stringFormatNode, context.Compilation.GetTypeByMetadataName("System.String")!).ValueAccessor}";
			if (isTemplateBinding)
			{
				expression += $", source:global::Microsoft.Maui.Controls.RelativeBindingSource.TemplatedParent";
			}
			else
			{
				if (markupNode.Properties.TryGetValue(new XmlName(null, "Source"), out var sourceNode))
					expression += $", source: {getNodeValue(sourceNode, context.Compilation.GetTypeByMetadataName("System.String")!).ValueAccessor}";
				expression += ") {";
				if (markupNode.Properties.TryGetValue(new XmlName(null, "UpdateSourceEventName"), out var updateSourceEventNameNode))
					expression += $"UpdateSourceEventName = {getNodeValue(updateSourceEventNameNode, context.Compilation.GetTypeByMetadataName("System.String")!).ValueAccessor}, ";
				if (markupNode.Properties.TryGetValue(new XmlName(null, "ConverterCulture"), out var converterCultureNode))
				{
					if (converterCultureNode is ValueNode { Value: string converterCulture })
					{
						expression += $"ConverterCulture = global::System.Globalization.CultureInfo.GetCultureInfo({SymbolDisplay.FormatLiteral(converterCulture, true)}), ";
					}
					else
					{
						expression += $"ConverterCulture = {getNodeValue(converterCultureNode, context.Compilation.GetTypeByMetadataName("System.Globalization.CultureInfo")!).ValueAccessor}, ";
					}
				}
				if (markupNode.Properties.TryGetValue(new XmlName(null, "FallbackValue"), out var fallbackValueNode))
					expression += $"FallbackValue = {getNodeValue(fallbackValueNode, context.Compilation.GetTypeByMetadataName("System.Object")!).ValueAccessor}, ";
				if (markupNode.Properties.TryGetValue(new XmlName(null, "TargetNullValue"), out var targetNullValueNode))
					expression += $"TargetNullValue = {getNodeValue(targetNullValueNode, context.Compilation.GetTypeByMetadataName("System.Object")!).ValueAccessor}, ";
			}

			expression += "}";
			value = expression;
			return true;
		}
	}

	static string CreateBindingFromInlinedValues(Dictionary<string, string> values, bool isTemplateBinding)
	{
		string Get(string name, string defaultValue) => values.TryGetValue(name, out var v) ? v : defaultValue;

		var source = isTemplateBinding
			? "global::Microsoft.Maui.Controls.RelativeBindingSource.TemplatedParent"
			: Get("Source", "null");
		var expression = new StringBuilder("new global::Microsoft.Maui.Controls.Binding(")
			.Append(Get("Path", "global::Microsoft.Maui.Controls.Binding.SelfPath")).Append(", ")
			.Append(Get("Mode", "global::Microsoft.Maui.Controls.BindingMode.Default")).Append(", ")
			.Append(Get("Converter", "null")).Append(", ")
			.Append(Get("ConverterParameter", "null")).Append(", ")
			.Append(Get("StringFormat", "null")).Append(", ")
			.Append(source).Append(')');

		var initializers = new[] { "UpdateSourceEventName", "ConverterCulture", "FallbackValue", "TargetNullValue" }
			.Where(values.ContainsKey)
			.Select(name => $"{name} = {values[name]}")
			.ToList();
		if (initializers.Count > 0)
			expression.Append(" { ").Append(string.Join(", ", initializers)).Append(" }");

		return expression.ToString();
	}

	static string GetBindingPath(ElementNode node)
	{
		// Try to find Path property - check both null and empty string namespaces
		// as the namespace can vary depending on context (e.g., when x:DataType is present)
		if (node.Properties.TryGetValue(new XmlName(null, "Path"), out var pathNode)
			&& pathNode is ValueNode { Value: string pathValue })
		{
			return pathValue;
		}
		else if (node.Properties.TryGetValue(new XmlName("", "Path"), out pathNode)
			&& pathNode is ValueNode { Value: string pathValue2 })
		{
			return pathValue2;
		}
		else if (node.CollectionItems.Count == 1
			&& node.CollectionItems[0] is ValueNode { Value: string singleCollectionItemValue })
		{
			return singleCollectionItemValue;
		}
		else
		{
			return ".";
		}
	}

	// Checks if the binding has a Source property set to RelativeSource.
	// When a binding uses RelativeSource, the source type is determined at runtime,
	// so we should NOT compile the binding using x:DataType.
	static bool HasRelativeSourceBinding(ElementNode bindingNode)
	{
		if (!TryGetProperty(bindingNode, "Source", out var sourceNode))
			return false;

		if (sourceNode is ElementNode sourceElementNode)
		{
			return sourceElementNode.XmlType.Name is "RelativeSourceExtension"
				or "RelativeSource";
		}

		return false;
	}

	static bool IsMissingDirectXReferenceProperty(ElementNode binding, ITypeSymbol sourceType, string path, SourceGenContext context)
	{
		var propertyName = path.Trim();
		if (!sourceType.IsSealed
			|| !sourceType.Locations.Any(static location => location.IsInMetadata)
			|| !SyntaxFacts.IsValidIdentifier(propertyName)
			|| !TryGetMarkupProperty(binding, "Source", out var sourceNode)
			|| sourceNode is not ElementNode { XmlType.NamespaceUri: XamlParser.X2006Uri or XamlParser.X2009Uri })
			return false;

		// Runtime binding can use custom reflection; a write-only property can also be valid.
		var reflectableType = context.Compilation.GetTypeByMetadataName("System.Reflection.IReflectableType");
		return reflectableType is not null
			&& !sourceType.Implements(reflectableType)
			&& !sourceType.GetAllProperties(propertyName, context).Any();
	}

	// When Source={x:Reference Name} is set on a binding, resolves the referenced element's type
	// by walking namescopes (same logic as ProvideValueForReferenceExtension).
	// Returns null if Source is not an x:Reference or the name cannot be resolved.
	static ITypeSymbol? TryResolveXReferenceSourceType(ElementNode bindingNode, SourceGenContext context, out ITypeSymbol? bindingContextType)
	{
		bindingContextType = null;
		if (!TryGetProperty(bindingNode, "Source", out var sourceNode))
			return null;

		if (sourceNode is not ElementNode refNode)
			return null;

		if (refNode.XmlType.Name is not "ReferenceExtension" and not "Reference")
			return null;

		// Extract the Name from the x:Reference markup
		if (!TryGetMarkupProperty(refNode, "Name", out INode? refNameNode))
		{
			refNameNode = refNode.CollectionItems.Count > 0 ? refNode.CollectionItems[0] : null;
		}

		if (refNameNode is not ValueNode vn || vn.Value is not string name)
			return null;

		// Walk namescopes to find the referenced element's type
		ElementNode? node = bindingNode;
		var currentContext = context;
		while (currentContext is not null && node is not null)
		{
			while (currentContext is not null && !currentContext.Scopes.ContainsKey(node))
				currentContext = currentContext.ParentContext;
			if (currentContext is null)
				break;
			var namescope = currentContext.Scopes[node];
			if (namescope.namesInScope != null && namescope.namesInScope.ContainsKey(name))
			{
				if (FindNamedElementInEnclosingNamescopes(node, name) is ElementNode referencedNode)
					bindingContextType = TryGetBindingContextType(referencedNode, context);
				return namescope.namesInScope[name].Type;
			}
			node = GetParentElement(node);
		}

		return null;
	}

	// The x:DataType describing the referenced element's BindingContext. Only trusted when the element
	// declares x:DataType itself, or inherits it without overriding BindingContext.
	static ITypeSymbol? TryGetBindingContextType(ElementNode referencedNode, SourceGenContext context)
	{
		var scope = XDataTypeResolver.GetScope(referencedNode, context);
		if (scope.Kind != XDataTypeScopeKind.Resolved || scope.CrossedTemplateBoundary)
			return null;

		for (var current = referencedNode; current is not null && current != scope.Declaration; current = GetParentElement(current))
		{
			if (current.Properties.ContainsKey(new XmlName("", "BindingContext"))
				|| current.Properties.ContainsKey(new XmlName(null, "BindingContext"))
				|| current.Properties.ContainsKey(new XmlName(XamlParser.MauiUri, "BindingContext")))
				return null;
		}
		return scope.Type;
	}

	static ElementNode? FindNamedElementInEnclosingNamescopes(ElementNode node, string name)
	{
		for (ElementNode? current = node; current is not null; current = GetParentElement(current))
		{
			current = GetNamescopeRoot(current);
			if (FindNamedElement(current, name) is ElementNode found)
				return found;
		}
		return null;
	}

	static ElementNode GetNamescopeRoot(ElementNode node)
	{
		while (node.XmlType.Name is not ("DataTemplate" or "ControlTemplate") && GetParentElement(node) is ElementNode parent)
			node = parent;
		return node;
	}

	// Finds the element with the given x:Name in the namescope rooted at scopeNode, without entering nested templates.
	static ElementNode? FindNamedElement(ElementNode scopeNode, string name)
	{
		var stack = new Stack<ElementNode>();
		stack.Push(scopeNode);
		while (stack.Count > 0)
		{
			var current = stack.Pop();
			if (current.Properties.TryGetValue(XmlName.xName, out var nameNode) && nameNode is ValueNode { Value: string n } && n == name)
				return current;

			foreach (var child in current.Properties.Values.Concat(current.CollectionItems))
				PushElements(child, stack, scopeNode);
		}
		return null;

		static void PushElements(INode child, Stack<ElementNode> stack, ElementNode scopeNode)
		{
			if (child is ListNode list)
			{
				foreach (var item in list.CollectionItems)
					PushElements(item, stack, scopeNode);
			}
			else if (child is ElementNode element
				&& element.XmlType.Name is not ("DataTemplate" or "ControlTemplate"))
			{
				stack.Push(element);
			}
		}
	}

	// Checks if the binding has a Source property that is a RelativeSource extension
	// with a resolvable AncestorType. If so, returns the already-resolved AncestorType
	// symbol from context.Types (populated earlier by ProvideValueForRelativeSourceExtension).
	// This allows AncestorType bindings to use the compiled (trim-safe) TypedBinding path.
	//
	// Ordering guarantee: RelativeSourceExtension is registered in GetKnownEarlyMarkupExtensions
	// and BindingExtension in GetKnownLateMarkupExtensions (see NodeSGExtensions.cs). Early markup
	// extensions are always resolved before late ones, so context.Types is guaranteed to already
	// contain the AncestorType symbol (if resolvable) by the time this method runs — no re-resolution
	// or ordering fallback is needed here.
	static bool TryGetRelativeSourceSourceType(ElementNode bindingNode, SourceGenContext context, out ITypeSymbol? sourceType, out bool hasRelativeSourceType)
	{
		sourceType = null;
		hasRelativeSourceType = false;

		if (!TryGetProperty(bindingNode, "Source", out var sourceNode))
			return false;

		if (sourceNode is not ElementNode relativeSourceNode
			|| (relativeSourceNode.XmlType.Name != "RelativeSourceExtension"
				&& relativeSourceNode.XmlType.Name != "RelativeSource"))
			return false;

		if (!relativeSourceNode.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var relativeType)
			|| relativeType?.ToFQDisplayString() != "global::Microsoft.Maui.Controls.Xaml.RelativeSourceExtension")
			return false;

		var mode = context.RelativeSourceModes.TryGetValue(relativeSourceNode, out var resolvedMode)
			? resolvedMode
			: GetStringProperty(relativeSourceNode, "Mode");

		if (TryGetProperty(relativeSourceNode, "AncestorType", out var ancestorTypeNode))
		{
			// Don't fall back to inherited x:DataType even when AncestorType fails to resolve.
			hasRelativeSourceType = true;
			if (ancestorTypeNode is null)
				return false;
			return TryResolveTypeNode(ancestorTypeNode!, relativeSourceNode, context, out sourceType);
		}

		if (string.Equals(mode, "Self", StringComparison.Ordinal))
		{
			hasRelativeSourceType = true;
			var target = GetBindingTargetElement(bindingNode);
			if (target is not null && target.XmlType.Name is not ("Setter" or "Style")
				&& target.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var targetType))
			{
				sourceType = targetType;
				return sourceType is not null;
			}

			return false;
		}

		if (string.Equals(mode, "TemplatedParent", StringComparison.Ordinal))
		{
			hasRelativeSourceType = true;
			sourceType = TryGetControlTemplateTargetType(bindingNode, context);
			return sourceType is not null;
		}

		return false;
	}

	static string? GetStringProperty(ElementNode node, string propertyName)
	{
		if (TryGetProperty(node, propertyName, out var value))
			return (value as ValueNode)?.Value as string;

		// The shorthand forms {RelativeSource Self} and {RelativeSource TemplatedParent}
		// store the content-property value in CollectionItems rather than a Mode property.
		if (propertyName == "Mode" && node.CollectionItems.Count == 1)
			return (node.CollectionItems[0] as ValueNode)?.Value as string;

		return null;
	}

	static bool TryGetProperty(ElementNode node, string propertyName, out INode? value)
	{
		if (!node.Properties.TryGetValue(new XmlName("", propertyName), out value)
			&& !node.Properties.TryGetValue(new XmlName(null, propertyName), out value)
			&& !node.Properties.TryGetValue(new XmlName(XamlParser.MauiUri, propertyName), out value))
			return false;
		return value is not null;
	}

	/// <summary>
	/// Returns the element that RelativeSource Self resolves to at runtime, or null when it
	/// can't be determined. MultiBinding children use the element owning the MultiBinding, and
	/// DataTrigger/BindingCondition bindings are cloned onto the element owning the trigger.
	/// </summary>
	static ElementNode? GetBindingTargetElement(ElementNode bindingNode)
	{
		var target = GetParentElement(bindingNode);
		while (target is not null && target.XmlType.Name is "Binding" or "BindingExtension" or "MultiBinding")
			target = GetParentElement(target);

		if (target?.XmlType.Name == "BindingCondition")
		{
			target = GetParentElement(target);
			if (target?.XmlType.Name != "MultiTrigger")
				return null;
		}
		else if (target?.XmlType.Name != "DataTrigger")
			return target;

		// Only triggers declared in an element's own Triggers collection have a known target.
		// Style triggers can be applied to any element.
		var owner = GetParentElement(target);
		if (owner is null || owner.XmlType.Name == "Style")
			return null;
		foreach (var property in owner.Properties)
		{
			if (property.Key.LocalName != "Triggers")
				continue;
			if (property.Value == target
				|| (property.Value is ListNode list && list.CollectionItems.Contains(target)))
				return owner;
		}
		return null;
	}

	static ITypeSymbol? TryGetControlTemplateTargetType(ElementNode node, SourceGenContext context)
	{
		for (var current = GetParentElement(node); current is not null; current = GetParentElement(current))
		{
			if (current.XmlType.Name != "ControlTemplate")
				continue;

			if (!TryGetProperty(current, "TargetType", out var targetTypeNode))
				return null;

			return TryResolveTypeNode(targetTypeNode!, current, context, out var targetType)
				? targetType
				: null;
		}

		return null;
	}

	static bool TryResolveTypeNode(INode typeNode, ElementNode scopeNode, SourceGenContext context, out ITypeSymbol? type)
	{
		if (context.Types.TryGetValue(typeNode, out type))
			return type is not null;

		if (typeNode is ValueNode { Value: string typeName })
		{
			type = XmlTypeExtensions.GetTypeSymbol(typeName, context, scopeNode);
			return type is not null;
		}

		return XDataTypeResolver.TryResolveXDataTypeNode(
			typeNode,
			scopeNode,
			context.Compilation,
			context.XmlnsCache,
			context.TypeCache,
			context,
			out type);
	}

	static ElementNode? GetParentElement(INode node)
	{
		INode? parent = node.Parent;
		while (parent is ListNode listNode)
			parent = listNode.Parent;
		return parent as ElementNode;
	}

	internal static bool ProvideValueForDataTemplateExtension(ElementNode markupNode, IndentedTextWriter writer, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		returnType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.DataTemplate")!;

		if (!TryGetMarkupProperty(markupNode, "TypeName", out INode? typeNameNode)
			&& !markupNode.Properties.TryGetValue(new XmlName(XamlParser.MauiUri, "TypeName"), out typeNameNode)
			&& markupNode.CollectionItems.Count == 1)
			typeNameNode = markupNode.CollectionItems[0];

		if (typeNameNode is not ValueNode vn)
		{
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, null, $"invalid DataTemplate"));
			value = "default";
			return false;
		}

		var typeName = vn.Value as string;
		if (IsNullOrEmpty(typeName))
		{
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, null, $"invalid DataTemplate"));
			value = "default";
			return false;
		}

		XmlType xmlType = TypeArgumentsParser.ParseSingle(typeName, markupNode.NamespaceResolver, markupNode as IXmlLineInfo);
		if (xmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var typeSymbol))
		{
			context.Types[markupNode] = typeSymbol!;
			value = $"new global::Microsoft.Maui.Controls.DataTemplate(typeof({typeSymbol!.ToFQDisplayString()}))";
			return true;
		}

		//fallback to guessing, if it's a clr-namespace
		if (xmlType.NamespaceUri.GetClrNamespace() is var ns && ns is not null)
		{
			value = $"new global::Microsoft.Maui.Controls.DataTemplate(typeof(global::{ns}.{xmlType.Name}))";
			return true;
		}

		context.ReportDiagnostic(Diagnostic.Create(Descriptors.TypeResolution, null, $"{typeName}"));
		value = "default";
		return false;
	}

	internal static bool ProvideValueForReferenceExtension(ElementNode markupNode, IndentedTextWriter writer, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		// should be possible to return the right value, as soon as we no longer use the namescope
		returnType = context.Compilation.ObjectType;
		if (!TryGetMarkupProperty(markupNode, "Name", out INode refNameNode))
			refNameNode = markupNode.CollectionItems[0];
		var name = ((ValueNode)refNameNode).Value as string;

		var node = markupNode;
		var currentcontext = context;
		while (currentcontext is not null && node is not null)
		{
			while (currentcontext is not null && !currentcontext.Scopes.ContainsKey(node))
				currentcontext = currentcontext.ParentContext;
			if (currentcontext is null)
				break;
			var namescope = currentcontext.Scopes[node];
			if (namescope.namesInScope != null && namescope.namesInScope.ContainsKey(name!))
			{
				returnType = namescope.namesInScope[name!].Type;
				value = $"{namescope.namesInScope[name!].ValueAccessor}";
				return true;
			}
			node = GetParentElement(node);
		}

		context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, LocationHelpers.LocationCreate(context.ProjectItem.AdditionalText.Path, (IXmlLineInfo)refNameNode, name ?? string.Empty), $"ReferenceExtension: Name '{name}' not found in any NameScope"));
		value = string.Empty;
		return false; // or throw an exception?
	}

	/// <summary>
	/// Whether <paramref name="node"/> is an <c>{AppThemeBinding}</c> that
	/// <see cref="ProvideValueForAppThemeBindingExtension"/> builds directly, so the
	/// <c>AppThemeBindingExtension</c> instance would never be read and needn't be created.
	/// </summary>
	/// <remarks>
	/// Only <c>{StaticResource}</c> with a literal key, <c>{x:Null}</c>, and literals converted
	/// entirely at build time qualify. Keep the extension if any value could run user code that
	/// observes it as its service target.
	/// The extension isn't an <c>IResourcesProvider</c> or a <c>ResourceDictionary</c>, so dropping it
	/// from a nested <c>{StaticResource}</c>'s parent objects doesn't change the lookup. That slot is
	/// passed as <c>null</c>, so <c>ResourceDictionaryDiagnostics.StaticResourceResolved</c> reports a
	/// <c>null</c> target object (with the <c>AppThemeBindingExtension</c> target property) instead of
	/// an extension instance that nothing else can reach.
	/// </remarks>
	internal static bool CanElideAppThemeBindingExtension(ElementNode node, ITypeSymbol type, SourceGenContext context)
	{
		if (!type.Equals(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.AppThemeBindingExtension"), SymbolEqualityComparer.Default)
			// Incremental Hot Reload output stays unchanged.
			|| context.ProjectItem.EnableIncrementalHotReload
			|| context.ProjectItem.TargetFramework?.StartsWith("netstandard", StringComparison.OrdinalIgnoreCase) == true
			|| node.CollectionItems.Count > 1)
			return false;

		(ITypeSymbol type, ITypeSymbol? converter)? literalTarget = null;
		var hasValue = false;
		foreach (var property in node.Properties)
		{
			if (!string.IsNullOrEmpty(property.Key.NamespaceURI)
				|| property.Key.LocalName is not ("Light" or "Dark" or "Default")
				|| !CanElideValue(property.Value))
				return false;
			hasValue = true;
		}
		if (node.CollectionItems.Count == 1)
		{
			if (!CanElideValue(node.CollectionItems[0]))
				return false;
			hasValue = true;
		}
		return hasValue;

		bool CanElideValue(INode value)
		{
			if (value is ValueNode { Value: string literal })
				return (literalTarget ??= GetAppThemeBindingLiteralTarget(node, context)) is { } target
					&& NodeSGExtensions.CanCompileLiteral(literal, target.type, target.converter, context);

			if (value is not ElementNode element
				|| !element.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var valueType)
				|| valueType is null)
				return false;
			if (valueType.Equals(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.NullExtension"), SymbolEqualityComparer.Default))
				return element.Properties.Count == 0 && element.CollectionItems.Count == 0;
			return TryGetDeferredStaticResourceExtension(element, valueType, context, out _);
		}
	}

	static (ITypeSymbol type, ITypeSymbol? converter)? GetAppThemeBindingLiteralTarget(ElementNode node, SourceGenContext context)
	{
		if (node.Parent is not ElementNode parent)
			return null;

		// Values are created bottom-up, so the parent local usually isn't available yet.
		// A factory can return a different type, whose property may have a custom converter.
		ITypeSymbol parentType;
		if (context.Variables.TryGetValue(parent, out var parentVar))
			parentType = parentVar.Type;
		else if (parent is RootNode)
			parentType = context.RootType;
		else
		{
			if (parent.Properties.ContainsKey(XmlName.xFactoryMethod)
				|| !parent.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var declaredType)
				|| declaredType is null)
				return null;
			parentType = declaredType;
		}

		// Don't infer a target from the declaration of a markup extension or other value provider.
		var isSetter = parentType.Equals(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Setter"), SymbolEqualityComparer.Default);
		if (!isSetter
			&& (!parentType.InheritsFrom(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindableObject")!, context)
				|| parentType.IsValueProvider(context, out _, out _, out _, out _)))
			return null;

		var (bindableProperty, propertyType) = GetAppThemeBindingTarget(node, parentType, context);
		if (bindableProperty is not null)
			return bindableProperty.GetBPTypeAndConverter(context);

		// If the setter target isn't known yet, Setter.Value's object type says nothing about its converter.
		return !isSetter && propertyType is not null ? (propertyType, NodeSGExtensions.GetTypeConverter(propertyType)) : null;
	}

	static (IFieldSymbol? bindableProperty, ITypeSymbol? propertyType) GetAppThemeBindingTarget(
		ElementNode node, ITypeSymbol parentType, SourceGenContext context, IXmlLineInfo? lineInfo = null)
	{
		if (!node.TryGetPropertyName(node.Parent, out var propertyName))
			return default;

		var localName = propertyName.LocalName;
		IFieldSymbol? bindableProperty;
		if (node.Parent is ElementNode setter && setter.XmlType.IsOfAnyType("Setter")
			&& localName == "Value"
			&& setter.Properties.TryGetValue("Property", out var setterPropertyNode)
			&& setterPropertyNode is ValueNode bindablePropertyNode)
		{
			bindableProperty = bindablePropertyNode.GetBindableProperty(context);
		}
		else
		{
			bindableProperty = parentType.GetBindableProperty(propertyName.NamespaceURI, ref localName, out _, context, lineInfo);
		}

		return (bindableProperty, parentType.GetAllProperties(localName, context).FirstOrDefault()?.Type);
	}

	/// <summary>
	/// Provides value for AppThemeBindingExtension by generating an AppThemeBinding instance
	/// with Light, Dark, and Default properties set based on the markup extension's properties.
	/// </summary>
	internal static bool ProvideValueForAppThemeBindingExtension(ElementNode node, IndentedTextWriter writer, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		// AppThemeBinding is internal on netstandard; let the generic markup-extension path call
		// AppThemeBindingExtension.ProvideValue instead of generating an inaccessible constructor call.
		if (context.ProjectItem.TargetFramework?.StartsWith("netstandard", StringComparison.OrdinalIgnoreCase) == true)
		{
			returnType = null;
			value = string.Empty;
			return false;
		}

		returnType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.AppThemeBinding")!;

		if (getNodeValue is null)
		{
			// Fallback when we don't have getNodeValue - shouldn't happen in normal flow
			value = string.Empty;
			return false;
		}

		// Get the target property type for type conversion
		var parentVar = node.Parent is { } parent && context.Variables.TryGetValue(parent, out var pv) ? pv : null;
		var (bpFieldSymbol, clrPropertyType) = parentVar is null ? default : GetAppThemeBindingTarget(node, parentVar.Type, context, node);
		var propertyType = bpFieldSymbol?.GetBPTypeAndConverter(context)?.type ?? clrPropertyType ?? context.Compilation.ObjectType;

		// Helper to get value from node - handles both ValueNode (direct conversion) and ElementNode (via getNodeValue)
		string? GetNodeValueString(INode? targetNode)
		{
			if (targetNode is null)
				return null;

			if (targetNode is ValueNode vn)
			{
				// For ValueNode, convert directly using the property type
				if (bpFieldSymbol is not null)
					return vn.ConvertTo(bpFieldSymbol, writer, context, parentVar);
				return vn.ConvertTo(propertyType, writer, context, parentVar);
			}
			else if (targetNode is ElementNode)
			{
				// For ElementNode, use getNodeValue to get the variable reference
				var local = getNodeValue(targetNode, propertyType);
				return local.ValueAccessor;
			}

			return null;
		}

		// Extract Light, Dark, and Default values from the markup extension
		string? lightValue = null;
		string? darkValue = null;
		string? defaultValue = null;

		// Check for Default property (can be in CollectionItems as it's the ContentProperty)
		if (TryGetMarkupProperty(node, "Default", out INode? defaultNode)
			|| (node.CollectionItems.Count == 1 && (defaultNode = node.CollectionItems[0]) != null))
		{
			defaultValue = GetNodeValueString(defaultNode);
		}

		// Check for Light property
		if (TryGetMarkupProperty(node, "Light", out INode? lightNode))
		{
			lightValue = GetNodeValueString(lightNode);
		}

		// Check for Dark property
		if (TryGetMarkupProperty(node, "Dark", out INode? darkNode))
		{
			darkValue = GetNodeValueString(darkNode);
		}

		// At least one value must be set
		if (lightValue is null && darkValue is null && defaultValue is null)
		{
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError,
				LocationHelpers.LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)node, ""),
				"AppThemeBindingExtension requires a non-null value to be specified for at least one theme or Default"));
			value = string.Empty;
			return false;
		}

		// Build the AppThemeBinding initialization expression
		var parts = new List<string>();

		if (lightValue is not null)
			parts.Add($"Light = {lightValue}");

		if (darkValue is not null)
			parts.Add($"Dark = {darkValue}");

		if (defaultValue is not null)
			parts.Add($"Default = {defaultValue}");

		value = $"new global::Microsoft.Maui.Controls.AppThemeBinding {{ {string.Join(", ", parts)} }}";
		return true;
	}

	internal static bool ProvideValueForStaticResourceExtension(ElementNode node, IndentedTextWriter writer, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		// If the resource is defined locally, we can return the value directly
		var eNode = (node as ElementNode)!;

		if (!TryGetMarkupProperty(eNode, "Key", out INode? keyNode) && eNode.CollectionItems.Count != 0)
			keyNode = eNode.CollectionItems[0];

		if (keyNode is not ValueNode keyValueNode)
		{
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, LocationHelpers.LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)node, ""), "StaticResourceExtension: Key must be a string literal"));
			returnType = context.Compilation.ObjectType;
			value = string.Empty;
			return false;
		}

		var key = (string)keyValueNode.Value;
		var resource = GetResourceNode(eNode, context, key);

		// Try to find the variable in current context or parent contexts (for lambda context)
		ILocalValue? variable = null;
		if (resource != null)
		{
			var ctx = context;
			while (ctx != null && variable == null)
			{
				if (ctx.Variables.TryGetValue(resource, out var v))
					variable = v;
				ctx = ctx.ParentContext;
			}
		}

		if (resource is null || variable is null)
		{
			// Resource not in Variables - might be a lazy resource
			var lazyResource = GetResourceNodeIncludingLazy(eNode, context, key);
			if (lazyResource != null
				&& lazyResource.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var lazyType)
				&& lazyType != null)
			{
				// Find the Resources property accessor by walking up to find the element with Resources
				var resourcesAccessor = GetResourcesAccessor(eNode, context, lazyResource);
				if (resourcesAccessor != null)
				{
					// For markup extensions, use the return type of ProvideValue (stored in the dictionary)
					// not the declaring type of the markup extension itself
					ITypeSymbol actualType = lazyType;
					if (lazyType.IsValueProvider(context, out var provideValueReturnType, out _, out _, out _))
					{
						actualType = provideValueReturnType;
					}

					returnType = actualType;
					value = $"({actualType.ToFQDisplayString()}){resourcesAccessor}[\"{key}\"]";
					return true;
				}
			}

			// Not defined in this file: a Generic.xaml resource nothing can hide is resolved at build time.
			if (TryProvideGenericStaticResource(eNode, key, context, out var genericType, out value))
			{
				returnType = genericType;
				return true;
			}

			// Not defined in this file (or not resolvable at compile time): look it up at runtime.
			return TryProvideRuntimeStaticResource(eNode, key, context, out returnType, out value);
		}

		if (variable is ILocalValue localVar && !localVar.Type.Equals(context.Compilation.GetTypeByMetadataName("System.String")!, SymbolEqualityComparer.Default))
		{
			returnType = localVar.Type;
			value = localVar.ValueAccessor;
			return true;
		}

		//if the resource is a string, try to convert it
		if (resource.CollectionItems.Count == 1 && resource.CollectionItems[0] is ValueNode vn && vn.Value is string)
		{
			if (node.TryGetPropertyName(node.Parent, out XmlName propertyName) && context.Variables.TryGetValue(node.Parent, out ILocalValue parentVar))
			{
				var localName = propertyName.LocalName;
				var bpFieldSymbol = parentVar.Type.GetBindableProperty(propertyName.NamespaceURI, ref localName, out System.Boolean attached, context, node as IXmlLineInfo);
				var extensionProperty = bpFieldSymbol == null ? SetPropertyHelpers.FindExtensionProperty(parentVar.Type, propertyName, node, context) : null;
				var propertySymbol = extensionProperty ?? parentVar.Type.GetAllProperties(localName, context).FirstOrDefault();
				var typeandconverter = bpFieldSymbol?.GetBPTypeAndConverter(context);

				var propertyType = typeandconverter?.type ?? propertySymbol?.Type;
				var converter = typeandconverter?.converter;

				// If no converter from BP, check the property's TypeConverter attribute
				if (converter == null && propertySymbol != null)
				{
					List<AttributeData> attributes = [.. propertySymbol.GetAttributes(), .. propertyType!.GetAttributes()];
					converter = attributes.FirstOrDefault(ad => ad.AttributeClass?.ToString() == "System.ComponentModel.TypeConverterAttribute")?.ConstructorArguments[0].Value as ITypeSymbol;
				}

				if (propertyType == null)
				{
					//no member to convert the resource to, let the assignment report it
					returnType = context.Compilation.ObjectType;
					value = string.Empty;
					return false;
				}

				if (propertyType.Equals(context.Compilation.GetSpecialType(SpecialType.System_String), SymbolEqualityComparer.Default))
				{
					value = $"\"{vn.Value}\"";
					returnType = context.Compilation.GetSpecialType(SpecialType.System_String);
					return true;
				}
				try
				{
					value = vn.ConvertTo(propertyType!, converter, writer, context, parentVar, extensionProperty is not null ? node : null);
				}
				catch (Exception)
				{
					//shouldn't happen, but does
					value = string.Empty;
					returnType = context.Compilation.ObjectType;
					return false;
				}
				returnType = propertyType;
				return true;
			}
		}

		// If we get here and getNodeValue is provided, use it as fallback
		if (getNodeValue != null)
		{
			var lvalue = getNodeValue(resource, context.Compilation.ObjectType);
			value = lvalue.ValueAccessor;
			returnType = lvalue.Type;
			return true;
		}

		//Fallback to runtime resolution of StaticResource
		returnType = context.Compilation.ObjectType;
		value = string.Empty;
		return false;
	}

	/// <summary>
	/// Returns an expression that creates a <c>StaticResourceExtension</c> on demand, for a
	/// <c>{StaticResource}</c> with a literal key. <see cref="ProvideValueForStaticResourceExtension"/>
	/// resolves those without the extension instance, so allocating it up front is wasted.
	/// </summary>
	internal static bool TryGetDeferredStaticResourceExtension(ElementNode node, ITypeSymbol type, SourceGenContext context, out string accessor)
	{
		accessor = string.Empty;
		var extensionType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.StaticResourceExtension");
		if (!type.Equals(extensionType, SymbolEqualityComparer.Default)
			|| context.ProjectItem.EnableIncrementalHotReload
			|| context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.Internals.StaticResourceResolver") is null)
			return false;

		INode? keyNode = null;
		foreach (var property in node.Properties)
		{
			if (property.Key.LocalName != "Key" || keyNode is not null)
				return false;
			keyNode = property.Value;
		}
		if (node.CollectionItems.Count > 1 || node.CollectionItems.Count == 1 && keyNode is not null)
			return false;
		keyNode ??= node.CollectionItems.Count == 1 ? node.CollectionItems[0] : null;
		if (keyNode is not ValueNode { Value: string key })
			return false;

		accessor = $"new {extensionType!.ToFQDisplayString()} {{ Key = {SymbolDisplay.FormatLiteral(key, true)} }}";
		return true;
	}

	/// <summary>
	/// Returns the shared instance (<c>ConverterHelper.GetInstance&lt;T&gt;()</c>) of a converter element that is the
	/// <c>Converter</c> of a binding and sets nothing, such as <c>&lt;Binding.Converter&gt;&lt;local:MyConverter /&gt;&lt;/Binding.Converter&gt;</c>
	/// or <c>Converter={local:MyConverter}</c>, instead of creating a converter for every binding. This assumes that such a
	/// converter has no state, so its instances are interchangeable; a converter that sets a property, has a name or is a
	/// resource keeps its own instance.
	/// </summary>
	internal static bool TryGetSharedConverter(ElementNode node, ITypeSymbol type, SourceGenContext context, out string accessor)
	{
		accessor = string.Empty;
		var compilation = context.Compilation;
		if (context.ProjectItem.EnableIncrementalHotReload
			|| node.Properties.Count > 0 || node.CollectionItems.Count > 0
			|| node.Parent is not ElementNode parent
			|| !parent.Properties.Any(property => property.Key.LocalName == "Converter" && ReferenceEquals(property.Value, node))
			|| !parent.XmlType.TryResolveTypeSymbol(null, compilation, context.XmlnsCache, context.TypeCache, out var parentType)
			|| !SymbolEqualityComparer.Default.Equals(parentType, compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.BindingExtension"))
			|| compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Internals.ConverterHelper") is null
			|| compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.IValueConverter") is not { } converterInterface
			|| type is not INamedTypeSymbol { TypeKind: TypeKind.Class, IsAbstract: false, IsStatic: false } converterType
			|| !converterType.AllInterfaces.Contains(converterInterface, SymbolEqualityComparer.Default)
			|| !converterType.InstanceConstructors.Any(ctor => ctor.Parameters.Length == 0 && ctor.DeclaredAccessibility == Accessibility.Public)
			|| converterType.GetMembers().Any(member => member is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true })
			|| !compilation.IsSymbolAccessibleWithin(converterType, compilation.Assembly)
			|| converterType.IsValueProvider(context, out _, out _, out _, out _))
			return false;

		accessor = $"global::Microsoft.Maui.Controls.Internals.ConverterHelper.GetInstance<{converterType.ToFQDisplayString()}>()";
		return true;
	}

	/// <summary>
	/// The idioms <c>OnIdiom&lt;T&gt;</c>'s implicit operator checks, in its order. Properties not listed
	/// here fall back to <c>Default</c>.
	/// </summary>
	static readonly string[] s_onIdiomIdioms = ["Tablet", "Desktop", "TV", "Watch", "Phone"];

	/// <summary>
	/// Selects the value of an <c>OnIdiom&lt;T&gt;</c> that <see cref="InferOnIdiomTypeArgumentsVisitor"/>
	/// created from an <c>{OnIdiom}</c> property value, instead of allocating the wrapper and unwrapping
	/// it when the property is set. The selection mirrors <c>OnIdiom&lt;T&gt;</c>'s implicit operator.
	/// </summary>
	internal static bool TryProvideValueForInferredOnIdiom(ElementNode node, ITypeSymbol type, SourceGenContext context, out ITypeSymbol valueType, out string value)
	{
		valueType = null!;
		value = string.Empty;

		// Only the inferred wrapper is replaced. An explicit <OnIdiom x:TypeArguments=...> can be a
		// resource or an object-typed value whose consumers may observe the wrapper.
		if (node.XmlType.TypeArguments is not { Count: 1 } typeArguments
			|| typeArguments[0].NamespaceUri != InferOnIdiomTypeArgumentsVisitor.InferredTypeArgumentNamespace
			|| type is not INamedTypeSymbol { IsGenericType: true } namedType
			|| namedType.TypeArguments.Length != 1
			|| !namedType.OriginalDefinition.Equals(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.OnIdiom`1"), SymbolEqualityComparer.Default)
			|| node.CollectionItems.Count != 0
			|| context.ProjectItem.EnableIncrementalHotReload
			|| context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Devices.DeviceInfo") is null)
			return false;

		// A shared style's setter selects its idiom when applied, not when created.
		if (node.Parent is ElementNode parent
			&& parent.XmlType.IsOfAnyType("Setter")
			&& node.TryGetPropertyName(parent, out var propertyName)
			&& propertyName.LocalName == "Value")
			return false;

		var targetType = namedType.TypeArguments[0];
		var values = new Dictionary<string, ValueNode>(StringComparer.Ordinal);
		foreach (var property in node.Properties)
		{
			// Expressions must stay in the property-setting pass, after named fields have been assigned.
			if (!InferOnIdiomTypeArgumentsVisitor.ValueProperties.Contains(property.Key.LocalName) || property.Value is not ValueNode { Value: string } valueNode)
				return false;
			values[property.Key.LocalName] = valueNode;
		}

		var converter = targetType.GetAttributes()
			.FirstOrDefault(attribute => attribute.AttributeClass?.ToString() == "System.ComponentModel.TypeConverterAttribute")
			?.ConstructorArguments[0].Value as ITypeSymbol;
		string Convert(ValueNode valueNode) => valueNode.ConvertTo(targetType, converter, context.Writer, context);

		var arms = new List<string>();
		foreach (var idiom in s_onIdiomIdioms)
		{
			if (values.TryGetValue(idiom, out var idiomValue))
				arms.Add($"var __idiom when __idiom == global::Microsoft.Maui.Devices.DeviceIdiom.{idiom} => {Convert(idiomValue)},");
		}
		var fallback = values.TryGetValue("Default", out var defaultValue)
			? Convert(defaultValue)
			: targetType.IsValueType ? "default" : "default!";

		valueType = targetType;
		value = arms.Count == 0
			? fallback
			: $"global::Microsoft.Maui.Devices.DeviceInfo.Idiom switch {{ {string.Join(" ", arms)} _ => {fallback} }}";
		return true;
	}

	/// <summary>
	/// Resolves a <c>{StaticResource}</c> to the application's Generic.xaml at build time. At runtime the lookup checks
	/// the objects of this file before Generic.xaml, so the shortcut only applies when the local owners can be
	/// analyzed and don't declare the key. The resolver still guards against local dictionaries created at runtime
	/// and checks merge targets and application resources before looking in Generic.xaml.
	/// </summary>
	static bool TryProvideGenericStaticResource(ElementNode node, string key, SourceGenContext context, out ITypeSymbol returnType, out string value)
	{
		returnType = context.Compilation.ObjectType;
		value = string.Empty;

		if (context.GenericResources is not { } generic)
			return false;

		var info = generic.Info;
		if (!generic.TryGetGenericResource(key, out var resource))
		{
			if (info.Enabled && generic.IsApplicationResource(key))
				context.ReportDiagnostic(Diagnostic.Create(Descriptors.ApplicationResourceCouldBeGeneric, LocationHelpers.LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)node, key), key));
			return false;
		}

		if (!info.Enabled
			|| generic.IsApplicationResource(key)
			|| resource.NamespaceUri is null
			|| resource.TypeName is null
			|| context.ProjectItem.EnableIncrementalHotReload
			|| context.ProjectItem.IsGeneric)
			return false;

		var resourceDictionaryType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.ResourceDictionary");
		if (resourceDictionaryType is null || context.RootType.InheritsFrom(resourceDictionaryType, context))
			return false;

		for (var ancestor = node.Parent; ancestor is not null; ancestor = ancestor.Parent)
		{
			// A dictionary supplied by a local Resources property can contain keys not visible to the direct scan.
			if (ancestor is ElementNode owner && owner.Properties.Keys.Any(static property => property.LocalName == "Resources"))
				return false;
		}

		var cancellationToken = context.SourceProductionContext.CancellationToken;
		if (generic.ModifiesResourcesInCode(context.RootType, context.Compilation, cancellationToken))
			return false;
		foreach (var parent in node.ParentObjects(context))
		{
			if (generic.ModifiesResourcesInCode(parent.Type, context.Compilation, cancellationToken))
				return false;
		}

		if (!new XmlType(resource.NamespaceUri, resource.TypeName, null).TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var resourceSymbol)
			|| resourceSymbol is null)
			return false;
		ITypeSymbol resourceType = resourceSymbol;
		if (resourceSymbol.IsValueProvider(context, out var providedType, out _, out _, out _))
			resourceType = providedType;
		if (resourceType.SpecialType == SpecialType.System_Object)
			return false;

		// Only conversions the generated cast performs; anything else keeps the runtime conversion.
		var (bpFieldSymbol, propertySymbol, extensionProperty) = node.GetValueTargetMembers(context);
		var targetType = bpFieldSymbol?.GetBPTypeAndConverter(context)?.type ?? propertySymbol?.Type;
		if (targetType is null || targetType.TypeKind is TypeKind.Dynamic or TypeKind.TypeParameter)
			return false;
		var conversion = context.Compilation.ClassifyCommonConversion(resourceType, targetType);
		if (!(conversion.IsIdentity || conversion is { IsReference: true, IsImplicit: true })
			|| context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.Internals.StaticResourceResolver") is not { } resolver
			|| resolver.GetMembers("TryResolveGeneric").IsEmpty
			|| !TryProvideRuntimeStaticResource(node, key, context, out _, out var runtimeValue))
			return false;

		var target = targetType.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToFQDisplayString();
		var resolved = NamingHelpers.CreateUniqueVariableName(context, context.Compilation.ObjectType);
		var parentsExpression = GetStaticResourceParentObjectsExpression(node, context);
		var tryResolve = $"{resolver.ToFQDisplayString()}.TryResolveGeneric({SymbolDisplay.FormatLiteral(key, true)}, {parentsExpression}, typeof({target}), out var {resolved})";
		if (bpFieldSymbol is not null || extensionProperty is not null)
		{
			// A runtime override may need the bindable or extension property's converter.
			value = $"({tryResolve} ? {resolved} : {runtimeValue})";
			return true;
		}

		returnType = targetType;
		value = $"({tryResolve} ? ({target}){resolved}! : ({target}){runtimeValue})";
		return true;
	}

	/// <summary>
	/// Emits a direct <c>StaticResourceResolver.Resolve</c> call. It walks the same objects as
	/// <c>StaticResourceExtension.ProvideValue</c> without allocating a service provider, a value
	/// target provider or the extension, and without reflecting over the target property.
	/// </summary>
	static bool TryProvideRuntimeStaticResource(ElementNode node, string key, SourceGenContext context, out ITypeSymbol returnType, out string value)
	{
		returnType = context.Compilation.ObjectType;
		value = string.Empty;

		// Incremental Hot Reload keeps the service provider path: edits must not add the synthesized
		// lambdas and inline array types this emits to Edit-and-Continue deltas.
		if (context.ProjectItem.EnableIncrementalHotReload)
			return false;

		var resolver = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.Internals.StaticResourceResolver");
		if (resolver is null)
			return false;

		var parentsExpression = GetStaticResourceParentObjectsExpression(node, context);

		string targetArguments;
		var (bpFieldSymbol, propertySymbol, extensionProperty) = node.GetValueTargetMembers(context);
		if (bpFieldSymbol is not null)
			targetArguments = bpFieldSymbol.ToFQDisplayString();
		else if (propertySymbol is not null && GetTypeOfExpression(propertySymbol.Type) is string propertyType)
		{
			var propertyInfo = extensionProperty is not null
				? ServiceProviderExtensions.GetExtensionPropertyInfo(extensionProperty)
				: $"typeof({propertySymbol.ContainingSymbol.ToFQDisplayString()}).GetProperty({SymbolDisplay.FormatLiteral(propertySymbol.Name, true)})";
			targetArguments = $"{propertyType}, static () => {propertyInfo}";
		}
		else
			targetArguments = "(global::System.Type?)null, null";

		var rootVar = context.Variables.FirstOrDefault(kvp => kvp.Key is SGRootNode).Value;
		var lineInfo = (IXmlLineInfo)node;
		var (line, position) = lineInfo.HasLineInfo() ? (lineInfo.LineNumber, lineInfo.LinePosition) : (0, 0);

		// Match the nullable-oblivious IMarkupExtension.ProvideValue path this replaces.
		// A null result must still reach the target (for example, deferred Style.BasedOn).
		value = $"{resolver.ToFQDisplayString()}.Resolve({SymbolDisplay.FormatLiteral(key, true)}, {parentsExpression}, {targetArguments}, {rootVar?.ValueAccessor ?? "this"}, {line}, {position})!";
		return true;

		static string? GetTypeOfExpression(ITypeSymbol type)
		{
			if (type.TypeKind is TypeKind.Pointer or TypeKind.FunctionPointer or TypeKind.TypeParameter or TypeKind.Error || type.SpecialType == SpecialType.System_Void)
				return null;
			if (type.TypeKind == TypeKind.Dynamic)
				return "typeof(object)";
			if (type.IsReferenceType)
				type = type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
			return $"typeof({type.ToFQDisplayString()})";
		}
	}

	static string GetStaticResourceParentObjectsExpression(ElementNode node, SourceGenContext context)
	{
		var parents = string.Join(", ", node.ParentObjects(context).Select(v => v.ValueAccessor));
		// A collection expression lets the compiler pass the parents on the stack.
		return parents.Length == 0 ? "[null]" : $"[{parents}]";
	}

	/// <summary>
	/// Gets the Resources property accessor for an element containing a resource.
	/// Walks up the tree to find which element owns the ResourceDictionary.
	/// Also checks parent contexts for lazy resources inside lambdas.
	/// </summary>
	static string? GetResourcesAccessor(ElementNode en, SourceGenContext context, ElementNode resourceNode)
	{
		var n = en;
		while (n != null)
		{
			if (n.Properties.TryGetValue(new XmlName(XamlParser.MauiUri, "Resources"), out var resourcesNode))
			{
				// Check if this Resources node contains our resource
				bool containsResource = false;
				if (resourcesNode is ElementNode irn && irn == resourceNode)
					containsResource = true;
				else if (resourcesNode is ListNode lr && lr.CollectionItems.Contains(resourceNode))
					containsResource = true;
				else if (resourcesNode is ElementNode rd && rd.XmlType.Name == "ResourceDictionary" && rd.CollectionItems.Contains(resourceNode))
					containsResource = true;

				if (containsResource)
				{
					// Check current context and parent contexts for the variable
					var ctx = context;
					while (ctx != null)
					{
						if (ctx.Variables.TryGetValue(n, out var ownerVar))
						{
							return $"{ownerVar.ValueAccessor}.Resources";
						}
						ctx = ctx.ParentContext;
					}
				}
			}

			var np = n.Parent;
			if (np is ElementNode pen)
				n = pen;
			else if (np is ListNode lnp && lnp.Parent is ElementNode elnp)
				n = elnp;
			else
				n = null;
		}
		return null;
	}

	//FIXME this could be smarter and look into merged RDs
	static ElementNode? GetResourceNode(ElementNode en, SourceGenContext context, string key)
		=> GetResourceNodeCore(en, context, key, requireInVariables: true);

	internal static ElementNode? GetResourceNodeIncludingLazy(ElementNode en, SourceGenContext context, string key, bool includeImplicitStyles = false)
		=> GetResourceNodeCore(en, context, key, requireInVariables: false, includeImplicitStyles);

	static ElementNode? GetResourceNodeCore(ElementNode en, SourceGenContext context, string key, bool requireInVariables, bool includeImplicitStyles = false)
	{
		bool MatchesKey(ElementNode resource)
		{
			if (requireInVariables && !IsInAnyContextVariables(resource, context))
				return false;
			if (resource.Properties.TryGetValue(XmlName.xKey, out var keyNode))
				return keyNode is ValueNode { Value: string explicitKey } && explicitKey == key;
			return includeImplicitStyles && resource.IsStyle(context)
				&& !resource.Properties.ContainsKey(new XmlName("", "Class"))
				&& SetPropertyHelpers.GetStyleTargetType(resource, context, reportDiagnostics: false) is { IsGenericType: false } target
				&& target.GetMetadataFullName() == key;
		}

		var n = en;
		while (n != null)
		{
			if (!n.Properties.TryGetValue(new XmlName(XamlParser.MauiUri, "Resources"), out var resourcesNode))
			{
				n = GetResourceScopeParent(n);
				continue;
			}
			//single resource in <Resources>
			if (resourcesNode is ElementNode irn && MatchesKey(irn))
			{
				return irn;
			}
			//multiple resources in <Resources>
			else if (resourcesNode is ListNode lr)
			{
				foreach (var rn in lr.CollectionItems)
				{
					if (rn is ElementNode irn2 && MatchesKey(irn2))
					{
						return irn2 as ElementNode;
					}
				}
			}
			//explicit ResourceDictionary in Resources
			else if (resourcesNode is ElementNode resourceDictionary
					&& resourceDictionary.XmlType.Name == "ResourceDictionary")
			{
				foreach (var rn in resourceDictionary.CollectionItems)
				{
					if (rn is ElementNode irn3
						&& irn3.XmlType.Name != "OnPlatform"
						&& MatchesKey(irn3))
					{
						return irn3 as ElementNode;
					}
				}
			}

			n = GetResourceScopeParent(n);
		}
		return null;
	}

	static ElementNode? GetResourceScopeParent(ElementNode node) =>
		node.Parent is ListNode list ? list.Parent as ElementNode : node.Parent as ElementNode;

	/// <summary>
	/// Checks if a node is in the Variables dictionary of any context in the parent chain.
	/// This handles lambda contexts where variables are in parent context.
	/// </summary>
	static bool IsInAnyContextVariables(INode node, SourceGenContext context)
	{
		var ctx = context;
		while (ctx != null)
		{
			if (ctx.Variables.ContainsKey(node))
				return true;
			ctx = ctx.ParentContext;
		}
		return false;
	}
}