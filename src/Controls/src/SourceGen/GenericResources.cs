using System;
using System.Collections.Generic;
using System.Collections.Immutable;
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
	string? LibraryRegistrationType,
	EquatableArray<string> ReferencedRegistrations,
	bool Enabled,
	string? DisabledReason,
	EquatableArray<GenericResourceKey> GenericKeys,
	EquatableArray<string> ApplicationKeys,
	EquatableArray<ShadowedGenericResource> ShadowedResources)
{
	public static GenericResourceInfo None { get; } = new(false, null, null, null, default, false, null, default, default, default);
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
	internal const string RegistryTypeName = "Microsoft.Maui.Controls.Internals.GenericResourceRegistry";
	internal const string AttributeTypeName = "Microsoft.Maui.Controls.Xaml.GenericResourcesAttribute";
	const string GeneratedNamespace = "__XamlGeneratedCode__";
	const string ModuleInitializerTypeName = "System.Runtime.CompilerServices.ModuleInitializerAttribute";

	internal static string Normalize(string path) => path.Replace('\\', '/');

	public static XamlResourceSummary? Summarize((XamlProjectItemForIC? Item, AssemblyAttributes XmlnsCache) input, CancellationToken cancellationToken)
	{
		var (item, xmlnsCache) = input;
		if (item?.ProjectItem.RelativePath is not string relativePath)
			return null;

		var projectItem = item.ProjectItem;
		var path = Normalize(relativePath);
		if (item.Xaml is null)
			return new XamlResourceSummary(path, projectItem.IsGeneric, projectItem.GenericResourceResolution, true, null, default, default);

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
			return new XamlResourceSummary(path, projectItem.IsGeneric, projectItem.GenericResourceResolution, true, null, default, default);

		var xClass = root.Properties.TryGetValue(XmlName.xClass, out var classNode) ? (classNode as ValueNode)?.Value as string : null;

		var resources = new List<XamlResourceEntry>();
		var merged = new List<XamlMergedDictionary>();
		if (TryGetProperty(root, "Resources", out var resourcesNode))
			AddResources(resourcesNode, resources, merged);
		else if (IsResourceDictionary(root))
			AddDictionary(root, resources, merged);

		return new XamlResourceSummary(
			path,
			projectItem.IsGeneric,
			projectItem.GenericResourceResolution,
			false,
			xClass,
			new EquatableArray<XamlResourceEntry>(resources.ToArray()),
			new EquatableArray<XamlMergedDictionary>(merged.ToArray()));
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

	static void AddResources(INode resourcesNode, List<XamlResourceEntry> resources, List<XamlMergedDictionary> merged)
	{
		if (resourcesNode is ElementNode element && IsResourceDictionary(element))
			AddDictionary(element, resources, merged);
		else if (resourcesNode is ElementNode single)
		{
			if (single.Properties.ContainsKey(XmlName.xKey) || (IsMauiNamespace(single.XmlType.NamespaceUri) && single.XmlType.Name == "Style"))
				AddResource(single, resources);
			else
				merged.Add(new XamlMergedDictionary(null, single.XmlType.NamespaceUri, single.XmlType.Name));
		}
		else if (resourcesNode is ListNode list)
		{
			foreach (var child in list.CollectionItems)
			{
				if (child is ElementNode childElement)
					AddResource(childElement, resources);
			}
		}
	}

	static void AddDictionary(ElementNode dictionary, List<XamlResourceEntry> resources, List<XamlMergedDictionary> merged)
	{
		if (TryGetProperty(dictionary, "Source", out var sourceNode) && (sourceNode as ValueNode)?.Value is string source)
			merged.Add(new XamlMergedDictionary(source, null, null));

		foreach (var child in dictionary.CollectionItems)
		{
			if (child is ElementNode childElement)
				AddResource(childElement, resources);
		}

		if (!TryGetProperty(dictionary, "MergedDictionaries", out var mergedNode))
			return;

		IEnumerable<INode> mergedItems = mergedNode is ListNode list ? list.CollectionItems : [mergedNode];
		foreach (var mergedItem in mergedItems)
		{
			if (mergedItem is not ElementNode mergedElement)
				continue;
			if (IsResourceDictionary(mergedElement))
				AddDictionary(mergedElement, resources, merged);
			else
				merged.Add(new XamlMergedDictionary(null, mergedElement.XmlType.NamespaceUri, mergedElement.XmlType.Name));
		}
	}

	static void AddResource(ElementNode resource, List<XamlResourceEntry> resources)
	{
		if (!resource.Properties.TryGetValue(XmlName.xKey, out var keyNode) || (keyNode as ValueNode)?.Value is not string key)
			return;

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
		if (compilation.GetTypeByMetadataName(RegistryTypeName) is null)
			return GenericResourceInfo.None;

		var referencedRegistrations = FindReferencedRegistrations(compilation);
		if (generic is null && referencedRegistrations.Length == 0)
			return GenericResourceInfo.None;

		var applications = FindApplicationTypes(compilation, cancellationToken);
		var isApplicationProject = applications.Count > 0;
		if (!isApplicationProject)
			referencedRegistrations = [];
		if (generic is null)
			return GenericResourceInfo.None with { ReferencedRegistrations = new EquatableArray<string>(referencedRegistrations) };

		var byPath = new Dictionary<string, XamlResourceSummary>(StringComparer.OrdinalIgnoreCase);
		var byClass = new Dictionary<string, XamlResourceSummary>(StringComparer.Ordinal);
		foreach (var summary in summaries)
		{
			byPath[summary.RelativePath] = summary;
			if (summary.XClass is not null)
				byClass[summary.XClass] = summary;
		}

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
		var genericClosureKnown = CollectClosure(generic, byPath, byClass, xmlnsCache, compilation, genericEntries, out var unresolvedGeneric);
		if (!genericClosureKnown && enabled)
		{
			enabled = false;
			disabledReason ??= $"Generic.xaml uses a resource dictionary that can't be analyzed at build time ('{unresolvedGeneric}')";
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
				if (!CollectClosure(applicationXaml, byPath, byClass, xmlnsCache, compilation, applicationEntries, out var unresolved))
				{
					enabled = false;
					disabledReason ??= $"the application resources merge a resource dictionary that can't be analyzed at build time ('{unresolved}')";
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
			registrationType is not null && !isApplicationProject ? GetLibraryRegistrationName(compilation.Assembly.Name) : null,
			new EquatableArray<string>(referencedRegistrations),
			enabled,
			disabledReason,
			new EquatableArray<GenericResourceKey>(genericKeys),
			new EquatableArray<string>(applicationKeys),
			new EquatableArray<ShadowedGenericResource>(shadowed.ToArray()));
	}

	static string GetLibraryRegistrationName(string assemblyName)
		=> "__GenericResources_" + BitConverter.ToString(Encoding.UTF8.GetBytes(assemblyName)).Replace("-", "");

	static string[] FindReferencedRegistrations(Compilation compilation)
	{
		if (compilation.GetTypeByMetadataName(ModuleInitializerTypeName) is null
			|| compilation.GetTypeByMetadataName(AttributeTypeName) is not { } marker)
			return [];

		var names = new SortedSet<string>(StringComparer.Ordinal);
		foreach (var reference in compilation.References)
		{
			if (!reference.Properties.Aliases.IsDefaultOrEmpty && !reference.Properties.Aliases.Contains("global"))
				continue;
			if (compilation.GetAssemblyOrModuleSymbol(reference) is not IAssemblySymbol assembly
				|| !assembly.GetAttributes().Any(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, marker)))
				continue;

			var name = $"{GeneratedNamespace}.{GetLibraryRegistrationName(assembly.Name)}";
			if (assembly.GetTypeByMetadataName(name) is { DeclaredAccessibility: Accessibility.Public } registration
				&& registration.GetMembers("EnsureRegistered").Any(static member => member is IMethodSymbol
					{ IsStatic: true, DeclaredAccessibility: Accessibility.Public, Parameters.Length: 0 }))
				names.Add(registration.ToFQDisplayString());
		}
		return names.ToArray();
	}

	static string? GetRegistrationType(XamlResourceSummary generic, Compilation compilation, out string? error)
	{
		error = null;
		if (compilation.GetTypeByMetadataName(ModuleInitializerTypeName) is null)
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

		if (!constructor.GetAttributes().Any(static attribute =>
			attribute.AttributeClass?.GetMetadataFullName() == "System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute"))
		{
			for (var type = rootType; type is not null; type = type.BaseType)
			{
				if (type.GetMembers().Any(static member => member is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true }))
				{
					error = $"'{rootType.GetMetadataFullName()}' has required members not set by its parameterless constructor";
					return null;
				}
			}
		}

		return rootType.ToFQDisplayString();
	}

	/// <summary>
	/// Collects the resources of a dictionary and of the dictionaries it merges, recursively. Returns
	/// <see langword="false"/> when a merged dictionary isn't a XAML file of this project.
	/// </summary>
	static bool CollectClosure(
		XamlResourceSummary root,
		Dictionary<string, XamlResourceSummary> byPath,
		Dictionary<string, XamlResourceSummary> byClass,
		AssemblyAttributes xmlnsCache,
		Compilation compilation,
		List<(XamlResourceEntry Entry, string Path)> entries,
		out string? unresolved)
	{
		unresolved = null;
		var dictionaryType = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.ResourceDictionary");
		var visited = new HashSet<XamlResourceSummary>();
		var pending = new Stack<XamlResourceSummary>();
		pending.Push(root);
		var known = true;
		while (pending.Count > 0)
		{
			var summary = pending.Pop();
			if (!visited.Add(summary))
				continue;

			// A dictionary's constructor can populate or replace entries not declared in XAML.
			if (dictionaryType is not null && summary.XClass is not null
				&& compilation.GetTypeByMetadataName(summary.XClass) is { } classType
				&& classType.InheritsFrom(dictionaryType, null))
			{
				known = false;
				unresolved ??= summary.XClass;
			}

			foreach (var entry in summary.Resources)
				entries.Add((entry, summary.RelativePath));

			foreach (var merged in summary.MergedDictionaries)
			{
				var target = merged.Source is string source
					? ResolveSource(summary.RelativePath, source, byPath)
					: ResolveType(merged.NamespaceUri!, merged.TypeName!, byClass, xmlnsCache, compilation);
				if (target is null || target.ParseFailed)
				{
					known = false;
					unresolved ??= merged.Source ?? $"{merged.NamespaceUri}:{merged.TypeName}";
					continue;
				}
				pending.Push(target);
			}
		}

		return known;
	}

	static XamlResourceSummary? ResolveSource(string declaringPath, string source, Dictionary<string, XamlResourceSummary> byPath)
	{
		if (source.IndexOf(";assembly=", StringComparison.OrdinalIgnoreCase) >= 0)
			return null;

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
		return SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.Assembly)
			&& byClass.TryGetValue(type.GetMetadataFullName(), out var summary) ? summary : null;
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
	/// Whether the code of a type declared in this project (or of its base types declared in this project) can
	/// change its resources or let them escape to code that can change them.
	/// </summary>
	internal static bool ModifiesResourcesInCode(ITypeSymbol type, Compilation compilation, Dictionary<ITypeSymbol, bool> cache, CancellationToken cancellationToken)
	{
		if (cache.TryGetValue(type, out var cached))
			return cached;

		var result = false;
		for (var current = type as INamedTypeSymbol; current is not null && !result; current = current.BaseType)
		{
			if (!SymbolEqualityComparer.Default.Equals(current.ContainingAssembly, compilation.Assembly))
				break;
			foreach (var reference in current.DeclaringSyntaxReferences)
			{
				if (reference.GetSyntax(cancellationToken) is SyntaxNode declaration && ModifiesResources(declaration))
				{
					result = true;
					break;
				}
			}
		}

		cache[type] = result;
		return result;
	}

	static bool ModifiesResources(SyntaxNode declaration)
	{
		foreach (var identifier in declaration.DescendantNodes().OfType<IdentifierNameSyntax>())
		{
			if (identifier.Identifier.ValueText is not ("Resources" or "MergedDictionaries"))
				continue;

			var receiver = identifier.Parent is MemberAccessExpressionSyntax access && access.Name == identifier
				? (ExpressionSyntax)access
				: identifier;
			if (receiver.Parent is MemberAccessExpressionSyntax member && member.Expression == receiver)
			{
				if (member.Parent is InvocationExpressionSyntax && s_readOnlyResourceMembers.Contains(member.Name.Identifier.ValueText))
					continue;
			}
			return true;
		}

		return false;
	}

	public static string GenerateRegistration(GenericResourceInfo info)
	{
		var sb = new StringBuilder();
		sb.AppendLine(GeneratorHelpers.AutoGeneratedHeaderText);
		sb.AppendLine("#nullable enable");
		sb.AppendLine();
		if (info.RegistrationType is not null)
		{
			sb.AppendLine($"[assembly: global::{AttributeTypeName}(typeof({info.RegistrationType}))]");
			sb.AppendLine();
		}
		sb.AppendLine($"namespace {GeneratedNamespace}");
		sb.AppendLine("{");
		sb.AppendLine("\t[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
		sb.AppendLine("\tinternal static class __GenericResourcesRegistration");
		sb.AppendLine("\t{");
		sb.AppendLine("#pragma warning disable CA2255 // The ModuleInitializer attribute should not be used in libraries");
		sb.AppendLine("\t\t[global::System.Runtime.CompilerServices.ModuleInitializer]");
		sb.AppendLine("\t\tinternal static void Register()");
		sb.AppendLine("\t\t{");
		if (info.LibraryRegistrationType is not null)
			sb.AppendLine($"\t\t\t{info.LibraryRegistrationType}.EnsureRegistered();");
		else if (info.RegistrationType is not null)
			sb.AppendLine($"\t\t\tglobal::{RegistryTypeName}.Register(static () => new {info.RegistrationType}(), isApplication: true);");
		foreach (var reference in info.ReferencedRegistrations)
			sb.AppendLine($"\t\t\t{reference}.EnsureRegistered();");
		sb.AppendLine("\t\t}");
		sb.AppendLine("#pragma warning restore CA2255");
		sb.AppendLine("\t}");
		if (info.LibraryRegistrationType is { } libraryRegistration)
		{
			sb.AppendLine();
			sb.AppendLine("\t[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
			sb.AppendLine($"\tpublic static class {libraryRegistration}");
			sb.AppendLine("\t{");
			sb.AppendLine($"\t\tstatic {libraryRegistration}() => global::{RegistryTypeName}.Register(static () => new {info.RegistrationType}(), isApplication: false);");
			sb.AppendLine("\t\tpublic static void EnsureRegistered() { }");
			sb.AppendLine("\t}");
		}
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
