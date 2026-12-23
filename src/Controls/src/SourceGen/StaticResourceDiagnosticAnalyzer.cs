using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Xml;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Microsoft.Maui.Controls.SourceGen.TypeConverters;
using Microsoft.Maui.Controls.Xaml;
using static Microsoft.Maui.Controls.SourceGen.XamlTypeConflictAnalyzer;

namespace Microsoft.Maui.Controls.SourceGen;

sealed class StaticResourceDiagnosticAnalyzer(SourceProductionContext output, AssemblyAttributes xmlns, Compilation compilation, Compilation inputCompilation, string? genericPath)
{
	static readonly SymbolEqualityComparer Symbols = SymbolEqualityComparer.Default;
	readonly INamedTypeSymbol? _dictionaryType = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.ResourceDictionary");
	readonly INamedTypeSymbol? _applicationType = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Application");
	readonly INamedTypeSymbol? _windowType = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Window");
	readonly INamedTypeSymbol? _shellType = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Shell");
	readonly INamedTypeSymbol? _bindableObjectType = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.BindableObject");
	readonly INamedTypeSymbol? _styleType = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Style");
	readonly INamedTypeSymbol? _extensionType = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.Xaml.StaticResourceExtension");
	readonly INamedTypeSymbol? _resourcesProvider = compilation.GetTypeByMetadataName("Microsoft.Maui.Controls.IResourcesProvider");
	readonly Dictionary<XmlType, INamedTypeSymbol> _types = new();
	readonly Dictionary<string, Document?> _paths = new(StringComparer.Ordinal);
	readonly Dictionary<string, Document?> _classes = new(StringComparer.Ordinal);
	readonly Dictionary<INamedTypeSymbol, bool> _opaqueCode = new(SymbolEqualityComparer.Default);
	Document? _app;
	bool _appIsOpaque;
	bool _hasUnknownReferencedGenericResources;
	HashSet<string>? _referencedGenericKeys;

	sealed record Document(ProjectItem Item, SourceText Text, SGRootNode Root, INamedTypeSymbol? Class);

	internal static void Analyze(SourceProductionContext output, ImmutableArray<XamlProjectItemForIC?> items, AssemblyAttributes xmlns, Compilation compilation, Compilation inputCompilation, string? genericPath)
	{
		if (!items.Any(IsConsumer))
			return;

		var analyzer = new StaticResourceDiagnosticAnalyzer(output, xmlns, compilation, inputCompilation, genericPath);
		if (analyzer._extensionType is not null && analyzer._dictionaryType is not null)
			analyzer.Analyze(items);
	}

	static bool IsConsumer(XamlProjectItemForIC? item) =>
		item?.Xaml?.IndexOf("StaticResource", StringComparison.Ordinal) >= 0 &&
		(item.ProjectItem.Inflator & XamlInflator.SourceGen) != 0 &&
		!XamlDiagnosticHelpers.IsSuppressed(item.ProjectItem.NoWarn, Descriptors.StaticResourceNotFound.Id);

	void Analyze(ImmutableArray<XamlProjectItemForIC?> items)
	{
		CollectReferencedGenericKeys();

		var consumers = new List<Document>();
		foreach (var item in items)
		{
			output.CancellationToken.ThrowIfCancellationRequested();
			if (item?.ProjectItem.RelativePath is not { } path)
				continue;
			var document = Parse(item);
			path = path.Replace('\\', '/');
			AddUnique(_paths, path, document);
			if (document is null)
			{
				if (Path.GetFileName(path).Equals("App.xaml", StringComparison.OrdinalIgnoreCase))
					_appIsOpaque = true;
				continue;
			}

			if (document.Class is { } type)
				AddUnique(_classes, type.GetMetadataFullName(), document);
			if (IsOrDerivesFrom(Resolve(document.Root), _applicationType))
			{
				_appIsOpaque |= _app is not null;
				_app = document;
			}

			if (IsConsumer(item))
				consumers.Add(document);
		}

		if (!_appIsOpaque && _applicationType is not null)
		{
			var appClass = _app?.Class;
			_appIsOpaque = compilation.GetSymbolsWithName(static _ => true, SymbolFilter.Type, output.CancellationToken)
				.OfType<INamedTypeSymbol>().Any(type => !Symbols.Equals(type, appClass) && IsOrDerivesFrom(type.BaseType, _applicationType));
		}

		foreach (var document in consumers)
		{
			// A standalone dictionary can also see its merge targets at runtime.
			if (!IsOrDerivesFrom(Resolve(document.Root), _dictionaryType))
				document.Root.Accept(new XamlNodeVisitor((node, parent) => InspectReference(document, node, parent)), null);
		}
	}

