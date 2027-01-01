using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Maui.Controls.BindingSourceGen;
using Microsoft.Maui.Controls.SourceGen.TypeConverters;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls.SourceGen;

/// <summary>A keyed resource defined directly in a resource dictionary.</summary>
sealed record XamlResourceEntry(string Key, string NamespaceUri, string TypeName, bool HasTypeArguments, int Line, int Column);

/// <summary>A dictionary dependency or a collection entry that may be initialized with the dictionary.</summary>
sealed record XamlMergedDictionary(string? Source, XmlType? Type, bool ExposesKeys, bool IsCollectionEntry = false, bool MayBeLazy = false);

sealed record PotentiallyEagerResource(XmlType Type);

/// <summary>The resources a XAML file defines, computed from its XAML only so it is cached per file.</summary>
sealed record XamlResourceSummary(
	string RelativePath,
	bool IsGeneric,
	bool IsExplicitGeneric,
	bool GenericResolutionEnabled,
	bool IsAndroidApplication,
	bool ParseFailed,
	string? XClass,
	string NoWarn,
	XmlType? CustomRootType,
	bool HasResourcesProperty,
	bool HasEagerStaticResource,
	EquatableArray<PotentiallyEagerResource> PotentiallyEagerResources,
	string? UnanalyzedDictionary,
	string? UnanalyzedMerge,
	bool HasImplicitStyle,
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
	bool HasCompleteKeyList,
	string? DisabledReason,
	EquatableArray<GenericResourceKey> GenericKeys,
	EquatableArray<string> ApplicationKeys,
	EquatableArray<ShadowedGenericResource> ShadowedResources)
{
	public static GenericResourceInfo None { get; } = new(false, null, null, null, false, false, false, null, default, default, default);
}

