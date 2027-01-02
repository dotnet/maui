using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls.SourceGen;

/// <summary>
/// Placeholder for a <c>{Binding}</c> or <c>{TemplateBinding}</c> markup extension that is never instantiated.
/// Its properties are read directly from the XAML node when the binding is provided, so no assignments may be
/// emitted against <see cref="ValueAccessor"/>; the name is only used to derive unique helper method names.
/// </summary>
record InlinedBindingExtensionValue(ITypeSymbol Type, string Name, bool IsTemplateBinding) : ILocalValue
{
	public string ValueAccessor => Name;
}

static class BindingExtensionInlining
{
	static readonly string[] BindingProperties =
	[
		"Path", "Mode", "Converter", "ConverterParameter", "ConverterCulture", "StringFormat",
		"Source", "UpdateSourceEventName", "FallbackValue", "TargetNullValue",
	];

	static readonly string[] TemplateBindingProperties =
	[
		"Path", "Mode", "Converter", "ConverterParameter", "StringFormat",
	];

	static readonly string[] KnownChildMarkupExtensions =
	[
		"Microsoft.Maui.Controls.Xaml.StaticResourceExtension",
		"Microsoft.Maui.Controls.Xaml.ReferenceExtension",
		"Microsoft.Maui.Controls.Xaml.StaticExtension",
		"Microsoft.Maui.Controls.Xaml.NullExtension",
		"Microsoft.Maui.Controls.Xaml.TypeExtension",
		"Microsoft.Maui.Controls.Xaml.RelativeSourceExtension",
	];

	/// <summary>
	/// Returns true when the binding extension does not need to exist at runtime: every property is a known
	/// binding property whose value is a literal, a plain object, or a markup extension that doesn't observe the
	/// extension as its target. Anything else keeps the extension instance.
	/// </summary>
	public static bool CanInline(ElementNode node, ITypeSymbol type, SourceGenContext context)
	{
		if (!context.InlineBindingExtensions)
			return false;

		bool isTemplateBinding;
		var typeName = type.ToFQDisplayString();
		if (typeName == "global::Microsoft.Maui.Controls.Xaml.BindingExtension")
			isTemplateBinding = false;
		else if (typeName == "global::Microsoft.Maui.Controls.Xaml.TemplateBindingExtension")
			isTemplateBinding = true;
		else
			return false;

		var allowedProperties = isTemplateBinding ? TemplateBindingProperties : BindingProperties;
		foreach (var property in node.Properties)
		{
			if (property.Key == XmlName.xDataType)
				continue;
			if (!IsBindingPropertyNamespace(property.Key, node) || !allowedProperties.Contains(property.Key.LocalName))
				return false;
			if (!CanInlineValue(property.Key.LocalName, property.Value, context))
				return false;
		}

		if (node.CollectionItems.Count > 1)
			return false;
		if (node.CollectionItems.Count == 1
			&& (node.CollectionItems[0] is not ValueNode { Value: not Expression } || TryGetProperty(node, "Path", out _)))
			return false;

		return true;
	}

	static bool IsBindingPropertyNamespace(XmlName name, ElementNode node)
		=> string.IsNullOrEmpty(name.NamespaceURI)
			|| name.NamespaceURI == XamlParser.MauiUri
			|| name.NamespaceURI == node.NamespaceURI;

	static bool CanInlineValue(string propertyName, INode value, SourceGenContext context)
	{
		// Runtime C# expressions must keep their original property assignment order.
		if (value is ValueNode literal)
			return literal.Value is not Expression and not ParentContextSource && propertyName != "Converter";

		if (value is not ElementNode element)
			return false;

		if (!element.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var elementType)
			|| elementType is null)
			return false;

		var metadataName = elementType.ToFQDisplayString().Replace("global::", "");
		if (KnownChildMarkupExtensions.Contains(metadataName))
			return true;

		// Unknown markup extensions and value providers can observe the binding extension through
		// IProvideValueTarget, so keep the instance for them.
		return !elementType.IsValueProvider(context, out _, out _, out _, out _);
	}

	static bool TryGetProperty(ElementNode node, string localName, out INode? value)
	{
		foreach (var property in node.Properties)
		{
			if (property.Key.LocalName == localName && IsBindingPropertyNamespace(property.Key, node))
			{
				value = property.Value;
				return true;
			}
		}

		value = null;
		return false;
	}

	/// <summary>
	/// Returns the C# expression for each binding property set in XAML, converted to the property type of the
	/// markup extension. Properties that aren't set are omitted.
	/// </summary>
	public static Dictionary<string, string> GetPropertyExpressions(ElementNode node, InlinedBindingExtensionValue extension, IndentedTextWriter writer, SourceGenContext context)
	{
		var expressions = new Dictionary<string, string>();
		foreach (var propertyName in extension.IsTemplateBinding ? TemplateBindingProperties : BindingProperties)
		{
			if (GetPropertyExpression(node, extension, propertyName, writer, context) is { } expression)
				expressions[propertyName] = expression;
		}

		return expressions;
	}

	/// <summary>
	/// Returns the C# expression for a binding property set in XAML, converted to the property type of the markup extension,
	/// or <see langword="null"/> when it isn't set.
	/// </summary>
	public static string? GetPropertyExpression(ElementNode node, InlinedBindingExtensionValue extension, string propertyName, IndentedTextWriter writer, SourceGenContext context)
	{
		if (!TryGetProperty(node, propertyName, out var valueNode))
		{
			if (propertyName != "Path" || node.CollectionItems.Count != 1)
				return null;
			valueNode = node.CollectionItems[0];
		}

		var property = extension.Type.GetAllProperties(propertyName, context).First();
		return GetValueExpression(valueNode!, property, extension, writer, context);
	}

	static string GetValueExpression(INode valueNode, IPropertySymbol property, ILocalValue extension, IndentedTextWriter writer, SourceGenContext context)
	{
		if (valueNode is ValueNode value)
			return value.ConvertTo(property, writer, context, extension);

		var local = context.Variables[valueNode];
		var intermediateCast = SetPropertyHelpers.HasDoubleImplicitConversion(local.Type, property.Type, context, out var conversion)
			? $"({conversion!.ReturnType.ToFQDisplayString()})"
			: string.Empty;
		return $"({property.Type.ToFQDisplayString()}){intermediateCast}{local.ValueAccessor}";
	}
}