	Document? Parse(XamlProjectItemForIC item)
	{
		if (item.Xaml is null || item.SourceText is not { } text)
			return null;
		try
		{
			var root = GeneratorHelpers.ParseXaml(item.Xaml, xmlns);
			if (root is null)
				return null;

			var type = root.Properties.TryGetValue(XmlName.xClass, out var value) && value is ValueNode { Value: string name }
				? compilation.GetTypeByMetadataName(name)
				: null;
			if ((item.ProjectItem.Inflator & XamlInflator.SourceGen) != 0 &&
				SimplifyOnPlatformVisitor.GetTargetPlatform(item.ProjectItem.TargetFramework) is not null &&
				item.Xaml.IndexOf("OnPlatform", StringComparison.Ordinal) >= 0)
			{
				var baseType = Resolve(root);
				if ((type ?? baseType) is not { } rootType)
					return null;
				var hasErrors = false;
				var context = new SourceGenContext(null!, compilation, output, xmlns, _types, rootType, baseType, item.ProjectItem,
					diagnostic => hasErrors |= diagnostic.Severity == DiagnosticSeverity.Error);
				InitializeComponentCodeWriter.PrepareTree(root, context);
				if (hasErrors)
					return null;
			}
			else
			{
				root.Accept(new XamlNodeVisitor((node, parent) => node.Parent = parent), null);
				root.Accept(new PruneIgnoredNodesVisitor(false), null);
			}
			return new(item.ProjectItem, text, root, type);
		}
		catch (Exception exception) when (exception is XmlException or XamlParseException or ArgumentException or IndexOutOfRangeException)
		{
			return null; // The XAML generation pipeline reports parser errors.
		}
	}

	static void AddUnique(Dictionary<string, Document?> index, string key, Document? document)
		=> index[key] = index.ContainsKey(key) ? null : document;

	void InspectReference(Document document, INode node, INode? parent)
	{
		output.CancellationToken.ThrowIfCancellationRequested();
		if (node is ElementNode element && element.XmlType.Name is "StaticResource" or "StaticResourceExtension" &&
			IsExtension(element.XmlType.NamespaceUri, element.XmlType.Name) &&
			(KnownMarkups.TryGetMarkupProperty(element, "Key", out var key) || (key = element.CollectionItems.FirstOrDefault()) is not null) &&
			key is ValueNode { Value: string literal })
		{
			ReportIfMissing(document, parent, element, literal);
		}
		else if (parent is not null && node is MarkupNode markup && markup.MarkupString.IndexOf("StaticResource", StringComparison.Ordinal) >= 0 &&
			!markup.MarkupString.StartsWith("{=", StringComparison.Ordinal) &&
			markup.TryGetPropertyName(parent, out var property) && !ExpandMarkupsVisitor.Skips.Contains(property) &&
			property != XmlName.xDataType && TryParseMarkup(markup.MarkupString) is { } parsed)
		{
			InspectMarkup(markup, parsed);
		}

		void InspectMarkup(MarkupNode markup, ParsedMarkup parsed)
		{
			var separator = parsed.Name.IndexOf(':');
			var name = separator < 0 ? parsed.Name : parsed.Name.Substring(separator + 1);
			var prefix = separator < 0 ? "" : parsed.Name.Substring(0, separator);
			if (name is "StaticResource" or "StaticResourceExtension" &&
				markup.NamespaceResolver.LookupNamespace(prefix) is { } ns && IsExtension(ns, name))
			{
				var argument = parsed.Properties.FirstOrDefault(p => p.Name == "Key") ??
					parsed.Properties.FirstOrDefault(p => p.Name is null);
				if (argument?.Literal is { } literal)
					ReportIfMissing(document, parent, markup, literal);
			}

			foreach (var property in parsed.Properties)
				if (property.Nested is { } nested)
					InspectMarkup(markup, nested);
		}
	}

