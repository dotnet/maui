using System;
using System.Collections.Generic;
using System.Linq;

#nullable disable

namespace Microsoft.Maui.Controls.Xaml;

class SimplifyOnPlatformVisitor : IXamlNodeVisitor
{
	readonly Func<XmlType, bool> _isOnPlatformExtension;

	public SimplifyOnPlatformVisitor(string targetFramework, Func<XmlType, bool> isOnPlatformExtension)
	{
		Target = GetTargetPlatform(targetFramework);
		_isOnPlatformExtension = isOnPlatformExtension;
	}

	/// <summary>
	/// Returns the OnPlatform platform name selected at build time for <paramref name="targetFramework"/>,
	/// or null when the platform is only known at runtime.
	/// </summary>
	internal static string GetTargetPlatform(string targetFramework)
	{
		if (string.IsNullOrEmpty(targetFramework))
			return null;

		string target = null;
		if (targetFramework.IndexOf("-android", StringComparison.OrdinalIgnoreCase) != -1)
			target = "Android";
		if (targetFramework.IndexOf("-ios", StringComparison.OrdinalIgnoreCase) != -1)
			target = "iOS";
		if (targetFramework.IndexOf("-macos", StringComparison.OrdinalIgnoreCase) != -1)
			target = "macOS";
		if (targetFramework.IndexOf("-maccatalyst", StringComparison.OrdinalIgnoreCase) != -1)
			target = "MacCatalyst";
		return target;
	}

	public string Target { get; }

	public TreeVisitingMode VisitingMode => TreeVisitingMode.BottomUp;
	public bool StopOnDataTemplate => false;
	public bool VisitNodeOnDataTemplate => true;
	public bool StopOnResourceDictionary => false;
	public bool StopOnStyle => false;
	public bool IsResourceDictionary(ElementNode node) => false;
	public bool IsStyle(ElementNode node) => false;
	public bool SkipChildren(INode node, INode parentNode)
	{
		// Validate before the bottom-up traversal can remove a nested value.
		if (Target is not null && node is ElementNode element &&
			element.XmlType.Name is "OnPlatform" or "OnPlatformExtension" && _isOnPlatformExtension(element.XmlType))
		{
			foreach (var property in element.Properties)
			{
				var name = property.Key;
				var separator = name.LocalName.IndexOf(".", StringComparison.Ordinal);
				if ((name.LocalName == "UWP" &&
					 (name.NamespaceURI is null or "" or XamlParser.MauiUri or XamlParser.MauiGlobalUri ||
					  name.NamespaceURI == element.XmlType.NamespaceUri)) ||
					(separator > 0 && name.LocalName.Substring(separator + 1) == "UWP" &&
					 _isOnPlatformExtension(new XmlType(name.NamespaceURI ?? "", name.LocalName.Substring(0, separator), null))))
				{
					throw new XamlParseException("OnPlatform.UWP is no longer supported. Use WinUI instead. See https://github.com/dotnet/maui/issues/41007",
						(System.Xml.IXmlLineInfo)property.Value);
				}
			}
		}

		return false;
	}

	public void Visit(ValueNode node, INode parentNode)
	{
	}

	public void Visit(MarkupNode node, INode parentNode)
	{
		//markup was already expanded to element
	}

