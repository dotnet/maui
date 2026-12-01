using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls.SourceGen;

/// <summary>
/// Infers the x:DataType of a <c>DataTemplate</c> that has no explicit x:DataType from the
/// <c>ItemsSource</c> of the items control that owns it.
/// </summary>
/// <remarks>
/// The inference is deliberately conservative: it only succeeds when the item type can be proven
/// statically. Anything that can change the item type at runtime (converters, explicit sources,
/// a BindingContext override on the items control, a non-literal grouping flag, a non-generic
/// <c>IEnumerable</c>) disables the inference and the existing behavior applies.
/// </remarks>
static class DataTemplateDataTypeInference
{
	enum TemplateKind
	{
		Item,
		GroupHeader,
		GroupFooter,
	}

	public static bool TryInfer(
		ElementNode dataTemplate,
		ElementNode owner,
		XDataTypeScope ownerScope,
		SourceGenContext context,
		out ITypeSymbol? itemType)
	{
		itemType = null;

		if (ownerScope.Kind != XDataTypeScopeKind.Resolved
			|| ownerScope.CrossedTemplateBoundary
			|| ownerScope.Type is null)
		{
			return false;
		}

		if (!TryGetTemplateProperty(dataTemplate, owner, out var itemsControl, out var kind, out var attachedPrefix))
			return false;

		if (!IsKnownItemsControl(itemsControl, attachedPrefix, context))
			return false;

		// A BindingContext set directly on the items control means ItemsSource is not evaluated
		// against the inherited x:DataType.
		if (HasProperty(itemsControl, "BindingContext"))
			return false;

		if (!TryGetProperty(itemsControl, attachedPrefix + "ItemsSource", out var itemsSourceNode)
			|| !TryGetItemsSourcePath(itemsSourceNode!, context, out var path))
		{
			return false;
		}

		if (!TryResolvePathType(ownerScope.Type, path!, context, out var itemsSourceType)
			|| !TryGetEnumerableElementType(itemsSourceType!, context, out var elementType))
		{
			return false;
		}

		var grouping = GetGrouping(itemsControl, attachedPrefix, context);
		switch (kind)
		{
			case TemplateKind.Item when grouping == Grouping.None:
				itemType = elementType;
				return true;
			case TemplateKind.Item when grouping == Grouping.Grouped:
				return TryGetEnumerableElementType(elementType!, context, out itemType);
			case TemplateKind.GroupHeader or TemplateKind.GroupFooter when grouping == Grouping.Grouped:
				itemType = elementType;
				return true;
			default:
				return false;
		}
	}

	// Only controls that pass each ItemsSource element to ItemTemplate as its BindingContext are
	// supported. A third-party control with an unrelated "ItemTemplate" property is not inferred.
	static bool IsKnownItemsControl(ElementNode itemsControl, string attachedPrefix, SourceGenContext context)
	{
		if (attachedPrefix.Length > 0)
			return true;

		if (!itemsControl.XmlType.TryResolveTypeSymbol(null, context.Compilation, context.XmlnsCache, context.TypeCache, out var type)
			|| type is null)
		{
			return false;
		}

		var itemsView = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.ItemsView");
		var listView = context.Compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.ListView");
		return (itemsView is not null && type.InheritsFrom(itemsView, context))
			|| (listView is not null && type.InheritsFrom(listView, context));
	}

	static bool TryGetTemplateProperty(
		ElementNode dataTemplate,
		ElementNode owner,
		out ElementNode itemsControl,
		out TemplateKind kind,
		out string attachedPrefix)
	{
		itemsControl = owner;
		kind = default;
		attachedPrefix = "";

		if (!dataTemplate.TryGetPropertyName(owner, out var propertyName))
			return false;

		var localName = propertyName.LocalName;
		if (localName.StartsWith("BindableLayout.", StringComparison.Ordinal))
		{
			attachedPrefix = "BindableLayout.";
			localName = localName.Substring(attachedPrefix.Length);
			if (localName != "ItemTemplate")
				return false;
		}

		switch (localName)
		{
			case "ItemTemplate":
				kind = TemplateKind.Item;
				return true;
			case "GroupHeaderTemplate":
				kind = TemplateKind.GroupHeader;
				return true;
			case "GroupFooterTemplate":
				kind = TemplateKind.GroupFooter;
				return true;
			default:
				return false;
		}
	}

	enum Grouping
	{
		None,
		Grouped,
		Unknown,
	}

