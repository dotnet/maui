using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Maui.Controls.BindingSourceGen;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls.SourceGen;

/// <summary>A keyed resource defined directly in a resource dictionary.</summary>
sealed record XamlResourceEntry(string Key, string NamespaceUri, string TypeName, bool HasTypeArguments, int Line, int Column);

/// <summary>A dictionary merged into a resource dictionary, by <c>Source</c> or by type.</summary>
sealed record XamlMergedDictionary(string? Source, string? NamespaceUri, string? TypeName);

/// <summary>The resources a XAML file defines, computed from its XAML only so it is cached per file.</summary>
sealed record XamlResourceSummary(
	string RelativePath,
	bool IsGeneric,
	bool GenericResolutionEnabled,
	bool ParseFailed,
	string? XClass,
	bool HasEagerStaticResource,
	string? UnanalyzedDictionary,
	EquatableArray<XamlResourceEntry> Resources,
	EquatableArray<XamlMergedDictionary> MergedDictionaries);

/// <summary>A Generic.xaml resource. Untyped resources are only resolved at runtime.</summary>
sealed record GenericResourceKey(string Key, string? NamespaceUri, string? TypeName);

/// <summary>An application resource that hides a Generic.xaml resource with the same key.</summary>
sealed record ShadowedGenericResource(string Key, string Path, int Line, int Column);

/// <summary>
/// What the XAML generator needs to know about Generic.xaml for the whole project. It's equatable, so pages are
/// only regenerated when it changes.
/// </summary>
sealed record GenericResourceInfo(
	bool HasGeneric,
	string? GenericPath,
	string? RegistrationType,
	string? RegistrationClass,
	bool IsApplicationProject,
	bool Enabled,
	string? DisabledReason,
	EquatableArray<GenericResourceKey> GenericKeys,
	EquatableArray<string> ApplicationKeys,
	EquatableArray<ShadowedGenericResource> ShadowedResources)
{
	public static GenericResourceInfo None { get; } = new(false, null, null, null, false, false, null, default, default, default);
}

/// <summary>Lookups built from <see cref="GenericResourceInfo"/> for the generation of one XAML file.</summary>
sealed class GenericResourceLookup
{
	readonly Dictionary<string, GenericResourceKey> _genericKeys;
	readonly HashSet<string> _applicationKeys;
	readonly Dictionary<ITypeSymbol, bool> _modifiesResources = new(SymbolEqualityComparer.Default);

	public GenericResourceLookup(GenericResourceInfo info)
	{
		Info = info;
		_genericKeys = new Dictionary<string, GenericResourceKey>(StringComparer.Ordinal);
		foreach (var key in info.GenericKeys)
			_genericKeys[key.Key] = key;
		_applicationKeys = new HashSet<string>(info.ApplicationKeys, StringComparer.Ordinal);
	}

	public GenericResourceInfo Info { get; }

	public bool TryGetGenericResource(string key, out GenericResourceKey resource) => _genericKeys.TryGetValue(key, out resource!);

	public bool IsApplicationResource(string key) => _applicationKeys.Contains(key);

	public bool ModifiesResourcesInCode(ITypeSymbol type, Compilation compilation, CancellationToken cancellationToken)
		=> GenericResources.ModifiesResourcesInCode(type, compilation, _modifiesResources, cancellationToken);
}

static class GenericResources
{
	internal const string DefaultPath = "Themes/Generic.xaml";
	const string RegistryTypeName = "Microsoft.Maui.Controls.Internals.GenericResourceRegistry";
	internal const string AttributeTypeName = "Microsoft.Maui.Controls.Xaml.GenericResourcesAttribute";

	internal static string Normalize(string path) => path.Replace('\\', '/');