	bool IsExtension(string ns, string name)
		=> Symbols.Equals(Resolve(new XmlType(ns, name + "Extension", null)) ?? Resolve(new XmlType(ns, name, null)), _extensionType);

	void ReportIfMissing(Document document, INode? parent, IXmlLineInfo location, string key)
	{
		var active = new HashSet<ElementNode>();
		for (var ancestor = parent; ancestor is not null; ancestor = ancestor.Parent)
		{
			if (ancestor is not ElementNode element)
				continue;
			var type = Resolve(element);
			if (IsOrDerivesFrom(type, _dictionaryType))
			{
				if (!DictionaryExcludes(document, element, key, active))
					return;
			}
			else if (IsOpaqueResourceOwner(type) || !ResourcesExclude(document, element, key, active))
			{
				return;
			}
		}

		// Without an Application XAML root (e.g. a class library), the app's resources are unknown.
		if (CodeCanSupplyResources(document) || _appIsOpaque || _app is not { } app ||
			CodeCanSupplyResources(app) || !ResourcesExclude(app, app.Root, key, active))
			return;

		if (_hasUnknownReferencedGenericResources || _referencedGenericKeys?.Contains(key) == true ||
			genericPath is not null && (!_paths.TryGetValue(genericPath, out var generic) || generic is null ||
				!DictionaryExcludes(generic, generic.Root, key, active)))
			return;

		var lines = document.Text.Lines;
		if (location.LineNumber <= 0 || location.LineNumber > lines.Count)
			return;
		var line = lines[location.LineNumber - 1];
		if (location.LinePosition <= 0 || location.LinePosition > line.Span.Length)
			return;
		var span = new TextSpan(line.Start + location.LinePosition - 1, 1);
		var diagnosticLocation = Location.Create(document.Item.RelativePath!, span, lines.GetLinePositionSpan(span));
		output.ReportDiagnostic(Diagnostic.Create(Descriptors.StaticResourceNotFound, diagnosticLocation, key));
	}

	void CollectReferencedGenericKeys()
	{
		if (compilation.GetTypeByMetadataName(GenericResources.AttributeTypeName) is not { } genericAttribute ||
			compilation.GetTypeByMetadataName("System.Reflection.AssemblyMetadataAttribute") is not { } metadataAttribute)
			return;

		foreach (var assembly in compilation.SourceModule.ReferencedAssemblySymbols)
		{
			output.CancellationToken.ThrowIfCancellationRequested();
			var attributes = assembly.GetAttributes();
			if (!attributes.Any(a => Symbols.Equals(a.AttributeClass, genericAttribute)))
				continue;

			var keyList = attributes.FirstOrDefault(a => Symbols.Equals(a.AttributeClass, metadataAttribute) &&
				a.ConstructorArguments.Length == 2 && a.ConstructorArguments[0].Value is GenericResources.KeyListMetadataName);
			if (keyList?.ConstructorArguments[1].Value is not string keys)
			{
				// Older generators and opaque dictionaries do not advertise a complete key list.
				_hasUnknownReferencedGenericResources = true;
				return;
			}

			if (keys.Length != 0)
				(_referencedGenericKeys ??= new HashSet<string>(StringComparer.Ordinal)).UnionWith(keys.Split('\0').Skip(1));
		}
	}

	bool ResourcesExclude(Document document, ElementNode owner, string key, HashSet<ElementNode> active)
	{
		foreach (var property in owner.Properties)
		{
			if (!IsProperty(property.Key, "Resources"))
				continue;
			if (property.Value is ElementNode dictionary && IsOrDerivesFrom(Resolve(dictionary), _dictionaryType))
			{
				if (!DictionaryExcludes(document, dictionary, key, active))
					return false;
			}
			else if (!EntriesExclude(document, Nodes(property.Value), key, active))
				return false;
		}
		return true;
	}

