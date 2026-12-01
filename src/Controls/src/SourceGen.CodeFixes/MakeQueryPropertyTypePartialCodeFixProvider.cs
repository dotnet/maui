using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Editing;

namespace Microsoft.Maui.Controls.SourceGen.CodeFixes;

/// <summary>
/// Fixes MAUI1200 by adding the <c>partial</c> modifier to every declaration of a <c>[QueryProperty]</c> type and its containing types.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(MakeQueryPropertyTypePartialCodeFixProvider)), Shared]
public sealed class MakeQueryPropertyTypePartialCodeFixProvider : CodeFixProvider
{
	// Keep in sync with Descriptors.QueryPropertyRequiresReflection and QueryPropertyGenerator.MissingPartialProperty.
	internal const string DiagnosticId = "MAUI1200";
	internal const string MissingPartialProperty = "MissingPartial";
	const string Title = "Make type partial";
	const string GeneratorTypeName = "Microsoft.Maui.Controls.SourceGen.QueryPropertyGenerator";

	public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create(DiagnosticId);

	public override FixAllProvider GetFixAllProvider() => MakePartialFixAllProvider.Instance;

	public override Task RegisterCodeFixesAsync(CodeFixContext context)
	{
		var diagnostic = context.Diagnostics.FirstOrDefault(IsFixable);
		if (diagnostic is not null)
		{
			var document = context.Document;
			context.RegisterCodeFix(
				CodeAction.Create(Title, cancellationToken => MakePartialAsync(document.Project.Solution, [(document, diagnostic)], cancellationToken), nameof(MakeQueryPropertyTypePartialCodeFixProvider)),
				diagnostic);
		}

		return Task.CompletedTask;
	}

	static bool IsFixable(Diagnostic diagnostic) =>
		diagnostic.Id == DiagnosticId && diagnostic.Properties.ContainsKey(MissingPartialProperty);

	static async Task<Solution> MakePartialAsync(Solution solution, IEnumerable<(Document Document, Diagnostic Diagnostic)> diagnostics, CancellationToken cancellationToken)
	{
		// A type and its containing types may be split across several declarations and documents; all of them need the modifier.
		var declarations = new HashSet<SyntaxReference>(SyntaxReferenceComparer.Instance);
		foreach (var (document, diagnostic) in diagnostics)
		{
			if (!IsFixable(diagnostic))
				continue;

			var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
			var semanticModel = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
			if (root?.FindToken(diagnostic.Location.SourceSpan.Start).Parent?.FirstAncestorOrSelf<TypeDeclarationSyntax>() is not { } declaration
				|| semanticModel?.GetDeclaredSymbol(declaration, cancellationToken) is not { } type)
				continue;

			for (INamedTypeSymbol? current = type; current is not null; current = current.ContainingType)
				declarations.UnionWith(current.DeclaringSyntaxReferences);
		}

		var editor = new SolutionEditor(solution);
		foreach (var group in declarations.GroupBy(static reference => reference.SyntaxTree))
		{
			DocumentEditor? documentEditor = null;
			foreach (var reference in group)
			{
				if (await reference.GetSyntaxAsync(cancellationToken).ConfigureAwait(false) is not TypeDeclarationSyntax declaration
					|| declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
					continue;

				if (documentEditor is null)
				{
					var document = solution.GetDocument(group.Key);
					if (document is null or SourceGeneratedDocument)
						throw new InvalidOperationException("Cannot make a generated or unavailable declaration partial.");

					documentEditor = await editor.GetDocumentEditorAsync(document.Id, cancellationToken).ConfigureAwait(false);
				}

				documentEditor.SetModifiers(declaration, documentEditor.Generator.GetModifiers(declaration).WithPartial(true));
			}
		}

		return editor.GetChangedSolution();
	}

	sealed class MakePartialFixAllProvider : FixAllProvider
	{
		public static readonly MakePartialFixAllProvider Instance = new();

		public override IEnumerable<FixAllScope> GetSupportedFixAllScopes() =>
			[FixAllScope.Document, FixAllScope.Project, FixAllScope.Solution];

		public override Task<CodeAction?> GetFixAsync(FixAllContext context) =>
			Task.FromResult<CodeAction?>(CodeAction.Create(
				Title,
				async cancellationToken =>
				{
					IEnumerable<Document> documents = context.Scope switch
					{
						FixAllScope.Document when context.Document is not null => [context.Document],
						FixAllScope.Project => context.Project.Documents,
						FixAllScope.Solution => context.Solution.Projects.SelectMany(static project => project.Documents),
						_ => throw new InvalidOperationException($"Unsupported Fix All scope '{context.Scope}'."),
					};

					// The IDE's Fix All diagnostic provider does not include source-generator diagnostics.
					var diagnostics = new List<(Document, Diagnostic)>();
					foreach (var projectDocuments in documents.GroupBy(static document => document.Project.Id))
					{
						var project = projectDocuments.First().Project;
						if (project.Language != LanguageNames.CSharp)
							continue;

						var generator = project.AnalyzerReferences
							.SelectMany(reference => reference.GetGenerators(LanguageNames.CSharp))
							.FirstOrDefault(candidate => candidate.GetGeneratorType().FullName == GeneratorTypeName);
						if (generator is null)
						{
							if (project.Id == context.Project.Id)
								throw new InvalidOperationException($"Could not find the QueryProperty generator for project '{project.Name}'.");
							continue;
						}

						var compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false)
							?? throw new InvalidOperationException($"Could not get the compilation for project '{project.Name}'.");
						GeneratorDriver driver = CSharpGeneratorDriver.Create([generator], parseOptions: project.ParseOptions as CSharpParseOptions);
						var result = driver.RunGenerators(compilation, cancellationToken).GetRunResult();
						if (result.Results.Single().Exception is { } exception)
							throw new InvalidOperationException($"Could not collect QueryProperty diagnostics for project '{project.Name}'.", exception);

						var documentIds = new HashSet<DocumentId>(projectDocuments.Select(static document => document.Id));
						foreach (var diagnostic in CompilationWithAnalyzers.GetEffectiveDiagnostics(result.Diagnostics, compilation).Where(static diagnostic => !diagnostic.IsSuppressed && IsFixable(diagnostic)))
						{
							var document = diagnostic.Location.SourceTree is { } tree ? project.GetDocument(tree) : null;
							if (document is not null && documentIds.Contains(document.Id))
								diagnostics.Add((document, diagnostic));
						}
					}

					return await MakePartialAsync(context.Solution, diagnostics, cancellationToken).ConfigureAwait(false);
				},
				nameof(MakeQueryPropertyTypePartialCodeFixProvider)));
	}

	sealed class SyntaxReferenceComparer : IEqualityComparer<SyntaxReference>
	{
		public static readonly SyntaxReferenceComparer Instance = new();

		public bool Equals(SyntaxReference? x, SyntaxReference? y) =>
			x?.SyntaxTree == y?.SyntaxTree && x?.Span == y?.Span;

		public int GetHashCode(SyntaxReference obj) => obj.Span.GetHashCode();
	}
}