	public static XamlResourceSummary? Summarize((XamlProjectItemForIC? Item, AssemblyAttributes XmlnsCache) input, CancellationToken cancellationToken)
	{
		var (item, xmlnsCache) = input;
		if (item?.ProjectItem.RelativePath is not string relativePath)
			return null;

		var projectItem = item.ProjectItem;
		var path = Normalize(relativePath);
		if (item.Xaml is null)
			return new XamlResourceSummary(path, projectItem.IsGeneric, projectItem.GenericResourceResolution, true, null, false, null, default, default);

		SGRootNode? root;
		try
		{
			root = GeneratorHelpers.ParseXaml(item.Xaml, xmlnsCache);
		}
		catch (Exception)
		{
			root = null;
		}
		cancellationToken.ThrowIfCancellationRequested();
		if (root is null)
			return new XamlResourceSummary(path, projectItem.IsGeneric, projectItem.GenericResourceResolution, true, null, false, null, default, default);

		var xClass = root.Properties.TryGetValue(XmlName.xClass, out var classNode) ? (classNode as ValueNode)?.Value as string : null;

		var resources = new List<XamlResourceEntry>();
		var merged = new List<XamlMergedDictionary>();
		string? unanalyzedDictionary = null;
		if (TryGetProperty(root, "Resources", out var resourcesNode))
			AddResources(resourcesNode, resources, merged, ref unanalyzedDictionary);
		else if (IsResourceDictionary(root))
			AddDictionary(root, resources, merged, ref unanalyzedDictionary);
		else if (projectItem.IsGeneric)
			unanalyzedDictionary = root.XmlType.Name;

		return new XamlResourceSummary(
			path,
			projectItem.IsGeneric,
			projectItem.GenericResourceResolution,
			false,
			xClass,
			projectItem.IsGeneric && xClass is not null && HasEagerStaticResource(root, projectItem),
			unanalyzedDictionary,
			new EquatableArray<XamlResourceEntry>(resources.ToArray()),
			new EquatableArray<XamlMergedDictionary>(merged.ToArray()));
	}

	static bool HasEagerStaticResource(ElementNode dictionary, ProjectItem item)
	{
		// Runtime inflation doesn't use SourceGen's lazy resource factories or trimmable styles.
		if (!item.LazyRD || (item.Inflator & XamlInflator.Runtime) != 0)
			return HasStaticResourceReference(dictionary);

		foreach (var child in dictionary.CollectionItems)
		{
			if (child is not ElementNode entry)
			{
				if (HasStaticResourceReference(child))
					return true;
				continue;
			}

			var isStyle = IsMauiNamespace(entry.XmlType.NamespaceUri) && entry.XmlType.Name == "Style";
			var hasKnownTarget = isStyle && HasCompileTimeTargetType(entry);
			// Named entries and class styles bypass the lazy dictionary factory.
			var eager = entry.Properties.ContainsKey(XmlName.xName)
				|| (isStyle && entry.Properties.ContainsKey(new XmlName("", "Class")))
				|| (!entry.Properties.ContainsKey(XmlName.xKey) && !hasKnownTarget);
			if (eager && (item.TrimmableStyles && hasKnownTarget
				? entry.Properties.Any(p => !MarkDeferredStyleContentVisitor.IsContentProperty(p.Key) && HasStaticResourceReference(p.Value))
				: HasStaticResourceReference(entry)))
				return true;
		}

		foreach (var property in dictionary.Properties)
		{
			if (property.Key.LocalName == "MergedDictionaries")
			{
				var merged = property.Value;
				if (merged is ListNode list ? list.CollectionItems.Any(HasEagerMergedResource) : HasEagerMergedResource(merged))
					return true;
			}
			else if (HasStaticResourceReference(property.Value))
				return true;
		}

		return false;

		bool HasEagerMergedResource(INode node)
			=> node is ElementNode element && IsResourceDictionary(element)
				? HasEagerStaticResource(element, item)
				: HasStaticResourceReference(node);

		static bool HasCompileTimeTargetType(ElementNode style)
			=> style.Properties.TryGetValue(new XmlName("", "TargetType"), out var target) && target switch
			{
				ValueNode { Value: string } => true,
				ElementNode element => MarkDeferredStyleContentVisitor.IsTypeExtension(element),
				MarkupNode markup when XamlTypeConflictAnalyzer.TryParseMarkup(markup.MarkupString) is { } parsed
					&& parsed.Name.IndexOf(':') is var separator && separator >= 0
					=> parsed.Name.Substring(separator + 1) is "Type" or "TypeExtension"
						&& markup.NamespaceResolver.LookupNamespace(parsed.Name.Substring(0, separator)) == XamlParser.X2009Uri,
				_ => false,
			};
	}

