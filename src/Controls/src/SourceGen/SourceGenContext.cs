using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.Maui.Controls.SourceGen.TypeConverters;
using Microsoft.Maui.Controls.Xaml;
using static Microsoft.Maui.Controls.SourceGen.NodeSGExtensions;


namespace Microsoft.Maui.Controls.SourceGen;

class SourceGenContext(IndentedTextWriter writer, Compilation compilation, SourceProductionContext sourceProductionContext, AssemblyAttributes assemblyCaches, IDictionary<XmlType, INamedTypeSymbol> typeCache, ITypeSymbol rootType, ITypeSymbol? baseType, ProjectItem projectItem, Action<Diagnostic> diagnosticReporter)
{
	static readonly Action<Diagnostic> s_noOpDiagnosticReporter = static _ => { };
	List<Diagnostic>? _bufferedDiagnostics;
	IDictionary<ElementNode, XDataTypeScope> _xDataTypeScopes = new Dictionary<ElementNode, XDataTypeScope>();
	IDictionary<INode, string> _relativeSourceModes = new Dictionary<INode, string>();
	SourceGenContext? _parentContext;

	internal static SourceGenContext CreateNewForTests(Action<Diagnostic>? diagnosticReporter = null) => new SourceGenContext(
		null!,
		null!,
		default,
		null!,
		new Dictionary<XmlType, INamedTypeSymbol>(),
		null!,
		null,
		null!,
		diagnosticReporter ?? s_noOpDiagnosticReporter);

	public SourceProductionContext SourceProductionContext => sourceProductionContext;
	public IndentedTextWriter Writer => writer;

	public IndentedTextWriter? RefStructWriter { get; set; }

	public Compilation Compilation => compilation;
	public AssemblyAttributes XmlnsCache => assemblyCaches;
	public ITypeSymbol RootType => rootType;
	public IDictionary<XmlType, INamedTypeSymbol> TypeCache => typeCache;
	public IDictionary<INode, object> Values { get; } = new Dictionary<INode, object>();
	public IDictionary<INode, ILocalValue> Variables { get; } = new Dictionary<INode, ILocalValue>();
	public IReadOnlyDictionary<ElementNode, string>? NodeIds { get; set; }
	public bool UseLocalResourceFactories { get; set; }
	GenericResourceLookup? _genericResources;
	/// <summary>The project's Generic.xaml resources, when it has a Generic.xaml.</summary>
	public GenericResourceLookup? GenericResources
	{
		get => _genericResources ?? ParentContext?.GenericResources;
		set => _genericResources = value;
	}
	/// <summary>
	/// When true, <c>{Binding}</c> and <c>{TemplateBinding}</c> extensions whose values are all known at compile time
	/// are not instantiated; the binding is created directly from the XAML property values.
	/// </summary>
	public bool InlineBindingExtensions { get; set; } = true;
	public void ReportDiagnostic(Diagnostic diagnostic)
	{
		if (ParentContext is not null)
		{
			ParentContext.ReportDiagnostic(diagnostic);
			return;
		}

		// Check if this diagnostic should be suppressed based on NoWarn
		if (XamlDiagnosticHelpers.IsSuppressed(ProjectItem?.NoWarn, diagnostic.Id))
			return;

		if (_bufferedDiagnostics is not null)
		{
			_bufferedDiagnostics.Add(diagnostic);
			return;
		}

		ReportDiagnosticCore(diagnostic);
	}

	internal int BufferedDiagnosticCount => _bufferedDiagnostics?.Count ?? 0;

	internal void BeginDiagnosticBuffering()
	{
		if (_bufferedDiagnostics is not null)
			throw new InvalidOperationException("Diagnostic buffering is already active.");

		_bufferedDiagnostics = [];
	}

	internal void FlushBufferedDiagnostics()
	{
		if (_bufferedDiagnostics is null)
			throw new InvalidOperationException("Diagnostic buffering is not active.");

		var diagnostics = _bufferedDiagnostics;
		_bufferedDiagnostics = null;
		foreach (var diagnostic in diagnostics)
			ReportDiagnosticCore(diagnostic);
	}

	internal void DiscardBufferedDiagnostics() => _bufferedDiagnostics = null;

	void ReportDiagnosticCore(Diagnostic diagnostic)
		=> diagnosticReporter(diagnostic);