	// Found and unknown both suppress the warning; only a proven miss is propagated.
	bool DictionaryExcludes(Document document, ElementNode dictionary, string key, HashSet<ElementNode> active)
	{
		if (!active.Add(dictionary))
			return false;
		try
		{
			var type = Resolve(dictionary);
			if (!Symbols.Equals(type, _dictionaryType))
			{
				if (type is null || !_classes.TryGetValue(type.GetMetadataFullName(), out var typedDocument) || typedDocument is null ||
					!Symbols.Equals(type, typedDocument.Class) || !DictionaryExcludes(typedDocument, typedDocument.Root, key, active))
					return false;
			}

			if (dictionary == document.Root && CodeCanSupplyResources(document))
				return false;

			foreach (var property in dictionary.Properties)
			{
				if (IsProperty(property.Key, "MergedDictionaries") && !EntriesExclude(document, Nodes(property.Value), key, active, dictionariesOnly: true))
					return false;
				if (IsProperty(property.Key, "Source") &&
					(property.Value is not ValueNode { Value: string source } || !SourceExcludes(document, source, key, active)))
					return false;
			}

			return EntriesExclude(document, dictionary.CollectionItems, key, active);
		}
		finally
		{
			active.Remove(dictionary);
		}
	}

	bool SourceExcludes(Document document, string source, string key, HashSet<ElementNode> active)
	{
		const string assemblySuffix = ";assembly=";
		if (source.IndexOf(assemblySuffix, StringComparison.Ordinal) is var separator && separator >= 0)
		{
			if (!string.Equals(source.Substring(separator + assemblySuffix.Length), compilation.AssemblyName, StringComparison.Ordinal))
				return false;
			source = source.Substring(0, separator);
		}
		if (!Uri.TryCreate(source, UriKind.Relative, out _))
			return false;
		var path = RDSourceConverter.GetResourcePath(source, document.Item.RelativePath!.Replace('\\', '/'));
		return _paths.TryGetValue(path, out var included) && included is not null &&
			IsOrDerivesFrom(Resolve(included.Root), _dictionaryType) && DictionaryExcludes(included, included.Root, key, active);
	}

	bool EntriesExclude(Document document, IEnumerable<INode> entries, string key, HashSet<ElementNode> active, bool dictionariesOnly = false)
	{
		foreach (var entry in entries)
		{
			output.CancellationToken.ThrowIfCancellationRequested();
			if (entry is not ElementNode element)
				return false;
			if (!dictionariesOnly && element.Properties.TryGetValue(XmlName.xKey, out var declaredKey))
			{
				if (declaredKey is not ValueNode { Value: string literal } || literal == key)
					return false;
			}
			else if (IsOrDerivesFrom(Resolve(element), _dictionaryType))
			{
				if (!DictionaryExcludes(document, element, key, active))
					return false;
			}
			else if (dictionariesOnly || !ImplicitEntryExcludes(document, element, key))
				return false;
		}
		return true;
	}

	bool ImplicitEntryExcludes(Document document, ElementNode element, string key)
	{
		if (!Symbols.Equals(Resolve(element), _styleType))
			return false;
		if (element.Properties.TryGetValue(new XmlName("", "Class"), out _))
			return false;
		var context = new SourceGenContext(null!, compilation, output, xmlns, _types, document.Class ?? Resolve(document.Root)!, null, document.Item, static _ => { });
		try
		{
			return SetPropertyHelpers.GetStyleTargetType(element, context, reportDiagnostics: false) is { IsGenericType: false } target &&
				target.GetMetadataFullName() != key;
		}
		catch (XamlParseException)
		{
			return false; // The XAML generation pipeline reports invalid style target types.
		}
	}