	static bool HasStaticResourceReference(INode node) => node switch
	{
		MarkupNode markup => markup.MarkupString.IndexOf("StaticResource", StringComparison.Ordinal) >= 0
			&& XamlTypeConflictAnalyzer.TryParseMarkup(markup.MarkupString) is { } parsed
			&& HasStaticResourceReferenceInMarkup(parsed, markup.NamespaceResolver),
		ElementNode element => (IsMauiNamespace(element.XmlType.NamespaceUri) && element.XmlType.Name is "StaticResource" or "StaticResourceExtension")
			|| element.Properties.Values.Any(HasStaticResourceReference)
			|| element.CollectionItems.Any(HasStaticResourceReference),
		ListNode list => list.CollectionItems.Any(HasStaticResourceReference),
		_ => false,
	};

	static bool HasStaticResourceReferenceInMarkup(XamlTypeConflictAnalyzer.ParsedMarkup markup, IXmlNamespaceResolver resolver)
	{
		var separator = markup.Name.IndexOf(':');
		var prefix = separator < 0 ? "" : markup.Name.Substring(0, separator);
		var name = markup.Name.Substring(separator + 1);
		return (name is "StaticResource" or "StaticResourceExtension") && IsMauiNamespace(resolver.LookupNamespace(prefix))
			|| markup.Properties.Any(p => p.Nested is { } nested && HasStaticResourceReferenceInMarkup(nested, resolver));
	}

	static bool TryGetProperty(ElementNode node, string localName, out INode value)
	{
		foreach (var property in node.Properties)
		{
			if (property.Key.LocalName == localName
				&& property.Key.NamespaceURI is not (XamlParser.X2006Uri or XamlParser.X2009Uri))
			{
				value = property.Value;
				return true;
			}
		}

		value = null!;
		return false;
	}

	static bool IsMauiNamespace(string? namespaceUri) => namespaceUri is XamlParser.MauiUri or XamlParser.MauiGlobalUri;

	static bool IsResourceDictionary(ElementNode node) => node.XmlType.Name == "ResourceDictionary" && IsMauiNamespace(node.XmlType.NamespaceUri);

	static void AddResources(INode resourcesNode, List<XamlResourceEntry> resources, List<XamlMergedDictionary> merged, ref string? unanalyzedDictionary)
	{
		if (resourcesNode is ElementNode element && IsResourceDictionary(element))
			AddDictionary(element, resources, merged, ref unanalyzedDictionary);
		else if (resourcesNode is ListNode list)
		{
			foreach (var child in list.CollectionItems)
				AddResource(child, resources, ref unanalyzedDictionary);
		}
		else
			AddResource(resourcesNode, resources, ref unanalyzedDictionary);
	}

	static void AddDictionary(ElementNode dictionary, List<XamlResourceEntry> resources, List<XamlMergedDictionary> merged, ref string? unanalyzedDictionary)
	{
		if (TryGetProperty(dictionary, "Source", out var sourceNode))
		{
			if ((sourceNode as ValueNode)?.Value is string source)
				merged.Add(new XamlMergedDictionary(source, null, null));
			else
				unanalyzedDictionary ??= "ResourceDictionary.Source";
		}

		foreach (var child in dictionary.CollectionItems)
			AddResource(child, resources, ref unanalyzedDictionary);

		if (!TryGetProperty(dictionary, "MergedDictionaries", out var mergedNode))
			return;

		IEnumerable<INode> mergedItems = mergedNode is ListNode list ? list.CollectionItems : [mergedNode];
		foreach (var mergedItem in mergedItems)
		{
			if (mergedItem is not ElementNode mergedElement)
			{
				unanalyzedDictionary ??= "ResourceDictionary.MergedDictionaries";
				continue;
			}
			if (IsResourceDictionary(mergedElement))
				AddDictionary(mergedElement, resources, merged, ref unanalyzedDictionary);
			else
				merged.Add(new XamlMergedDictionary(null, mergedElement.XmlType.NamespaceUri, mergedElement.XmlType.Name));
		}
	}

	static void AddResource(INode node, List<XamlResourceEntry> resources, ref string? unanalyzedDictionary)
	{
		if (node is not ElementNode resource)
		{
			unanalyzedDictionary ??= "Resources";
			return;
		}
		if (!resource.Properties.TryGetValue(XmlName.xKey, out var keyNode) || (keyNode as ValueNode)?.Value is not string key)
		{
			// Unlike implicit styles, an unkeyed dictionary or provider can supply arbitrary string keys.
			if (!IsMauiNamespace(resource.XmlType.NamespaceUri) || resource.XmlType.Name is not ("Style" or "StyleSheet"))
				unanalyzedDictionary ??= resource.XmlType.Name;
			return;
		}

		var lineInfo = (IXmlLineInfo)resource;
		resources.Add(new XamlResourceEntry(
			key,
			resource.XmlType.NamespaceUri,
			resource.XmlType.Name,
			resource.XmlType.TypeArguments is { Count: > 0 },
			lineInfo.HasLineInfo() ? lineInfo.LineNumber : 1,
			lineInfo.HasLineInfo() ? lineInfo.LinePosition : 1));
	}