	static Grouping GetGrouping(ElementNode itemsControl, string attachedPrefix, SourceGenContext context)
	{
		if (attachedPrefix.Length > 0)
			return Grouping.None;

		// CollectionView uses IsGrouped, ListView uses IsGroupingEnabled.
		INode? groupingNode = null;
		if (!TryGetProperty(itemsControl, "IsGrouped", out groupingNode))
			TryGetProperty(itemsControl, "IsGroupingEnabled", out groupingNode);

		if (groupingNode is null)
		{
			// A Style could still turn grouping on, but the default is off for every built-in control.
			return Grouping.None;
		}

		if (groupingNode is ValueNode { Value: string value })
		{
			if (string.Equals(value.Trim(), "True", StringComparison.OrdinalIgnoreCase))
				return Grouping.Grouped;
			if (string.Equals(value.Trim(), "False", StringComparison.OrdinalIgnoreCase))
				return Grouping.None;
		}

		return Grouping.Unknown;
	}

	static bool TryGetItemsSourcePath(INode itemsSourceNode, SourceGenContext context, out string? path)
	{
		path = null;

		switch (itemsSourceNode)
		{
			case ElementNode bindingElement when IsBindingElement(bindingElement):
				if (HasAnyProperty(bindingElement, "Source", "Converter", "x:DataType")
					|| bindingElement.Properties.ContainsKey(XmlName.xDataType))
				{
					return false;
				}

				if (TryGetProperty(bindingElement, "Path", out var pathNode))
				{
					path = (pathNode as ValueNode)?.Value as string;
					return path is not null;
				}

				if (bindingElement.CollectionItems.Count == 1)
				{
					path = (bindingElement.CollectionItems[0] as ValueNode)?.Value as string;
					return path is not null;
				}

				path = ".";
				return true;

			case MarkupNode markup:
				return TryParseBindingMarkup(markup.MarkupString, out path)
					|| TryParseExpressionPath(markup.MarkupString, out path);

			case ValueNode { Value: string value }:
				// Implicit C# expressions are kept as ValueNodes until they are expanded.
				return TryParseExpressionPath(value, out path);

			default:
				return false;
		}
	}

	static bool IsBindingElement(ElementNode node)
		=> (node.XmlType.NamespaceUri == XamlParser.MauiUri || node.XmlType.NamespaceUri == XamlParser.MauiGlobalUri)
			&& node.XmlType.Name is "Binding" or "BindingExtension";

	static bool TryParseBindingMarkup(string markup, out string? path)
	{
		path = null;
		var trimmed = markup.Trim();
		if (trimmed.Length < 2 || trimmed[0] != '{' || trimmed[trimmed.Length - 1] != '}')
			return false;

		var body = trimmed.Substring(1, trimmed.Length - 2).Trim();
		string rest;
		if (body == "Binding")
			rest = "";
		else if (body.StartsWith("Binding ", StringComparison.Ordinal))
			rest = body.Substring("Binding ".Length);
		else
			return false;

		path = ".";
		var first = true;
		foreach (var rawArgument in SplitArguments(rest))
		{
			var argument = rawArgument.Trim();
			if (argument.Length == 0)
				continue;

			var equalsIndex = argument.IndexOf('=');
			if (equalsIndex < 0)
			{
				if (!first)
					return false;
				path = argument;
			}
			else
			{
				var name = argument.Substring(0, equalsIndex).Trim();
				var value = argument.Substring(equalsIndex + 1).Trim();
				switch (name)
				{
					case "Path":
						path = value;
						break;
					case "Mode":
					case "StringFormat":
					case "FallbackValue":
					case "TargetNullValue":
					case "UpdateSourceEventName":
						break;
					default:
						// Source, RelativeSource, Converter, x:DataType, ... can change what the template receives.
						return false;
				}
			}

			first = false;
		}

		return !string.IsNullOrWhiteSpace(path) && path!.IndexOf('{') < 0;
	}

	static IEnumerable<string> SplitArguments(string arguments)
	{
		var depth = 0;
		var start = 0;
		for (var i = 0; i < arguments.Length; i++)
		{
			switch (arguments[i])
			{
				case '{':
					depth++;
					break;
				case '}':
					depth--;
					break;
				case ',' when depth == 0:
					yield return arguments.Substring(start, i - start);
					start = i + 1;
					break;
			}
		}

		yield return arguments.Substring(start);
	}

