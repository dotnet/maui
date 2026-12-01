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
	public static bool ProvideValueForNullExtension(ElementNode markupNode, IndentedTextWriter writer, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		returnType = context.Compilation.ObjectType;
		value = "(object)null!";
		return true;
	}

	public static bool ProvideValueForStaticExtension(ElementNode markupNode, IndentedTextWriter writer, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		returnType = context.Compilation.ObjectType;
		if (!markupNode.Properties.TryGetValue(new XmlName("", "Member"), out INode ntype)
			&& !markupNode.Properties.TryGetValue(new XmlName(null, "Member"), out ntype))
		{
			if (markupNode.CollectionItems.Count == 0)
				throw new XamlParseException("Syntax for x:Static is [Member=][prefix:]typeName.staticMemberName", markupNode as IXmlLineInfo);

			ntype = markupNode.CollectionItems[0];
		}

		var member = (ntype as ValueNode)?.Value as string;

		if (IsNullOrEmpty(member) || !member!.Contains("."))
		{
			//FIXME
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, null));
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

			//FIXME
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, null, $"Type not found {typename}"));
			value = string.Empty;
			return false;
		}
		
		var field = typeSymbol!.GetAllFields(membername, context).FirstOrDefault(f => f.IsStatic);
		var property = typeSymbol!.GetAllProperties(membername, context).FirstOrDefault(p => p.IsStatic);

		//TODO handle enums, or contstants
		if (field == null && property == null)
		{
			//FIXME
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, null, "Member not found"));
			value = string.Empty;
			return false;
		}
		if (field != null)
		{
			returnType = field.Type;
			context.Types[markupNode] = returnType;
			value = field.ToFQDisplayString();
			return true;
		}
		if (property != null)
		{
			returnType = property.Type;
			context.Types[markupNode] = returnType;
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

		if (!node.Properties.TryGetValue(new XmlName("", "TypeName"), out INode? typeNameNode)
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

		var modeStr = GetRelativeSourceMode(markupNode);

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

	public static bool ProvideValueForDynamicResourceExtension(ElementNode markupNode, IndentedTextWriter writer, SourceGenContext context,  NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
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
			throw new Exception(); //FIXME report diagnostic
								   // throw new BuildException(BuildExceptionCode.StyleSheetSourceOrContent, node, null);

		if (sourceNode == null && styleNode == null)
			throw new Exception(); //FIXME report diagnostic
								   // throw new BuildException(BuildExceptionCode.StyleSheetNoSourceOrContent, node, null);

		if (styleNode != null && styleNode is not ValueNode)
			throw new Exception(); //FIXME report diagnostic
								   // throw new BuildException(BuildExceptionCode.StyleSheetStyleNotALiteral, node, null);

		if (sourceNode != null && sourceNode is not ValueNode)
			throw new Exception(); //FIXME report diagnostic
								   // throw new BuildException(BuildExceptionCode.StyleSheetSourceNotALiteral, node, null);

		if (styleNode != null)
		{
			// Escape quotes for verbatim string literal (@"") by doubling them
			var styleContent = ((styleNode as ValueNode)!.Value as string)?.Replace("\"", "\"\"") ?? "";
			value = $"global::Microsoft.Maui.Controls.StyleSheets.StyleSheet.FromString(@\"{styleContent}\")";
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

			// Resolve the path at generation time: the runtime helpers used by XamlC are internal to Controls.
			// The root path matches the XamlResourceId path generated for this XAML file.
			var rootTargetPath = (context.ProjectItem.RelativePath ?? string.Empty).Replace('\\', '/');
			var resourcePath = $"\"{CSharpExpressionHelpers.EscapeForString(RDSourceConverter.GetResourcePath(source, rootTargetPath))}\"";
			var assembly = $"typeof({context.RootType.ToFQDisplayString()}).Assembly";

			var lineInfo = $"new global::Microsoft.Maui.Controls.Xaml.XmlLineInfo({((IXmlLineInfo)markupNode).LineNumber}, {((IXmlLineInfo)markupNode).LinePosition})";
			value = $"global::Microsoft.Maui.Controls.StyleSheets.StyleSheet.FromResource({resourcePath}, {assembly}, {lineInfo})";
			return true;
		}
	}

	internal static bool ProvideValueForTemplateBindingExtension(ElementNode markupNode, IndentedTextWriter writer, SourceGenContext context,  NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		return ProvideValueForBindingExtension(markupNode, writer, context, isTemplateBinding: true, getNodeValue, out returnType, out value);
	}

	internal static bool ProvideValueForBindingExtension(ElementNode markupNode, IndentedTextWriter writer, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		return ProvideValueForBindingExtension(markupNode, writer, context, isTemplateBinding: false, getNodeValue, out returnType, out value);
	}

	private static bool ProvideValueForBindingExtension(ElementNode markupNode, IndentedTextWriter writer, SourceGenContext context, bool isTemplateBinding,  NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		returnType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindingBase")!;
		ITypeSymbol? dataTypeSymbol = null;
		
		context.Variables.TryGetValue(markupNode, out ILocalValue? extVariable);
		var sourceNode = GetBindingSourceNode(markupNode, out bool isSourcePropertyElement);
		
		if (extVariable is not null)
		{
			// Determine the source type for compiled binding based on the binding's Source configuration:
			//
			// 1. RelativeSource with a resolvable AncestorType: use the AncestorType as the source
			//    type. The symbol is already registered in context.Types by
			//    ProvideValueForRelativeSourceExtension, enabling trim-safe TypedBinding generation.
			//
			// 2. RelativeSource without AncestorType: preserve property-element inherited types
			//    for compatible Self targets and for the runtime-checked TemplatedParent.
			//
			// 3. x:Reference: resolve the referenced element's type and compile against it.
			//
			// 4. An omitted source or property-element x:Null keeps inherited x:DataType.
			//    Other explicit sources need binding-local x:DataType unless the source's
			//    known type can safely use the inherited type.
			// isAncestorTypeSource is true whenever AncestorType was present, regardless of whether
			// the type resolved successfully. This prevents a BindingPropertyNotFound diagnostic from
			// firing on a path that was never compiled before — even when resolution fails.
			ITypeSymbol? ancestorTypeSymbol = null;
			bool isAncestorTypeSource = false;
			ITypeSymbol? xRefSourceType = null;
			var bindingPath = GetBindingPath(markupNode);
			if (isSourcePropertyElement
				&& markupNode.Properties.ContainsKey(XmlName.xDataType))
			{
				TryGetXDataType(markupNode, context, out dataTypeSymbol);
			}
			else if (sourceNode is ElementNode { XmlType.Name: "RelativeSourceExtension" or "RelativeSource" } relativeSourceNode
				&& relativeSourceNode.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var relativeType)
				&& relativeType is not null
				&& SymbolEqualityComparer.Default.Equals(relativeType, context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.RelativeSourceExtension")))
			{
				TryGetRelativeSourceAncestorType(relativeSourceNode, context, out ancestorTypeSymbol, out isAncestorTypeSource);
				dataTypeSymbol = ancestorTypeSymbol;
				var mode = GetRelativeSourceMode(relativeSourceNode);
				if (isSourcePropertyElement && !isAncestorTypeSource && mode == "TemplatedParent")
				{
					// The actual templated parent is only known at runtime, but it must be an Element.
					var path = new CompiledBindingMarkup(markupNode, bindingPath, extVariable, context);
					dataTypeSymbol = TryGetCompatibleXDataType(markupNode, context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Element")!, true, context, path, sourceTypeIsUpperBound: true);
				}
				else if (isSourcePropertyElement && !isAncestorTypeSource && mode == "Self"
					&& markupNode.Parent is ElementNode targetNode
					&& markupNode.TryGetPropertyName(targetNode, out _)
					&& context.Variables.TryGetValue(targetNode, out var target)
					&& target.Type.InheritsFrom(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindableObject")!, context))
				{
					var path = new CompiledBindingMarkup(markupNode, bindingPath, extVariable, context);
					dataTypeSymbol = TryGetCompatibleXDataType(markupNode, target.Type, true, context, path);
				}
			}
			else
			{
				xRefSourceType = TryResolveXReferenceSourceType(markupNode, sourceNode, context);
				dataTypeSymbol = xRefSourceType;
				bool canUseBindingContextType = sourceNode is null || (isSourcePropertyElement && sourceNode is ElementNode
				{
					XmlType.NamespaceUri: XamlParser.X2006Uri or XamlParser.X2009Uri,
					XmlType.Name: "Null" or "NullExtension"
				});
				if (dataTypeSymbol is null && (canUseBindingContextType || markupNode.Properties.ContainsKey(XmlName.xDataType)))
				{
					TryGetXDataType(markupNode, context, out dataTypeSymbol);
				}
				else if (dataTypeSymbol is null
					// Nested or indexed attribute x:Static paths can fail on null intermediates.
					&& (isSourcePropertyElement || bindingPath.Trim('.', ' ').IndexOfAny(['.', '[']) < 0))
				{
					var explicitSourceType = TryGetKnownExplicitSourceType(sourceNode, isSourcePropertyElement, context, out var isUntypedProvider);
					if (explicitSourceType is not null)
						dataTypeSymbol = TryGetCompatibleXDataType(markupNode, explicitSourceType, isSourcePropertyElement, context);
					else if (isUntypedProvider)
						// The provider's return type is unknown. Keep the existing property-element
						// contract: x:DataType supplies the type and TypedBinding checks it at runtime.
						TryGetXDataType(markupNode, context, out dataTypeSymbol);
				}
			}

			if (dataTypeSymbol is not null)
			{
				var compiledBindingMarkup = new CompiledBindingMarkup(markupNode, bindingPath, extVariable, context);
				if (isSourcePropertyElement && (xRefSourceType is not null || ancestorTypeSymbol is not null))
				{
					// Before property-element sources were recognized, a compatible inherited
					// type could compile this path and select different members than the inferred type.
					if (TryGetCompatibleXDataType(markupNode, dataTypeSymbol, true, context, compiledBindingMarkup) is { } inheritedType)
						dataTypeSymbol = inheritedType;
					else if (ancestorTypeSymbol is { IsSealed: false } && bindingPath.Trim('.', ' ').Length != 0)
						// RelativeSource matches derived instances, which can hide the declared member.
						dataTypeSymbol = null;
					else
						compiledBindingMarkup = new CompiledBindingMarkup(markupNode, bindingPath, extVariable, context, preserveRuntimePathSemantics: true);
				}
				Diagnostic? propertyNotFoundDiagnostic = null;
				if (dataTypeSymbol is not null && compiledBindingMarkup.TryCompileBinding(dataTypeSymbol, isTemplateBinding, out string? newBindingExpression, out propertyNotFoundDiagnostic) && newBindingExpression is not null)
				{
					value = newBindingExpression;
					return true;
				}

				// Emit property-not-found diagnostic when the source type was known at compile time
				// but the binding path doesn't exist on that type. Specifically:
				// - x:DataType bindings: always emit (existing behavior).
				// - AncestorType bindings with a resolved type: emit only when the AncestorType is
				//   sealed. AncestorType matching is an `is`-style check, so the runtime ancestor may
				//   be a derived type that declares the missing property; for unsealed types, absence
				//   on the declared AncestorType doesn't prove the binding is broken. Also suppress
				//   when the AncestorType itself failed to resolve (ancestorTypeSymbol == null), since
				//   no type inference was possible.
				// - x:Reference bindings: always suppress — they were never compiled before.
				if (propertyNotFoundDiagnostic is not null
					&& xRefSourceType is null
					&& (!isAncestorTypeSource || (ancestorTypeSymbol is not null && ancestorTypeSymbol.IsSealed)))
				{
					context.ReportDiagnostic(propertyNotFoundDiagnostic);
				}
			}
		}

		// fallback to the string-based binding
		var dataTypeExpression = dataTypeSymbol is not null
			? $"typeof({dataTypeSymbol.ToFQDisplayString()})"
			: "null";

		string expression;
		if (extVariable != null)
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
				if (sourceNode is not null)
					expression += $", source: {getNodeValue(sourceNode, context.Compilation.ObjectType).ValueAccessor}";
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
				// no path
				// TODO report diagnostic
				return ".";
			}
		}

		static ITypeSymbol? TryGetCompatibleXDataType(ElementNode node, ITypeSymbol sourceType, bool isSourcePropertyElement, SourceGenContext context, CompiledBindingMarkup? path = null, bool sourceTypeIsUpperBound = false)
		{
			// Don't warn about inherited x:DataType unless the binding will actually use it.
			var diagnostics = new List<Diagnostic>();
			if (!TryGetXDataType(node, context, out var inheritedType, diagnostics.Add) || inheritedType is null)
				return null;

			var conversion = context.Compilation.ClassifyConversion(sourceType, inheritedType);
			// Attribute-form x:Static used runtime lookup, which can select a member
			// hidden by the actual subtype even when the declared types are identical.
			if (sourceTypeIsUpperBound
				? !conversion.IsIdentity && !(conversion.IsReference && (conversion.IsImplicit
					|| inheritedType.TypeKind == TypeKind.Interface || inheritedType.InheritsFrom(sourceType, context)))
				: isSourcePropertyElement
				? !conversion.IsIdentity && !(conversion.IsImplicit && (conversion.IsReference || conversion.IsBoxing))
				: !conversion.IsIdentity || !(sourceType.IsSealed || sourceType.IsValueType))
				return null;

			if (path is { } compiledPath && !compiledPath.CanCompilePath(inheritedType))
				return null;

			foreach (var diagnostic in diagnostics)
				context.ReportDiagnostic(diagnostic);
			return inheritedType;
		}

		static bool TryGetXDataType(ElementNode node, SourceGenContext context, out ITypeSymbol? dataTypeSymbol, Action<Diagnostic>? reportDiagnostic = null)
		{
			dataTypeSymbol = null;
			reportDiagnostic ??= context.ReportDiagnostic;

			if (!TryFindXDataTypeNode(node, context, out INode? dataTypeNode, out bool xDataTypeIsInOuterScope)
				|| dataTypeNode is null)
			{
				return false;
			}

			var location = LocationHelpers.LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)node, "x:DataType");

			if (xDataTypeIsInOuterScope)
			{
				reportDiagnostic(Diagnostic.Create(Descriptors.BindingWithXDataTypeFromOuterScope, location));
				// continue compilation - this is a warning
			}

			if (dataTypeNode.RepresentsType(XamlParser.X2009Uri, "NullExtension"))
			{
				// TODO report warning
				// context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, location, "Binding with x:DataType NullExtension"));
				// context.LoggingHelper.LogWarningOrError(BuildExceptionCode.BindingWithNullDataType, context.XamlFilePath, node.LineNumber, node.LinePosition, 0, 0, null);
				return false;
			}

			// TypeExtension would already provide the type value, so we can just grab it from the context
			if (dataTypeNode.RepresentsType(XamlParser.X2009Uri, "TypeExtension"))
			{
				// it is possible that the dataTypeNode belongs to the parent context
				// this is the case for example in this scenario:
				//
				//    <DataTemplate x:DataType="local:ItemViewModel">
				//        <Label Text="{Binding ItemTitle}" />
				//    </DataTemplate>
				//
				SourceGenContext? ctx = context;
				while (ctx is not null)
				{
					if (ctx.Types.TryGetValue(dataTypeNode, out dataTypeSymbol))
					{
						return true;
					}

					ctx = ctx.ParentContext;
				}

				reportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, location, "Binding with x:DataType TypeExtension which cannot be resolved"));
				return false;
			}

			string? dataTypeName = (dataTypeNode as ValueNode)?.Value as string;
			if (dataTypeName is null)
			{
				// TODO
				reportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, location, $"dataTypeNode is not a value node, got {dataTypeNode} instead"));
				// throw new BuildException(XDataTypeSyntax, dataTypeNode as IXmlLineInfo, null);
				// throw new Exception($"dataTypeNode {dataTypeNode} is not a value node"); // TODO
				return false;
			}

			XmlType? dataType = null;
			try
			{
				dataType = TypeArgumentsParser.ParseSingle(dataTypeName, node.NamespaceResolver, dataTypeNode as IXmlLineInfo);
			}
			catch (XamlParseException)
			{
				var prefix = dataTypeName.Contains(":") ? dataTypeName.Substring(0, dataTypeName.IndexOf(":", StringComparison.Ordinal)) : "";
				// throw new BuildException(XmlnsUndeclared, dataTypeNode as IXmlLineInfo, null, prefix);
				throw new Exception($"XmlnsUndeclared {prefix}"); // TODO
			}

			if (dataType is null)
			{
				// TODO
				// throw new BuildException(XDataTypeSyntax, dataTypeNode as IXmlLineInfo, null);
				// throw new Exception($"cannot parse {dataTypeName}"); // TODO
				reportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, location, "Cannot parse x:DataType value"));
				return false;
			}

			if (!dataType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out INamedTypeSymbol? symbol) || symbol is null)
			{
				reportDiagnostic(Diagnostic.Create(Descriptors.TypeResolution, location, dataTypeName));
				return false;
			}

			dataTypeSymbol = symbol;
			return true;
		}

		static bool TryFindXDataTypeNode(ElementNode elementNode, SourceGenContext context, out INode? dataTypeNode, out bool isInOuterScope)
		{
			isInOuterScope = false;
			dataTypeNode = null;

			// Special handling for BindingContext={Binding ...}
			// The order of checks is:
			// - x:DataType on the binding itself
			// - SKIP looking for x:DataType on the parent
			// - continue looking for x:DataType on the parent's parent...
			ElementNode? skipNode = null;
			if (IsBindingContextBinding(elementNode))
			{
				skipNode = GetParent(elementNode);
			}

			ElementNode? node = elementNode;
			while (node is not null)
			{
				if (node != skipNode && node.Properties.TryGetValue(XmlName.xDataType, out dataTypeNode))
				{
					return true;
				}

				if (DoesNotInheritDataType(node, context))
				{
					return false;
				}

				// When the binding is inside of a DataTemplate and the x:DataType is in the parent scope,
				// it is usually a bug.
				if (node.RepresentsType(XamlParser.MauiUri, "DataTemplate"))
				{
					isInOuterScope = true;
				}

				node = GetParent(node);
			}

			return false;
		}

		static bool DoesNotInheritDataType(ElementNode node, SourceGenContext context)
		{
			return GetParent(node) is ElementNode parentNode
				&& parentNode.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out INamedTypeSymbol? parentTypeSymbol)
				&& parentTypeSymbol is not null
				&& node.TryGetPropertyName(parentNode, out XmlName propertyName)
				&& parentTypeSymbol.GetAllProperties(propertyName.LocalName, context).FirstOrDefault() is IPropertySymbol propertySymbol
				&& propertySymbol.GetAttributes().Any(a => a.AttributeClass?.ToFQDisplayString() == "global::Microsoft.Maui.Controls.Xaml.DoesNotInheritDataTypeAttribute");
		}

		static ElementNode? GetParent(ElementNode node)
		{
			return node switch
			{
				{ Parent: ListNode { Parent: ElementNode parentNode } } => parentNode,
				{ Parent: ElementNode parentNode } => parentNode,
				_ => null,
			};
		}

		static bool IsBindingContextBinding(ElementNode node)
		{
			// looking for BindingContext="{Binding ...}"
			return GetParent(node) is ElementNode parentNode
				&& node.TryGetPropertyName(parentNode, out var propertyName)
				&& propertyName.NamespaceURI == ""
				&& propertyName.LocalName == "BindingContext";
		}

		static INode? GetBindingSourceNode(ElementNode bindingNode, out bool isSourcePropertyElement)
		{
			if (bindingNode.Properties.TryGetValue(new XmlName("", "Source"), out var sourceNode)
				|| bindingNode.Properties.TryGetValue(new XmlName(null, "Source"), out sourceNode))
			{
				isSourcePropertyElement = false;
				return sourceNode;
			}

			if (bindingNode.Properties.TryGetValue(new XmlName(bindingNode.NamespaceURI, "Source"), out sourceNode))
			{
				isSourcePropertyElement = true;
				return sourceNode;
			}

			isSourcePropertyElement = false;
			return null;
		}

		static ITypeSymbol? TryGetKnownExplicitSourceType(INode? sourceNode, bool isSourcePropertyElement, SourceGenContext context, out bool isUntypedProvider)
		{
			isUntypedProvider = false;
			if (sourceNode is not ElementNode sourceElement
				|| !context.Variables.TryGetValue(sourceElement, out var sourceValue)
				|| sourceValue.Type.Equals(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.RelativeBindingSource"), SymbolEqualityComparer.Default)
				|| !sourceElement.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var elementType)
				|| elementType is null)
				return null;

			if (elementType.Equals(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.StaticExtension"), SymbolEqualityComparer.Default))
			{
				// Keep the inherited contract for a declared object, not for an unresolved expression.
				isUntypedProvider = isSourcePropertyElement
					&& sourceValue.Type.SpecialType == SpecialType.System_Object
					&& context.Types.ContainsKey(sourceElement);
				return sourceValue.Type.SpecialType == SpecialType.System_Object ? null : sourceValue.Type;
			}

			if (!isSourcePropertyElement)
				return null;

			if (elementType.Equals(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.StaticResourceExtension"), SymbolEqualityComparer.Default))
				return sourceValue.Type.SpecialType == SpecialType.System_Object ? null : sourceValue.Type;

			if (elementType.IsValueProvider(context, out var returnType, out var providerInterface, out _, out _))
			{
				isUntypedProvider = sourceValue.Type.SpecialType == SpecialType.System_Object
					&& returnType.SpecialType == SpecialType.System_Object
					&& !elementType.Equals(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.ReferenceExtension"), SymbolEqualityComparer.Default);
				return providerInterface is INamedTypeSymbol { IsGenericType: true }
					&& returnType.SpecialType != SpecialType.System_Object
					&& SymbolEqualityComparer.Default.Equals(returnType, sourceValue.Type)
					? sourceValue.Type : null;
			}

			return elementType.Equals(sourceValue.Type, SymbolEqualityComparer.Default) ? elementType : null;
		}

		// When Source={x:Reference Name} is set on a binding, resolves the referenced element's type
		// by walking namescopes (same logic as ProvideValueForReferenceExtension).
		// Returns null if Source is not an x:Reference or the name cannot be resolved.
		static ITypeSymbol? TryResolveXReferenceSourceType(ElementNode bindingNode, INode? sourceNode, SourceGenContext context)
		{
			if (sourceNode is not ElementNode refNode)
				return null;

			if (refNode.XmlType.Name is not "ReferenceExtension" and not "Reference"
				|| !refNode.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var refType)
				|| refType is null
				|| !SymbolEqualityComparer.Default.Equals(refType, context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.ReferenceExtension")))
				return null;

			// Extract the Name from the x:Reference markup
			if (!refNode.Properties.TryGetValue(new XmlName("", "Name"), out INode? refNameNode)
				&& !refNode.Properties.TryGetValue(new XmlName(null, "Name"), out refNameNode))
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
					return namescope.namesInScope[name].Type;
				node = GetParentElement(node);
			}

			return null;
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
		static bool TryGetRelativeSourceAncestorType(ElementNode relativeSourceNode, SourceGenContext context, out ITypeSymbol? ancestorType, out bool hasAncestorType)
		{
			ancestorType = null;
			hasAncestorType = false;

			// Find the AncestorType property on the RelativeSource node
			if (!relativeSourceNode.Properties.TryGetValue(new XmlName("", "AncestorType"), out INode? ancestorTypeNode)
				&& !relativeSourceNode.Properties.TryGetValue(new XmlName(null, "AncestorType"), out ancestorTypeNode))
				relativeSourceNode.Properties.TryGetValue(new XmlName(XamlParser.MauiUri, "AncestorType"), out ancestorTypeNode);

			if (ancestorTypeNode is null)
			{
				return false;
			}

			// AncestorType node is present — mark the attempt regardless of resolution outcome.
			hasAncestorType = true;

			// The AncestorType is typically an x:Type extension (ElementNode).
			// ProvideValueForRelativeSourceExtension already resolved this type
			// and registered it in context.Types — just look it up.
			if (ancestorTypeNode is ElementNode typeExtNode)
			{
				return context.Types.TryGetValue(typeExtNode, out ancestorType) && ancestorType is not null;
			}

			// AncestorType may also be a bare string (ValueNode), e.g. AncestorType="local:MyViewModel".
			// ProvideValueForRelativeSourceExtension resolves this form and caches the result in
			// context.Types, so reuse that cached value here to avoid duplicating resolution logic.
			if (ancestorTypeNode is ValueNode vnType)
			{
				context.Types.TryGetValue(vnType, out ancestorType);
				return ancestorType is not null;
			}

			return false;
		}
	}

	static ElementNode? GetParentElement(INode node)
	{
		INode? parent = node.Parent;
		while (parent is ListNode listNode)
			parent = listNode.Parent;
		return parent as ElementNode;
	}

	static string? GetRelativeSourceMode(ElementNode node)
	{
		if (node.Properties.TryGetValue(new XmlName("", "Mode"), out var modeNode)
			|| node.Properties.TryGetValue(new XmlName(null, "Mode"), out modeNode))
			return (modeNode as ValueNode)?.Value as string;

		return node.CollectionItems.Count == 1 ? (node.CollectionItems[0] as ValueNode)?.Value as string : null;
	}

	internal static bool ProvideValueForDataTemplateExtension(ElementNode markupNode, IndentedTextWriter writer, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		returnType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.DataTemplate")!;

		if (!markupNode.Properties.TryGetValue(new XmlName("", "TypeName"), out INode? typeNameNode)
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
		if (!markupNode.Properties.TryGetValue(new XmlName("", "Name"), out INode refNameNode)
			&& !markupNode.Properties.TryGetValue(new XmlName(null, "Name"), out refNameNode))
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

		//TODO report diagnostic
		context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, null, $"ReferenceExtension: Name '{name}' not found in any NameScope"));
		value = string.Empty;
		return false; // or throw an exception?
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
		ITypeSymbol? propertyType = null;
		IFieldSymbol? bpFieldSymbol = null;
		if (node.TryGetPropertyName(node.Parent, out XmlName propertyName) && context.Variables.TryGetValue(node.Parent, out ILocalValue parentVar))
		{
			var localName = propertyName.LocalName;
			if (node.Parent is ElementNode setter && setter.XmlType.IsOfAnyType("Setter")
				&& localName == "Value"
				&& setter.Properties.TryGetValue("Property", out var setterPropertyNode)
				&& setterPropertyNode is ValueNode bindablePropertyNode)
			{
				bpFieldSymbol = bindablePropertyNode.GetBindableProperty(context);
			}
			else
			{
				bpFieldSymbol = parentVar.Type.GetBindableProperty(propertyName.NamespaceURI, ref localName, out _, context, node as IXmlLineInfo);
			}
			var propertySymbol = parentVar.Type.GetAllProperties(localName, context).FirstOrDefault();
			var typeandconverter = bpFieldSymbol?.GetBPTypeAndConverter(context);
			propertyType = typeandconverter?.type ?? propertySymbol?.Type;
		}

		// Default to object if we can't determine property type
		if (propertyType is null)
			propertyType = context.Compilation.ObjectType;

		// Helper to get value from node - handles both ValueNode (direct conversion) and ElementNode (via getNodeValue)
		string? GetNodeValueString(INode? targetNode)
		{
			if (targetNode is null)
				return null;
				
			if (targetNode is ValueNode vn)
			{
				// For ValueNode, convert directly using the property type
				if (bpFieldSymbol is not null)
					return vn.ConvertTo(bpFieldSymbol, writer, context, context.Variables.TryGetValue(node.Parent, out var pv) ? pv : null);
				else if (propertyType is not null)
					return vn.ConvertTo(propertyType, writer, context, context.Variables.TryGetValue(node.Parent, out var pv) ? pv : null);
				else
					return NodeSGExtensions.ValueForLanguagePrimitive(vn.Value as string ?? string.Empty, context.Compilation.ObjectType, context, vn);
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
		if (node.Properties.TryGetValue(new XmlName("", "Default"), out INode? defaultNode)
			|| node.Properties.TryGetValue(new XmlName(null, "Default"), out defaultNode)
			|| (node.CollectionItems.Count == 1 && (defaultNode = node.CollectionItems[0]) != null))
		{
			defaultValue = GetNodeValueString(defaultNode);
		}

		// Check for Light property
		if (node.Properties.TryGetValue(new XmlName("", "Light"), out INode? lightNode)
			|| node.Properties.TryGetValue(new XmlName(null, "Light"), out lightNode))
		{
			lightValue = GetNodeValueString(lightNode);
		}

		// Check for Dark property
		if (node.Properties.TryGetValue(new XmlName("", "Dark"), out INode? darkNode)
			|| node.Properties.TryGetValue(new XmlName(null, "Dark"), out darkNode))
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

	//all of this could/should be better, but is already slightly better than XamlC
	internal static bool ProvideValueForStaticResourceExtension(ElementNode node, IndentedTextWriter writer, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value)
	{
		// If the resource is defined locally, we can return the value directly
		var eNode = (node as ElementNode)!;

		if (!eNode.Properties.TryGetValue(new XmlName(null, "Key"), out INode keyNode) && eNode.CollectionItems.Count != 0)
			keyNode = eNode.CollectionItems[0];
		if (keyNode == null && !eNode.Properties.TryGetValue(new XmlName("", "Key"), out keyNode) && eNode.CollectionItems.Count != 0)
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
			
			returnType = context.Compilation.ObjectType;
			value = string.Empty;
			return false;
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

	static ElementNode? GetResourceNodeIncludingLazy(ElementNode en, SourceGenContext context, string key)
		=> GetResourceNodeCore(en, context, key, requireInVariables: false);

	static ElementNode? GetResourceNodeCore(ElementNode en, SourceGenContext context, string key, bool requireInVariables)
	{
		var n = en;
		while (n != null)
		{
			if (!n.Properties.TryGetValue(new XmlName(XamlParser.MauiUri, "Resources"), out var resourcesNode))
			{
				var np = n.Parent;
				if (np is ElementNode pen)
					n = pen;
				else if (np is ListNode lnp && lnp.Parent is ElementNode elnp)
					n = elnp;
				else
					n = null;
				continue;
			}
			//single resource in <Resources>
			if (resourcesNode is ElementNode irn
				&& irn.Properties.TryGetValue(XmlName.xKey, out INode xKeyNode)
				&& (!requireInVariables || IsInAnyContextVariables(irn, context))
				&& xKeyNode is ValueNode xKeyValueNode
				&& xKeyValueNode.Value as string == key)
			{
				return irn as ElementNode;
			}
			//multiple resources in <Resources>
			else if (resourcesNode is ListNode lr)
			{
				foreach (var rn in lr.CollectionItems)
				{
					if (rn is ElementNode irn2
						&& irn2.Properties.TryGetValue(XmlName.xKey, out INode xKeyNode2)
						&& (!requireInVariables || IsInAnyContextVariables(irn2, context))
						&& xKeyNode2 is ValueNode xKeyValueNode2
						&& xKeyValueNode2.Value as string == key)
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
						&& irn3.Properties.TryGetValue(XmlName.xKey, out INode xKeyNode3)
						&& irn3.XmlType.Name != "OnPlatform"
						&& (!requireInVariables || IsInAnyContextVariables(irn3, context))
						&& xKeyNode3 is ValueNode xKeyValueNode3
						&& xKeyValueNode3.Value as string == key)
					{
						return irn3 as ElementNode;
					}
				}
			}

			n = n.Parent as ElementNode;
		}
		return null;
	}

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