	public static GenericResourceInfo Compute((ImmutableArray<XamlResourceSummary?> Summaries, AssemblyAttributes XmlnsCache, Compilation Compilation) input, CancellationToken cancellationToken)
	{
		var (summaryArray, xmlnsCache, compilation) = input;
		var summaries = summaryArray.Where(static s => s is not null).Select(static s => s!).OrderBy(static s => s.RelativePath, StringComparer.Ordinal).ToList();
		var generic = summaries.FirstOrDefault(static s => s.IsGeneric);
		if (generic is null || compilation.GetTypeByMetadataName(RegistryTypeName) is null)
			return GenericResourceInfo.None;

		var byPath = new Dictionary<string, XamlResourceSummary>(StringComparer.OrdinalIgnoreCase);
		var byClass = new Dictionary<string, XamlResourceSummary>(StringComparer.Ordinal);
		foreach (var summary in summaries)
		{
			byPath[summary.RelativePath] = summary;
			if (summary.XClass is not null)
				byClass[summary.XClass] = summary;
		}

		var applications = FindApplicationTypes(compilation, cancellationToken);
		var isApplicationProject = applications.Count > 0;

		string? disabledReason = null;
		var enabled = generic.GenericResolutionEnabled && isApplicationProject && !generic.ParseFailed;

		var registrationType = GetRegistrationType(generic, compilation, out var registrationError);
		if (registrationType is null)
		{
			enabled = false;
			disabledReason = registrationError;
		}

		// Generic.xaml resources. A key defined more than once could resolve to any of its definitions, so it isn't typed.
		var genericEntries = new List<(XamlResourceEntry Entry, string Path)>();
		if (!CollectClosure(generic, byPath, byClass, xmlnsCache, compilation, genericEntries, out var unknownGeneric) && isApplicationProject)
		{
			enabled = false;
			disabledReason ??= $"the generic resources include a resource dictionary that can't be analyzed at build time ('{unknownGeneric}')";
		}
		var genericKeys = genericEntries
			.GroupBy(static e => e.Entry.Key, StringComparer.Ordinal)
			.Select(static g =>
			{
				var entry = g.First().Entry;
				return g.Count() == 1 && !entry.HasTypeArguments
					? new GenericResourceKey(g.Key, entry.NamespaceUri, entry.TypeName)
					: new GenericResourceKey(g.Key, null, null);
			})
			.OrderBy(static k => k.Key, StringComparer.Ordinal)
			.ToArray();

		var applicationKeys = Array.Empty<string>();
		var shadowed = new List<ShadowedGenericResource>();
		if (applications.Count > 1)
		{
			enabled = false;
			disabledReason ??= $"the project defines more than one Application class ({string.Join(", ", applications.Select(static a => a.GetMetadataFullName()).OrderBy(static n => n, StringComparer.Ordinal))})";
		}
		else if (applications.Count == 1)
		{
			var application = applications[0];
			if (!byClass.TryGetValue(application.GetMetadataFullName(), out var applicationXaml))
			{
				enabled = false;
				disabledReason ??= $"the Application class '{application.GetMetadataFullName()}' has no XAML file";
			}
			else
			{
				var applicationEntries = new List<(XamlResourceEntry Entry, string Path)>();
				if (!CollectClosure(applicationXaml, byPath, byClass, xmlnsCache, compilation, applicationEntries, out var unresolved, applicationRoot: true))
				{
					enabled = false;
						disabledReason ??= $"the application resources include a resource dictionary that can't be analyzed at build time ('{unresolved}')";
				}
				if (ModifiesResourcesInCode(application, compilation, new Dictionary<ITypeSymbol, bool>(SymbolEqualityComparer.Default), cancellationToken))
				{
					enabled = false;
					disabledReason ??= $"'{application.GetMetadataFullName()}' changes its resources in code";
				}

				applicationKeys = applicationEntries.Select(static e => e.Entry.Key).Distinct(StringComparer.Ordinal).OrderBy(static k => k, StringComparer.Ordinal).ToArray();
				var genericKeyNames = new HashSet<string>(genericKeys.Select(static k => k.Key), StringComparer.Ordinal);
				foreach (var (entry, path) in applicationEntries)
				{
					if (genericKeyNames.Contains(entry.Key))
						shadowed.Add(new ShadowedGenericResource(entry.Key, path, entry.Line, entry.Column));
				}
			}
		}

		// Opting out isn't worth a warning, but a Generic.xaml that can't be registered still is.
		if (!generic.GenericResolutionEnabled && registrationType is not null)
			disabledReason = null;

		return new GenericResourceInfo(
			true,
			generic.RelativePath,
			registrationType,
			GetRegistrationClass(compilation.AssemblyName!),
			isApplicationProject,
			enabled,
			disabledReason,
			new EquatableArray<GenericResourceKey>(genericKeys),
			new EquatableArray<string>(applicationKeys),
			new EquatableArray<ShadowedGenericResource>(shadowed.ToArray()));
	}

