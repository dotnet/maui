using System;
using System.CodeDom.Compiler;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Xml;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.SourceGen.TypeConverters;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls.SourceGen;

using static LocationHelpers;
static class NodeSGExtensions
{
	public delegate string ConverterDelegate(string value, BaseNode node, ITypeSymbol toType, IndentedTextWriter writer, SourceGenContext context, ILocalValue? parentVar = null);

	public readonly record struct KnownSGTypeConverter(ConverterDelegate Convert, ITypeSymbol ReturnType, bool CompilesLiteral = false);

	public delegate ILocalValue GetNodeValueDelegate(INode node, ITypeSymbol toType);

	public delegate bool ProvideValueDelegate(ElementNode markupNode, IndentedTextWriter writer, SourceGenContext context, GetNodeValueDelegate? getNodeValue, out ITypeSymbol? returnType, out string value);

	// Lazy converter factory function
	static ConverterDelegate CreateLazyConverter<T>() where T : ISGTypeConverter, new() =>
		(value, node, toType, writer, context, parentVar) =>
			lazyConverters.GetOrAdd(typeof(T), _ => new T()).Convert(value, node, toType, writer, context, parentVar);

	static readonly ConcurrentDictionary<Type, ISGTypeConverter> lazyConverters = new();
	static readonly ConcurrentDictionary<string, ISGTypeConverter> lazyRegistryConverters = new();
	static readonly ConverterDelegate typeTypeConverter = CreateLazyConverter<TypeTypeConverter>();

	// Lazy registry-based converter function (for non-source-gen converters)
	static ConverterDelegate CreateLazyRegistryConverter(string typeName) =>
		(value, node, toType, writer, context, parentVar) =>
		{
			var converter = lazyRegistryConverters.GetOrAdd(typeName, name => TypeConverterRegistry.GetConverter(name)!);
			return converter?.Convert(value, node, toType, writer, context, parentVar) ?? "default";
		};

	// Lazy enum converter
	static readonly Lazy<EnumConverter> _lazyEnumConverter = new(() => new EnumConverter());

	static string ConvertEnum(string value, BaseNode node, ITypeSymbol toType, IndentedTextWriter writer, SourceGenContext context, ILocalValue? parentVar = null) =>
		_lazyEnumConverter.Value.Convert(value, node, toType, writer, context, parentVar);

