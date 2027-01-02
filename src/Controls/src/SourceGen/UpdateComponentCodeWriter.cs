using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls.SourceGen;

/// <summary>
/// Generates a single <c>UpdateComponent()</c> partial method that applies one absolute
/// previous→current patch for XAML Incremental Hot Reload.
/// </summary>
/// <remarks>
/// <para>
/// The method is emitted UNCONDITIONALLY and is present on EVERY generation — even the first compile
/// and no-op edits — so a XIHR type never gains or loses the method across generations (that member
/// churn is what crashes Roslyn's EnC delta tracking). Its body contains the patch of the last XAML
/// edit, and is EMPTY when there is no pending patch:
/// <code>
/// internal void UpdateComponent()
/// {
///     /* absolute previous→current patch (property sets assign target values); empty when unchanged */
/// }
/// </code>
/// Next to it, a companion type (<see cref="SignalTypeName"/>) carries a fingerprint of the patch. A delta
/// changes the companion only when the patch itself changed, which is the runtime's "is this a XAML
/// change?" signal (see <c>XamlIncrementalHotReloadHandler</c>). Because patch property-sets are absolute, a single patch
/// brings any live instance to the current state regardless of which edit it was last updated to, and a
/// revert to earlier content collapses to the earlier patch — deterministic, revert-stable output for
/// identical XAML (no accumulated chain, no stale intermediate values).
/// </para>
/// <para>
/// Property value encoding strategy (in priority order):
/// <list type="bullet">
/// <item>IC compile-time converters (Color, Thickness, Enum, GridLength, etc.) — same pipeline as <c>InitializeComponent</c>.</item>
/// <item>Language primitives (<c>string</c>, <c>bool</c>, <c>int</c>, <c>double</c>, etc.) — inline literal.</item>
/// <item>Fallback — <c>TypeDescriptor.GetConverter(typeof(T)).ConvertFromInvariantString("value")</c>.</item>
/// <item>Property not found on type — omit that property assignment.</item>
/// </list>
/// </para>
/// <para>
/// When XAML diagnostics are enabled, the patch also re-registers <c>VisualDiagnostics</c> source info on
/// the live objects whose XAML location moved and on the objects it creates (see
/// <see cref="XamlTreeDiff.SourceInfoChanges"/>, https://github.com/dotnet/maui/issues/40605). A structural
/// change live instances can't be patched to is reported by the companion's <c>RequiresReload()</c>.
/// </para>
/// </remarks>
static class UpdateComponentCodeWriter
{
	// Always emit "\n" so generated source is deterministic across OS hosts (CI Windows vs. dev macOS/Linux).
	// Roslyn caches generator output by content hash; per-OS line endings would invalidate caching and
	// produce different .g.cs checksums per host.
	const string NewLine = "\n";

	/// <summary>
	/// Name of the companion type nested in every XIHR root. Must match
	/// <c>XamlIncrementalHotReloadHandler.SignalTypeName</c> in Microsoft.Maui.Controls.Xaml.
	/// </summary>
	internal const string SignalTypeName = "__XamlHotReloadSignal";

	/// <summary>
	/// Name of the static method of the <see cref="SignalTypeName"/> companion that tells whether the
	/// generation is a structural change live instances can't be patched to. Must match
	/// <c>XamlIncrementalHotReloadHandler.RequiresReloadMethodName</c> in Microsoft.Maui.Controls.Xaml.
	/// </summary>
	internal const string RequiresReloadMethodName = "RequiresReload";

	/// <summary>
	/// Prefix of the <c>XamlComponentRegistry</c> entry that records the
	/// generation a live instance is at (https://github.com/dotnet/maui/issues/36937). The entry is per
	/// XAML type, because a XAML class deriving from another XAML class runs both
	/// <c>InitializeComponent()</c> on the same instance.
	/// </summary>
	internal const string GenerationMarkerPrefix = "__xihr_generation:";

	internal static string GetGenerationMarkerKey(INamedTypeSymbol rootType)
		=> GenerationMarkerPrefix + rootType.ToFQDisplayString();

	/// <summary>
	/// A patch for live instances at the generation identified by <see cref="BaselineKey"/>.
	/// </summary>
	internal readonly struct BaselinePatch
	{
		public BaselinePatch(string baselineKey, string? patchBody)
		{
			BaselineKey = baselineKey;
			PatchBody = patchBody;
		}

		public string BaselineKey { get; }
		public string? PatchBody { get; }
	}

	/// <summary>
	/// Generates the statements that apply a single previous→current patch (property sets, child-list
	/// changes, etc.). The caller
	/// (<see cref="GenerateUpdateComponent(INamedTypeSymbol, string, string?)"/>) wraps this body in the
	/// <c>UpdateComponent()</c> method. Returns <see langword="null"/> when
	/// <paramref name="diff"/> contains no changes.
	/// </summary>
	/// <param name="fromVersion">Vestigial: the monotonic version no longer drives dispatch (kept for the state/bookkeeping call chain and test signatures).</param>
	/// <param name="toVersion">Vestigial: see <paramref name="fromVersion"/>.</param>
	/// <param name="newIds">ID dictionary for added nodes (from the new tree). May be null for tests.</param>
	/// <param name="previousResources">Previous root resources, used to distinguish implicit additions from updates.</param>
	public static string? GeneratePatchBody(
		XamlTreeDiff diff,
		int fromVersion,
		int toVersion,
		INamedTypeSymbol rootType,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		Dictionary<ElementNode, string>? newIds = null,
		SourceProductionContext sourceProductionContext = default,
		ProjectItem? projectItem = null,
		Dictionary<string, XmlType>? generatedFields = null,
		ISet<string>? templateNodeIds = null,
		INode? previousResources = null,
		ISet<string>? potentiallyLazyResourceIds = null)
	{
		if (diff.IsEmpty)
			return null;

		using var codeWriter = new IndentedTextWriter(new StringWriter(CultureInfo.InvariantCulture), "\t") { NewLine = NewLine };

		// Emit diff summary as a comment for diagnostics
		EmitDiffSummary(codeWriter, diff);

		// Emit child list changes FIRST (before property changes, since property diffs use post-change IDs)
		int changeIdx = 0;
		int addedCounter = 0;
		foreach (var change in diff.ChildListChanges)
		{
			// A change against a parent shape EmitChildListChange can't safely represent (e.g. a
			// getter-only collection content property like FormattedString.Spans) would otherwise
			// leave the live tree un-patched for that one child while the caller still caches this
			// generation's ids as if the whole patch had applied — a silent desync. Abort the WHOLE
			// patch instead (return null), which routes the caller to its existing "structural
			// change" fallback: fresh ids reassigned from 0, matching what happens when
			// XamlNodeDiff.ComputeDiff itself returns null.
			//
			// That fallback is a pre-existing, intentional trade-off (see the "Structural change"
			// comment in XamlGenerator.cs): EXISTING live instances are not patched across a
			// structural change (UpdateComponent() is emitted empty, so XamlIncrementalHotReloadHandler
			// skips calling it) — only freshly-constructed instances pick up the new tree, via the
			// regenerated InitializeComponent(). Routing this emission failure through the SAME
			// fallback is consistent with every other structural-reset trigger; it does not newly
			// desync anything that wasn't already an accepted limitation of that path.
			if (!EmitChildListChange(codeWriter, change, changeIdx++, ref addedCounter, newIds, generatedFields, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem))
				return null;
			codeWriter.WriteLine();
		}

		EmitNameChanges(codeWriter, diff, unregister: true, rootType, compilation, xmlnsCache, typeCache, generatedFields, templateNodeIds);
		EmitNameChanges(codeWriter, diff, unregister: false, rootType, compilation, xmlnsCache, typeCache, generatedFields, templateNodeIds);

		int compIdx = 0;
		var replacedStyles = new HashSet<ElementNode>();
		var oldImplicitStyleKeys = new List<string>();
		var retargetedStyles = new List<(ElementNode Old, ElementNode New, INamedTypeSymbol OldTarget, INamedTypeSymbol? NewTarget)>();
		var replacementNodes = new List<(ElementNode Original, ElementNode Expanded, bool IsImplicit)>();
		bool replacementUsesStaticResource = false;
		foreach (var nodeDiff in diff.NodeChanges)
		{
			bool isRoot = string.IsNullOrEmpty(nodeDiff.NodeId);

			var styleChange = TryEmitImplicitStyleSetterChange(codeWriter, nodeDiff, replacedStyles, oldImplicitStyleKeys, retargetedStyles,
				replacementNodes, ref replacementUsesStaticResource, newIds,
				generatedFields, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem);
			if (styleChange is null)
				return null;
			if (styleChange == true)
				continue;

			if (isRoot)
			{
				INamedTypeSymbol? rootNodeType = null;
				if (nodeDiff.NodeXmlType is { } xmlTypeRoot)
					xmlTypeRoot.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out rootNodeType);

				foreach (var propDiff in nodeDiff.PropertyChanges)
				{
					if (propDiff.PropertyName == XmlName.xName)
						continue;
					if (!EmitRootPropertyChange(codeWriter, propDiff,
						propDiff.PropertyName.LocalName == "Resources" ? rootType : rootNodeType ?? rootType,
						compilation, xmlnsCache, typeCache, sourceProductionContext, projectItem, newIds, generatedFields, previousResources,
						nodeDiff.NewNode))
						return null;
				}
				codeWriter.WriteLine();
				continue;
			}

			var varName = $"__uc_{compIdx++}";
			if (TryEmitResourceDictionaryItemChange(
				codeWriter,
				nodeDiff,
				varName,
				compilation,
				xmlnsCache,
				typeCache,
				rootType,
				sourceProductionContext,
				projectItem))
			{
				codeWriter.WriteLine();
				continue;
			}

			var isTemplateNode = templateNodeIds?.Contains(nodeDiff.NodeId) == true;
			var mayHaveLazyInstances = !isTemplateNode && potentiallyLazyResourceIds?.Contains(nodeDiff.NodeId) == true;
			if (isTemplateNode)
				codeWriter.WriteLine($"foreach (var {varName} in global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.GetTemplateComponents(this, \"{nodeDiff.NodeId}\"))");
			else if (mayHaveLazyInstances)
			{
				// Live roots may have been created before or after a resource became lazy.
				var instances = $"{varName}_realized";
				var eager = $"{varName}_eager";
				var hasEager = $"{varName}_hasEager";
				var index = $"{varName}_index";
				var id = EscapeString(nodeDiff.NodeId);
				codeWriter.WriteLine($"var {instances} = global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.GetTemplateComponents(this, \"{id}\");");
				codeWriter.WriteLine($"var {hasEager} = global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.TryGet(this, \"{id}\", out var {eager});");
				// Index -1 visits the optional eager registration before the realized list.
				codeWriter.WriteLine($"for (var {index} = {hasEager} ? -1 : 0; {index} < {instances}.Count; {index}++)");
			}
			else
				codeWriter.WriteLine($"if (global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.TryGet(this, \"{nodeDiff.NodeId}\", out var {varName}))");
			using (PrePost.NewBlock(codeWriter))
			{
				if (mayHaveLazyInstances)
				{
					codeWriter.WriteLine($"var {varName} = {varName}_index < 0 ? {varName}_eager : {varName}_realized[{varName}_index];");
					codeWriter.WriteLine($"if ({varName}_index >= 0 && global::System.Object.ReferenceEquals({varName}, {varName}_eager)) continue;");
				}

				INamedTypeSymbol? nodeType = null;
				if (nodeDiff.NodeXmlType is { } xmlType
					&& xmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out nodeType)
					&& nodeType != null)
				{
					var fqName = nodeType.ToFQDisplayString();
					var castPrefix = $"(({fqName}){varName}!).";

					foreach (var propDiff in nodeDiff.PropertyChanges)
					{
						if (propDiff.PropertyName == XmlName.xName)
							continue;
						// An edit that can't be applied to the live object (e.g. a construction-only
						// property) aborts the whole patch, like an unsupported child-list change above.
						if (!EmitPropertyChange(codeWriter, castPrefix, propDiff, nodeType, varName, generatedFields, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem, nodeDiff.NewNode, isTemplateNode))
							return null;
					}
				}
				else
				{
					// Node XAML type couldn't be resolved (e.g., unknown xmlns); we can't emit
					// a typed cast and `(x as BindableObject)?.Prop = value` is not valid C#
					// (conditional access on LHS of assignment). Skip emission and leave a
					// breadcrumb so the failure mode is visible in generated source.
					codeWriter.WriteLine($"// Property changes on '{nodeDiff.NodeId}' skipped: node XAML type could not be resolved.");
				}
			}