	static string? GetRegistrationType(XamlResourceSummary generic, Compilation compilation, out string? error)
	{
		error = null;
		// A typed dictionary can be constructed as part of an explicit merge. Its eager lookups may use that
		// merge target, which isn't available to a factory invoked by an unrelated resource lookup.
		if (generic.HasEagerStaticResource)
		{
			error = $"'{generic.RelativePath}' contains eager StaticResource references that may require an explicit merge";
			return null;
		}

		if (compilation.GetTypeByMetadataName("System.Runtime.CompilerServices.ModuleInitializerAttribute") is null)
		{
			error = "the target framework doesn't support module initializers";
			return null;
		}

		var rootType = generic.XClass is string xClass
			? compilation.GetTypeByMetadataName(xClass)
			: InitializeComponentCodeWriter.GetGeneratedRootTypeForResourcePath(generic.RelativePath.Replace('/', Path.DirectorySeparatorChar), compilation)
				?? InitializeComponentCodeWriter.GetGeneratedRootTypeForResourcePath(generic.RelativePath, compilation);
		var resourceDictionary = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.ResourceDictionary");
		if (rootType is null || resourceDictionary is null)
		{
			error = $"the root type of '{generic.RelativePath}' can't be found";
			return null;
		}

		if (!rootType.InheritsFrom(resourceDictionary, null))
		{
			error = $"the root of '{generic.RelativePath}' isn't a ResourceDictionary";
			return null;
		}

		var constructor = rootType.InstanceConstructors.FirstOrDefault(static c => c.Parameters.Length == 0 && c.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal);
		if (rootType.IsAbstract || constructor is null)
		{
			error = $"'{rootType.GetMetadataFullName()}' has no accessible parameterless constructor";
			return null;
		}

		if (!constructor.GetAttributes().Any(static a => a.AttributeClass?.GetMetadataFullName() == "System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute"))
		{
			for (var type = rootType; type is not null; type = type.BaseType)
			{
				if (type.GetMembers().Any(static member => member is IFieldSymbol { IsRequired: true } or IPropertySymbol { IsRequired: true }))
				{
					error = $"the parameterless constructor of '{rootType.GetMetadataFullName()}' doesn't set its required members";
					return null;
				}
			}
		}

		return rootType.ToFQDisplayString();
	}

	/// <summary>
	/// Collects the resources of a dictionary and of the dictionaries it merges, recursively. Returns
	/// <see langword="false"/> when XAML alone cannot establish the keys supplied by a dictionary.
	/// </summary>
	static bool CollectClosure(
		XamlResourceSummary root,
		Dictionary<string, XamlResourceSummary> byPath,
		Dictionary<string, XamlResourceSummary> byClass,
		AssemblyAttributes xmlnsCache,
		Compilation compilation,
		List<(XamlResourceEntry Entry, string Path)> entries,
		out string? unresolved,
		bool applicationRoot = false)
	{
		unresolved = null;
		var visited = new HashSet<XamlResourceSummary>();
		var pending = new Stack<XamlResourceSummary>();
		pending.Push(root);
		while (pending.Count > 0)
		{
			var summary = pending.Pop();
			if (!visited.Add(summary))
				continue;

			unresolved ??= summary.UnanalyzedDictionary;
			// Dictionary code-behind can add or replace entries declared in the XAML.
			if (!applicationRoot || !ReferenceEquals(root, summary))
				unresolved ??= summary.XClass;

			foreach (var entry in summary.Resources)
				entries.Add((entry, summary.RelativePath));

			foreach (var merged in summary.MergedDictionaries)
			{
				var target = merged.Source is string source
					? ResolveSource(summary.RelativePath, source, byPath, compilation.Assembly.Identity)
					: ResolveType(merged.NamespaceUri!, merged.TypeName!, byClass, xmlnsCache, compilation);
				if (target is null || target.ParseFailed)
				{
					unresolved ??= merged.Source ?? $"{merged.NamespaceUri}:{merged.TypeName}";
					continue;
				}
				pending.Push(target);
			}
		}

		return unresolved is null;
	}