	bool CodeCanSupplyResources(Document document)
	{
		var baseType = Resolve(document.Root);
		if (IsOpaqueResourceOwner(baseType))
			return true;
		if (document.Class is not { } type)
			return document.Root.Properties.ContainsKey(XmlName.xClass);
		if (_opaqueCode.TryGetValue(type, out var opaque))
			return opaque;

		opaque = !Symbols.Equals(type.BaseType, baseType) ||
			IsOrDerivesFrom(baseType, _applicationType) && (HasOpaqueOnStart(type) || HasOpaqueCreateWindow(type)) ||
			type.DeclaringSyntaxReferences.Any(reference =>
				reference.GetSyntax(output.CancellationToken) is TypeDeclarationSyntax declaration &&
				(declaration.DescendantNodes().OfType<IdentifierNameSyntax>().Any(name => name.Identifier.ValueText is "Resources" or "MergedDictionaries") ||
				declaration.Members.OfType<ConstructorDeclarationSyntax>().Any(HasOpaqueConstructor) ||
				inputCompilation.ContainsSyntaxTree(reference.SyntaxTree) && declaration.Members.Any(HasOpaqueInitializer)));
		_opaqueCode.Add(type, opaque);
		return opaque;
	}

	bool IsOpaqueResourceOwner(INamedTypeSymbol? type) => type is not null &&
		!Symbols.Equals(type.ContainingAssembly, _dictionaryType!.ContainingAssembly) &&
		type.AllInterfaces.Any(i => Symbols.Equals(i, _resourcesProvider));

	static bool HasOpaqueInitializer(MemberDeclarationSyntax member) => member switch
	{
		FieldDeclarationSyntax field => field.Declaration.Variables.Any(variable => IsOpaqueInitializer(variable.Initializer)),
		PropertyDeclarationSyntax property => IsOpaqueInitializer(property.Initializer),
		_ => false,
	};

	static bool IsOpaqueInitializer(EqualsValueClauseSyntax? initializer)
		=> initializer is not null && initializer.Value is not LiteralExpressionSyntax;

	bool HasOpaqueOnStart(INamedTypeSymbol app)
	{
		foreach (var member in app.GetMembers("OnStart"))
		{
			if (member is not IMethodSymbol { OverriddenMethod: { } overridden } method ||
				!Symbols.Equals(overridden.ContainingType, _applicationType))
				continue;

			if (method.DeclaringSyntaxReferences.Length != 1 ||
				method.DeclaringSyntaxReferences[0].GetSyntax(output.CancellationToken) is not MethodDeclarationSyntax declaration)
				return true;

			if (declaration.ExpressionBody is { Expression: var expression })
				return !IsBaseOnStartCall(expression);

			return declaration.Body is not { } body || body.Statements.Any(static statement =>
				statement is not (EmptyStatementSyntax or ReturnStatementSyntax { Expression: null }) &&
				(statement is not ExpressionStatementSyntax expressionStatement || !IsBaseOnStartCall(expressionStatement.Expression)));
		}

		return false;
	}