	public IDictionary<INode, ILocalValue> ServiceProviders { get; } = new Dictionary<INode, ILocalValue>();
	public IDictionary<INode, (ILocalValue namescope, IDictionary<string, ILocalValue> namesInScope)> Scopes = new Dictionary<INode, (ILocalValue, IDictionary<string, ILocalValue>)>();
	public SourceGenContext? ParentContext
	{
		get => _parentContext;
		set
		{
			_parentContext = value;
			if (value is not null)
			{
				foreach (var scope in _xDataTypeScopes)
					value.XDataTypeScopes[scope.Key] = scope.Value;
				_xDataTypeScopes = value.XDataTypeScopes;
				_relativeSourceModes = value.RelativeSourceModes;
			}
		}
	}
	public ITypeSymbol? BaseType { get; } = baseType;
	public IDictionary<INode, ITypeSymbol> Types { get; } = new Dictionary<INode, ITypeSymbol>();
	public IDictionary<INode, string> RelativeSourceModes => _relativeSourceModes;
	public IDictionary<ElementNode, XDataTypeScope> XDataTypeScopes => _xDataTypeScopes;
	public IDictionary<ILocalValue, HashSet<string>> KeysInRD { get; } = new Dictionary<ILocalValue, HashSet<string>>();
	public IDictionary<(ILocalValue, IFieldSymbol?, IPropertySymbol?), ILocalValue> VariablesProperties { get; } = new Dictionary<(ILocalValue, IFieldSymbol?, IPropertySymbol?), ILocalValue>();
	public IList<string> LocalMethods { get; } = new List<string>();
	public ProjectItem ProjectItem { get; } = projectItem;

	public Dictionary<string, int> lastIdForName = [];

	//extension containers brought in scope by a xmlns, keyed by the xmlns uri
	internal Dictionary<string, INamedTypeSymbol[]>? extensionContainersInScope;

	public void AddLocalMethod(string code)
	{
		if (ParentContext != null)
		{
			ParentContext.AddLocalMethod(code);
		}
		else
		{
			LocalMethods.Add(code);
		}
	}

	public IReadOnlyList<(ITypeSymbol Type, int MemberTypes)> TypeDependencies
		=> ParentContext?.TypeDependencies ?? _typeDependencies;

	public void AddTypeDependency(ITypeSymbol type, int memberTypes)
	{
		if (ParentContext is not null)
		{
			ParentContext.AddTypeDependency(type, memberTypes);
			return;
		}

		if (!_typeDependencies.Any(dependency =>
			SymbolEqualityComparer.Default.Equals(dependency.Type, type) && dependency.MemberTypes == memberTypes))
		{
			_typeDependencies.Add((type, memberTypes));
		}
	}

	readonly HashSet<string> _emittedTemplateMethods = new HashSet<string>();
	readonly List<(ITypeSymbol Type, int MemberTypes)> _typeDependencies = new();

	// Reserves a generated DataTemplate LoadTemplate method name once per compilation unit, so a
	// template whose value is set more than once in the same scope (e.g. a `required` property set
	// in the object initializer AND as an assignment) emits the local function only once instead of
	// redeclaring it. Returns true the first time a name is seen, false afterwards. See dotnet/maui#36682.
	public bool TryReserveTemplateMethod(string name)
		=> ParentContext != null ? ParentContext.TryReserveTemplateMethod(name) : _emittedTemplateMethods.Add(name);

	public bool TryGetNodeId(ElementNode node, out string nodeId)
	{
		if (NodeIds != null && NodeIds.TryGetValue(node, out nodeId!))
			return true;

		if (ParentContext != null)
			return ParentContext.TryGetNodeId(node, out nodeId);

		nodeId = string.Empty;
		return false;
	}

	internal Dictionary<ITypeSymbol, KnownSGTypeConverter>? knownSGTypeConverters;
	internal Dictionary<ITypeSymbol, ISGTryTypeConverter>? knownSGTryTypeConverters;
	internal Dictionary<ITypeSymbol, IKnownMarkupValueProvider>? knownSGValueProviders;
	internal Dictionary<ITypeSymbol, ProvideValueDelegate>? knownSGEarlyMarkupExtensions;
	internal Dictionary<ITypeSymbol, ProvideValueDelegate>? knownSGLateMarkupExtensions;

	internal bool TryGetXDataTypeScope(ElementNode node, out XDataTypeScope scope)
		=> XDataTypeScopes.TryGetValue(node, out scope);
}