	static XamlResourceSummary? ResolveSource(string declaringPath, string source, Dictionary<string, XamlResourceSummary> byPath, AssemblyIdentity assembly)
	{
		const string assemblyQualifier = ";assembly=";
		var assemblyIndex = source.IndexOf(assemblyQualifier, StringComparison.Ordinal);
		if (assemblyIndex >= 0)
		{
			if (!AssemblyIdentityComparer.Default.ReferenceMatchesDefinition(source.Substring(assemblyIndex + assemblyQualifier.Length), assembly))
				return null;
			source = source.Substring(0, assemblyIndex);
		}

		var queryIndex = source.IndexOf('?');
		if (queryIndex >= 0)
			source = source.Substring(0, queryIndex);
		source = Normalize(source);

		string combined;
		if (source.StartsWith("/", StringComparison.Ordinal))
			combined = source.TrimStart('/');
		else
		{
			var directoryEnd = declaringPath.LastIndexOf('/');
			combined = directoryEnd < 0 ? source : declaringPath.Substring(0, directoryEnd + 1) + source;
		}

		var segments = new List<string>();
		foreach (var segment in combined.Split('/'))
		{
			if (segment.Length == 0 || segment == ".")
				continue;
			if (segment == "..")
			{
				if (segments.Count == 0)
					return null;
				segments.RemoveAt(segments.Count - 1);
			}
			else
				segments.Add(segment);
		}

		return byPath.TryGetValue(string.Join("/", segments), out var summary) ? summary : null;
	}

	static XamlResourceSummary? ResolveType(string namespaceUri, string typeName, Dictionary<string, XamlResourceSummary> byClass, AssemblyAttributes xmlnsCache, Compilation compilation)
	{
		if (!new XmlType(namespaceUri, typeName, null).TryResolveTypeSymbol(null, compilation, xmlnsCache, new Dictionary<XmlType, INamedTypeSymbol>(), out var type) || type is null)
			return null;
		return byClass.TryGetValue(type.GetMetadataFullName(), out var summary) ? summary : null;
	}

	static List<INamedTypeSymbol> FindApplicationTypes(Compilation compilation, CancellationToken cancellationToken)
	{
		var applications = new List<INamedTypeSymbol>();
		var applicationType = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Application");
		if (applicationType is null)
			return applications;

		var namespaces = new Stack<INamespaceSymbol>();
		namespaces.Push(compilation.Assembly.GlobalNamespace);
		var types = new Stack<INamedTypeSymbol>();
		while (namespaces.Count > 0)
		{
			cancellationToken.ThrowIfCancellationRequested();
			var ns = namespaces.Pop();
			foreach (var nestedNamespace in ns.GetNamespaceMembers())
				namespaces.Push(nestedNamespace);
			foreach (var type in ns.GetTypeMembers())
				types.Push(type);
		}

		while (types.Count > 0)
		{
			var type = types.Pop();
			foreach (var nested in type.GetTypeMembers())
				types.Push(nested);
			if (type.TypeKind != TypeKind.Class || type.IsAbstract)
				continue;
			for (var baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType)
			{
				if (SymbolEqualityComparer.Default.Equals(baseType, applicationType))
				{
					applications.Add(type);
					break;
				}
			}
		}

		return applications;
	}

	static readonly HashSet<string> s_readOnlyResourceMembers = new(StringComparer.Ordinal)
	{
		"TryGetValue", "ContainsKey", "Contains", "GetEnumerator", "Equals", "GetHashCode", "ToString", "Count", "Keys", "Values",
	};

