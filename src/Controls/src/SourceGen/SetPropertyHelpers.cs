using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Maui.Controls.BindingSourceGen;
using Microsoft.Maui.Controls.Xaml;
using SRM = System.Reflection.Metadata;

namespace Microsoft.Maui.Controls.SourceGen;

using static GeneratorHelpers;
using static LocationHelpers;

static class SetPropertyHelpers
{
	public static void SetPropertyValue(IndentedTextWriter writer, ILocalValue parentVar, XmlName propertyName, INode valueNode, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate? getNodeValue = null, bool treeOrder = false, IndentedTextWriter? icWriter = null, ILocalValue? inflatorVar = null, bool asCollectionItem = false)
	{
		getNodeValue ??= (node, toType) => context.Variables[node];

		// The values of an inlined binding extension are read when the binding is provided.
		if (parentVar is InlinedBindingExtensionValue)
			return;

		if (propertyName.Equals(XmlName._CreateContent))
			return; //already handled

		if (valueNode is ValueNode { Value: ParentContextSource parentContext } sourceNode)
		{
			if (propertyName.LocalName != "Source"
				|| sourceNode.Parent is not ElementNode bindingNode
				|| !SymbolEqualityComparer.Default.Equals(parentVar.Type, context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.BindingExtension")))
			{
				context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError,
					LocationCreate(context.ProjectItem.RelativePath!, sourceNode, "ParentContext"),
					"'ParentContext' is supported only as Binding.Source inside an inline DataTemplate."));
			}
			else if (KnownMarkups.TryResolveParentContext(bindingNode, parentContext, context, out var owner, out _, out var error))
			{
				writer.WriteLine($"{parentVar.ValueAccessor}.Source = {owner!.ValueAccessor};");
			}
			else
			{
				context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError,
					LocationCreate(context.ProjectItem.RelativePath!, sourceNode, "ParentContext"), error));
			}
			return;
		}

		//TODO I believe ContentProperty should be resolved here
		var localName = propertyName.LocalName;
		bool attached = false;
		var bpFieldSymbol = !string.IsNullOrEmpty(propertyName.LocalName) ? parentVar.Type.GetBindableProperty(propertyName.NamespaceURI, ref localName, out attached, context, (IXmlLineInfo)valueNode) : null;
		//an attached bindable property resolves a qualified name even when it is not accessible from here
		var hasBindableProperty = bpFieldSymbol != null;
		if (bpFieldSymbol != null && !context.Compilation.IsSymbolAccessibleWithin(bpFieldSymbol, context.RootType))
		{
			//not a diagnostic, as it might have a visible symbol matching for CanSet()
			bpFieldSymbol = null;
		}

		// event
		if (!asCollectionItem && CanConnectEvent(parentVar, localName, valueNode, attached, context))
		{
			ConnectEvent(writer, parentVar, localName, valueNode, context, treeOrder, icWriter, inflatorVar);
			return;
		}

		//DynamicResource
		if (!asCollectionItem && CanSetDynamicResource(bpFieldSymbol, valueNode, context, getNodeValue))
		{
			SetDynamicResource(writer, parentVar, bpFieldSymbol!, valueNode, context, getNodeValue);
			return;
		}

		//If it's a BP and the value is BindingBase, SetBinding
		if (!asCollectionItem && CanSetBinding(bpFieldSymbol, valueNode, parentVar.Type, localName, context, out var explicitPropertyNameForBinding))
		{
			SetBinding(writer, parentVar, bpFieldSymbol, localName, explicitPropertyNameForBinding, valueNode, context, getNodeValue);
			return;
		}

		// C# expression that resolves to x:DataType (binding expression)
		if (!asCollectionItem && TryHandleExpressionBinding(writer, parentVar, bpFieldSymbol, localName, valueNode, context))
		{
			return;
		}

		//If it's a BP, SetValue
		if (!asCollectionItem && CanSetValue(bpFieldSymbol, valueNode, parentVar.Type, localName, context, getNodeValue, out var explicitPropertyNameForValue))
		{
			SetValue(writer, parentVar, bpFieldSymbol, localName, explicitPropertyNameForValue, valueNode, context, getNodeValue);
			return;
		}

		//If the member is qualified with an extension container type, set the extension property
		var extensionPropertyReported = false;
		if (!asCollectionItem && CanSetExtensionProperty(parentVar, propertyName, valueNode, context, out var extensionAccessors, out extensionPropertyReported))
		{
			SetExtensionProperty(writer, parentVar, extensionAccessors!, valueNode, context, getNodeValue);
			return;
		}

		//a diagnostic was already emitted for the extension property, don't also report an unresolved member
		if (extensionPropertyReported)
			return;

		if (!hasBindableProperty && ReportUnresolvedExtensionMember(parentVar, propertyName, valueNode, context))
			return;

		//POCO, set the property
		if (!asCollectionItem && CanSet(parentVar, localName, valueNode, context))
		{
			Set(writer, parentVar, localName, valueNode, context, getNodeValue);
			return;
		}

		//An unqualified name may name an extension property brought in scope by the default xmlns
		var scopedReported = false;
		if (!asCollectionItem && !attached && !hasBindableProperty && CanSetScopedExtensionProperty(parentVar, propertyName, valueNode, context, out var scopedAccessors, out scopedReported))
		{
			SetExtensionProperty(writer, parentVar, scopedAccessors!, valueNode, context, getNodeValue);
			return;
		}

		if (scopedReported)
			return;

		if (CanAdd(parentVar, localName, bpFieldSymbol, attached, valueNode, context, getNodeValue))
		{
			Add(writer, parentVar, propertyName, valueNode, context, getNodeValue);
			return;
		}

		// If the node was removed from Variables (e.g., Setter with no value due to OnPlatform), skip silently
		if (valueNode is ElementNode en && !context.Variables.ContainsKey(en))
			return;

		var location = LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)valueNode, localName);
		context.ReportDiagnostic(Diagnostic.Create(Descriptors.MemberResolution, location, localName));
	}

	public static bool CanAddToResourceDictionary(ILocalValue parentVar, ITypeSymbol collectionType, ElementNode node, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate getNodeValue)
	{
		if (!collectionType.InheritsFrom(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.ResourceDictionary")!, context))
			return false;

		if (node.Properties.TryGetValue(XmlName.xKey, out var keyNode))
		{
			if (keyNode is not ValueNode vKeyNode || vKeyNode.Value is not string key)
			{
				context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)keyNode, ""), "x:Key must be a string literal"));
				//report diagnostic: x:Key must be a string literal
				return false;
			}
			if (!context.KeysInRD.TryGetValue(parentVar, out var keysInUse))
			{
				return true;
			}
			if (keysInUse.Contains(key))
			{
				var location = LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)keyNode, key);
				context.ReportDiagnostic(Diagnostic.Create(Descriptors.DuplicateKeyInRD, location, key));
				return false;
			}

			return true;
		}

		//is there an Add() overload that takes the type of the element ?
		var nodeType = getNodeValue(node, context.Compilation.ObjectType).Type;
		if (collectionType.GetAllMethods("Add", context).FirstOrDefault(m => m.Parameters.Length == 1 && m.Parameters[0].Type.Equals(nodeType, SymbolEqualityComparer.Default)) != null)
			return true;

		// No x:Key and no typed Add() overload - report error
		var missingKeyLocation = LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)node, "");
		context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, missingKeyLocation, "Resources in ResourceDictionary require a x:Key attribute"));
		return false;
	}

	public static string GetOrGetValue(ILocalValue parentVar, IFieldSymbol? bpFieldSymbol, IPropertySymbol? property, INode node, SourceGenContext context)
	{
		if (bpFieldSymbol != null)
		{
			var typeandconverter = bpFieldSymbol.GetBPTypeAndConverter(context);
			return $"({typeandconverter?.type.ToFQDisplayString()}){parentVar.ValueAccessor}.GetValue({bpFieldSymbol.ToFQDisplayString()})";
		}
		else if (property != null)
			return $"{parentVar.ValueAccessor}.{property.Name}";
		else
			return "null";
	}

	public static void AddToResourceDictionary(IndentedTextWriter writer, ILocalValue parentVar, ElementNode node, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate getNodeValue)
	{
		if (node.Properties.TryGetValue(XmlName.xKey, out var keyNode))
		{
			if (!context.KeysInRD.ContainsKey(parentVar))
				context.KeysInRD[parentVar] = [];
			context.KeysInRD[parentVar].Add((((ValueNode)keyNode).Value as string)!);
			var key = ((ValueNode)keyNode).Value as string;
			var escapedKey = CSharpExpressionHelpers.EscapeForString(key!);
			writer.WriteLine($"{parentVar.ValueAccessor}[\"{escapedKey}\"] = {(getNodeValue(node, context.Compilation.ObjectType)).ValueAccessor};");
			return;
		}
		writer.WriteLine($"{parentVar.ValueAccessor}.Add({getNodeValue(node, context.Compilation.ObjectType).ValueAccessor});");
	}

	/// <summary>
	/// Adds a lazy resource to the ResourceDictionary using AddFactory.
	/// Creates the resource on demand using a lambda, or a stable local function when replacing an entry.
	/// </summary>
	public static void AddLazyResourceToResourceDictionary(IndentedTextWriter writer, ILocalValue parentVar, ElementNode node, SourceGenContext context, bool useLocalFactory = false, string? replacementFactoryName = null, bool updateLiveStyle = false, bool emitReplacement = true, string? liveStyleFactoryName = null, bool guardRuntimeKey = false, bool preserveLegacyKey = false)
	{
		// Nested resources need the same metadata-update-safe factory form as the outer addition.
		for (SourceGenContext? enclosingContext = context; enclosingContext != null; enclosingContext = enclosingContext.ParentContext)
			useLocalFactory |= enclosingContext.UseLocalResourceFactories;

		// Get the type of the resource
		if (!node.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var type) || type is null)
			return;

		// Determine if this is an implicit style
		bool hasKey = node.Properties.TryGetValue(XmlName.xKey, out var keyNode);
		bool isImplicitStyle = !hasKey && node.XmlType.Name == "Style";

		// Validate x:Key if present (same validation as CanAddToResourceDictionary)
		string? key = null;
		if (hasKey)
		{
			if (keyNode is not ValueNode vKeyNode || vKeyNode.Value is not string keyStr)
			{
				context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)keyNode!, ""), "x:Key must be a string literal"));
				return;
			}
			key = keyStr;

			// Check for duplicate keys
			if (emitReplacement && !context.KeysInRD.TryGetValue(parentVar, out _))
			{
				context.KeysInRD[parentVar] = [];
			}
			if (emitReplacement && context.KeysInRD[parentVar].Contains(key))
			{
				var location = LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)keyNode, key);
				context.ReportDiagnostic(Diagnostic.Create(Descriptors.DuplicateKeyInRD, location, key));
				return;
			}
			if (emitReplacement)
				context.KeysInRD[parentVar].Add(key);
		}

		bool shared = IsSharedResource(node);
		string? resourceKeyExpression;
		if (isImplicitStyle)
		{
			resourceKeyExpression = GetStyleTargetTypeKey(node, context,
				allowLegacyKey: preserveLegacyKey || (!useLocalFactory && replacementFactoryName is null));
		}
		else
		{
			resourceKeyExpression = $"\"{CSharpExpressionHelpers.EscapeForString(key!)}\"";
		}

		var returnType = isImplicitStyle ? context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Style")! : context.Compilation.ObjectType;
		var delegateType = context.Compilation.GetTypeByMetadataName("System.Func`1")!.Construct(returnType);
		bool runtimeKey = resourceKeyExpression is null;
		string? runtimeTarget = null;
		Dictionary<ElementNode, string>? clonedIds = null;
		if (runtimeKey)
		{
			runtimeTarget = EmitRuntimeStyleTarget(writer, node, context);
			if (runtimeTarget is null)
				return;
			resourceKeyExpression = $"{runtimeTarget}.FullName!";

			var targetTypeName = new XmlName("", "TargetType");
			// Reuse the evaluated type for each instance without evaluating the markup again.
			var parentNode = node.Parent;
			var originalElements = new Queue<ElementNode>();
			node.Accept(new XamlNodeVisitor((child, _) =>
			{
				if (child is ElementNode original)
					originalElements.Enqueue(original);
			}), node.Parent);
			node = (ElementNode)node.Clone();
			clonedIds = [];
			node.Accept(new XamlNodeVisitor((child, parent) =>
			{
				child.Parent = parent;
				if (child is ElementNode clone && context.TryGetNodeId(originalElements.Dequeue(), out var id))
					clonedIds.Add(clone, id);
			}), parentNode);
			node.Properties.Remove(targetTypeName);
		}
		if (runtimeKey)
			useLocalFactory = true;
		var factoryName = replacementFactoryName ?? (useLocalFactory ? NamingHelpers.CreateUniqueVariableName(context, delegateType) : null);
		if (factoryName is not null)
			writer.WriteLine($"{returnType.ToFQDisplayString()} {factoryName}()");
		else
			writer.WriteLine($"{parentVar.ValueAccessor}.AddFactory({resourceKeyExpression}, () =>");

		using (PrePost.NewBlock(writer, begin: "{", end: factoryName is not null
			? "}" : $"}}, shared: {shared.ToString().ToLowerInvariant()});"))
		{
			// Create a temporary context for generating the lambda body
			var lambdaContext = new SourceGenContext(
				writer,
				context.Compilation,
				context.SourceProductionContext,
				context.XmlnsCache,
				context.TypeCache,
				context.RootType,
				null,
				context.ProjectItem,
				context.ReportDiagnostic)
			{
				ParentContext = context,
				NodeIds = clonedIds
			};

			// First pass: Create all values (node and its descendants) using CreateValuesVisitor
			// This mirrors the normal flow: CreateValuesVisitor walks the entire tree first
			node.Accept(new CreateValuesVisitor(lambdaContext, node, runtimeTarget), null);

			// Second pass: Set namescopes and register names in the namescope
			node.Accept(new SetNamescopesAndRegisterNamesVisitor(lambdaContext), null);

			// Third pass: Set resources in ResourceDictionary
			node.Accept(new SetResourcesVisitor(lambdaContext), null);

			// Fourth pass: Set properties on all nodes using SetPropertiesVisitor
			// stopOnResourceDictionary=true prevents infinite recursion if there are nested RDs
			node.Accept(new SetPropertiesVisitor(lambdaContext, stopOnResourceDictionary: true), null);

			// Hot reload patches realized lazy resources like template components: a factory can run
			// after InitializeComponent, and more than once when the resource is not shared.
			if (context.ProjectItem.EnableIncrementalHotReload)
			{
				var registrations = new List<(string NodeId, ILocalValue Value)>();
				foreach (var entry in lambdaContext.Variables)
				{
					// Skip values a markup extension provided in place of the node (e.g. the Color from
					// x:Static): patches cast registrations to the node's XAML type.
					if (entry.Key is ElementNode element
						&& lambdaContext.TryGetNodeId(element, out var nodeId)
						&& !string.IsNullOrEmpty(nodeId)
						&& element.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var nodeType)
						&& nodeType is not null
						&& entry.Value.Type is { } valueType
						&& (valueType.InheritsFrom(nodeType, context) || valueType.Implements(nodeType)))
						registrations.Add((nodeId, entry.Value));
				}
				registrations.Sort((left, right) => StringComparer.Ordinal.Compare(left.NodeId, right.NodeId));
				// Lazy values can be null (e.g. x:Null or x:Static), which the registry rejects.
				foreach (var registration in registrations)
					writer.WriteLine($"if ((object){registration.Value.ValueAccessor} != null) global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.RegisterTemplateComponent(this, \"{CSharpExpressionHelpers.EscapeForString(registration.NodeId)}\", {registration.Value.ValueAccessor});");
			}

			// Return the created object
			if (lambdaContext.Variables.TryGetValue(node, out var nodeVar))
			{
				writer.WriteLine($"return {nodeVar.ValueAccessor};");
			}
			else
			{
				// Fallback - shouldn't happen
				writer.WriteLine($"return null!;");
			}
		}
		if (factoryName is not null && emitReplacement)
		{
			var keyExpression = isImplicitStyle && resourceKeyExpression!.StartsWith("typeof(", StringComparison.Ordinal) ? $"{resourceKeyExpression}.FullName!" : resourceKeyExpression;
			// Hot reload: update a live shared style in place so consumers holding it directly refresh;
			// otherwise replace the factory so future lookups get the new value.
			if (replacementFactoryName is not null && updateLiveStyle)
			{
				writer.WriteLine($"if (!global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.HasMaterializedStyle({parentVar.ValueAccessor}, {keyExpression}) || !global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.TryUpdateStyle({parentVar.ValueAccessor}, {keyExpression}, (global::Microsoft.Maui.Controls.Style){liveStyleFactoryName ?? replacementFactoryName}()))");
				writer.WriteLine("{");
				writer.Indent++;
			}
			if (replacementFactoryName is not null)
				writer.WriteLine($"{parentVar.ValueAccessor}.Remove({keyExpression});");
			// Explicit delegates avoid introducing cached-lambda fields during metadata updates.
			if (runtimeKey && guardRuntimeKey)
				writer.WriteLine($"if (!{parentVar.ValueAccessor}.ContainsKey({keyExpression}))");
			using (runtimeKey && guardRuntimeKey ? PrePost.NewBlock(writer) : PrePost.NoBlock())
				writer.WriteLine($"{parentVar.ValueAccessor}.AddFactory({resourceKeyExpression}, new {delegateType.ToFQDisplayString()}({factoryName}), shared: {shared.ToString().ToLowerInvariant()});");
			if (replacementFactoryName is not null && updateLiveStyle)
			{
				writer.Indent--;
				writer.WriteLine("}");
			}
		}
		else if (factoryName is null && isImplicitStyle && !runtimeKey && context.ProjectItem.EnableIncrementalHotReload
			&& context.ProjectItem.TrimmableStyles && node.Parent is SGRootNode
			&& GetStyleTargetType(node, context, reportDiagnostics: false) is null && context.TryGetNodeId(node, out var styleId))
		{
			writer.WriteLine($"global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.RegisterComponent(this, \"{GetLegacyStyleRegistrationId(styleId)}\");");
		}
	}

	internal static string GetLegacyStyleRegistrationId(string nodeId) => $"legacy-style-key:{CSharpExpressionHelpers.EscapeForString(nodeId)}";

	internal static string? EmitRuntimeStyleTarget(IndentedTextWriter writer, ElementNode node, SourceGenContext context)
	{
		// Evaluate only TargetType before checking the key; style content may have side effects.
		var targetTypeName = new XmlName("", "TargetType");
		if (!node.Properties.TryGetValue(targetTypeName, out var targetTypeNode))
		{
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError, LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)node, ""), "Implicit style requires a TargetType"));
			return null;
		}
		var keyProbe = new ElementNode(node.XmlType, node.NamespaceURI, node.NamespaceResolver);
		keyProbe.Properties.Add(targetTypeName, targetTypeNode.Clone());
		keyProbe.Accept(new XamlNodeVisitor((child, parent) => child.Parent = parent), node.Parent);
		var keyContext = new SourceGenContext(writer, context.Compilation, context.SourceProductionContext, context.XmlnsCache,
			context.TypeCache, context.RootType, null, context.ProjectItem, context.ReportDiagnostic)
		{ ParentContext = context };
		keyProbe.Accept(new CreateValuesVisitor(keyContext), node.Parent);
		var runtimeTarget = NamingHelpers.CreateUniqueVariableName(context, context.Compilation.GetTypeByMetadataName("System.Type")!);
		writer.WriteLine($"var {runtimeTarget} = {keyContext.Variables[keyProbe].ValueAccessor}.TargetType;");
		return runtimeTarget;
	}

	internal static bool IsSharedResource(ElementNode node)
		=> !node.Properties.TryGetValue(XmlName.xShared, out var shared)
			|| shared is not ValueNode { Value: string value }
			|| !value.Equals("false", StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// Gets the ResourceDictionary key expression for an implicit Style's TargetType.
	/// </summary>
	static string? GetStyleTargetTypeKey(ElementNode node, SourceGenContext context, bool allowLegacyKey)
	{
		var targetType = GetStyleTargetType(node, context)
			?? (allowLegacyKey ? GetLegacyLazyStyleTargetType(node, context) : null);
		if (targetType is null)
			return null;

		// Type.FullName uses metadata names and '+' between nested types. Constructed generic
		// types include assembly-qualified type arguments, so retain the Type overload for them.
		if (!targetType.IsGenericType)
			return SymbolDisplay.FormatLiteral(targetType.GetMetadataFullName(), true);

		return $"typeof({targetType.ToFQDisplayString()})";
	}

	/// <summary>
	/// Gets a Style's TargetType when it is a type name or <c>{x:Type}</c>; returns null for runtime values such as <c>{x:Static}</c>.
	/// </summary>
	internal static INamedTypeSymbol? GetStyleTargetType(ElementNode node, SourceGenContext context, bool reportDiagnostics = true)
	{
		// GetTypeSymbol throws on unresolved types when no diagnostic callback is supplied.
		Action<Diagnostic> reportDiagnostic = reportDiagnostics ? context.ReportDiagnostic : static _ => { };
		if (!node.Properties.TryGetValue(new XmlName("", "TargetType"), out var targetTypeNode))
			return null;

		INamedTypeSymbol? targetType = null;

		// Case 1: String value - TargetType="Label"
		if (targetTypeNode is ValueNode valueNode && valueNode.Value is string typeName)
		{
			targetType = typeName.GetTypeSymbol(reportDiagnostic, context.Compilation, context.XmlnsCache, context.TypeCache, valueNode, context.ProjectItem.AdditionalText.Path);
		}

		// Case 2: TypeExtension markup - TargetType="{x:Type Label}"
		else if (targetTypeNode is ElementNode elementNode &&
			(elementNode.XmlType.Name == "TypeExtension" || elementNode.XmlType.Name == "Type") &&
			elementNode.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var extensionType) &&
			SymbolEqualityComparer.Default.Equals(extensionType, context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.TypeExtension")))
		{
			targetType = ResolveTypeNameArgument(elementNode, context, reportDiagnostic);
		}

		return targetType;
	}

	// Preserve the legacy factory key for custom Type extensions. This is a registration
	// convention, not a way to infer the extension's return value for a TargetType edit.
	internal static INamedTypeSymbol? GetLegacyLazyStyleTargetType(ElementNode node, SourceGenContext context)
	{
		if (!node.Properties.TryGetValue(new XmlName("", "TargetType"), out var target)
			|| target is not ElementNode { XmlType.Name: "Type" or "TypeExtension" } extension)
			return null;

		try
		{
			return ResolveTypeNameArgument(extension, context, static _ => { });
		}
		catch (XamlParseException)
		{
			// A custom extension's TypeName can be an alias, not a XAML type expression.
			return null;
		}
	}

	static INamedTypeSymbol? ResolveTypeNameArgument(ElementNode extension, SourceGenContext context, Action<Diagnostic> reportDiagnostic)
	{
		// Element attributes use an empty namespace; named markup arguments can use null.
		var name = (extension.Properties.TryGetValue(new XmlName("", "TypeName"), out var argument)
			|| extension.Properties.TryGetValue(new XmlName(null, "TypeName"), out argument)) && argument is ValueNode value
			? value
			: extension.CollectionItems.FirstOrDefault() as ValueNode;
		return name?.Value is string typeName
			? typeName.GetTypeSymbol(reportDiagnostic, context.Compilation, context.XmlnsCache, context.TypeCache, name, context.ProjectItem.AdditionalText.Path)
			: null;
	}

	/// <summary>
	/// Gets the TargetType expression for a Style node.
	/// </summary>
	internal static string? GetStyleTargetTypeExpression(ElementNode node, SourceGenContext context)
		=> GetStyleTargetType(node, context) is { } targetType ? $"typeof({targetType.ToFQDisplayString()})" : null;

	static bool CanSet(ILocalValue parentVar, string localName, INode node, SourceGenContext context)
	{
		if (GetInstanceProperty(parentVar.Type, localName, context) is not IPropertySymbol property)
			return false;
		if (property.SetMethod is not IMethodSymbol propertySetter || !propertySetter.IsPublic() || propertySetter.IsStatic)
			return false;
		if (node is ValueNode vn && vn.CanConvertTo(property, context))
			return true;
		if (node is not ElementNode elementNode)
			return false;
		if (!context.Variables.TryGetValue(elementNode, out var localVar))
			return false;
		if (localVar.Type.InheritsFrom(property.Type, context))
			return true;
		if (property.Type.IsInterface() && localVar.Type.Implements(property.Type))
			return true;

		if (property.Type.Equals(context.Compilation.ObjectType, SymbolEqualityComparer.Default))
			return true;

		if (context.Compilation.HasImplicitConversion(localVar.Type, property.Type))
			return true;

		if (HasDoubleImplicitConversion(localVar.Type, property.Type, context, out _))
			return true;

		if (HasExplicitConversion(localVar.Type, property.Type, context))
			return true;

		//TODO could we replace this by a runimt check (generating a if/else) ?            
		if (localVar.Type.Equals(context.Compilation.ObjectType, SymbolEqualityComparer.Default))
			return true;

		return false;
	}

	static bool CanSetDynamicResource(IFieldSymbol? bpFieldSymbol, INode node, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate getNodeValue)
	{
		if (bpFieldSymbol == null)
			return false;
		if (node is not ElementNode en)
			return false;

		//TODO we could get the type directly from the XmlType of the node, so no need to instantiate de extension at all
		if (!context.Variables.TryGetValue(en, out var localVar))
			return false;

		return localVar.Type.InheritsFrom(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Internals.DynamicResource")!, context);
	}

	static void SetDynamicResource(IndentedTextWriter writer, ILocalValue parentVar, IFieldSymbol fieldSymbol, INode valueNode, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate getNodeValue)
		=> writer.WriteLine($"((global::Microsoft.Maui.Controls.Internals.IDynamicResourceHandler){parentVar.ValueAccessor}).SetDynamicResource({fieldSymbol.ToFQDisplayString()}, {(getNodeValue(valueNode, context.Compilation.ObjectType)).ValueAccessor}.Key);");

	static bool CanConnectEvent(ILocalValue parentVar, string localName, INode valueNode, bool attached, SourceGenContext context)
	{
		if (attached)
			return false;
		if (!parentVar.Type.GetAllEvents(localName, context).Any())
			return false;

		// Accept ValueNode with string (method name) or Expression (lambda)
		if (valueNode is ValueNode vn)
		{
			if (vn.Value is string)
				return true;
			if (vn.Value is Expression)
				return true;
		}
		return false;
	}

	static void ConnectEvent(IndentedTextWriter writer, ILocalValue parentVar, string localName, INode valueNode, SourceGenContext context, bool treeOrder, IndentedTextWriter? icWriter, ILocalValue? inflatorVar)
	{
		var eventSymbol = parentVar.Type.GetAllEvents(localName, context).First();
		var eventType = eventSymbol.Type;
		var vn = (ValueNode)valueNode;

		// Handle lambda expressions
		if (vn.Value is Expression expression)
		{
			// Check for method group reference in lambda body (missing parentheses)
			var methodGroupRef = CSharpExpressionHelpers.DetectLambdaMethodGroupReference(expression.Code);
			if (methodGroupRef != null)
			{
				var (methodGroup, suggestion) = methodGroupRef.Value;
				var location = LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)valueNode, expression.Code);
				context.ReportDiagnostic(Diagnostic.Create(Descriptors.LambdaMethodGroupReference, location, methodGroup, suggestion));
				return;
			}

			if (treeOrder && icWriter != null && inflatorVar != null)
			{
				writer = icWriter;
				parentVar = inflatorVar;
			}
			// Transform quotes with semantic context
			var transformedCode = CSharpExpressionHelpers.TransformQuotesWithSemantics(
				expression.Code, context.Compilation, context.RootType);
			using (context.ProjectItem.EnableLineInfo ? PrePost.NewLineInfo(writer, (IXmlLineInfo)valueNode, context.ProjectItem) : PrePost.NoBlock())
			{
				writer.WriteLine($"{parentVar.ValueAccessor}.{localName} += {transformedCode};");
			}
			return;
		}

		// Original method name handler logic
		var handler = (string)vn.Value;
		var handlerSymbol = context.RootType.GetAllMethods(handler, context).FirstOrDefault(m =>
		{
			if (m.Name != handler)
				return false;
			var invoke = eventType.GetAllMethods("Invoke", context).FirstOrDefault();
			if (invoke.Parameters.Length != m.Parameters.Length)
				return false;
			if (!invoke.ReturnType.InheritsFrom(m.ReturnType, context))
				return false;
			for (int i = 0; i < invoke.Parameters.Length; i++)
			{
				if (!invoke.Parameters[i].Type.InheritsFrom(m.Parameters[i].Type, context))
					return false;
			}
			return true;
		});
		if (handlerSymbol == null)
		{
			var location = LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)valueNode, handler);
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.MissingEventHandler, location, handler, context.RootType.ToFQDisplayString()));
			return;
		}
		if (treeOrder && icWriter != null && inflatorVar != null)
		{
			writer = icWriter;
			parentVar = inflatorVar;
		}
		using (context.ProjectItem.EnableLineInfo ? PrePost.NewLineInfo(writer, (IXmlLineInfo)valueNode, context.ProjectItem) : PrePost.NoBlock())
		{
			var eventHandlerAccessor = CodeBehindCodeWriter.GetEventHandlerAccessor(context.ProjectItem, context.Compilation);
			if (eventHandlerAccessor is null)
			{
				writer.WriteLine($"{parentVar.ValueAccessor}.{localName} += {handler};");
			}
			else
			{
				var delegateType = eventType.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToFQDisplayString();
				using (PrePost.NewBlock(writer))
				{
					writer.WriteLine($"var __xamlHandler = new {delegateType}({handler});");
					writer.WriteLine($"{parentVar.ValueAccessor}.{localName} += __xamlHandler;");
					writer.WriteLine($"{eventHandlerAccessor}().GetOrCreateValue({parentVar.ValueAccessor})[{Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(localName, true)}] = __xamlHandler;");
				}
			}
		}
	}

	static bool CanSetValue(IFieldSymbol? bpFieldSymbol, INode node, ITypeSymbol parentType, string localName, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate getNodeValue, out string? explicitPropertyName)
	{
		explicitPropertyName = null;

		if (bpFieldSymbol != null)
		{
			// Normal BP case - apply existing logic
			if (node is ValueNode vn && vn.CanConvertTo(bpFieldSymbol, context))
				return true;
			if (node is not ElementNode en)
				return false;

			var localVar = getNodeValue(en, context.Compilation.ObjectType);

			// If it's an attached BP, there's no second chance to handle IMarkupExtensions, so we try here.
			// Worst case scenario ? InvalidCastException at runtime
			if (localVar.Type.Equals(context.Compilation.ObjectType, SymbolEqualityComparer.Default))
				return true;

			var bpTypeAndConverter = bpFieldSymbol.GetBPTypeAndConverter(context);
			if (context.Compilation.HasImplicitConversion(localVar.Type, bpTypeAndConverter?.type))
				return true;

			if (HasDoubleImplicitConversion(localVar.Type, bpTypeAndConverter?.type, context, out _))
				return true;

			if (HasExplicitConversion(localVar.Type, bpTypeAndConverter?.type, context))
				return true;

			if (localVar.Type.InheritsFrom(bpTypeAndConverter?.type!, context))
				return true;

			if (bpFieldSymbol.Type.IsInterface() && localVar.Type.Implements(bpTypeAndConverter?.type!))
				return true;

			return false;
		}

		// Heuristic: If BP is null but the type has a property/field with a BindablePropertyAttribute,
		// assume the BP will be generated by another source generator
		// Only apply this for non-BindingBase nodes (CanSetBinding handles BindingBase)
		if (!string.IsNullOrEmpty(localName) && !IsBindingBaseNode(node, context))
		{
			return parentType.HasBindablePropertyHeuristic(localName, context, out explicitPropertyName);
		}

		return false;
	}

	static void SetValue(IndentedTextWriter writer, ILocalValue parentVar, IFieldSymbol? bpFieldSymbol, string localName, string? explicitPropertyName, INode node, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate getNodeValue)
	{
		// Determine bindable property name: use BP field symbol if available, otherwise use heuristic
		var bpName = bpFieldSymbol != null
			? bpFieldSymbol.ToFQDisplayString()
			: $"{parentVar.Type.ToFQDisplayString()}.{explicitPropertyName ?? $"{localName}Property"}";

		var pType = bpFieldSymbol?.GetBPTypeAndConverter(context)?.type;
		var property = bpFieldSymbol == null ? parentVar.Type.GetAllProperties(localName, context).FirstOrDefault() : null;

		if (node is ValueNode valueNode)
		{
			// An untyped C# expression can evaluate to a binding that SetValue handles before checking IsReadOnly.
			if (valueNode.Value is not Expression)
				ReportReadOnlyAssignment();

			using (context.ProjectItem.EnableLineInfo ? PrePost.NewLineInfo(writer, (IXmlLineInfo)node, context.ProjectItem) : PrePost.NoBlock())
			{
				var valueString = bpFieldSymbol != null
					? valueNode.ConvertTo(bpFieldSymbol, writer, context, parentVar)
					: (property != null ? valueNode.ConvertTo(property, writer, context, parentVar) : getNodeValue(node, context.Compilation.ObjectType).ValueAccessor);
				writer.WriteLine($"{parentVar.ValueAccessor}.SetValue({bpName}, {valueString});");
			}
		}
		else if (node is ElementNode elementNode)
		{
			using (context.ProjectItem.EnableLineInfo ? PrePost.NewLineInfo(writer, (IXmlLineInfo)node, context.ProjectItem) : PrePost.NoBlock())
			{
				var localVar = getNodeValue(elementNode, context.Compilation.ObjectType);
				// An object-typed result can be a BindingBase that SetValue handles before checking IsReadOnly.
				if (localVar.Type.SpecialType != SpecialType.System_Object)
					ReportReadOnlyAssignment();

				var cast = string.Empty;

				if (bpFieldSymbol != null)
				{
					// BP case: check for double implicit conversion first
					if (HasDoubleImplicitConversion(localVar.Type, pType, context, out var conv))
					{
						cast = "(" + conv!.ReturnType.ToFQDisplayString() + ")";
					}
					else if (pType != null && !context.Compilation.HasImplicitConversion(localVar.Type, pType) && HasExplicitConversion(localVar.Type, pType, context))
					{
						// Only add cast if the source type is not object (object can be cast to anything at runtime)
						if (!localVar.Type.Equals(context.Compilation.ObjectType, SymbolEqualityComparer.Default))
						{
							cast = $"({pType.ToFQDisplayString()})";
						}
					}
				}
				else if (property != null && !context.Compilation.HasImplicitConversion(localVar.Type, property.Type))
				{
					cast = $"({property.Type.ToFQDisplayString()})";
				}

				writer.WriteLine($"{parentVar.ValueAccessor}.SetValue({bpName}, {cast}{localVar.ValueAccessor});");
			}
		}

		void ReportReadOnlyAssignment()
		{
			if (bpFieldSymbol != null && IsReadOnlyBindableProperty(bpFieldSymbol, context))
			{
				var location = LocationHelpers.LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)node, localName);
				context.ReportDiagnostic(Diagnostic.Create(Descriptors.ReadOnlyBindableProperty, location, localName, parentVar.Type.Name));
			}
		}
	}

	/// <summary>
	/// Determines whether a bindable property was created with <c>BindableProperty.CreateReadOnly</c>
	/// (or <c>CreateAttachedReadOnly</c>). <c>BindableObject.SetValue</c> ignores values for such properties.
	/// </summary>
	static bool IsReadOnlyBindableProperty(IFieldSymbol bpFieldSymbol, SourceGenContext context)
	{
		var compilation = context.Compilation;
		// In design-time builds a compilation reference can expose declarations from another project.
		if (bpFieldSymbol.DeclaringSyntaxReferences.Length > 0
			&& compilation.GetMetadataReference(bpFieldSymbol.ContainingAssembly) is CompilationReference compilationReference)
			compilation = compilationReference.Compilation;

		var bindablePropertyKeyType = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindablePropertyKey");
		if (bindablePropertyKeyType == null)
			return false;

		// Source: read-only BPs are initialized from a BindablePropertyKey (e.g. FooPropertyKey.BindableProperty)
		if (bpFieldSymbol.DeclaringSyntaxReferences.Length > 0)
		{
			foreach (var reference in bpFieldSymbol.DeclaringSyntaxReferences)
			{
				if (!compilation.ContainsSyntaxTree(reference.SyntaxTree))
					continue;

				if (reference.GetSyntax() is not VariableDeclaratorSyntax { Initializer.Value: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "BindableProperty" } memberAccess })
					continue;
				var semanticModel = compilation.GetSemanticModel(reference.SyntaxTree);
				if (SymbolEqualityComparer.Default.Equals(semanticModel.GetTypeInfo(memberAccess.Expression).Type, bindablePropertyKeyType))
					return true;
			}
			return false;
		}

		// Metadata: by convention, the key of a read-only FooProperty is a FooPropertyKey field declared next to it.
		// An inaccessible CLR setter is not proof: writable BPs can have non-public setters (e.g. LongPressGestureRecognizer.State).
		if (!bpFieldSymbol.Name.EndsWith("Property", StringComparison.Ordinal))
			return false;

		var keyName = bpFieldSymbol.Name + "Key";
		var declaringType = bpFieldSymbol.ContainingType;
		if (declaringType.GetMembers(keyName).OfType<IFieldSymbol>().Any(f => SymbolEqualityComparer.Default.Equals(f.Type, bindablePropertyKeyType)))
			return true;

		// Key fields are usually private, and Roslyn doesn't import private members from metadata, so read the PE metadata directly.
		// If it isn't available, don't warn.
		return HasBindablePropertyKeyFieldInMetadata(declaringType, keyName, bindablePropertyKeyType, context);
	}

	static bool HasBindablePropertyKeyFieldInMetadata(INamedTypeSymbol declaringType, string keyName, INamedTypeSymbol bindablePropertyKeyType, SourceGenContext context)
	{
		if (context.Compilation.GetMetadataReference(declaringType.ContainingAssembly) is not PortableExecutableReference peReference)
			return false;

		AssemblyMetadata? assemblyMetadata;
		try
		{
			assemblyMetadata = peReference.GetMetadata() as AssemblyMetadata;
		}
		catch (Exception e) when (e is BadImageFormatException or System.IO.IOException)
		{
			return false;
		}
		if (assemblyMetadata == null)
			return false;

		var keyTypeNamespace = GetMetadataNamespace(bindablePropertyKeyType);
		foreach (var module in assemblyMetadata.GetModules())
		{
			var reader = module.GetMetadataReader();
			foreach (var typeHandle in reader.TypeDefinitions)
			{
				var typeDefinition = reader.GetTypeDefinition(typeHandle);
				if (!IsTypeDefinitionOf(reader, typeDefinition, declaringType))
					continue;

				foreach (var fieldHandle in typeDefinition.GetFields())
				{
					var field = reader.GetFieldDefinition(fieldHandle);
					if (!reader.StringComparer.Equals(field.Name, keyName))
						continue;

					var signature = reader.GetBlobReader(field.Signature);
					if (signature.ReadSignatureHeader().Kind != SRM.SignatureKind.Field
						|| signature.ReadSignatureTypeCode() != SRM.SignatureTypeCode.TypeHandle)
						return false;

					var fieldType = signature.ReadTypeHandle();
					return fieldType.Kind switch
					{
						SRM.HandleKind.TypeReference => IsNamed(reader, reader.GetTypeReference((SRM.TypeReferenceHandle)fieldType).Name, reader.GetTypeReference((SRM.TypeReferenceHandle)fieldType).Namespace),
						SRM.HandleKind.TypeDefinition => IsNamed(reader, reader.GetTypeDefinition((SRM.TypeDefinitionHandle)fieldType).Name, reader.GetTypeDefinition((SRM.TypeDefinitionHandle)fieldType).Namespace),
						_ => false,
					};
				}
				return false;
			}
		}
		return false;

		bool IsNamed(SRM.MetadataReader reader, SRM.StringHandle name, SRM.StringHandle @namespace)
			=> reader.StringComparer.Equals(name, bindablePropertyKeyType.MetadataName) && reader.StringComparer.Equals(@namespace, keyTypeNamespace);
	}

	static bool IsTypeDefinitionOf(SRM.MetadataReader reader, SRM.TypeDefinition typeDefinition, INamedTypeSymbol type)
	{
		if (!reader.StringComparer.Equals(typeDefinition.Name, type.MetadataName))
			return false;

		var declaringTypeHandle = typeDefinition.GetDeclaringType();
		if (type.ContainingType is INamedTypeSymbol containingType)
			return !declaringTypeHandle.IsNil && IsTypeDefinitionOf(reader, reader.GetTypeDefinition(declaringTypeHandle), containingType);

		return declaringTypeHandle.IsNil && reader.StringComparer.Equals(typeDefinition.Namespace, GetMetadataNamespace(type));
	}

	static string GetMetadataNamespace(INamedTypeSymbol type)
	{
		var parts = new List<string>();
		for (var ns = type.ContainingNamespace; ns != null && !ns.IsGlobalNamespace; ns = ns.ContainingNamespace)
			parts.Insert(0, ns.Name);
		return string.Join(".", parts);
	}

	internal static bool CanGet(ILocalValue parentVar, string localName, SourceGenContext context, out ITypeSymbol? propertyType, out IPropertySymbol? propertySymbol)
		=> CanGet(parentVar.Type, localName, context, out propertyType, out propertySymbol);

	internal static bool CanGet(ITypeSymbol parentType, string localName, SourceGenContext context, out ITypeSymbol? propertyType, out IPropertySymbol? propertySymbol)
	{
		propertyType = null;
		if ((propertySymbol = parentType.GetAllProperties(localName, context).FirstOrDefault()) == null)
			return false;
		if (propertySymbol!.GetMethod is not IMethodSymbol propertyGetter || !propertyGetter.IsPublic() || propertyGetter.IsStatic)
			return false;

		propertyType = propertySymbol.Type;
		return true;
	}

	internal static bool CanGetValue(ILocalValue parentVar, IFieldSymbol? bpFieldSymbol, bool attached, SourceGenContext context, out ITypeSymbol? propertyType)
	{
		propertyType = null;
		if (bpFieldSymbol == null)
			return false;

		if (!parentVar.Type.InheritsFrom(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindableObject")!, context))
			return false;

		propertyType = bpFieldSymbol.GetBPTypeAndConverter(context)?.type;
		return true;
	}

	internal static bool HasDoubleImplicitConversion(ITypeSymbol? fromType, ITypeSymbol? toType, SourceGenContext context, out IMethodSymbol? op)
	{
		op = null;
		if (fromType == null || toType == null)
			return false;

		//return false, no need to multiple cast here    
		if (context.Compilation.HasImplicitConversion(fromType, toType))
			return false;

		IMethodSymbol[] implicitOps =
			[
				.. fromType.GetMembers().OfType<IMethodSymbol>().Where(m => m.MethodKind == MethodKind.Conversion),
				.. toType.GetMembers().OfType<IMethodSymbol>().Where(m => m.MethodKind == MethodKind.Conversion)
			];

		foreach (var implicitOp in implicitOps)
		{
			if (context.Compilation.HasImplicitConversion(fromType, implicitOp.Parameters[0].Type)
				&& context.Compilation.HasImplicitConversion(implicitOp.ReturnType, toType))
			{
				op = implicitOp;
				return true;
			}
		}

		return false;
	}

	static bool HasExplicitConversion(ITypeSymbol? fromType, ITypeSymbol? toType, SourceGenContext context)
	{
		if (fromType == null || toType == null)
			return false;

		// If there's already an implicit conversion, we don't need explicit cast
		if (context.Compilation.HasImplicitConversion(fromType, toType))
			return false;

		// Check for explicit conversion operators on both types
		IMethodSymbol[] conversionOps =
			[
				.. fromType.GetMembers().OfType<IMethodSymbol>().Where(m => m.MethodKind == MethodKind.Conversion),
				.. toType.GetMembers().OfType<IMethodSymbol>().Where(m => m.MethodKind == MethodKind.Conversion)
			];

		foreach (var conversionOp in conversionOps)
		{
			// Check if this conversion operator can convert fromType to toType
			if (SymbolEqualityComparer.Default.Equals(conversionOp.Parameters[0].Type, fromType) &&
				SymbolEqualityComparer.Default.Equals(conversionOp.ReturnType, toType))
			{
				return true;
			}
		}

		// Check for valid reference type casts (inheritance or interface)
		// Only allow if both are collections or both are non-collections
		if (fromType.IsReferenceType && toType.IsReferenceType)
		{
			var fromIsCollection = fromType.AllInterfaces.Any(i => i.ToString() == "System.Collections.IEnumerable") && fromType.SpecialType != SpecialType.System_String;
			var toIsCollection = toType.AllInterfaces.Any(i => i.ToString() == "System.Collections.IEnumerable") && toType.SpecialType != SpecialType.System_String;

			// Both must be collections, or both must be non-collections
			if (fromIsCollection == toIsCollection)
			{
				// Same inheritance chain or one is an interface
				if (fromType.InheritsFrom(toType, context) ||
					toType.InheritsFrom(fromType, context) ||
					toType.TypeKind == TypeKind.Interface ||
					fromType.TypeKind == TypeKind.Interface)
				{
					return true;
				}
			}
		}

		return false;
	}

	static void Set(IndentedTextWriter writer, ILocalValue parentVar, string localName, INode node, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate getNodeValue)
	{
		var property = GetInstanceProperty(parentVar.Type, localName, context)!;

		if (node is ValueNode valueNode)
		{
			using (context.ProjectItem.EnableLineInfo ? PrePost.NewLineInfo(writer, (IXmlLineInfo)node, context.ProjectItem) : PrePost.NoBlock())
			{
				PreserveXamlTypeDependency(property, valueNode, context);
				var valueString = valueNode.ConvertTo(property, writer, context, parentVar);
				writer.WriteLine($"{parentVar.ValueAccessor}.{EscapeIdentifier(localName)} = {valueString};");
			}
		}
		else if (node is ElementNode elementNode)
			using (context.ProjectItem.EnableLineInfo ? PrePost.NewLineInfo(writer, (IXmlLineInfo)node, context.ProjectItem) : PrePost.NoBlock())
			{
				PreserveXamlTypeDependency(property, elementNode, context);
				var localVar = getNodeValue(elementNode, context.Compilation.ObjectType);
				string intermediateCast = HasDoubleImplicitConversion(localVar.Type, property.Type, context, out var conv) ? "(" + conv!.ReturnType.ToFQDisplayString() + ")" : string.Empty;
				writer.WriteLine($"{parentVar.ValueAccessor}.{EscapeIdentifier(localName)} = ({property.Type.ToFQDisplayString()}){intermediateCast}{localVar.ValueAccessor};");
			}
	}

	static void PreserveXamlTypeDependency(IPropertySymbol property, INode node, SourceGenContext context)
	{
		const string attributeName = "global::Microsoft.AspNetCore.Components.WebView.Maui.XamlTypeDependencyAttribute";
		var attribute = property.GetAttributes()
			.FirstOrDefault(attribute => attribute.AttributeClass?.ToFQDisplayString() == attributeName);
		if (attribute is null
			|| attribute.ConstructorArguments.Length != 1
			|| attribute.ConstructorArguments[0].Value is not int memberTypes)
		{
			return;
		}

		if (node is ElementNode elementNode
			&& elementNode.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var extensionType)
			&& SymbolEqualityComparer.Default.Equals(
				extensionType,
				context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.TypeExtension"))
			&& context.Types.TryGetValue(node, out var type))
		{
			context.AddTypeDependency(type, memberTypes);
		}
		else if (node is ValueNode valueNode
			&& valueNode.Value is string typeName
			&& TypeConverters.TypeTypeConverter.ResolveType(typeName, valueNode, context) is { } resolvedType)
		{
			context.AddTypeDependency(resolvedType, memberTypes);
		}
	}

	static IPropertySymbol? GetInstanceProperty(ITypeSymbol targetType, string name, SourceGenContext context)
		=> targetType.GetAllProperties(name, context)
			.FirstOrDefault(property => targetType.TypeKind == TypeKind.Interface || property.ContainingType.TypeKind != TypeKind.Interface);

	static bool CanSetBinding(IFieldSymbol? bpFieldSymbol, INode node, ITypeSymbol parentType, string localName, SourceGenContext context, out string? explicitPropertyName)
	{
		explicitPropertyName = null;

		// Check if it's a BindingBase node
		if (!IsBindingBaseNode(node, context))
			return false;

		// If we have a BP field symbol, we can set binding
		if (bpFieldSymbol != null)
			return true;

		// Heuristic: If BP is null but the type has a property/field with a BindablePropertyAttribute,
		// assume the BP will be generated by another source generator
		if (!string.IsNullOrEmpty(localName))
			return parentType.HasBindablePropertyHeuristic(localName, context, out explicitPropertyName);

		return false;
	}

	static void SetBinding(IndentedTextWriter writer, ILocalValue parentVar, IFieldSymbol? bpFieldSymbol, string localName, string? explicitPropertyName, INode node, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate getNodeValue)
	{
		ReportRelativeSourceBindingOnNonElement(parentVar.Type, localName, (ElementNode)node, context);

		var localVariable = getNodeValue((ElementNode)node, context.Compilation.ObjectType);

		if (bpFieldSymbol != null)
		{
			// Normal case: we have the BP field symbol
			writer.WriteLine($"{parentVar.ValueAccessor}.SetBinding({bpFieldSymbol.ToFQDisplayString()}, {localVariable.ValueAccessor});");
		}
		else
		{
			// Heuristic case: generate SetBinding call using the expected BindableProperty name
			// Use explicit property name if provided by attribute, otherwise use the default {localName}Property format
			var bpName = explicitPropertyName ?? $"{localName}Property";
			writer.WriteLine($"{parentVar.ValueAccessor}.SetBinding({parentVar.Type.ToFQDisplayString()}.{bpName}, {localVariable.ValueAccessor});");
		}
	}

	/// <summary>
	/// RelativeSource bindings (including TemplateBinding) are resolved from the target's position in the
	/// element tree, so <c>Binding.Apply</c> throws when the target is a <c>BindableObject</c> that is not an
	/// <c>Element</c> or a <c>Behavior</c>. Behaviors resolve from their associated element (or themselves
	/// for <c>Self</c>).
	/// </summary>
	static void ReportRelativeSourceBindingOnNonElement(ITypeSymbol targetType, string localName, ElementNode bindingNode, SourceGenContext context)
	{
		if (!IsRelativeSourceBinding(bindingNode, context))
			return;

		var bindableObject = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindableObject");
		var element = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Element");
		var behavior = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Behavior");
		if (bindableObject is null || element is null
			|| !targetType.InheritsFrom(bindableObject, context)
			|| targetType.InheritsFrom(element, context)
			|| (behavior is not null && targetType.InheritsFrom(behavior, context)))
			return;

		var location = LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)bindingNode, localName);
		context.ReportDiagnostic(Diagnostic.Create(Descriptors.RelativeSourceBindingOnNonElement, location, localName, targetType.Name));
	}

	static bool IsRelativeSourceBinding(ElementNode bindingNode, SourceGenContext context)
	{
		switch (bindingNode.XmlType.Name)
		{
			case "TemplateBinding" or "TemplateBindingExtension":
				return IsFrameworkType(bindingNode, "Microsoft.Maui.Controls.Xaml.TemplateBindingExtension", context);
			case "Binding" or "BindingExtension":
				break;
			default:
				return false;
		}

		if (!IsFrameworkType(bindingNode, "Microsoft.Maui.Controls.Xaml.BindingExtension", context)
			&& !IsFrameworkType(bindingNode, "Microsoft.Maui.Controls.Binding", context))
			return false;

		foreach (var property in bindingNode.Properties)
		{
			if (property.Key.LocalName == "Source" && property.Value is ElementNode sourceNode)
				return IsFrameworkType(sourceNode, "Microsoft.Maui.Controls.Xaml.RelativeSourceExtension", context);
		}

		return false;
	}

	static bool IsFrameworkType(ElementNode node, string metadataName, SourceGenContext context)
		=> node.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var type)
			&& type is not null
			&& SymbolEqualityComparer.Default.Equals(type, context.Compilation.GetTypeByMetadataName(metadataName));

	static bool CanAdd(ILocalValue parentVar, string localName, IFieldSymbol? bpFieldSymbol, bool attached, INode valueNode, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate getNodeValue)
	{
		//if localname is null, we're adding to the parentVar, not one of it's property
		if (valueNode is not ElementNode en)
			return false;

		ITypeSymbol? propertyType = null;
		if (localName != null
			&& !CanGetValue(parentVar, bpFieldSymbol, attached, context, out propertyType)
			&& !CanGet(parentVar, localName, context, out propertyType, out _))
			return false;

		if (!context.Variables.TryGetValue(en, out var childVar))
			return false;

		if (CanAddToResourceDictionary(parentVar, localName != null ? propertyType! : parentVar.Type, en, context, getNodeValue))
			return true;

		//FIXME should be better and test for value type
		if ((localName != null ? propertyType! : parentVar.Type).CanAdd(context))
			return true;

		return false;

	}

	static void Add(IndentedTextWriter writer, ILocalValue parentVar, XmlName propertyName, INode valueNode, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate getNodeValue)
	{
		//if localname is null, we're adding to the parentVar, not one of it's property
		var localName = propertyName.LocalName;
		bool attached = false;
		var bpFieldSymbol = localName != null ? parentVar.Type.GetBindableProperty(propertyName.NamespaceURI, ref localName, out attached, context, valueNode as IXmlLineInfo) : null;
		IPropertySymbol? propertySymbol = null;
		ITypeSymbol? propertyType = null;

		if (localName != null)
			//one of those will return true, but we need the propertyType
			_ = CanGetValue(parentVar, bpFieldSymbol, attached, context, out propertyType) || CanGet(parentVar, localName, context, out propertyType, out propertySymbol);

		else
			propertyType = parentVar.Type;

		if (CanAddToResourceDictionary(parentVar, propertyType!, (ElementNode)valueNode, context, getNodeValue))
		{
			ILocalValue rdAccessor;
			if (localName != null)
				rdAccessor = new DirectValue(propertyType!, GetOrGetValue(parentVar, bpFieldSymbol, propertySymbol, valueNode, context));
			else
				rdAccessor = parentVar;

			AddToResourceDictionary(writer, rdAccessor, (ElementNode)valueNode, context, getNodeValue);
			return;
		}

		ITypeSymbol itemType;
		if (propertyType!.ImplementsGeneric(context.Compilation.GetTypeByMetadataName("System.Collections.Generic.IEnumerable`1")!, out var typeArguments))
			itemType = typeArguments[0];
		else
			itemType = context.Compilation.ObjectType;

		var adder = GetCollectionAdder(propertyType!, context)!;
		var receiverType = adder.ReceiverType;

		var parentObj = $"{parentVar.ValueAccessor}.{localName}";
		if (bpFieldSymbol != null)
		{
			var typeandconverter = bpFieldSymbol.GetBPTypeAndConverter(context);
			parentObj = $"(({typeandconverter?.type.ToFQDisplayString()}){parentVar.ValueAccessor}.GetValue({bpFieldSymbol.ToFQDisplayString()}))";
		}

		if (receiverType is not null && !propertyType!.Equals(receiverType, SymbolEqualityComparer.Default))
			parentObj = $"(({receiverType.ToFQDisplayString()}){parentObj})";

		//look for intermediate implicit casts
		string cast = string.Empty;
		if (HasDoubleImplicitConversion(getNodeValue(valueNode, context.Compilation.ObjectType).Type, itemType, context, out var conv))
			cast = "(" + conv!.ReturnType.ToFQDisplayString() + ")";

		using (context.ProjectItem.EnableLineInfo ? PrePost.NewLineInfo(writer, (IXmlLineInfo)valueNode, context.ProjectItem) : PrePost.NoBlock())
			writer.WriteLine($"{parentObj}.Add(({itemType.ToFQDisplayString()}){cast}{getNodeValue(valueNode, context.Compilation.ObjectType).ValueAccessor});");
	}

	internal static IMethodSymbol? GetCollectionAdder(ITypeSymbol collectionType, SourceGenContext context)
		=> collectionType.GetAllMethods("Add", context).FirstOrDefault(m => m.Parameters.Length == 1);

	static bool IsBindingBaseNode(INode node, SourceGenContext context)
	{
		if (node is not ElementNode en)
			return false;
		if (!context.Variables.TryGetValue(en, out var localVariable))
			return false;

		var bindingBaseSymbol = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindingBase")!;

		if (localVariable.Type.InheritsFrom(bindingBaseSymbol, context))
			return true;

		if (context.Compilation.HasImplicitConversion(localVariable.Type, bindingBaseSymbol))
			return true;

		return false;
	}

	/// <summary>
	/// Handles C# expressions that should generate TypedBindings (when referencing x:DataType members).
	/// Returns true if the expression was handled, false if it should fall through to other handlers.
	/// </summary>
	static bool TryHandleExpressionBinding(IndentedTextWriter writer, ILocalValue parentVar, IFieldSymbol? bpFieldSymbol, string localName, INode valueNode, SourceGenContext context)
	{
		if (TryHandleExpressionBindingCore(writer, parentVar, bpFieldSymbol, localName, valueNode, context))
			return true;

		// BindBack only makes sense on a binding; don't silently drop it when the expression becomes a one-time value
		if (valueNode is ValueNode { Value: Expression { BindBack: { } bindBack } expression })
		{
			var location = LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)valueNode, expression.Code);
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.BindBackRequiresBinding, location, bindBack, expression.Code));
			return true;
		}

		return false;
	}

	static bool TryHandleExpressionBindingCore(IndentedTextWriter writer, ILocalValue parentVar, IFieldSymbol? bpFieldSymbol, string localName, INode valueNode, SourceGenContext context)
	{
		// Only handle ValueNode with Expression value
		if (valueNode is not ValueNode vn || vn.Value is not Expression expression)
			return false;

		// Need a BindableProperty (or heuristic attribute) to set a binding
		string? explicitPropertyName = null;
		if (bpFieldSymbol == null && (string.IsNullOrEmpty(localName) || !parentVar.Type.HasBindablePropertyHeuristic(localName, context, out explicitPropertyName)))
			return false;

		// Get the parent ElementNode to find x:DataType
		var parentElement = valueNode.Parent as ElementNode;
		if (parentElement == null)
			return false;

		if (TryHandleNamedElementExpression(writer, parentVar, bpFieldSymbol, localName, explicitPropertyName, expression.Code, context, vn, parentElement))
			return true;

		// Try to get x:DataType from the element tree
		if (!XDataTypeResolver.TryGetXDataType(parentElement, context, out var dataTypeSymbol) || dataTypeSymbol == null)
		{
			if (IsExplicitAsyncBinding(expression.Code, context.RootType, compilation: context.Compilation))
			{
				context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError,
					LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)valueNode, expression.Code),
					"Explicit asynchronous bindings require x:DataType."));
				return true;
			}
			// No x:DataType - expression is a local 'this' reference, let SetValue handle it
			return false;
		}

		if (IsExplicitAsyncBinding(expression.Code, context.RootType, dataTypeSymbol, context.Compilation))
		{
			SetExpressionBinding(writer, parentVar, bpFieldSymbol, localName, explicitPropertyName, expression.Code, expression.BindBack, dataTypeSymbol, context, vn);
			return true;
		}

		// Analyze the expression for mixed local+binding scenarios
		var analysis = ExpressionAnalyzer.Analyze(expression.Code, "__source", dataTypeSymbol, context.RootType, context.Compilation);

		// Check for ambiguity first - resolve the expression
		var resolution = MemberResolver.Resolve(expression.Code, context.RootType, dataTypeSymbol, context.Compilation);

		// Handle ambiguous case - always an error
		if (resolution.Location == MemberLocation.Both)
		{
			var bothLocation = LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)valueNode, expression.Code);
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.AmbiguousMemberExpression, bothLocation, resolution.RootIdentifier, context.RootType?.Name ?? "this", dataTypeSymbol.Name));
			return true; // Handled (with error)
		}

		// Warn if member name conflicts with a well-known static type
		if (resolution.ConflictsWithStaticType)
		{
			var staticLocation = LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)valueNode, expression.Code);
			var typeName = resolution.Location == MemberLocation.This ? (context.RootType?.Name ?? "this") : dataTypeSymbol.Name;
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.AmbiguousMemberWithStaticType, staticLocation, resolution.RootIdentifier, typeName));
			// Continue processing - this is just a warning
		}

		// Handle not-found case for simple identifiers
		if (resolution.Location == MemberLocation.Neither &&
			!string.IsNullOrEmpty(resolution.RootIdentifier) &&
			MemberResolver.IsSimpleIdentifier(expression.Code) &&
			!resolution.ResolvesToStaticType)
		{
			var neitherLocation = LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)valueNode, expression.Code);
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.MemberNotFound, neitherLocation, resolution.RootIdentifier, context.RootType?.Name ?? "this", dataTypeSymbol.Name));
			return true; // Handled (with error)
		}

		// Validate identifiers inside interpolated string holes
		if (expression.Code.StartsWith("$\"", StringComparison.Ordinal) || expression.Code.StartsWith("$@\"", StringComparison.Ordinal))
		{
			var interpolatedIds = CSharpExpressionHelpers.ExtractInterpolatedStringIdentifierReferences(expression.Code);
			foreach (var idReference in interpolatedIds)
			{
				var id = idReference.Identifier;
				var idResolution = MemberResolver.Resolve(id, context.RootType, dataTypeSymbol, context.Compilation);
				if (idResolution.Location == MemberLocation.Neither &&
					!MemberResolver.HasMember(context.RootType, id, includeMethods: true, context.Compilation) &&
					!MemberResolver.HasMember(dataTypeSymbol, id, includeMethods: true, context.Compilation) &&
					!MemberResolver.ResolvesToType(context.Compilation, idReference.TypeReferenceCandidate, MemberResolver.GetContainingNamespace(context.RootType)))
				{
					var idLocation = LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)valueNode, expression.Code);
					context.ReportDiagnostic(Diagnostic.Create(Descriptors.MemberNotFound, idLocation, id, context.RootType?.Name ?? "this", dataTypeSymbol.Name));
					return true; // Handled (with error)
				}
			}
		}

		if (resolution.Location == MemberLocation.Neither &&
			resolution.ResolvesToStaticType &&
			MemberResolver.IsSimpleIdentifier(expression.Code))
		{
			// Pure static member access should be emitted as a SetValue expression, not a binding.
			return false;
		}

		// If we have binding handlers, this needs a TypedBinding
		// This covers complex expressions like (Price * TaxRate) where MemberResolver returns Neither
		if (analysis.HasBindingProperties)
		{
			SetExpressionBinding(writer, parentVar, bpFieldSymbol, localName, explicitPropertyName, expression.Code, expression.BindBack, dataTypeSymbol, context, vn);
			return true;
		}

		// Handle based on member location
		switch (resolution.Location)
		{
			case MemberLocation.This:
			case MemberLocation.ForcedThis:
				// Local expression - let SetValue handle it
				return false;

			case MemberLocation.DataType:
			case MemberLocation.ForcedDataType:
				// Binding expression - generate TypedBinding
				SetExpressionBinding(writer, parentVar, bpFieldSymbol, localName, explicitPropertyName, resolution.Expression, expression.BindBack, dataTypeSymbol, context, vn);
				return true;

			case MemberLocation.Neither:
				// Complex expression with no binding properties - let SetValue handle it
				return false;

			default:
				return false;
		}
	}

	/// <summary>
	/// Generates a TypedBinding for a C# expression that references x:DataType members.
	/// Overload for UC: accepts string accessors instead of IC's ILocalValue/IFieldSymbol.
	/// </summary>
	internal static void SetExpressionBindingForUC(IndentedTextWriter writer, string targetAccessor, string bpFieldFqn, string expression, ITypeSymbol dataTypeSymbol, INamedTypeSymbol rootType, Compilation compilation, string? bindBack = null)
	{
		if (TryGetExplicitBinding(expression, bindBack, dataTypeSymbol, rootType, compilation, out var explicitBinding, out var explicitAnalysis, out var error))
		{
			if (error is null)
				WriteExplicitExpressionBinding(writer, targetAccessor, bpFieldFqn, explicitBinding, explicitAnalysis);
			return;
		}
		var sourceTypeName = dataTypeSymbol.ToFQDisplayString();

		var transformedExpression = CSharpExpressionHelpers.TransformQuotesWithSemantics(
			expression, compilation, dataTypeSymbol, rootType);

		var analysis = ExpressionAnalyzer.Analyze(transformedExpression, "__source", dataTypeSymbol, rootType, compilation);
		var handlers = analysis.Handlers;

		var expressionType = ResolveExpressionType(transformedExpression, dataTypeSymbol, context: null, compilation)
			?? CSharpExpressionHelpers.ResolveAsyncExpressionType(analysis, dataTypeSymbol, rootType, compilation)
			?? ResolveAsyncMemberExpressionType(analysis, dataTypeSymbol, context: null, compilation);
		ITypeSymbol? setterType = null;
		if (expressionType is null && bindBack is not null && TryGetBindBackMethod(dataTypeSymbol, bindBack, rootType, compilation, out var bindBackMethod, parameterCount: 1))
			setterType = bindBackMethod!.Parameters[0].Type;
		var inferGetterType = expressionType is null && ShouldInferBindBackGetterType(setterType, analysis, dataTypeSymbol, rootType, null, compilation);
		if (!inferGetterType)
			expressionType ??= setterType;
		var propertyTypeName = expressionType?.ToFQDisplayString() ?? "object";

		bool hasCaptures = analysis.Captures.Count > 0;
		if (hasCaptures || inferGetterType)
		{
			writer.WriteLine("{");
			writer.Indent++;
			if (inferGetterType)
				WriteExpressionBindingFactory(writer, sourceTypeName);
			foreach (var capture in analysis.Captures)
			{
				writer.WriteLine($"var {capture.CaptureVariable} = this.{capture.InvocationExpression};");
			}
		}

		writer.WriteLine($"{targetAccessor}.SetBinding({bpFieldFqn},");
		writer.Indent++;
		WriteExpressionBindingConstructor(writer, inferGetterType, sourceTypeName, propertyTypeName);
		writer.Indent++;

		var getterExpression = GetBindBackGetterExpression(analysis.TransformedExpression, setterType, compilation);
		if ((getterExpression.Contains("?.") || getterExpression.Contains("?[")) && !getterExpression.EndsWith("!", StringComparison.Ordinal))
			getterExpression += "!";
		WriteExpressionBindingGetter(writer, inferGetterType, sourceTypeName, getterExpression, expressionType, dataTypeSymbol, rootType, null, compilation, analysis.Captures);

		// UC intentionally skips the ExpressionNotSettable diagnostic (Descriptors.ExpressionNotSettable)
		// that IC emits for TwoWay-default BPs with non-settable expressions. During hot reload,
		// the developer is iterating rapidly and a warning would be noise - the IC already warned at build time.
		var writeInfo = GetExpressionWriteInfo(transformedExpression, dataTypeSymbol, context: null, compilation);
		if (bindBack is not null)
			WriteBindBackSetter(writer, bindBack);
		else if (analysis.IsSettable && writeInfo.Chain is { } chain)
			WriteChainBindingSetter(writer, chain);
		else if (analysis.IsSettable && writeInfo.Kind == ExpressionWriteKind.DirectAssignment)
			WriteExpressionBindingSetter(writer, analysis.TransformedExpression, dataTypeSymbol, null, compilation);
		else
			writer.WriteLine("null,");

		AppendExpressionListeners(writer, sourceTypeName, dataTypeSymbol, handlers, context: null, compilation);
		writer.Indent -= 2;

		if (hasCaptures || inferGetterType)
		{
			writer.Indent--;
			writer.WriteLine("}");
		}
	}

	static bool TryHandleNamedElementExpression(
		IndentedTextWriter writer,
		ILocalValue parentVar,
		IFieldSymbol? bpFieldSymbol,
		string localName,
		string? explicitPropertyName,
		string expression,
		SourceGenContext context,
		ValueNode valueNode,
		ElementNode parentElement)
	{
		if (!TryParseNamedElementMemberPath(expression, out var elementName, out var memberPath))
			return false;

		ILocalValue? source = null;
		ElementNode? node = parentElement;
		var currentContext = context;
		while (currentContext is not null && node is not null)
		{
			while (currentContext is not null && !currentContext.Scopes.ContainsKey(node))
				currentContext = currentContext.ParentContext;
			if (currentContext is null)
				break;
			if (currentContext.Scopes[node].namesInScope.TryGetValue(elementName, out source))
				break;
			node = GetParentElement(node);
		}
		if (source is null)
			return false;

		if (memberPath.StartsWith("BindingContext.", StringComparison.Ordinal)
			|| XDataTypeResolver.GetScope(parentElement, context).Kind == XDataTypeScopeKind.ExplicitNull)
		{
			var bpName = bpFieldSymbol != null
				? bpFieldSymbol.ToFQDisplayString()
				: $"{parentVar.Type.ToFQDisplayString()}.{explicitPropertyName ?? $"{localName}Property"}";
			writer.WriteLine($"{parentVar.ValueAccessor}.SetBinding({bpName}, new global::Microsoft.Maui.Controls.Binding({SymbolDisplay.FormatLiteral(memberPath, true)}, source: {source.ValueAccessor}));");
			return true;
		}

		var expressionType = ResolveExpressionType(memberPath, source.Type, context);
		if (expressionType is null)
			return false;

		SetExpressionBinding(
			writer,
			parentVar,
			bpFieldSymbol,
			localName,
			explicitPropertyName,
			memberPath,
			bindBack: null,
			source.Type,
			context,
			valueNode,
			source.ValueAccessor,
			expressionType);
		return true;
	}

	internal static bool TryParseNamedElementMemberPath(string expression, out string elementName, out string memberPath)
	{
		elementName = string.Empty;
		memberPath = string.Empty;

		var parsedExpression = SyntaxFactory.ParseExpression(expression);
		if (parsedExpression.ContainsDiagnostics)
			return false;

		var members = new List<string>();
		while (parsedExpression is MemberAccessExpressionSyntax memberAccess
			&& memberAccess.Name is IdentifierNameSyntax memberName)
		{
			members.Insert(0, memberName.Identifier.Text);
			parsedExpression = memberAccess.Expression;
		}

		if (parsedExpression is not IdentifierNameSyntax rootName || members.Count == 0)
			return false;

		elementName = rootName.Identifier.Text;
		memberPath = string.Join(".", members);
		return true;
	}

	internal static ElementNode? FindNamedElementInEnclosingScopes(ElementNode node, string name)
	{
		for (ElementNode? current = node; current is not null; current = GetParentElement(current))
		{
			var scopeRoot = current;
			while (scopeRoot.XmlType.Name is not ("DataTemplate" or "ControlTemplate")
				&& GetParentElement(scopeRoot) is ElementNode parent)
			{
				scopeRoot = parent;
			}

			if (FindNamedElement(scopeRoot, name) is ElementNode found)
				return found;
		}

		return null;
	}

	static ElementNode? FindNamedElement(ElementNode scopeNode, string name)
	{
		var stack = new Stack<ElementNode>();
		stack.Push(scopeNode);
		while (stack.Count > 0)
		{
			var current = stack.Pop();
			if (current.Properties.TryGetValue(XmlName.xName, out var nameNode)
				&& nameNode is ValueNode { Value: string elementName }
				&& elementName == name)
				return current;

			foreach (var child in current.Properties.Values.Concat(current.CollectionItems))
				PushElements(child, stack);
		}

		return null;

		static void PushElements(INode child, Stack<ElementNode> stack)
		{
			if (child is ListNode list)
			{
				foreach (var item in list.CollectionItems)
					PushElements(item, stack);
			}
			else if (child is ElementNode element
				&& element.XmlType.Name is not ("DataTemplate" or "ControlTemplate"))
			{
				stack.Push(element);
			}
		}
	}

	static ElementNode? GetParentElement(INode node)
	{
		INode? parent = node.Parent;
		while (parent is ListNode listNode)
			parent = listNode.Parent;
		return parent as ElementNode;
	}

	/// <summary>
	/// Generates the binding of a C# expression that references x:DataType members: a slim binding when it can be one (see
	/// <see cref="TryDescribeExpressionSlimBinding"/>), otherwise a TypedBinding.
	/// </summary>
	static void SetExpressionBinding(IndentedTextWriter writer, ILocalValue parentVar, IFieldSymbol? bpFieldSymbol, string localName, string? explicitPropertyName, string expression, string? bindBack, ITypeSymbol dataTypeSymbol, SourceGenContext context, ValueNode valueNode, string? sourceExpression = null, ITypeSymbol? expressionTypeOverride = null)
	{
		IMethodSymbol? bindBackMethod = null;
		if (bindBack is not null && !TryGetBindBackMethod(dataTypeSymbol, bindBack, context.RootType as INamedTypeSymbol, context.Compilation, out bindBackMethod))
		{
			var location = LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)valueNode, expression);
			context.ReportDiagnostic(Diagnostic.Create(Descriptors.BindBackMethodNotFound, location, bindBack, dataTypeSymbol.ToFQDisplayString()));
			return;
		}

		var bpName = bpFieldSymbol != null
			? bpFieldSymbol.ToFQDisplayString()
			: $"{parentVar.Type.ToFQDisplayString()}.{explicitPropertyName ?? $"{localName}Property"}";

		if (TryGetExplicitBinding(expression, bindBack, dataTypeSymbol, context.RootType, context.Compilation, out var explicitBinding, out var explicitAnalysis, out var error))
		{
			if (error is not null)
				context.ReportDiagnostic(Diagnostic.Create(Descriptors.XamlParserError,
					LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)valueNode, expression), error));
			else
				WriteExplicitExpressionBinding(writer, parentVar.ValueAccessor, bpName, explicitBinding, explicitAnalysis);
			return;
		}

		var sourceTypeName = dataTypeSymbol.ToFQDisplayString();

		// Transform quotes with semantic context - char literals stay as char only if target expects char
		var transformedExpression = CSharpExpressionHelpers.TransformQuotesWithSemantics(
			expression, context.Compilation, dataTypeSymbol, context.RootType);

		// Analyze expression for mixed local+binding scenarios
		var analysis = ExpressionAnalyzer.Analyze(transformedExpression, "__source", dataTypeSymbol, context.RootType, context.Compilation);
		var handlers = analysis.Handlers;

		// Resolve the expression's result type for TProperty.
		// TypedBinding<TSource, TProperty> should use the expression type (e.g., decimal for Price),
		// NOT the target BindableProperty type (e.g., string for Entry.TextProperty).
		// The binding infrastructure handles type conversion at runtime.
		var expressionType = expressionTypeOverride ?? ResolveExpressionType(transformedExpression, dataTypeSymbol, context)
			?? CSharpExpressionHelpers.ResolveAsyncExpressionType(analysis, dataTypeSymbol, context.RootType, context.Compilation)
			?? ResolveAsyncMemberExpressionType(analysis, dataTypeSymbol, context, context.Compilation);
		var memberType = expressionType;
		if (bindBack is not null && bindBackMethod?.Parameters.Length != 1
			&& TryGetBindBackMethod(dataTypeSymbol, bindBack, context.RootType as INamedTypeSymbol, context.Compilation, out var legacySetter, parameterCount: 1))
			bindBackMethod = legacySetter;
		var setterType = bindBackMethod?.Parameters[0].Type;
		var inferGetterType = expressionType is null && ShouldInferBindBackGetterType(setterType, analysis, dataTypeSymbol, context.RootType as INamedTypeSymbol, context, context.Compilation);
		if (!inferGetterType)
			expressionType ??= setterType;
		var propertyTypeName = expressionType?.ToFQDisplayString() ?? "object";

		// Generate setter if expression is a simple property chain AND the terminal property is writable
		var writeInfo = GetExpressionWriteInfo(transformedExpression, dataTypeSymbol, context);
		var hasSetter = bindBack is not null
			|| (analysis.IsSettable && (writeInfo.Chain is not null || writeInfo.Kind == ExpressionWriteKind.DirectAssignment));
		// Emit diagnostics when binding a complex expression to a TwoWay property
		if (!hasSetter && bpFieldSymbol != null && IsTwoWayByDefault(bpFieldSymbol))
		{
			var location = LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)valueNode, expression);
			context.ReportDiagnostic(Diagnostic.Create(
				writeInfo.Kind == ExpressionWriteKind.StructIntermediateNotSettable
					? Descriptors.StructIntermediateNotSettable
					: Descriptors.ExpressionNotSettable,
				location,
				expression,
				bpFieldSymbol.Name));
		}

		var getterExpression = GetBindBackGetterExpression(analysis.TransformedExpression, setterType, context.Compilation);
		var slim = TryDescribeExpressionSlimBinding(parentVar, bpFieldSymbol, getterExpression, analysis, dataTypeSymbol, memberType, expressionType,
			bindBackMethod, hasSetter, sourceExpression, context);

		// Wrap in scoped block if we have captures to avoid duplicate variable names
		// when multiple expressions capture the same local member
		bool hasCaptures = analysis.Captures.Count > 0;
		inferGetterType &= slim is null;
		if (hasCaptures || inferGetterType)
		{
			writer.WriteLine("{");
			writer.Indent++;
			if (inferGetterType)
				WriteExpressionBindingFactory(writer, sourceTypeName);
			// Generate capture statements for local values (this.X or this.Method())
			foreach (var capture in analysis.Captures)
			{
				writer.WriteLine($"var {capture.CaptureVariable} = this.{capture.InvocationExpression};");
			}
		}

		using (context.ProjectItem.EnableLineInfo ? PrePost.NewLineInfo(writer, (IXmlLineInfo)valueNode, context.ProjectItem) : PrePost.NoBlock())
		{
			if (slim is { } slimBinding)
			{
				WriteExpressionSlimBinding(writer, parentVar, bpName, sourceTypeName, slimBinding, WriteSetter, handlers, dataTypeSymbol, sourceExpression, context);
			}
			else
			{
				writer.WriteLine($"{parentVar.ValueAccessor}.SetBinding({bpName},");
				writer.Indent++;
				WriteExpressionBindingConstructor(writer, inferGetterType, sourceTypeName, propertyTypeName);
				writer.Indent++;
				// TransformedExpression already has identifiers prefixed with __source. where needed
				// Add null-forgiving operator if expression contains ?. to suppress nullability warnings
				if ((getterExpression.Contains("?.") || getterExpression.Contains("?[")) && !getterExpression.EndsWith("!", StringComparison.Ordinal))
					getterExpression += "!";
				WriteExpressionBindingGetter(writer, inferGetterType, sourceTypeName, getterExpression, expressionType, dataTypeSymbol,
					context.RootType as INamedTypeSymbol, context, context.Compilation, analysis.Captures);
				WriteSetter(writer);
				AppendExpressionListeners(writer, sourceTypeName, dataTypeSymbol, handlers, context, context.Compilation, sourceExpression);
				writer.Indent -= 2;
			}
		}

		if (hasCaptures || inferGetterType)
		{
			writer.Indent--;
			writer.WriteLine("}");
		}

		void WriteSetter(IndentedTextWriter setterWriter)
		{
			if (bindBack is not null)
				WriteBindBackSetter(setterWriter, bindBack);
			else if (analysis.IsSettable && writeInfo.Chain is { } chain)
				WriteChainBindingSetter(setterWriter, chain);
			else if (analysis.IsSettable && writeInfo.Kind == ExpressionWriteKind.DirectAssignment)
				WriteExpressionBindingSetter(setterWriter, analysis.TransformedExpression, dataTypeSymbol, context, context.Compilation);
			else
				setterWriter.WriteLine("null,");
		}
	}

	/// <summary>The slim binding of a C# expression: its realized mode, the type of its value and its getter.</summary>
	sealed record ExpressionSlimBinding(string Mode, string ValueType, string Getter);

	/// <summary>
	/// Describes the slim binding that a C# expression binding creates, as a <c>{Binding}</c> with nothing but a path and a mode
	/// does: the expression is the getter, which observes the members that it reads, and a <c>BindBack</c> method or the
	/// member that it reads is the setter. The rules are those of the <c>{Binding}</c>: the realized mode and the value type of
	/// the property must be known, the value converts to the property's type implicitly in a mode that doesn't write back and
	/// has the property's type in one that does, and Hot Reload deltas can't contain the static lambdas.
	/// </summary>
	/// <param name="memberType">The type of the member that the expression reads, when it's a member chain.</param>
	/// <param name="typedBindingType">The value type of the TypedBinding that the expression would create otherwise.</param>
	/// <returns><see langword="null"/> when the expression needs a TypedBinding.</returns>
	static ExpressionSlimBinding? TryDescribeExpressionSlimBinding(ILocalValue parentVar, IFieldSymbol? field, string getterExpression,
		ExpressionAnalysisResult analysis, ITypeSymbol dataType, ITypeSymbol? memberType, ITypeSymbol? typedBindingType, IMethodSymbol? bindBackMethod,
		bool hasSetter, string? sourceExpression, SourceGenContext context)
	{
		var compilation = context.Compilation;
		if (context.ProjectItem.EnableIncrementalHotReload
			|| parentVar is ElidedValue
			|| field is not { IsStatic: true, IsReadOnly: true }
			|| !SlimBinding.IsAvailable(compilation)
			|| (sourceExpression is not null && !SlimBinding.IsSourceAvailable(compilation))
			|| compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindableObject") is not { } bindableObject
			|| !parentVar.Type.InheritsFrom(bindableObject, context)
			|| SlimBinding.GetValueType(field, compilation) is not { } targetType
			|| !compilation.IsSymbolAccessibleWithin(targetType, compilation.Assembly)
			|| BindablePropertyDefaultBindingMode.Get(field, compilation) is not { } mode
			// The contextual conversion of a BindBack parameter changes the getter.
			|| getterExpression != analysis.TransformedExpression)
			return null;

		// A TypedBinding gives a missing object of a lifted value the default value of the property, which a getter can't.
		var lifts = getterExpression.Contains("?.") || getterExpression.Contains("?[");
		if (lifts && typedBindingType is { IsValueType: true } && !IsNullableValueType(typedBindingType))
			return null;

		var syntax = SyntaxFactory.ParseExpression(getterExpression);
		var model = BindExpressionReceivers(ref syntax, dataType.ToFQDisplayString(), context.RootType as INamedTypeSymbol, compilation, analysis.Captures);
		var guard = CreateExpressionGuard(syntax);
		var rewriter = new ExpressionReceiverRewriter(syntax, dataType, context, compilation, guard, model);
		// A getter that checks the objects that it dereferences fails for a missing one, which a slim binding can't.
		if (rewriter.Visit(syntax)?.ToFullString() is not { } getter || guard.HasChecks || rewriter.HandlerChecks is not null)
			return null;

		// The type of the expression: of the member it reads, or that C# gives it, in the probe that binds it.
		var valueType = memberType is not null && !lifts
			? memberType
			: InCompilation((model ?? BindExpressionReceivers(ref syntax, dataType.ToFQDisplayString(), context.RootType as INamedTypeSymbol, compilation, analysis.Captures, always: true))
				?.GetTypeInfo(syntax).Type, compilation);
		if (valueType is null || valueType.IsAnonymousType || !compilation.IsSymbolAccessibleWithin(valueType, compilation.Assembly))
			return null;

		// The getter of an expression that can read the members of the page (a capture, or a name that isn't a member of an
		// object) isn't static. Neither allocates unless it reads them.
		var lambda = analysis.Captures.Count > 0 || syntax.DescendantNodesAndSelf().Any(static node => node is ThisExpressionSyntax or BaseExpressionSyntax
				|| (node is IdentifierNameSyntax { Identifier.ValueText: not "__source" } name && !IsMemberName(name)))
			? $"__source => {getter}"
			: $"static __source => {getter}";
		var writes = hasSetter && mode is "TwoWay" or "OneWayToSource";
		if (writes)
		{
			// The setter takes the value of the property as is, as the TypedBinding of the expression's type does, and passes
			// it to a BindBack method that takes it.
			var parameter = bindBackMethod?.Parameters[0].Type;
			return !lifts && SymbolEqualityComparer.Default.Equals(valueType, targetType)
				&& (parameter is null
					|| (SymbolEqualityComparer.Default.Equals(parameter, valueType)
						&& (valueType.NullableAnnotation != NullableAnnotation.Annotated || parameter.NullableAnnotation == NullableAnnotation.Annotated)))
				? new ExpressionSlimBinding(mode, valueType.ToFQDisplayStringWithNullability(), lambda)
				: null;
		}

		// The lambda converts the value to the property's type. An interpolated string would convert to the property's type
		// itself, rather than to a string first.
		if (!TargetTypeConversion.CanUseSlimConversion(valueType, targetType, compilation)
			|| HasContextualInterpolationConversion(targetType, compilation))
			return null;

		var type = targetType.WithNullableAnnotation(targetType.IsValueType ? targetType.NullableAnnotation : NullableAnnotation.Annotated);
		return new ExpressionSlimBinding(mode, type.ToFQDisplayStringWithNullability(), lambda);
	}

	static bool IsMemberName(IdentifierNameSyntax name) => name.Parent switch
	{
		MemberAccessExpressionSyntax access => access.Name == name,
		QualifiedNameSyntax qualified => qualified.Right == name,
		MemberBindingExpressionSyntax or NameColonSyntax => true,
		_ => false,
	};

	// The same type in another compilation, with its top-level nullability.
	static ITypeSymbol? InCompilation(ITypeSymbol? type, Compilation compilation)
	{
		if (type is null || type.TypeKind is TypeKind.Error or TypeKind.Dynamic or TypeKind.TypeParameter)
			return null;
		var mapped = type.SpecialType != SpecialType.None
			? compilation.GetSpecialType(type.SpecialType)
			: DocumentationCommentId.GetSymbolsForReferenceId(DocumentationCommentId.CreateReferenceId(type), compilation).OfType<ITypeSymbol>().FirstOrDefault();
		return mapped?.WithNullableAnnotation(type.NullableAnnotation);
	}

	/// <summary>
	/// Writes the slim binding of a C# expression, applied to <paramref name="sourceExpression"/> when it has one.
	/// </summary>
	static void WriteExpressionSlimBinding(IndentedTextWriter writer, ILocalValue parentVar, string bpName, string sourceTypeName, ExpressionSlimBinding slim,
		Action<IndentedTextWriter> writeSetter, List<BindingHandler> handlers, ITypeSymbol dataType, string? sourceExpression, SourceGenContext context)
	{
		string? bindingVariable = null;
		if (sourceExpression is null)
		{
			writer.Write($"{parentVar.ValueAccessor}.SetBinding({bpName}, ");
		}
		else
		{
			var sourcedType = context.Compilation.GetTypeByMetadataName(SlimBinding.SourcedTypeName)
				?? throw new InvalidOperationException("The slim bindings with a source aren't available.");
			bindingVariable = NamingHelpers.CreateUniqueVariableName(context, sourcedType);
			writer.Write($"global::Microsoft.Maui.Controls.IBinding {bindingVariable} = ");
		}

		SlimBinding.AppendNew(writer, slim.Mode, $"{sourceTypeName}, {slim.ValueType}", slim.Getter,
			appendSetter: terminator =>
			{
				// The setters of the TypedBinding end with a comma.
				using var setter = new System.IO.StringWriter();
				using (var setterWriter = new IndentedTextWriter(setter, "\t"))
					writeSetter(setterWriter);
				var text = setter.ToString().TrimEnd();
				var lines = (text.Substring(0, text.Length - 1) + terminator).Split('\n');
				foreach (var line in lines)
					writer.WriteLine(line.TrimEnd('\r'));
			},
			appendSubscriber: () => AppendExpressionSubscriber(writer, sourceTypeName, dataType, handlers, context, context.Compilation, named: true, close: null),
			close: bindingVariable is null ? "));" : ");");

		if (sourceExpression is not null && bindingVariable is not null)
		{
			var sourceVariable = NamingHelpers.CreateUniqueVariableName(context, context.Compilation.GetSpecialType(SpecialType.System_Object));
			writer.WriteLine($"{parentVar.ValueAccessor}.SetBinding({bpName}, {SlimBinding.Sourced(bindingVariable, sourceExpression, sourceVariable)});");
		}
	}

	internal static bool IsExplicitAsyncBinding(string expression, ITypeSymbol? rootType = null, ITypeSymbol? dataType = null, Compilation? compilation = null)
		=> HasAwaitOperand(ParseBindingExpression(expression), rootType, dataType, compilation);

	internal static bool HasBindingPathAwaitOperand(ExpressionSyntax expression, ITypeSymbol? dataType = null, Compilation? compilation = null)
		=> !IsLiteralBindingPath(expression) && HasAwaitOperand(expression, dataType: dataType, compilation: compilation);

	// A string binding path treats bracket contents as literal keys, including a leading indexer
	// parsed as a collection expression. Parenthesize the path to evaluate the index argument.
	static bool IsLiteralBindingPath(ExpressionSyntax expression) => expression switch
	{
		IdentifierNameSyntax or MemberBindingExpressionSyntax or ElementBindingExpressionSyntax or CollectionExpressionSyntax => true,
		MemberAccessExpressionSyntax member when member.IsKind(SyntaxKind.SimpleMemberAccessExpression) => IsLiteralBindingPath(member.Expression),
		ElementAccessExpressionSyntax element => IsLiteralBindingPath(element.Expression),
		ConditionalAccessExpressionSyntax access => IsLiteralBindingPath(access.Expression) && IsLiteralBindingPath(access.WhenNotNull),
		_ => false,
	};

	internal static bool HasAwaitOperand(ExpressionSyntax expression, ITypeSymbol? rootType = null, ITypeSymbol? dataType = null, Compilation? compilation = null)
	{
		foreach (var node in expression.DescendantNodesAndSelf(static node => node is not AnonymousFunctionExpressionSyntax and not LocalFunctionStatementSyntax))
		{
			if (node is not AwaitExpressionSyntax { Expression.IsMissing: false } awaitExpression)
				continue;

			// "await.Name" is a string path, not an await of a member access with a missing receiver.
			if (awaitExpression.Expression.GetFirstToken(includeZeroWidth: true).IsMissing)
				continue;

			// "await!" can be postfix null suppression on an identifier, not an await of logical negation.
			if (awaitExpression.Expression is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression } negation
				&& negation.Operand.GetFirstToken(includeZeroWidth: true).IsMissing
				&& (MemberResolver.HasMember(rootType, "await", compilation: compilation)
					|| MemberResolver.HasMember(dataType, "await", compilation: compilation)))
				continue;

			// An untyped collection expression cannot be awaited, but "await[0]" is a valid string path.
			if (awaitExpression.Expression.GetFirstToken().IsKind(SyntaxKind.OpenBracketToken))
				continue;
			// A legacy call or binary operation on a member named await can also parse as an await.
			var operandStart = awaitExpression.Expression.GetFirstToken();
			if (compilation is not null && (operandStart.Kind() switch
				{
					SyntaxKind.OpenParenToken => (rootType is not null && ExpressionAnalyzer.HasMethod(rootType, "await"))
						|| (dataType is not null && ExpressionAnalyzer.HasMethod(dataType, "await")),
					SyntaxKind.PlusToken or SyntaxKind.MinusToken or SyntaxKind.AmpersandToken or SyntaxKind.AsteriskToken or SyntaxKind.ExclamationToken
						=> MemberResolver.HasMember(rootType, "await", compilation: compilation)
							|| MemberResolver.HasMember(dataType, "await", compilation: compilation),
					_ => false,
				}))
			{
				var legacy = CSharpExpressionHelpers.TransformQuotesWithSemantics(awaitExpression.ToString(), compilation, dataType, rootType);
				var legacySyntax = SyntaxFactory.ParseExpression(legacy);
				if (!legacySyntax.ContainsDiagnostics)
				{
					var legacySource = "__source";
					while (legacySyntax.DescendantTokens().Any(token => token.ValueText == legacySource))
						legacySource += "_";
					var left = (legacySyntax as BinaryExpressionSyntax)?.Left;
					if (left is PostfixUnaryExpressionSyntax suppress && suppress.IsKind(SyntaxKind.SuppressNullableWarningExpression))
						left = suppress.Operand;
					if (left is IdentifierNameSyntax { Identifier.ValueText: "await" })
					{
						var receiver = MemberResolver.HasMember(dataType, "await", compilation: compilation) ? legacySource : "this";
						legacy = legacySyntax.ReplaceNode(left, SyntaxFactory.ParseExpression($"{receiver}.@await").WithTriviaFrom(left)).ToFullString();
					}
					var analysis = ExpressionAnalyzer.Analyze(legacy, sourceParameterName: legacySource, dataType: dataType, rootType: rootType, compilation: compilation);
					if (CSharpExpressionHelpers.ResolveBindingExpression(analysis, dataType ?? compilation.GetSpecialType(SpecialType.System_Object),
						rootType, compilation, isAsync: false, out _, validateProbe: true) is not null)
						continue;
				}
			}
			return true;
		}
		return false;
	}

	internal static ExpressionSyntax ParseBindingExpression(string expression)
		=> (SyntaxFactory.ParseExpression("async () => " + expression) as ParenthesizedLambdaExpressionSyntax)?.ExpressionBody
			?? SyntaxFactory.ParseExpression(expression);

	internal static bool TryGetExplicitBinding(string expression, string? bindBack, ITypeSymbol dataType, ITypeSymbol? rootType,
		Compilation compilation, out string binding, out ExpressionAnalysisResult analysis, out string? error,
		ITypeSymbol? referencedBindingContextType = null, ITypeSymbol? parentContextOwnerType = null, bool isSelfPath = false,
		bool isBindingPath = false, Func<string, string, string>? lowerIndexerPath = null)
	{
		binding = "";
		error = null;
		analysis = default;
		var syntax = ParseBindingExpression(expression);
		var isAsync = isBindingPath
			? HasBindingPathAwaitOperand(syntax, dataType, compilation)
			: HasAwaitOperand(syntax, rootType, dataType, compilation);
		IMethodSymbol? legacySetter = null, tokenSetter = null;
		if (bindBack is not null)
		{
			TryGetBindBackMethod(dataType, bindBack, rootType as INamedTypeSymbol, compilation, out legacySetter, parameterCount: 1);
			TryGetBindBackMethod(dataType, bindBack, rootType as INamedTypeSymbol, compilation, out tokenSetter, parameterCount: 2);
		}
		if (!isAsync && (tokenSetter is null || compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Internals.TypedBinding`2")
			?.InstanceConstructors.Any(static constructor => constructor.Parameters.Length == 4
				&& constructor.Parameters[0].Name == "getter" && constructor.Parameters[3].Name == "asyncSetter") != true))
			return false;
		if (isAsync && AsyncBindingExpression.FindUntrackedPattern(syntax) is { } pattern)
		{
			var kind = pattern switch
			{
				ListPatternSyntax => "list",
				PositionalPatternClauseSyntax => "positional",
				_ => "property",
			};
			error = $"Explicit asynchronous bindings cannot observe members read by a {kind} pattern. Read the members directly instead.";
			return true;
		}

		var code = CSharpExpressionHelpers.TransformQuotesWithSemantics(expression, compilation, dataType, rootType);
		var getterDataType = dataType;
		var getterContextOwnerType = parentContextOwnerType;
		if (!isAsync && referencedBindingContextType is not null
			&& code.AsSpan().TrimStart().StartsWith("BindingContext.".AsSpan(), StringComparison.Ordinal)
			&& TryResolveChainMember(dataType, "BindingContext", null, compilation, out var referencedContextType, out _, out _)
			&& referencedContextType.SpecialType == SpecialType.System_Object)
		{
			getterContextOwnerType = dataType;
			getterDataType = referencedBindingContextType;
		}
		var callerTokens = ParseBindingExpression(code).DescendantTokens();
		var sourceParameter = "__source";
		while (callerTokens.Any(token => token.ValueText == sourceParameter))
			sourceParameter += "_";
		var rootParameter = "__root";
		while (callerTokens.Any(token => token.ValueText == rootParameter))
			rootParameter += "_";
		if (!isAsync && lowerIndexerPath is not null && IsLiteralBindingPath(syntax))
			code = lowerIndexerPath(expression, sourceParameter);
		string? tokenParameter = null;
		if (isAsync)
		{
			tokenParameter = "ct";
			if (callerTokens.Any(static token => token.IsKind(SyntaxKind.IdentifierToken)
				&& token.ValueText == "ct" && token.Parent is not SimpleNameSyntax))
			{
				tokenParameter = "__cancellationToken";
				while (callerTokens.Any(token => token.ValueText == tokenParameter))
					tokenParameter += "_";
			}
		}
		analysis = isSelfPath
			? new ExpressionAnalysisResult([], [], sourceParameter, sourceParameterName: sourceParameter, rootParameterName: rootParameter, cancellationTokenParameterName: tokenParameter)
			: ExpressionAnalyzer.Analyze(code, sourceParameter, getterDataType, rootType, compilation,
				cancellationTokenParameterName: tokenParameter, preserveCallbackScope: true, rootParameterName: rootParameter);
		if (isAsync && referencedBindingContextType is not null
			&& TryGetOwnerExpression($"{sourceParameter}.BindingContext", dataType, context: null, compilation, out _, out var contextType, sourceParameter)
			&& contextType?.SpecialType == SpecialType.System_Object)
		{
			var transformed = ParseBindingExpression(analysis.TransformedExpression);
			var contextReads = transformed.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>().Where(member =>
				member is { Expression: IdentifierNameSyntax source, Name.Identifier.ValueText: "BindingContext" } && source.Identifier.ValueText == sourceParameter);
			var typeName = referencedBindingContextType.ToFQDisplayString();
			transformed = transformed.ReplaceNodes(contextReads, (member, _) => SyntaxFactory.ParseExpression(
				referencedBindingContextType.IsReferenceType ? $"({member} as {typeName})" : $"(({typeName}){member})").WithTriviaFrom(member));
			analysis = new ExpressionAnalysisResult(analysis.Handlers, analysis.Captures, transformed.ToFullString(), analysis.IsSettable,
				sourceParameter, rootParameter, tokenParameter);
		}
		var contextParameter = "__context";
		if (isAsync)
		{
			var tokens = ParseBindingExpression(analysis.TransformedExpression).DescendantTokens();
			while (tokens.Any(token => token.ValueText == contextParameter))
				contextParameter += "_";
		}
		var resultType = CSharpExpressionHelpers.ResolveBindingExpression(analysis, getterDataType, rootType, compilation, isAsync, out var rewritten, contextParameter: isAsync ? contextParameter : null);
		var contextualSetterType = (legacySetter ?? tokenSetter)?.Parameters[0].Type;
		var interpolation = bindBack is not null && HasInterpolationResult(ParseBindingExpression(analysis.TransformedExpression));
		if (isAsync && bindBack is not null && (resultType is null || interpolation))
		{
			var contextualSetter = CSharpExpressionHelpers.ResolveBindingSetter(bindBack, dataType, null, rootType, compilation,
				passToken: false, getter: analysis, getterIsAsync: true);
			if (contextualSetter is not { Parameters.Length: 1 } && tokenSetter is not null)
				contextualSetter = CSharpExpressionHelpers.ResolveBindingSetter(bindBack, dataType, null, rootType, compilation,
					passToken: true, getter: analysis, getterIsAsync: true);
			if (contextualSetter?.Parameters[0].Type is { } expectedType
				&& (resultType is null || HasContextualInterpolationConversion(expectedType, compilation)))
				resultType = CSharpExpressionHelpers.ResolveBindingExpression(analysis, dataType, rootType, compilation, isAsync, out rewritten, expectedType, contextParameter);
		}
		if (!isAsync && bindBack is not null && contextualSetterType is not null)
		{
			if (resultType is null || interpolation)
			{
				if (legacySetter is not null && CSharpExpressionHelpers.ResolveBindingSetter(
					bindBack, dataType, null, rootType, compilation, passToken: false, getter: analysis) is not null)
					return false;
				var contextualSetter = CSharpExpressionHelpers.ResolveBindingSetter(bindBack, dataType, null, rootType, compilation, passToken: true, getter: analysis);
				contextualSetterType = contextualSetter?.Parameters[0].Type ?? contextualSetterType;
			}
			if (resultType is null || (interpolation && HasContextualInterpolationConversion(contextualSetterType, compilation)))
				resultType = contextualSetterType;
			rewritten = GetBindBackGetterExpression(rewritten, resultType, compilation);
		}
		if (resultType is null)
		{
			error = "The explicit binding expression could not be resolved. Await a Task or ValueTask.";
			return true;
		}

		var setter = bindBack is null ? null : CSharpExpressionHelpers.ResolveBindingSetter(
			bindBack, dataType, resultType, rootType, compilation, passToken: false);
		// The old eligibility check required a one-parameter method, but its emitted call could select
		// a different overload with omitted optional parameters.
		if (!isAsync && legacySetter is not null && setter is not null)
			return false;
		var passToken = false;
		if (setter is not { Parameters.Length: 1 } && tokenSetter is not null)
		{
			var setterWithToken = CSharpExpressionHelpers.ResolveBindingSetter(bindBack!, dataType, resultType, rootType, compilation, passToken: true);
			if (setterWithToken is not null)
			{
				setter = setterWithToken;
				passToken = true;
			}
		}
		if (bindBack is not null && setter is null)
		{
			error = "No BindBack overload accepts the binding value.";
			return true;
		}

		var blockGetter = isAsync && rewritten.StartsWith("{", StringComparison.Ordinal);
		CSharpSyntaxNode ParseGetter() => blockGetter
			? ((ParenthesizedLambdaExpressionSyntax)SyntaxFactory.ParseExpression("async () => " + rewritten)).Body
			: ParseBindingExpression(rewritten);
		if (analysis.Captures.Any(static capture => capture.EvaluateInGetter))
		{
			var expressionSyntax = ParseGetter();
			var references = expressionSyntax.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>()
				.Where(identifier => identifier.Identifier.ValueText == rootParameter
					&& !(identifier.Parent is MemberAccessExpressionSyntax access && access.Name == identifier));
			rewritten = expressionSyntax.ReplaceNodes(references, static (identifier, _) =>
				SyntaxFactory.ThisExpression().WithTriviaFrom(identifier)).ToFullString();
		}
		var sourceTypeName = (parentContextOwnerType ?? dataType).ToFQDisplayString();
		var getter = $"asyncGetter: async ({sourceParameter}, {contextParameter}, {tokenParameter}) => {rewritten}";
		var listeners = isAsync ? new List<string>() : GetExpressionListeners(analysis.Handlers, getterDataType, null, compilation, sourceParameter);
		var listenerCount = isAsync ? 0 : analysis.Handlers.Sum(static handler => handler.IndexerAccess is null ? 1 : 3);
		var getterParameter = sourceParameter;
		var getterPrologue = "";
		if (getterContextOwnerType is not null)
		{
			var dataTypeName = getterDataType.ToFQDisplayString();
			var resultTypeName = resultType.ToFQDisplayString();
			var tokens = ParseGetter().DescendantTokens();
			var ownerParameter = "__owner";
			while (tokens.Any(token => token.ValueText == ownerParameter))
				ownerParameter += "_";
			var read = "__read";
			while (tokens.Any(token => token.ValueText == read))
				read += "_";
			if (isAsync)
			{
				getter = $"asyncGetter: ({ownerParameter}, {contextParameter}, {tokenParameter}) => {{ " +
					$"if ({contextParameter}.Listen({ownerParameter}, \"BindingContext\").BindingContext is not {dataTypeName} {sourceParameter}) return null!; " +
					$"return {read}(); async global::System.Threading.Tasks.Task<{resultTypeName}> {read}() " +
					(blockGetter ? $"{rewritten} }}" : $"=> {rewritten}; }}");
			}
			else
			{
				getterParameter = ownerParameter;
				getterPrologue = $"if ({ownerParameter}.BindingContext is not {dataTypeName} {sourceParameter}) return (default!, false); ";
				listeners = [$"__listeners.Listen(__owner, \"BindingContext\");",
					$"if (__owner.BindingContext is {dataTypeName} {sourceParameter}) {{ {string.Join(" ", listeners)} }}"];
			}
			listenerCount++;
		}
		if (!isAsync)
		{
			var (value, guard, checks) = RewriteExpressionGetter(rewritten, getterDataType, getterDataType.ToFQDisplayString(),
				rootType as INamedTypeSymbol, null, compilation, analysis.Captures.Where(static capture => !capture.EvaluateInGetter).ToList(), sourceParameter);
			var read = $"return ({value}, true);";
			if (guard.HasChecks)
				getter = $"getter: {getterParameter} => {{ {getterPrologue}{guard.GetSetup()} {string.Join(" ", checks ?? [])} try {{ {read} }} {guard.GetCatch()} {{ return (default!, false); }} }}";
			else
				getter = getterPrologue.Length == 0
					? $"getter: {getterParameter} => ({value}, true)"
					: $"getter: {getterParameter} => {{ {getterPrologue}{read} }}";
		}
		var subscriber = listeners.Count == 0 ? "null"
			: $"static ({sourceTypeName} {(getterContextOwnerType is null ? sourceParameter : "__owner")}, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners __listeners) => {{ {string.Join(" ", listeners)} }}";
		binding = $"new global::Microsoft.Maui.Controls.Internals.TypedBinding<{sourceTypeName}, {resultType.ToFQDisplayString()}>({getter}, listenerCount: {listenerCount}, subscriber: {subscriber}";
		if (setter is not null)
		{
			var call = $"__source.{bindBack}(__value{(passToken ? ", ct" : "")})";
			var returnsTask = IsTaskReturnType(setter.ReturnType, compilation);
			binding += parentContextOwnerType is not null
				? $", asyncSetter: (__owner, __value, ct) => {{ if (__owner.BindingContext is {dataType.ToFQDisplayString()} __source) " +
					(returnsTask ? $"return {call};" : $"{call};") + " return global::System.Threading.Tasks.Task.CompletedTask; }"
				: !returnsTask
				? $", asyncSetter: (__source, __value, ct) => {{ {call}; return global::System.Threading.Tasks.Task.CompletedTask; }}"
				: $", asyncSetter: (__source, __value, ct) => {call}";
		}
		else if (!isAsync)
		{
			binding += ", asyncSetter: null";
		}
		binding += ")";
		if (bindBack is null)
			binding += " { Mode = global::Microsoft.Maui.Controls.BindingMode.OneWay }";
		else if (getterContextOwnerType is not null
			&& compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Internals.TypedBinding`2")
				?.GetMembers("UsesSourceBindingContext").Length > 0)
			binding += " { UsesSourceBindingContext = true }";
		return true;
	}

	static void WriteExplicitExpressionBinding(IndentedTextWriter writer, string target, string property, string binding, ExpressionAnalysisResult analysis)
	{
		var captures = analysis.Captures.Where(static capture => !capture.EvaluateInGetter).ToList();
		if (captures.Count > 0)
		{
			writer.WriteLine("{");
			writer.Indent++;
			foreach (var capture in captures)
				writer.WriteLine($"var {capture.CaptureVariable} = this.{capture.InvocationExpression};");
		}
		writer.WriteLine($"{target}.SetBinding({property}, {binding});");
		if (captures.Count > 0)
		{
			writer.Indent--;
			writer.WriteLine("}");
		}
	}

	static bool ShouldInferBindBackGetterType(ITypeSymbol? setterType, ExpressionAnalysisResult analysis, ITypeSymbol dataType, INamedTypeSymbol? rootType, SourceGenContext? context, Compilation compilation)
	{
		if (setterType is null)
			return false;

		var syntax = UnwrapBindBackGetter(SyntaxFactory.ParseExpression(analysis.TransformedExpression));
		if (HasInterpolationResult(syntax) && CanContextuallyTypeInterpolationResult(syntax))
			return !HasContextualInterpolationConversion(setterType, compilation);

		if (syntax.Kind() is SyntaxKind.UnaryPlusExpression or SyntaxKind.UnaryMinusExpression
			or SyntaxKind.BitwiseNotExpression or SyntaxKind.CastExpression)
		{
			// A forced, source-independent binding can still rely on a constant-expression conversion.
			return !CanUseNumericConstantConversion(setterType)
				|| syntax.DescendantNodes().OfType<IdentifierNameSyntax>().Any(id => id.Identifier.ValueText == "__source");
		}

		return syntax is InvocationExpressionSyntax
			or ConditionalAccessExpressionSyntax { WhenNotNull: InvocationExpressionSyntax }
			or BinaryExpressionSyntax
			|| syntax.IsKind(SyntaxKind.LogicalNotExpression)
			|| GetBindBackNaturalType(syntax, dataType, context, compilation) is not null
			|| HasBindBackNaturalType(syntax, analysis.Captures, dataType, rootType, compilation, setterType);
	}

	static bool HasContextualInterpolationConversion(ITypeSymbol setterType, Compilation compilation)
	{
		// These conversions apply to the interpolation itself, not to its natural string type.
		var handlerAttribute = compilation.GetTypeByMetadataName("System.Runtime.CompilerServices.InterpolatedStringHandlerAttribute");
		return SymbolEqualityComparer.Default.Equals(setterType, compilation.GetTypeByMetadataName("System.FormattableString"))
			|| SymbolEqualityComparer.Default.Equals(setterType, compilation.GetTypeByMetadataName("System.IFormattable"))
			|| (handlerAttribute is not null && setterType.GetAttributes().Any(attribute =>
				SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, handlerAttribute)));
	}

	static bool HasInterpolationResult(ExpressionSyntax expression) => UnwrapBindBackGetter(expression) switch
	{
		InterpolatedStringExpressionSyntax => true,
		ConditionalExpressionSyntax conditional => HasInterpolationResult(conditional.WhenTrue) || HasInterpolationResult(conditional.WhenFalse),
		_ => false
	};

	static string GetBindBackGetterExpression(string expression, ITypeSymbol? setterType, Compilation compilation)
	{
		if (!expression.Contains("?") || setterType is null || !HasContextualInterpolationConversion(setterType, compilation))
			return expression;

		var syntax = SyntaxFactory.ParseExpression(expression);
		var conditional = UnwrapBindBackGetter(syntax);
		if (conditional is not ConditionalExpressionSyntax || !HasInterpolationResult(conditional)
			|| !CanContextuallyTypeInterpolationResult(conditional))
			return expression;

		// Two interpolated arms otherwise give the conditional a natural type of string,
		// even inside a getter explicitly returning FormattableString.
		var targetType = SyntaxFactory.ParseTypeName(setterType.ToFQDisplayString());
		return syntax.ReplaceNodes(GetResultInterpolations(conditional), (original, _) =>
			(ExpressionSyntax)SyntaxFactory.CastExpression(targetType, original.WithoutTrivia()).WithTriviaFrom(original)).ToFullString();
	}

	static IEnumerable<ExpressionSyntax> GetResultInterpolations(ExpressionSyntax expression) => UnwrapBindBackGetter(expression) switch
	{
		InterpolatedStringExpressionSyntax interpolation => [interpolation],
		ConditionalExpressionSyntax conditional => GetResultInterpolations(conditional.WhenTrue).Concat(GetResultInterpolations(conditional.WhenFalse)),
		_ => []
	};

	static bool CanContextuallyTypeInterpolationResult(ExpressionSyntax expression) => UnwrapBindBackGetter(expression) switch
	{
		InterpolatedStringExpressionSyntax or ThrowExpressionSyntax => true,
		ConditionalExpressionSyntax conditional => CanContextuallyTypeInterpolationResult(conditional.WhenTrue)
			&& CanContextuallyTypeInterpolationResult(conditional.WhenFalse),
		var leaf => leaf.Kind() is SyntaxKind.DefaultLiteralExpression or SyntaxKind.NullLiteralExpression
	};

	static bool HasBindBackNaturalType(ExpressionSyntax syntax, List<LocalCapture> captures, ITypeSymbol dataType, INamedTypeSymbol? rootType, Compilation compilation, ITypeSymbol setterType)
	{
		if (rootType is null)
			return false;

		var declaration = rootType.DeclaringSyntaxReferences.Select(reference => reference.GetSyntax())
			.OfType<TypeDeclarationSyntax>().FirstOrDefault(node => compilation.ContainsSyntaxTree(node.SyntaxTree));
		if (declaration is null)
			return false;

		// Bind the entire expression without a target type so Roslyn applies operator overloads,
		// numeric promotions and constant conversions in the same class as the generated getter.
		var probeName = "__MauiBindBackTypeProbe";
		while (rootType.Name == probeName || !rootType.GetMembers(probeName).IsEmpty)
			probeName += "_";

		var capturesCode = string.Join("\n", captures.Select(capture => $"var {capture.CaptureVariable} = this.{capture.InvocationExpression};"));
		var probe = SyntaxFactory.ParseMemberDeclaration($$"""
			private void {{probeName}}({{dataType.ToFQDisplayString()}} __source)
			{
				{{capturesCode}}
				var __mauiBindBackValue = (
					{{syntax}}
				);
			}
			""");
		if (probe is not MethodDeclarationSyntax { Body.Statements.Count: > 0 } method || method.ContainsDiagnostics)
			return false;

		var marker = new SyntaxAnnotation();
		var tree = declaration.SyntaxTree;
		var probeTree = tree.WithRootAndOptions(tree.GetRoot().ReplaceNode(declaration, declaration.AddMembers(probe.WithAdditionalAnnotations(marker))), tree.Options);
		var probeCompilation = compilation.ReplaceSyntaxTree(tree, probeTree);
		var model = probeCompilation.GetSemanticModel(probeTree);
		var probeMethod = (MethodDeclarationSyntax)probeTree.GetRoot().GetAnnotatedNodes(marker).Single();

		// Other generators have not run yet. Model recognized ObservableProperty reads with typed
		// parameters in the probe only, keeping nonconstant semantics for overload resolution.
		var generatedReads = new Dictionary<ExpressionSyntax, IdentifierNameSyntax>();
		var names = new HashSet<string>(probeMethod.DescendantTokens().Where(token => token.IsKind(SyntaxKind.IdentifierToken))
			.Select(token => token.ValueText), StringComparer.Ordinal);
		while (true)
		{
			var parameters = probeMethod.ParameterList.Parameters;
			foreach (var expression in probeMethod.Body!.DescendantNodes().OfType<ExpressionSyntax>())
			{
				var (access, receiverExpression, member) = expression switch
				{
					MemberAccessExpressionSyntax direct => ((ExpressionSyntax?)direct, direct.Expression, direct.Name),
					ConditionalAccessExpressionSyntax { WhenNotNull: MemberBindingExpressionSyntax binding } conditional
						=> (binding, conditional.Expression, binding.Name),
					_ => (null, null, null)
				};
				if (access is null)
					continue;

				if (model.GetSymbolInfo(access) is not { Symbol: null, CandidateReason: CandidateReason.None }
					|| model.GetTypeInfo(receiverExpression!).Type is not { TypeKind: not TypeKind.Error } receiver
					|| !receiver.TryGetObservablePropertyType(member!.Identifier.ValueText, probeCompilation, out var propertyType)
					|| propertyType is not { TypeKind: not TypeKind.Error })
					continue;

				// Replace the conditional read as a whole; preserve the result's nullable lifting.
				if (expression is ConditionalAccessExpressionSyntax && propertyType.IsValueType
					&& propertyType is not INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T })
					propertyType = probeCompilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(propertyType);

				var name = "__mauiBindBackProperty";
				while (!names.Add(name))
					name += "_";

				parameters = parameters.Add(SyntaxFactory.Parameter(SyntaxFactory.Identifier(name))
					.WithType(SyntaxFactory.ParseTypeName(propertyType.ToFQDisplayString())));
				generatedReads.Add(expression, SyntaxFactory.IdentifierName(name));
			}

			if (generatedReads.Count == 0)
				break;

			// A replacement can give the next access in a chain a receiver type.
			var rewritten = probeMethod.ReplaceNodes(generatedReads.Keys, (original, _) => generatedReads[original])
				.WithParameterList(probeMethod.ParameterList.WithParameters(parameters));
			var rewrittenTree = probeTree.WithRootAndOptions(probeTree.GetRoot().ReplaceNode(probeMethod, rewritten), probeTree.Options);
			probeCompilation = probeCompilation.ReplaceSyntaxTree(probeTree, rewrittenTree);
			probeTree = rewrittenTree;
			model = probeCompilation.GetSemanticModel(probeTree);
			probeMethod = (MethodDeclarationSyntax)probeTree.GetRoot().GetAnnotatedNodes(marker).Single();
			generatedReads.Clear();
		}

		var probeBody = probeMethod.Body!;
		if (probeBody.Statements.Last() is not LocalDeclarationStatementSyntax local
			|| local.Declaration.Variables.FirstOrDefault()?.Initializer?.Value is not { } initializer)
			return false;

		var type = model.GetTypeInfo(initializer).Type;
		if (type is null || type.TypeKind == TypeKind.Error || type.SpecialType == SpecialType.System_Void
			|| model.GetDiagnostics(probeBody.Span).Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
			return false;

		// Keep conversions that apply to the getter expression but not to a value of its type.
		// Rebind the local with the setter target so Roslyn can contextually type switch arms.
		var targetSyntax = SyntaxFactory.ParseTypeName(setterType.ToFQDisplayString());
		var targetType = model.GetSpeculativeTypeInfo(local.SpanStart, targetSyntax, SpeculativeBindingOption.BindAsTypeOrNamespace).Type;
		if (targetType is null || targetType.TypeKind == TypeKind.Error || probeCompilation.ClassifyConversion(type, targetType).IsImplicit)
			return true;

		var typedLocal = local.WithDeclaration(local.Declaration.WithType(targetSyntax));
		return !model.TryGetSpeculativeSemanticModel(local.SpanStart, typedLocal, out var typedModel)
			|| !typedModel.GetConversion(typedLocal.Declaration.Variables[0].Initializer!.Value).IsImplicit;
	}

	static bool CanUseNumericConstantConversion(ITypeSymbol type)
	{
		if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
			type = nullable.TypeArguments[0];

		return type.TypeKind == TypeKind.Enum
			|| type.SpecialType is SpecialType.System_SByte or SpecialType.System_Byte
				or SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_UInt32
				or SpecialType.System_UInt64 or SpecialType.System_UIntPtr;
	}

	static ITypeSymbol? GetBindBackNaturalType(ExpressionSyntax syntax, ITypeSymbol dataType, SourceGenContext? context, Compilation compilation)
	{
		if (syntax is LiteralExpressionSyntax literal)
		{
			var specialType = literal.Token.Value switch
			{
				string when literal.IsKind(SyntaxKind.StringLiteralExpression) => SpecialType.System_String,
				bool => SpecialType.System_Boolean,
				char => SpecialType.System_Char,
				int => SpecialType.System_Int32,
				uint => SpecialType.System_UInt32,
				long => SpecialType.System_Int64,
				ulong => SpecialType.System_UInt64,
				float => SpecialType.System_Single,
				double => SpecialType.System_Double,
				decimal => SpecialType.System_Decimal,
				_ => SpecialType.None
			};
			if (specialType != SpecialType.None)
				return compilation.GetSpecialType(specialType);
		}

		return syntax is MemberAccessExpressionSyntax ? GetBindBackReceiverType(syntax, dataType, context, compilation) : null;
	}

	static ITypeSymbol? GetBindBackReceiverType(ExpressionSyntax syntax, ITypeSymbol dataType, SourceGenContext? context, Compilation compilation)
	{
		const string source = "__source";
		if (syntax is IdentifierNameSyntax identifier && identifier.Identifier.ValueText == source)
			return dataType;
		if (syntax is MemberAccessExpressionSyntax)
		{
			const string sourcePrefix = source + ".";
			var path = syntax.ToString();
			if (path.StartsWith(sourcePrefix, StringComparison.Ordinal))
				return ResolveExpressionType(path.Substring(sourcePrefix.Length), dataType, context, compilation);
		}

		return null;
	}

	static ExpressionSyntax UnwrapBindBackGetter(ExpressionSyntax syntax)
	{
		while (true)
		{
			if (syntax is ParenthesizedExpressionSyntax parenthesized)
				syntax = parenthesized.Expression;
			else if (syntax is PostfixUnaryExpressionSyntax suppression && suppression.IsKind(SyntaxKind.SuppressNullableWarningExpression))
				syntax = suppression.Operand;
			else
				return syntax;
		}
	}

	// Infer TProperty from the getter before C# binds the setter lambda, so declaration order
	// cannot influence the value type or the overload selected by the call inside that lambda.
	static void WriteExpressionBindingFactory(IndentedTextWriter writer, string sourceTypeName)
	{
		writer.WriteLine($"static global::Microsoft.Maui.Controls.BindingBase __CreateBinding<TProperty>(");
		writer.Indent++;
		writer.WriteLine($"global::System.Func<{sourceTypeName}, (TProperty value, bool success)> getter,");
		writer.WriteLine($"global::System.Action<{sourceTypeName}, TProperty> setter, int listenerCount,");
		writer.WriteLine($"global::Microsoft.Maui.Controls.Internals.TypedBindingSubscriber<{sourceTypeName}>? subscriber)");
		writer.WriteLine($"=> new global::Microsoft.Maui.Controls.Internals.TypedBinding<{sourceTypeName}, TProperty>(getter, setter, listenerCount, subscriber);");
		writer.Indent--;
	}

	static void WriteExpressionBindingConstructor(IndentedTextWriter writer, bool inferGetterType, string sourceTypeName, string propertyTypeName)
		=> writer.WriteLine(inferGetterType
			? "__CreateBinding("
			: $"new global::Microsoft.Maui.Controls.Internals.TypedBinding<{sourceTypeName}, {propertyTypeName}>(");

	static void WriteExpressionBindingGetter(IndentedTextWriter writer, bool inferGetterType, string sourceTypeName, string getterExpression,
		ITypeSymbol? type, ITypeSymbol dataType, INamedTypeSymbol? rootType, SourceGenContext? context, Compilation compilation, List<LocalCapture> captures)
	{
		var parameter = inferGetterType ? $"({sourceTypeName} __source)" : "__source";
		var (expression, guard, checks) = RewriteExpressionGetter(getterExpression, dataType, sourceTypeName, rootType, context, compilation, captures, "__source");
		// Null-conditional access lifts a non-nullable value result; don't turn a missing owner into a successful default.
		var value = type is { IsValueType: true } && !IsNullableValueType(type)
			&& (getterExpression.Contains("?.") || getterExpression.Contains("?["))
				? $"({expression}) is {{ }} __result ? (__result, true) : (default, false)"
				: $"({expression}, true)";
		WriteGuardedExpression(writer, parameter, value, getter: true, guard, checks);
	}

	static (string Expression, MethodArgumentGuard Guard, IReadOnlyList<string>? Checks) RewriteExpressionGetter(
		string expression, ITypeSymbol dataType, string sourceTypeName, INamedTypeSymbol? rootType, SourceGenContext? context,
		Compilation compilation, List<LocalCapture> captures, string sourceParameter)
	{
		var syntax = SyntaxFactory.ParseExpression(expression);
		var model = BindExpressionReceivers(ref syntax, sourceTypeName, rootType, compilation, captures, sourceParameter: sourceParameter);
		var guard = CreateExpressionGuard(syntax, sourceParameter);
		var rewriter = new ExpressionReceiverRewriter(syntax, dataType, context, compilation, guard, model, sourceParameter);
		return (rewriter.Visit(syntax)!.ToFullString(), guard, rewriter.HandlerChecks);
	}

	static void WriteExpressionBindingSetter(IndentedTextWriter writer, string setterExpression, ITypeSymbol dataType,
		SourceGenContext? context, Compilation compilation)
	{
		var syntax = SyntaxFactory.ParseExpression(setterExpression);
		var guard = CreateExpressionGuard(syntax);
		var rewriter = new ExpressionReceiverRewriter(syntax, dataType, context, compilation, guard);
		var expression = rewriter.Visit(syntax)!.ToFullString();
		WriteGuardedExpression(writer, "(__source, __value)", $"{expression} = __value", getter: false, guard);
	}

	static void WriteGuardedExpression(IndentedTextWriter writer, string parameter, string value, bool getter, MethodArgumentGuard guard,
		IReadOnlyList<string>? handlerChecks = null)
	{
		if (!guard.HasChecks)
		{
			writer.WriteLine($"{parameter} => {value},");
			return;
		}

		writer.WriteLine($"{parameter} =>");
		writer.WriteLine("{");
		writer.Indent++;
		foreach (var line in guard.GetSetup().Split('\n'))
			writer.WriteLine(line);
		if (handlerChecks is not null)
			foreach (var check in handlerChecks)
				writer.WriteLine(check);
		writer.WriteLine($"try {{ {(getter ? "return " : "")}{value}; }}");
		writer.WriteLine($"{guard.GetCatch()} {{ {(getter ? "return (default!, false); " : "")}}}");
		writer.Indent--;
		writer.WriteLine("},");
	}

	static MethodArgumentGuard CreateExpressionGuard(ExpressionSyntax expression, string sourceParameter = "__source")
		=> new(sourceParameter, UnusedExpressionIdentifier(expression, "__mauiArgumentUnavailable"),
			name => UnusedExpressionIdentifier(expression, name));

	static string UnusedExpressionIdentifier(SyntaxNode expression, string name)
	{
		while (expression.DescendantTokens().Any(token => token.ValueText == name))
			name += "_";
		return name;
	}

	static SemanticModel? BindExpressionReceivers(ref ExpressionSyntax syntax, string sourceTypeName, INamedTypeSymbol? rootType,
		Compilation compilation, List<LocalCapture> captures, bool always = false, string sourceParameter = "__source")
	{
		if (rootType is null || !always && !syntax.DescendantNodesAndSelf().Any(node => node is ConditionalAccessExpressionSyntax
			or MemberAccessExpressionSyntax { Expression: not IdentifierNameSyntax }
			or ElementAccessExpressionSyntax
			or InvocationExpressionSyntax { ArgumentList.Arguments.Count: > 0 }
			or InvocationExpressionSyntax { Expression: not (SimpleNameSyntax or MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax }) }))
			return null;
		var declaration = rootType.DeclaringSyntaxReferences.Select(reference => reference.GetSyntax())
			.OfType<TypeDeclarationSyntax>().FirstOrDefault(node => compilation.ContainsSyntaxTree(node.SyntaxTree));
		if (declaration is null)
			return null;

		var name = "__MauiBindingReceiverProbe";
		while (rootType.Name == name || !rootType.GetMembers(name).IsEmpty)
			name += "_";
		var captureCode = string.Join("\n", captures.Select(capture => $"var {capture.CaptureVariable} = this.{capture.InvocationExpression};"));
		var probe = (MethodDeclarationSyntax)SyntaxFactory.ParseMemberDeclaration($$"""
			private void {{name}}({{sourceTypeName}} {{sourceParameter}})
			{
				{{captureCode}}
				_ = (__mauiExpressionPlaceholder);
			}
			""")!;
		var placeholder = probe.DescendantNodes().OfType<IdentifierNameSyntax>().Last();
		var marker = new SyntaxAnnotation();
		probe = probe.ReplaceNode(placeholder, syntax.WithAdditionalAnnotations(marker));
		var tree = declaration.SyntaxTree;
		var probeTree = tree.WithRootAndOptions(tree.GetRoot().ReplaceNode(declaration, declaration.AddMembers(probe)), tree.Options);
		syntax = (ExpressionSyntax)probeTree.GetRoot().GetAnnotatedNodes(marker).Single();
		return compilation.ReplaceSyntaxTree(tree, probeTree).GetSemanticModel(probeTree);
	}

	sealed class ExpressionReceiverRewriter(ExpressionSyntax expression, ITypeSymbol dataType, SourceGenContext? context, Compilation compilation, MethodArgumentGuard guard,
		SemanticModel? model = null, string sourceParameter = "__source")
		: CSharpSyntaxRewriter
	{
		Dictionary<ConditionalAccessExpressionSyntax, string>? _conditionalReceivers;
		List<string>? _handlerChecks;
		int _nextLocal;

		public IReadOnlyList<string>? HandlerChecks => _handlerChecks;

		public override SyntaxNode VisitMemberAccessExpression(MemberAccessExpressionSyntax node)
		{
			var rewritten = (MemberAccessExpressionSyntax)base.VisitMemberAccessExpression(node)!;
			if (node.Parent is InvocationExpressionSyntax { ArgumentList.Arguments.Count: > 0 } invocation
				&& invocation.Expression == node
				&& (GetInstanceMethod(invocation) is not null
					|| IsDynamicMemberCall(invocation))
				&& (TryGetDeferredArgumentType(invocation, out _, out _, out _) || GetReceiverHandler(invocation) is not null))
				return rewritten;
			return rewritten.WithExpression(CheckReceiver(node.Expression, rewritten.Expression));
		}

		public override SyntaxNode VisitElementAccessExpression(ElementAccessExpressionSyntax node)
		{
			var rewritten = (ElementAccessExpressionSyntax)base.VisitElementAccessExpression(node)!;
			var arguments = rewritten.ArgumentList.Arguments;
			var dynamicIndex = model?.GetOperation(node) is Microsoft.CodeAnalysis.Operations.IDynamicIndexerAccessOperation;
			var argumentIndex = arguments.Count - 1;
			if (dynamicIndex)
			{
				// The dynamic binder uses constant arguments in overload resolution.
				while (argumentIndex >= 0 && IsInertDynamicArgument(node.ArgumentList.Arguments[argumentIndex]))
					argumentIndex--;
			}
			if (GetCheckableReceiverType(node.Expression) is not null && IsInActiveConditionalBranch(node.Expression)
				&& argumentIndex >= 0)
			{
				var original = node.ArgumentList.Arguments[argumentIndex];
				var argumentType = dynamicIndex
					? model!.GetTypeInfo(original.Expression).Type is { IsAnonymousType: false, TypeKind: not TypeKind.Error } type ? type.ToFQDisplayString() : null
					: TryGetDeferredArgumentType(original, out var convertedType) ? convertedType : null;
				if (argumentType is not null)
				{
					var local = NewReceiverLocal();
					// Capture only the receiver: the element itself can be a variable, such as a mutable struct in an array.
					var receiver = SyntaxFactory.ParseExpression($"({rewritten.Expression.WithoutTrivia()} is var {local} ? {local}! : default!)")
						.WithTriviaFrom(rewritten.Expression);
					rewritten = rewritten.WithExpression(receiver)
						.WithArgumentList(rewritten.ArgumentList.WithArguments(DeferReceiverCheck(arguments, argumentIndex, argumentType, local, original, dynamicArgument: dynamicIndex)));
					return PreserveIndexerCallerArgumentExpressions(node, rewritten);
				}
			}
			return PreserveIndexerCallerArgumentExpressions(node, rewritten.WithExpression(CheckReceiver(node.Expression, rewritten.Expression)));
		}

		ElementAccessExpressionSyntax PreserveIndexerCallerArgumentExpressions(ElementAccessExpressionSyntax original, ElementAccessExpressionSyntax rewritten)
			=> rewritten.WithArgumentList(PreserveIndexerArguments(original, original.ArgumentList, rewritten.ArgumentList));

		BracketedArgumentListSyntax PreserveIndexerArguments(ExpressionSyntax original, BracketedArgumentListSyntax originalArguments,
			BracketedArgumentListSyntax rewrittenArguments)
			=> !originalArguments.IsEquivalentTo(rewrittenArguments)
				&& model?.GetOperation(original) is Microsoft.CodeAnalysis.Operations.IPropertyReferenceOperation { Property.IsIndexer: true } property
				? rewrittenArguments.WithArguments(PreserveCallerArgumentExpressions(property.Arguments, originalArguments.Arguments, rewrittenArguments.Arguments))
				: rewrittenArguments;

		public override SyntaxNode VisitConditionalAccessExpression(ConditionalAccessExpressionSyntax node)
		{
			if (model?.GetTypeInfo(node).Type is not { TypeKind: not TypeKind.Error, IsAnonymousType: false } resultType
				|| !node.WhenNotNull.DescendantNodesAndSelf().OfType<ExpressionSyntax>().Any(access => access switch
				{
					MemberAccessExpressionSyntax member => DependsOnConditionalReceiver(member.Expression, node) && CanCheckReceiver(member.Expression),
					ElementAccessExpressionSyntax element => DependsOnConditionalReceiver(element.Expression, node) && CanCheckReceiver(element.Expression),
					InvocationExpressionSyntax invocation => DependsOnConditionalReceiver(invocation.Expression, node) && CanCheckDelegateReceiver(invocation),
					_ => false,
				}))
				return base.VisitConditionalAccessExpression(node)!;

			var receiver = Visit(node.Expression)!.WithoutTrivia().ToFullString();
			var local = NewReceiverLocal();
			(_conditionalReceivers ??= new()).Add(node, local);
			var branch = Visit(node.WhenNotNull)!.WithoutTrivia().ToFullString();
			_conditionalReceivers.Remove(node);
			return SyntaxFactory.ParseExpression($"({receiver} is {{ }} {local} ? {branch} : default({resultType.ToFQDisplayString()})!)")
				.WithTriviaFrom(node);
		}

		public override SyntaxNode VisitMemberBindingExpression(MemberBindingExpressionSyntax node)
			=> FindConditionalLocal(node) is { } local
				? SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, SyntaxFactory.IdentifierName(local), node.Name)
					.WithOperatorToken(node.OperatorToken).WithTriviaFrom(node)
				: base.VisitMemberBindingExpression(node)!;

		public override SyntaxNode VisitElementBindingExpression(ElementBindingExpressionSyntax node)
		{
			var rewritten = (ElementBindingExpressionSyntax)base.VisitElementBindingExpression(node)!;
			var arguments = PreserveIndexerArguments(node, node.ArgumentList, rewritten.ArgumentList);
			return FindConditionalLocal(node) is { } local
				? SyntaxFactory.ElementAccessExpression(SyntaxFactory.IdentifierName(local), arguments).WithTriviaFrom(node)
				: rewritten.WithArgumentList(arguments);
		}

		string? FindConditionalLocal(ExpressionSyntax node)
			=> ConditionalOwner(node) is { } owner && _conditionalReceivers?.TryGetValue(owner, out var local) == true ? local : null;

		static bool DependsOnConditionalReceiver(ExpressionSyntax expression, ConditionalAccessExpressionSyntax conditional)
		{
			while (ConditionalOwner(expression) is { } owner)
			{
				if (owner == conditional)
					return true;
				expression = owner.Expression;
			}
			return false;
		}

		static ConditionalAccessExpressionSyntax? ConditionalOwner(ExpressionSyntax expression)
		{
			while (true)
			{
				switch (UnwrapBindBackGetter(expression))
				{
					case MemberAccessExpressionSyntax member: expression = member.Expression; continue;
					case ElementAccessExpressionSyntax element: expression = element.Expression; continue;
					case InvocationExpressionSyntax invocation: expression = invocation.Expression; continue;
					case MemberBindingExpressionSyntax or ElementBindingExpressionSyntax:
						for (SyntaxNode? current = expression; current is not null; current = current.Parent)
							if (current.Parent is ConditionalAccessExpressionSyntax conditional && conditional.WhenNotNull == current)
								return conditional;
						return null;
					default: return null;
				}
			}
		}

		public override SyntaxNode VisitSimpleLambdaExpression(SimpleLambdaExpressionSyntax node) => node;
		public override SyntaxNode VisitParenthesizedLambdaExpression(ParenthesizedLambdaExpressionSyntax node) => node;
		public override SyntaxNode VisitAnonymousMethodExpression(AnonymousMethodExpressionSyntax node) => node;
		public override SyntaxNode VisitInvocationExpression(InvocationExpressionSyntax node)
		{
			if (node.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" })
				return node;

			var rewritten = (InvocationExpressionSyntax)base.VisitInvocationExpression(node)!;
			if (node.Expression is MemberAccessExpressionSyntax handlerMember
				&& rewritten.Expression is MemberAccessExpressionSyntax rewrittenHandlerMember
				&& GetReceiverHandler(node) is { } handler)
			{
				var local = NewReceiverLocal();
				var helper = UnusedExpressionIdentifier(expression, $"__MauiCheckHandler{_nextLocal++}");
				var receiver = rewrittenHandlerMember.Expression.WithoutTrivia();
				var argument = rewritten.ArgumentList.Arguments[rewritten.ArgumentList.Arguments.Count - 1];
				var receiverType = handler.Receiver.ToFQDisplayString();
				var handlerType = handler.Parameter.Type.ToFQDisplayString();
				// Bind the interpolation to a parameter that still receives the original instance. The
				// helper body runs only after construction and all compiler-generated append calls finish.
				(_handlerChecks ??= new()).Add(
					$"{handlerType} {helper}({receiverType}? receiver, [global::System.Runtime.CompilerServices.InterpolatedStringHandlerArgument(\"receiver\")] {handlerType} value) "
					+ $"{{ _ = {guard.CheckReceiver("receiver")}; return value; }}");
				rewritten = rewritten.WithExpression(rewrittenHandlerMember.WithExpression(
						SyntaxFactory.ParseExpression($"({receiver} is var {local} ? {local}! : default!)").WithTriviaFrom(receiver)))
					.WithArgumentList(rewritten.ArgumentList.WithArguments(rewritten.ArgumentList.Arguments.Replace(
						argument, argument.WithExpression(SyntaxFactory.ParseExpression($"{helper}({local}, {argument.Expression.WithoutTrivia()})")))));
				return PreserveCallerArgumentExpressions(node, rewritten);
			}
			if (node.ArgumentList.Arguments.Count > 0
				&& TryGetDeferredArgumentType(node, out var argumentType, out var argumentIndex, out var omittedIn))
			{
				if (CanCheckDelegateReceiver(node) && IsInActiveConditionalBranch(node.Expression))
					return PreserveCallerArgumentExpressions(node, DeferInvocation(rewritten.Expression, argumentType!, member: null));

				if (node.Expression is MemberAccessExpressionSyntax member
					&& rewritten.Expression is MemberAccessExpressionSyntax rewrittenMember
					&& GetCheckableReceiverType(member.Expression) is not null
					&& IsInActiveConditionalBranch(member.Expression))
					return PreserveCallerArgumentExpressions(node, DeferInvocation(rewrittenMember.Expression, argumentType!, rewrittenMember));
			}
			return PreserveCallerArgumentExpressions(node, CanCheckDelegateReceiver(node)
				? rewritten.WithExpression(CheckReceiver(node.Expression, rewritten.Expression, nonNullResult: true))
				: rewritten);

			InvocationExpressionSyntax DeferInvocation(ExpressionSyntax receiver, string type, MemberAccessExpressionSyntax? member)
			{
				var local = NewReceiverLocal();
				// Capture the receiver without enclosing the call in a scope that hides out variables.
				var captured = SyntaxFactory.ParseExpression($"({receiver.WithoutTrivia()} is var {local} ? {local}! : default!)")
					.WithTriviaFrom(receiver);
				return rewritten.WithExpression(member?.WithExpression(captured) ?? captured)
					.WithArgumentList(rewritten.ArgumentList.WithArguments(DeferReceiverCheck(rewritten.ArgumentList.Arguments, argumentIndex, type, local,
						node.ArgumentList.Arguments[argumentIndex], omittedIn, IsDynamicReceiver(node.Expression) || IsDynamicMemberCall(node))));
			}
		}

		(ITypeSymbol Receiver, IParameterSymbol Parameter)? GetReceiverHandler(InvocationExpressionSyntax node)
		{
			if (node.Expression is not MemberAccessExpressionSyntax member
				|| node.ArgumentList.Arguments.Count == 0
				|| model is null
				|| GetInstanceMethod(node) is not { IsGenericMethod: false }
				|| GetCheckableReceiverType(member.Expression) is not { IsReferenceType: true } receiver
				|| !IsInActiveConditionalBranch(member.Expression))
				return null;

			// Only check after the last explicit argument, so earlier arguments still run in source order.
			var lastArgument = node.ArgumentList.Arguments[node.ArgumentList.Arguments.Count - 1];
			if (!model.GetConversion(lastArgument.Expression).IsInterpolatedStringHandler
				|| model.GetOperation(lastArgument) is not Microsoft.CodeAnalysis.Operations.IArgumentOperation
					{ Parameter: { RefKind: RefKind.None } parameter })
				return null;

			var attribute = parameter.GetAttributes().FirstOrDefault(attribute =>
				attribute.AttributeClass?.ToFQDisplayString() == "global::System.Runtime.CompilerServices.InterpolatedStringHandlerArgumentAttribute");
			if (attribute?.ConstructorArguments.Length != 1)
				return null;
			var argument = attribute.ConstructorArguments[0];
			return (argument.Kind == TypedConstantKind.Array
				? argument.Values.Length == 1 && argument.Values[0].Value is ""
				: argument.Value is "") ? (receiver, parameter) : null;
		}

		InvocationExpressionSyntax PreserveCallerArgumentExpressions(InvocationExpressionSyntax original, InvocationExpressionSyntax rewritten)
		{
			if (original.IsEquivalentTo(rewritten)
				|| model?.GetOperation(original) is not Microsoft.CodeAnalysis.Operations.IInvocationOperation call)
				return rewritten;

			var arguments = PreserveCallerArgumentExpressions(call.Arguments, original.ArgumentList.Arguments, rewritten.ArgumentList.Arguments,
				call.TargetMethod.IsExtensionMethod && !original.Expression.IsEquivalentTo(rewritten.Expression));
			return rewritten.WithArgumentList(rewritten.ArgumentList.WithArguments(arguments));
		}

		static SeparatedSyntaxList<ArgumentSyntax> PreserveCallerArgumentExpressions(
			System.Collections.Immutable.ImmutableArray<Microsoft.CodeAnalysis.Operations.IArgumentOperation> boundArguments,
			SeparatedSyntaxList<ArgumentSyntax> original, SeparatedSyntaxList<ArgumentSyntax> arguments, bool extensionReceiverChanged = false)
		{
			foreach (var argument in boundArguments)
			{
				if (argument is not { IsImplicit: true, Parameter: { } parameter }
					|| parameter.GetAttributes().FirstOrDefault(attribute => attribute.AttributeClass?.ToFQDisplayString()
						== "global::System.Runtime.CompilerServices.CallerArgumentExpressionAttribute")
						?.ConstructorArguments is not { Length: 1 } attributeArguments
					|| attributeArguments[0].Value is not string capturedParameter)
					continue;

				var captured = boundArguments.FirstOrDefault(arg => arg.Parameter?.Name == capturedParameter);
				if (captured is { IsImplicit: false, Syntax: ArgumentSyntax capturedSyntax })
				{
					var index = original.IndexOf(capturedSyntax);
					if (index < 0 || original[index].Expression.IsEquivalentTo(arguments[index].Expression))
						continue;
				}
				else if (captured is not { IsImplicit: true, ArgumentKind: Microsoft.CodeAnalysis.Operations.ArgumentKind.Explicit }
					|| !extensionReceiverChanged)
					continue;

				var value = argument.Value is Microsoft.CodeAnalysis.Operations.IConversionOperation conversion ? conversion.Operand : argument.Value;
				if (value.ConstantValue is not { HasValue: true, Value: string text })
					continue;
				var name = SyntaxFactory.NameColon(SyntaxFactory.IdentifierName("@" + parameter.Name));
				ExpressionSyntax literal = SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(text));
				if (parameter.Type.SpecialType != SpecialType.System_String)
					literal = SyntaxFactory.CastExpression(SyntaxFactory.ParseTypeName(parameter.Type.ToFQDisplayString()), literal);
				arguments = arguments.Add(SyntaxFactory.Argument(name, default, literal));
			}
			return arguments;
		}

		bool TryGetDeferredArgumentType(InvocationExpressionSyntax node, out string? argumentType, out int argumentIndex, out bool omittedIn)
		{
			argumentType = null;
			omittedIn = false;
			var arguments = node.ArgumentList.Arguments;
			argumentIndex = arguments.Count - 1;
			var dynamicCall = IsDynamicReceiver(node.Expression) || IsDynamicMemberCall(node);
			if (dynamicCall)
			{
				// The dynamic binder uses constant arguments in overload resolution. Leave them unchanged.
				while (argumentIndex >= 0 && IsInertDynamicArgument(arguments[argumentIndex]))
					argumentIndex--;
				if (argumentIndex < 0)
					return false;

				var dynamicArgument = arguments[argumentIndex];
				var keyword = dynamicArgument.RefKindKeyword.Kind();
				if (model?.GetTypeInfo(dynamicArgument.Expression).Type is not { IsAnonymousType: false, TypeKind: not TypeKind.Error } type)
					return false;
				if (keyword != SyntaxKind.None && !(keyword is SyntaxKind.RefKeyword or SyntaxKind.OutKeyword
					&& !type.IsRefLikeType && type.TypeKind is not (TypeKind.Pointer or TypeKind.FunctionPointer)
					&& model.GetOperation(dynamicArgument.Expression) is Microsoft.CodeAnalysis.Operations.IArrayElementReferenceOperation
						or Microsoft.CodeAnalysis.Operations.IFieldReferenceOperation
						or Microsoft.CodeAnalysis.Operations.IPropertyReferenceOperation { Property.ReturnsByRef: true }))
					return false;

				argumentType = type.ToFQDisplayString();
				return true;
			}

			if (GetInstanceMethod(node) is not { } method)
				return false;

			// Taking the address of a local or parameter (or creating an out variable) cannot
			// run user code. Do not move the check before a computed by-ref location.
			while (argumentIndex >= 0 && IsInertByRefArgument(arguments[argumentIndex]))
				argumentIndex--;
			if (argumentIndex < 0)
				return false;

			var argument = arguments[argumentIndex];
			var parameter = argument.NameColon is { } named
				? method.Parameters.FirstOrDefault(p => p.Name == named.Name.Identifier.ValueText)
				: method.Parameters.ElementAtOrDefault(argumentIndex) ?? method.Parameters.LastOrDefault(p => p.IsParams);
			var operation = model!.GetOperation(argument.Expression);
			omittedIn = argument.RefKindKeyword.IsKind(SyntaxKind.None)
				&& parameter is { RefKind: RefKind.In }
				&& model.GetConversion(argument.Expression).IsIdentity
				&& IsReferenceLocation(operation, includeLocals: true);
			if (parameter is { RefKind: RefKind.Ref or RefKind.In or RefKind.Out, Type.IsRefLikeType: false }
				&& parameter.Type.TypeKind is not (TypeKind.TypeParameter or TypeKind.Dynamic or TypeKind.Pointer or TypeKind.FunctionPointer)
				&& (omittedIn || argument.RefKindKeyword.Kind() is SyntaxKind.RefKeyword or SyntaxKind.InKeyword or SyntaxKind.OutKeyword)
				&& IsReferenceLocation(operation, includeLocals: omittedIn))
			{
				argumentType = parameter.Type.ToFQDisplayString();
				return true;
			}
			if (omittedIn)
				return false;
			return parameter is { RefKind: RefKind.None or RefKind.In } && TryGetDeferredArgumentType(argument, out argumentType);

			static bool IsReferenceLocation(IOperation? operation, bool includeLocals) => operation switch
			{
				Microsoft.CodeAnalysis.Operations.IFieldReferenceOperation { Field.IsConst: false } field =>
					field.Instance?.Type?.IsValueType != true || IsReferenceLocation(field.Instance, includeLocals: true),
				Microsoft.CodeAnalysis.Operations.IArrayElementReferenceOperation
					or Microsoft.CodeAnalysis.Operations.IPropertyReferenceOperation { Property.ReturnsByRef: true }
					or Microsoft.CodeAnalysis.Operations.IPropertyReferenceOperation { Property.ReturnsByRefReadonly: true }
					or Microsoft.CodeAnalysis.Operations.IInvocationOperation { TargetMethod.ReturnsByRef: true }
					or Microsoft.CodeAnalysis.Operations.IInvocationOperation { TargetMethod.ReturnsByRefReadonly: true } => true,
				Microsoft.CodeAnalysis.Operations.ILocalReferenceOperation { Local.IsConst: false }
					or Microsoft.CodeAnalysis.Operations.IParameterReferenceOperation => includeLocals,
				_ => false,
			};
		}

		bool IsDynamicReceiver(ExpressionSyntax expression)
			=> model?.GetTypeInfo(expression).Type?.TypeKind == TypeKind.Dynamic;

		bool IsDynamicMemberCall(InvocationExpressionSyntax node)
			=> model?.GetOperation(node) is Microsoft.CodeAnalysis.Operations.IDynamicInvocationOperation
			{
				Operation: Microsoft.CodeAnalysis.Operations.IDynamicMemberReferenceOperation { Instance: not null },
			};

		IMethodSymbol? GetInstanceMethod(InvocationExpressionSyntax node)
			=> model?.GetSymbolInfo(node).Symbol is IMethodSymbol { IsStatic: false, MethodKind: MethodKind.Ordinary or MethodKind.DelegateInvoke } method
				&& GetExtensionBlockReceiver(method.ContainingType) is null ? method : null;

		bool IsInertDynamicArgument(ArgumentSyntax argument)
			=> IsInertByRefArgument(argument)
				|| (argument.RefKindKeyword.Kind() is SyntaxKind.RefKeyword or SyntaxKind.OutKeyword
					&& UnwrapBindBackGetter(argument.Expression) is MemberAccessExpressionSyntax
						{ Expression: IdentifierNameSyntax source } field
					&& source.Identifier.ValueText == sourceParameter
					&& model?.GetSymbolInfo(field).Symbol is IFieldSymbol { IsStatic: false })
				|| (argument.RefKindKeyword.IsKind(SyntaxKind.None) && model?.GetConstantValue(argument.Expression).HasValue == true);

		bool TryGetDeferredArgumentType(ArgumentSyntax? argument, out string? argumentType)
		{
			argumentType = null;
			if (model is not null && argument is not null && argument.RefKindKeyword.IsKind(SyntaxKind.None)
				&& model.GetTypeInfo(argument.Expression).ConvertedType is { TypeKind: not (TypeKind.Dynamic or TypeKind.Error) } type)
			{
				// The invocation supplies contextual arguments to the handler constructor.
				if (model.GetConversion(argument.Expression).IsInterpolatedStringHandler)
					return false;

				// An anonymous type cannot be named in a cast. With an identity conversion the switch can infer it.
				if (type.IsAnonymousType && !model.GetConversion(argument.Expression).IsIdentity)
					return false;
				argumentType = type.IsAnonymousType ? "" : type.ToFQDisplayString();
				return true;
			}
			return false;
		}

		bool IsInertByRefArgument(ArgumentSyntax argument)
			=> model is not null && !argument.RefKindKeyword.IsKind(SyntaxKind.None)
				&& (argument.Expression is DeclarationExpressionSyntax
					|| model.GetSymbolInfo(argument.Expression).Symbol is ILocalSymbol or IParameterSymbol
					|| model.GetOperation(argument.Expression) is Microsoft.CodeAnalysis.Operations.IDiscardOperation);

		string NewReceiverLocal()
			=> UnusedExpressionIdentifier(expression, $"__mauiBindingReceiver{_nextLocal++}");

		SeparatedSyntaxList<ArgumentSyntax> DeferReceiverCheck(SeparatedSyntaxList<ArgumentSyntax> arguments, int argumentIndex, string argumentType, string local, ArgumentSyntax original, bool omittedIn = false, bool dynamicArgument = false)
		{
			var argument = arguments[argumentIndex];
			var expression = argument.Expression.WithoutTrivia().ToFullString();
			if (omittedIn || argument.RefKindKeyword.Kind() is SyntaxKind.RefKeyword or SyntaxKind.OutKeyword or SyntaxKind.InKeyword)
			{
				var members = model!.GetSymbolInfo(UnwrapBindBackGetter(original.Expression)).Symbol switch
				{
					IPropertySymbol { GetMethod: { } getter } property
						=> GetAccessedMembers(getter.GetReturnTypeAttributes()) ?? GetAccessedMembers(property.GetAttributes()),
					IMethodSymbol refMethod
						=> GetAccessedMembers(refMethod.GetReturnTypeAttributes()) ?? GetAccessedMembers(refMethod.GetAttributes()),
					ISymbol symbol => GetAccessedMembers(symbol.GetAttributes()),
					_ => null,
				};
				return arguments.Replace(argument, argument.WithExpression(SyntaxFactory.ParseExpression(
					guard.CheckAfterRefArgument($"(object?){local}", expression, argumentType, omittedIn || argument.RefKindKeyword.IsKind(SyntaxKind.InKeyword), members))));
			}

			var conversion = model!.GetConversion(original.Expression);
			var checkedArgument = dynamicArgument && argumentType == "dynamic"
				? $"((dynamic){guard.CheckAfterArgument(local, $"(object?)({expression})")}!)"
				: !dynamicArgument && conversion.IsUserDefined
				? guard.CheckAfterImplicitConversion(local, expression, argumentType,
					conversion.MethodSymbol is { } method ? GetAccessedMembers(method.GetReturnTypeAttributes()) : null)
				: guard.CheckAfterArgument(local, argumentType.Length == 0 ? $"({expression})" : $"({argumentType})({expression})");
			return arguments.Replace(argument, argument.WithExpression(SyntaxFactory.ParseExpression(checkedArgument)));
		}

		static int? GetAccessedMembers(System.Collections.Immutable.ImmutableArray<AttributeData> attributes)
			=> attributes.FirstOrDefault(attribute =>
				attribute.AttributeClass?.ToFQDisplayString() == "global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembersAttribute")
				?.ConstructorArguments[0].Value as int?;

		bool IsInActiveConditionalBranch(ExpressionSyntax original)
			=> ConditionalOwner(original) is not { } owner || _conditionalReceivers?.ContainsKey(owner) == true;

		bool CanCheckDelegateReceiver(InvocationExpressionSyntax node)
		{
			if (model is not null)
				return (model.GetSymbolInfo(node).Symbol is IMethodSymbol { MethodKind: MethodKind.DelegateInvoke }
						|| (IsDynamicReceiver(node.Expression)
							&& (node.Expression is not MemberAccessExpressionSyntax member || !IsDynamicReceiver(member.Expression))
							&& (node.ArgumentList.Arguments.All(IsInertDynamicArgument)
								|| TryGetDeferredArgumentType(node, out _, out _, out _))))
					&& CanCheckReceiver(node.Expression);

			// A direct source member does not need a semantic probe. Ordinary methods are not chain members.
			return UnwrapBindBackGetter(node.Expression) is MemberAccessExpressionSyntax
				{
					Expression: IdentifierNameSyntax source,
					Name: IdentifierNameSyntax name,
				}
				&& source.Identifier.ValueText == sourceParameter
				&& TryResolveChainMember(dataType, name.Identifier.ValueText, context, compilation, out var type, out _, out _)
				&& type.TypeKind is TypeKind.Delegate or TypeKind.Dynamic;
		}

		ExpressionSyntax CheckReceiver(ExpressionSyntax original, ExpressionSyntax rewritten, bool nonNullResult = false)
		{
			if (GetCheckableReceiverType(original) is { } type && IsInActiveConditionalBranch(original))
			{
				var receiver = rewritten.WithoutTrivia().ToFullString();
				var check = type.TypeKind == TypeKind.Dynamic
					? $"((dynamic){guard.CheckReceiver($"(object?)({receiver})")}!)"
					: guard.CheckReceiver(receiver, preserveDataflow: IsReflectionType(type));
				return SyntaxFactory.ParseExpression(nonNullResult && type.TypeKind != TypeKind.Dynamic ? check + "!" : check)
					.WithTriviaFrom(rewritten);
			}
			return rewritten;
		}

		static bool IsReflectionType(ITypeSymbol type)
		{
			for (var current = type as INamedTypeSymbol; current is not null; current = current.BaseType)
				if (current.Name == nameof(Type) && current.ToFQDisplayString() == "global::System.Type")
					return true;

			return false;
		}

		bool CanCheckReceiver(ExpressionSyntax original)
			=> GetCheckableReceiverType(original) is not null;

		ITypeSymbol? GetCheckableReceiverType(ExpressionSyntax original)
		{
			if (UnwrapBindBackGetter(original) is IdentifierNameSyntax)
				return null;

			if (original.Parent is MemberAccessExpressionSyntax member && member.Parent is InvocationExpressionSyntax invocation
				&& invocation.Expression == member
				&& GetInstanceMethod(invocation) is null
				&& !(IsDynamicMemberCall(invocation) && (invocation.ArgumentList.Arguments.All(IsInertDynamicArgument)
					|| TryGetDeferredArgumentType(invocation, out _, out _, out _))))
				return null; // A reduced extension call passes the receiver as an argument.

			if (original.Parent is MemberAccessExpressionSyntax propertyAccess
				&& model?.GetSymbolInfo(propertyAccess).Symbol is IPropertySymbol property
				&& (GetExtensionBlockReceiver(property.ContainingType) is not null || GetMarkerReceiver(property) is not null))
				return null;

			if (model?.GetTypeInfo(original).Type is { TypeKind: not TypeKind.Error } receiverType)
				return receiverType.IsReferenceType
					&& IsSourceRead(original) ? receiverType : null;

			var prefix = sourceParameter + ".";
			var path = UnwrapBindBackGetter(original).ToString();
			return path.StartsWith(prefix, StringComparison.Ordinal)
				&& ResolveExpressionType(path.Substring(prefix.Length), dataType, context, compilation) is { IsReferenceType: true } type
				? type : null;
		}

		bool IsSourceRead(ExpressionSyntax expression) => UnwrapBindBackGetter(expression) switch
		{
			MemberAccessExpressionSyntax member => IsSourceRead(member.Expression),
			ElementAccessExpressionSyntax element => IsSourceRead(element.Expression),
			InvocationExpressionSyntax invocation => IsSourceRead(invocation.Expression)
				|| invocation.ArgumentList.Arguments.Any(argument => IsSourceRead(argument.Expression)),
			ConditionalAccessExpressionSyntax conditional => IsSourceRead(conditional.Expression),
			CastExpressionSyntax cast => IsSourceRead(cast.Expression),
			BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AsExpression) => IsSourceRead(binary.Left),
			BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.CoalesceExpression) => IsSourceRead(binary.Left) || IsSourceRead(binary.Right),
			ConditionalExpressionSyntax conditional => IsSourceRead(conditional.WhenTrue) || IsSourceRead(conditional.WhenFalse),
			SwitchExpressionSyntax @switch => @switch.Arms.Any(arm => IsSourceRead(arm.Expression)),
			MemberBindingExpressionSyntax or ElementBindingExpressionSyntax => ConditionalOwner(expression) is { } conditional && IsSourceRead(conditional.Expression),
			IdentifierNameSyntax identifier => identifier.Identifier.ValueText == sourceParameter,
			_ => false,
		};
	}

	/// <summary>
	/// Writes the arguments of an expression binding that describe the observed properties, and closes the binding.
	/// The subscriber reads the same objects, in the same order, as the handlers of the legacy constructor did, with
	/// null-conditional access after reference types, so that a null object or a member that throws in one member chain of
	/// the expression doesn't stop the binding from observing the other chains. Objects whose type can't notify property
	/// changes aren't observed.
	/// </summary>
	static void AppendExpressionListeners(IndentedTextWriter writer, string sourceTypeName, ITypeSymbol dataType, List<BindingHandler> handlers, SourceGenContext? context, Compilation? compilation, string? sourceExpression = null)
		=> AppendExpressionSubscriber(writer, sourceTypeName, dataType, handlers, context, compilation, named: false,
			close: sourceExpression is null ? "));" : $") {{ Source = {sourceExpression} }});");

	/// <summary>
	/// Writes the listener count and the subscriber, as named arguments when <paramref name="named"/>, followed by
	/// <paramref name="close"/> and a new line, or by nothing when it's null.
	/// </summary>
	static void AppendExpressionSubscriber(IndentedTextWriter writer, string sourceTypeName, ITypeSymbol dataType, List<BindingHandler> handlers,
		SourceGenContext? context, Compilation? compilation, bool named, string? close)
	{
		var statements = GetExpressionListeners(handlers, dataType, context, compilation);
		writer.WriteLine(named ? $"listenerCount: {handlers.Count}," : $"{handlers.Count},");
		var subscriber = named ? "subscriber: " : "";
		if (statements.Count == 0)
		{
			WriteEnd($"{subscriber}null");
			return;
		}

		writer.WriteLine($"{subscriber}static ({sourceTypeName} __source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners __listeners) =>");
		writer.WriteLine("{");
		writer.Indent++;
		if (!dataType.IsValueType || IsNullableValueType(dataType))
			writer.WriteLine("if (__source is null) return;");
		foreach (var statement in statements)
			writer.WriteLine(statement);
		writer.Indent--;
		WriteEnd("}");

		void WriteEnd(string text)
		{
			if (close is null)
				writer.Write(text);
			else
				writer.WriteLine(text + close);
		}
	}

	static List<string> GetExpressionListeners(List<BindingHandler> handlers, ITypeSymbol dataType, SourceGenContext? context, Compilation? compilation, string source = "__source")
	{
		var statements = new List<string>();
		var parts = 0;
		foreach (var handler in handlers)
		{
			var notificationName = handler.PropertyName;
			if (handler.IndexerAccess != null
				&& TryGetOwnerExpression(handler.ParentExpression, dataType, context, compilation, out _, out var indexerOwner, source))
			{
				var indexer = GetExpressionIndexer(indexerOwner!, handler.IndexerAccess, context, compilation);
				if (indexer != null)
					notificationName = indexer.MetadataName + notificationName.Substring("Item".Length);
			}
			var propertyNameLiteral = SymbolDisplay.FormatLiteral(notificationName, quote: true);
			if (handler.ParentExpression == source)
			{
				if (dataType.MayNotifyPropertyChanged())
					statements.Add($"__listeners.Listen({source}, {propertyNameLiteral});");
				continue;
			}

			// An owner whose type can't be resolved, such as a member of a dynamic object, is read as the handler of the
			// legacy constructor read it, and observed.
			if (!TryGetOwnerExpression(handler.ParentExpression, dataType, context, compilation, out var expression, out var ownerType, source))
			{
				expression = handler.ParentExpression;
				ownerType = null;
			}

			if (ownerType?.MayNotifyPropertyChanged() ?? true)
			{
				// A member that throws doesn't stop the binding from observing the other member chains of the expression.
				// The local is an object, so that a dynamic member doesn't make the call on the ref struct dynamic.
				var part = $"__part{++parts}";
				statements.Add($"object? {part};");
				statements.Add($"try {{ {part} = {expression}; }} catch (global::System.Exception) {{ {part} = null; }}");
				statements.Add($"__listeners.Listen({part}, {propertyNameLiteral});");
			}
			else
			{
				statements.Add($"try {{ _ = {expression}; }} catch (global::System.Exception) {{ }}");
			}
		}

		return statements;

	}

	// Reads an owner of the path with null-conditional access after reference types, and without reading Nullable<T>.Value,
	// which throws when there's no value.
	internal static bool TryGetOwnerExpression(string parentExpression, ITypeSymbol dataType, SourceGenContext? context, Compilation? compilation, out string expression, out ITypeSymbol? ownerType, string source = "__source")
	{
		expression = source;
		ownerType = dataType;
		if (!parentExpression.StartsWith(source + ".", StringComparison.Ordinal))
			return false;

		var liftNext = false;
		var syntax = SyntaxFactory.ParseExpression(parentExpression.Substring(source.Length + 1));
		var chain = ExpressionAnalyzer.BuildPropertyChain(syntax, preserveConditionalAccess: true);
		if (chain.Count == 0)
			return false;

		foreach (var part in chain)
		{
			var isConditional = part.StartsWith("?", StringComparison.Ordinal);
			var segment = isConditional ? part.Substring(1) : part;
			var isIndex = segment.StartsWith("[", StringComparison.Ordinal);
			if (!TryResolveChainMember(isConditional ? UnwrapNullableValueType(ownerType) : ownerType,
				segment, context, compilation, out var memberType, out _, out _))
				return false;

			if (!isConditional && segment == "Value" && IsNullableValueType(ownerType))
			{
				liftNext = true;
			}
			else
			{
				var conditional = isConditional || liftNext || (expression != source && ownerType.IsReferenceType);
				expression += isIndex ? (conditional ? "?" : "") + segment : (conditional ? "?." : ".") + segment;
				liftNext = false;
			}

			ownerType = memberType;
		}

		return true;
	}

	/// <summary>
	/// Writes the setter of an expression binding that passes target values to the x:DataType's BindBack method.
	/// </summary>
	static void WriteBindBackSetter(IndentedTextWriter writer, string bindBack)
		=> writer.WriteLine($"(__source, __value) => __source.{bindBack}(__value),");

	/// <summary>
	/// Whether <paramref name="sourceType"/> has a method that can be a BindBack target: an accessible, non-generic
	/// instance method with exactly one parameter, like a <see cref="System.Action{T}"/> taking the target value.
	/// </summary>
	internal static bool TryGetBindBackMethod(ITypeSymbol sourceType, string methodName, INamedTypeSymbol? accessFrom, Compilation compilation, out IMethodSymbol? bindBackMethod, int? parameterCount = null)
	{
		for (ITypeSymbol? type = sourceType; type is not null; type = type.BaseType)
		{
			if (TryGetDeclaredBindBackMethod(type, methodName, accessFrom, compilation, out bindBackMethod, parameterCount))
				return true;
		}

		if (sourceType.TypeKind == TypeKind.Interface)
		{
			foreach (var iface in sourceType.AllInterfaces)
				if (TryGetDeclaredBindBackMethod(iface, methodName, accessFrom, compilation, out bindBackMethod, parameterCount))
					return true;
		}

		bindBackMethod = null;
		return false;
	}

	static bool TryGetDeclaredBindBackMethod(ITypeSymbol type, string methodName, INamedTypeSymbol? accessFrom, Compilation compilation, out IMethodSymbol? bindBackMethod, int? parameterCount)
	{
		foreach (var member in type.GetMembers(methodName))
		{
			if (member is IMethodSymbol { MethodKind: MethodKind.Ordinary, IsStatic: false, IsGenericMethod: false } method
				&& method.Parameters.Length is 1 or 2
				&& (parameterCount is null || method.Parameters.Length == parameterCount)
				&& method.Parameters[0].RefKind == RefKind.None
				&& (method.Parameters.Length == 1 || (method.Parameters[1].RefKind == RefKind.None
					&& method.Parameters[1].Type.ToFQDisplayString() == "global::System.Threading.CancellationToken"))
				&& (method.Parameters.Length == 1 || method.ReturnsVoid || IsTaskReturnType(method.ReturnType, compilation))
				&& (accessFrom is null ? method.DeclaredAccessibility == Accessibility.Public : compilation.IsSymbolAccessibleWithin(method, accessFrom)))
			{
				bindBackMethod = method;
				return true;
			}
		}

		bindBackMethod = null;
		return false;
	}

	static bool IsTaskReturnType(ITypeSymbol returnType, Compilation compilation)
		=> compilation.GetTypeByMetadataName("System.Threading.Tasks.Task") is { } taskType
			&& returnType.InheritsFrom(taskType, context: null);

	static bool IsNullableValueType(ITypeSymbol type)
		=> type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };

	static ITypeSymbol UnwrapNullableValueType(ITypeSymbol type)
		=> type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
			? nullable.TypeArguments[0] : type;

	/// <summary>
	/// Resolves the result type of a C# expression by walking the property chain on the dataType.
	/// For example, "Price" on SimpleViewModel resolves to decimal, "User.DisplayName" resolves to string.
	/// For complex expressions (operators, method calls, interpolation), returns null to fall back to object.
	/// </summary>
	internal static ITypeSymbol? ResolveExpressionType(string expression, ITypeSymbol dataType, SourceGenContext? context, Compilation? compilation = null)
	{
		if (!TryGetMemberChainParts(expression, dataType, context, compilation, out var parts))
			return null;

		var currentType = dataType;

		foreach (var part in parts)
		{
			var memberName = part.Trim().TrimEnd('!');
			if (!TryResolveChainMember(currentType, memberName, context, compilation, out var memberType, out _, out _))
				return null;

			currentType = memberType;
		}

		return currentType;
	}

	static ITypeSymbol? ResolveAsyncMemberExpressionType(ExpressionAnalysisResult analysis, ITypeSymbol dataType, SourceGenContext? context, Compilation compilation)
	{
		var expression = analysis.TransformedExpression;
		// Avoid parsing simple paths again when they do not have a type.
		if (!expression.TrimStart().StartsWith("(", StringComparison.Ordinal) && !expression.Contains("?"))
			return null;

		var syntax = SyntaxFactory.ParseExpression(expression);
		if (syntax.ContainsDiagnostics)
			return null;

		// The semantic probe cannot see observable properties emitted by sibling generators.
		var outer = Unwrap(syntax, preserveParentheses: true);
		var unwrapped = Unwrap(outer);
		if (unwrapped is not ConditionalExpressionSyntax && !unwrapped.IsKind(SyntaxKind.CoalesceExpression) && outer is not ParenthesizedExpressionSyntax)
			return null;

		var type = ResolveMemberExpression(unwrapped);
		return CSharpExpressionHelpers.GetAsyncExpressionLeaf(type).Kind is not null ? type : null;

		static ExpressionSyntax Unwrap(ExpressionSyntax expression, bool preserveParentheses = false)
		{
			while (true)
			{
				switch (expression)
				{
					case ParenthesizedExpressionSyntax parenthesized when !preserveParentheses:
						expression = parenthesized.Expression;
						break;
					case PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression):
						expression = postfix.Operand;
						break;
					default:
						return expression;
				}
			}
		}

		ITypeSymbol? ResolveMemberExpression(ExpressionSyntax expression, bool isOperand = false)
		{
			expression = Unwrap(expression);
			if (expression is ConditionalExpressionSyntax conditional)
			{
				var trueArm = Unwrap(conditional.WhenTrue);
				var falseArm = Unwrap(conditional.WhenFalse);
				var whenTrue = ResolveMemberExpression(trueArm, isOperand: true);
				var whenFalse = ResolveMemberExpression(falseArm, isOperand: true);
				if (trueArm.IsKind(SyntaxKind.DefaultLiteralExpression))
					return whenFalse;
				if (falseArm.IsKind(SyntaxKind.DefaultLiteralExpression))
					return whenTrue;
				if (trueArm.IsKind(SyntaxKind.NullLiteralExpression) && whenFalse is { IsReferenceType: true })
					return whenFalse;
				if (falseArm.IsKind(SyntaxKind.NullLiteralExpression) && whenTrue is { IsReferenceType: true })
					return whenTrue;

				// Don't guess at implicit conversions or a target type for unlike arms.
				return SymbolEqualityComparer.Default.Equals(whenTrue, whenFalse) ? whenTrue : null;
			}

			if (expression is BinaryExpressionSyntax coalesce && coalesce.IsKind(SyntaxKind.CoalesceExpression))
			{
				var left = ResolveMemberExpression(coalesce.Left, isOperand: true);
				var right = ResolveMemberExpression(coalesce.Right, isOperand: true);
				return left is { IsReferenceType: true } && SymbolEqualityComparer.Default.Equals(left, right) ? left : null;
			}

			const string sourcePrefix = "__source.";
			var chain = expression.ToString();
			if (!chain.StartsWith(sourcePrefix, StringComparison.Ordinal))
				return null;

			var memberType = ResolveExpressionType(chain.Substring(sourcePrefix.Length), dataType, context, compilation);
			// Walking the chain doesn't account for lifting a value type through conditional access.
			if (memberType is not { IsValueType: true } || IsNullableValueType(memberType)
				|| expression is not ConditionalAccessExpressionSyntax)
				return memberType;

			return isOperand ? null : compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(memberType);
		}
	}

	static bool TryGetMemberChainParts(string expression, ITypeSymbol dataType, SourceGenContext? context, Compilation? compilation, out string[] parts, bool preserveConditionalAccess = false)
	{
		parts = Array.Empty<string>();
		if (string.IsNullOrWhiteSpace(expression))
			return false;

		var expr = expression.Trim();

		// Strip leading dot prefix (e.g., ".Name" -> "Name"), but avoid the ".." range operator
		if (expr.StartsWith(".", StringComparison.Ordinal) &&
			!expr.StartsWith("..", StringComparison.Ordinal))
			expr = expr.Substring(1);

		// Strip "BindingContext." prefix only when it refers to BindableObject.BindingContext,
		// not a user-defined or source-generated member with the same name
		var effectiveCompilation = compilation ?? context?.Compilation;
		if (expr.StartsWith("BindingContext.", StringComparison.Ordinal)
			&& !dataType.GetAllMembers("BindingContext", context).Any()
			&& !MemberResolver.HasMember(dataType, "BindingContext", includeMethods: false, effectiveCompilation))
			expr = expr.Substring("BindingContext.".Length);

		if (string.IsNullOrEmpty(expr))
			return false;

		var syntax = SyntaxFactory.ParseExpression(expr);
		syntax = syntax.ReplaceNodes(syntax.DescendantNodesAndSelf().OfType<PostfixUnaryExpressionSyntax>()
			.Where(static node => node.IsKind(SyntaxKind.SuppressNullableWarningExpression)),
			static (_, rewritten) => rewritten.Operand);
		if (!ExpressionAnalyzer.IsSettableExpression(syntax))
			return false;
		parts = ExpressionAnalyzer.BuildPropertyChain(syntax, preserveConditionalAccess).ToArray();
		return parts.Length > 0;
	}

	static bool TryResolveChainMember(
		ITypeSymbol currentType,
		string memberName,
		SourceGenContext? context,
		Compilation? compilation,
		out ITypeSymbol memberType,
		out bool isWritable,
		out bool isField)
	{
		memberType = null!;
		isWritable = false;
		isField = false;

		if (memberName.StartsWith("[", StringComparison.Ordinal))
		{
			var index = (ElementAccessExpressionSyntax)SyntaxFactory.ParseExpression("value" + memberName);
			var argument = index.ArgumentList.Arguments[0].Expression;
			var argumentType = argument is LiteralExpressionSyntax { Token.Value: string }
				? SpecialType.System_String : SpecialType.System_Int32;
			if (currentType is IArrayTypeSymbol array && argumentType == SpecialType.System_Int32 && array.Rank == 1)
			{
				memberType = array.ElementType;
				isWritable = true;
				isField = true;
				return true;
			}

			var indexer = GetExpressionIndexer(currentType, memberName, context, compilation);
			if (indexer == null)
				return false;
			memberType = indexer.Type;
			isWritable = indexer.SetMethod is { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false };
			return true;
		}

		// If it contains parens, operators, or special chars, it's not a simple property chain
		if (string.IsNullOrEmpty(memberName) || memberName.Contains('(') || memberName.Contains(' ') || memberName.Contains('['))
			return false;

		var member = currentType.GetAllMembers(memberName, context).FirstOrDefault();
		if (member is IPropertySymbol prop)
		{
			memberType = prop.Type;
			isWritable = prop.SetMethod is not null
				&& prop.SetMethod.DeclaredAccessibility == Accessibility.Public
				&& !prop.SetMethod.IsInitOnly;
			return true;
		}

		if (member is IFieldSymbol field)
		{
			memberType = field.Type;
			isField = true;
			isWritable = !field.IsReadOnly;
			return true;
		}

		if (member == null
			&& currentType.TryGetProperty(memberName, context, compilation, out _, out var inferredType, out var isAssumedWritable)
			&& inferredType != null)
		{
			memberType = inferredType;
			isWritable = isAssumedWritable;
			return true;
		}

		return false;
	}

	static IPropertySymbol? GetExpressionIndexer(ITypeSymbol type, string access, SourceGenContext? context, Compilation? compilation)
	{
		compilation ??= context?.Compilation;
		if (compilation is not CSharpCompilation || type.TypeKind is TypeKind.Dynamic or TypeKind.Error)
			return null;

		var declaration = context?.RootType?.DeclaringSyntaxReferences.FirstOrDefault(reference => compilation.ContainsSyntaxTree(reference.SyntaxTree));
		var tree = declaration?.SyntaxTree ?? compilation.SyntaxTrees.FirstOrDefault();
		if (tree is null)
			return null;

		// Bind on the receiver's static type, so C# handles accessibility and overload resolution.
		var position = declaration?.GetSyntax() is TypeDeclarationSyntax { OpenBraceToken.IsMissing: false } root
			? root.OpenBraceToken.Span.End : 0;
		var expression = SyntaxFactory.ParseExpression($"default({type.ToFQDisplayString()}){access}");
		var symbol = compilation.GetSemanticModel(tree).GetSpeculativeSymbolInfo(position, expression, SpeculativeBindingOption.BindAsExpression).Symbol;
		return symbol as IPropertySymbol;
	}

	/// <summary>
	/// Known BindableProperties that default to TwoWay binding mode.
	/// </summary>
	static readonly HashSet<string> TwoWayBindableProperties = new HashSet<string>
	{
		"global::Microsoft.Maui.Controls.Entry.TextProperty",
		"global::Microsoft.Maui.Controls.Editor.TextProperty",
		"global::Microsoft.Maui.Controls.SearchBar.TextProperty",
		"global::Microsoft.Maui.Controls.InputView.TextProperty",
		"global::Microsoft.Maui.Controls.DatePicker.DateProperty",
		"global::Microsoft.Maui.Controls.TimePicker.TimeProperty",
		"global::Microsoft.Maui.Controls.Picker.SelectedIndexProperty",
		"global::Microsoft.Maui.Controls.Picker.SelectedItemProperty",
		"global::Microsoft.Maui.Controls.Slider.ValueProperty",
		"global::Microsoft.Maui.Controls.Stepper.ValueProperty",
		"global::Microsoft.Maui.Controls.Switch.IsToggledProperty",
		"global::Microsoft.Maui.Controls.CheckBox.IsCheckedProperty",
		"global::Microsoft.Maui.Controls.RadioButton.IsCheckedProperty",
		"global::Microsoft.Maui.Controls.ListView.SelectedItemProperty",
		"global::Microsoft.Maui.Controls.CollectionView.SelectedItemProperty",
		"global::Microsoft.Maui.Controls.CollectionView.SelectedItemsProperty",
		"global::Microsoft.Maui.Controls.MultiPage<TPage>.CurrentPageProperty",
	};

	/// <summary>
	/// Checks if the BindableProperty defaults to TwoWay binding mode.
	/// </summary>
	static bool IsTwoWayByDefault(IFieldSymbol bpFieldSymbol)
	{
		var fullName = $"{bpFieldSymbol.ContainingType.ToFQDisplayString()}.{bpFieldSymbol.Name}";
		return TwoWayBindableProperties.Contains(fullName);
	}

	/// <summary>
	/// Describes how a C# expression can be used as a binding setter.
	/// </summary>
	enum ExpressionWriteKind
	{
		/// <summary>Cannot generate a setter (terminal not writable, or not a property chain).</summary>
		NotWritable,
		/// <summary>Simple direct assignment: __source.Prop = __value.</summary>
		DirectAssignment,
		/// <summary>Needs copy-modify-writeback pattern for struct intermediates.</summary>
		StructCopyWriteback,
		/// <summary>Has struct intermediate but the intermediate property has no setter.</summary>
		StructIntermediateNotSettable,
	}

	readonly struct ExpressionWriteInfo
	{
		public ExpressionWriteKind Kind { get; init; }
		/// <summary>
		/// Property chain for a struct write-back or a conditional assignment with additional receiver checks.
		/// </summary>
		public (string Name, bool IsStructIntermediate, bool IsConditional, bool GuardReceiver)[]? Chain { get; init; }
	}

	/// <summary>
	/// Analyzes whether a C# expression property chain can generate a setter,
	/// and if so, what kind of setter is needed.
	/// Handles value type (struct) intermediates that require copy-modify-writeback.
	/// </summary>
	static ExpressionWriteInfo GetExpressionWriteInfo(string expression, ITypeSymbol dataType, SourceGenContext? context, Compilation? compilation = null)
	{
		var notWritable = new ExpressionWriteInfo { Kind = ExpressionWriteKind.NotWritable };

		if (!TryGetMemberChainParts(expression, dataType, context, compilation, out var parts, preserveConditionalAccess: true))
			return notWritable;

		// Walk the dot-separated property chain (also handle ?. null-conditional access)
		var currentType = dataType;
		var chain = new (string Name, bool IsStructIntermediate, bool IsConditional, bool GuardReceiver)[parts.Length];
		bool hasStructIntermediate = false;
		bool hasUnsettableStructIntermediate = false;
		bool terminalWritable = false;

		for (int i = 0; i < parts.Length; i++)
		{
			var isConditional = parts[i].StartsWith("?", StringComparison.Ordinal);
			var memberName = parts[i].TrimStart('?').Trim().TrimEnd('!');
			if (!TryResolveChainMember(currentType, memberName, context, compilation, out var memberType, out var isWritable, out var isField))
				return notWritable;

			var guardReceiver = !isConditional && i > 0 && currentType is { IsReferenceType: true, TypeKind: not TypeKind.Dynamic };
			currentType = memberType;

			if (isField)
			{
				if (!isWritable)
					return notWritable;
				chain[i] = (MemberAccessor(memberName), false, isConditional, guardReceiver); // Fields don't need writeback
				terminalWritable = true;
			}
			else
			{
				bool isStructIntermediate = i < parts.Length - 1 && currentType.IsValueType;
				chain[i] = (MemberAccessor(memberName), isStructIntermediate, isConditional, guardReceiver);

				if (isStructIntermediate && !isWritable)
					hasUnsettableStructIntermediate = true;

				if (isStructIntermediate)
					hasStructIntermediate = true;

				terminalWritable = isWritable;
			}
		}

		if (!terminalWritable)
			return notWritable;

		if (hasUnsettableStructIntermediate)
			return new ExpressionWriteInfo { Kind = ExpressionWriteKind.StructIntermediateNotSettable };

		if (hasStructIntermediate)
			return new ExpressionWriteInfo { Kind = ExpressionWriteKind.StructCopyWriteback, Chain = chain };

		return new ExpressionWriteInfo
		{
			Kind = ExpressionWriteKind.DirectAssignment,
			Chain = chain.SkipWhile(part => !part.IsConditional).Any(part => part.GuardReceiver) ? chain : null,
		};
	}

	/// <summary>
	/// Generates a copy-modify-writeback setter for expressions with value type (struct) intermediates.
	/// For example, {Margin.Top} generates:
	/// <c>(__source, __value) =&gt; { var __t0 = __source.Margin; __t0.Top = __value; __source.Margin = __t0; },</c>
	/// </summary>
	static void WriteChainBindingSetter(IndentedTextWriter writer,
		(string Name, bool IsStructIntermediate, bool IsConditional, bool GuardReceiver)[] chain)
	{
		var guard = new MethodArgumentGuard("__source");
		var guarded = chain.Any(part => part.GuardReceiver);
		if (guarded)
		{
			writer.WriteLine("(__source, __value) =>");
			writer.WriteLine("{");
			writer.Indent++;
			foreach (var line in MethodArgumentGuard.Setup.Split('\n'))
				writer.WriteLine(line);
			writer.Write("try { ");
		}
		else
		{
			writer.Write("(__source, __value) => { ");
		}

		string currentAccessor = "__source";
		var structStack = new System.Collections.Generic.List<(string TempVar, string ParentAccessor, string PropertyName)>();
		int tempIndex = 0;

		for (int i = 0; i < chain.Length; i++)
		{
			var (name, isStruct, isConditional, guardReceiver) = chain[i];
			if (isConditional)
			{
				var owner = $"__owner{i}";
				writer.Write($"if ({currentAccessor} is not {{ }} {owner}) return; ");
				currentAccessor = owner;
			}
			else if (guardReceiver)
			{
				currentAccessor = guard.CheckReceiver(currentAccessor);
			}

			if (i == chain.Length - 1)
			{
				writer.Write($"{currentAccessor}{name} = __value; ");
				break;
			}

			if (isStruct)
			{
				var tempVar = $"__t{tempIndex++}";
				writer.Write($"var {tempVar} = {currentAccessor}{name}; ");
				structStack.Add((tempVar, currentAccessor, name));
				currentAccessor = tempVar;
			}
			else
			{
				currentAccessor = $"{currentAccessor}{name}";
			}
		}

		// Write back struct copies in reverse order
		for (int i = structStack.Count - 1; i >= 0; i--)
		{
			var (tempVar, parent, propName) = structStack[i];
			writer.Write($"{parent}{propName} = {tempVar}; ");
		}

		if (guarded)
		{
			writer.WriteLine("}");
			writer.WriteLine($"{MethodArgumentGuard.Catch} {{ }}");
			writer.Indent--;
		}
		writer.WriteLine("},");
	}

	static string MemberAccessor(string name) => name.StartsWith("[", StringComparison.Ordinal) ? name : "." + name;

	sealed class ExtensionPropertyAccessors
	{
		public IMethodSymbol Setter { get; set; } = null!;
		public IPropertySymbol Property { get; set; } = null!;
		public ITypeSymbol PropertyType => Property.Type;
		public ITypeSymbol ReceiverType { get; set; } = null!;
	}

	//<Label local:LabelExtensions.MyTag="..."/> -> owner is local:LabelExtensions, member is MyTag
	static bool TryGetQualifiedOwner(XmlName propertyName, SourceGenContext context, out INamedTypeSymbol? owner, out string memberName)
	{
		owner = null;
		memberName = propertyName.LocalName;
		var dotIdx = memberName.IndexOf('.');
		if (dotIdx <= 0)
			return false;

		var typename = memberName.Substring(0, dotIdx);
		memberName = memberName.Substring(dotIdx + 1);
		return new XmlType(propertyName.NamespaceURI, typename, null).TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out owner) && owner != null;
	}

	/// <summary>
	/// Resolves the <c>set_Name</c> implementation method of a C# extension property declared by
	/// <paramref name="container"/> and applicable to <paramref name="targetType"/>.
	/// See <see cref="ExtensionPropertyConventions"/>.
	/// </summary>
	static ExtensionPropertyAccessors? ResolveExtensionProperty(INamedTypeSymbol container, ITypeSymbol targetType, string propertyName, SourceGenContext context, IXmlLineInfo lineInfo, out bool reported, bool report = true)
	{
		reported = false;

		if (!DeclaresExtensionProperty(container, propertyName))
			return null;

		var candidates = new List<ExtensionPropertyAccessors>();
		CollectExtensionSetters(container, targetType, propertyName, context, candidates);

		var accessors = MostSpecific(candidates, context);
		if (accessors == null)
			reported = report && (candidates.Count > 1
				? ReportExtensionPropertyAmbiguous(propertyName, $"container \"{container.ToFQDisplayString()}\"", targetType, context, lineInfo)
				: ReportExtensionPropertyResolution(propertyName, container, targetType, context, lineInfo));

		return accessors;
	}

	/// <summary>
	/// Adds, for every writable instance extension property named <paramref name="propertyName"/> that
	/// <paramref name="container"/> declares for a receiver applicable to <paramref name="targetType"/>, the
	/// implementation method the compiler emitted for its setter. Only the setter matching the declaration's
	/// receiver and value type qualifies, so an ordinary static method that merely shares the
	/// <c>set_Name</c> name is never mistaken for an accessor.
	/// </summary>
	static void CollectExtensionSetters(INamedTypeSymbol container, ITypeSymbol targetType, string propertyName, SourceGenContext context, List<ExtensionPropertyAccessors> candidates)
	{
		if (!container.IsStatic || container.IsGenericType)
			return;
		if (context.RootType != null && !context.Compilation.IsSymbolAccessibleWithin(container, context.RootType))
			return;

		var setterName = ExtensionPropertyConventions.SetterName(propertyName);
		foreach (var (property, receiver) in GetExtensionPropertyDeclarations(container, propertyName))
		{
			if (property.IsStatic || property.SetMethod == null || receiver == null)
				continue;
			if (!IsReceiverApplicable(receiver, targetType, context))
				continue;

			foreach (var method in container.GetMembers(setterName).OfType<IMethodSymbol>())
			{
				if (!method.IsStatic || method.DeclaredAccessibility != Accessibility.Public || method.IsGenericMethod)
					continue;
				if (!method.ReturnsVoid || method.Parameters.Length != 2 || method.Parameters[0].RefKind != RefKind.None)
					continue;
				if (!SymbolEqualityComparer.Default.Equals(method.Parameters[0].Type, receiver)
					|| !SymbolEqualityComparer.Default.Equals(method.Parameters[1].Type, property.Type))
					continue;
				if (candidates.Any(c => SymbolEqualityComparer.Default.Equals(c.Setter, method)))
					break;

				candidates.Add(new ExtensionPropertyAccessors { Setter = method, Property = property, ReceiverType = receiver });
				break;
			}
		}
	}

	/// <summary>
	/// The compiler nests an unspeakable "extension declaration" type in the container for every extension
	/// block, and that type declares the extension properties. See <see cref="ExtensionPropertyConventions"/>.
	/// </summary>
	/// <remarks><paramref name="propertyName"/> is the extension property to look for, or <c>null</c> for any.</remarks>
	static bool DeclaresExtensionProperty(INamedTypeSymbol container, string? propertyName)
		=> GetExtensionPropertyDeclarations(container, propertyName).Any();

	/// <summary>
	/// The extension properties <paramref name="container"/> declares, with the receiver type of their
	/// extension block, or <c>null</c> when the receiver cannot be determined.
	/// </summary>
	static IEnumerable<(IPropertySymbol property, ITypeSymbol? receiver)> GetExtensionPropertyDeclarations(INamedTypeSymbol container, string? propertyName)
	{
		foreach (var nested in container.GetTypeMembers())
		{
			if (nested.CanBeReferencedByName && ExtensionPropertyConventions.IsSpeakable(nested.MetadataName))
				continue;

			var blockReceiver = GetExtensionBlockReceiver(nested);
			foreach (var property in (propertyName == null ? nested.GetMembers() : nested.GetMembers(propertyName)).OfType<IPropertySymbol>())
				yield return (property, blockReceiver ?? GetMarkerReceiver(property));

			foreach (var declaration in GetExtensionPropertyDeclarations(nested, propertyName))
				yield return declaration;
		}
	}

	//INamedTypeSymbol.ExtensionParameter is newer than the Microsoft.CodeAnalysis version this generator is built
	//against, but it is there when running in a compiler that understands extension blocks
	static readonly System.Reflection.PropertyInfo? s_extensionParameter = typeof(INamedTypeSymbol).GetProperty("ExtensionParameter");

	static ITypeSymbol? GetExtensionBlockReceiver(INamedTypeSymbol extensionBlock)
		=> (s_extensionParameter?.GetValue(extensionBlock) as IParameterSymbol)?.Type;

	//Older compilers see the metadata shape instead: the property carries [ExtensionMarker("<M>$...")] naming a
	//sibling marker type, whose `<Extension>$` method takes the receiver as its only parameter
	static ITypeSymbol? GetMarkerReceiver(IPropertySymbol property)
	{
		var markerName = property.GetAttributes()
			.FirstOrDefault(a => a.AttributeClass?.Name == "ExtensionMarkerAttribute" && a.ConstructorArguments.Length == 1)
			?.ConstructorArguments[0].Value as string;
		if (markerName == null)
			return null;

		var marker = property.ContainingType.GetTypeMembers().FirstOrDefault(t => t.MetadataName == markerName);
		var markerMethod = marker?.GetMembers("<Extension>$").OfType<IMethodSymbol>().FirstOrDefault(m => m.Parameters.Length == 1);
		return markerMethod?.Parameters[0].Type;
	}

	static bool ReportExtensionPropertyResolution(string propertyName, INamedTypeSymbol container, ITypeSymbol targetType, SourceGenContext context, IXmlLineInfo lineInfo)
	{
		var location = LocationCreate(context.ProjectItem.RelativePath!, lineInfo, propertyName);
		context.ReportDiagnostic(Diagnostic.Create(Descriptors.ExtensionPropertyResolution, location, propertyName, container.ToFQDisplayString(), targetType.ToFQDisplayString()));
		return true; //always reported: callers use the return value to flag the member as handled
	}

	static bool ReportExtensionPropertyAmbiguous(string propertyName, string scope, ITypeSymbol targetType, SourceGenContext context, IXmlLineInfo lineInfo)
	{
		var location = LocationCreate(context.ProjectItem.RelativePath!, lineInfo, propertyName);
		context.ReportDiagnostic(Diagnostic.Create(Descriptors.ExtensionPropertyAmbiguous, location, propertyName, scope, targetType.ToFQDisplayString()));
		return true;
	}

	static bool IsReceiverApplicable(ITypeSymbol receiverType, ITypeSymbol targetType, SourceGenContext context)
	{
		var conversion = context.Compilation.ClassifyConversion(targetType, receiverType);
		return conversion.IsImplicit && (conversion.IsIdentity || conversion.IsReference || conversion.IsBoxing);
	}

	/// <summary>
	/// The one candidate whose receiver is at least as specific as every other one wins, as it would in C#.
	/// Comparing every candidate with every other, rather than folding them pairwise, is what makes the
	/// outcome independent of the order candidates are enumerated in.
	/// </summary>
	static ExtensionPropertyAccessors? MostSpecific(List<ExtensionPropertyAccessors> candidates, SourceGenContext context)
	{
		if (candidates.Count == 0)
			return null;
		if (candidates.Count == 1)
			return candidates[0];

		ExtensionPropertyAccessors? best = null;
		foreach (var candidate in candidates)
		{
			var isBest = true;
			foreach (var other in candidates)
			{
				if (ReferenceEquals(other, candidate))
					continue;
				if (!IsReceiverApplicable(other.ReceiverType, candidate.ReceiverType, context))
				{
					isBest = false;
					break;
				}
			}
			if (!isBest)
				continue;
			//two candidates for the same receiver, or none dominating the others, is not something to guess
			if (best != null)
				return null;
			best = candidate;
		}

		return best;
	}

	/// <summary>
	/// The extension containers a xmlns brings in scope. Each [XmlnsDefinition] only brings in the namespace
	/// of the assembly it names, so a referenced assembly reusing that namespace name contributes nothing.
	/// Enumerating a clr namespace is expensive enough to remember.
	/// </summary>
	static INamedTypeSymbol[] GetExtensionContainersInScope(string xmlNamespace, SourceGenContext context)
	{
		context.extensionContainersInScope ??= [];
		if (context.extensionContainersInScope.TryGetValue(xmlNamespace, out var cached))
			return cached;

		var mappings = context.XmlnsCache.XmlnsDefinitions
			.Where(d => d.XmlNamespace == xmlNamespace && d.Target != null
				&& !d.Target.StartsWith("http://", StringComparison.Ordinal)
				&& !d.Target.StartsWith("https://", StringComparison.Ordinal))
			.Select(d => (clrNamespace: d.Target, assemblyName: d.AssemblyName))
			.ToList();
		if (mappings.Count == 0)
		{
			var declaration = xmlNamespace.TrimStart();
			var isUsing = declaration.StartsWith("using:", StringComparison.Ordinal);
			if (isUsing || declaration.StartsWith("clr-namespace:", StringComparison.Ordinal))
			{
				XmlnsHelper.ParseXmlns(xmlNamespace, out _, out var ns, out var asm, out _);
				if (ns != null)
					mappings.Add((ns, string.IsNullOrEmpty(asm) && !isUsing ? context.Compilation.Assembly.Identity.Name : asm));
			}
		}

		var containers = new List<INamedTypeSymbol>();
		foreach (var (clrNamespace, assemblyName) in mappings.Distinct())
		{
			foreach (var assembly in GetAssemblies(assemblyName, context))
			{
				var namespaceSymbol = ResolveNamespace(assembly.GlobalNamespace, clrNamespace);
				if (namespaceSymbol == null)
					continue;

				foreach (var type in namespaceSymbol.GetTypeMembers())
				{
					if (type.IsStatic && !type.IsGenericType && !containers.Contains(type, SymbolEqualityComparer.Default) && DeclaresExtensionProperty(type, propertyName: null))
						containers.Add(type);
				}
			}
		}

		return context.extensionContainersInScope[xmlNamespace] = [.. containers];
	}

	static IEnumerable<IAssemblySymbol> GetAssemblies(string? assemblyName, SourceGenContext context)
	{
		var simpleName = string.IsNullOrEmpty(assemblyName) ? null : new System.Reflection.AssemblyName(assemblyName).Name;
		if (simpleName == null || context.Compilation.Assembly.Identity.Name == simpleName)
			yield return context.Compilation.Assembly;
		foreach (var reference in context.Compilation.References)
		{
			if (context.Compilation.GetAssemblyOrModuleSymbol(reference) is IAssemblySymbol assembly
				&& (simpleName == null || assembly.Identity.Name == simpleName))
				yield return assembly;
		}
	}

	static INamespaceSymbol? ResolveNamespace(INamespaceSymbol root, string clrNamespace)
	{
		var current = root;
		foreach (var part in clrNamespace.Split('.'))
		{
			current = current.GetNamespaceMembers().FirstOrDefault(ns => ns.Name == part);
			if (current == null)
				return null;
		}

		return current;
	}

	/// <summary>
	/// An extension property never hides an instance member: C# binds a name the target declares to that
	/// member, even when it cannot be assigned, and only falls back to extension members otherwise.
	/// </summary>
	static bool HasAccessibleInstanceMember(ITypeSymbol targetType, string name, SourceGenContext context)
	{
		bool IsAccessible(ISymbol symbol) => context.RootType == null || context.Compilation.IsSymbolAccessibleWithin(symbol, context.RootType);

		//interface declarations are not members of a class: an explicitly implemented property hides nothing
		var isInterface = targetType.TypeKind == TypeKind.Interface;
		return targetType.GetAllMembers(name, context).Any(m =>
			m is IPropertySymbol or IFieldSymbol
			&& !m.IsStatic
			&& (isInterface || m.ContainingType.TypeKind != TypeKind.Interface)
			&& IsAccessible(m));
	}

	/// <summary>
	/// Resolves an unqualified name against the extension containers the element's default xmlns brings in
	/// scope, the way C# resolves an extension member against the namespaces a file imports. Every applicable
	/// setter of every container in scope competes, so that an ambiguity inside one container is not hidden by
	/// a less specific candidate from another.
	/// </summary>
	static ExtensionPropertyAccessors? ResolveScopedExtensionProperty(ITypeSymbol targetType, XmlName propertyName, INode node, SourceGenContext context, out string? xmlNamespace, out bool ambiguous)
	{
		xmlNamespace = null;
		ambiguous = false;

		//unprefixed attributes carry no namespace, the scope is the default xmlns declared for the element
		if (propertyName.NamespaceURI != string.Empty || node.NamespaceResolver == null)
			return null;
		if (HasAccessibleInstanceMember(targetType, propertyName.LocalName, context))
			return null;

		xmlNamespace = (node.Parent as ElementNode)?.DefaultXmlNamespace ?? node.NamespaceResolver.LookupNamespace(string.Empty);
		if (string.IsNullOrEmpty(xmlNamespace))
			return null;

		var candidates = new List<ExtensionPropertyAccessors>();
		foreach (var container in GetExtensionContainersInScope(xmlNamespace!, context))
			CollectExtensionSetters(container, targetType, propertyName.LocalName, context, candidates);

		var accessors = MostSpecific(candidates, context);
		ambiguous = accessors == null && candidates.Count > 1;
		return accessors;
	}

	static bool CanSetScopedExtensionProperty(ILocalValue parentVar, XmlName propertyName, INode node, SourceGenContext context, out ExtensionPropertyAccessors? accessors, out bool reported)
	{
		reported = false;
		accessors = ResolveScopedExtensionProperty(parentVar.Type, propertyName, node, context, out var xmlNamespace, out var ambiguous);

		//C# picks the most specific receiver, and refuses to guess between unrelated ones
		if (ambiguous)
		{
			reported = ReportExtensionPropertyAmbiguous(propertyName.LocalName, $"xmlns \"{xmlNamespace}\"", parentVar.Type, context, (IXmlLineInfo)node);
			return false;
		}

		return accessors != null && CanAssignExtensionProperty(accessors, node, context);
	}

	/// <summary>
	/// The extension property an attribute assigns, if any, without reporting anything. Lets markup
	/// extensions that are evaluated before the assignment learn the type they have to provide.
	/// </summary>
	internal static IPropertySymbol? FindExtensionProperty(ITypeSymbol targetType, XmlName propertyName, INode node, SourceGenContext context)
	{
		if (TryGetQualifiedOwner(propertyName, context, out var container, out var memberName))
			return ResolveExtensionProperty(container!, targetType, memberName, context, (IXmlLineInfo)node, out _, report: false)?.Property;

		return ResolveScopedExtensionProperty(targetType, propertyName, node, context, out _, out _)?.Property;
	}

	//`reported` tells the caller a diagnostic was already emitted, so it must not also report an unresolved member
	static bool CanSetExtensionProperty(ILocalValue parentVar, XmlName propertyName, INode node, SourceGenContext context, out ExtensionPropertyAccessors? accessors, out bool reported)
	{
		accessors = null;
		reported = false;
		if (!TryGetQualifiedOwner(propertyName, context, out var container, out var memberName))
			return false;

		accessors = ResolveExtensionProperty(container!, parentVar.Type, memberName, context, (IXmlLineInfo)node, out reported);
		return accessors != null && CanAssignExtensionProperty(accessors, node, context);
	}

	//mirrors CanSet: the same conversions must be accepted for an extension property
	static bool CanAssignExtensionProperty(ExtensionPropertyAccessors accessors, INode node, SourceGenContext context)
	{
		var propertyType = accessors.PropertyType;

		if (node is ValueNode vn)
			return vn.CanConvertTo(accessors.Property, context);

		if (node is not ElementNode elementNode || !context.Variables.TryGetValue(elementNode, out var localVar))
			return false;

		return localVar.Type.InheritsFrom(propertyType, context)
			|| (propertyType.IsInterface() && localVar.Type.Implements(propertyType))
			|| propertyType.Equals(context.Compilation.ObjectType, SymbolEqualityComparer.Default)
			|| context.Compilation.HasImplicitConversion(localVar.Type, propertyType)
			|| HasDoubleImplicitConversion(localVar.Type, propertyType, context, out _)
			|| HasExplicitConversion(localVar.Type, propertyType, context)
			//a value typed as object is cast at runtime, exactly like an ordinary property assignment
			|| localVar.Type.Equals(context.Compilation.ObjectType, SymbolEqualityComparer.Default);
	}

	/// <summary>
	/// An extension container is only ever named for its extension properties, so when none applies the name
	/// must not fall back to a member of the target itself. Any other explicitly named owner keeps resolving
	/// the way it always did.
	/// </summary>
	static bool ReportUnresolvedExtensionMember(ILocalValue parentVar, XmlName propertyName, INode node, SourceGenContext context)
	{
		if (!TryGetQualifiedOwner(propertyName, context, out var owner, out var memberName))
			return false;
		if (!owner!.IsStatic || owner.IsGenericType || !DeclaresExtensionProperty(owner, propertyName: null))
			return false;

		return ReportExtensionPropertyResolution(memberName, owner, parentVar.Type, context, (IXmlLineInfo)node);
	}

	//emits LabelExtensions.set_MyTag(label, "value"), the implementation method the C# compiler emits for the extension property
	static void SetExtensionProperty(IndentedTextWriter writer, ILocalValue parentVar, ExtensionPropertyAccessors accessors, INode node, SourceGenContext context, NodeSGExtensions.GetNodeValueDelegate getNodeValue)
	{
		var setter = accessors.Setter;
		var setterAccessor = $"{setter.ContainingType.ToFQDisplayString()}.{setter.Name}";
		var receiverCast = SymbolEqualityComparer.Default.Equals(parentVar.Type, accessors.ReceiverType) ? string.Empty : $"({accessors.ReceiverType.ToFQDisplayString()})";
		var propertyType = accessors.PropertyType.TypeKind == TypeKind.Dynamic ? "global::System.Object" : accessors.PropertyType.ToFQDisplayString();

		if (node is ValueNode valueNode)
		{
			using (context.ProjectItem.EnableLineInfo ? PrePost.NewLineInfo(writer, (IXmlLineInfo)node, context.ProjectItem) : PrePost.NoBlock())
			{
				var valueString = valueNode.ConvertTo(accessors.Property, writer, context, parentVar);
				writer.WriteLine($"{setterAccessor}({receiverCast}{parentVar.ValueAccessor}, ({propertyType})({valueString}));");
			}
		}
		else if (node is ElementNode elementNode)
		{
			using (context.ProjectItem.EnableLineInfo ? PrePost.NewLineInfo(writer, (IXmlLineInfo)node, context.ProjectItem) : PrePost.NoBlock())
			{
				var localVar = getNodeValue(elementNode, context.Compilation.ObjectType);
				var valueExpression = localVar.ValueAccessor;
				if (localVar.Type.Equals(context.Compilation.ObjectType, SymbolEqualityComparer.Default)
					&& elementNode.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var markupType)
					&& SymbolEqualityComparer.Default.Equals(markupType, context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.StaticResourceExtension")))
				{
					var converter = accessors.Property.GetAttributes().Concat(accessors.PropertyType.GetAttributes())
						.FirstOrDefault(attribute => attribute.AttributeClass?.ToString() == "System.ComponentModel.TypeConverterAttribute")
						?.ConstructorArguments[0].Value as ITypeSymbol;
					if (converter is not null)
					{
						var stringName = NamingHelpers.CreateUniqueVariableName(context, context.Compilation.GetSpecialType(SpecialType.System_String));
						var convertedName = NamingHelpers.CreateUniqueVariableName(context, context.Compilation.ObjectType);
						var converted = elementNode.ConvertWithConverter(stringName, converter, accessors.PropertyType, writer, context);
						writer.WriteLine($"var {convertedName} = {valueExpression} is string {stringName} ? (object?){converted} : {valueExpression};");
						valueExpression = convertedName;
					}
				}
				//mirrors Set: an intermediate cast is needed when the conversion goes through an operator
				var intermediateCast = HasDoubleImplicitConversion(localVar.Type, accessors.PropertyType, context, out var conv) ? $"({conv!.ReturnType.ToFQDisplayString()})" : string.Empty;
				writer.WriteLine($"{setterAccessor}({receiverCast}{parentVar.ValueAccessor}, ({propertyType})({intermediateCast}{valueExpression}));");
			}
		}
	}
}
