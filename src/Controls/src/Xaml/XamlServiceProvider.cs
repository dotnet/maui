using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using System.Xml;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls.Xaml.Internals
{
	public class XamlServiceProvider : IServiceProvider
	{
		readonly Dictionary<Type, object> services = new Dictionary<Type, object>();

		static IValueConverterProvider defaultValueConverterProvider = new ValueConverterProvider();

		[RequiresUnreferencedCode(TrimmerConstants.XamlRuntimeParsingNotSupportedWarning)]
		[RequiresDynamicCode(TrimmerConstants.XamlRuntimeParsingNotSupportedWarning)]
		internal XamlServiceProvider(INode node, HydrationContext context)
		{
			if (context != null && node != null && node.Parent != null && context.Values.TryGetValue(node.Parent, out object targetObject))
				IProvideValueTarget = new XamlValueTargetProvider(targetObject, node, context, null);
			if (context != null)
				IRootObjectProvider = new XamlRootObjectProvider(context.RootElement);
			if (context != null && node != null)
			{
				IXamlTypeResolver = new XamlTypeResolver(node.NamespaceResolver, XamlParser.GetElementType, context.RootAssembly);
				Add(typeof(IReferenceProvider), new ReferenceProvider(node));
			}

			if (node is IXmlLineInfo xmlLineInfo)
				Add(typeof(XamlLineInfo), XamlLineInfo.FromXmlLineInfo(xmlLineInfo));

			IValueConverterProvider = defaultValueConverterProvider;

			if (node is ElementNode elementNode)
				Add(typeof(IXamlDataTypeProvider), new XamlDataTypeProvider(elementNode, context));
		}

		[EditorBrowsable(EditorBrowsableState.Never)]
		public XamlServiceProvider(object rootObject) : this()
		{
			Add(typeof(IRootObjectProvider), new XamlRootObjectProvider(rootObject));
		}

		public XamlServiceProvider()
			=> IValueConverterProvider = defaultValueConverterProvider;

		internal IProvideValueTarget IProvideValueTarget
		{
			get => (IProvideValueTarget)GetService(typeof(IProvideValueTarget));
			set => services[typeof(IProvideValueTarget)] = value;
		}

		internal IXamlTypeResolver IXamlTypeResolver
		{
			get => (IXamlTypeResolver)GetService(typeof(IXamlTypeResolver));
			set => services[typeof(IXamlTypeResolver)] = value;
		}

		internal IRootObjectProvider IRootObjectProvider
		{
			get => (IRootObjectProvider)GetService(typeof(IRootObjectProvider));
			set => services[typeof(IRootObjectProvider)] = value;
		}

		internal IXmlLineInfoProvider IXmlLineInfoProvider
		{
			get => (IXmlLineInfoProvider)GetService(typeof(IXmlLineInfoProvider));
			set => services[typeof(IXmlLineInfoProvider)] = value;
		}

		internal IValueConverterProvider IValueConverterProvider
		{
			get => (IValueConverterProvider)GetService(typeof(IValueConverterProvider));
			set => services[typeof(IValueConverterProvider)] = value;
		}

		public object GetService(Type serviceType)
		{
			if (services.TryGetValue(serviceType, out var service))
				return service;

			if (serviceType == typeof(IXmlLineInfoProvider)
				&& services.TryGetValue(typeof(XamlLineInfo), out var xamlLineInfoService)
				&& xamlLineInfoService is XamlLineInfo xamlLineInfo)
				return new XmlLineInfoProvider(xamlLineInfo.ToXmlLineInfo());

			if (serviceType == typeof(XamlLineInfo)
				&& services.TryGetValue(typeof(IXmlLineInfoProvider), out var xmlLineInfoProviderService)
				&& xmlLineInfoProviderService is IXmlLineInfoProvider xmlLineInfoProvider)
				return XamlLineInfo.FromXmlLineInfo(xmlLineInfoProvider.XmlLineInfo);

			return null;
		}

		public void Add(Type type, object service) => services.Add(type, service);
	}

	class XamlValueTargetProvider : IProvideParentValues, IProvideValueTarget
	{
		public XamlValueTargetProvider(object targetObject, INode node, HydrationContext context, object targetProperty)
		{
			Context = context;
			Node = node;
			TargetObject = targetObject;
			TargetProperty = targetProperty;
		}

		INode Node { get; }

		HydrationContext Context { get; }
		public object TargetObject { get; }
		public object TargetProperty { get; internal set; } = null;

		IEnumerable<object> IProvideParentValues.ParentObjects
		{
			get
			{
				if (Node == null || Context == null)
					yield break;
				var n = Node;
				var context = Context;
				while (n.Parent != null && context != null)
				{
					if (n.Parent is ElementNode)
					{
						if (context.Values.TryGetValue(n.Parent, out var obj))
							yield return obj;
						else
						{
							context = context.ParentContext;
							continue;
						}
					}
					n = n.Parent;
				}
			}
		}
	}

#nullable enable
	public class ValueTargetProvider : IProvideValueTarget
	{
		private object targetObject;
		private object targetProperty;

		public ValueTargetProvider(object targetObject, object targetProperty)
		{
			this.targetObject = targetObject;
			this.targetProperty = targetProperty;
		}
		object IProvideValueTarget.TargetObject => targetObject;
		object IProvideValueTarget.TargetProperty => targetProperty;
	}
#nullable restore

	public class SimpleValueTargetProvider : IProvideParentValues, IProvideValueTarget, IReferenceProvider, IRootObjectProvider
	{
		readonly object[] objectAndParents;
		readonly object targetProperty;
		readonly object rootObject;
		readonly INameScope[] scopes;

		[Obsolete("Use the other ctor")]
		// Retained for compatibility with existing compiled XAML.
		public SimpleValueTargetProvider(object[] objectAndParents, object targetProperty, INameScope scope)
			: this(objectAndParents, targetProperty, [scope], false)
		{
		}

		[Obsolete("Use the other ctor")]
		public SimpleValueTargetProvider(object[] objectAndParents, object targetProperty, INameScope[] scopes, bool notused)
			: this(objectAndParents, targetProperty, scopes, null)
		{
		}

		public SimpleValueTargetProvider(object[] objectAndParents, object targetProperty, INameScope[] scopes, object rootObject)
		{
			if (objectAndParents == null || objectAndParents.Length == 0)
				throw new ArgumentNullException(nameof(objectAndParents));

			this.objectAndParents = objectAndParents;
			this.targetProperty = targetProperty;
			this.scopes = scopes;
			this.rootObject = rootObject ?? objectAndParents[objectAndParents.Length - 1];
		}

		public object RootObject => rootObject;
		IEnumerable<object> IProvideParentValues.ParentObjects => objectAndParents;
		object IProvideValueTarget.TargetObject => objectAndParents[0];
		object IProvideValueTarget.TargetProperty => targetProperty;

		public object FindByName(string name)
		{
			if (!RuntimeFeature.AreNamescopesSupported)
				throw new NotSupportedException("Namescopes are not supported. Please enable the feature switch 'Microsoft.Maui.RuntimeFeature.AreNamescopesSupported' to keep using namescopes.");

			object value;
			if (scopes != null)
				foreach (var scope in scopes)
					if ((value = scope?.FindByName(name)) != null)
						return value;

			for (var i = 0; i < objectAndParents.Length; i++)
			{
				if (objectAndParents[i] is not BindableObject bo)
					continue;
				if (NameScope.GetNameScope(bo) is not INameScope ns)
					continue;
				if ((value = ns.FindByName(name)) != null)
					return value;
			}
			return null;
		}
	}

	public class XamlTypeResolver : IXamlTypeResolver
	{
		readonly Assembly currentAssembly;
		readonly GetTypeFromXmlName getTypeFromXmlName;
		readonly IXmlNamespaceResolver namespaceResolver;

		[RequiresUnreferencedCode(TrimmerConstants.XamlRuntimeParsingNotSupportedWarning)]
		[RequiresDynamicCode(TrimmerConstants.XamlRuntimeParsingNotSupportedWarning)]
		public XamlTypeResolver(IXmlNamespaceResolver namespaceResolver, Assembly currentAssembly)
			: this(namespaceResolver, XamlParser.GetElementType, currentAssembly)
		{
		}

		internal XamlTypeResolver(IXmlNamespaceResolver namespaceResolver, GetTypeFromXmlName getTypeFromXmlName,
			Assembly currentAssembly)
		{
			this.currentAssembly = currentAssembly;
			this.namespaceResolver = namespaceResolver ?? throw new ArgumentNullException();
			this.getTypeFromXmlName = getTypeFromXmlName ?? throw new ArgumentNullException();
		}


		Type IXamlTypeResolver.Resolve(string qualifiedTypeName, IServiceProvider serviceProvider, bool expandToExtension)
		{
			var type = Resolve(qualifiedTypeName, serviceProvider, expandToExtension: expandToExtension, out XamlParseException e);
			if (e != null)
				throw e;
			return type;
		}

		bool IXamlTypeResolver.TryResolve(string qualifiedTypeName, out Type type)
		{
			type = Resolve(qualifiedTypeName, null, true, out XamlParseException exception);
			return exception == null;
		}

		internal bool TryResolve(XmlType xmlType, out Type type)
		{
			XamlParseException exception;
			type = getTypeFromXmlName(xmlType, null, currentAssembly, true, out exception);
			return exception == null;
		}

		Type Resolve(string qualifiedTypeName, IServiceProvider serviceProvider, bool expandToExtension, out XamlParseException exception)
		{
			IXmlLineInfo xmlLineInfo = null;
			if (serviceProvider != null)
			{
				if (serviceProvider.GetService(typeof(XamlLineInfo)) is XamlLineInfo xamlLineInfo)
					xmlLineInfo = xamlLineInfo.ToXmlLineInfo();
				else if (serviceProvider.GetService(typeof(IXmlLineInfoProvider)) is IXmlLineInfoProvider lineInfoProvider)
					xmlLineInfo = lineInfoProvider.XmlLineInfo;
			}

			var xmlType = TypeArgumentsParser.ParseSingle(qualifiedTypeName, namespaceResolver, xmlLineInfo);
			return getTypeFromXmlName(xmlType, xmlLineInfo, currentAssembly, expandToExtension, out exception);
		}

		internal delegate Type GetTypeFromXmlName(XmlType xmlType, IXmlLineInfo xmlInfo, Assembly currentAssembly, bool expandToExtension, out XamlParseException exception);
	}

	class XamlRootObjectProvider : IRootObjectProvider
	{
		public XamlRootObjectProvider(object rootObject) => RootObject = rootObject;

		public object RootObject { get; }
	}

	public class XmlLineInfoProvider : IXmlLineInfoProvider
	{
		public XmlLineInfoProvider(IXmlLineInfo xmlLineInfo) => XmlLineInfo = xmlLineInfo;

		public IXmlLineInfo XmlLineInfo { get; }
	}

	class ReferenceProvider : IReferenceProvider
	{
		readonly INode _node;
		internal ReferenceProvider(INode node) => _node = node;

		public object FindByName(string name)
		{
			if (!RuntimeFeature.AreNamescopesSupported)
				throw new NotSupportedException("Namescopes are not supported. Please enable the feature switch 'Microsoft.Maui.RuntimeFeature.AreNamescopesSupported' to keep using namescopes.");

			var n = _node;
			while (n != null)
			{
				object value;
				if ((value = (n as ElementNode)?.NameScopeRef.NameScope?.FindByName(name)) != null)
					return value;
				n = n.Parent;
			}

			return null;
		}
	}

	public class XmlNamespaceResolver : IXmlNamespaceResolver
	{
		readonly Dictionary<string, string> namespaces = new(StringComparer.Ordinal);

		public IDictionary<string, string> GetNamespacesInScope(XmlNamespaceScope scope) => throw new NotImplementedException();

		public string LookupNamespace(string prefix)
		{
			if (namespaces.TryGetValue(prefix, out var result))
				return result;
			return null;
		}

		public string LookupPrefix(string namespaceName) => throw new NotImplementedException();
		public void Add(string prefix, string ns) => namespaces.Add(prefix, ns);
	}

	/// <summary>
	/// Extended internal interface for <see cref="IXamlDataTypeProvider"/> implementations
	/// that can report whether the x:DataType was declared directly on the binding node
	/// (as opposed to being inherited from an ancestor such as a DataTemplate).
	/// This avoids a concrete cast to <see cref="XamlDataTypeProvider"/> in consumers.
	/// </summary>
	internal interface IXamlDataTypeProviderWithBindingNodeInfo : IXamlDataTypeProvider
	{
		bool IsDataTypeOnBindingNode { get; }
	}

	public class XamlDataTypeProvider : IXamlDataTypeProviderWithBindingNodeInfo
	{
		public XamlDataTypeProvider(string dataType) => this.dataType = dataType;

		[RequiresUnreferencedCode(TrimmerConstants.XamlRuntimeParsingNotSupportedWarning)]
		[RequiresDynamicCode(TrimmerConstants.XamlRuntimeParsingNotSupportedWarning)]
		internal XamlDataTypeProvider(ElementNode node, HydrationContext context)
		{
			Context = context;


			static ElementNode GetParent(ElementNode node)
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
				if (node.TryGetPropertyName(node.Parent, out XmlName name)
					&& name.NamespaceURI == ""
					&& name.LocalName == nameof(BindableObject.BindingContext))
					return true;
				return false;
			}

			static bool DoesNotInheritDataType(ElementNode node, HydrationContext context)
			{
				// Collection items (e.g. Behaviors) are wrapped in a ListNode owned by the property.
				INode propertyValue = node.Parent is ListNode listNode ? listNode : node;
				if (propertyValue.TryGetPropertyName(propertyValue.Parent, out XmlName name)
					&& propertyValue.Parent is ElementNode parent
					&& XamlParser.GetElementType(parent.XmlType,
												 node,
												 context.RootElement.GetType().Assembly, true, out _) is Type parentType)
				{
					var cache = RuntimeXamlReflectionCache.Current.DataTypeInheritance;
					var key = (parentType, name.LocalName);
					if (cache.TryGetValue(key, out var doesNotInherit))
						return doesNotInherit;

					foreach (var property in parentType.GetRuntimeProperties())
					{
						if (property.Name != name.LocalName)
							continue;

						doesNotInherit = property.CustomAttributes.Any(static ca => ca.AttributeType == typeof(DoesNotInheritDataTypeAttribute));
						if (!parentType.IsCollectible)
							cache.TryAdd(key, doesNotInherit);
						return doesNotInherit;
					}
				}
				return false;
			}

			static bool IsDataTemplate(ElementNode node)
				=> node.XmlType.Name == nameof(DataTemplate)
					&& (node.XmlType.NamespaceUri == XamlParser.MauiUri || node.XmlType.NamespaceUri == XamlParser.MauiGlobalUri);

			INode dataTypeNode = null;
			ElementNode n = node as ElementNode;
			var firstNode = n;

			// Special handling for BindingContext={Binding ...}
			// The order of checks is:
			// - x:DataType on the binding itself
			// - SKIP looking for x:DataType on the parent
			// - continue looking for x:DataType on the parent's parent...
			// Note: skipNode = GetParent(node), so skipNode CANNOT equal firstNode (= node).
			// The first loop iteration always checks the binding node itself for x:DataType,
			// regardless of whether it is a BindingContext binding.
			ElementNode skipNode = null;
			if (IsBindingContextBinding(node))
			{
				skipNode = GetParent(node);
			}

			while (n != null)
			{

				if (n != skipNode && n.Properties.TryGetValue(XmlName.xDataType, out dataTypeNode))
				{
					break;
				}
				if (DoesNotInheritDataType(n, context))
				{
					break;
				}
				// A DataTemplate without x:DataType starts a new binding-context scope (the item).
				// The outer x:DataType does not describe it; SourceGen infers it from ItemsSource instead.
				if (n != firstNode && IsDataTemplate(n))
				{
					break;
				}
				n = GetParent(n);
			}
			if (dataTypeNode is ValueNode valueNode)
				this.dataType = valueNode.Value as string;
			// Track whether x:DataType was found directly on the binding node, not inherited from
			// an ancestor (e.g. a DataTemplate). This lets BindingExtension correctly skip the
			// DataType for RelativeSource bindings whose DataType is only the DataTemplate item type.
			IsDataTypeOnBindingNode = dataTypeNode != null && n == firstNode;
		}
		string dataType;
		string IXamlDataTypeProvider.BindingDataType => dataType;
		bool IXamlDataTypeProviderWithBindingNodeInfo.IsDataTypeOnBindingNode => IsDataTypeOnBindingNode;
		internal HydrationContext Context { get; }

		/// <summary>
		/// Gets whether the x:DataType was found directly on the binding node itself
		/// (as opposed to being inherited from an ancestor element such as a DataTemplate).
		/// </summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		internal bool IsDataTypeOnBindingNode { get; }
	}
}