	// Application.OnStart is a no-op; an override can supply resources before deferred pages are created.
	static bool IsBaseOnStartCall(ExpressionSyntax expression) =>
		expression is InvocationExpressionSyntax
		{
			ArgumentList.Arguments.Count: 0,
			Expression: MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax, Name.Identifier.ValueText: "OnStart" }
		};

	bool HasOpaqueCreateWindow(INamedTypeSymbol app)
	{
		foreach (var member in app.GetMembers("CreateWindow"))
		{
			if (member is not IMethodSymbol { OverriddenMethod: { } overridden } method ||
				!Symbols.Equals(overridden.ContainingType, _applicationType))
				continue;

			if (method.DeclaringSyntaxReferences.Length != 1 ||
				method.DeclaringSyntaxReferences[0].GetSyntax(output.CancellationToken) is not MethodDeclarationSyntax declaration ||
				(declaration.Body is null && declaration.ExpressionBody is null))
				return true;

			var model = compilation.GetSemanticModel(declaration.SyntaxTree);
			foreach (var node in declaration.DescendantNodes())
			{
				if (node is InvocationExpressionSyntax ||
					node is BaseObjectCreationExpressionSyntax creation && !IsKnownStartupCreation(creation, model))
					return true;
			}
			return false;
		}

		// The inherited implementation calls a user-supplied IWindowCreator when one is registered.
		return true;
	}

	bool IsKnownStartupCreation(BaseObjectCreationExpressionSyntax creation, SemanticModel model)
	{
		if (creation.Initializer is not null ||
			model.GetSymbolInfo(creation, output.CancellationToken).Symbol is not IMethodSymbol constructor)
			return false;

		var type = constructor.ContainingType;
		if (Symbols.Equals(type, _windowType))
			return creation.ArgumentList is { Arguments.Count: 0 } ||
				creation.ArgumentList is { Arguments.Count: 1 } arguments &&
				arguments.Arguments[0].Expression is BaseObjectCreationExpressionSyntax;

		return IsKnownShellConstructor(constructor);
	}

	bool IsKnownShellConstructor(IMethodSymbol constructor)
	{
		// The stock AppShell constructor only initializes its XAML, which defers page creation.
		var type = constructor.ContainingType;
		return constructor.Parameters.Length == 0 && _shellType is not null && Symbols.Equals(type.BaseType, _shellType) &&
			_classes.TryGetValue(type.GetMetadataFullName(), out var shell) && shell is not null &&
			Symbols.Equals(shell.Class, type) && !CodeCanSupplyResources(shell);
	}

	bool HasOpaqueConstructor(ConstructorDeclarationSyntax constructor)
		=> constructor.Initializer is not null ||
			(constructor.ExpressionBody is { Expression: var expression } && !IsKnownConstructorExpression(expression)) ||
			constructor.Body is { } body && body.Statements.Any(statement =>
				statement is not ExpressionStatementSyntax expressionStatement || !IsKnownConstructorExpression(expressionStatement.Expression));

	bool IsKnownConstructorExpression(ExpressionSyntax expression)
	{
		if (IsInitializeComponent(expression))
			return true;
		if (expression is not AssignmentExpressionSyntax { Right: IdentifierNameSyntax parameter } assignment ||
			!assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) ||
			assignment.Left is not (IdentifierNameSyntax { Identifier.ValueText: "BindingContext" } or
				MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name.Identifier.ValueText: "BindingContext" }))
			return false;

		var model = compilation.GetSemanticModel(expression.SyntaxTree);
		var cancellation = output.CancellationToken;
		return model.GetSymbolInfo(assignment.Left, cancellation).Symbol is IPropertySymbol property &&
			Symbols.Equals(property.ContainingType, _bindableObjectType) &&
			model.GetSymbolInfo(parameter, cancellation).Symbol is IParameterSymbol &&
			model.GetEnclosingSymbol(expression.SpanStart, cancellation)?.ContainingType is { } type &&
			!type.GetMembers("OnBindingContextChanged").OfType<IMethodSymbol>().Any(static method => method.IsOverride) &&
			!type.GetMembers("OnPropertyChanged").OfType<IMethodSymbol>().Any(static method => method.IsOverride) &&
			!type.GetMembers("OnPropertyChanging").OfType<IMethodSymbol>().Any(static method => method.IsOverride);
	}

	static bool IsInitializeComponent(ExpressionSyntax expression)
		=> expression is InvocationExpressionSyntax { ArgumentList.Arguments.Count: 0 } invocation &&
			(invocation.Expression is IdentifierNameSyntax name && name.Identifier.ValueText == "InitializeComponent" ||
			 invocation.Expression is MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } member &&
			 member.Name.Identifier.ValueText == "InitializeComponent");

	INamedTypeSymbol? Resolve(ElementNode element) => Resolve(element.XmlType);
	INamedTypeSymbol? Resolve(XmlType type) => type.TryResolveTypeSymbol(null, compilation, xmlns, _types, out var symbol) ? symbol : null;

	static bool IsOrDerivesFrom(INamedTypeSymbol? type, INamedTypeSymbol? candidate)
	{
		for (; type is not null; type = type.BaseType)
			if (Symbols.Equals(type, candidate))
				return true;
		return false;
	}

	static bool IsProperty(XmlName name, string property)
		=> name.LocalName == property || name.LocalName.EndsWith("." + property, StringComparison.Ordinal);

	static IEnumerable<INode> Nodes(INode node) => node is ListNode list ? list.CollectionItems : new[] { node };
}