	public void Visit(ElementNode node, INode parentNode)
	{
		if (Target is null)
			return;

		//`{OnPlatform}` markup extension
		if (node.XmlType.IsOfAnyType("OnPlatformExtension"))
		{
			if (GetOnPlatformExtensionValue(node, Target) is INode targetNode)
			{
				if (!node.TryGetPropertyName(parentNode, out XmlName name))
					return;
				if (parentNode is ElementNode parentEnode)
					SetProperty(parentEnode, name, targetNode);
			}
			else //no prop for target and no Default set
			{
				if (!node.TryGetPropertyName(parentNode, out XmlName name))
					return;
				//if there's no value for the targetPlatform, ignore the node.
				//this is slightly different than what OnPlatform does (return default(T))
				if (parentNode is ElementNode parentEnode)
					parentEnode.Properties.Remove(name);
			}
		}

		//`<OnPlatform>` elements
		if (node.XmlType.Name == "OnPlatform" && node.XmlType.NamespaceUri == XamlParser.MauiUri)
		{
			var onNode = GetOnNode(node, Target) ?? GetDefault(node);

			// Check if this OnPlatform has an x:Key (e.g., in ResourceDictionaries)
			INode keyNode = null;
			bool hasKey = node.Properties.TryGetValue(XmlName.xKey, out keyNode);

			// If no value found for target platform and no Default,
			// create a default value node if we have x:TypeArguments.
			// Mark it as IsOnPlatformDefaultValue so SourceGen can generate default(T)
			// instead of trying to instantiate the type (which fails for abstract types
			// or types with protected constructors).
			if (onNode == null && node.XmlType.TypeArguments != null && node.XmlType.TypeArguments.Count > 0)
			{
				var typeArg = node.XmlType.TypeArguments[0];
				var elementNode = new ElementNode(typeArg, typeArg.NamespaceUri, node.NamespaceResolver, node.LineNumber, node.LinePosition)
				{
					IsOnPlatformDefaultValue = true
				};
				onNode = elementNode;
			}

			// If OnPlatform has x:Key but the replacement node is a ValueNode,
			// check if we have x:TypeArguments to create a proper ElementNode
			if (hasKey && onNode is ValueNode valueNode)
			{
				// Check if OnPlatform has x:TypeArguments
				if (node.XmlType.TypeArguments != null && node.XmlType.TypeArguments.Count > 0)
				{
					// Create a new ElementNode with the type from x:TypeArguments
					var typeArg = node.XmlType.TypeArguments[0];
					var elementNode = new ElementNode(typeArg, typeArg.NamespaceUri, node.NamespaceResolver, node.LineNumber, node.LinePosition);

					// Set the value as the collection item (for types like Color, this is how they're represented)
					elementNode.CollectionItems.Add(valueNode);
					valueNode.Parent = elementNode;

					// Replace the ValueNode with the new ElementNode
					onNode = elementNode;
				}
				else
				{
					// No x:TypeArguments, so we cannot create a proper ElementNode
					// Skip simplification
					return;
				}
			}

			//Property node
			if (node.TryGetPropertyName(parentNode, out XmlName name)
				&& parentNode is ElementNode parentEnode)
			{
				if (onNode != null)
				{
					// Transfer x:Key to the replacement node if it exists
					if (hasKey && onNode is ElementNode onElementNode && !onElementNode.Properties.ContainsKey(XmlName.xKey))
						SetProperty(onElementNode, XmlName.xKey, keyNode);
					SetProperty(parentEnode, name, onNode);
				}
				else
				{
					// No value and no x:TypeArguments - skip simplification
					// This maintains consistency with runtime OnPlatform<T> behavior
					return;
				}
				return;
			}

			//Collection item (e.g., when OnPlatform is the content property or in ResourceDictionary)
			if (parentNode is ElementNode parentEnode2)
			{
				int index = parentEnode2.CollectionItems.IndexOf(node);
				if (index >= 0)
				{
					if (onNode != null)
					{
						// Transfer x:Key to the replacement node if it exists
						if (hasKey && onNode is ElementNode onElementNode && !onElementNode.Properties.ContainsKey(XmlName.xKey))
							SetProperty(onElementNode, XmlName.xKey, keyNode);
						SetCollectionItem(parentEnode2, index, onNode);
					}
					else
					{
						// No value and no x:TypeArguments - skip simplification
						// This maintains consistency with runtime OnPlatform<T> behavior
						return;
					}
				}
			}
		}
	}

	/// <summary>
	/// Returns the value a <c>{OnPlatform}</c> markup extension provides for <paramref name="target"/>:
	/// the platform property, Default, then the positional argument.
	/// </summary>
	internal static INode GetOnPlatformExtensionValue(ElementNode onPlatform, string target)
	{
		if (onPlatform.Properties.TryGetValue(new XmlName("", target), out INode targetNode)
			|| onPlatform.Properties.TryGetValue(new XmlName(null, target), out targetNode)
			|| onPlatform.Properties.TryGetValue(new XmlName("", "Default"), out targetNode)
			|| onPlatform.Properties.TryGetValue(new XmlName(null, "Default"), out targetNode))
			return targetNode;
		return onPlatform.CollectionItems.Count > 0 ? onPlatform.CollectionItems[0] : null;
	}

	internal static INode GetOnNode(ElementNode onPlatform, string target)
	{
		foreach (var onNode in onPlatform.CollectionItems)
		{
			if (onNode is ElementNode elementNode && elementNode.Properties.TryGetValue(new XmlName("", "Platform"), out var platform))
			{
				var splits = ((platform as ValueNode).Value as string).Split(',');
				foreach (var split in splits)
				{
					if (string.IsNullOrWhiteSpace(split))
						continue;
					if (split.Trim() == target)
					{
						if (elementNode.Properties.TryGetValue(new XmlName("", "Value"), out var valueNode))
							return valueNode;

						return elementNode.CollectionItems.FirstOrDefault();
					}
				}
			}
		}
		return null;
	}

	internal static INode GetDefault(ElementNode onPlatform)
	{
		// Check both empty namespace (attribute syntax) and MAUI namespace (element syntax)
		if (onPlatform.Properties.TryGetValue(new XmlName("", "Default"), out INode defaultNode))
			return defaultNode;
		if (onPlatform.Properties.TryGetValue(new XmlName(XamlParser.MauiUri, "Default"), out defaultNode))
			return defaultNode;
		return null;
	}

	public void Visit(RootNode node, INode parentNode)
	{
	}

	public void Visit(ListNode node, INode parentNode)
	{
	}

	static void SetProperty(ElementNode parentNode, XmlName name, INode value)
	{
		parentNode.Properties[name] = value;
		value.Parent = parentNode;
	}

	static void SetCollectionItem(ElementNode parentNode, int index, INode value)
	{
		parentNode.CollectionItems[index] = value;
		value.Parent = parentNode;
	}
}