sealed record ReferencedGenericResourceRegistration(string QualifiedName, string? Keys);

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
	internal const string KeyListMetadataName = "Microsoft.Maui.Controls.Xaml.GenericResourceKeys";

	internal static string Normalize(string path) => path.Replace('\\', '/');

	public static XamlResourceSummary? Summarize((XamlProjectItemForIC? Item, AssemblyAttributes XmlnsCache) input, CancellationToken cancellationToken)
	{
		var (item, xmlnsCache) = input;
		if (item?.ProjectItem.RelativePath is not string relativePath)
			return null;

		var projectItem = item.ProjectItem;
		var path = Normalize(relativePath);
		if (item.Xaml is null)
			return ParseFailed();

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
			return ParseFailed();

		var xClass = root.Properties.TryGetValue(XmlName.xClass, out var classNode) ? (classNode as ValueNode)?.Value as string : null;

		var resources = new List<XamlResourceEntry>();
		var merged = new List<XamlMergedDictionary>();
		var potentiallyEager = new List<PotentiallyEagerResource>();
		string? unanalyzedDictionary = null;
		string? unanalyzedMerge = null;
		var hasImplicitStyle = false;
		var isDictionary = IsResourceDictionary(root);
		var customRootType = IsMauiNamespace(root.XmlType.NamespaceUri) ? null : root.XmlType;
		var hasResourcesProperty = TryGetProperty(root, "Resources", out var resourcesNode);
		var isDictionaryRoot = isDictionary || customRootType is not null;
		var platformSelectionFailed = isDictionaryRoot && !TrySelectPlatform(root, projectItem);
		if (hasResourcesProperty)
			AddResources(resourcesNode, projectItem, resources, merged, ref unanalyzedDictionary, ref unanalyzedMerge, ref hasImplicitStyle);
		else if (isDictionary || customRootType is not null)
			AddDictionary(root, projectItem, resources, merged, ref unanalyzedDictionary, ref unanalyzedMerge, ref hasImplicitStyle);
		else if (projectItem.IsGeneric)
			unanalyzedDictionary = root.XmlType.Name;

		var hasEagerStaticResource = platformSelectionFailed || (isDictionaryRoot && (projectItem.Inflator & XamlInflator.Runtime) == 0
			? HasEagerEntries(root, projectItem, potentiallyEager)
			: (isDictionaryRoot || projectItem.IsGeneric) && HasStaticResourceReference(root));
		return new XamlResourceSummary(
			path,
			projectItem.IsGeneric,
			projectItem.IsExplicitGeneric,
			projectItem.GenericResourceResolution,
			projectItem.IsAndroidApplication,
			false,
			xClass,
			projectItem.NoWarn,
			customRootType,
			hasResourcesProperty,
			hasEagerStaticResource,
			new EquatableArray<PotentiallyEagerResource>(potentiallyEager.ToArray()),
			unanalyzedDictionary,
			unanalyzedMerge,
			hasImplicitStyle,
			new EquatableArray<XamlResourceEntry>(resources.ToArray()),
			new EquatableArray<XamlMergedDictionary>(merged.ToArray()));

		XamlResourceSummary ParseFailed() => new(path, projectItem.IsGeneric, projectItem.IsExplicitGeneric,
			projectItem.GenericResourceResolution, projectItem.IsAndroidApplication, true, null, projectItem.NoWarn, null, false, false, default, null, null, false, default, default);
	}

	static bool TrySelectPlatform(ElementNode dictionary, ProjectItem item)
	{
		if ((item.Inflator & XamlInflator.Runtime) == 0
			&& item.TargetFramework is { } framework && new SimplifyOnPlatformVisitor(framework) is { Target: not null } simplify)
		{
			try
			{
				dictionary.Accept(simplify, null);
			}
			catch (XamlParseException)
			{
				// The initializer reports invalid platform markup; don't produce a standalone factory for it.
				return false;
			}
		}

		return true;
	}

	static bool HasEagerEntries(ElementNode dictionary, ProjectItem item, List<PotentiallyEagerResource> potentiallyEager)
	{
		if (!item.LazyRD)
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
			// SourceGen recognizes direct children of ResourceDictionary, but not its subclasses, as lazy.
			var eager = dictionary.XmlType.Name != "ResourceDictionary" || entry.Properties.ContainsKey(XmlName.xName)
				|| (isStyle && entry.Properties.ContainsKey(new XmlName("", "Class")))
				|| (!entry.Properties.ContainsKey(XmlName.xKey) && !hasKnownTarget);
			if (eager && (item.TrimmableStyles && hasKnownTarget
				? entry.Properties.Any(p => !MarkDeferredStyleContentVisitor.IsContentProperty(p.Key) && HasStaticResourceReference(p.Value))
				: HasStaticResourceReference(entry)))
				return true;

			// XSG only defers keyed entries whose type resolves to a non-string reference type.
			if (!eager && !isStyle && HasStaticResourceReference(entry))
				potentiallyEager.Add(new PotentiallyEagerResource(entry.XmlType));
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
				? HasEagerEntries(element, item, potentiallyEager)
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
			|| element.Properties.Any(static property => property.Key != XmlName._CreateContent && HasStaticResourceReference(property.Value))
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

	static bool IsResourceDictionary(ElementNode node)
	{
		if (node.XmlType.Name != "ResourceDictionary")
			return false;
		var xmlns = node.XmlType.NamespaceUri;
		if (IsMauiNamespace(xmlns))
			return true;
		XmlnsHelper.ParseXmlns(xmlns, out _, out var ns, out var assembly, out _);
		return ns == "Microsoft.Maui.Controls" && assembly is null or "Microsoft.Maui.Controls";
	}

	static void AddResources(INode resourcesNode, ProjectItem item, List<XamlResourceEntry> resources, List<XamlMergedDictionary> merged, ref string? unanalyzedDictionary, ref string? unanalyzedMerge, ref bool hasImplicitStyle)
	{
		if (resourcesNode is ElementNode element && IsResourceDictionary(element))
			AddDictionary(element, item, resources, merged, ref unanalyzedDictionary, ref unanalyzedMerge, ref hasImplicitStyle);
		else if (resourcesNode is ListNode list)
		{
			foreach (var child in list.CollectionItems)
				AddResource(child, resources, ref unanalyzedDictionary, ref hasImplicitStyle);
		}
		else
			AddResource(resourcesNode, resources, ref unanalyzedDictionary, ref hasImplicitStyle);
	}

	static void AddDictionary(ElementNode dictionary, ProjectItem item, List<XamlResourceEntry>? resources, List<XamlMergedDictionary> merged, ref string? unanalyzedDictionary, ref string? unanalyzedMerge, ref bool hasImplicitStyle)
	{
		if (TryGetProperty(dictionary, "Source", out var sourceNode))
		{
			if ((sourceNode as ValueNode)?.Value is string source)
				merged.Add(new XamlMergedDictionary(source, null, resources is not null));
			else
				unanalyzedMerge ??= "ResourceDictionary.Source";
		}

		var entriesAreEager = !item.LazyRD || (item.Inflator & XamlInflator.Runtime) != 0
			|| dictionary.XmlType.Name != "ResourceDictionary";
		foreach (var child in dictionary.CollectionItems)
		{
			if (resources is not null)
				AddResource(child, resources, ref unanalyzedDictionary, ref hasImplicitStyle);
			if (child is not ElementNode element)
				continue;
			var keyed = element.Properties.ContainsKey(XmlName.xKey);
			if (IsResourceDictionary(element))
			{
				// A keyed dictionary is initialized as a resource value, not merged into the parent's key space.
				AddDictionary(element, item, keyed ? null : resources,
					merged, ref unanalyzedDictionary, ref unanalyzedMerge, ref hasImplicitStyle);
			}
			else if (!keyed || entriesAreEager || element.Properties.ContainsKey(XmlName.xName) || element.XmlType.Name == "ResourceDictionary")
				merged.Add(new XamlMergedDictionary(null, element.XmlType, ExposesKeys: !keyed && resources is not null, IsCollectionEntry: true));
			else
				merged.Add(new XamlMergedDictionary(null, element.XmlType, ExposesKeys: false, IsCollectionEntry: true, MayBeLazy: true));
		}

		if (!TryGetProperty(dictionary, "MergedDictionaries", out var mergedNode))
			return;

		IEnumerable<INode> mergedItems = mergedNode is ListNode list ? list.CollectionItems : [mergedNode];
		foreach (var mergedItem in mergedItems)
		{
			if (mergedItem is not ElementNode mergedElement)
			{
				unanalyzedMerge ??= "ResourceDictionary.MergedDictionaries";
				continue;
			}
			if (IsResourceDictionary(mergedElement))
				AddDictionary(mergedElement, item, resources, merged, ref unanalyzedDictionary, ref unanalyzedMerge, ref hasImplicitStyle);
			else
				merged.Add(new XamlMergedDictionary(null, mergedElement.XmlType, resources is not null));
		}
	}

	static void AddResource(INode node, List<XamlResourceEntry> resources, ref string? unanalyzedDictionary, ref bool hasImplicitStyle)
	{
		if (node is not ElementNode resource)
		{
			unanalyzedDictionary ??= "Resources";
			return;
		}
		if (!resource.Properties.TryGetValue(XmlName.xKey, out var keyNode))
		{
			// Unlike implicit styles, an unkeyed dictionary or provider can supply arbitrary string keys.
			if (IsMauiNamespace(resource.XmlType.NamespaceUri) && resource.XmlType.Name == "Style")
				hasImplicitStyle = true;
			else if (!IsMauiNamespace(resource.XmlType.NamespaceUri) || resource.XmlType.Name != "StyleSheet")
				unanalyzedDictionary ??= resource.XmlType.Name;
			return;
		}
		if (keyNode is not ValueNode { Value: string key })
		{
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
		var generic = summaries.FirstOrDefault(static s => s.IsExplicitGeneric) ?? summaries.FirstOrDefault(static s => s.IsGeneric);
		if (generic is null || compilation.GetTypeByMetadataName(RegistryTypeName) is null)
			return GenericResourceInfo.None;

		var byPath = new Dictionary<string, XamlResourceSummary>(StringComparer.Ordinal);
		var byClass = new Dictionary<string, XamlResourceSummary>(StringComparer.Ordinal);
		foreach (var summary in summaries)
		{
			byPath[summary.RelativePath] = summary;
			if (summary.XClass is not null)
				byClass[summary.XClass] = summary;
		}

		// Android apps compile as DLLs. Other app targets can be distinguished from reusable libraries by output kind.
		var isAppOutput = generic.IsAndroidApplication
			|| compilation.Options.OutputKind is OutputKind.ConsoleApplication or OutputKind.WindowsApplication or OutputKind.WindowsRuntimeApplication;
		var applications = isAppOutput ? FindApplicationTypes(compilation, cancellationToken) : [];
		var isApplicationProject = isAppOutput || ConfiguresLocalMauiApplication(compilation, cancellationToken);

		string? disabledReason = null;
		var enabled = generic.GenericResolutionEnabled && applications.Count > 0 && !generic.ParseFailed;

		// Generic.xaml resources. A key defined more than once could resolve to any of its definitions, so it isn't typed.
		var genericEntries = new List<(XamlResourceEntry Entry, string Path)>();
		var closure = new HashSet<XamlResourceSummary>();
		var genericClosureKnown = CollectClosure(generic, byPath, byClass, xmlnsCache, compilation, genericEntries, out var unknownGeneric, out var unknownMerge,
			out var hasImplicitStyle, out var eagerCustomResource, visited: closure);
		var registrationType = GetRegistrationType(generic, compilation, cancellationToken, out var registrationError);
		if (summaries.Count(static s => s.IsExplicitGeneric) > 1)
		{
			registrationType = null;
			registrationError = "more than one XAML file has Generic=\"true\"";
		}
		else if (registrationType is not null && GetEagerDictionary(closure, compilation, xmlnsCache) is { } eagerPath)
		{
			registrationType = null;
			registrationError = $"'{eagerPath}' contains eager StaticResource references that may require an explicit merge";
		}
		else if (registrationType is not null && unknownMerge is not null)
		{
			registrationType = null;
			registrationError = $"the merged dictionary '{unknownMerge}' can't be analyzed for eager StaticResource references";
		}
		else if (registrationType is not null && !generic.IsExplicitGeneric
			&& (eagerCustomResource ?? GetCustomInitializationType(closure, generic, compilation, cancellationToken)) is { } customType)
		{
			registrationType = null;
			registrationError = CustomInitializationReason(customType);
		}
		if (registrationType is null)
		{
			enabled = false;
			disabledReason = registrationError;
		}

		if (!genericClosureKnown && applications.Count > 0)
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
				if (!CollectClosure(applicationXaml, byPath, byClass, xmlnsCache, compilation, applicationEntries, out var unresolved, out _, out _, out _, applicationRoot: true))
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
				if (registrationType is not null)
				{
					var genericDeclarations = new HashSet<(XamlResourceEntry, string)>(genericEntries);
					foreach (var (entry, path) in applicationEntries)
					{
						if (genericKeyNames.Contains(entry.Key) && !genericDeclarations.Contains((entry, path))
							&& !XamlDiagnosticHelpers.IsSuppressed(byPath[path].NoWarn, Descriptors.GenericResourceShadowed.Id))
							shadowed.Add(new ShadowedGenericResource(entry.Key, path, entry.Line, entry.Column));
					}
				}
			}
		}

		// Opting out of the shortcut does not silence registration failures.
		if ((!generic.GenericResolutionEnabled && registrationType is not null)
			|| XamlDiagnosticHelpers.IsSuppressed(generic.NoWarn, GetDisabledDescriptor(registrationType).Id))
			disabledReason = null;

		return new GenericResourceInfo(
			true,
			generic.RelativePath,
			registrationType,
			GetRegistrationClass(compilation.AssemblyName!),
			isApplicationProject,
			enabled,
			genericClosureKnown && !hasImplicitStyle,
			disabledReason,
			new EquatableArray<GenericResourceKey>(genericKeys),
			new EquatableArray<string>(applicationKeys),
			new EquatableArray<ShadowedGenericResource>(shadowed.ToArray()));
	}

	static string? GetEagerDictionary(IEnumerable<XamlResourceSummary> closure, Compilation compilation, AssemblyAttributes xmlns)
	{
		var types = new Dictionary<XmlType, INamedTypeSymbol>();
		foreach (var dictionary in closure)
		{
			if (dictionary.HasEagerStaticResource)
				return dictionary.RelativePath;

			foreach (var candidate in dictionary.PotentiallyEagerResources.AsSpan())
			{
				if (candidate.Type.Name == "ResourceDictionary"
					|| !candidate.Type.TryResolveTypeSymbol(null, compilation, xmlns, types, out var type)
					|| type is null || type.IsValueType || type.SpecialType == SpecialType.System_String)
					return dictionary.RelativePath;
			}
		}

		return null;
	}

	static string? GetCustomInitializationType(IEnumerable<XamlResourceSummary> closure, XamlResourceSummary generic, Compilation compilation, CancellationToken cancellationToken)
	{
		var resourceDictionary = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.ResourceDictionary");
		foreach (var dictionary in closure)
		{
			if (ReferenceEquals(dictionary, generic) || dictionary.XClass is not { } xClass)
				continue;
			var type = compilation.GetTypeByMetadataName(xClass);
			if (type is null || !SymbolEqualityComparer.Default.Equals(type.BaseType, resourceDictionary)
				|| type.InstanceConstructors.Any(c => HasCustomInitialization(c, cancellationToken)))
				return xClass;
		}
		return null;
	}

	static string CustomInitializationReason(string typeName)
		=> $"'{typeName}' may run custom initialization; only use Generic=\"true\" if it can be created without an explicit merge";

	static bool HasCustomResourceInitialization(INamedTypeSymbol type, Compilation compilation)
	{
		if (type.SpecialType != SpecialType.None
			|| type.ContainingAssembly.Name is "Microsoft.Maui.Controls" or "Microsoft.Maui.Controls.Xaml" or "Microsoft.Maui.Graphics" or "Microsoft.Maui" or "Microsoft.Maui.Essentials")
			return false;

		// SourceGen constructs value types eagerly even when keyed. Plain local structs do not run constructor code.
		return !type.IsValueType || !SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.Assembly)
			|| !type.StaticConstructors.IsEmpty || type.InstanceConstructors.Any(static c => !c.IsImplicitlyDeclared);
	}

	static string? GetRegistrationType(XamlResourceSummary generic, Compilation compilation, CancellationToken cancellationToken, out string? error)
	{
		error = null;

		if (compilation.GetTypeByMetadataName("System.Runtime.CompilerServices.ModuleInitializerAttribute") is null)
		{
			error = "the target framework doesn't support module initializers";
			return null;
		}

		var rootType = generic.XClass is string xClass
			? compilation.GetTypeByMetadataName(xClass)
			: InitializeComponentCodeWriter.GetGeneratedRootTypeForResourcePath(generic.RelativePath, compilation);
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

		if (!generic.IsExplicitGeneric && generic.XClass is not null &&
			(!SymbolEqualityComparer.Default.Equals(rootType.BaseType, resourceDictionary) || HasCustomInitialization(constructor, cancellationToken)))
		{
			error = CustomInitializationReason(rootType.GetMetadataFullName());
			return null;
		}

		return rootType.ToFQDisplayString();
	}

	static bool HasCustomInitialization(IMethodSymbol constructor, CancellationToken cancellationToken)
	{
		if (constructor.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellationToken) is not ConstructorDeclarationSyntax declaration
			|| (declaration.Initializer is { } initializer
				&& (!initializer.ThisOrBaseKeyword.IsKind(SyntaxKind.BaseKeyword) || initializer.ArgumentList.Arguments.Count != 0)))
			return true;

		var expression = declaration.ExpressionBody?.Expression;
		if (declaration.Body is { Statements.Count: 1 } body && body.Statements[0] is ExpressionStatementSyntax statement)
			expression = statement.Expression;
		if (expression is not InvocationExpressionSyntax { ArgumentList.Arguments.Count: 0 } invocation
			|| invocation.Expression is not (IdentifierNameSyntax { Identifier.ValueText: "InitializeComponent" }
				or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name.Identifier.ValueText: "InitializeComponent" }))
			return true;

		foreach (var member in constructor.ContainingType.GetMembers())
		{
			if (member is IMethodSymbol { MethodKind: MethodKind.StaticConstructor, IsImplicitlyDeclared: false })
				return true;
			if (member is not (IFieldSymbol { IsConst: false } or IPropertySymbol or IEventSymbol))
				continue;
			foreach (var syntax in member.DeclaringSyntaxReferences)
			{
				if (syntax.GetSyntax(cancellationToken) is VariableDeclaratorSyntax { Initializer: not null }
					or PropertyDeclarationSyntax { Initializer: not null })
					return true;
			}
		}

		return false;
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
		out string? unresolvedMerge,
		out bool hasImplicitStyle,
		out string? eagerCustomResource,
		bool applicationRoot = false,
		HashSet<XamlResourceSummary>? visited = null)
	{
		unresolved = null;
		unresolvedMerge = null;
		hasImplicitStyle = false;
		eagerCustomResource = null;
		var checkCustomInitialization = !applicationRoot && !root.IsExplicitGeneric;
		var visitedWithKeys = new HashSet<XamlResourceSummary>();
		HashSet<XamlResourceSummary>? visitedWithoutKeys = null;
		Dictionary<XmlType, INamedTypeSymbol>? types = null;
		var dictionaryType = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.ResourceDictionary");
		var pending = new Stack<(XamlResourceSummary Summary, bool ExposesKeys)>();
		pending.Push((root, true));
		while (pending.Count > 0)
		{
			var (summary, exposesKeys) = pending.Pop();
			if (!(exposesKeys ? visitedWithKeys : visitedWithoutKeys ??= new()).Add(summary))
				continue;
			visited?.Add(summary);

			var isApplicationRoot = applicationRoot && ReferenceEquals(root, summary);
			if (summary.CustomRootType is { } customType)
			{
				if (isApplicationRoot)
				{
					if (!summary.HasResourcesProperty)
						continue;
				}
				else if (dictionaryType is null
					|| !customType.TryResolveTypeSymbol(null, compilation, xmlnsCache, types ??= new(), out var rootType)
					|| rootType is null || !rootType.InheritsFrom(dictionaryType, null))
				{
					unresolvedMerge ??= summary.RelativePath;
					if (exposesKeys)
						unresolved ??= summary.RelativePath;
					continue;
				}
			}

			unresolvedMerge ??= summary.UnanalyzedMerge;
			if (exposesKeys)
			{
				hasImplicitStyle |= summary.HasImplicitStyle;
				unresolved ??= summary.UnanalyzedDictionary ?? summary.UnanalyzedMerge;
				// Dictionary code-behind can add or replace entries declared in the XAML.
				if (!isApplicationRoot)
					unresolved ??= summary.XClass;

				foreach (var entry in summary.Resources.AsSpan())
					entries.Add((entry, summary.RelativePath));
			}

			foreach (var merged in summary.MergedDictionaries.AsSpan())
			{
				var targetExposesKeys = exposesKeys && merged.ExposesKeys;
				if (applicationRoot && !targetExposesKeys)
					continue;
				XamlResourceSummary? target;
				if (merged.Source is string source)
					target = ResolveSource(summary.RelativePath, source, byPath, compilation.Assembly.Identity);
				else
				{
					if (merged.MayBeLazy && !checkCustomInitialization)
						continue;
					var type = merged.Type!.TryResolveTypeSymbol(null, compilation, xmlnsCache, types ??= new(), out var resolvedType) ? resolvedType : null;
					// A keyed value type is still constructed during dictionary initialization.
					if (merged.MayBeLazy && type is not { IsValueType: true })
						continue;
					if (merged.IsCollectionEntry && type is not null && (dictionaryType is null || !type.InheritsFrom(dictionaryType, null)))
					{
						if (checkCustomInitialization && eagerCustomResource is null && HasCustomResourceInitialization(type, compilation))
							eagerCustomResource = type.GetMetadataFullName();
						continue;
					}
					target = type is not null && SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.Assembly)
						&& byClass.TryGetValue(type.OriginalDefinition.GetMetadataFullName(), out var typedSummary) ? typedSummary : null;
				}
				if (target is null || target.ParseFailed)
				{
					var unresolvedTarget = merged.Source ?? $"{merged.Type!.NamespaceUri}:{merged.Type.Name}";
					unresolvedMerge ??= unresolvedTarget;
					if (targetExposesKeys)
						unresolved ??= unresolvedTarget;
					continue;
				}
				pending.Push((target, targetExposesKeys));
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

		try
		{
			var resourcePath = RDSourceConverter.GetResourcePath(source, declaringPath);
			return byPath.TryGetValue(resourcePath, out var summary) ? summary : null;
		}
		catch (UriFormatException)
		{
			return null; // CollectClosure reports the unresolved dictionary.
		}
	}

	// In a multi-project app, the shared DLL configures its own Application on the platform host's builder.
	static bool ConfiguresLocalMauiApplication(Compilation compilation, CancellationToken cancellationToken)
	{
		// Controls and Controls.Xaml both define AppHostBuilderExtensions; UseMauiApp lives in Controls.Xaml.
		var xamlAssembly = compilation.SourceModule.ReferencedAssemblySymbols.FirstOrDefault(static assembly => assembly.Name == "Microsoft.Maui.Controls.Xaml");
		if (xamlAssembly?.GetTypeByMetadataName("Microsoft.Maui.Controls.Hosting.AppHostBuilderExtensions") is not { } extensions)
			return false;

		foreach (var tree in compilation.SyntaxTrees)
		{
			SemanticModel? model = null;
			foreach (var node in tree.GetRoot(cancellationToken).DescendantNodes())
			{
				if (node is not GenericNameSyntax { Identifier.ValueText: "UseMauiApp", Arity: 1 } name)
					continue;

				ExpressionSyntax target = name.Parent switch
				{
					MemberAccessExpressionSyntax access when access.Name == name => access,
					MemberBindingExpressionSyntax binding => binding,
					_ => name,
				};
				if (target.Parent is InvocationExpressionSyntax invocation && invocation.Expression == target
					&& (model ??= compilation.GetSemanticModel(tree)).GetSymbolInfo(invocation, cancellationToken).Symbol is IMethodSymbol method
					&& SymbolEqualityComparer.Default.Equals((method.ReducedFrom ?? method).ContainingType, extensions)
					&& method.TypeArguments[0] is INamedTypeSymbol { TypeKind: TypeKind.Class } app
					&& SymbolEqualityComparer.Default.Equals(app.ContainingAssembly, compilation.Assembly))
					return true;
			}
		}

		return false;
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
				case ConditionalAccessExpressionSyntax access when MentionsResources(access.Expression)
					&& access.WhenNotNull.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>()
						.Any(static call => call.Expression is not MemberBindingExpressionSyntax member
							|| !s_readOnlyResourceMembers.Contains(member.Name.Identifier.ValueText)):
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

	internal static string? ReadKeyList(ImmutableArray<AttributeData> attributes)
		=> attributes.FirstOrDefault(static a => a.AttributeClass?.GetMetadataFullName() == "System.Reflection.AssemblyMetadataAttribute"
			&& a.ConstructorArguments.Length == 2 && a.ConstructorArguments[0].Value is KeyListMetadataName)?.ConstructorArguments[1].Value as string;

	public static EquatableArray<ReferencedGenericResourceRegistration> GetReferencedRegistrations(Compilation compilation, CancellationToken cancellationToken)
	{
		if (compilation.GetTypeByMetadataName(AttributeTypeName) is not { } attribute
			|| compilation.GetTypeByMetadataName("System.Runtime.CompilerServices.ModuleInitializerAttribute") is null
			|| compilation.GetTypeByMetadataName(RegistryTypeName) is not { } registry
			|| registry.GetMembers("RegisterReferencedLibrary").IsEmpty)
			return default;

		var registrations = new SortedDictionary<string, ReferencedGenericResourceRegistration>(StringComparer.Ordinal);
		foreach (var reference in compilation.References)
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (!reference.Properties.Aliases.IsDefaultOrEmpty && !reference.Properties.Aliases.Contains("global"))
				continue;
			if (compilation.GetAssemblyOrModuleSymbol(reference) is not IAssemblySymbol assembly)
				continue;
			var attributes = assembly.GetAttributes();
			if (!attributes.Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, attribute)))
				continue;

			var className = "__XamlGeneratedCode__." + GetRegistrationClass(assembly.Name);
			if (assembly.GetTypeByMetadataName(className) is not { DeclaredAccessibility: Accessibility.Public } registration
				|| !registration.GetMembers("EnsureRegistered").Any(static member => member is IMethodSymbol
				{ IsStatic: true, ReturnsVoid: true, Arity: 0, Parameters.Length: 0, DeclaredAccessibility: Accessibility.Public }))
				continue;

			var keys = ReadKeyList(attributes);
			if (keys is not "")
			{
				var qualifiedName = $"{className}, {assembly.Identity.GetDisplayName()}";
				registrations[qualifiedName] = new(qualifiedName, keys);
			}
		}
		return new EquatableArray<ReferencedGenericResourceRegistration>(registrations.Values.ToArray());
	}

	public static string GenerateReferencedRegistrations(EquatableArray<ReferencedGenericResourceRegistration> registrations)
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
		foreach (var registration in registrations.AsSpan())
		{
			var qualifiedName = SymbolDisplay.FormatLiteral(registration.QualifiedName, true);
			var keys = registration.Keys is { } known
				? $"new string[] {{ {string.Join(", ", known.Split('\0').Skip(1).Select(static key => SymbolDisplay.FormatLiteral(key, true)))} }}"
				: "null";
			sb.AppendLine($"\t\t\tglobal::{RegistryTypeName}.RegisterReferencedLibrary(static () =>");
			sb.AppendLine("\t\t\t{");
			// A literal lets the trimmer see the target. At runtime a replacement library may no longer opt in.
			sb.AppendLine($"\t\t\t\tif (global::System.Type.GetType({qualifiedName}, throwOnError: false)?.GetMethod(\"EnsureRegistered\") is {{ }} register)");
			sb.AppendLine("\t\t\t\t\tregister.CreateDelegate<global::System.Action>()();");
			sb.AppendLine($"\t\t\t}}, {keys});");
		}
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
		if (!info.IsApplicationProject && info.HasCompleteKeyList)
		{
			// XAML keys cannot contain NUL, including when written as XML character references.
			var keys = string.Concat(info.GenericKeys.Select(static key => "\0" + key.Key));
			sb.AppendLine($"[assembly: global::System.Reflection.AssemblyMetadata(\"{KeyListMetadataName}\", {SymbolDisplay.FormatLiteral(keys, true)})]");
		}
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
				GetDisabledDescriptor(info.RegistrationType),
				LocationHelpers.LocationCreate(info.GenericPath, 1, 1, 1, 1),
				info.DisabledReason));
		}
	}

	static DiagnosticDescriptor GetDisabledDescriptor(string? registrationType)
		=> registrationType is null ? Descriptors.GenericResourceRegistrationDisabled : Descriptors.GenericResourceResolutionDisabled;
}