	/// <summary>
	/// Whether a type can change its resources or inherits from a resource owner we can't analyze.
	/// </summary>
	internal static bool ModifiesResourcesInCode(ITypeSymbol type, Compilation compilation, Dictionary<ITypeSymbol, bool> cache, CancellationToken cancellationToken)
	{
		if (cache.TryGetValue(type, out var cached))
			return cached;

		var result = false;
		var resourcesProvider = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.IResourcesProvider");
		for (var current = type as INamedTypeSymbol; current is not null && !result; current = current.BaseType)
		{
			if (!SymbolEqualityComparer.Default.Equals(current.ContainingAssembly, compilation.Assembly))
			{
				result = resourcesProvider is not null
					&& !SymbolEqualityComparer.Default.Equals(current.ContainingAssembly, resourcesProvider.ContainingAssembly)
					&& current.AllInterfaces.Contains(resourcesProvider, SymbolEqualityComparer.Default);
				break;
			}
			foreach (var reference in current.DeclaringSyntaxReferences)
			{
				var declaration = reference.GetSyntax(cancellationToken);
				if (ModifiesResources(declaration, compilation, cancellationToken))
				{
					result = true;
					break;
				}
			}
		}

		cache[type] = result;
		return result;
	}

	static bool ModifiesResources(SyntaxNode declaration, Compilation compilation, CancellationToken cancellationToken)
	{
		SemanticModel? semanticModel = null;
		foreach (var node in declaration.DescendantNodes())
		{
			switch (node)
			{
				case AssignmentExpressionSyntax assignment when MentionsResources(assignment.Left):
					return true;
				case AssignmentExpressionSyntax assignment when IsResourceReference(assignment.Right):
				case EqualsValueClauseSyntax initializer when IsResourceReference(initializer.Value):
				case ArgumentSyntax argument when IsResourceReference(argument.Expression):
				case ReturnStatementSyntax { Expression: { } expression } when IsResourceReference(expression):
				case ArrowExpressionClauseSyntax arrow when IsResourceReference(arrow.Expression):
					return true;
				case ThisExpressionSyntax instance when instance.Parent is not MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax }
					&& !IsGeneratedInitializer(instance):
					// The owner can be used to change its dictionary without mentioning Resources here.
					return true;
				case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } } invocation
					when (semanticModel ??= compilation.GetSemanticModel(declaration.SyntaxTree))
						.GetSymbolInfo(invocation, cancellationToken).Symbol is IMethodSymbol { IsExtensionMethod: true }:
					return true;
				case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax memberAccess }
					when !s_readOnlyResourceMembers.Contains(memberAccess.Name.Identifier.Text) && MentionsResources(memberAccess.Expression):
					return true;
			}
		}

		return false;

		static bool IsGeneratedInitializer(ThisExpressionSyntax instance)
			=> instance.FirstAncestorOrSelf<MethodDeclarationSyntax>() is { } method
				&& method.Identifier.ValueText is "InitializeComponent" or "InitializeComponentRuntime"
				&& method.AttributeLists.SelectMany(static list => list.Attributes).Any(static attribute =>
					attribute.Name.ToString() == "global::System.CodeDom.Compiler.GeneratedCode"
					&& attribute.ArgumentList?.Arguments.FirstOrDefault()?.Expression is LiteralExpressionSyntax literal
					&& literal.Token.ValueText == "Microsoft.Maui.Controls.SourceGen");

		static bool MentionsResources(SyntaxNode node)
			=> node.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>()
				.Any(static identifier => identifier.Identifier.Text is "Resources" or "MergedDictionaries");

		static bool IsResourceReference(ExpressionSyntax expression) => expression switch
		{
			IdentifierNameSyntax name => name.Identifier.ValueText is "Resources" or "MergedDictionaries",
			MemberAccessExpressionSyntax access => IsResourceReference(access.Name),
			ParenthesizedExpressionSyntax parenthesized => IsResourceReference(parenthesized.Expression),
			CastExpressionSyntax cast => IsResourceReference(cast.Expression),
			ConditionalExpressionSyntax conditional => IsResourceReference(conditional.WhenTrue) || IsResourceReference(conditional.WhenFalse),
			_ => false,
		};
	}

	static string GetRegistrationClass(string assemblyName)
		=> "__GenericResourcesRegistration_" + string.Concat(assemblyName.Select(static c => ((int)c).ToString("X4", CultureInfo.InvariantCulture)));

	public static EquatableArray<string> GetReferencedRegistrations(Compilation compilation, CancellationToken cancellationToken)
	{
		var registrations = new SortedSet<string>(StringComparer.Ordinal);
		if (compilation.GetTypeByMetadataName(AttributeTypeName) is not { } attribute)
			return default;

		foreach (var reference in compilation.References)
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (!reference.Properties.Aliases.IsDefaultOrEmpty && !reference.Properties.Aliases.Contains("global"))
				continue;
			if (compilation.GetAssemblyOrModuleSymbol(reference) is not IAssemblySymbol assembly
				|| !assembly.GetAttributes().Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, attribute)))
				continue;

			var className = "__XamlGeneratedCode__." + GetRegistrationClass(assembly.Name);
			if (compilation.GetTypeByMetadataName(className) is { DeclaredAccessibility: Accessibility.Public } registration
				&& SymbolEqualityComparer.Default.Equals(registration.ContainingAssembly, assembly))
				registrations.Add(className);
		}
		return new EquatableArray<string>(registrations.ToArray());
	}

	public static string GenerateReferencedRegistrations(EquatableArray<string> registrations)
	{
		var sb = new StringBuilder();
		sb.AppendLine(GeneratorHelpers.AutoGeneratedHeaderText);
		sb.AppendLine("namespace __XamlGeneratedCode__");
		sb.AppendLine("{");
		sb.AppendLine("\tinternal static class __ReferencedGenericResourcesRegistration");
		sb.AppendLine("\t{");
		sb.AppendLine("#pragma warning disable CA2255 // The ModuleInitializer attribute should not be used in libraries");
		sb.AppendLine("\t\t[global::System.Runtime.CompilerServices.ModuleInitializer]");
		sb.AppendLine("\t\tinternal static void Register()");
		sb.AppendLine("\t\t{");
		foreach (var registration in registrations)
			sb.AppendLine($"\t\t\tglobal::{registration}.EnsureRegistered();");
		sb.AppendLine("\t\t}");
		sb.AppendLine("#pragma warning restore CA2255");
		sb.AppendLine("\t}");
		sb.AppendLine("}");
		return sb.ToString();
	}

	public static string GenerateRegistration(GenericResourceInfo info)
	{
		var sb = new StringBuilder();
		sb.AppendLine(GeneratorHelpers.AutoGeneratedHeaderText);
		sb.AppendLine("#nullable enable");
		sb.AppendLine();
		sb.AppendLine($"[assembly: global::{AttributeTypeName}(typeof({info.RegistrationType}))]");
		sb.AppendLine();
		sb.AppendLine("namespace __XamlGeneratedCode__");
		sb.AppendLine("{");
		sb.AppendLine("\t[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
		sb.AppendLine($"\t{(info.IsApplicationProject ? "internal" : "public")} static class {info.RegistrationClass}");
		sb.AppendLine("\t{");
		sb.AppendLine("\t\t// Both module initialization and consuming assemblies trigger this constructor.");
		sb.AppendLine($"\t\tstatic {info.RegistrationClass}() => global::{RegistryTypeName}.Register(static () => new {info.RegistrationType}(), isApplication: {(info.IsApplicationProject ? "true" : "false")});");
		sb.AppendLine("#pragma warning disable CA2255 // The ModuleInitializer attribute should not be used in libraries");
		sb.AppendLine("\t\t[global::System.Runtime.CompilerServices.ModuleInitializer]");
		sb.AppendLine($"\t\t{(info.IsApplicationProject ? "internal" : "public")} static void EnsureRegistered() {{ }}");
		sb.AppendLine("#pragma warning restore CA2255");
		sb.AppendLine("\t}");
		sb.AppendLine("}");
		return sb.ToString();
	}

	public static void ReportDiagnostics(SourceProductionContext context, GenericResourceInfo info)
	{
		if (!info.HasGeneric || info.GenericPath is null)
			return;

		foreach (var shadowed in info.ShadowedResources)
		{
			context.ReportDiagnostic(Diagnostic.Create(
				Descriptors.GenericResourceShadowed,
				LocationHelpers.LocationCreate(shadowed.Path, shadowed.Line, shadowed.Column, shadowed.Line, shadowed.Column),
				shadowed.Key,
				shadowed.Path));
		}

		if (!info.Enabled && info.DisabledReason is not null)
		{
			context.ReportDiagnostic(Diagnostic.Create(
				Descriptors.GenericResourceResolutionDisabled,
				LocationHelpers.LocationCreate(info.GenericPath, 1, 1, 1, 1),
				info.DisabledReason));
		}
	}
}