	// Supports the simple member-access subset of XAML C# expressions: {Items}, {Vm.Items}, {.Items},
	// {BindingContext.Items} and {= Items}. Anything else (method calls, operators, this.) is not inferred.
	static bool TryParseExpressionPath(string value, out string? path)
	{
		path = null;
		var trimmed = value.Trim();
		if (trimmed.Length < 3 || trimmed[0] != '{' || trimmed[trimmed.Length - 1] != '}')
			return false;

		var code = trimmed.Substring(1, trimmed.Length - 2).Trim();
		if (code.StartsWith("=", StringComparison.Ordinal))
			code = code.Substring(1).Trim();
		if (code.StartsWith("BindingContext.", StringComparison.Ordinal))
			code = code.Substring("BindingContext.".Length);
		else if (code.StartsWith(".", StringComparison.Ordinal))
			code = code.Substring(1);

		if (code.Length == 0 || CSharpExpressionHelpers.IsKnownMarkupExtensionName(code.Split('.')[0]))
			return false;

		foreach (var segment in code.Split('.'))
		{
			if (segment.Length == 0 || !(char.IsLetter(segment[0]) || segment[0] == '_'))
				return false;
			foreach (var c in segment)
			{
				if (!char.IsLetterOrDigit(c) && c != '_')
					return false;
			}
		}

		path = code;
		return true;
	}

	static bool TryResolvePathType(ITypeSymbol sourceType, string path, SourceGenContext context, out ITypeSymbol? type)
	{
		type = sourceType;
		var trimmed = path.Trim().Trim('.');
		if (trimmed.Length == 0)
			return true;

		foreach (var part in trimmed.Split('.'))
		{
			var name = part.Trim();
			if (name.Length == 0 || name.IndexOf('[') >= 0 || name.IndexOf('(') >= 0)
			{
				type = null;
				return false;
			}

			if (!type!.TryGetProperty(name, context, out _, out var propertyType) || propertyType is null)
			{
				type = null;
				return false;
			}

			type = propertyType;
		}

		return true;
	}

	/// <summary>
	/// Returns T when <paramref name="type"/> is (or implements exactly one) <c>IEnumerable&lt;T&gt;</c>
	/// and T is more specific than <see cref="object"/>.
	/// </summary>
	public static bool TryGetEnumerableElementType(ITypeSymbol type, SourceGenContext context, out ITypeSymbol? elementType)
	{
		elementType = null;

		if (type is IArrayTypeSymbol arrayType)
		{
			elementType = arrayType.ElementType;
			return IsUseful(elementType);
		}

		if (type.SpecialType == SpecialType.System_String)
			return false;

		var enumerableOfT = context.Compilation.GetSpecialType(SpecialType.System_Collections_Generic_IEnumerable_T);
		var candidates = new List<ITypeSymbol>();

		if (type is INamedTypeSymbol named && SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, enumerableOfT))
			candidates.Add(named.TypeArguments[0]);

		foreach (var iface in type.AllInterfaces)
		{
			if (SymbolEqualityComparer.Default.Equals(iface.OriginalDefinition, enumerableOfT)
				&& !candidates.Any(c => SymbolEqualityComparer.Default.Equals(c, iface.TypeArguments[0])))
			{
				candidates.Add(iface.TypeArguments[0]);
			}
		}

		// Ambiguous (e.g. a type implementing IEnumerable<A> and IEnumerable<B>): don't guess.
		if (candidates.Count != 1)
			return false;

		elementType = candidates[0].WithNullableAnnotation(NullableAnnotation.NotAnnotated);
		return IsUseful(elementType);

		static bool IsUseful(ITypeSymbol? t)
			=> t is not null
				&& t.SpecialType != SpecialType.System_Object
				&& t.TypeKind != TypeKind.TypeParameter
				&& t.TypeKind != TypeKind.Dynamic
				&& t.TypeKind != TypeKind.Error;
	}

	static bool HasProperty(ElementNode node, string localName)
		=> TryGetProperty(node, localName, out _);

	static bool HasAnyProperty(ElementNode node, params string[] localNames)
		=> localNames.Any(name => HasProperty(node, name));

	static bool TryGetProperty(ElementNode node, string localName, out INode? value)
	{
		foreach (var kvp in node.Properties)
		{
			if (kvp.Key.LocalName == localName
				&& (string.IsNullOrEmpty(kvp.Key.NamespaceURI)
					|| kvp.Key.NamespaceURI == XamlParser.MauiUri
					|| kvp.Key.NamespaceURI == XamlParser.MauiGlobalUri
					|| kvp.Key.NamespaceURI == node.NamespaceURI))
			{
				value = kvp.Value;
				return true;
			}
		}

		value = null;
		return false;
	}
}