	public static Dictionary<ITypeSymbol, KnownSGTypeConverter> GetKnownSGTypeConverters(SourceGenContext context)
		=> context.knownSGTypeConverters ??= new(SymbolEqualityComparer.Default)
	{
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Graphics.Converters.RectTypeConverter")!, new(CreateLazyConverter<RectConverter>(), context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Graphics.Rect")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Graphics.Converters.ColorTypeConverter")!, new(CreateLazyConverter<ColorConverter>(), context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Graphics.Color")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Graphics.Converters.PointTypeConverter")!, new(CreateLazyConverter<PointConverter>(), context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Graphics.Point")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Converters.CornerRadiusTypeConverter")!, new(CreateLazyRegistryConverter("Microsoft.Maui.CornerRadius"), context.Compilation.GetTypeByMetadataName("Microsoft.Maui.CornerRadius")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Converters.EasingTypeConverter")!, new(CreateLazyRegistryConverter("Microsoft.Maui.Easing"), context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Easing")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Converters.FlexJustifyTypeConverter")!, new(ConvertEnum, context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Layouts.FlexJustify")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Converters.FlexDirectionTypeConverter")!, new(ConvertEnum, context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Layouts.FlexDirection")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Converters.FlexAlignContentTypeConverter")!, new(ConvertEnum, context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Layouts.FlexAlignContent")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Converters.FlexAlignItemsTypeConverter")!, new(ConvertEnum, context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Layouts.FlexAlignItems")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Converters.FlexAlignSelfTypeConverter")!, new(ConvertEnum, context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Layouts.FlexAlignSelf")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Converters.FlexWrapTypeConverter")!, new(ConvertEnum, context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Layouts.FlexWrap")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Converters.FlexBasisTypeConverter")!, new(CreateLazyRegistryConverter("Microsoft.Maui.Layouts.FlexBasis"), context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Layouts.FlexBasis")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Converters.GridLengthTypeConverter")!, new(CreateLazyConverter<GridLengthConverter>(), context.Compilation.GetTypeByMetadataName("Microsoft.Maui.GridLength")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Converters.ThicknessTypeConverter")!, new(CreateLazyConverter<ThicknessConverter>(), context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Thickness")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.ColumnDefinitionCollectionTypeConverter")!, new(CreateLazyRegistryConverter("Microsoft.Maui.Controls.ColumnDefinitionCollection"), context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.ColumnDefinitionCollection")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindablePropertyConverter")!, new(CreateLazyConverter<BindablePropertyConverter>(), context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindableProperty")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.FlowDirectionConverter")!, new(CreateLazyRegistryConverter("Microsoft.Maui.FlowDirection"), context.Compilation.GetTypeByMetadataName("Microsoft.Maui.FlowDirection")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.FontSizeConverter")!, new(CreateLazyRegistryConverter("System.Double"), context.Compilation.GetTypeByMetadataName("System.Double")!) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.GridLengthTypeConverter")!, new(CreateLazyConverter<GridLengthConverter>(), context.Compilation.GetTypeByMetadataName("Microsoft.Maui.GridLength")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.ImageSourceConverter")!, new(CreateLazyRegistryConverter("Microsoft.Maui.Controls.ImageSource"), context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.ImageSource")!) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.LayoutOptionsConverter")!, new(CreateLazyRegistryConverter("Microsoft.Maui.Controls.LayoutOptions"), context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.LayoutOptions")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.ListStringTypeConverter")!, new(CreateLazyRegistryConverter("System.Collections.Generic.IList`1[System.String]"), context.Compilation.GetTypeByMetadataName("System.Collections.Generic.IList`1")!.Construct(context.Compilation.GetSpecialType(SpecialType.System_String))!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.ResourceDictionary+RDSourceTypeConverter")!, new(CreateLazyRegistryConverter("System.Uri"), context.Compilation.GetTypeByMetadataName("System.Uri")!) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.RowDefinitionCollectionTypeConverter")!, new(CreateLazyRegistryConverter("Microsoft.Maui.Controls.RowDefinitionCollection"), context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.RowDefinitionCollection")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Shapes.PointCollectionConverter")!, new(CreateLazyRegistryConverter("Microsoft.Maui.Controls.PointCollection"), context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.PointCollection")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.TypeTypeConverter")!, new(CreateLazyConverter<TypeTypeConverter>(), context.Compilation.GetTypeByMetadataName("System.Type")!, CompilesLiteral: true) },
		{ context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Compatibility.ConstraintTypeConverter")!, new(CreateLazyRegistryConverter("Microsoft.Maui.Controls.Compatibility.Constraint"), context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Compatibility.Constraint")!, CompilesLiteral: true) },
		// TODO: PathFigureCollectionConverter (used for PathGeometry and StrokeShape) is very complex, skipping for now, apart from that one all other shapes work though.
		// StrokeShapeTypeConverter, BrushTypeConverter and VisibilityConverter values are compiled by GetKnownSGTryTypeConverters when possible.
		};

	/// <summary>
	/// Converters that compile only the values they can convert exactly like the runtime type converter.
	/// Other values keep using the runtime type converter. They are not used for <c>OnIdiom</c> type inference.
	/// </summary>
	public static Dictionary<ITypeSymbol, ISGTryTypeConverter> GetKnownSGTryTypeConverters(SourceGenContext context)
	{
		if (context.knownSGTryTypeConverters is { } converters)
			return converters;

		converters = new(SymbolEqualityComparer.Default);
		Add("Microsoft.Maui.Controls.Shapes.StrokeShapeTypeConverter", new StrokeShapeLiteralConverter());
		Add("Microsoft.Maui.Controls.BrushTypeConverter", new BrushConverter());
		Add("Microsoft.Maui.Controls.VisualElement+VisibilityConverter", new VisibilityConverter());
		return context.knownSGTryTypeConverters = converters;

		void Add(string converterTypeName, ISGTryTypeConverter converter)
		{
			if (context.Compilation.GetTypeByMetadataName(converterTypeName) is { } converterType)
				converters[converterType] = converter;
		}
	}

	public static Dictionary<ITypeSymbol, IKnownMarkupValueProvider> GetKnownValueProviders(SourceGenContext context)
		=> context.knownSGValueProviders ??= new(SymbolEqualityComparer.Default)
	{
		{context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Setter")!, new SetterValueProvider()},
	};



	// These markup extensions can provide values early since the input is just a string literal
	public static Dictionary<ITypeSymbol, ProvideValueDelegate> GetKnownEarlyMarkupExtensions(SourceGenContext context)
		=> context.knownSGEarlyMarkupExtensions ??= new(SymbolEqualityComparer.Default)
	{
		{context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.NullExtension")!, KnownMarkups.ProvideValueForNullExtension},
		{context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.StaticExtension")!, KnownMarkups.ProvideValueForStaticExtension},
		{context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.DynamicResourceExtension")!, KnownMarkups.ProvideValueForDynamicResourceExtension},
		{context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.StyleSheetExtension")!, KnownMarkups.ProvideValueForStyleSheetExtension},
		{context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.TypeExtension")!, KnownMarkups.ProvideValueForTypeExtension},
		{context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.DataTemplateExtension")!, KnownMarkups.ProvideValueForDataTemplateExtension},
		{context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.RelativeSourceExtension")!, KnownMarkups.ProvideValueForRelativeSourceExtension},
	};

	// These markup extensions can only provide values late once the properties have their final values
	public static Dictionary<ITypeSymbol, ProvideValueDelegate> GetKnownLateMarkupExtensions(SourceGenContext context)
		=> context.knownSGLateMarkupExtensions ??= new(SymbolEqualityComparer.Default)
	{
		{context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.BindingExtension")!, KnownMarkups.ProvideValueForBindingExtension},
		{context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.TemplateBindingExtension")!, KnownMarkups.ProvideValueForTemplateBindingExtension},
		{context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.ReferenceExtension")!, KnownMarkups.ProvideValueForReferenceExtension},
		{context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.StaticResourceExtension")!, KnownMarkups.ProvideValueForStaticResourceExtension},
		{context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.AppThemeBindingExtension")!, KnownMarkups.ProvideValueForAppThemeBindingExtension},
	};

	public static bool TryGetPropertyName(this INode node, INode parentNode, out XmlName name)
	{
		name = default;
		if (parentNode is not ElementNode parentElement)
			return false;
		foreach (var kvp in parentElement.Properties)
		{
			if (kvp.Value != node)
				continue;
			name = kvp.Key;
			return true;
		}
		return false;
	}

	public static bool IsCollectionItem(this INode parentNode, INode node)
	{
		if (parentNode is not IListNode parentList)
			return false;
		return parentList.CollectionItems.Contains(node);
	}

	public static bool IsResourceDictionary(this ElementNode node, SourceGenContext context)
		=> context.Variables.TryGetValue(node, out var variable) && variable.Type.InheritsFrom(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.ResourceDictionary")!, context);

	/// <summary>
	/// Empty elements of a ResourceDictionary subtype (typically an x:Class dictionary) added to
	/// MergedDictionaries are created when they are merged rather than up front, so their
	/// {StaticResource} can resolve resources from the preceding merged dictionaries (#29589).
	/// </summary>
	public static bool IsDeferredMergedDictionary(this ElementNode node, INode parentNode, ITypeSymbol? type, SourceGenContext context, out ElementNode? mergeTargetNode)
	{
		mergeTargetNode = null;
		if (node.Properties.Count != 0 || node.CollectionItems.Count != 0)
			return false;

		var rdType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.ResourceDictionary")!;
		if (type is not INamedTypeSymbol namedType
			|| namedType.IsAbstract
			|| namedType.IsUnboundGenericType
			|| namedType.Equals(rdType, SymbolEqualityComparer.Default)
			|| !namedType.InheritsFrom(rdType, context)
			|| !namedType.InstanceConstructors.Any(c => c.Parameters.Length == 0 && c.DeclaredAccessibility == Accessibility.Public))
			return false;

		XmlName propertyName;
		if (parentNode is ListNode listNode)
		{
			mergeTargetNode = listNode.Parent as ElementNode;
			if (mergeTargetNode is null || !listNode.TryGetPropertyName(mergeTargetNode, out propertyName))
				return false;
		}
		else if (parentNode is ElementNode parentElement && node.TryGetPropertyName(parentNode, out propertyName))
			mergeTargetNode = parentElement;
		else
			return false;

		if (mergeTargetNode is null || propertyName.LocalName is null
			|| (propertyName.LocalName != "MergedDictionaries"
				&& !propertyName.LocalName.EndsWith(".MergedDictionaries", StringComparison.Ordinal)))
		{
			mergeTargetNode = null;
			return false;
		}
		return true;
	}

	/// <summary>
	/// Determines if a node should be treated as a lazy resource in ResourceDictionary.
	/// Lazy resources are created via factory functions for on-demand instantiation.
	/// </summary>
	/// <param name="node">The element node to check.</param>
	/// <param name="parentNode">The parent node.</param>
	/// <param name="context">The source generation context.</param>
	/// <param name="preserveLegacyKey">Whether a hot addition can use the cold-load factory key.</param>
	/// <param name="includeEagerVariants">Whether to include resources that a previous edit could have made lazy.</param>
	/// <returns>True if the node should be a lazy resource; false otherwise.</returns>
	public static bool IsLazyResource(this ElementNode node, INode parentNode, SourceGenContext context, bool preserveLegacyKey = false, bool includeEagerVariants = false)
	{
		// Feature flag must be enabled
		if (!context.ProjectItem.LazyRD)
			return false;

		// If we're in a nested context (inside a lambda body), don't treat as lazy
		// Nested resources should be created eagerly within their parent lambda
		if (context.ParentContext != null)
			return false;

		if (!IsInResourceDictionaryContext(node, parentNode, context))
			return false;

		// Check if node has x:Key or is an implicit style (Style without x:Key)
		bool hasKey = node.Properties.ContainsKey(XmlName.xKey);
		bool isImplicitStyle = !hasKey && node.XmlType.Name == "Style";

		// Styles with Class attribute need special handling - can't be lazy
		// The Add method processes the Class property to add to class styles list
		if (!includeEagerVariants && node.XmlType.Name == "Style" && node.Properties.ContainsKey(new XmlName("", "Class")))
			return false;

		// Must have x:Key OR be an implicit style to be considered lazy
		if (!hasKey && !isImplicitStyle)
			return false;

		// Items with x:Name need a variable for field assignment - can't be lazy
		if (!includeEagerVariants && node.Properties.ContainsKey(XmlName.xName))
			return false;

		// A runtime-valued TargetType must be evaluated before its implicit resource key is known.
		if (!includeEagerVariants && isImplicitStyle && SetPropertyHelpers.GetStyleTargetType(node, context, reportDiagnostics: false) is null)
		{
			var hasLegacyKey = SetPropertyHelpers.GetLegacyLazyStyleTargetType(node, context) is not null;
			var shared = SetPropertyHelpers.IsSharedResource(node);
			// Hot additions without a preserved key probe for the actual key. Keep
			// x:Shared=False deferred even if a cold load must initialize it eagerly.
			if ((shared || (context.ProjectItem.TrimmableStyles && !context.UseLocalResourceFactories))
				&& (!hasLegacyKey || (context.UseLocalResourceFactories && !preserveLegacyKey)))
				return false;
		}

		// ResourceDictionary elements themselves are containers, not resources
		if (node.XmlType.Name == "ResourceDictionary")
			return false;

		// Type must be resolvable to determine if it's a value type
		// If we can't resolve the type, err on the side of caution and don't treat as lazy
		if (!node.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var typeSymbol) || typeSymbol == null)
			return false;

		// Value types should not be lazy (no benefit - value types are copied anyway)
		if (typeSymbol.IsValueType)
			return false;

		// Strings should not be lazy - they often require TypeConverter processing
		// when used with properties like RowDefinitions/ColumnDefinitions
		if (typeSymbol.SpecialType == SpecialType.System_String)
			return false;

		return true;
	}

	/// <summary>
	/// Checks if a node is in a ResourceDictionary context.
	/// A resource is only lazy if it's:
	/// 1. Direct child of X.Resources property element
	/// 2. In a ListNode under X.Resources
	/// 3. Direct child of ResourceDictionary element
	/// 4. In a ListNode inside ResourceDictionary
	/// </summary>
	static bool IsInResourceDictionaryContext(ElementNode node, INode parentNode, SourceGenContext context)
	{
		// Case 1 & 3: Direct child of .Resources property or ResourceDictionary
		if (parentNode is ElementNode parentElement)
		{
			// Check if parent is a ResourceDictionary
			if (parentElement.XmlType.Name == "ResourceDictionary")
				return true;

			// Check if parent has us in a .Resources property
			foreach (var prop in parentElement.Properties)
			{
				if (prop.Value == node && prop.Key.LocalName == "Resources")
					return true;
			}
		}

		// Case 2 & 4: In a ListNode that is under .Resources or ResourceDictionary
		if (parentNode is ListNode listNode)
		{
			var grandParent = listNode.Parent;
			if (grandParent is ElementNode grandParentElement)
			{
				// ListNode is direct child of ResourceDictionary
				if (grandParentElement.XmlType.Name == "ResourceDictionary")
					return true;

				// ListNode is under a .Resources property
				foreach (var prop in grandParentElement.Properties)
				{
					if (prop.Value == listNode && prop.Key.LocalName == "Resources")
						return true;
				}
			}
		}

		return false;
	}

	public static bool IsStyle(this ElementNode node, SourceGenContext context)
	{
		if (!node.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var type) || type is null)
			return false;
		var styleType = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Style");
		return styleType != null && type.InheritsFrom(styleType, context);
	}

	public static bool CanConvertTo(this ValueNode valueNode, IFieldSymbol bpFieldSymbol, SourceGenContext context, out ITypeSymbol? converter)
	{
		var typeandconverter = bpFieldSymbol.GetBPTypeAndConverter(context);
		converter = typeandconverter?.converter;
		if (typeandconverter == null)
			return false;
		return valueNode.CanConvertTo(typeandconverter.Value.type, typeandconverter.Value.converter, context);
	}
	public static bool CanConvertTo(this ValueNode valueNode, IFieldSymbol bpFieldSymbol, SourceGenContext context)
		=> CanConvertTo(valueNode, bpFieldSymbol, context, out _);

	public static bool CanConvertTo(this ValueNode valueNode, IPropertySymbol property, SourceGenContext context, out ITypeSymbol? converter)
	{
		List<AttributeData> attributes = [
			.. property.GetAttributes().ToList(),
			.. property.Type.GetAttributes()
		];

		converter = attributes.FirstOrDefault(ad => ad.AttributeClass?.ToString() == "System.ComponentModel.TypeConverterAttribute")?.ConstructorArguments[0].Value as ITypeSymbol;
		return valueNode.CanConvertTo(property.Type, converter, context);
	}

	public static bool CanConvertTo(this ValueNode valueNode, IPropertySymbol property, SourceGenContext context)
			=> CanConvertTo(valueNode, property, context, out _);

	public static bool CanConvertTo(this ValueNode valueNode, ITypeSymbol toType, SourceGenContext context)
	{
		var typeConverter = toType.GetAttributes().FirstOrDefault(ad => ad.AttributeClass?.ToFQDisplayString() == "global::System.ComponentModel.TypeConverterAttribute")?.ConstructorArguments[0].Value as ITypeSymbol;
		return CanConvertTo(valueNode, toType, typeConverter, context);
	}

	public static bool CanConvertTo(this ValueNode valueNode, ITypeSymbol toType, ITypeSymbol? converter, SourceGenContext context)
	{
		// C# expressions can be assigned to any type - trust the user's code
		if (valueNode.Value is Expression)
			return true;

		var stringValue = (string)valueNode.Value;

		//if there's a typeconverter, assume we can convert
		if (converter is not null && stringValue is not null)
			return true;

		if (toType.Equals(context.Compilation.GetTypeByMetadataName("System.Type"), SymbolEqualityComparer.Default))
			return true;

		if (toType.NullableAnnotation == NullableAnnotation.Annotated
			&& toType.SpecialType == SpecialType.None
			&& ((INamedTypeSymbol)toType).TypeArguments.Length == 1)
		{
			toType = ((INamedTypeSymbol)toType).TypeArguments[0];
		}

		if (toType.TypeKind == TypeKind.Enum)
			return true;

		//assignable from a string
		if (toType.SpecialType == SpecialType.System_Char)
			return true;
		if (toType.SpecialType == SpecialType.System_SByte)
			return true;
		if (toType.SpecialType == SpecialType.System_Int16)
			return true;
		if (toType.SpecialType == SpecialType.System_Int32)
			return true;
		if (toType.SpecialType == SpecialType.System_Int64)
			return true;
		if (toType.SpecialType == SpecialType.System_Byte)
			return true;
		if (toType.SpecialType == SpecialType.System_UInt16)
			return true;
		if (toType.SpecialType == SpecialType.System_UInt32)
			return true;
		if (toType.SpecialType == SpecialType.System_UInt64)
			return true;
		if (toType.SpecialType == SpecialType.System_Single)
			return true;
		if (toType.SpecialType == SpecialType.System_Double)
			return true;
		if (toType.SpecialType == SpecialType.System_Boolean)
			return true;
		if (toType.SpecialType == SpecialType.System_DateTime)
			return true;
		if (toType.SpecialType == SpecialType.System_Object)
			return true;
		if (toType.SpecialType == SpecialType.System_String)
			return true;
		if (toType.SpecialType == SpecialType.System_Decimal)
			return true;
		if (context.Compilation.HasImplicitConversion(context.Compilation.GetTypeByMetadataName("System.String")!, toType))
			return true;
		if (toType.Equals(context.Compilation.GetTypeByMetadataName("System.TimeSpan")!, SymbolEqualityComparer.Default))
			return true;
		return false;
	}

	public static string ConvertTo(this ValueNode valueNode, IFieldSymbol bpFieldSymbol, IndentedTextWriter writer, SourceGenContext context, ILocalValue? parentVar = null)
	{
		var typeandconverter = bpFieldSymbol.GetBPTypeAndConverter(context);
		if (typeandconverter == null)
			return string.Empty;
		return valueNode.ConvertTo(typeandconverter.Value.type, typeandconverter.Value.converter, writer, context, parentVar);
	}

	public static string ConvertTo(this ValueNode valueNode, IPropertySymbol property, IndentedTextWriter writer, SourceGenContext context, ILocalValue? parentVar = null)
	{
		List<AttributeData> attributes = [
			.. property.GetAttributes().ToList(),
			.. property.Type.GetAttributes()
		];

		var typeConverter = attributes.FirstOrDefault(ad => ad.AttributeClass?.ToString() == "System.ComponentModel.TypeConverterAttribute")?.ConstructorArguments[0].Value as ITypeSymbol;
		return valueNode.ConvertTo(property.Type, typeConverter, writer, context, parentVar);
	}

	public static string ConvertTo(this ValueNode valueNode, ITypeSymbol toType, IndentedTextWriter writer, SourceGenContext context, ILocalValue? parentVar = null)
		=> valueNode.ConvertTo(toType, GetTypeConverter(toType), writer, context, parentVar);

	internal static ITypeSymbol? GetTypeConverter(ITypeSymbol type)
		=> type.GetAttributes().FirstOrDefault(ad => ad.AttributeClass?.ToString() == "System.ComponentModel.TypeConverterAttribute")?.ConstructorArguments[0].Value as ITypeSymbol;

	internal static bool CanCompileLiteral(string literal, ITypeSymbol toType, ITypeSymbol? typeConverter, SourceGenContext context)
	{
		if (typeConverter is not null)
		{
			// Some registered converters still emit runtime lookups or other context-dependent code.
			if (GetKnownSGTypeConverters(context).TryGetValue(typeConverter, out var knownConverter))
				return knownConverter.CompilesLiteral;

			return GetKnownSGTryTypeConverters(context).TryGetValue(typeConverter, out var tryConverter)
				&& tryConverter.TryConvert(literal, toType, context, out _);
		}

		if (toType is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullableType)
			toType = nullableType.TypeArguments[0];

		return toType.TypeKind == TypeKind.Enum
			|| toType.SpecialType is SpecialType.System_String or SpecialType.System_Object
				or SpecialType.System_Boolean or SpecialType.System_Char
				or SpecialType.System_SByte or SpecialType.System_Byte or SpecialType.System_Int16 or SpecialType.System_UInt16
				or SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64
				or SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Decimal or SpecialType.System_DateTime
			|| toType.Equals(context.Compilation.GetTypeByMetadataName("System.TimeSpan"), SymbolEqualityComparer.Default)
			|| toType.Equals(context.Compilation.GetTypeByMetadataName("System.Type"), SymbolEqualityComparer.Default);
	}

	public static string ConvertTo(this ValueNode valueNode, ITypeSymbol toType, ITypeSymbol? typeConverter, IndentedTextWriter writer, SourceGenContext context, ILocalValue? parentVar = null, INode? serviceProviderNode = null)
	{
		// C# expressions are emitted directly without conversion, but need quote transformation
		if (valueNode.Value is Expression expression)
		{
			// Transform quotes with semantic context - char literals stay as char only if target expects char
			return CSharpExpressionHelpers.TransformQuotesWithSemantics(
				expression.Code, context.Compilation, context.RootType);
		}

		var valueString = valueNode.Value as string ?? string.Empty;

		if (typeConverter is not null && GetKnownSGTypeConverters(context).TryGetValue(typeConverter, out var converterAndReturnType))
		{
			var returntype = converterAndReturnType.ReturnType;
			if (!context.Compilation.HasImplicitConversion(returntype, toType))
				//this could be left to the compiler to figure, but I've yet to find a way to test the compiler...
				//FIXME: better error message
				context.ReportDiagnostic(Diagnostic.Create(Descriptors.MemberResolution, LocationCreate(context.ProjectItem.RelativePath!, (IXmlLineInfo)valueNode, valueString), $"Cannot convert {returntype} to {toType}"));
			return converterAndReturnType.Convert(valueString, valueNode, toType, writer, context, parentVar);
		}

		if (typeConverter is not null
			&& GetKnownSGTryTypeConverters(context).TryGetValue(typeConverter, out var tryConverter)
			&& tryConverter.TryConvert(valueString, toType, context, out var convertedValue))
			return convertedValue;

		if (typeConverter is not null)
			return serviceProviderNode is not null
				? serviceProviderNode.ConvertWithConverter(SymbolDisplay.FormatLiteral(valueString, true), typeConverter, toType, writer, context)
				: valueNode.ConvertWithConverter(typeConverter, toType, writer, context, parentVar);

		if (toType.Equals(context.Compilation.GetTypeByMetadataName("System.Type"), SymbolEqualityComparer.Default))
			return typeTypeConverter(valueString, valueNode, toType, writer, context, parentVar);

		return ValueForLanguagePrimitive(valueString, toType, context, valueNode);
	}

	public static string ValueForLanguagePrimitive(string valueString, ITypeSymbol toType, SourceGenContext context, IXmlLineInfo lineInfo)
	{
		void reportDiagnostic()
			=> context.ReportConversionFailed(lineInfo, valueString, toType, Descriptors.ConversionFailed);

		if (toType.NullableAnnotation == NullableAnnotation.Annotated
			&& toType.SpecialType == SpecialType.None
			&& ((INamedTypeSymbol)toType).TypeArguments.Length == 1)
		{
			toType = ((INamedTypeSymbol)toType).TypeArguments[0];
		}

		if (toType.SpecialType == SpecialType.System_SByte)
		{
			if (string.IsNullOrEmpty(valueString))
				return "default";
			if (sbyte.TryParse(valueString, NumberStyles.Number, CultureInfo.InvariantCulture, out var sbyteValue))
				return $"(sbyte){SymbolDisplay.FormatPrimitive(sbyteValue, true, false)}";
			else
				reportDiagnostic();
		}
		if (toType.SpecialType == SpecialType.System_Byte)
		{
			if (string.IsNullOrEmpty(valueString))
				return "default";
			if (byte.TryParse(valueString, NumberStyles.Number, CultureInfo.InvariantCulture, out var byteValue))
				return $"(byte){SymbolDisplay.FormatPrimitive(byteValue, true, false)}";
			else
				reportDiagnostic();
		}
		if (toType.SpecialType == SpecialType.System_Int16)
		{
			if (string.IsNullOrEmpty(valueString))
				return "default";
			if (short.TryParse(valueString, NumberStyles.Number, CultureInfo.InvariantCulture, out var shortValue))
				return $"(short){SymbolDisplay.FormatPrimitive(shortValue, true, false)}";
			else
				reportDiagnostic();
		}
		if (toType.SpecialType == SpecialType.System_UInt16)
		{
			if (string.IsNullOrEmpty(valueString))
				return "default";
			if (ushort.TryParse(valueString, NumberStyles.Number, CultureInfo.InvariantCulture, out var ushortValue))
				return $"(ushort){SymbolDisplay.FormatPrimitive(ushortValue, true, false)}";
			else
				reportDiagnostic();
		}
		if (toType.SpecialType == SpecialType.System_Int32)
		{
			if (string.IsNullOrEmpty(valueString))
				return "default";
			if (int.TryParse(valueString, NumberStyles.Number, CultureInfo.InvariantCulture, out var intValue))
				return SymbolDisplay.FormatPrimitive(intValue, true, false)!;
			else
				reportDiagnostic();
		}
		if (toType.SpecialType == SpecialType.System_UInt32)
		{
			if (string.IsNullOrEmpty(valueString))
				return "default";
			if (uint.TryParse(valueString, NumberStyles.Number, CultureInfo.InvariantCulture, out var uintValue))
				return $"{SymbolDisplay.FormatPrimitive(uintValue, true, false)}U";
			else
				reportDiagnostic();
		}
		if (toType.SpecialType == SpecialType.System_Int64)
		{
			if (string.IsNullOrEmpty(valueString))
				return "default";
			if (long.TryParse(valueString, NumberStyles.Number, CultureInfo.InvariantCulture, out var longValue))
				return $"{SymbolDisplay.FormatPrimitive(longValue, true, false)}L";
			else
				reportDiagnostic();
		}
		if (toType.SpecialType == SpecialType.System_UInt64)
		{
			if (string.IsNullOrEmpty(valueString))
				return "default";
			if (ulong.TryParse(valueString, NumberStyles.Number, CultureInfo.InvariantCulture, out var ulongValue))
				return $"{SymbolDisplay.FormatPrimitive(ulongValue, true, false)}UL";
			else
				reportDiagnostic();
		}
		if (toType.SpecialType == SpecialType.System_Single)
		{
			if (string.IsNullOrEmpty(valueString))
				return "default";
			if (float.TryParse(valueString, NumberStyles.Number, CultureInfo.InvariantCulture, out var floatValue))
			{
				// Handle special values that don't need a suffix
				if (float.IsNaN(floatValue))
					return "float.NaN";
				if (float.IsPositiveInfinity(floatValue))
					return "float.PositiveInfinity";
				if (float.IsNegativeInfinity(floatValue))
					return "float.NegativeInfinity";
				// Regular values need the F suffix
				return $"{SymbolDisplay.FormatPrimitive(floatValue, true, false)}F";
			}
			else
				reportDiagnostic();
		}
		if (toType.SpecialType == SpecialType.System_Double)
		{
			if (string.IsNullOrEmpty(valueString))
				return "default";
			if (double.TryParse(valueString, NumberStyles.Number, CultureInfo.InvariantCulture, out var doubleValue))
			{
				// Handle special values that don't need a suffix
				if (double.IsNaN(doubleValue))
					return "double.NaN";
				if (double.IsPositiveInfinity(doubleValue))
					return "double.PositiveInfinity";
				if (double.IsNegativeInfinity(doubleValue))
					return "double.NegativeInfinity";
				// Regular values need the D suffix
				return $"{SymbolDisplay.FormatPrimitive(doubleValue, true, false)}D";
			}
			else
				reportDiagnostic();
		}
		if (toType.SpecialType == SpecialType.System_Boolean)
		{
			if (string.IsNullOrEmpty(valueString))
				return "default";
			if (bool.TryParse(valueString, out var boolValue))
				return SymbolDisplay.FormatPrimitive(boolValue, true, false)!;
			else
				reportDiagnostic();
		}
		if (toType.SpecialType == SpecialType.System_Char)
		{
			if (string.IsNullOrEmpty(valueString))
				return "default";
			if (char.TryParse(valueString, out var charValue))
				return SymbolDisplay.FormatPrimitive(charValue, true, false)!;
			else
				reportDiagnostic();
		}
		if (toType.SpecialType == SpecialType.System_String && valueString.StartsWith("{}", StringComparison.Ordinal))
			return SymbolDisplay.FormatLiteral(valueString.Substring(2), true);
		if (toType.SpecialType == SpecialType.System_String)
			return SymbolDisplay.FormatLiteral(valueString, true);
		if (toType.SpecialType == SpecialType.System_DateTime)
		{
			if (string.IsNullOrEmpty(valueString))
				return "default";
			if (DateTime.TryParse(valueString, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateTimeValue))
				return $"new global::System.DateTime({dateTimeValue.Ticks})";
			else
				reportDiagnostic();
		}
		if (toType.SpecialType == SpecialType.System_Decimal)
		{
			if (string.IsNullOrEmpty(valueString))
				return "default";
			if (decimal.TryParse(valueString, NumberStyles.Number, CultureInfo.InvariantCulture, out var decimalValue))
				return $"{SymbolDisplay.FormatPrimitive(decimalValue, true, false)}M";
			else
				reportDiagnostic();
		}
		if (toType.TypeKind == TypeKind.Enum)
		{
			if (string.IsNullOrEmpty(valueString))
				return "default";
			return string.Join(" | ", valueString.Split([','], StringSplitOptions.RemoveEmptyEntries).Select(v => $"{toType.ToFQDisplayString()}.{v.Trim()}"));
		}

		if (toType.Equals(context.Compilation.GetTypeByMetadataName("System.TimeSpan")!, SymbolEqualityComparer.Default))
		{
			if (string.IsNullOrEmpty(valueString))
				return "default";
			if (TimeSpan.TryParse(valueString, CultureInfo.InvariantCulture, out var timeSpanValue))
				return $"new global::System.TimeSpan({timeSpanValue.Ticks})";
			else
				reportDiagnostic();
		}
		if (toType.Equals(context.Compilation.GetTypeByMetadataName("System.Uri")!, SymbolEqualityComparer.Default))
			return $"new global::System.Uri(@\"{valueString}\", global::System.UriKind.RelativeOrAbsolute)";

		//default
		return SymbolDisplay.FormatLiteral(valueString, true);
	}

	public static string ConvertWithConverter(this ValueNode valueNode, ITypeSymbol typeConverter, ITypeSymbol targetType, IndentedTextWriter writer, SourceGenContext context, ILocalValue? parentVar = null)
	{
		var valueString = valueNode.Value as string ?? string.Empty;
		return valueNode.ConvertWithConverter(SymbolDisplay.FormatLiteral(valueString, true), typeConverter, targetType, writer, context);
	}

	public static string ConvertWithConverter(this INode node, string valueExpression, ITypeSymbol typeConverter, ITypeSymbol targetType, IndentedTextWriter writer, SourceGenContext context)
	{
		//TODO check if there's a SourceGen version of the converter
		if (typeConverter.Implements(context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.IExtendedTypeConverter")!))
		{

			var (acceptEmptyServiceProvider, requiredServices) = typeConverter.GetServiceProviderAttributes(context);
			if (!acceptEmptyServiceProvider)
			{
				var serviceProvider = node.GetOrCreateServiceProvider(writer, context, requiredServices);
				if (targetType.IsReferenceType || targetType.NullableAnnotation == NullableAnnotation.Annotated)
					return $"((global::Microsoft.Maui.Controls.IExtendedTypeConverter)new {typeConverter.ToFQDisplayString()}()).ConvertFromInvariantString({valueExpression}, {serviceProvider.ValueAccessor}) as {targetType.ToFQDisplayString()}";
				else
					return $"({targetType.ToFQDisplayString()})((global::Microsoft.Maui.Controls.IExtendedTypeConverter)new {typeConverter.ToFQDisplayString()}()).ConvertFromInvariantString({valueExpression}, {serviceProvider.ValueAccessor})!";
			}
			else //should never happen. there's no point to implement IExtendedTypeConverter AND accept empty service provider
				return $"((global::Microsoft.Maui.Controls.IExtendedTypeConverter)new {typeConverter.ToFQDisplayString()}()).ConvertFromInvariantString({valueExpression}, null) as {targetType.ToFQDisplayString()}";
		}
		//TypeConverter returns an object, so we need to cast it to the target type
		if (targetType.IsReferenceType || targetType.NullableAnnotation == NullableAnnotation.Annotated)
			return $"((global::System.ComponentModel.TypeConverter)new {typeConverter.ToFQDisplayString()}()).ConvertFromInvariantString({valueExpression}) as {targetType.ToFQDisplayString()}";
		else
			return $"({targetType.ToFQDisplayString()})new {typeConverter.ToFQDisplayString()}().ConvertFromInvariantString({valueExpression})!";
	}

	public static bool IsValueProvider(this INode node, SourceGenContext context,
			out ITypeSymbol returnType,
			out ITypeSymbol? iface,
			out bool acceptEmptyServiceProvider,
			out ImmutableArray<ITypeSymbol>? requiredServices)
	{
		returnType = context.Compilation.ObjectType;

		iface = null;
		acceptEmptyServiceProvider = false;
		requiredServices = null;

		if (!context.Variables.TryGetValue(node, out var variable))
			return false;

		return variable.Type.IsValueProvider(context, out returnType, out iface, out acceptEmptyServiceProvider, out requiredServices);
	}


	public static void ProvideValue(this ElementNode node, IndentedTextWriter writer, SourceGenContext context, ITypeSymbol returnType, ITypeSymbol valueProviderFace, bool acceptEmptyServiceProvider, ImmutableArray<ITypeSymbol>? requiredServices)
	{
		var valueProviderVariable = context.Variables[node];
		var variableName = NamingHelpers.CreateUniqueVariableName(context, returnType);

		//if it require a serviceprovider, create one
		if (!acceptEmptyServiceProvider)
		{
			var serviceProviderVar = node.GetOrCreateServiceProvider(writer, context, requiredServices);
			writer.WriteLine($"var {variableName} = ({returnType.ToFQDisplayString()})(({valueProviderFace.ToFQDisplayString()}){valueProviderVariable.ValueAccessor}).ProvideValue({serviceProviderVar.ValueAccessor});");
			context.Variables[node] = new LocalVariable(returnType, variableName);
			node.RegisterSourceInfo(context, context.Writer, update: false);
		}
		else
		{
			writer.WriteLine($"var {variableName} = ({returnType.ToFQDisplayString()})(({valueProviderFace.ToFQDisplayString()}){valueProviderVariable.ValueAccessor}).ProvideValue(null);");
			context.Variables[node] = new LocalVariable(returnType, variableName);
			node.RegisterSourceInfo(context, context.Writer, update: false);
		}
	}

	public static bool TryProvideValue(this ElementNode node, IndentedTextWriter writer, SourceGenContext context)
		=> TryProvideValue(node, writer, context, null);

	public static bool TryProvideValue(this ElementNode node, IndentedTextWriter writer, SourceGenContext context, GetNodeValueDelegate? getNodeValue)
	{
		if (node.IsOnPlatformDefaultValue)
			return false;

		if (!context.Variables.TryGetValue(node, out var variable))
			return false;

		if (variable.Type is null)
			return false;

		if (GetKnownLateMarkupExtensions(context).TryGetValue(variable.Type, out var provideValue)
			&& provideValue.Invoke(node, writer, context, getNodeValue, out var returnType0, out var value))
		{
			var variableName = NamingHelpers.CreateUniqueVariableName(context, returnType0 ?? context.Compilation.ObjectType);
			context.Writer.WriteLine($"var {variableName} = {value};");
			context.Variables[node] = new LocalVariable(returnType0 ?? context.Compilation.ObjectType, variableName);
			node.RegisterSourceInfo(context, context.Writer, update: false);

			return true;
		}

		if (GetKnownValueProviders(context).TryGetValue(variable.Type, out var valueProvider)
			&& valueProvider.TryProvideValue(node, writer, context, getNodeValue, out returnType0, out value))
		{
			// Check for "skip this node" sentinel: returnType is null and value is empty
			// This happens when a Setter has no value (e.g., OnPlatform with no matching platform)
			if (returnType0 is null && string.IsNullOrEmpty(value))
			{
				// Remove from Variables so it won't be added to any collection
				context.Variables.Remove(node);
				return true;
			}

			var variableName = NamingHelpers.CreateUniqueVariableName(context, returnType0 ?? context.Compilation.ObjectType);
			context.Writer.WriteLine($"var {variableName} = {value};");
			context.Variables[node] = new LocalVariable(returnType0 ?? context.Compilation.ObjectType, variableName);
			node.RegisterSourceInfo(context, context.Writer, update: false);

			return true;
		}

		if (!node.IsValueProvider(context, out var returnType, out var iface, out var acceptEmptyServiceProvider, out var requiredServices))
			return false;

		node.ProvideValue(context.Writer, context, returnType, iface!, acceptEmptyServiceProvider, requiredServices);
		return true;
	}

	internal const string SourceInfoUriFieldName = "__xamlSourceInfoUri";

	public static void RegisterSourceInfo(this INode node, SourceGenContext context, IndentedTextWriter writer, bool update = true)
	{
		if (context.Variables.TryGetValue(node, out var variable))
			node.RegisterSourceInfo(writer, context.ProjectItem, context.Compilation.Assembly.Name, variable.ValueAccessor, update);
	}

	public static void RegisterSourceInfo(this INode node, IndentedTextWriter writer, ProjectItem? projectItem, string assembly, string valueAccessor, bool update = true)
	{
		if (projectItem?.EnableDiagnostics != true)
			return;

		if (!context.Variables.TryGetValue(node, out var variable))
			return;

		if (variable.Type?.IsValueType == true)
			return;

		var assembly = context.Compilation.Assembly.Name;
		var filePath = context.ProjectItem.RelativePath;
		var lineInfo = node as IXmlLineInfo;

		if (!update)
		{
			writer.WriteLine($"if (global::Microsoft.Maui.VisualDiagnostics.GetSourceInfo({valueAccessor}!) == null)");
			writer.Indent++;
		}
		// on other inflators, we do not replace path separator, so keep the bug for compat
		// filePath = new UriBuilder() { Path = filePath }.Path; // ensure the file use the right separator
		// The Uri is shared by every object of this XAML file (and every instance of the page).
		writer.WriteLine($"global::Microsoft.Maui.VisualDiagnostics.RegisterSourceInfo({variable.ValueAccessor}!, {SourceInfoUriFieldName} ??= new global::System.Uri(@\"{filePath};assembly={assembly}\", global::System.UriKind.Relative), {lineInfo?.LineNumber ?? -1}, {lineInfo?.LinePosition ?? -1});");
		if (!update)
			writer.Indent--;
	}

	/// <summary>
	/// The C# expression for the <see cref="Uri"/> passed to <c>VisualDiagnostics.RegisterSourceInfo</c>.
	/// Shared by <c>InitializeComponent()</c> and <c>UpdateComponent()</c> so both report the same URI.
	/// </summary>
	public static string GetSourceInfoUriExpression(string? relativePath, string assemblyName)
		=> $"new global::System.Uri(@\"{relativePath};assembly={assemblyName}\", global::System.UriKind.Relative)";

	public static (IFieldSymbol?, IPropertySymbol?) GetFieldOrBP(ITypeSymbol owner, XmlName name, SourceGenContext context)
	{
		var localName = name.LocalName;
		var bpFieldSymbol = !string.IsNullOrEmpty(localName) ? owner.GetBindableProperty(name.NamespaceURI, ref localName, out _, context, null) : null;
		if (bpFieldSymbol != null && !context.Compilation.IsSymbolAccessibleWithin(bpFieldSymbol, context.RootType))
			bpFieldSymbol = null;
		var property = owner.GetAllProperties(name.LocalName, context).FirstOrDefault();
		if (property != null && !context.Compilation.IsSymbolAccessibleWithin(property, context.RootType))
			property = null;
		return (bpFieldSymbol, property);
	}

	/// <summary>
	/// Gets the TargetType symbol from a parent node (Style, Trigger, DataTrigger, MultiTrigger).
	/// Used to resolve bindable properties when only the property name is specified.
	/// </summary>
	public static ITypeSymbol? GetTargetTypeSymbol(INode node, SourceGenContext context)
	{
		if (node is not ElementNode elementNode
			|| !elementNode.Properties.TryGetValue("TargetType", out var ttnode))
		{
			return null;
		}

		//it's either a value
		if (ttnode is ValueNode { Value: string tt } targetTypeNode)
			return XmlTypeExtensions.GetTypeSymbol(tt, context, targetTypeNode);
		//or a x:Type that we parsed earlier
		if (ttnode != null && context.Types.TryGetValue(ttnode, out var typeSymbol))
			return typeSymbol;
		//FIXME: report diagnostic on missing TargetType
		return null;
	}

	public static IFieldSymbol? GetBindableProperty(this ValueNode node, SourceGenContext context)
	{
		var parts = ((string)node.Value).Split('.');
		if (parts.Length == 1)
		{
			ITypeSymbol? typeSymbol = null;
			var parent = node.Parent?.Parent as ElementNode ?? (node.Parent?.Parent as IListNode)?.Parent as ElementNode;
			if ((node.Parent as ElementNode)!.XmlType!.IsOfAnyType("Setter", "PropertyCondition"))
			{
				if (parent!.XmlType.IsOfAnyType("Trigger", "DataTrigger", "MultiTrigger", "Style"))
					typeSymbol = GetTargetTypeSymbol(parent, context);
				else if (parent.XmlType.IsOfAnyType("VisualState"))
					typeSymbol = FindTypeSymbolForVisualState(parent, context, node);
			}
			else if ((node.Parent as ElementNode)!.XmlType!.IsOfAnyType("Trigger"))
				typeSymbol = GetTargetTypeSymbol(node.Parent!, context);

			var propertyName = parts[0];
			return typeSymbol?.GetBindableProperty("", ref propertyName, out _, context, node);
		}
		else if (parts.Length == 2)
		{
			var typeSymbol = XmlTypeExtensions.GetTypeSymbol(parts[0], context, node);
			string propertyName = parts[1];
			return typeSymbol?.GetBindableProperty("", ref propertyName, out _, context, node);
		}
		else
		{
			return null;
		}
	}

	static ITypeSymbol? FindTypeSymbolForVisualState(ElementNode parent, SourceGenContext context, IXmlLineInfo lineInfo)
	{
		//1. parent is VisualState, don't check that

		//2. check that the VS is in a VSG
		if (!(parent.Parent is ElementNode target) || !target.XmlType.IsOfAnyType("VisualStateGroup"))
			throw new Exception($"Expected VisualStateGroup but found {parent.Parent}");

		//3. if the VSG is in a VSGL, skip that as it could be implicit
		if (target.Parent is ListNode
			|| (target.Parent as ElementNode)!.XmlType!.IsOfAnyType("VisualStateGroupList"))
			target = (ElementNode)target.Parent.Parent;
		else
			target = (ElementNode)target.Parent;

		XmlType? typeName = null;
		//4. target is now a Setter in a Style, or a VE
		if (target.XmlType.IsOfAnyType("Setter"))
		{
			var targetType = ((target?.Parent as ElementNode)?.Properties[new XmlName("", "TargetType")] as ValueNode)?.Value as string;
			typeName = TypeArgumentsParser.ParseSingle(targetType, parent.NamespaceResolver, lineInfo);
		}
		else
			typeName = target.XmlType;

		return typeName!.GetTypeSymbol(context, lineInfo);
	}

	public static bool RepresentsType(this INode node, string namespaceUri, string name)
		=> node is ElementNode elementNode && elementNode.XmlType.RepresentsType(namespaceUri, name);
}