			codeWriter.WriteLine();
		}

		// Additions and replacement styles can reference each other. Do not remove any live keys
		// when there is no safe ordering for this combined root-dictionary edit.
		if (oldImplicitStyleKeys.Count > 0 && diff.ChildListChanges.Any(change =>
			string.IsNullOrEmpty(change.ParentNodeId) && change.NewChildren.Any(child => child.Kind == ChildChangeKind.Added)))
			return null;

		// Adding a factory can synchronously realize it through a live consumer, before
		// the other replacement keys are installed.
		if (oldImplicitStyleKeys.Count > 0 && replacedStyles.Count > 1 && replacementUsesStaticResource)
			return null;

		if (retargetedStyles.Count > 0)
		{
			INode? ExpandReferenceMarkup(MarkupNode markup) =>
				ExpandMarkupForUC(markup, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext,
					projectItem, static _ => { });
			var referenceType = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.ReferenceExtension");
			var staticResourceType = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.StaticResourceExtension");
			if (HasIncomingStyleReference(retargetedStyles.Select(pair => (pair.Old, (INamedTypeSymbol?)pair.OldTarget)))
				|| HasIncomingStyleReference(retargetedStyles.Select(pair => (pair.New, pair.NewTarget))))
				return null;

			// A consumer can retain an old reference even if its source changed in this edit.
			bool HasIncomingStyleReference(IEnumerable<(ElementNode Style, INamedTypeSymbol? Target)> styles)
			{
				var names = new HashSet<string>(StringComparer.Ordinal);
				var keys = new HashSet<string>(StringComparer.Ordinal);
				var replacedStylesInDictionary = new HashSet<ElementNode>();
				bool unknownKey = false;
				SGRootNode? dictionary = null;
				foreach (var (style, target) in styles)
				{
					if (style.Parent is not SGRootNode parent)
						continue;

					dictionary = parent;
					replacedStylesInDictionary.Add(style);
					if (style.Properties.TryGetValue(XmlName.xName, out var nameNode)
						&& nameNode is ValueNode { Value: string name })
						names.Add(name);

					// Metadata names match Type.FullName except for constructed generic types.
					if (target is null || target.IsGenericType)
						unknownKey = true;
					else
						keys.Add(target.GetMetadataFullName());
				}

				if (dictionary is null)
					return false;

				// Look for consumers only in the effective tree, not in ignored or inactive markup.
				var snapshot = new SGRootNode(dictionary.XmlType, dictionary.NamespaceResolver);
				var replacedStylesInSnapshot = new HashSet<INode>();
				INode CloneResource(INode resource)
				{
					var clone = resource.Clone();
					if (resource is ElementNode element && replacedStylesInDictionary.Contains(element))
						replacedStylesInSnapshot.Add(clone);
					return clone;
				}

				foreach (var pair in dictionary.Properties)
					snapshot.Properties.Add(pair.Key, CloneResource(pair.Value));
				snapshot.CollectionItems.AddRange(dictionary.CollectionItems.Select(CloneResource));
				snapshot.IgnorablePrefixes = dictionary.IgnorablePrefixes;
				snapshot.Accept(new XamlNodeVisitor((node, parent) =>
				{
					node.Parent = parent;
					if (node.IgnorablePrefixes is { } prefixes)
						node.IgnorablePrefixes = [.. prefixes];
				}), null);
				snapshot.Accept(new PruneIgnoredNodesVisitor(false), null);
				if (!string.IsNullOrEmpty(projectItem?.TargetFramework))
					snapshot.Accept(new SimplifyOnPlatformVisitor(projectItem!.TargetFramework!), null);
				snapshot.Accept(new XamlNodeVisitor((node, parent) => node.Parent = parent), null);

				var localNames = names.Count > 0 ? CollectLocalResourceNames(snapshot, snapshot) : null;
				var scopeContext = CreateConversionContext(compilation, sourceProductionContext, xmlnsCache,
					typeCache, rootType, projectItem, diagnosticReporter: static _ => { });

				bool ReferencesStyleKey(ElementNode extension, INode origin)
				{
					if (!TryGetExtensionArgument(extension, "Key", out var key))
						return true;
					if (!unknownKey && !keys.Contains(key))
						return false;
					var owner = origin as ElementNode ?? origin.Parent as ElementNode ?? origin.Parent?.Parent as ElementNode;
					return owner is null || KnownMarkups.GetResourceNodeIncludingLazy(owner, scopeContext, key, includeImplicitStyles: true) is null;
				}

				bool ReferencesStyle(ElementNode element, INode origin) =>
					(localNames is not null && referenceType is not null
						&& element.XmlType.Name is "Reference" or "ReferenceExtension"
						&& TryGetReferenceName(element, out var name) && names.Contains(name)
						&& element.XmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var type)
						&& SymbolEqualityComparer.Default.Equals(type, referenceType)
						&& !IsResourceNameShadowed(origin, name, snapshot, localNames))
					|| (staticResourceType is not null && IsStaticResourceExtension(element.XmlType.Name)
						&& element.XmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var resourceType)
						&& SymbolEqualityComparer.Default.Equals(resourceType, staticResourceType)
						&& ReferencesStyleKey(element, origin));

				return snapshot.CollectionItems.Concat(snapshot.Properties.Values).Any(node =>
					!replacedStylesInSnapshot.Contains(node)
					&& ContainsResourceReference(node, ReferencesStyle, ExpandReferenceMarkup));
			}
		}

		// x:Reference would read the old field or registration if the named replacement
		// has not been published yet. Decline before emitting any live dictionary changes.
		if (oldImplicitStyleKeys.Count > 0 && replacementNodes.Count > 1 && newIds is not null)
		{
			var referenceType = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.ReferenceExtension");
			foreach (var (original, expanded, _) in replacementNodes)
			{
				var enclosingScope = GetEnclosingResourceNameScope(original.Parent);
				var replacedNames = new HashSet<string>(StringComparer.Ordinal);
				foreach (var named in newIds.Keys)
				{
					if (named.Properties.TryGetValue(XmlName.xName, out var nameNode)
						&& nameNode is ValueNode { Value: string name }
						&& GetEnclosingResourceNameScope(named) == enclosingScope
						&& !IsResourceDescendant(named, original)
						&& replacementNodes.Any(other => other.IsImplicit && IsResourceDescendant(named, other.Original)))
						replacedNames.Add(name);
				}

				if (replacedNames.Count == 0)
					continue;
				var localNames = CollectLocalResourceNames(expanded, enclosingScope);
				if (ContainsResourceReference(expanded,
					(element, origin) => element.XmlType.Name is "Reference" or "ReferenceExtension"
						&& element.XmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var type)
						&& SymbolEqualityComparer.Default.Equals(type, referenceType)
						&& TryGetReferenceName(element, out var name) && replacedNames.Contains(name)
						&& !IsResourceNameShadowed(origin, name, enclosingScope, localNames),
					markup => ExpandMarkupForUC(markup, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext,
						projectItem, static _ => { })))
					return null;
			}
		}

		codeWriter.Flush();
		// Remove stale keys before any resource writes, including child-list additions. A replacement
		// can take the old key of another style in the same patch.
		return string.Concat(oldImplicitStyleKeys.Select(key => $"this.Remove({key});{NewLine}"))
			+ codeWriter.InnerWriter.ToString();
	}

	/// <summary>
	/// Re-registers <c>VisualDiagnostics</c> source info on the live objects of the nodes in
	/// <see cref="XamlTreeDiff.SourceInfoChanges"/> (https://github.com/dotnet/maui/issues/40605), so
	/// tools that map a live object back to its XAML (go to source, live property editing) keep
	/// pointing at the right declaration after an edit. Emitted after every other change, so the
	/// registry lookups resolve the objects the patch just created. Like <c>InitializeComponent()</c>,
	/// an object registered for a value-provider node is the provided value: it is only updated when
	/// it is an instance of the node's own type (e.g. a <c>Setter</c>), never a provided value.
	/// </summary>
	static void EmitSourceInfoChanges(
		IndentedTextWriter codeWriter,
		XamlTreeDiff diff,
		INamedTypeSymbol rootType,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		ProjectItem? projectItem,
		ISet<string>? templateNodeIds)
	{
		if (diff.SourceInfoChanges.Count == 0 || projectItem is null)
			return;

		const string uriVar = "__xihrSourceUri";
		codeWriter.WriteLine($"var {uriVar} = {NodeSGExtensions.GetSourceInfoUriExpression(projectItem.RelativePath, compilation.Assembly.Name)};");
		var index = 0;
		foreach (var change in diff.SourceInfoChanges)
		{
			var location = $"{change.Node.LineNumber}, {change.Node.LinePosition}";
			if (change.NodeId.Length == 0)
			{
				codeWriter.WriteLine($"global::Microsoft.Maui.VisualDiagnostics.RegisterSourceInfo(this, {uriVar}, {location});");
				continue;
			}

			if (!change.Node.XmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var nodeType)
				|| nodeType is null
				|| !compilation.IsSymbolAccessibleWithin(nodeType, rootType))
				continue;

			var targetVar = $"__si_{index++}";
			var id = EscapeString(change.NodeId);
			var typeName = nodeType.ToFQDisplayString();
			if (templateNodeIds?.Contains(change.NodeId) == true)
			{
				codeWriter.WriteLine($"foreach (var {targetVar} in global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.GetTemplateComponents(this, \"{id}\"))");
				codeWriter.Indent++;
				codeWriter.WriteLine($"if ({targetVar} is {typeName})");
				codeWriter.Indent++;
				codeWriter.WriteLine($"global::Microsoft.Maui.VisualDiagnostics.RegisterSourceInfo({targetVar}, {uriVar}, {location});");
				codeWriter.Indent -= 2;
			}
			else
			{
				codeWriter.WriteLine($"if (global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.TryGet(this, \"{id}\", out var {targetVar}) && {targetVar} is {typeName})");
				codeWriter.Indent++;
				codeWriter.WriteLine($"global::Microsoft.Maui.VisualDiagnostics.RegisterSourceInfo({targetVar}, {uriVar}, {location});");
				codeWriter.Indent--;
			}
		}
	}

	static void EmitNameChanges(
		IndentedTextWriter codeWriter,
		XamlTreeDiff diff,
		bool unregister,
		INamedTypeSymbol rootType,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		IReadOnlyDictionary<string, XmlType>? existingNamedFields,
		ISet<string>? templateNodeIds)
	{
		var rootSupportsNameScope = InheritsFrom(rootType, "global::Microsoft.Maui.Controls.BindableObject");
		var phase = unregister ? "unregister" : "register";
		var changeIndex = 0;

		foreach (var nodeDiff in diff.NodeChanges)
		{
			var nameDiff = nodeDiff.PropertyChanges.FirstOrDefault(static diff => diff.PropertyName == XmlName.xName);
			if (nameDiff.PropertyName != XmlName.xName || templateNodeIds?.Contains(nodeDiff.NodeId) == true)
				continue;

			var isRoot = string.IsNullOrEmpty(nodeDiff.NodeId);
			INamedTypeSymbol? nodeType = rootType;
			if (!isRoot
				&& (nodeDiff.NodeXmlType is not { } xmlType
					|| !xmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out nodeType)
					|| nodeType is null))
			{
				continue;
			}

			var targetVar = isRoot ? "this" : $"__nameTarget_{phase}_{changeIndex}";
			if (!isRoot)
			{
				codeWriter.WriteLine($"if (global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.TryGet(this, \"{EscapeString(nodeDiff.NodeId)}\", out var {targetVar}))");
				codeWriter.WriteLine("{");
				codeWriter.Indent++;
			}

			if (rootSupportsNameScope)
			{
				var nameScopeVar = $"__nameScope_{phase}_{changeIndex}";
				using (PrePost.NewConditional(codeWriter, "!_MAUIXAML_SG_NAMESCOPE_DISABLE"))
				{
					codeWriter.WriteLine($"var {nameScopeVar} = global::Microsoft.Maui.Controls.Internals.NameScope.GetNameScope(this);");
					if (unregister)
					{
						if (!string.IsNullOrEmpty(nameDiff.OldValue))
						{
							var oldName = EscapeString(nameDiff.OldValue!);
							codeWriter.WriteLine($"if ({nameScopeVar} != null && global::System.Object.ReferenceEquals({nameScopeVar}.FindByName(\"{oldName}\"), {targetVar}))");
							using (PrePost.NewBlock(codeWriter))
								codeWriter.WriteLine($"{nameScopeVar}.UnregisterName(\"{oldName}\");");
						}
					}
					else if (nameDiff.Kind == PropertyDiffKind.Set && !string.IsNullOrEmpty(nameDiff.NewValue))
					{
						codeWriter.WriteLine($"{nameScopeVar}?.RegisterName(\"{EscapeString(nameDiff.NewValue!)}\", {targetVar});");
					}
				}
			}

			if (!unregister && nameDiff.Kind == PropertyDiffKind.Set && !string.IsNullOrEmpty(nameDiff.NewValue))
			{
				var newName = nameDiff.NewValue!;
				if (existingNamedFields?.TryGetValue(newName, out var fieldXmlType) == true
					&& fieldXmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var fieldType)
					&& fieldType is not null
					&& IsAssignableTo(nodeType, fieldType, compilation))
				{
					codeWriter.WriteLine($"this.{GeneratorHelpers.EscapeIdentifier(newName)} = ({fieldType.ToFQDisplayString()}){targetVar};");
				}

				if (InheritsFrom(nodeType, "global::Microsoft.Maui.Controls.Element"))
					codeWriter.WriteLine($"(({nodeType.ToFQDisplayString()}){targetVar}).StyleId ??= \"{EscapeString(newName)}\";");
			}

			if (!isRoot)
			{
				codeWriter.Indent--;
				codeWriter.WriteLine("}");
			}
			codeWriter.WriteLine();
			changeIndex++;
		}
	}

	/// <summary>
	/// <summary>
	/// Generates the <c>UpdateComponent()</c> method body from a single baseline→current patch.
	/// The patch is <em>always</em> emitted (even when <paramref name="patchBody"/> is null/empty), so the
	/// method never appears→disappears across generations — that member churn is what crashes Roslyn's
	/// EnC delta tracking (dotnet/maui XIHR versioning fix). Because patch property-sets are absolute
	/// (they assign target values, not relative deltas), a single baseline→current patch correctly brings
	/// any live instance to the current state regardless of which edit it was last updated to, and a revert
	/// to the baseline collapses to an empty patch — no accumulated version chain, no stale intermediate
	/// values, deterministic output for identical XAML.
	/// </summary>
	public static string GenerateUpdateComponent(
		INamedTypeSymbol rootType,
		string accessModifier,
		string? patchBody)
		=> GenerateUpdateComponent(
			rootType,
			accessModifier,
			codeWriter =>
			{
				if (!string.IsNullOrWhiteSpace(patchBody))
					WriteIndentedBody(codeWriter, patchBody!);
			},
			patchBody);

	/// <summary>
	/// Generates an <c>UpdateComponent()</c> that brings a live instance to the generation identified by
	/// <paramref name="generationKey"/> from whichever retained generation it is at
	/// (https://github.com/dotnet/maui/issues/36937). The generator can't tell which generations reached the
	/// running app (a throwaway run with different XAML advances its cache to a generation that was never
	/// applied), so each instance records its generation, and the patch picks the branch diffed from it.
	/// An instance at an unknown generation gets <paramref name="defaultPatchBody"/>, the patch from the
	/// previous generation; an instance already at the current generation is left alone.
	/// </summary>
	public static string GenerateUpdateComponent(
		INamedTypeSymbol rootType,
		string accessModifier,
		string generationKey,
		string? defaultPatchBody,
		IReadOnlyList<BaselinePatch> baselinePatches)
	{
		var markerKey = SymbolDisplay.FormatLiteral(GetGenerationMarkerKey(rootType), quote: true);
		var currentKey = SymbolDisplay.FormatLiteral(generationKey, quote: true);
		var body = new StringBuilder();
		body.Append("global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.TryGet(this, ").Append(markerKey).Append(", out var __xihrGeneration);").Append(NewLine);
		body.Append("var __xihrFrom = __xihrGeneration as string;").Append(NewLine);
		// No early return: patch bodies are emitted inline, and the tooling expects no `return;` in UC.
		body.Append("if (__xihrFrom != ").Append(currentKey).Append(')').Append(NewLine);
		body.Append('{').Append(NewLine);
		var prefix = "if";
		foreach (var baselinePatch in baselinePatches)
		{
			body.Append('\t').Append(prefix).Append(" (__xihrFrom == ").Append(SymbolDisplay.FormatLiteral(baselinePatch.BaselineKey, quote: true)).Append(')').Append(NewLine);
			AppendBlock(body, baselinePatch.PatchBody);
			prefix = "else if";
		}
		if (baselinePatches.Count > 0)
		{
			body.Append('\t').Append("else").Append(NewLine);
			AppendBlock(body, defaultPatchBody);
		}
		else if (!string.IsNullOrWhiteSpace(defaultPatchBody))
		{
			AppendBlock(body, defaultPatchBody);
		}
		body.Append('\t').Append("global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.Register(this, ").Append(markerKey).Append(", ").Append(currentKey).Append(");").Append(NewLine);
		body.Append('}').Append(NewLine);

		var bodyText = body.ToString();
		return GenerateUpdateComponent(rootType, accessModifier, codeWriter => WriteBody(codeWriter, bodyText), bodyText);

		static void AppendBlock(StringBuilder builder, string? patchBody)
		{
			builder.Append("\t{").Append(NewLine);
			if (!string.IsNullOrWhiteSpace(patchBody))
			{
				foreach (var line in patchBody!.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None))
				{
					if (!string.IsNullOrWhiteSpace(line))
						builder.Append("\t\t").Append(line.TrimStart('\t'));
					builder.Append(NewLine);
				}
			}
			builder.Append("\t}").Append(NewLine);
		}

		static void WriteBody(IndentedTextWriter codeWriter, string text)
		{
			foreach (var line in text.Split(new[] { NewLine }, StringSplitOptions.None))
			{
				if (line.Length == 0)
					continue;
				var depth = 0;
				while (depth < line.Length && line[depth] == '\t')
					depth++;
				codeWriter.Indent += depth;
				codeWriter.WriteLine(line.Substring(depth));
				codeWriter.Indent -= depth;
			}
		}
	}

	/// <summary>
	/// Generates the <c>UpdateComponent()</c> of a generation whose XAML change can't be applied to live
	/// instances (a structural change): the method is empty, as for any generation without a patch, but the
	/// companion signal type reports <c>RequiresReload() =&gt; true</c> and gets a fingerprint unique to
	/// <paramref name="reloadKey"/>. The runtime then reports the type in <c>ReloadRequiredTypes</c>, so
	/// tools know the live instances still reflect the previous XAML (including their
	/// <c>VisualDiagnostics</c> source info, https://github.com/dotnet/maui/issues/40605).
	/// </summary>
	public static string GenerateStructuralResetUpdateComponent(
		INamedTypeSymbol rootType,
		string accessModifier,
		string reloadKey)
		=> GenerateUpdateComponent(rootType, accessModifier, static _ => { }, "reload:" + reloadKey, requiresReload: true);

	static string GenerateUpdateComponent(
		INamedTypeSymbol rootType,
		string accessModifier,
		Action<IndentedTextWriter> writeBody,
		string? fingerprintSource,
		bool requiresReload = false)
	{
		using var codeWriter = new IndentedTextWriter(new StringWriter(CultureInfo.InvariantCulture), "\t") { NewLine = NewLine };

		codeWriter.WriteLine(GeneratorHelpers.AutoGeneratedHeaderText);
		codeWriter.WriteLine("#nullable enable");
		codeWriter.WriteLine("#pragma warning disable CS0219 // Variable is assigned but its value is never used");
		// A XAML class that derives from another XAML class emits its own UpdateComponent(), which
		// intentionally hides the base's (each level patches its own XAML tree). Because UpdateComponent
		// is now emitted on EVERY generation — not just on edit — this hiding surfaces at build time for
		// inherited XAML; suppress the member-hiding warning in this generated file.
		codeWriter.WriteLine("#pragma warning disable CS0108 // Member hides inherited member; missing new keyword");
		codeWriter.WriteLine();
		codeWriter.WriteLine($"namespace {rootType.ContainingNamespace};");
		codeWriter.WriteLine();
		codeWriter.WriteLine($"{accessModifier} partial class {rootType.Name}");

		using (PrePost.NewBlock(codeWriter))
		{
			codeWriter.WriteLine($"[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
			codeWriter.WriteLine($"internal void UpdateComponent()");

			// The method is ALWAYS emitted (member stability / no EnC churn). Its BODY is the pending patch
			// (the diff of the last XAML edit), or empty when there is none (first compile, empty diff,
			// structural reset). The SDK's MetadataUpdateHandler only invokes it when the delta also changes
			// the companion signal type below, so re-emitting the same patch on a C#-only edit is a no-op.
			using (PrePost.NewBlock(codeWriter))
			{
				writeBody(codeWriter);
			}

			// XAML-change signal (https://github.com/dotnet/maui/issues/36937). A pending patch is re-emitted
			// unchanged on later generations (C#-only edits, repeated or throwaway evaluations), so the
			// UpdateComponent() body alone can't tell a delta that carries a new patch from one that doesn't.
			// The fingerprint only changes when the patch changes, so Roslyn's delta lists this type exactly
			// when there is a new patch to apply. Like UpdateComponent(), it is emitted on every generation.
			codeWriter.WriteLine();
			codeWriter.WriteLine($"[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
			codeWriter.WriteLine($"static class {SignalTypeName}");
			using (PrePost.NewBlock(codeWriter))
			{
				codeWriter.WriteLine($"internal static string Fingerprint() => \"{ComputeFingerprint(fingerprintSource)}\";");
				// Always emitted (member stability). True when this generation's XAML change could not be
				// applied to live instances; read by XamlIncrementalHotReloadHandler (RequiresReloadMethodName).
				codeWriter.WriteLine($"internal static bool {RequiresReloadMethodName}() => {(requiresReload ? "true" : "false")};");
			}
		}

		codeWriter.Flush();
		return GeneratorHelpers.LiftFallbackUsings(codeWriter.InnerWriter.ToString(), NewLine);
	}

	/// <summary>
	/// Backward-compatible overload: generates a single-patch UpdateComponent() from a diff.
	/// Used by unit tests that test a single diff.
	/// </summary>
	public static string? GenerateUpdateComponent(
		INamedTypeSymbol rootType,
		string accessModifier,
		XamlTreeDiff diff,
		int fromVersion,
		int toVersion,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache)
	{
		var patchBody = GeneratePatchBody(diff, fromVersion, toVersion, rootType, compilation, xmlnsCache, typeCache);
		if (patchBody == null)
			return null;

		return GenerateUpdateComponent(rootType, accessModifier, patchBody);
	}

	internal static string ComputeFingerprint(string? patchBody)
	{
		if (string.IsNullOrWhiteSpace(patchBody))
			return string.Empty;

		using var sha = System.Security.Cryptography.SHA256.Create();
		var hash = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(patchBody!.Replace("\r\n", "\n")));
		var builder = new System.Text.StringBuilder(hash.Length * 2);
		foreach (var b in hash)
			builder.Append(b.ToString("x2", CultureInfo.InvariantCulture));
		return builder.ToString();
	}

	static void WriteIndentedBody(IndentedTextWriter codeWriter, string body)
	{
		var lines = body.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
		foreach (var line in lines)
		{
			if (!string.IsNullOrWhiteSpace(line))
				codeWriter.WriteLine(line.TrimStart('\t'));
			else if (line.Length > 0)
				codeWriter.WriteLine();
		}
	}

	static bool EmitChildListChange(
		IndentedTextWriter codeWriter,
		ChildListChangeDiff change,
		int changeIdx,
		ref int addedCounter,
		Dictionary<ElementNode, string>? newIds,
		Dictionary<string, XmlType>? existingNamedFields,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem)
	{
		bool isRoot = string.IsNullOrEmpty(change.ParentNodeId);

		if (isRoot && InheritsFrom(rootType, "global::Microsoft.Maui.Controls.ResourceDictionary")
			&& change.RemovedNodeIds.Count == 0
			&& change.NewChildren.All(child => child.Kind == ChildChangeKind.Retained
				|| child.Kind == ChildChangeKind.Added && child.NewElement is { } element
					&& CanEmitResourceAddition(element)))
		{
			return EmitResourceAdditions(codeWriter, change.NewChildren.Where(child => child.Kind == ChildChangeKind.Added).Select(child => child.NewElement!),
				"this", compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem, newIds, existingNamedFields);
		}

		if (change.RemovedNames.Count > 0
			&& InheritsFrom(rootType, "global::Microsoft.Maui.Controls.BindableObject"))
		{
			var removedNameScopeVar = $"__removedNameScope_{changeIdx}";
			using (PrePost.NewConditional(codeWriter, "!_MAUIXAML_SG_NAMESCOPE_DISABLE"))
			{
				codeWriter.WriteLine($"var {removedNameScopeVar} = global::Microsoft.Maui.Controls.Internals.NameScope.GetNameScope(this);");
				codeWriter.WriteLine($"if ({removedNameScopeVar} != null)");
				using (PrePost.NewBlock(codeWriter))
				{
					for (int removedNameIdx = 0; removedNameIdx < change.RemovedNames.Count; removedNameIdx++)
					{
						var removedName = change.RemovedNames[removedNameIdx];
						var escapedName = EscapeString(removedName.Name);
						var removedElementVar = $"__removedNamedElement_{changeIdx}_{removedNameIdx}";
						codeWriter.WriteLine($"if (global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.TryGet(this, \"{EscapeString(removedName.NodeId)}\", out var {removedElementVar})");
						codeWriter.Indent++;
						codeWriter.WriteLine($"&& global::System.Object.ReferenceEquals({removedNameScopeVar}.FindByName(\"{escapedName}\"), {removedElementVar}))");
						codeWriter.Indent--;
						using (PrePost.NewBlock(codeWriter))
							codeWriter.WriteLine($"{removedNameScopeVar}.UnregisterName(\"{escapedName}\");");
					}
				}
			}
		}

		// Resolve the parent variable and type
		string parentVar;
		INamedTypeSymbol? parentType;
		bool guardedByParentTryGet = false;
		if (isRoot)
		{
			parentVar = "this";
			parentType = rootType;
		}
		else
		{
			parentVar = $"__rp_{changeIdx}";
			// B5 fix: wrap the entire emission in `if (TryGet) { ... }` instead of early-return,
			// so a missing parent only skips this change rather than aborting the whole method and
			// dropping the remaining changes.
			codeWriter.WriteLine($"if (global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.TryGet(this, \"{change.ParentNodeId}\", out var {parentVar}))");
			codeWriter.WriteLine("{");
			codeWriter.Indent++;
			guardedByParentTryGet = true;
			parentType = change.ParentXmlType?.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var pts) == true ? pts : null;
		}

		// Determine if parent is a Layout (Children collection) or a Content container
		bool isLayout = parentType != null && InheritsFrom(parentType, "global::Microsoft.Maui.Controls.Layout");
		string? contentPropertyName = null;
		if (!isLayout && parentType != null)
			contentPropertyName = parentType.GetContentPropertyName(context: null);

		// EmitContentPropertyChange only understands a single-value, publicly-settable content
		// property (e.g. ContentPage.Content, Border.Content) — it emits a plain assignment
		// (`parent.ContentProp = child` / `= null!`). A getter-only, collection-typed content
		// property (e.g. FormattedString.Spans, an IList<Span> with no setter) can't be
		// represented that way: the generated assignment wouldn't compile. Treat that shape the
		// same as "no content property at all" — skip incremental emission for this change
		// rather than generate invalid code.
		bool contentPropertyIsSettable = contentPropertyName != null
			&& parentType!.GetAllProperties(contentPropertyName, context: null)
				.FirstOrDefault()?.SetMethod is { IsInitOnly: false } contentSetter && contentSetter.IsPublic();

		// A getter-only collection content property (e.g. FormattedString.Spans) is unsupported
		// regardless of whether this change is an add/rebuild or a pure removal — even "set to
		// null" doesn't apply to a collection-typed property, and we have no Add/Remove support
		// for it. Bail unconditionally so the caller falls back to a full structural reset.
		if (!isLayout && contentPropertyName != null && !contentPropertyIsSettable)
			return false;

		// A parent with NO content property at all (e.g. ResourceDictionary, whose children are
		// dictionary entries, not a single settable/collection property) can't have anything
		// INSERTED into it here. But a pure removal (no new/rebuilt child to place) needs nothing
		// emitted for the content property itself — the removed-id unregister loop below still
		// runs normally — so only bail when there is actual content to apply.
		if (!isLayout && contentPropertyName == null && change.NewChildren.Count > 0)
		{
			// Unsupported parent shape: don't emit a partial/skipped patch for just this change
			// while the caller still treats the OVERALL generation as successfully applied (which
			// would cache ids as if the live tree had been updated, desyncing it from the real
			// state). Signal failure so GeneratePatchBody aborts the whole patch and the caller
			// falls back to a full structural reset instead.
			return false;
		}

		if (isLayout)
		{
			var layoutVar = $"__rl_{changeIdx}";
			if (isRoot)
				codeWriter.WriteLine($"var {layoutVar} = (global::Microsoft.Maui.Controls.Layout){parentVar};");
			else
				codeWriter.WriteLine($"var {layoutVar} = {parentVar} as global::Microsoft.Maui.Controls.Layout;");

			var okVar = $"__lok_{changeIdx}";
			codeWriter.WriteLine($"bool {okVar} = {layoutVar} != null;");

			// Probe references to all retained children by their old node IDs; if any are missing,
			// flip {okVar} false rather than returning — see B5 fix comment above. Track each
			// probed var by its NEW-order position so later passes don't have to re-derive the
			// (Retained-only) index mapping themselves.
			var retainedVarByPosition = new string?[change.NewChildren.Count];
			int retainedIdx = 0;
			for (int i = 0; i < change.NewChildren.Count; i++)
			{
				var entry = change.NewChildren[i];
				if (entry.Kind != ChildChangeKind.Retained)
					continue;
				var childVar = $"__rc_{changeIdx}_{retainedIdx++}";
				retainedVarByPosition[i] = childVar;
				codeWriter.WriteLine($"if (!global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.TryGet(this, \"{entry.OldNodeId}\", out var {childVar}))");
				codeWriter.Indent++;
				codeWriter.WriteLine($"{okVar} = false;");
				codeWriter.Indent--;
			}

			codeWriter.WriteLine($"if ({okVar})");
			using (PrePost.NewBlock(codeWriter))
			{
				// M13 optimization, extended to also cover same-slot Rebuilt entries: if this
				// change has no genuine insertions or removals (only Retained/Rebuilt entries,
				// each occupying the SAME slot count as before), emit per-position patches so
				// unaffected retained children keep their platform-side handler state (animation,
				// focus, scroll position) instead of a destructive Clear() + re-add of the WHOLE
				// collection. A Rebuilt entry still needs its own stale instance removed and the
				// freshly-created one inserted, but that is now scoped to just its one slot.
				bool hasGenuineAdded = false;
				for (int i = 0; i < change.NewChildren.Count; i++)
				{
					if (change.NewChildren[i].Kind == ChildChangeKind.Added)
					{ hasGenuineAdded = true; break; }
				}
				bool canUseTargetedPath = !hasGenuineAdded && change.RemovedNodeIds.Count == 0;

				if (canUseTargetedPath)
				{
					for (int i = 0; i < change.NewChildren.Count; i++)
					{
						var entry = change.NewChildren[i];
						if (entry.Kind == ChildChangeKind.Retained)
						{
							// Walk target positions; remove the existing element and re-insert at
							// the correct index when it's out of place. RemoveAt + Insert preserves
							// the IView instance and its handler — no Clear() and no
							// re-handler-creation.
							var v = retainedVarByPosition[i];
							codeWriter.WriteLine($"if ({i} < {layoutVar}!.Count && !object.ReferenceEquals({layoutVar}[{i}], {v}))");
							using (PrePost.NewBlock(codeWriter))
							{
								codeWriter.WriteLine($"int __existing = {layoutVar}.IndexOf((global::Microsoft.Maui.IView){v}!);");
								codeWriter.WriteLine($"if (__existing >= 0) {layoutVar}.RemoveAt(__existing);");
								codeWriter.WriteLine($"{layoutVar}.Insert({i}, (global::Microsoft.Maui.IView){v}!);");
							}
						}
						else // Rebuilt: replace just this one slot, leaving every other child alone.
						{
							var staleVar = $"__stale_{changeIdx}_{i}";
							codeWriter.WriteLine($"if (global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.TryGet(this, \"{entry.NewNodeId}\", out var {staleVar}))");
							using (PrePost.NewBlock(codeWriter))
							{
								codeWriter.WriteLine($"int __existing = {layoutVar}.IndexOf((global::Microsoft.Maui.IView){staleVar}!);");
								codeWriter.WriteLine($"if (__existing >= 0) {layoutVar}.RemoveAt(__existing);");
							}
							if (!EmitNewElement(codeWriter, entry.NewElement!, layoutVar, entry.NewNodeId, newIds, existingNamedFields, ref addedCounter, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem, insertIndex: i))
								return false;
						}
					}
				}
				else
				{
					// Clear children
					codeWriter.WriteLine($"{layoutVar}!.Clear();");

					// Re-add retained children and create+add new/rebuilt children in new order
					for (int i = 0; i < change.NewChildren.Count; i++)
					{
						var entry = change.NewChildren[i];
						if (entry.Kind == ChildChangeKind.Retained)
						{
							var childVar = retainedVarByPosition[i];
							codeWriter.WriteLine($"{layoutVar}.Add((global::Microsoft.Maui.IView){childVar}!);");
						}
						else // Added or Rebuilt
						{
							var newElement = entry.NewElement!;
							if (!EmitNewElement(codeWriter, newElement, layoutVar, entry.NewNodeId, newIds, existingNamedFields, ref addedCounter, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem))
								return false;
						}
					}
				}
			}
		}
		else if (contentPropertyName != null)
		{
			// Content property container (ContentPage, ContentView, ScrollView, Border, etc.)
			// These have a single content property — set directly instead of using Children.Add()
			if (!EmitContentPropertyChange(codeWriter, change, changeIdx, parentVar, parentType, isRoot, contentPropertyName, ref addedCounter, newIds, existingNamedFields, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem))
				return false;
		}
		// else: no content property at all (e.g. ResourceDictionary) and nothing to insert (the
		// bail-out above already covers the case where there WAS something to insert) — this is a
		// pure removal; nothing to emit here, the unregister loop below still runs.

		// Unregister removed children and their entire subtrees.
		// `change.RemovedNodeIds` already includes all descendants (collected by CollectSubtreeIds
		// in XamlNodeDiff). Since the generated node IDs are flat integer strings without any
		// hierarchical path component, an instance-level Unregister(nodeId) per ID is the correct
		// (and only) way to clean up the registry — there is no prefix to match against.
		foreach (var removedId in change.RemovedNodeIds)
		{
			codeWriter.WriteLine($"global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.Unregister(this, \"{removedId}\");");
		}

		if (guardedByParentTryGet)
		{
			codeWriter.Indent--;
			codeWriter.WriteLine("}");
		}

		return true;
	}

	/// <summary>
	/// Emits code for a child list change on a content property container (ContentPage, ContentView, etc.).
	/// Sets the content property to the single new child, or null if all children were removed.
	/// </summary>
	/// <returns><see langword="false"/> when the new content can't be represented by an assignment.</returns>
	static bool EmitContentPropertyChange(
		IndentedTextWriter codeWriter,
		ChildListChangeDiff change,
		int changeIdx,
		string parentVar,
		INamedTypeSymbol? parentType,
		bool isRoot,
		string contentPropertyName,
		ref int addedCounter,
		Dictionary<ElementNode, string>? newIds,
		Dictionary<string, XmlType>? existingNamedFields,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem)
	{
		// Use a typed cast when we know the parent's type — avoids `dynamic`, which pulls in
		// Microsoft.CSharp and is incompatible with NativeAOT / full trimming. Falls back to
		// dynamic only if parent type resolution failed.
		string parentAccessor;
		if (isRoot)
			parentAccessor = "this";
		else if (parentType != null)
			parentAccessor = $"(({parentType.ToFQDisplayString()}){parentVar}!)";
		else
			parentAccessor = $"((dynamic){parentVar}!)";

		var contentProperty = parentType?.GetAllProperties(contentPropertyName, context: null).FirstOrDefault();
		if (contentProperty?.Type.CanAdd(context: null) == true
			&& (change.NewChildren.Count != 1 || change.NewChildren[0].Kind == ChildChangeKind.Retained && change.RemovedNodeIds.Count > 0))
		{
			// A collection-shaped property can itself have been the assigned content value
			// (such as TableView.Root). Otherwise removing an item needs collection mutation.
			bool removesAssignedValue = change.NewChildren.Count == 0
				&& contentProperty.Type.IsReferenceType
				&& contentProperty.SetMethod is { IsStatic: false }
				&& change.SingleRemovedChildXmlType is { } removedXmlType
				&& removedXmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var removedType)
				&& removedType != null
				&& !IsMarkupExtensionOrValueProvider(removedType)
				&& !removedType.InheritsFrom(compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindingBase")!, context: null)
				&& !removedType.InheritsFrom(compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Internals.DynamicResource")!, context: null)
				&& compilation.ClassifyConversion(removedType, contentProperty.Type).IsImplicit;
			if (!removesAssignedValue)
				return false;
		}

		if (change.NewChildren.Count == 0)
		{
			codeWriter.WriteLine($"{parentAccessor}.{contentPropertyName} = null!;");
			return true;
		}

		// Content containers only have one child — use the first one
		var entry = change.NewChildren[0];
		if (entry.Kind == ChildChangeKind.Retained)
		{
			// Child is the same element — nothing to do for content property
			// (the retained child is already set as content)
			return true;
		}

		// New child — create it and set as content
		var newElement = entry.NewElement!;
		var childIdx = addedCounter++;
		var childVar = $"__na_{childIdx}";

		// Resolve type
		if (!newElement.XmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var childType)
			|| childType == null)
		{
			// Skip emission for this unresolvable change; do NOT emit `return;` — that would
			// abort the entire UpdateComponent() and drop the remaining changes. See B5 design note in GeneratePatchBody.
			codeWriter.WriteLine($"// Cannot resolve type '{newElement.XmlType.Name}' — content change skipped");
			return true;
		}

		// A settable content property whose type doesn't accept the child (e.g. a settable
		// IList<View>, where InitializeComponent adds the child to the collection) can't be
		// represented by an assignment.
		if (contentProperty != null && !compilation.ClassifyConversion(childType, contentProperty.Type).IsImplicit)
			return false;

		var fqName = childType.ToFQDisplayString();
		codeWriter.WriteLine($"var {childVar} = new {fqName}();");
		newElement.RegisterSourceInfo(codeWriter, projectItem, compilation.Assembly.Name, childVar);

		EmitNewElementNameScope(codeWriter, newElement, childVar, childType, rootType, existingNamedFields, compilation, xmlnsCache, typeCache);

		// Set properties on the new child
		EmitNewElementProperties(codeWriter, newElement, childVar, childType, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem);

		// Recursively create grandchildren
		if (!EmitNewElementChildren(codeWriter, newElement, childVar, entry.NewNodeId, newIds, existingNamedFields, ref addedCounter, childType, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem))
			return false;

		// Set as content. Assign the concrete child directly: a single content property (e.g.
		// ContentPage.Content, typed View) is not IView-typed, so casting up to IView would fail
		// (IView -> View is not an implicit conversion, CS0266). childVar is already declared as the
		// concrete node type, which implicitly converts to the content property type.
		codeWriter.WriteLine($"{parentAccessor}.{contentPropertyName} = {childVar};");

		// Register the new child
		codeWriter.WriteLine($"global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.Register(this, \"{entry.NewNodeId}\", {childVar});");
		return true;
	}

	/// <summary>
	/// Emits code that creates a new element, sets its simple properties, recursively creates
	/// its children, adds them, and registers everything in the component registry.
	/// Uses the <paramref name="newIds"/> dictionary to look up IDs for each node.
	/// </summary>
	/// <returns><see langword="false"/> when the element's subtree can't be represented in a patch.</returns>
	static bool EmitNewElement(
		IndentedTextWriter codeWriter,
		ElementNode element,
		string parentLayoutVar,
		string nodeId,
		Dictionary<ElementNode, string>? newIds,
		Dictionary<string, XmlType>? existingNamedFields,
		ref int addedCounter,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem,
		int? insertIndex = null)
	{
		// Resolve XmlType → C# type
		if (!element.XmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var typeSymbol)
			|| typeSymbol == null)
		{
			// Skip without emitting `return;` (see EmitContentPropertyChange note).
			codeWriter.WriteLine($"// Cannot resolve type '{element.XmlType.Name}' — element creation skipped");
			return true;
		}

		var fqName = typeSymbol.ToFQDisplayString();
		var idx = addedCounter++;
		var varName = $"__na_{idx}";

		// Diagnostics observers can read source info synchronously when a child is attached.
		codeWriter.WriteLine($"var {varName} = new {fqName}();");
		element.RegisterSourceInfo(codeWriter, projectItem, compilation.Assembly.Name, varName);

		EmitNewElementNameScope(codeWriter, element, varName, typeSymbol, rootType, existingNamedFields, compilation, xmlnsCache, typeCache);

		// Set properties
		EmitNewElementProperties(codeWriter, element, varName, typeSymbol, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem);

		// Recursively create children
		if (!EmitNewElementChildren(codeWriter, element, varName, nodeId, newIds, existingNamedFields, ref addedCounter, typeSymbol, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem))
			return false;

		// Add to parent layout — at a specific slot when replacing a single rebuilt child
		// in place (insertIndex given), otherwise appended in iteration order (plain add).
		if (insertIndex is { } slot)
			codeWriter.WriteLine($"{parentLayoutVar}.Insert({slot}, (global::Microsoft.Maui.IView){varName});");
		else
			codeWriter.WriteLine($"{parentLayoutVar}.Add((global::Microsoft.Maui.IView){varName});");

		// Register in component registry
		codeWriter.WriteLine($"global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.Register(this, \"{nodeId}\", {varName});");
		return true;
	}

	static void EmitNewElementNameScope(
		IndentedTextWriter codeWriter,
		ElementNode element,
		string varName,
		INamedTypeSymbol typeSymbol,
		INamedTypeSymbol rootType,
		Dictionary<string, XmlType>? existingNamedFields,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache)
	{
		var isElement = InheritsFrom(typeSymbol, "global::Microsoft.Maui.Controls.Element");
		if (InheritsFrom(rootType, "global::Microsoft.Maui.Controls.BindableObject"))
		{
			var nameScopeVar = $"__ns_{varName}";
			using (PrePost.NewConditional(codeWriter, "!_MAUIXAML_SG_NAMESCOPE_DISABLE"))
			{
				codeWriter.WriteLine($"var {nameScopeVar} = global::Microsoft.Maui.Controls.Internals.NameScope.GetNameScope(this);");
				codeWriter.WriteLine($"if ({nameScopeVar} != null)");
				using (PrePost.NewBlock(codeWriter))
				{
					if (isElement)
						codeWriter.WriteLine($"{varName}.transientNamescope = {nameScopeVar};");

					if (element.Properties.TryGetValue(XmlName.xName, out var nameNode)
						&& nameNode is ValueNode { Value: string name })
					{
						var escapedName = EscapeString(name);
						var previousVar = $"__previous_{varName}";
						codeWriter.WriteLine($"var {previousVar} = {nameScopeVar}.FindByName(\"{escapedName}\");");
						codeWriter.WriteLine($"if (!global::System.Object.ReferenceEquals({previousVar}, {varName}))");
						using (PrePost.NewBlock(codeWriter))
						{
							codeWriter.WriteLine($"if ({previousVar} != null)");
							codeWriter.Indent++;
							codeWriter.WriteLine($"{nameScopeVar}.UnregisterName(\"{escapedName}\");");
							codeWriter.Indent--;
							codeWriter.WriteLine($"{nameScopeVar}.RegisterName(\"{escapedName}\", {varName});");
						}
					}
				}
			}
		}

		if (element.Properties.TryGetValue(XmlName.xName, out var fieldNameNode)
			&& fieldNameNode is ValueNode { Value: string fieldName })
		{
			if (existingNamedFields?.TryGetValue(fieldName, out var existingFieldXmlType) == true
				&& existingFieldXmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var existingFieldType)
				&& existingFieldType is not null
				&& IsAssignableTo(typeSymbol, existingFieldType, compilation))
			{
				codeWriter.WriteLine($"this.{GeneratorHelpers.EscapeIdentifier(fieldName)} = {varName};");
			}
			if (isElement)
				codeWriter.WriteLine($"{varName}.StyleId ??= \"{EscapeString(fieldName)}\";");
		}
	}

	static bool IsAssignableTo(ITypeSymbol sourceType, ITypeSymbol targetType, Compilation compilation)
	{
		var conversion = compilation.ClassifyConversion(sourceType, targetType);
		return conversion.Exists && conversion.IsImplicit;
	}

	/// <summary>
	/// Emits property assignments for a newly created element.
	/// </summary>
	static void EmitNewElementProperties(
		IndentedTextWriter codeWriter,
		ElementNode element,
		string varName,
		INamedTypeSymbol typeSymbol,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem)
	{
		foreach (var kvp in element.Properties)
		{
			// Skip XAML directives (x:Name, x:Class, x:DataType, x:FieldModifier, x:TypeArguments, etc.).
			// After XamlParser.ParsePropertyName normalization these all use the literal "x" prefix
			// as their NamespaceURI (see XmlName.xName/xKey/xClass/etc).
			if (kvp.Key.NamespaceURI == "x")
				continue;

			if (kvp.Value is ValueNode valueNode)
			{
				var propName = kvp.Key.LocalName;
				var rawValue = valueNode.Value?.ToString() ?? string.Empty;

				if (TryEmitExtensionPropertyChange(codeWriter, new PropertyDiff(kvp.Key, PropertyDiffKind.Set, rawValue, sourceValue: valueNode),
					typeSymbol, varName, element, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem))
					continue;

				if (propName.Contains('.'))
				{
					// Attached property on a new element — use SetValue pattern
					var syntheticDiff = new PropertyDiff(kvp.Key, PropertyDiffKind.Set, rawValue, sourceValue: valueNode);
					TryEmitAttachedPropertyChange(codeWriter, syntheticDiff, varName, typeSymbol, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem);
				}
				else if (!propName.Contains('.')
					&& typeSymbol.GetAllEvents(context: null).FirstOrDefault(e => e.Name == propName) is { } eventSymbol)
				{
					// XAML event wiring (e.g. Button.Clicked="OnClicked") — an event can only be
					// subscribed via +=, never assigned with =. This matters here because a local
					// rebuild (ChildChangeKind.Rebuilt) constructs a brand-new instance through
					// this same helper, so an unrelated x:Name rename on a node that also has event
					// attributes must still wire them up — otherwise the rebuilt instance would
					// silently lose its event handlers.
					if (IsValidCSharpIdentifier(rawValue))
						codeWriter.WriteLine($"{varName}.{propName} += {rawValue};");
					else
						codeWriter.WriteLine($"// Event '{propName}' handler '{rawValue}' is not a valid identifier — skipped subscribe");
				}
				else
				{
					var valueExpr = BuildValueExpression(rawValue, typeSymbol, propName, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem, valueNode);
					if (valueExpr != null)
						codeWriter.WriteLine($"{varName}.{propName} = {valueExpr};");
				}
			}
			else if (kvp.Value is MarkupNode)
			{
				// Markup extension (Binding, StaticResource, DynamicResource, etc.)
				var syntheticDiff = new PropertyDiff(kvp.Key, PropertyDiffKind.Set, null, kvp.Value);
				TryEmitMarkupNodeChange(codeWriter, syntheticDiff, typeSymbol, varName, isRoot: false,
					compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem);
			}
			else if (kvp.Value is ElementNode or ListNode)
			{
				if (!TryEmitNewElementComplexProperty(
					codeWriter,
					element,
					kvp.Value,
					varName,
					typeSymbol,
					compilation,
					xmlnsCache,
					typeCache,
					rootType,
					sourceProductionContext,
					projectItem))
				{
					codeWriter.WriteLine($"// Complex property '{kvp.Key.LocalName}' ({kvp.Value.GetType().Name}) — skipped (not yet supported)");
				}
			}
		}
	}

	/// <summary>
	/// Emits an element-valued property through the InitializeComponent visitor pipeline. Used while
	/// constructing a new element, and by <see cref="TryEmitExistingElementComplexProperty"/> to
	/// rebuild and reassign a single element value on an existing element.
	/// </summary>
	static bool TryEmitNewElementComplexProperty(
		IndentedTextWriter codeWriter,
		ElementNode element,
		INode propertyNode,
		string varName,
		INamedTypeSymbol typeSymbol,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem)
	{
		// This speculative path does not run SetResourcesVisitor, so accepting resources here
		// would emit an incomplete subtree.
		if (ContainsInlineResources(propertyNode))
			return false;

		var preflightDiagnosticContext = CreateConversionContext(
			compilation,
			sourceProductionContext,
			xmlnsCache,
			typeCache,
			rootType,
			projectItem);
		preflightDiagnosticContext.BeginDiagnosticBuffering();
		bool containsStaticResource;
		try
		{
			containsStaticResource = ContainsStaticResourceReference(propertyNode, markup => ExpandMarkupForUC(
				markup,
				compilation,
				xmlnsCache,
				typeCache,
				rootType,
				sourceProductionContext,
				projectItem,
				preflightDiagnosticContext.ReportDiagnostic));
		}
		finally
		{
			preflightDiagnosticContext.DiscardBufferedDiagnostics();
		}

		if (containsStaticResource)
			return false;

		using var captureStringWriter = new StringWriter(CultureInfo.InvariantCulture);
		using var captureWriter = new IndentedTextWriter(captureStringWriter, "\t") { NewLine = NewLine };
		var context = CreateConversionContext(
			compilation,
			sourceProductionContext,
			xmlnsCache,
			typeCache,
			rootType,
			projectItem,
			captureWriter);
		context.Variables[element] = new DirectValue(typeSymbol, varName);
		context.BeginDiagnosticBuffering();

		try
		{
			propertyNode.Accept(new CreateValuesVisitor(context), element);
			propertyNode.Accept(new SetPropertiesVisitor(context, stopOnResourceDictionary: true), element);
		}
		catch (InvalidOperationException)
		{
			context.DiscardBufferedDiagnostics();
			return false;
		}

		captureWriter.Flush();
		var capturedCode = captureStringWriter.ToString();
		if (string.IsNullOrWhiteSpace(capturedCode))
		{
			context.DiscardBufferedDiagnostics();
			return false;
		}

		codeWriter.WriteLine("{");
		codeWriter.Indent++;
		foreach (var line in capturedCode.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
		{
			if (!string.IsNullOrEmpty(line))
				codeWriter.WriteLine(line);
		}

		foreach (var localMethod in context.LocalMethods)
		{
			codeWriter.WriteLine();
			foreach (var line in localMethod.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
			{
				if (string.IsNullOrWhiteSpace(line))
					codeWriter.InnerWriter.WriteLine();
				else
					codeWriter.WriteLine(line);
			}
		}

		codeWriter.Indent--;
		codeWriter.WriteLine("}");
		context.FlushBufferedDiagnostics();
		return true;
	}

	/// <summary>
	/// Replaces an element-valued property (e.g. <c>&lt;Label.Background&gt;&lt;SolidColorBrush .../&gt;&lt;/Label.Background&gt;</c>)
	/// on an existing element by rebuilding the value with the InitializeComponent visitor pipeline
	/// and reassigning it. Outside templates, any edit inside such a property element surfaces as a
	/// whole-property diff on the owner, so the value is always rebuilt rather than patched.
	/// Only single values implicitly assignable to the property type are supported: collections,
	/// markup extensions, and values containing unexpanded markup keep the skip path, as do edits
	/// inside realized templates or where either value subtree declares <c>x:Name</c>.
	/// </summary>
	static bool TryEmitExistingElementComplexProperty(
		IndentedTextWriter codeWriter,
		ElementNode? ownerNode,
		PropertyDiff propDiff,
		INamedTypeSymbol ownerType,
		string ownerExpression,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem)
	{
		var propName = propDiff.PropertyName.LocalName;
		if (ownerNode is null
			|| propDiff.NewNode is not ElementNode valueNode
			|| propName.Contains('.')
			|| !ownerNode.Properties.TryGetValue(propDiff.PropertyName, out var ownerValue)
			|| !ReferenceEquals(ownerValue, valueNode)
			|| (propDiff.OldNode is { } oldValue && ContainsNode(oldValue, IsNamedElement)))
			return false;

		// Prepare a detached subtree: the parsed tree is also used for node IDs and future diffs.
		var emissionOwner = CloneIgnorableAncestors(ownerNode);
		valueNode = (ElementNode)valueNode.Clone();
		emissionOwner.Properties[propDiff.PropertyName] = valueNode;
		valueNode.Accept(new XamlNodeVisitor((node, parent) =>
		{
			node.Parent = parent;
			node.IgnorablePrefixes = node.IgnorablePrefixes?.ToList();
		}), emissionOwner);
		var pruneVisitor = new PruneIgnoredNodesVisitor();
		pruneVisitor.Visit(emissionOwner, emissionOwner.Parent ?? emissionOwner);
		if (!emissionOwner.Properties.ContainsKey(propDiff.PropertyName))
			return false;
		valueNode.Accept(pruneVisitor, emissionOwner);

		var markupExtension = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.IMarkupExtension");
		var valueProvider = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.IValueProvider");
		if (ContainsNode(valueNode, node => node is MarkupNode || IsNamedElement(node)
			|| (node is ElementNode element
				&& element.XmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var type)
				&& type is not null
				&& ((markupExtension is not null && type.Implements(markupExtension))
					// Inline styles can still use triggers and setters, which do not resolve names.
					|| (valueProvider is not null && type.Implements(valueProvider)
						&& !InheritsFrom(type, "global::Microsoft.Maui.Controls.TriggerBase")
						&& type.ToFQDisplayString() != "global::Microsoft.Maui.Controls.Setter")))))
			return false;

		if (!valueNode.XmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var valueType)
			|| valueType is null
			|| InheritsFrom(valueType, "global::Microsoft.Maui.Controls.ElementTemplate")
			|| (valueProvider is not null && valueType.Implements(valueProvider)))
			return false;

		var property = FindProperty(ownerType, propName);
		if (property is null || property.SetMethod is null || !IsAssignableTo(valueType, property.Type, compilation))
			return false;

		using var captureStringWriter = new StringWriter(CultureInfo.InvariantCulture);
		using var captureWriter = new IndentedTextWriter(captureStringWriter, "\t") { NewLine = NewLine };
		const string ownerLocal = "__uc_owner";
		if (!TryEmitNewElementComplexProperty(captureWriter, emissionOwner, valueNode, ownerLocal, ownerType,
			compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem))
			return false;

		captureWriter.Flush();
		codeWriter.WriteLine("{");
		codeWriter.Indent++;
		codeWriter.WriteLine($"var {ownerLocal} = {ownerExpression};");
		EmitRemoveBindingIfNeeded(codeWriter, ownerLocal, ownerType, propName);
		foreach (var line in captureStringWriter.ToString().Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
		{
			if (!string.IsNullOrEmpty(line))
				codeWriter.WriteLine(line);
		}
		codeWriter.Indent--;
		codeWriter.WriteLine("}");
		return true;
	}

	static ElementNode CloneIgnorableAncestors(ElementNode node)
	{
		var ancestors = new Stack<INode>();
		for (INode? ancestor = node; ancestor is not null; ancestor = ancestor.Parent)
			ancestors.Push(ancestor);

		var visitor = new PruneIgnoredNodesVisitor();
		var ignorableName = new XmlName(XamlParser.McUri, "Ignorable");
		INode? parent = null;
		while (ancestors.Count != 0)
		{
			var ancestor = ancestors.Pop();
			if (ancestor is ListNode list)
			{
				parent = new ListNode([], list.NamespaceResolver)
				{
					Parent = parent,
					XmlName = list.XmlName,
					IgnorablePrefixes = list.IgnorablePrefixes?.ToList()
				};
				continue;
			}
			if (ancestor is not ElementNode original)
				continue;

			var clone = new ElementNode(original.XmlType, original.NamespaceURI, original.NamespaceResolver)
			{
				Parent = parent,
				DefaultXmlNamespace = original.DefaultXmlNamespace,
				IgnorablePrefixes = original.IgnorablePrefixes?.ToList()
			};
			if (original.Properties.TryGetValue(ignorableName, out var ignorable))
				clone.Properties[ignorableName] = ignorable.Clone();
			if (original.Properties.TryGetValue(XmlName.xDataType, out var dataType))
				clone.Properties[XmlName.xDataType] = dataType.Clone();
			visitor.Visit(clone, parent ?? clone);
			clone.Properties.Remove(ignorableName);
			parent = clone;
		}
		return (ElementNode)parent!;
	}

	static bool IsNamedElement(INode node) => node is ElementNode element && element.Properties.ContainsKey(XmlName.xName);

	static bool ContainsNode(INode node, Func<INode, bool> predicate)
	{
		if (predicate(node))
			return true;

		if (node is ElementNode element)
		{
			foreach (var property in element.Properties.Values)
			{
				if (ContainsNode(property, predicate))
					return true;
			}
			foreach (var child in element.CollectionItems)
			{
				if (ContainsNode(child, predicate))
					return true;
			}
		}
		else if (node is ListNode list)
		{
			foreach (var child in list.CollectionItems)
			{
				if (ContainsNode(child, predicate))
					return true;
			}
		}
		return false;
	}

	static bool ContainsInlineResources(INode node)
	{
		if (node is ElementNode element)
		{
			if (element.XmlType.Name == "ResourceDictionary")
				return true;

			foreach (var property in element.Properties)
			{
				if (property.Key.LocalName == "Resources"
					|| property.Key.LocalName.EndsWith(".Resources", StringComparison.Ordinal)
					|| ContainsInlineResources(property.Value))
				{
					return true;
				}
			}

			foreach (var child in element.CollectionItems)
			{
				if (ContainsInlineResources(child))
					return true;
			}

			return false;
		}

		if (node is ListNode list)
		{
			foreach (var child in list.CollectionItems)
			{
				if (ContainsInlineResources(child))
					return true;
			}
		}

		return false;
	}

	static bool ContainsStaticResourceReference(INode node, Func<MarkupNode, INode?> expandMarkup)
		=> ContainsResourceReference(node, element => IsStaticResourceExtension(element.XmlType.Name), expandMarkup);

	static bool ContainsResourceReference(INode node, Func<ElementNode, bool> matches, Func<MarkupNode, INode?> expandMarkup)
		=> ContainsResourceReference(node, (element, _) => matches(element), expandMarkup);

	static bool ContainsResourceReference(INode node, Func<ElementNode, INode, bool> matches, Func<MarkupNode, INode?> expandMarkup, INode? markupOrigin = null)
	{
		if (node is MarkupNode markup)
		{
			var expanded = expandMarkup(markup);
			return expanded is not null && ContainsResourceReference(expanded, matches, expandMarkup, markupOrigin ?? markup);
		}

		if (node is ElementNode element)
		{
			if (matches(element, markupOrigin ?? element))
				return true;

			foreach (var property in element.Properties.Values)
			{
				if (ContainsResourceReference(property, matches, expandMarkup, markupOrigin))
					return true;
			}

			foreach (var child in element.CollectionItems)
			{
				if (ContainsResourceReference(child, matches, expandMarkup, markupOrigin))
					return true;
			}

			return false;
		}

		if (node is ListNode list)
		{
			foreach (var child in list.CollectionItems)
			{
				if (ContainsResourceReference(child, matches, expandMarkup, markupOrigin))
					return true;
			}
		}

		return false;
	}

	static bool IsStaticResourceExtension(string typeName) =>
		typeName is "StaticResource" or "StaticResourceExtension";

	/// <summary>
	/// Recursively creates children for a newly created element, handling both
	/// Layout containers (Children.Add) and Content containers (Content property).
	/// </summary>
	/// <returns><see langword="false"/> when a child can't be placed into its parent's content property.</returns>
	static bool EmitNewElementChildren(
		IndentedTextWriter codeWriter,
		ElementNode element,
		string varName,
		string nodeId,
		Dictionary<ElementNode, string>? newIds,
		Dictionary<string, XmlType>? existingNamedFields,
		ref int addedCounter,
		INamedTypeSymbol typeSymbol,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem)
	{
		if (element.CollectionItems.Count == 0)
			return true;

		bool hasElementChildren = false;
		for (int i = 0; i < element.CollectionItems.Count; i++)
		{
			if (element.CollectionItems[i] is ElementNode)
			{ hasElementChildren = true; break; }
		}

		if (!hasElementChildren)
			return true;

		bool isLayout = InheritsFrom(typeSymbol, "global::Microsoft.Maui.Controls.Layout");
		if (isLayout)
		{
			// Deterministic, collision-free local var name: `varName` is already unique
			// (`__na_N` where N comes from addedCounter). Suffix avoids `String.GetHashCode()`
			// which is randomized per-process and would break Roslyn output caching.
			var childLayoutVar = $"__nal{varName}";
			codeWriter.WriteLine($"var {childLayoutVar} = (global::Microsoft.Maui.Controls.Layout){varName};");

			for (int i = 0; i < element.CollectionItems.Count; i++)
			{
				if (element.CollectionItems[i] is ElementNode childElement)
				{
					string childNodeId;
					if (newIds != null && newIds.TryGetValue(childElement, out var childId))
						childNodeId = childId;
					else
						childNodeId = $"{nodeId}_{i}"; // fallback
					if (!EmitNewElement(codeWriter, childElement, childLayoutVar, childNodeId, newIds, existingNamedFields, ref addedCounter, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem))
						return false;
				}
			}
		}
		else
		{
			// Content property container — place each element child exactly like InitializeComponent
			// does (see EmitContentPropertyPlacement).
			var contentProp = typeSymbol.GetContentPropertyName(context: null);
			if (contentProp == null)
			{
				// Skip without `return;` — see EmitContentPropertyChange note.
				codeWriter.WriteLine($"// Non-layout container '{typeSymbol.Name}' has no [ContentProperty] — grandchild emission skipped");
				return true;
			}

			for (int i = 0; i < element.CollectionItems.Count; i++)
			{
				if (element.CollectionItems[i] is ElementNode childElement)
				{
					string childNodeId;
					if (newIds != null && newIds.TryGetValue(childElement, out var childId))
						childNodeId = childId;
					else
						childNodeId = $"{nodeId}_{i}";

					// Create the child element inline (not via EmitNewElement which adds to layout)
					if (!childElement.XmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var childType)
						|| childType == null)
					{
						// Skip only this child; its siblings still belong in a collection content property.
						codeWriter.WriteLine($"// Cannot resolve type '{childElement.XmlType.Name}' — content child skipped");
						continue;
					}

					var childIdx = addedCounter++;
					var childVar = $"__na_{childIdx}";
					codeWriter.WriteLine($"var {childVar} = new {childType.ToFQDisplayString()}();");
					childElement.RegisterSourceInfo(codeWriter, projectItem, compilation.Assembly.Name, childVar);
					EmitNewElementNameScope(codeWriter, childElement, childVar, childType, rootType, existingNamedFields, compilation, xmlnsCache, typeCache);
					EmitNewElementProperties(codeWriter, childElement, childVar, childType, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem);
					if (!EmitNewElementChildren(codeWriter, childElement, childVar, childNodeId, newIds, existingNamedFields, ref addedCounter, childType, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem))
						return false;

					if (!EmitContentPropertyPlacement(codeWriter, varName, typeSymbol, contentProp, childElement, childVar, childType,
						compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem))
						return false;
					codeWriter.WriteLine($"global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.Register(this, \"{childNodeId}\", {childVar});");
				}
			}
		}

		return true;
	}

	static bool IsMarkupExtensionOrValueProvider(ITypeSymbol type) =>
		type.AllInterfaces.Any(i => i.OriginalDefinition.ToFQDisplayString() is
			"global::Microsoft.Maui.Controls.Xaml.IMarkupExtension"
			or "global::Microsoft.Maui.Controls.Xaml.IMarkupExtension<T>"
			or "global::Microsoft.Maui.Controls.Xaml.IValueProvider");

	/// <summary>
	/// Places a newly created child into its parent's content property with the same
	/// <see cref="SetPropertyHelpers.SetPropertyValue"/> call InitializeComponent uses for implicit
	/// content, so the patch assigns, calls <c>SetValue</c>, or calls <c>Add</c> exactly as a fresh
	/// instance would.
	/// </summary>
	/// <returns><see langword="false"/> when InitializeComponent can't place the child either (it
	/// reports an error for that XAML).</returns>
	static bool EmitContentPropertyPlacement(
		IndentedTextWriter codeWriter,
		string parentVar,
		INamedTypeSymbol parentType,
		string contentPropertyName,
		ElementNode childElement,
		string childVar,
		INamedTypeSymbol childType,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem)
	{
		// InitializeComponent places the value a markup extension or value provider returns, which this
		// patch doesn't compute; placing the raw instance wouldn't compile.
		if (IsMarkupExtensionOrValueProvider(childType))
			return false;

		using var captureStringWriter = new StringWriter(CultureInfo.InvariantCulture);
		using var captureWriter = new IndentedTextWriter(captureStringWriter, "\t") { NewLine = NewLine };
		// InitializeComponent already reports any diagnostic for this XAML; only record failure here.
		bool failed = false;
		var context = CreateConversionContext(compilation, sourceProductionContext, xmlnsCache, typeCache, rootType, projectItem,
			captureWriter, diagnostic => failed |= diagnostic.Severity == DiagnosticSeverity.Error);
		context.Variables[childElement] = new DirectValue(childType, childVar);

		SetPropertyHelpers.SetPropertyValue(captureWriter, new DirectValue(parentType, parentVar),
			new XmlName(childElement.NamespaceURI, contentPropertyName), childElement, context);

		captureWriter.Flush();
		var captured = captureStringWriter.ToString();
		if (failed || string.IsNullOrWhiteSpace(captured))
			return false;

		foreach (var line in captured.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
			codeWriter.WriteLine(line);
		return true;
	}

	/// <summary>
	/// Emits guarded additions for explicit dictionaries and addition-only implicit containers.
	/// Other implicit resource edits retain the existing keyed update/removal path.
	/// </summary>
	/// <returns><see langword="false"/> if the entire patch must use structural fallback.</returns>
	static bool EmitResourceDictionaryChange(
		IndentedTextWriter codeWriter,
		INode newNode,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem,
		IReadOnlyDictionary<ElementNode, string>? nodeIds,
		Dictionary<string, XmlType>? existingNamedFields,
		INode? previousResources)
	{
		// Collect resource elements from the new node
		var resourceElements = new List<ElementNode>();
		if (newNode is ListNode listNode)
		{
			foreach (var item in listNode.CollectionItems)
			{
				if (item is ElementNode en)
					resourceElements.Add(en);
			}
		}
		else if (newNode is ElementNode singleElement)
		{
			if (singleElement.XmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var resourceType)
				&& resourceType != null
				&& (resourceType.ToFQDisplayString() == "global::Microsoft.Maui.Controls.ResourceDictionary"
					|| InheritsFrom(resourceType, "global::Microsoft.Maui.Controls.ResourceDictionary")))
			{
				var additions = singleElement.CollectionItems.OfType<ElementNode>().Where(CanEmitResourceAddition)
					.Where(resource => previousResources is not ElementNode previousDictionary
						|| !previousDictionary.CollectionItems.Any(previous => XamlNodeDiff.NodeValueEquals(previous, resource)));
				return EmitResourceAdditions(codeWriter, additions, "this.Resources", compilation, xmlnsCache, typeCache,
					rootType, sourceProductionContext, projectItem, nodeIds, existingNamedFields);
			}
			else
				resourceElements.Add(singleElement);
		}

		var previousElements = previousResources switch
		{
			ListNode previousList => previousList.CollectionItems,
			ElementNode previousElement => new List<INode> { previousElement },
			_ => new List<INode>()
		};
		// Only additions use guarded inflation. Keep the existing update/removal path for other edits.
		var retainedIndex = 0;
		foreach (var element in resourceElements)
			if (retainedIndex < previousElements.Count && XamlNodeDiff.NodeValueEquals(previousElements[retainedIndex], element))
				retainedIndex++;
		var addedResources = resourceElements.Where(resource =>
			!previousElements.Any(previous => XamlNodeDiff.NodeValueEquals(previous, resource))).ToList();
		if (retainedIndex == previousElements.Count && addedResources.All(CanEmitResourceAddition))
		{
			return EmitResourceAdditions(codeWriter, addedResources, "this.Resources", compilation, xmlnsCache, typeCache,
				rootType, sourceProductionContext, projectItem, nodeIds, existingNamedFields, trackResourceKeys: true);
		}

		var implicitStyles = addedResources.Where(element => element.XmlType.Name == "Style"
			&& !element.Properties.ContainsKey(XmlName.xKey)
			&& !element.Properties.ContainsKey(new XmlName("", "Class"))).ToList();

		var keyedResources = new List<(string key, ElementNode element)>();
		foreach (var elem in resourceElements)
		{
			if (elem.Properties.TryGetValue(XmlName.xKey, out var keyNode) && keyNode is ValueNode keyVal && keyVal.Value is string key)
				keyedResources.Add((key, elem));
		}

		// Pre-compute which resources can actually be encoded as C# expressions.
		// Resources we can't encode (custom types, converters, etc.) are left untouched.
		var emittableResources = new List<(string key, string valueExpr)>();
		foreach (var (key, elem) in keyedResources)
		{
			var valueExpr = BuildResourceValueExpression(elem, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem);
			if (valueExpr != null)
				emittableResources.Add((key, valueExpr));
			else
				codeWriter.WriteLine($"// Cannot encode resource '{key}' \u2014 left untouched");
		}

		// Bail out only if the previous emit registered no managed keys AND there is nothing new
		// to emit. If we ever managed keys before, we must still emit the removal loop so that
		// clearing all resources (or changing them to an empty / fully-unencodable set) takes
		// effect — otherwise stale keys remain in this.Resources forever.
		// The runtime helper GetResourceKeys returns Array.Empty when nothing was registered,
		// so the emitted foreach degenerates to a no-op in the truly-never-emitted case.
		if (keyedResources.Count == 0 && emittableResources.Count == 0)
		{
			codeWriter.WriteLine("foreach (var __rk in global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.GetResourceKeys(this))");
			codeWriter.Indent++;
			codeWriter.WriteLine("this.Resources.Remove(__rk);");
			codeWriter.Indent--;
			codeWriter.WriteLine("global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.RegisterResourceKeys(this, global::System.Array.Empty<string>());");
			return EmitResourceAdditions(codeWriter, implicitStyles, "this.Resources", compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem, nodeIds, existingNamedFields);
		}

		// Remove old resource keys that are no longer in the new XAML (only keys we manage).
		// Include ALL keyed resources (not just emittable) so we don't accidentally remove
		// a resource that became non-emittable but is still present in the XAML.
		// IMPORTANT: enumerate in sorted order so generator output is deterministic
		// (HashSet<string> enumeration order is implementation-defined).
		var allNewKeysSorted = keyedResources.Select(kr => kr.key)
			.Distinct(StringComparer.Ordinal)
			.OrderBy(k => k, StringComparer.Ordinal)
			.ToList();
		codeWriter.WriteLine("foreach (var __rk in global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.GetResourceKeys(this))");
		using (PrePost.NewBlock(codeWriter))
		{
			var allKeysList = string.Join(", ", allNewKeysSorted.Select(k => $"\"{EscapeString(k)}\""));
			codeWriter.WriteLine($"if (global::System.Array.IndexOf(new string[] {{ {allKeysList} }}, __rk) < 0)");
			codeWriter.Indent++;
			codeWriter.WriteLine("this.Resources.Remove(__rk);");
			codeWriter.Indent--;
		}

		// Add/update emittable resources
		foreach (var (key, valueExpr) in emittableResources)
		{
			codeWriter.WriteLine($"this.Resources[\"{EscapeString(key)}\"] = {valueExpr};");
		}

		// Register only the keys we manage for next patch
		var keysArrayExpr = string.Join(", ", emittableResources.Select(kr => $"\"{EscapeString(kr.key)}\""));
		codeWriter.WriteLine($"global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.RegisterResourceKeys(this, new string[] {{ {keysArrayExpr} }});");

		return EmitResourceAdditions(codeWriter, implicitStyles, "this.Resources", compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem, nodeIds, existingNamedFields);
	}

	// Null means the whole patch must fall back, not just this individual change.
	static bool? TryEmitImplicitStyleSetterChange(
		IndentedTextWriter codeWriter,
		NodeDiff nodeDiff,
		HashSet<ElementNode> replacedStyles,
		List<string> oldImplicitStyleKeys,
		List<(ElementNode Old, ElementNode New, INamedTypeSymbol OldTarget, INamedTypeSymbol? NewTarget)> retargetedStyles,
		List<(ElementNode Original, ElementNode Expanded, bool IsImplicit)> replacementNodes,
		ref bool replacementUsesStaticResource,
		Dictionary<ElementNode, string>? nodeIds,
		Dictionary<string, XmlType>? existingNamedFields,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem)
	{
		if (!InheritsFrom(rootType, "global::Microsoft.Maui.Controls.ResourceDictionary")
			|| nodeDiff.NewNode is not ElementNode changedNode)
			return false;

		ElementNode? style;
		bool IsStyle(ElementNode node)
			=> node.XmlType.Name == "Style"
				&& node.XmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var type)
				&& type?.ToFQDisplayString() == "global::Microsoft.Maui.Controls.Style";
		static ElementNode? GetParentElement(ElementNode node)
			=> (node.Parent is ListNode list ? list.Parent : node.Parent) as ElementNode;
		bool changesTargetType = IsStyle(changedNode);
		var targetTypeName = new XmlName("", "TargetType");
		if (changesTargetType)
		{
			// Style.TargetType is construction-only and keys implicit styles, so a changed
			// TargetType must rebuild the style instead of assigning the read-only property.
			if (!nodeDiff.PropertyChanges.Any(change => change.PropertyName == targetTypeName))
				return false;
			style = changedNode;
		}
		else if (changedNode.XmlType.Name == "Setter"
			&& changedNode.XmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var setterType)
			&& setterType?.ToFQDisplayString() == "global::Microsoft.Maui.Controls.Setter"
			&& !nodeDiff.PropertyChanges.Any(change => change.PropertyName.LocalName != "Value"
				|| change.Kind != PropertyDiffKind.Set || change.NewNode is not null))
		{
			style = GetParentElement(changedNode);
		}
		else
			return false;

		if (style is null || !IsStyle(style) || style.Parent is not SGRootNode dictionary)
			return false;

		string? key = null;
		if (style.Properties.TryGetValue(XmlName.xKey, out var keyNode))
		{
			if (keyNode is not ValueNode { Value: string keyString })
				return false;
			key = keyString;
		}
		bool isImplicitStyle = key is null && !style.Properties.ContainsKey(new XmlName("", "Class"));
		// Keyed and Class styles are updated in place, which can't change their TargetType.
		if (!isImplicitStyle && changesTargetType)
			return false;
		string? classStyleId = null;
		if (!isImplicitStyle && key is null && (nodeIds?.TryGetValue(style, out classStyleId) != true || string.IsNullOrEmpty(classStyleId)))
			return false;

		if (replacedStyles.Contains(style))
			return true;

		INamedTypeSymbol? oldTargetType = null;
		if (changesTargetType)
		{
			// A runtime-valued old TargetType has no known dictionary key. Let the
			// construction-only fallback handle the edit rather than leaving a stale style.
			if (nodeDiff.OldNode is not { } oldStyle
				|| oldStyle.Properties.ContainsKey(XmlName.xKey)
				|| oldStyle.Properties.ContainsKey(new XmlName("", "Class")))
				return false;
			var context = CreateConversionContext(compilation, sourceProductionContext, xmlnsCache,
				typeCache, rootType, projectItem, diagnosticReporter: static _ => { });
			var oldClone = (ElementNode)oldStyle.Clone();
			oldClone.Accept(new XamlNodeVisitor((node, parentNode) => node.Parent = parentNode), dictionary);
			oldClone.Accept(new ExpandMarkupsVisitor(context), null);
			oldClone.Accept(new SimplifyTypeExtensionVisitor(), null);
			oldTargetType = SetPropertyHelpers.GetStyleTargetType(oldClone, context, reportDiagnostics: false);
			if (oldTargetType is null)
				return false;
		}

		replacedStyles.Add(style);
		// Mutating the live Setter neither converts Setter.Value through the IC pipeline nor
		// reapplies the style. Rebuild the style instead. Replacing an implicit style notifies its
		// consumers (they look it up by type); keyed and Class styles are held directly by their
		// consumers (StaticResource, StyleClass, BasedOn), so their live instance is updated in place.
		using (PrePost.NewBlock(codeWriter))
		{
			var context = CreateConversionContext(compilation, sourceProductionContext, xmlnsCache,
				typeCache, rootType, projectItem, codeWriter);
			context.Variables[dictionary] = new DirectValue(rootType, "this");
			SetResourceOuterNames(codeWriter, dictionary, style, context, nodeIds, existingNamedFields,
				rootType, compilation, xmlnsCache, typeCache);
			Dictionary<ElementNode, string>? replacementIds = null;
			ElementNode CreateReplacement(bool includeBase)
			{
				var clone = (ElementNode)style.Clone();
				if (isImplicitStyle && nodeIds is not null)
					replacementIds = NodeIdHelper.TransferIds(clone, nodeIds, style);
				if (!includeBase)
				{
					// Existing styles retain their base without resolving its resources again.
					foreach (var name in clone.Properties.Keys.Where(name => name.LocalName == "BasedOn").ToArray())
						clone.Properties.Remove(name);
				}
				clone.Accept(new XamlNodeVisitor((node, parentNode) => node.Parent = parentNode), dictionary);
				clone.Accept(new ExpandMarkupsVisitor(context), null);
				clone.Accept(new PruneIgnoredNodesVisitor(), null);
				clone.Accept(new SimplifyTypeExtensionVisitor(), null);
				if (!string.IsNullOrEmpty(context.ProjectItem.TargetFramework))
					clone.Accept(new SimplifyOnPlatformVisitor(context.ProjectItem.TargetFramework), null);
				clone.Accept(new InferOnIdiomTypeArgumentsVisitor(context), null);
				return clone;
			}

			var replacement = CreateReplacement(includeBase: true);
			replacementNodes.Add((style, replacement, isImplicitStyle));
			if (!replacementUsesStaticResource)
				replacementUsesStaticResource = ContainsStaticResourceReference(replacement, markup =>
					ExpandMarkupForUC(markup, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext,
						projectItem, context.ReportDiagnostic));
			if (oldTargetType is not null)
			{
				var newTargetType = SetPropertyHelpers.GetStyleTargetType(replacement, context, reportDiagnostics: false);
				if (!SymbolEqualityComparer.Default.Equals(oldTargetType, newTargetType))
				{
					retargetedStyles.Add((nodeDiff.OldNode!, style, oldTargetType, newTargetType));
					oldImplicitStyleKeys.Add($"typeof({oldTargetType.ToFQDisplayString()}).FullName!");
				}
			}
			if (replacement.IsLazyResource(dictionary, context))
			{
				var preserveLegacyKey = !changesTargetType && isImplicitStyle
					&& GetDeferredLegacyKeyType(style, replacement, context, isAddition: false) is not null;
				// Don't run a deferred TargetType extension merely to discover the live key.
				// Its inferred key may not match the key of a hot-added factory.
				if (!changesTargetType && isImplicitStyle && !preserveLegacyKey
					&& SetPropertyHelpers.GetStyleTargetType(replacement, context, reportDiagnostics: false) is null
					&& SetPropertyHelpers.GetLegacyLazyStyleTargetType(replacement, context) is not null)
					return null;
				if (isImplicitStyle)
					context.NodeIds = replacementIds;
				var styleId = nodeIds?.TryGetValue(style, out var id) == true
					? id : $"{style.LineNumber}_{style.LinePosition}";
				// Trimming-enabled hot additions use the runtime key, not the cold factory's hint.
				var requireColdRegistration = preserveLegacyKey && context.ProjectItem.TrimmableStyles;
				if (requireColdRegistration)
				{
					if (nodeIds?.ContainsKey(style) != true)
						return null;
					codeWriter.WriteLine($"if (global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.GetComponent(this, \"{SetPropertyHelpers.GetLegacyStyleRegistrationId(styleId)}\") != null)");
				}
				using var coldRegistrationGuard = requireColdRegistration ? PrePost.NewBlock(codeWriter) : PrePost.NoBlock();
				string? liveFactory = null;
				if (!isImplicitStyle && style.Properties.Keys.Any(name => name.LocalName == "BasedOn"))
				{
					liveFactory = $"CreateLiveStyle_{styleId}";
					SetPropertyHelpers.AddLazyResourceToResourceDictionary(codeWriter,
						context.Variables[dictionary], CreateReplacement(includeBase: false), context,
						replacementFactoryName: liveFactory, emitReplacement: false);
				}
				SetPropertyHelpers.AddLazyResourceToResourceDictionary(codeWriter,
					context.Variables[dictionary], replacement, context, replacementFactoryName: $"CreateStyle_{styleId}",
					updateLiveStyle: !isImplicitStyle, liveStyleFactoryName: liveFactory, preserveLegacyKey: preserveLegacyKey);
			}
			else
			{
				if (!isImplicitStyle)
					replacement = CreateReplacement(includeBase: false);
				if (isImplicitStyle)
					context.NodeIds = replacementIds;
				replacement.Accept(new CreateValuesVisitor(context), null);
				replacement.Accept(new SetNamescopesAndRegisterNamesVisitor(context), null);
				replacement.Accept(new SetResourcesVisitor(context), null);
				replacement.Accept(new SetPropertiesVisitor(context, stopOnResourceDictionary: true), null);
				var styleVariable = context.Variables[replacement].ValueAccessor;
				if (isImplicitStyle)
				{
					// The dictionary entry and the references used by later patches must agree.
					EmitEagerResourceRegistrations(codeWriter, dictionary, context, replacementIds,
						rootType, existingNamedFields, compilation, xmlnsCache, typeCache);
					codeWriter.WriteLine($"this[{styleVariable}.TargetType.FullName!] = {styleVariable};");
				}
				else if (key is null)
				{
					codeWriter.WriteLine($"if (!global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.TryUpdateClassStyle(this, \"{EscapeString(classStyleId!)}\", {styleVariable}))");
					codeWriter.Indent++;
					codeWriter.WriteLine($"throw new global::System.InvalidOperationException(\"Unable to update class style {EscapeString(classStyleId!)}.\");");
					codeWriter.Indent--;
				}
				else
				{
					var keyExpression = $"\"{EscapeString(key)}\"";
					codeWriter.WriteLine($"if (!global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.TryUpdateStyle(this, {keyExpression}, {styleVariable}))");
					using (PrePost.NewBlock(codeWriter))
					{
						if (style.Properties.Keys.Any(name => name.LocalName == "BasedOn"))
						{
							var fallback = CreateReplacement(includeBase: true);
							fallback.Accept(new CreateValuesVisitor(context), null);
							fallback.Accept(new SetNamescopesAndRegisterNamesVisitor(context), null);
							fallback.Accept(new SetResourcesVisitor(context), null);
							fallback.Accept(new SetPropertiesVisitor(context, stopOnResourceDictionary: true), null);
							styleVariable = context.Variables[fallback].ValueAccessor;
						}
						codeWriter.WriteLine($"this[{keyExpression}] = {styleVariable};");
					}
				}
			}
			foreach (var localMethod in context.LocalMethods)
				codeWriter.WriteLine(localMethod);
		}
		return true;
	}

	static bool CanEmitResourceAddition(ElementNode resource) =>
		resource.Properties.TryGetValue(XmlName.xKey, out var key) && key is ValueNode { Value: string }
		|| resource.XmlType.Name == "Style"
			&& !resource.Properties.ContainsKey(XmlName.xKey)
			&& !resource.Properties.ContainsKey(new XmlName("", "Class"));

	static bool EmitResourceAdditions(
		IndentedTextWriter codeWriter,
		IEnumerable<ElementNode> resources,
		string target,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem,
		IReadOnlyDictionary<ElementNode, string>? nodeIds,
		Dictionary<string, XmlType>? existingNamedFields,
		bool trackResourceKeys = false)
	{
		var additions = resources.ToList();
		if (additions.Count == 0)
			return true;
		using (PrePost.NewBlock(codeWriter))
		{
			codeWriter.WriteLine("var __resourceInitializers = new global::System.Collections.Generic.List<global::System.Action>();");
			if (trackResourceKeys)
				codeWriter.WriteLine("var __resourceKeys = new global::System.Collections.Generic.List<string>(global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.GetResourceKeys(this));");
			foreach (var resource in additions)
				if (!EmitResourceAddition(codeWriter, resource, target, compilation, xmlnsCache, typeCache, rootType,
					sourceProductionContext, projectItem, nodeIds, existingNamedFields, trackResourceKeys, additions))
					return false;
			codeWriter.WriteLine("foreach (var __initializeResource in __resourceInitializers)");
			codeWriter.Indent++;
			codeWriter.WriteLine("__initializeResource();");
			codeWriter.Indent--;
			if (trackResourceKeys)
				codeWriter.WriteLine("global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.RegisterResourceKeys(this, __resourceKeys.ToArray());");
		}
		return true;
	}

	static bool EmitResourceAddition(
		IndentedTextWriter codeWriter,
		ElementNode resource,
		string target,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem,
		IReadOnlyDictionary<ElementNode, string>? nodeIds,
		Dictionary<string, XmlType>? existingNamedFields,
		bool trackResourceKeys,
		IReadOnlyList<ElementNode> additions)
	{
		var key = resource.Properties.TryGetValue(XmlName.xKey, out var keyNode) && keyNode is ValueNode { Value: string resourceKey }
			? $"\"{EscapeString(resourceKey)}\"" : null;
		if (key != null)
			codeWriter.WriteLine($"if (!{target}.ContainsKey({key}))");
		using (PrePost.NewBlock(codeWriter))
		{
			var context = CreateConversionContext(compilation, sourceProductionContext, xmlnsCache, typeCache, rootType, projectItem, codeWriter);
			context.UseLocalResourceFactories = true;
			var dictionary = new ElementNode(new XmlType(XamlParser.MauiUri, "ResourceDictionary", null),
				XamlParser.MauiUri, resource.NamespaceResolver)
			{ Parent = CloneResourceAncestors(resource.Parent, context) };
			context.Variables[dictionary] = new DirectValue(
				compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.ResourceDictionary")!, target);
			SetResourceOuterNames(codeWriter, dictionary, resource, context, nodeIds, existingNamedFields,
				rootType, compilation, xmlnsCache, typeCache);
			var node = (ElementNode)resource.Clone();
			var originalElements = new List<ElementNode>();
			resource.Accept(new XamlNodeVisitor((child, _) =>
			{
				if (child is ElementNode element)
					originalElements.Add(element);
			}), resource.Parent);
			var clonedIds = new Dictionary<ElementNode, string>();
			var elementIndex = 0;
			node.Accept(new XamlNodeVisitor((child, _) =>
			{
				if (child is ElementNode element && nodeIds?.TryGetValue(originalElements[elementIndex++], out var id) == true)
					clonedIds[element] = id;
			}), dictionary);
			context.NodeIds = clonedIds;
			dictionary.CollectionItems.Add(node);
			node.Accept(new XamlNodeVisitor((child, parent) =>
			{
				child.Parent = parent;
				child.IgnorablePrefixes = child.IgnorablePrefixes?.ToList();
			}), dictionary);
			node.Accept(new ExpandMarkupsVisitor(context), dictionary);
			node.Accept(new PruneIgnoredNodesVisitor(false), dictionary);
			node.Accept(new SimplifyTypeExtensionVisitor(), dictionary);
			if (!string.IsNullOrEmpty(context.ProjectItem.TargetFramework))
				node.Accept(new SimplifyOnPlatformVisitor(context.ProjectItem.TargetFramework), dictionary);
			node = (ElementNode)dictionary.CollectionItems[0];
			var targetType = key == null ? SetPropertyHelpers.GetStyleTargetTypeExpression(node, context) : null;
			var legacyTarget = key is null && targetType is null && node.IsStyle(context)
				? GetDeferredLegacyKeyType(resource, node, context, isAddition: true)
				: null;
			var isLazy = node.IsLazyResource(dictionary, context, preserveLegacyKey: legacyTarget is not null);
			if (!isLazy)
				legacyTarget = null;
			// A runtime target can depend on a sibling addition, or vice versa.
			if (additions.Count > 1 && key is null && targetType is null && node.IsStyle(context)
				&& (legacyTarget is null || legacyTarget.IsGenericType
					|| !CanDeferLegacyStyleInBatch(node, resource, additions, legacyTarget.GetMetadataFullName())))
				return false;
			if (legacyTarget is not null)
				targetType = $"typeof({legacyTarget.ToFQDisplayString()})";
			if (targetType != null)
				codeWriter.WriteLine($"if (!{target}.ContainsKey({targetType}.FullName))");
			using var implicitStyleGuard = targetType != null ? PrePost.NewBlock(codeWriter) : PrePost.NoBlock();
			if (isLazy)
			{
				SetPropertyHelpers.AddLazyResourceToResourceDictionary(codeWriter, context.Variables[dictionary], node, context,
					useLocalFactory: true, guardRuntimeKey: true, preserveLegacyKey: legacyTarget is not null);
				if (trackResourceKeys && key != null)
					codeWriter.WriteLine($"__resourceKeys.Add({key});");
			}
			else
			{
				string? runtimeTarget = null;
				if (key == null && targetType == null && node.IsStyle(context))
				{
					runtimeTarget = SetPropertyHelpers.EmitRuntimeStyleTarget(codeWriter, node, context);
					if (runtimeTarget is null)
						return true;
					codeWriter.WriteLine($"if (!{target}.ContainsKey({runtimeTarget}.FullName!))");
					node.Properties.Remove(new XmlName("", "TargetType"));
				}
				using var runtimeKeyGuard = runtimeTarget != null ? PrePost.NewBlock(codeWriter) : PrePost.NoBlock();
				node.Accept(new CreateValuesVisitor(context, node, runtimeTarget), null);
				node.Accept(new SetNamescopesAndRegisterNamesVisitor(context), dictionary);
				EmitEagerResourceRegistrations(codeWriter, dictionary, context, clonedIds,
					rootType, existingNamedFields, compilation, xmlnsCache, typeCache);
				// Resolve reference-dependent properties only after all eager additions have live names.
				codeWriter.WriteLine("void __InitializeResource()");
				using (PrePost.NewBlock(codeWriter))
				{
					node.Accept(new SetResourcesVisitor(context), null);
					node.Accept(new SetPropertiesVisitor(context, true), null);
					var value = context.Variables[node].ValueAccessor;
					codeWriter.WriteLine(key != null ? $"{target}.Add({key}, {value});" : $"{target}.Add({value});");
					if (trackResourceKeys && key != null)
						codeWriter.WriteLine($"__resourceKeys.Add({key});");
				}
				codeWriter.WriteLine("__resourceInitializers.Add(new global::System.Action(__InitializeResource));");
			}
			foreach (var localMethod in context.LocalMethods)
				codeWriter.WriteLine(localMethod);
		}
		return true;
	}

	static INamedTypeSymbol? GetDeferredLegacyKeyType(ElementNode original, ElementNode expanded, SourceGenContext context, bool isAddition)
	{
		var targetName = new XmlName("", "TargetType");
		if ((isAddition && context.ProjectItem.TrimmableStyles)
			|| !original.Properties.TryGetValue(targetName, out var originalTarget)
			|| !expanded.Properties.TryGetValue(targetName, out var expandedTarget))
			return null;

		return originalTarget is ElementNode
			|| (originalTarget is MarkupNode
				&& expandedTarget is ElementNode { Properties.Count: 0, CollectionItems.Count: 1 } extension
				&& extension.CollectionItems[0] is ValueNode { Value: string })
			? SetPropertyHelpers.GetLegacyLazyStyleTargetType(expanded, context)
			: null;
	}

	// Defer the extension until lookup, after independent keyed siblings have been registered.
	// The siblings cannot look up the style themselves or occupy its registration key.
	static bool CanDeferLegacyStyleInBatch(ElementNode style, ElementNode resource, IReadOnlyList<ElementNode> additions, string styleKey)
		=> style.Properties.TryGetValue(new XmlName("", "TargetType"), out var target)
			&& target is ElementNode extension
			&& ((extension.CollectionItems.Count == 0
					&& extension.Properties.All(pair => pair.Key.LocalName == "TypeName" && pair.Value is ValueNode))
				|| (extension.Properties.Count == 0 && extension.CollectionItems.Count == 1
					&& extension.CollectionItems[0] is ValueNode { Value: string }))
			&& style.Properties.All(pair => pair.Value == target || pair.Key == XmlName.xShared)
			&& style.CollectionItems.All(child => child is ElementNode { XmlType: { NamespaceUri: XamlParser.MauiUri, Name: "Setter" } } setter
				&& setter.CollectionItems.Count == 0 && setter.Properties.Values.All(value => value is ValueNode))
			&& additions.All(other => other == resource
				|| (other.Properties.TryGetValue(XmlName.xKey, out var key) && key is ValueNode { Value: string siblingKey }
					&& siblingKey != styleKey
					&& (CreateValuesVisitor.IsXaml2009LanguagePrimitive(other)
						|| other.XmlType.NamespaceUri == XamlParser.X2006Uri && other.XmlType.Name == "String"
						|| other.XmlType is { NamespaceUri: XamlParser.MauiUri, Name: "Style" }
						|| other.XmlType is { NamespaceUri: XamlParser.MauiUri, Name: "SolidColorBrush" })
					&& other.Properties.Values.All(value => value is ValueNode)
					&& other.CollectionItems.All(value => value is ValueNode)));

	static void SetResourceOuterNames(
		IndentedTextWriter codeWriter,
		ElementNode dictionary,
		ElementNode resource,
		SourceGenContext context,
		IReadOnlyDictionary<ElementNode, string>? nodeIds,
		Dictionary<string, XmlType>? existingNamedFields,
		INamedTypeSymbol rootType,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache)
	{
		var outerNames = new Dictionary<string, ILocalValue>(StringComparer.Ordinal);
		if (nodeIds != null)
		{
			var enclosingScope = GetEnclosingResourceNameScope(resource.Parent);
			foreach (var pair in nodeIds)
			{
				if (GetEnclosingResourceNameScope(pair.Key) != enclosingScope
					|| IsResourceDescendant(pair.Key, resource)
					|| !pair.Key.Properties.TryGetValue(XmlName.xName, out var nameNode)
					|| nameNode is not ValueNode { Value: string name }
					|| !pair.Key.XmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var namedType)
					|| namedType == null)
					continue;
				var accessor = $"global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.GetComponent(this, \"{EscapeString(pair.Value)}\")";
				if (InheritsFrom(rootType, "global::Microsoft.Maui.Controls.BindableObject"))
					accessor = $"global::Microsoft.Maui.Controls.Internals.NameScope.GetNameScope(this)?.FindByName(\"{EscapeString(name)}\") ?? {accessor}";
				else if (existingNamedFields?.TryGetValue(name, out var fieldXmlType) == true
					&& fieldXmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var fieldType)
					&& fieldType != null && IsAssignableTo(namedType, fieldType, compilation))
					accessor = $"this.{GeneratorHelpers.EscapeIdentifier(name)}";
				outerNames[name] = pair.Value.Length == 0 ? new DirectValue(rootType, "this")
					: new DirectValue(namedType, $"(({namedType.ToFQDisplayString()})({accessor})!)");
			}
		}
		context.Scopes[dictionary] = (SetNamescopesAndRegisterNamesVisitor.CreateNamescope(codeWriter, context), outerNames);
	}

	static void EmitEagerResourceRegistrations(
		IndentedTextWriter codeWriter,
		ElementNode dictionary,
		SourceGenContext context,
		IReadOnlyDictionary<ElementNode, string>? nodeIds,
		INamedTypeSymbol rootType,
		Dictionary<string, XmlType>? existingNamedFields,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache)
	{
		foreach (var entry in context.Variables)
		{
			if (entry.Key is not ElementNode element || element == dictionary || string.IsNullOrEmpty(entry.Value.ValueAccessor))
				continue;
			if (nodeIds?.TryGetValue(element, out var id) == true && id.Length != 0)
			{
				codeWriter.WriteLine($"if ((object?){entry.Value.ValueAccessor} is not null)");
				codeWriter.Indent++;
				codeWriter.WriteLine($"global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.Register(this, \"{EscapeString(id)}\", {entry.Value.ValueAccessor});");
				codeWriter.Indent--;
			}
			if (element.Properties.ContainsKey(XmlName.xName)
				&& GetEnclosingResourceNameScope(element) == GetEnclosingResourceNameScope(dictionary)
				&& entry.Value.Type is INamedTypeSymbol namedType)
				EmitNewElementNameScope(codeWriter, element, entry.Value.ValueAccessor, namedType,
					rootType, existingNamedFields, compilation, xmlnsCache, typeCache);
		}
	}

	static bool IsResourceDescendant(INode node, INode resource)
	{
		for (INode? current = node; current != null; current = current.Parent)
			if (current == resource)
				return true;
		return false;
	}

	static INode? CloneResourceAncestors(INode? node, SourceGenContext context)
	{
		if (node == null)
			return null;
		var parent = CloneResourceAncestors(node.Parent, context);
		if (node is ListNode list)
			return new ListNode([], list.NamespaceResolver)
			{
				Parent = parent,
				XmlName = list.XmlName,
				IgnorablePrefixes = list.IgnorablePrefixes?.ToList()
			};
		if (node is not ElementNode element)
			return parent;
		var clone = new ElementNode(element.XmlType, element.NamespaceURI, element.NamespaceResolver)
		{
			Parent = parent,
			IgnorablePrefixes = element.IgnorablePrefixes?.ToList()
		};
		var ignorableName = new XmlName(XamlParser.McUri, "Ignorable");
		if (element.Properties.TryGetValue(ignorableName, out var ignorable))
			clone.Properties[ignorableName] = ignorable.Clone();
		if (element.Properties.TryGetValue(XmlName.xDataType, out var dataType))
		{
			clone.Properties[XmlName.xDataType] = dataType.Clone();
			clone.Accept(new XamlNodeVisitor((child, owner) => child.Parent = owner), parent);
			clone.Accept(new ExpandMarkupsVisitor(context), parent);
			clone.Accept(new SimplifyTypeExtensionVisitor(), parent);
		}
		clone.Accept(new PruneIgnoredNodesVisitor(false), parent ?? clone);
		if (parent is ElementNode parentElement && node.TryGetPropertyName(node.Parent, out var propertyName))
			parentElement.Properties[propertyName] = clone;
		return clone;
	}

	static INode? GetEnclosingResourceNameScope(INode? node)
	{
		for (; node != null; node = node.Parent)
			if (node is RootNode || node is ElementNode element
				&& (SetNamescopesAndRegisterNamesVisitor.IsDataTemplate(element, element.Parent)
					|| SetNamescopesAndRegisterNamesVisitor.IsStyle(element, element.Parent)
					|| SetNamescopesAndRegisterNamesVisitor.IsVisualStateGroupList(element)))
				return node;
		return null;
	}

	static HashSet<(INode Scope, string Name)> CollectLocalResourceNames(ElementNode tree, INode? enclosingScope)
	{
		var localNames = new HashSet<(INode Scope, string Name)>();
		tree.Accept(new XamlNodeVisitor((node, _) =>
		{
			if (node is not ElementNode named
				|| !named.Properties.TryGetValue(XmlName.xName, out var nameNode)
				|| nameNode is not ValueNode { Value: string name }
				|| GetEnclosingResourceNameScope(named) is not ElementNode scope || scope == enclosingScope)
				return;

			// Names in unresolved conditional markup do not prove shadowing.
			for (INode? candidate = named; candidate is not null; candidate = candidate.Parent)
			{
				if (candidate is ElementNode { XmlType: { NamespaceUri: XamlParser.MauiUri,
					Name: "OnPlatform" or "OnPlatformExtension" or "OnIdiom" or "OnIdiomExtension" } })
					return;
				if (candidate == scope)
					break;
			}
			localNames.Add((scope, name));
		}), tree.Parent);
		return localNames;
	}

	static bool IsResourceNameShadowed(INode? origin, string name, INode? enclosingScope,
		HashSet<(INode Scope, string Name)> localNames)
	{
		// x:Reference falls back through enclosing scopes if the inner scope has no name.
		while (GetEnclosingResourceNameScope(origin) is ElementNode scope && scope != enclosingScope)
		{
			if (localNames.Contains((scope, name)))
				return true;
			origin = scope.Parent;
		}
		return false;
	}

	static bool TryEmitResourceDictionaryItemChange(
		IndentedTextWriter codeWriter,
		NodeDiff nodeDiff,
		string varName,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem)
	{
		if (!InheritsFrom(rootType, "global::Microsoft.Maui.Controls.ResourceDictionary")
			&& rootType.ToFQDisplayString() != "global::Microsoft.Maui.Controls.ResourceDictionary")
		{
			return false;
		}

		var element = nodeDiff.NewNode;
		if (element is null
			|| nodeDiff.PropertyChanges.Count != 1
			|| nodeDiff.PropertyChanges[0].Kind != PropertyDiffKind.Set
			|| nodeDiff.PropertyChanges[0].PropertyName.LocalName != "__MAUI_Content__"
			|| element.CollectionItems.Count != 1
			|| element.CollectionItems[0] is not ValueNode
			|| !element.Properties.TryGetValue(XmlName.xKey, out var keyNode)
			|| keyNode is not ValueNode { Value: string key })
		{
			return false;
		}

		var parent = element.Parent is ListNode list ? list.Parent : element.Parent;
		if (parent is not SGRootNode)
			return false;

		var valueExpression = BuildResourceValueExpression(
			element,
			compilation,
			xmlnsCache,
			typeCache,
			rootType,
			sourceProductionContext,
			projectItem);
		if (valueExpression is null)
			return false;

		codeWriter.WriteLine($"var {varName} = {valueExpression};");
		codeWriter.WriteLine($"this[\"{EscapeString(key)}\"] = {varName};");
		codeWriter.WriteLine($"if ({varName} is not null)");
		codeWriter.Indent++;
		codeWriter.WriteLine($"global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.Register(this, \"{nodeDiff.NodeId}\", {varName});");
		codeWriter.Indent--;
		return true;
	}

	/// <summary>
	/// Builds a C# expression for a resource element value.
	/// For known types (Color, etc.), uses the IC compile-time converter pipeline.
	/// </summary>
	static string? BuildResourceValueExpression(
		ElementNode element,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem)
	{
		// Resolve the element type (e.g., Color, x:String, etc.)
		if (!element.XmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var typeSymbol)
			|| typeSymbol == null)
			return null;

		var fqName = typeSymbol.ToFQDisplayString();

		// For value-typed resources (Color, x:Double, x:String, etc.),
		// the value is typically in the element's CollectionItems as a ValueNode
		if (element.CollectionItems.Count == 1 && element.CollectionItems[0] is ValueNode valueNode)
		{
			var rawValue = valueNode.Value?.ToString() ?? string.Empty;

			// Use the IC converter pipeline via a synthetic property lookup
			var ctx = CreateConversionContext(compilation, sourceProductionContext, xmlnsCache, typeCache, rootType, projectItem);

			try
			{
				var result = valueNode.ConvertTo(typeSymbol, ctx.Writer, ctx, null);
				if (result != null && result != "default" && result != string.Empty)
					return result;
			}
			catch (Exception)
			{
				// Converter threw — fall through. A type converter running at generator time must
				// never crash the build; degrade to the runtime fallback instead. Broad by design.
			}

			// Fallback: TypeDescriptor
			return BuildTypeDescriptorExpression(rawValue, fqName);
		}

		// For custom types (converters, etc.) with no value content,
		// emit a new instance if the type has a parameterless constructor
		if (element.CollectionItems.Count == 0 || element.CollectionItems.All(c => c is not ValueNode))
		{
			var hasParameterlessCtor = typeSymbol.InstanceConstructors.Any(c => c.Parameters.Length == 0 && c.DeclaredAccessibility == Microsoft.CodeAnalysis.Accessibility.Public);
			if (hasParameterlessCtor)
				return $"new {fqName}()";
		}

		return null;
	}

	static bool EmitRootPropertyChange(
		IndentedTextWriter codeWriter,
		PropertyDiff propDiff,
		INamedTypeSymbol rootType,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem,
		IReadOnlyDictionary<ElementNode, string>? nodeIds,
		Dictionary<string, XmlType>? existingNamedFields,
		INode? previousResources,
		ElementNode? ownerNode)
	{
		var propName = propDiff.PropertyName.LocalName;

		if (TryEmitExtensionPropertyChange(codeWriter, propDiff, rootType, "this", element,
			compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem))
			return;

		// "__MAUI_Content__" is synthetic — resolve via the root type's [ContentProperty]. See note in EmitPropertyChange.
		if (propName == "__MAUI_Content__")
		{
			var contentPropName = rootType.GetContentPropertyName(context: null);
			if (string.IsNullOrEmpty(contentPropName))
			{
				codeWriter.WriteLine($"// Type '{rootType.Name}' has no [ContentProperty] — text content change skipped");
				return true;
			}
			propName = contentPropName!;
		}

		// Event handlers: unsubscribe old, subscribe new
		if (TryEmitEventChange(codeWriter, propDiff, rootType, "this.", rootType, compilation, projectItem))
			return true;

		// Attached properties on root element (e.g., Shell.NavBarIsVisible on ContentPage)
		if (propName.Contains('.'))
		{
			if (propDiff.Kind == PropertyDiffKind.Clear)
				EmitAttachedPropertyClear(codeWriter, propDiff, "this", compilation, xmlnsCache, typeCache);
			else
				TryEmitAttachedPropertyChange(codeWriter, propDiff, "this", rootType, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem);
			return true;
		}

		if (propDiff.Kind == PropertyDiffKind.Clear)
		{
			if (TryResolveBindablePropertyFieldFqn(rootType, propName, out var bpFieldFqn, qualifyWithOwnerType: true))
			{
				// Remove any existing binding before clearing (prevents zombie bindings)
				codeWriter.WriteLine($"(this as global::Microsoft.Maui.Controls.BindableObject)?.RemoveBinding({bpFieldFqn});");
				codeWriter.WriteLine($"(this as global::Microsoft.Maui.Controls.BindableObject)?.ClearValue({bpFieldFqn});");
				return true;
			}
			codeWriter.WriteLine($"// Property '{propName}' cleared on root — skipped (no BP found)");
			return true;
		}

		if (propDiff.NewNode != null)
		{
			if (propName == "Resources")
				return EmitResourceDictionaryChange(codeWriter, propDiff.NewNode, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem, nodeIds, existingNamedFields, previousResources);

			if (TryEmitMarkupNodeChange(codeWriter, propDiff, rootType, "this", isRoot: true, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem))
				return true;
			if (TryEmitExistingElementComplexProperty(codeWriter, ownerNode, propDiff, rootType, "this", compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem))
				return true;
			codeWriter.WriteLine($"// Complex root property '{propName}' ({propDiff.NewNode.GetType().Name}) — skipped (not yet supported)");
			return true;
		}

		var rawValue = propDiff.NewValue ?? string.Empty;
		var valueExpr = BuildValueExpression(rawValue, rootType, propName, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem, propDiff.SourceValue);

		if (valueExpr == null)
		{
			codeWriter.WriteLine($"// Cannot encode root '{propName}' = \"{EscapeString(rawValue)}\" inline — skipped");
			return true;
		}

		// Remove any existing binding before setting a static value
		EmitRemoveBindingIfNeeded(codeWriter, "this", rootType, propName);
		codeWriter.WriteLine($"this.{propName} = {valueExpr};");
		return true;
	}

	/// <returns><see langword="false"/> when the change can't be applied to the live object.</returns>
	static bool EmitPropertyChange(
		IndentedTextWriter codeWriter,
		string castPrefix,
		PropertyDiff propDiff,
		INamedTypeSymbol? nodeType,
		string varName,
		IReadOnlyDictionary<string, XmlType>? existingNamedFields,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem,
		ElementNode? ownerNode,
		bool isTemplateNode)
	{
		var propName = propDiff.PropertyName.LocalName;

		if (nodeType != null && TryEmitExtensionPropertyChange(codeWriter, propDiff, nodeType, varName, element,
			compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem))
			return;

		// "__MAUI_Content__" is a synthetic property name produced by the diff when the parent's
		// direct text content (e.g. <Label>Hello</Label>) changes. Resolve it to the type's
		// [ContentProperty] target before any other handling — otherwise we'd emit an assignment
		// to a non-existent member. The name is deliberately unlikely to collide with a real property.
		if (propName == "__MAUI_Content__" && nodeType != null)
		{
			var contentPropName = nodeType.GetContentPropertyName(context: null);
			if (string.IsNullOrEmpty(contentPropName))
			{
				codeWriter.WriteLine($"// Type '{nodeType.Name}' has no [ContentProperty] — text content change skipped");
				return true;
			}
			propName = contentPropName!;
		}

		// Event handlers: unsubscribe old, subscribe new
		if (TryEmitEventChange(codeWriter, propDiff, nodeType, castPrefix, rootType, compilation, projectItem))
			return true;

		if (propDiff.Kind == PropertyDiffKind.Clear)
		{
			if (propName.Contains('.'))
			{
				// Attached property clear: "Grid.Row" → Grid.RowProperty
				EmitAttachedPropertyClear(codeWriter, propDiff, varName, compilation, xmlnsCache, typeCache);
				return true;
			}
			// Use ClearValue via the BindableObject API when we know the bindable property field
			if (nodeType != null && TryResolveBindablePropertyFieldFqn(nodeType, propName, out var bpFieldFqn, qualifyWithOwnerType: true))
			{
				// Remove any existing binding before clearing (prevents zombie bindings)
				codeWriter.WriteLine($"({varName} as global::Microsoft.Maui.Controls.BindableObject)?.RemoveBinding({bpFieldFqn});");
				codeWriter.WriteLine($"({varName} as global::Microsoft.Maui.Controls.BindableObject)?.ClearValue({bpFieldFqn});");
				return true;
			}
			codeWriter.WriteLine($"// Property '{propName}' cleared — skipped (no BP found)");
			return true;
		}

		// Kind == Set
		// Attached property detection: "Grid.Row" → DeclaringType.RowProperty
		// Must be checked before generic MarkupNode handling, because the IC pipeline
		// needs the declaring type (Grid) to resolve the BP field for SetBinding.
		if (propName.Contains('.'))
		{
			TryEmitAttachedPropertyChange(codeWriter, propDiff, varName, nodeType, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem);
			return true;
		}

		var property = nodeType is null ? null : FindProperty(nodeType, propName, compilation, rootType);
		var canAssign = property is null || (property.SetMethod is { IsInitOnly: false } setter
			&& compilation.IsSymbolAccessibleWithin(setter, rootType, throughType: nodeType));
		if (propDiff.NewNode != null)
		{
			// The markup pipeline can also write a bindable property or add to a getter-only collection.
			if (nodeType != null && !canAssign
				&& !TryResolveBindablePropertyFieldFqn(nodeType, propName, out _, qualifyWithOwnerType: true))
			{
				if (propDiff.NewNode is not MarkupNode)
					return false;

				var context = CreateConversionContext(compilation, sourceProductionContext, xmlnsCache, typeCache, rootType, projectItem);
				if (!SetPropertyHelpers.CanGet(nodeType, propName, context, out var collectionType, out _)
					|| collectionType is null
					|| !collectionType.CanAdd(context)
					|| SetPropertyHelpers.GetCollectionAdder(collectionType, context) is not { IsStatic: false } adder
					|| !compilation.IsSymbolAccessibleWithin(adder, rootType, throughType: adder.ReceiverType))
					return false;
			}
			if (nodeType != null && TryEmitMarkupNodeChange(codeWriter, propDiff, nodeType, varName, isRoot: false, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem))
				return true;
			// The reconstruction context does not register newly created template components.
			if (!isTemplateNode && nodeType != null && TryEmitExistingElementComplexProperty(codeWriter, ownerNode, propDiff, nodeType, $"(({nodeType.ToFQDisplayString()}){varName}!)", compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem))
				return true;
			codeWriter.WriteLine($"// Complex property '{propName}' ({propDiff.NewNode.GetType().Name}) — skipped (not yet supported)");
			return true;
		}

		if (!canAssign)
			return false;

		var rawValue = propDiff.NewValue ?? string.Empty;
		var valueExpr = property is null ? null : BuildValueExpression(rawValue, property, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem);

		if (valueExpr == null)
		{
			// Cannot encode value inline — skip this property
			codeWriter.WriteLine($"// Cannot encode '{propName}' = \"{EscapeString(rawValue)}\" inline — skipped");
			return true;
		}

		// Remove any existing binding before setting a static value
		EmitRemoveBindingIfNeeded(codeWriter, varName, nodeType, propName);
		codeWriter.WriteLine($"{castPrefix}{propName} = {valueExpr};");
		return true;
	}

	static bool TryEmitExtensionPropertyChange(
		IndentedTextWriter codeWriter,
		PropertyDiff propDiff,
		INamedTypeSymbol nodeType,
		string targetAccessor,
		ElementNode? element,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem)
	{
		if (element == null || (propDiff.Kind == PropertyDiffKind.Set && propDiff.NewNode != null))
			return false;

		var context = CreateConversionContext(compilation, sourceProductionContext, xmlnsCache, typeCache, rootType, projectItem, codeWriter);
		var valueNode = CreateConversionValueNode(propDiff.NewValue ?? string.Empty, propDiff.SourceValue, element);
		var accessors = SetPropertyHelpers.FindExtensionPropertyAccessors(nodeType, propDiff.PropertyName, valueNode, context);
		if (accessors == null)
			return false;

		var propertyType = accessors.PropertyType.TypeKind == TypeKind.Dynamic ? "global::System.Object" : accessors.PropertyType.ToFQDisplayString();
		var receiver = $"(({accessors.ReceiverType.ToFQDisplayString()}){targetAccessor}!)";
		var value = propDiff.Kind == PropertyDiffKind.Clear
			? $"default({propertyType})"
			: valueNode.ConvertTo(accessors.Property, codeWriter, context, new DirectValue(nodeType, receiver));
		var setter = accessors.Setter;
		codeWriter.WriteLine($"{setter.ContainingType.ToFQDisplayString()}.{setter.Name}({receiver}, ({propertyType})({value}));");
		return true;
	}

	/// <summary>
	/// Emits code to clear an attached property (e.g., <c>Grid.Row</c> removed from XAML).
	/// Resolves the declaring type (Grid) rather than the element type (Button).
	/// </summary>
	static void EmitAttachedPropertyClear(
		IndentedTextWriter codeWriter,
		PropertyDiff propDiff,
		string varName,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache)
	{
		var propName = propDiff.PropertyName.LocalName;
		var dotIdx = propName.IndexOf('.');
		if (dotIdx <= 0 || dotIdx >= propName.Length - 1)
		{
			codeWriter.WriteLine($"// Invalid attached property format '{propName}' — skipped");
			return;
		}
		var declaringTypeName = propName.Substring(0, dotIdx);
		var attachedPropName = propName.Substring(dotIdx + 1);

		// Resolve the declaring type (e.g., "Grid" → Microsoft.Maui.Controls.Grid)
		var declaringXmlType = new XmlType(propDiff.PropertyName.NamespaceURI, declaringTypeName, null);
		if (!declaringXmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var declaringType)
			|| declaringType == null)
		{
			declaringXmlType = new XmlType("http://schemas.microsoft.com/dotnet/2021/maui", declaringTypeName, null);
			if (!declaringXmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out declaringType)
				|| declaringType == null)
			{
				codeWriter.WriteLine($"// Cannot resolve attached property declaring type '{declaringTypeName}' for clear — skipped");
				return;
			}
		}

		var bpFieldName = $"{attachedPropName}Property";
		var bpField = FindStaticField(declaringType, bpFieldName);
		if (bpField == null)
		{
			codeWriter.WriteLine($"// Cannot find '{declaringType.Name}.{bpFieldName}' for clear — skipped");
			return;
		}

		var fqDeclaring = declaringType.ToFQDisplayString();
		codeWriter.WriteLine($"({varName} as global::Microsoft.Maui.Controls.BindableObject)?.RemoveBinding({fqDeclaring}.{bpFieldName});");
		codeWriter.WriteLine($"({varName} as global::Microsoft.Maui.Controls.BindableObject)?.ClearValue({fqDeclaring}.{bpFieldName});");
	}

	/// <summary>
	/// Emits code for an attached property change like <c>Grid.Row="1"</c>.
	/// Resolves the declaring type, finds the BindableProperty field, and emits
	/// <c>((BindableObject)element).SetValue(Grid.RowProperty, value)</c>.
	/// </summary>
	static void TryEmitAttachedPropertyChange(
		IndentedTextWriter codeWriter,
		PropertyDiff propDiff,
		string varName,
		INamedTypeSymbol? elementType,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem)
	{
		var propName = propDiff.PropertyName.LocalName;
		var dotIdx = propName.IndexOf('.');
		if (dotIdx <= 0 || dotIdx >= propName.Length - 1)
		{
			codeWriter.WriteLine($"// Invalid attached property format '{propName}' — skipped");
			return;
		}
		var declaringTypeName = propName.Substring(0, dotIdx);
		var attachedPropName = propName.Substring(dotIdx + 1);

		// Resolve the declaring type (e.g., "Grid" → Microsoft.Maui.Controls.Grid)
		var declaringXmlType = new XmlType(propDiff.PropertyName.NamespaceURI, declaringTypeName, null);
		if (!declaringXmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var declaringType)
			|| declaringType == null)
		{
			// Try the default MAUI namespace
			declaringXmlType = new XmlType("http://schemas.microsoft.com/dotnet/2021/maui", declaringTypeName, null);
			if (!declaringXmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out declaringType)
				|| declaringType == null)
			{
				codeWriter.WriteLine($"// Cannot resolve attached property declaring type '{declaringTypeName}' — skipped");
				return;
			}
		}

		var bpFieldName = $"{attachedPropName}Property";
		var bpField = FindStaticField(declaringType, bpFieldName);
		if (bpField == null)
		{
			codeWriter.WriteLine($"// Cannot find '{declaringType.Name}.{bpFieldName}' — skipped");
			return;
		}

		// Handle markup extension values (e.g., Grid.Row="{Binding RowIndex}")
		// Use the element type (not declaring type) so IC pipeline resolves the attached BP via dotted XmlName
		if (propDiff.NewNode != null)
		{
			var markupOwner = elementType ?? declaringType;
			if (TryEmitMarkupNodeChange(codeWriter, propDiff, markupOwner, varName, isRoot: false, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem))
				return;
			codeWriter.WriteLine($"// Complex attached property '{propName}' — skipped");
			return;
		}

		// Simple value — try BuildValueExpression first (works if declaring type has a CLR property)
		var rawValue = propDiff.NewValue ?? string.Empty;
		var valueExpr = BuildValueExpression(rawValue, declaringType, attachedPropName, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem, propDiff.SourceValue);

		if (valueExpr == null)
		{
			// No CLR property — try resolving type from the BP's static getter (e.g., Grid.GetRow)
			valueExpr = BuildAttachedValueExpression(rawValue, declaringType, attachedPropName, bpField, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem, propDiff.SourceValue);
		}

		if (valueExpr == null)
		{
			codeWriter.WriteLine($"// Cannot encode attached '{propName}' = \"{EscapeString(rawValue)}\" — skipped");
			return;
		}

		var fqDeclaring = declaringType.ToFQDisplayString();
		// Remove any existing binding before setting the new value (prevents zombie bindings)
		codeWriter.WriteLine($"({varName} as global::Microsoft.Maui.Controls.BindableObject)?.RemoveBinding({fqDeclaring}.{bpFieldName});");
		codeWriter.WriteLine($"({varName} as global::Microsoft.Maui.Controls.BindableObject)?.SetValue({fqDeclaring}.{bpFieldName}, {valueExpr});");
	}

	/// <summary>
	/// Resolves the value type for an attached BP from its static getter method
	/// (e.g., <c>Grid.GetRow(BindableObject)</c> → returns <c>int</c>).
	/// Then uses IC's ConvertTo pipeline to convert the raw XAML string value.
	/// </summary>
	static string? BuildAttachedValueExpression(
		string rawValue,
		INamedTypeSymbol declaringType,
		string attachedPropName,
		IFieldSymbol bpField,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem,
		ValueNode? sourceValue)
	{
		var getter = ITypeSymbolExtensions.FindAttachedGetter(bpField.ContainingType,
			GetClassMembers(declaringType, $"Get{attachedPropName}"), sourceProductionContext.CancellationToken, publicOnly: false);
		if (getter == null)
			return null;

		var targetType = getter.ReturnType;
		var fqType = targetType.ToFQDisplayString();

		// Try IC's ConvertTo with a synthetic property-like context
		var ctx = CreateConversionContext(compilation, sourceProductionContext, xmlnsCache, typeCache, rootType, projectItem);

		var valueNode = CreateConversionValueNode(rawValue, sourceValue);
		try
		{
			var result = valueNode.ConvertTo(targetType, ctx.Writer, ctx);
			if (result != null && result != "default" && result != string.Empty)
				return result;
		}
		catch (Exception)
		{
			// fall through. A type converter running at generator time must never crash the
			// build; degrade to the runtime fallback instead. Broad by design.
		}

		// Last resort: TypeDescriptor
		return BuildTypeDescriptorExpression(rawValue, fqType);

		static IEnumerable<ISymbol> GetClassMembers(INamedTypeSymbol type, string name)
		{
			for (INamedTypeSymbol? current = type; current != null; current = current.BaseType)
				foreach (var member in current.GetMembers(name))
					yield return member;
		}
	}

	/// <summary>
	/// Attempts to emit code for a MarkupNode property change.
	/// Returns <c>true</c> if code was emitted, <c>false</c> if the node type is unsupported.
	/// </summary>
	static bool TryEmitMarkupNodeChange(
		IndentedTextWriter codeWriter,
		PropertyDiff propDiff,
		INamedTypeSymbol ownerType,
		string targetAccessor,
		bool isRoot,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem)
	{
		if (propDiff.NewNode is not MarkupNode markupNode)
			return false;

		var markupString = markupNode.MarkupString;
		var propName = propDiff.PropertyName.LocalName;
		var expansionContext = CreateConversionContext(
			compilation,
			sourceProductionContext,
			xmlnsCache,
			typeCache,
			rootType,
			projectItem);

		// Use ExpandMarkupsVisitor to convert the MarkupNode, reusing the same
		// classification and parsing logic as InitializeComponent.
		var expandedNode = ExpandMarkupForUC(
			markupNode,
			compilation,
			xmlnsCache,
			typeCache,
			rootType,
			sourceProductionContext,
			projectItem,
			conversionContext: expansionContext);

		if (expandedNode is ValueNode valueNode && valueNode.Value is Expression expandedExpression)
		{
			// C# expression — generate SetBinding with TypedBinding
			return TryEmitExpressionBinding(
				codeWriter,
				expandedExpression,
				propName,
				ownerType,
				targetAccessor,
				isRoot,
				compilation,
				xmlnsCache,
				typeCache,
				rootType,
				markupNode,
				expansionContext);
		}

		if (expandedNode is ElementNode elementNode)
		{
			// Preserve parent chain so the IC pipeline can walk up to find x:DataType, etc.
			elementNode.Parent = markupNode.Parent;

			// Markup extension (Binding, StaticResource, DynamicResource, etc.)
			// Resolve the extension type and call the appropriate KnownMarkups handler
			return TryEmitExpandedMarkupExtension(codeWriter, elementNode, propDiff.PropertyName, ownerType, targetAccessor, isRoot, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem);
		}

		// Fallback: bare string value from escape sequence {}{...}
		if (expandedNode is ValueNode plainValue && plainValue.Value is string sv
			&& TryResolveBindablePropertyFieldFqn(ownerType, propName, out var bpFieldFqn))
		{
			var target = isRoot ? "this" : $"(({ownerType.ToFQDisplayString()}){targetAccessor}!)";
			codeWriter.WriteLine($"{target}.SetValue({bpFieldFqn}, \"{EscapeString(sv)}\");");
			return true;
		}

		return false;
	}

	/// <summary>
	/// Expands a <see cref="MarkupNode"/> using the same logic as <see cref="ExpandMarkupsVisitor"/>,
	/// converting it to a <see cref="ValueNode"/> (for C# expressions) or <see cref="ElementNode"/>
	/// (for markup extensions like Binding, StaticResource, etc.).
	/// </summary>
	static INode? ExpandMarkupForUC(
		MarkupNode markupNode,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem,
		Action<Diagnostic>? diagnosticReporter = null,
		SourceGenContext? conversionContext = null)
	{
		var markupString = markupNode.MarkupString;

		// Build a minimal SourceGenContext for ExpandMarkupsVisitor's parser
		var ctx = conversionContext
			?? CreateConversionContext(
				compilation,
				sourceProductionContext,
				xmlnsCache,
				typeCache,
				rootType,
				projectItem,
				diagnosticReporter: diagnosticReporter);

		// Classification: expression or markup extension?
		bool TryResolveMarkup(string name, out INamedTypeSymbol? type)
		{
			var ns = markupNode.NamespaceResolver.LookupNamespace("") ?? "";
			var xmlTypeExt = new XmlType(ns, name + "Extension", null);
			if (xmlTypeExt.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out type))
				return true;
			var xmlType = new XmlType(ns, name, null);
			return xmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out type);
		}

		var classification = CSharpExpressionHelpers.ClassifyExpression(
			markupString,
			name => TryResolveMarkup(name, out _),
			_ => true, // treat bare identifiers as properties for UC
			name => TryResolveMarkup(name, out var type) && type!.AcceptsPositionalMarkup(compilation));

		// A trailing ", BindBack=Method" clause is not part of the C# expression
		string? bindBack = null;
		if (CSharpExpressionHelpers.TrySplitBindBack(markupString, out var withoutBindBack, out var splitBindBack)
			&& CSharpExpressionHelpers.ClassifyExpression(withoutBindBack, TryResolveMarkup, _ => true).IsExpression)
		{
			classification = CSharpExpressionHelpers.ClassifyExpression(withoutBindBack, TryResolveMarkup, _ => true);
			markupString = withoutBindBack;
			bindBack = splitBindBack;
		}

		if (classification.IsExpression)
		{
			TryResolveXDataType(markupNode, ctx, out var dataTypeSymbol);
			var expressionCode = CSharpExpressionHelpers.GetExpressionCode(markupString);
			expressionCode = CSharpExpressionHelpers.ResolveXmlnsPrefixes(expressionCode, markupNode.NamespaceResolver, compilation, xmlnsCache, typeCache, dataTypeSymbol, rootType);
			expressionCode = CSharpExpressionHelpers.TransformAttachedProperties(expressionCode);
			return new ValueNode(new Expression(expressionCode, bindBack), markupNode.NamespaceResolver, markupNode.LineNumber, markupNode.LinePosition);
		}

		// Escape sequence: {}{...} → plain string
		if (markupString.StartsWith("{}", StringComparison.Ordinal))
			return new ValueNode(markupString.Substring(2), null, markupNode.LineNumber, markupNode.LinePosition);

		// Parse as markup extension using the same parser as ExpandMarkupsVisitor
		var remaining = markupString;
		if (!MarkupExpressionParser.MatchMarkup(out var match, remaining, out var len))
			return null;

		remaining = remaining.Substring(len).TrimStart();

		// Build service provider with same services ExpandMarkupsVisitor uses
		var serviceProvider = new XamlServiceProvider(markupNode, ctx);
		serviceProvider.Add(typeof(IXmlNamespaceResolver), markupNode.NamespaceResolver);
		serviceProvider.Add(typeof(ExpandMarkupsVisitor.SGContextProvider), new ExpandMarkupsVisitor.SGContextProvider(ctx));
		serviceProvider.Add(typeof(IXmlLineInfoProvider), new UCXmlLineInfoProvider(markupNode));

		try
		{
			var parser = new ExpandMarkupsVisitor.MarkupExpansionParser();
			return parser.Parse(match!, ref remaining, serviceProvider);
		}
		catch (Exception)
		{
			// Markup parse failed at generator time — return null so the caller degrades to the
			// runtime fallback rather than crashing the build. Broad by design.
			return null;
		}
	}

	/// <summary>
	/// Emits code for an expanded markup extension <see cref="ElementNode"/> by reusing IC's
	/// full pipeline: CreateValuesVisitor → SetPropertiesVisitor → TryProvideValue → SetPropertyValue.
	/// Handles all known markup extensions (DynamicResource, StaticResource, Binding, AppThemeBinding,
	/// x:Reference, x:Static, etc.) and falls back to runtime ProvideValue() for unknown extensions.
	/// </summary>
	static bool TryEmitExpandedMarkupExtension(
		IndentedTextWriter codeWriter,
		ElementNode elementNode,
		XmlName propertyXmlName,
		INamedTypeSymbol ownerType,
		string targetAccessor,
		bool isRoot,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem)
	{
		// Build a SourceGenContext with a capture writer
		var captureStringWriter = new StringWriter(CultureInfo.InvariantCulture);
		var captureWriter = new IndentedTextWriter(captureStringWriter, "\t") { NewLine = NewLine };
		var ctx = CreateConversionContext(compilation, sourceProductionContext, xmlnsCache, typeCache, rootType, projectItem, captureWriter);
		// The runtime StaticResource and x:Reference patches below assign to the extension instance.
		ctx.InlineBindingExtensions = false;
		var referenceLookups = new List<(string VariableName, string ElementAccessor, string Name)>();

		// Create a synthetic parent variable so SetPropertyValue can emit "parent.SetValue(...)"
		var parentAccessor = isRoot ? "this" : $"(({ownerType.ToFQDisplayString()}){targetAccessor}!)";
		var syntheticParent = new ElementNode(new XmlType("", "SyntheticParent", null), "", null, -1, -1);
		ctx.Variables[syntheticParent] = new DirectValue(ownerType, parentAccessor);

		try
		{
			// Step 1: CreateValue — resolves type, handles early extensions (DynamicResource, x:Static, etc.)
			CreateValuesVisitor.CreateValue(elementNode, captureWriter, ctx.Variables, compilation, xmlnsCache, ctx);

			var referenceExtensionType = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.ReferenceExtension");
			foreach (var propertyNode in elementNode.Properties.Values.OfType<ElementNode>())
			{
				var isReferenceExtension = referenceExtensionType is not null
					&& propertyNode.XmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var propertyType)
					&& SymbolEqualityComparer.Default.Equals(propertyType, referenceExtensionType);
				if (!isReferenceExtension)
					CreateValuesVisitor.CreateValue(propertyNode, captureWriter, ctx.Variables, compilation, xmlnsCache, ctx);
			}

			// Step 2: SetPropertiesVisitor — sets properties on the extension object
			var setPropsVisitor = new SetPropertiesVisitor(ctx);
			foreach (var kvp in elementNode.Properties)
			{
				if (elementNode.SkipProperties.Contains(kvp.Key))
					continue;
				kvp.Value.Accept(setPropsVisitor, elementNode);
			}
			foreach (var child in elementNode.CollectionItems)
				child.Accept(setPropsVisitor, elementNode);

			// Step 2.5: Patch StaticResource lookups that failed in the UC's synthetic tree.
			// When a Binding has Converter={StaticResource X}, the IC pipeline can't resolve it
			// because the UC tree has no parent chain to walk up for Resources. Emit runtime lookups
			// BEFORE TryProvideValue creates the TypedBinding (which reads extension.Converter).
			if (ctx.Variables.TryGetValue(elementNode, out var extVar))
			{
				var elementType = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Element");

				foreach (var kvp in elementNode.Properties)
				{
					if (kvp.Value is ElementNode propElement
						&& propElement.XmlType.Name == "StaticResourceExtension"
						&& propElement.CollectionItems.Count == 1
						&& propElement.CollectionItems[0] is ValueNode keyVal
						&& keyVal.Value is string resourceKey)
					{
						var propLocalName = kvp.Key.LocalName;
						var propSymbol = extVar.Type.GetAllProperties(propLocalName, ctx).FirstOrDefault();
						if (propSymbol != null)
						{
							var castType = propSymbol.Type.ToFQDisplayString();
							// M8 fix: use full StaticResource lookup. Walk starts from the *target* element
							// (parentAccessor), not `this` — otherwise resources scoped on an intermediate
							// parent (e.g., a ContentView's own <ResourceDictionary>) would be missed.
							captureWriter.WriteLine($"{extVar.ValueAccessor}.{propLocalName} = ({castType})global::Microsoft.Maui.Controls.Xaml.XamlComponentRegistry.FindStaticResource({parentAccessor}, {Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(resourceKey, quote: true)})!;");
						}
					}
					else if (kvp.Value is ElementNode referenceElement
						&& referenceExtensionType is not null
						&& referenceElement.XmlType.TryResolveTypeSymbol(null, compilation, xmlnsCache, typeCache, out var resolvedReferenceType)
						&& SymbolEqualityComparer.Default.Equals(resolvedReferenceType, referenceExtensionType)
						&& TryGetReferenceName(referenceElement, out var referenceName)
						&& elementType is not null)
					{
						var propLocalName = kvp.Key.LocalName;
						var propSymbol = extVar.Type.GetAllProperties(propLocalName, ctx).FirstOrDefault();
						if (propSymbol is null)
						{
							codeWriter.WriteLine($"// Markup extension '{elementNode.XmlType.Name}' skipped: property '{propLocalName}' required for x:Reference resolution was not found.");
							return false;
						}

						var elementAccessor = ownerType.InheritsFrom(elementType, ctx)
							? parentAccessor
							: rootType.InheritsFrom(elementType, ctx)
								? "this"
								: null;
						if (elementAccessor is null)
						{
							codeWriter.WriteLine($"// Markup extension '{elementNode.XmlType.Name}' skipped: no Element namescope anchor was available for x:Reference '{referenceName}'.");
							return false;
						}

						var referenceVariable = $"__xReference{referenceLookups.Count}";
						referenceLookups.Add((referenceVariable, elementAccessor, referenceName));
						var castType = propSymbol.Type.ToFQDisplayString();
						captureWriter.WriteLine($"{extVar.ValueAccessor}.{propLocalName} = ({castType}){referenceVariable};");
					}
				}
			}

			// Step 3: TryProvideValue — handles late extensions (Binding, StaticResource, AppThemeBinding, etc.)
			// and falls back to runtime ProvideValue() for unknown IMarkupExtension implementors
			elementNode.TryProvideValue(captureWriter, ctx);

			IFieldSymbol? dynamicResourceProperty = null;
			// A DynamicResource value has lower specificity than a local value. When Hot Reload
			// replaces a literal or binding assignment, remove the binding first, register the
			// resource, then clear the local value. Registering before the clear pre-stages a
			// resolved resource so the visible value transitions directly without exposing a
			// transient default or style value.
			if (ctx.Variables.TryGetValue(elementNode, out var valueVar)
				&& valueVar.Type.InheritsFrom(compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Internals.DynamicResource")!, ctx))
			{
				var localName = propertyXmlName.LocalName;
				var bindableProperty = ownerType.GetBindableProperty(propertyXmlName.NamespaceURI, ref localName, out _, ctx, elementNode);
				if (bindableProperty != null && compilation.IsSymbolAccessibleWithin(bindableProperty, rootType))
				{
					dynamicResourceProperty = bindableProperty;
					captureWriter.WriteLine($"{parentAccessor}.RemoveBinding({bindableProperty.ToFQDisplayString()});");
				}
			}

			// Step 4: SetPropertyValue — emits the assignment to the parent
			SetPropertyHelpers.SetPropertyValue(captureWriter, ctx.Variables[syntheticParent], propertyXmlName, elementNode, ctx);

			if (dynamicResourceProperty != null)
				captureWriter.WriteLine($"{parentAccessor}.ClearValue({dynamicResourceProperty.ToFQDisplayString()});");
		}
		catch (Exception)
		{
			// If the IC pipeline fails (e.g., missing type info), fall through. Running the full
			// inflation pipeline at generator time must never crash the build. Broad by design.
			codeWriter.WriteLine($"// Markup extension '{elementNode.XmlType.Name}' failed IC pipeline — skipped");
			return false;
		}

		// Flush captured code to the UC codeWriter, wrapped in its own block scope so the
		// locals the IC pipeline emits (e.g. `staticResourceExtension`, `xamlServiceProvider`)
		// don't collide when several property changes in the same UpdateComponent() each expand
		// a markup extension. In InitializeComponent every markup gets its own scoped block; the
		// flattened UC method body would otherwise re-declare the same locals → CS0128.
		captureWriter.Flush();
		var capturedCode = captureStringWriter.ToString();
		if (string.IsNullOrWhiteSpace(capturedCode))
			return false;

		codeWriter.WriteLine("{");
		codeWriter.Indent++;

		foreach (var lookup in referenceLookups)
		{
			var referenceLiteral = Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(lookup.Name, quote: true);
			codeWriter.WriteLine($"global::System.Object? {lookup.VariableName} = null;");
			codeWriter.WriteLine("try");
			using (PrePost.NewBlock(codeWriter))
			{
				codeWriter.WriteLine($"{lookup.VariableName} = ((global::Microsoft.Maui.Controls.Element){lookup.ElementAccessor}).FindByName({referenceLiteral});");
			}
			codeWriter.WriteLine("catch (global::System.InvalidOperationException)");
			using (PrePost.NewBlock(codeWriter))
			{
			}
			codeWriter.WriteLine("catch (global::System.NotSupportedException)");
			using (PrePost.NewBlock(codeWriter))
			{
			}
		}

		if (referenceLookups.Count > 0)
		{
			codeWriter.WriteLine($"if ({string.Join(" && ", referenceLookups.Select(static lookup => $"{lookup.VariableName} != null"))})");
			codeWriter.WriteLine("{");
			codeWriter.Indent++;
		}

		foreach (var line in capturedCode.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
		{
			if (!string.IsNullOrEmpty(line))
				codeWriter.WriteLine(line);
		}

		// Flush any local methods (e.g., compiled binding helpers like CreateTypedBindingFrom_*)
		// into the same block so they're scoped alongside the captured code that calls them.
		foreach (var localMethod in ctx.LocalMethods)
		{
			codeWriter.WriteLine();
			foreach (var mline in localMethod.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
			{
				if (string.IsNullOrWhiteSpace(mline))
					codeWriter.InnerWriter.WriteLine();
				else
					codeWriter.WriteLine(mline);
			}
		}

		if (referenceLookups.Count > 0)
		{
			codeWriter.Indent--;
			codeWriter.WriteLine("}");
		}

		codeWriter.Indent--;
		codeWriter.WriteLine("}");

		return true;
	}

	static bool TryGetReferenceName(ElementNode referenceElement, out string referenceName)
		=> TryGetExtensionArgument(referenceElement, "Name", out referenceName);

	static bool TryGetExtensionArgument(ElementNode extension, string propertyName, out string argument)
	{
		if (extension.Properties.TryGetValue(new XmlName("", propertyName), out var property)
			|| extension.Properties.TryGetValue(new XmlName(null, propertyName), out property))
		{
			argument = (property as ValueNode)?.Value as string ?? string.Empty;
			return property is ValueNode { Value: string };
		}

		if (extension.CollectionItems.Count == 1
			&& extension.CollectionItems[0] is ValueNode { Value: string content })
		{
			argument = content;
			return true;
		}

		argument = string.Empty;
		return false;
	}

	/// <summary>Simple IXmlLineInfoProvider for UC's ExpandMarkupForUC.</summary>
	record UCXmlLineInfoProvider(IXmlLineInfo XmlLineInfo) : IXmlLineInfoProvider;

	/// <summary>
	/// Emits a <c>SetBinding</c> call with a <c>TypedBinding</c> for a C# expression.
	/// Delegates to <see cref="SetPropertyHelpers.SetExpressionBindingForUC"/> for shared codegen.
	/// </summary>
	static bool TryEmitExpressionBinding(
		IndentedTextWriter codeWriter,
		Expression expression,
		string propName,
		INamedTypeSymbol ownerType,
		string targetAccessor,
		bool isRoot,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		MarkupNode markupNode,
		SourceGenContext context)
	{
		// Find the BindableProperty field (or heuristic attribute for source-generated bindable properties)
		if (!TryResolveBindablePropertyFieldFqn(ownerType, propName, out var bpName))
			return false;

		var setBindingTarget = isRoot ? "this" : $"(({ownerType.ToFQDisplayString()}){targetAccessor}!)";

		// Like InitializeComponent, a named element (e.g. {Root.BindingContext.Cmd}) takes precedence over x:DataType.
		if (TryEmitNamedElementExpressionBinding(codeWriter, expression.Code, markupNode, setBindingTarget, bpName))
			return true;

		if (!TryResolveXDataType(markupNode, context, out var dataTypeSymbol) || dataTypeSymbol == null)
			return false;

		SetPropertyHelpers.SetExpressionBindingForUC(codeWriter, setBindingTarget, bpName, expression.Code, dataTypeSymbol, rootType, compilation, expression.BindBack);
		return true;
	}

	/// <summary>
	/// Emits a path binding whose source is a named element. Hot reload favors a string-based binding over
	/// InitializeComponent's typed binding; it has the same change tracking and TwoWay writeback.
	/// </summary>
	static bool TryEmitNamedElementExpressionBinding(IndentedTextWriter codeWriter, string expressionCode, MarkupNode markupNode, string setBindingTarget, string bpName)
	{
		if (markupNode.Parent is not ElementNode parentElement
			|| !SetPropertyHelpers.TryParseNamedElementMemberPath(expressionCode, out var elementName, out var memberPath)
			|| SetPropertyHelpers.FindNamedElementInEnclosingScopes(parentElement, elementName) is not ElementNode namedElement)
			return false;

		var path = SymbolDisplay.FormatLiteral(memberPath, true);
		if (namedElement is RootNode)
		{
			codeWriter.WriteLine($"{setBindingTarget}.SetBinding({bpName}, new global::Microsoft.Maui.Controls.Binding({path}, source: this));");
			return true;
		}

		// Same lookup as x:Reference in UpdateComponent: it honors the transient namescope of newly added elements.
		using (PrePost.NewBlock(codeWriter))
		{
			codeWriter.WriteLine("global::System.Object? __namedElementSource = null;");
			codeWriter.WriteLine("try");
			using (PrePost.NewBlock(codeWriter))
			{
				codeWriter.WriteLine($"__namedElementSource = ((global::Microsoft.Maui.Controls.Element){setBindingTarget}).FindByName({SymbolDisplay.FormatLiteral(elementName, true)});");
			}
			codeWriter.WriteLine("catch (global::System.InvalidOperationException)");
			using (PrePost.NewBlock(codeWriter))
			{
			}
			codeWriter.WriteLine("catch (global::System.NotSupportedException)");
			using (PrePost.NewBlock(codeWriter))
			{
			}
			codeWriter.WriteLine("if (__namedElementSource != null)");
			codeWriter.Indent++;
			codeWriter.WriteLine($"{setBindingTarget}.SetBinding({bpName}, new global::Microsoft.Maui.Controls.Binding({path}, source: __namedElementSource));");
			codeWriter.Indent--;
		}
		return true;
	}

	static bool TryResolveXDataType(
		MarkupNode markupNode,
		SourceGenContext context,
		out ITypeSymbol? dataTypeSymbol)
	{
		dataTypeSymbol = null;
		return markupNode.Parent is ElementNode parentElement
			&& XDataTypeResolver.TryGetXDataType(parentElement, context, out dataTypeSymbol);
	}

	/// <summary>
	/// Returns a C# expression string for <paramref name="rawXamlValue"/> using the same
	/// type converter pipeline as InitializeComponent (Color, Thickness, Enum, GridLength, etc.).
	/// Falls back to <c>TypeDescriptor.GetConverter</c> at runtime only when no compile-time
	/// converter is registered.
	/// Returns <see langword="null"/> when no encoding is possible at all.
	/// </summary>
	static string? BuildValueExpression(
		string rawXamlValue,
		INamedTypeSymbol? nodeType,
		string propertyName,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem,
		ValueNode? sourceValue)
	{
		return nodeType != null && FindProperty(nodeType, propertyName) is { } property
			? BuildValueExpression(rawXamlValue, property, compilation, xmlnsCache, typeCache, rootType, sourceProductionContext, projectItem)
			: null;
	}

	static string? BuildValueExpression(
		string rawXamlValue,
		IPropertySymbol property,
		Compilation compilation,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		SourceProductionContext sourceProductionContext,
		ProjectItem? projectItem)
	{
		// Build a lightweight SourceGenContext for the converter pipeline
		var ctx = CreateConversionContext(compilation, sourceProductionContext, xmlnsCache, typeCache, rootType, projectItem);

		var valueNode = CreateConversionValueNode(rawXamlValue, sourceValue);

		// Use the IC's full conversion: TypeConverterAttribute lookup → known SG converters → ValueForLanguagePrimitive
		try
		{
			var result = valueNode.ConvertTo(property, ctx.Writer, ctx, null);
			if (result != null && result != "default" && result != string.Empty)
				return result;
		}
		catch (Exception)
		{
			// Converter threw — fall through to runtime fallback. A type converter running at
			// generator time must never crash the build. Broad by design.
		}

		// Last resort: runtime TypeDescriptor (handles types not covered by SG converters)
		var fqName = property.Type.ToFQDisplayString();
		return BuildTypeDescriptorExpression(rawXamlValue, fqName);
	}

	static ValueNode CreateConversionValueNode(string value, ValueNode? sourceValue, ElementNode? parent = null)
		=> new(value, parent?.NamespaceResolver, sourceValue?.LineNumber ?? -1, sourceValue?.LinePosition ?? -1)
		{
			Parent = parent,
			AttributeNameLength = sourceValue?.AttributeNameLength ?? 0,
		};

	static string BuildTypeDescriptorExpression(string rawValue, string? fqTypeName)
	{
		if (fqTypeName == null)
			return $"global::System.ComponentModel.TypeDescriptor.GetConverter(null)?.ConvertFromInvariantString(\"{EscapeString(rawValue)}\")";

		return $"({fqTypeName})global::System.ComponentModel.TypeDescriptor.GetConverter(typeof({fqTypeName})).ConvertFromInvariantString(\"{EscapeString(rawValue)}\")!";
	}

	/// <summary>
	/// Emits <c>RemoveBinding</c> if the property has a corresponding BindableProperty field.
	/// This prevents zombie bindings from overwriting newly set static values.
	/// </summary>
	static void EmitRemoveBindingIfNeeded(IndentedTextWriter codeWriter, string varName, INamedTypeSymbol? nodeType, string propName)
	{
		if (nodeType == null || !TryResolveBindablePropertyFieldFqn(nodeType, propName, out var bpFieldFqn, qualifyWithOwnerType: true))
			return;
		codeWriter.WriteLine($"({varName} as global::Microsoft.Maui.Controls.BindableObject)?.RemoveBinding({bpFieldFqn});");
	}

	static bool TryResolveBindablePropertyFieldFqn(INamedTypeSymbol ownerType, string propName, out string bpFieldFqn, bool qualifyWithOwnerType = false)
	{
		var bpFieldName = $"{propName}Property";
		var bpField = FindStaticField(ownerType, bpFieldName);
		if (bpField != null)
		{
			bpFieldFqn = qualifyWithOwnerType
				? $"{ownerType.ToFQDisplayString()}.{bpFieldName}"
				: bpField.ToFQDisplayString();
			return true;
		}

		if (ownerType.HasBindablePropertyHeuristic(propName, context: null, out var explicitPropertyName))
		{
			bpFieldFqn = $"{ownerType.ToFQDisplayString()}.{explicitPropertyName ?? bpFieldName}";
			return true;
		}

		bpFieldFqn = string.Empty;
		return false;
	}

	static IPropertySymbol? FindProperty(INamedTypeSymbol type, string name, Compilation? compilation = null, INamedTypeSymbol? rootType = null)
	{
		var current = (ITypeSymbol)type;
		while (current != null)
		{
			foreach (var member in current.GetMembers(name))
			{
				if (member is IPropertySymbol prop && (compilation is null || (rootType is not null
					&& !prop.IsStatic && !prop.IsIndexer && compilation.IsSymbolAccessibleWithin(prop, rootType, throughType: type))))
					return prop;
			}
			current = current.BaseType!;
		}
		return null;
	}

	static IFieldSymbol? FindStaticField(INamedTypeSymbol type, string name)
		=> type.GetAllFields(name, context: null).FirstOrDefault(f => f.IsStatic);

	/// <summary>
	/// Checks whether <paramref name="type"/> inherits from a type with the given fully-qualified
	/// metadata name (e.g. <c>"Microsoft.Maui.Controls.Layout"</c>).
	/// </summary>
	static bool InheritsFrom(INamedTypeSymbol type, string baseTypeFqn)
	{
		var current = type.BaseType;
		while (current != null)
		{
			if (string.Equals(current.ToFQDisplayString(), baseTypeFqn, StringComparison.Ordinal))
				return true;
			current = current.BaseType;
		}
		return false;
	}

	// Use Roslyn's SymbolDisplay.FormatLiteral so all C0 control characters (\u0001-\u001f),
	// surrogate pairs, and uncommon escapes are handled correctly. Callers wrap with their
	// own quotes (`\"{EscapeString(x)}\"`), so pass quote: false.
	static string EscapeString(string value) =>
		Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(value, quote: false);

	/// <summary>
	/// Tries to emit event handler subscribe/unsubscribe for a property diff.
	/// Returns <see langword="true"/> if the property is an event and was handled.
	/// <paramref name="varPrefix"/> should end with <c>.</c> (e.g., <c>"this."</c> or <c>"((Button)v!)."</c>).
	/// </summary>
	static bool TryEmitEventChange(
		IndentedTextWriter codeWriter,
		PropertyDiff propDiff,
		INamedTypeSymbol? nodeType,
		string varPrefix,
		INamedTypeSymbol rootType,
		Compilation compilation,
		ProjectItem? projectItem)
	{
		if (nodeType == null)
			return false;

		var propName = propDiff.PropertyName.LocalName;

		// Check if this property name matches an event on the target type
		var eventSymbol = nodeType.GetAllEvents(context: null).FirstOrDefault(e => e.Name == propName);
		if (eventSymbol == null)
			return false;

		var eventHandlerAccessor = CodeBehindCodeWriter.GetEventHandlerAccessor(projectItem, compilation);

		if (propDiff.Kind == PropertyDiffKind.Clear)
		{
			// Event handler removed — unsubscribe old handler if known
			if (propDiff.OldValue != null && IsValidCSharpIdentifier(propDiff.OldValue))
				EmitEventUnsubscription(codeWriter, varPrefix, eventSymbol, propDiff.OldValue, rootType, compilation, eventHandlerAccessor);
			else
				codeWriter.WriteLine($"// Event '{propName}' cleared — old handler unknown or invalid, cannot unsubscribe");
			return true;
		}

		// Kind == Set: unsubscribe old, subscribe new
		var newHandler = propDiff.NewValue;
		if (newHandler == null || !IsValidCSharpIdentifier(newHandler))
		{
			// Still unsubscribe old handler even if new is invalid
			if (propDiff.OldValue != null && IsValidCSharpIdentifier(propDiff.OldValue))
				EmitEventUnsubscription(codeWriter, varPrefix, eventSymbol, propDiff.OldValue, rootType, compilation, eventHandlerAccessor);
			codeWriter.WriteLine($"// Event '{propName}' new handler is not a valid identifier — skipped subscribe");
			return true;
		}

		if (propDiff.OldValue != null && IsValidCSharpIdentifier(propDiff.OldValue))
			EmitEventUnsubscription(codeWriter, varPrefix, eventSymbol, propDiff.OldValue, rootType, compilation, eventHandlerAccessor);

		if (eventHandlerAccessor is null)
		{
			codeWriter.WriteLine($"{varPrefix}{propName} += {newHandler};");
		}
		else
		{
			var eventType = eventSymbol.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToFQDisplayString();
			var target = varPrefix.Substring(0, varPrefix.Length - 1);
			using (PrePost.NewBlock(codeWriter))
			{
				codeWriter.WriteLine($"var __newHandler = new {eventType}({newHandler});");
				codeWriter.WriteLine($"{varPrefix}{propName} += __newHandler;");
				codeWriter.WriteLine($"{eventHandlerAccessor}().GetOrCreateValue({target})[{Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(propName, true)}] = __newHandler;");
			}
		}
		return true;
	}

	static void EmitEventUnsubscription(
		IndentedTextWriter codeWriter,
		string varPrefix,
		IEventSymbol eventSymbol,
		string handler,
		INamedTypeSymbol rootType,
		Compilation compilation,
		string? eventHandlerAccessor)
	{
		if (eventHandlerAccessor is null)
		{
			codeWriter.WriteLine($"{varPrefix}{eventSymbol.Name} -= {handler};");
			return;
		}

		var eventType = eventSymbol.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToFQDisplayString();
		var target = varPrefix.Substring(0, varPrefix.Length - 1);
		var eventName = Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(eventSymbol.Name, true);
		using (PrePost.NewBlock(codeWriter))
		{
			codeWriter.WriteLine($"if ({eventHandlerAccessor}().TryGetValue({target}, out var __events) && __events.TryGetValue({eventName}, out var __previousHandler))");
			using (PrePost.NewBlock(codeWriter))
			{
				codeWriter.WriteLine($"if (__previousHandler is not {eventType} __typedHandler)");
				codeWriter.Indent++;
				codeWriter.WriteLine($"throw new global::System.InvalidOperationException(\"The previous XAML event handler for '{EscapeString(eventSymbol.Name)}' has an incompatible type.\");");
				codeWriter.Indent--;
				codeWriter.WriteLine($"{varPrefix}{eventSymbol.Name} -= __typedHandler;");
				codeWriter.WriteLine($"__events.Remove({eventName});");
			}
			codeWriter.WriteLine("else");
			using (PrePost.NewBlock(codeWriter))
				EmitEventUnsubscriptionFallback(codeWriter, varPrefix, eventSymbol, handler, rootType, compilation);
		}
	}

	static void EmitEventUnsubscriptionFallback(
		IndentedTextWriter codeWriter,
		string varPrefix,
		IEventSymbol eventSymbol,
		string handler,
		INamedTypeSymbol rootType,
		Compilation compilation)
	{
		var invoke = (eventSymbol.Type as INamedTypeSymbol)?.DelegateInvokeMethod;
		bool compatibleConversion(ITypeSymbol source, ITypeSymbol target)
		{
			var conversion = compilation.ClassifyConversion(source, target);
			return conversion.IsIdentity || (conversion.IsImplicit && conversion.IsReference);
		}

		var hasHandler = invoke != null && rootType.GetAllMethods(handler, context: null).Any(method =>
			!method.IsGenericMethod
			&& method.ReturnsVoid == invoke.ReturnsVoid
			&& (method.ReturnsVoid || compatibleConversion(method.ReturnType, invoke.ReturnType))
			&& method.Parameters.Length == invoke.Parameters.Length
			&& method.Parameters.Zip(invoke.Parameters, (parameter, argument) =>
				parameter.RefKind == argument.RefKind && compatibleConversion(argument.Type, parameter.Type)).All(matches => matches));
		if (hasHandler)
		{
			codeWriter.WriteLine($"{varPrefix}{eventSymbol.Name} -= {handler};");
			return;
		}

		// A handler removed from x:Code is absent from the new compilation but can still be attached
		// to live instances from the previous Hot Reload generation.
		var eventType = eventSymbol.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToFQDisplayString();
		using (PrePost.NewBlock(codeWriter))
		{
			codeWriter.WriteLine("global::System.Delegate? __oldHandler = null;");
			codeWriter.WriteLine($"for (global::System.Type? __type = typeof({rootType.ToFQDisplayString()}); __type != null && __oldHandler == null; __type = __type.BaseType)");
			using (PrePost.NewBlock(codeWriter))
			{
				codeWriter.WriteLine("foreach (var __method in __type.GetMethods(global::System.Reflection.BindingFlags.DeclaredOnly | global::System.Reflection.BindingFlags.Instance | global::System.Reflection.BindingFlags.Static | global::System.Reflection.BindingFlags.Public | global::System.Reflection.BindingFlags.NonPublic))");
				using (PrePost.NewBlock(codeWriter))
				{
					codeWriter.WriteLine($"if (__method.Name == \"{EscapeString(handler)}\" && !__method.ContainsGenericParameters)");
					codeWriter.Indent++;
					codeWriter.WriteLine($"__oldHandler = global::System.Delegate.CreateDelegate(typeof({eventType}), __method.IsStatic ? null : this, __method, false);");
					codeWriter.Indent--;
					codeWriter.WriteLine("if (__oldHandler != null)");
					codeWriter.Indent++;
					codeWriter.WriteLine("break;");
					codeWriter.Indent--;
				}
			}
			codeWriter.WriteLine($"if (__oldHandler is not {eventType} __typedHandler)");
			codeWriter.Indent++;
			codeWriter.WriteLine($"throw new global::System.InvalidOperationException(\"Unable to remove the previous XAML event handler '{EscapeString(handler)}' during Hot Reload.\");");
			codeWriter.Indent--;
			codeWriter.WriteLine($"{varPrefix}{eventSymbol.Name} -= __typedHandler;");
		}
	}

	static bool IsValidCSharpIdentifier(string name)
	{
		if (string.IsNullOrEmpty(name))
			return false;
		if (!char.IsLetter(name[0]) && name[0] != '_')
			return false;
		for (int i = 1; i < name.Length; i++)
		{
			if (!char.IsLetterOrDigit(name[i]) && name[i] != '_')
				return false;
		}
		return true;
	}

	/// <summary>
	/// Emits the diff summary as a C# comment block at the top of the method body.
	/// This makes the diff visible when inspecting generated source files in the IDE.
	/// </summary>
	static void EmitDiffSummary(IndentedTextWriter codeWriter, XamlTreeDiff diff)
	{
		var summary = diff.ToDebugString();
		var lines = summary.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
		foreach (var line in lines)
		{
			codeWriter.WriteLine($"// {line}");
		}
		codeWriter.WriteLine();
	}

	// Minimal Roslyn stubs for creating a ProjectItem when none is available (test scenarios)
	sealed class EmptyAdditionalText : AdditionalText
	{
		public static readonly EmptyAdditionalText Instance = new();
		public override string Path => "";
		public override SourceText? GetText(System.Threading.CancellationToken ct = default) => null;
	}

	sealed class EmptyConfigOptions : AnalyzerConfigOptions
	{
		public static readonly EmptyConfigOptions Instance = new();
#pragma warning disable CS8765
		public override bool TryGetValue(string key, out string? value) { value = null; return false; }
#pragma warning restore CS8765
	}

	/// <summary>
	/// Finds resources (and descendants) that can have lazy factory registrations in any generation.
	/// A successful patch advances the version stamp without changing how the live resource was created.
	/// </summary>
	internal static ISet<string>? GetPotentiallyLazyResourceIds(
		ElementNode root,
		IReadOnlyDictionary<ElementNode, string> nodeIds,
		Compilation compilation,
		SourceProductionContext sourceProductionContext,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		ProjectItem projectItem)
	{
		if (!projectItem.LazyRD)
			return null;

		var result = new HashSet<string>(StringComparer.Ordinal);
		var context = CreateConversionContext(compilation, sourceProductionContext, xmlnsCache, typeCache, rootType, projectItem);
		root.Accept(new XamlNodeVisitor((node, parent) =>
		{
			if (node is not ElementNode element
				|| !nodeIds.TryGetValue(element, out var id)
				|| result.Contains(id)
				|| !element.IsLazyResource(parent, context, includeEagerVariants: true))
				return;

			element.Accept(new XamlNodeVisitor((child, _) =>
			{
				if (child is ElementNode childElement
					&& nodeIds.TryGetValue(childElement, out var childId)
					&& !string.IsNullOrEmpty(childId))
					result.Add(childId);
			}), parent);
		}), null);
		return result;
	}

	/// <summary>
	/// Creates a <see cref="SourceGenContext"/> for UC value conversion.
	/// Uses a dummy writer since UC only needs the context for type resolution and converters.
	/// </summary>
	static SourceGenContext CreateConversionContext(
		Compilation compilation,
		SourceProductionContext sourceProductionContext,
		AssemblyAttributes xmlnsCache,
		IDictionary<XmlType, INamedTypeSymbol> typeCache,
		INamedTypeSymbol rootType,
		ProjectItem? projectItem,
		IndentedTextWriter? writer = null,
		Action<Diagnostic>? diagnosticReporter = null)
	{
		var pi = projectItem ?? new ProjectItem(EmptyAdditionalText.Instance, EmptyConfigOptions.Instance);
		diagnosticReporter ??= sourceProductionContext.ReportDiagnostic;
		return new SourceGenContext(
			writer ?? new IndentedTextWriter(new StringWriter()),
			compilation, sourceProductionContext,
			xmlnsCache, typeCache, rootType, rootType.BaseType, pi, diagnosticReporter);
	}
}
