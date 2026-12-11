using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.Maui.Controls.SourceGen.CodeFixes;
using Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class MakeQueryPropertyTypePartialCodeFixProviderTests
{
	const string Usings = """
		using Microsoft.Maui.Controls;

		""";

	[Fact]
	public async Task MakesTypePartial()
	{
		await VerifyFix(
			"""
			[QueryProperty(nameof(Value), "value")]
			public sealed class Model
			{
				public string Value { get; set; }
			}
			""",
			"""
			[QueryProperty(nameof(Value), "value")]
			public sealed partial class Model
			{
				public string Value { get; set; }
			}
			""");
	}

	[Fact]
	public async Task MakesRecordPartial()
	{
		await VerifyFix(
			"""
			[QueryProperty(nameof(Value), "value")]
			record Model
			{
				public string Value { get; set; }
			}
			""",
			"""
			[QueryProperty(nameof(Value), "value")]
			partial record Model
			{
				public string Value { get; set; }
			}
			""");
	}

	[Fact]
	public async Task MakesContainingTypesPartial()
	{
		await VerifyFix(
			"""
			public class Outer
			{
				public partial class Middle
				{
					[QueryProperty(nameof(Value), "value")]
					public class Model
					{
						public string Value { get; set; }
					}
				}
			}
			""",
			"""
			public partial class Outer
			{
				public partial class Middle
				{
					[QueryProperty(nameof(Value), "value")]
					public partial class Model
					{
						public string Value { get; set; }
					}
				}
			}
			""");
	}

	[Theory]
	[InlineData(false, FixAllScope.Document)]
	[InlineData(true, FixAllScope.Document)]
	[InlineData(true, FixAllScope.Project)]
	[InlineData(true, FixAllScope.Solution)]
	public async Task MakesTypesPartialInsideGeneratedContainingType(bool fixAll, FixAllScope scope)
	{
		const string source = """
			[QueryProperty(nameof(OuterValue), "outer")]
			public partial class Outer
			{
				public string OuterValue { get; set; }

				[QueryProperty(nameof(Value), "inner")]
				public class Inner
				{
					public string Value { get; set; }
				}

				[QueryProperty(nameof(Value), "second")]
				public class Second
				{
					public string Value { get; set; }
				}
			}
			""";

		var (solution, diagnostics) = await GetDiagnostics(CreateSolution([source]));
		var project = solution.Projects.Single();
		var generated = Assert.Single(await project.GetSourceGeneratedDocumentsAsync(TestContext.Current.CancellationToken));
		Assert.Contains("partial class Outer", (await generated.GetTextAsync(TestContext.Current.CancellationToken)).ToString(), StringComparison.Ordinal);
		var diagnostic = Assert.Single(diagnostics, d => d.GetMessage().Contains("'Outer.Inner'", StringComparison.Ordinal));
		var document = GetDocument(solution, diagnostic);

		var fixedSolution = fixAll
			? await ApplyFixAllAsync(document, scope)
			: await ApplyAsync(Assert.Single(await GetCodeActions(document, diagnostic)));

		var expected = source.Replace("public class Inner", "public partial class Inner", StringComparison.Ordinal);
		if (fixAll)
			expected = expected.Replace("public class Second", "public partial class Second", StringComparison.Ordinal);
		Assert.Equal(Usings + expected, (await fixedSolution.GetDocument(document.Id)!.GetTextAsync(TestContext.Current.CancellationToken)).ToString());

		var (_, remaining) = await GetDiagnostics(fixedSolution);
		Assert.Equal(fixAll ? 0 : 1, remaining.Length);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task MakesTypePartialWhenItHasGeneratedDeclaration(bool fixAll)
	{
		const string source = """
			[QueryProperty(nameof(Value), "value")]
			public class Model
			{
				public string Value { get; set; }
			}
			""";

		var solution = CreateSolution([source]);
		var projectId = solution.Projects.Single().Id;
		solution = solution.WithProjectAnalyzerReferences(projectId, [new QueryPropertyGeneratorReference(new GeneratedModelGenerator().AsSourceGenerator())]);
		var (diagnosticSolution, diagnostics) = await GetDiagnostics(solution);
		var project = diagnosticSolution.GetProject(projectId)!;
		var generated = Assert.Single(await project.GetSourceGeneratedDocumentsAsync(TestContext.Current.CancellationToken));
		Assert.Contains("partial class Model", (await generated.GetTextAsync(TestContext.Current.CancellationToken)).ToString(), StringComparison.Ordinal);
		var document = GetDocument(diagnosticSolution, Assert.Single(diagnostics));

		var fixedSolution = fixAll
			? await ApplyFixAllAsync(document, FixAllScope.Solution)
			: await ApplyAsync(Assert.Single(await GetCodeActions(document, diagnostics[0])));

		Assert.Equal(Usings + source.Replace("public class Model", "public partial class Model", StringComparison.Ordinal),
			(await fixedSolution.GetDocument(document.Id)!.GetTextAsync(TestContext.Current.CancellationToken)).ToString());
		var (_, remaining) = await GetDiagnostics(fixedSolution);
		Assert.Empty(remaining);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SkipsNonPartialGeneratedDeclaration(bool fixAll)
	{
		const string source = """
			public partial class Model
			{
				[QueryProperty(nameof(Value), "value")]
				public class Child
				{
					public string Value { get; set; }
				}
			}

			[QueryProperty(nameof(Value), "value")]
			public class Supported
			{
				public string Value { get; set; }
			}
			""";

		var solution = CreateSolution([source]);
		var projectId = solution.Projects.Single().Id;
		solution = solution.WithProjectAnalyzerReferences(projectId, [new QueryPropertyGeneratorReference(new GeneratedModelGenerator(partial: false).AsSourceGenerator())]);
		var (diagnosticSolution, diagnostics) = await GetDiagnostics(solution);
		var diagnostic = Assert.Single(diagnostics, d => d.GetMessage().Contains("'Model.Child'", StringComparison.Ordinal));
		var document = GetDocument(diagnosticSolution, diagnostic);

		if (!fixAll)
		{
			Assert.Empty(await GetCodeActions(document, diagnostic));
			return;
		}

		var fixedSolution = await ApplyFixAllAsync(document, FixAllScope.Solution);
		var updated = (await fixedSolution.GetDocument(document.Id)!.GetTextAsync(TestContext.Current.CancellationToken)).ToString();
		Assert.Contains("public class Child", updated, StringComparison.Ordinal);
		Assert.Contains("public partial class Supported", updated, StringComparison.Ordinal);
		var (_, remaining) = await GetDiagnostics(fixedSolution);
		Assert.Single(remaining, d => d.GetMessage().Contains("'Model.Child'", StringComparison.Ordinal));
	}

	[Fact]
	public async Task MakesDerivedTypePartial()
	{
		await VerifyFix(
			"""
			[QueryProperty(nameof(Value), "value")]
			public partial class Base
			{
				public string Value { get; set; }
			}

			public class Derived : Base
			{
			}
			""",
			"""
			[QueryProperty(nameof(Value), "value")]
			public partial class Base
			{
				public string Value { get; set; }
			}

			public partial class Derived : Base
			{
			}
			""");
	}

	[Fact]
	public async Task FixAllMakesDerivedTypesPartial()
	{
		await VerifyFix(
			"""
			[QueryProperty(nameof(Value), "value")]
			public partial class Base
			{
				public string Value { get; set; }
			}

			public class First : Base
			{
			}

			public class Second : Base
			{
			}
			""",
			"""
			[QueryProperty(nameof(Value), "value")]
			public partial class Base
			{
				public string Value { get; set; }
			}

			public partial class First : Base
			{
			}

			public partial class Second : Base
			{
			}
			""",
			fixAll: true);
	}

	[Fact]
	public async Task FixAllMakesSharedContainingTypePartialOnce()
	{
		await VerifyFix(
			"""
			public class Outer
			{
				[QueryProperty(nameof(Value), "value")]
				public class First
				{
					public string Value { get; set; }
				}

				[QueryProperty(nameof(Value), "value")]
				public class Second
				{
					public string Value { get; set; }
				}
			}
			""",
			"""
			public partial class Outer
			{
				[QueryProperty(nameof(Value), "value")]
				public partial class First
				{
					public string Value { get; set; }
				}

				[QueryProperty(nameof(Value), "value")]
				public partial class Second
				{
					public string Value { get; set; }
				}
			}
			""",
			fixAll: true);
	}

	[Fact]
	public async Task MakesSplitTypePartialAcrossDocuments()
	{
		await VerifyFix(
			[
				"""
				public partial class Model
				{
				}
				""",
				"""
				[QueryProperty(nameof(Value), "value")]
				public class Model
				{
					public string Value { get; set; }
				}
				""",
			],
			[
				"""
				public partial class Model
				{
				}
				""",
				"""
				[QueryProperty(nameof(Value), "value")]
				public partial class Model
				{
					public string Value { get; set; }
				}
				""",
			]);
	}

	[Fact]
	public async Task MakesSplitContainingTypePartialAcrossDocuments()
	{
		await VerifyFix(
			[
				"""
				public class Outer
				{
					[QueryProperty(nameof(Value), "value")]
					public class Model
					{
						public string Value { get; set; }
					}
				}
				""",
				"""
				public partial class Outer
				{
				}
				""",
				"""
				public class Outer
				{
				}
				""",
			],
			[
				"""
				public partial class Outer
				{
					[QueryProperty(nameof(Value), "value")]
					public partial class Model
					{
						public string Value { get; set; }
					}
				}
				""",
				"""
				public partial class Outer
				{
				}
				""",
				"""
				public partial class Outer
				{
				}
				""",
			]);
	}

	[Fact]
	public async Task FixAllMakesTypesPartialAcrossDocuments()
	{
		await VerifyFix(
			[
				"""
				public class Outer
				{
					[QueryProperty(nameof(Value), "value")]
					public class First
					{
						public string Value { get; set; }
					}
				}
				""",
				"""
				public partial class Outer
				{
					[QueryProperty(nameof(Value), "value")]
					public class Second
					{
						public string Value { get; set; }
					}
				}
				""",
			],
			[
				"""
				public partial class Outer
				{
					[QueryProperty(nameof(Value), "value")]
					public partial class First
					{
						public string Value { get; set; }
					}
				}
				""",
				"""
				public partial class Outer
				{
					[QueryProperty(nameof(Value), "value")]
					public partial class Second
					{
						public string Value { get; set; }
					}
				}
				""",
			],
			fixAll: true);
	}

	[Theory]
	[InlineData(FixAllScope.Document)]
	[InlineData(FixAllScope.Project)]
	[InlineData(FixAllScope.Solution)]
	public async Task FixAllRespectsScopeAcrossProjects(FixAllScope scope)
	{
		const string selectedDeclaration = """
			public partial class Outer
			{
				[QueryProperty(nameof(Value), "value")]
				public partial class First
				{
					public string Value { get; set; }
				}
			}
			""";
		const string splitDeclaration = """
			public class Outer
			{
				public class First
				{
				}
			}
			""";
		const string fixedSplitDeclaration = """
			public partial class Outer
			{
				public partial class First
				{
				}
			}
			""";
		const string otherDocument = """
			[QueryProperty(nameof(Value), "value")]
			public class Second
			{
				public string Value { get; set; }
			}
			""";
		const string fixedOtherDocument = """
			[QueryProperty(nameof(Value), "value")]
			public partial class Second
			{
				public string Value { get; set; }
			}
			""";
		const string otherProject = """
			[QueryProperty(nameof(Value), "value")]
			public class Third
			{
				public string Value { get; set; }
			}
			""";
		const string fixedOtherProject = """
			[QueryProperty(nameof(Value), "value")]
			public partial class Third
			{
				public string Value { get; set; }
			}
			""";

		var (solution, diagnostics) = await GetDiagnostics(CreateSolution(
			[
				[selectedDeclaration, splitDeclaration, otherDocument],
				[otherProject],
			]));
		Assert.Equal(3, diagnostics.Length);
		var selectedDiagnostic = Assert.Single(diagnostics, d => d.Location.GetLineSpan().Path == "Project0/Model0.cs");
		var fixedSolution = await ApplyFixAllAsync(GetDocument(solution, selectedDiagnostic), scope);

		async Task VerifyDocument(string path, string expected) =>
			Assert.Equal(Usings + expected, (await fixedSolution.Projects.SelectMany(p => p.Documents).Single(d => d.FilePath == path).GetTextAsync()).ToString());

		await VerifyDocument("Project0/Model0.cs", selectedDeclaration);
		await VerifyDocument("Project0/Model1.cs", fixedSplitDeclaration);
		await VerifyDocument("Project0/Model2.cs", scope == FixAllScope.Document ? otherDocument : fixedOtherDocument);
		await VerifyDocument("Project1/Model0.cs", scope == FixAllScope.Solution ? fixedOtherProject : otherProject);

		var (_, remaining) = await GetDiagnostics(fixedSolution);
		Assert.Equal(scope switch
		{
			FixAllScope.Document => 2,
			FixAllScope.Project => 1,
			FixAllScope.Solution => 0,
			_ => throw new ArgumentOutOfRangeException(nameof(scope)),
		}, remaining.Length);
	}

	[Fact]
	public async Task FixAllHandlesDocumentsWithoutFilePaths()
	{
		const string selected = """
			[QueryProperty(nameof(Value), "value")]
			public class First
			{
				public string Value { get; set; }
			}
			""";
		const string other = """
			[QueryProperty(nameof(Value), "value")]
			public class Second
			{
				public string Value { get; set; }
			}
			""";
		var solution = CreateSolution([selected, other]);
		var documents = solution.Projects.Single().Documents.ToArray();
		foreach (var document in documents)
			solution = solution.WithDocumentFilePath(document.Id, null);
		var (diagnosticSolution, diagnostics) = await GetDiagnostics(solution);
		Assert.Equal(2, diagnostics.Length);
		var selectedDocument = diagnosticSolution.GetDocument(documents[0].Id)!;
		var selectedTree = await selectedDocument.GetSyntaxTreeAsync(TestContext.Current.CancellationToken);
		Assert.Contains(diagnostics, d => d.Location.SourceTree == selectedTree);

		var fixedSolution = await ApplyFixAllAsync(selectedDocument, FixAllScope.Document);
		Assert.Contains("public partial class First", (await fixedSolution.GetDocument(documents[0].Id)!.GetTextAsync(TestContext.Current.CancellationToken)).ToString(), StringComparison.Ordinal);
		Assert.Equal(Usings + other, (await fixedSolution.GetDocument(documents[1].Id)!.GetTextAsync(TestContext.Current.CancellationToken)).ToString());
	}

	[Fact]
	public async Task FixAllSkipsSuppressedDiagnostics()
	{
		const string active = """
			[QueryProperty(nameof(Value), "value")]
			public class Active
			{
				public string Value { get; set; }
			}
			""";
		const string suppressedDocument = """
			#pragma warning disable MAUI1200
			[QueryProperty(nameof(Value), "value")]
			public class SuppressedDocument
			{
				public string Value { get; set; }
			}
			#pragma warning restore MAUI1200
			""";
		const string suppressedProject = """
			[QueryProperty(nameof(Value), "value")]
			public class SuppressedProject
			{
				public string Value { get; set; }
			}
			""";

		var solution = CreateSolution([[active, suppressedDocument], [suppressedProject]]);
		var project = solution.Projects.Last();
		var options = project.CompilationOptions!;
		solution = solution.WithProjectCompilationOptions(project.Id,
			options.WithSpecificDiagnosticOptions(options.SpecificDiagnosticOptions.SetItem("MAUI1200", ReportDiagnostic.Suppress)));
		var (diagnosticSolution, diagnostics) = await GetDiagnostics(solution);
		var selected = Assert.Single(diagnostics, d => d.Location.GetLineSpan().Path == "Project0/Model0.cs");
		var fixedSolution = await ApplyFixAllAsync(GetDocument(diagnosticSolution, selected), FixAllScope.Solution);
		var documents = fixedSolution.Projects.SelectMany(p => p.Documents).ToDictionary(d => d.FilePath!);
		Assert.Contains("public partial class Active", (await documents["Project0/Model0.cs"].GetTextAsync(TestContext.Current.CancellationToken)).ToString(), StringComparison.Ordinal);
		Assert.Equal(Usings + suppressedDocument, (await documents["Project0/Model1.cs"].GetTextAsync(TestContext.Current.CancellationToken)).ToString());
		Assert.Equal(Usings + suppressedProject, (await documents["Project1/Model0.cs"].GetTextAsync(TestContext.Current.CancellationToken)).ToString());
	}

	[Fact]
	public async Task FixAllReportsMissingGeneratorInSelectedProject()
	{
		const string source = """
			[QueryProperty(nameof(Value), "value")]
			public class Model
			{
				public string Value { get; set; }
			}
			""";

		var (solution, diagnostics) = await GetDiagnostics(CreateSolution([source]));
		var document = GetDocument(solution, Assert.Single(diagnostics));
		solution = solution.WithProjectAnalyzerReferences(document.Project.Id, []);
		var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
			ApplyFixAllAsync(solution.GetDocument(document.Id)!, FixAllScope.Document));
		Assert.Contains("Could not find the QueryProperty generator", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task SolutionFixAllSkipsProjectsWithoutGenerator()
	{
		const string selected = """
			[QueryProperty(nameof(Value), "value")]
			public class Selected
			{
				public string Value { get; set; }
			}
			""";
		const string other = """
			[QueryProperty(nameof(Value), "value")]
			public class Other
			{
				public string Value { get; set; }
			}
			""";

		var solution = CreateSolution([[selected], [other]]);
		var otherProject = solution.Projects.Last();
		solution = solution.WithProjectAnalyzerReferences(otherProject.Id, []);
		var (diagnosticSolution, diagnostics) = await GetDiagnostics(solution);
		var diagnostic = Assert.Single(diagnostics, d => d.Location.GetLineSpan().Path == "Project0/Model0.cs");
		var fixedSolution = await ApplyFixAllAsync(GetDocument(diagnosticSolution, diagnostic), FixAllScope.Solution);
		var documents = fixedSolution.Projects.SelectMany(p => p.Documents).ToDictionary(d => d.FilePath!);
		Assert.Contains("public partial class Selected", (await documents["Project0/Model0.cs"].GetTextAsync(TestContext.Current.CancellationToken)).ToString(), StringComparison.Ordinal);
		Assert.Equal(Usings + other, (await documents["Project1/Model0.cs"].GetTextAsync(TestContext.Current.CancellationToken)).ToString());
	}

	[Theory]
	[InlineData("""
		[QueryProperty(nameof(Value), "value")]
		public partial class Model
		{
			public string Value { get; init; }
		}
		""")]
	[InlineData("""
		[QueryProperty(nameof(Value), "value")]
		public class Model
		{
			public string Value { get; init; }
		}
		""")]
	[InlineData("""
		public class Outer
		{
			[QueryProperty(nameof(Value), "value")]
			public class Model
			{
				public string Value { get; init; }
			}
		}
		""")]
	[InlineData("""
		[QueryProperty(nameof(Value), "value")]
		public class Model<T>
		{
			public T Value { get; set; }
		}
		""")]
	[InlineData("""
		[System.Obsolete("", error: true)]
		[QueryProperty(nameof(Value), "value")]
		public class Model
		{
			public string Value { get; set; }
		}
		""")]
	public async Task DoesNotOfferFixWhenAnotherReasonBlocksGeneration(string source)
	{
		var (solution, diagnostics) = await GetDiagnostics(CreateSolution([source]));

		var diagnostic = Assert.Single(diagnostics, d => d.Id == "MAUI1200");
		Assert.DoesNotContain("not partial", diagnostic.GetMessage(), StringComparison.Ordinal);
		Assert.Empty(await GetCodeActions(GetDocument(solution, diagnostic), diagnostic));
	}

	static Task VerifyFix(string source, string expected, bool fixAll = false) =>
		VerifyFix([source], [expected], fixAll);

	static async Task VerifyFix(string[] sources, string[] expected, bool fixAll = false)
	{
		var (solution, diagnostics) = await GetDiagnostics(CreateSolution(sources));
		Assert.NotEmpty(diagnostics);
		Assert.All(diagnostics, d => Assert.Equal("MAUI1200", d.Id));

		Solution fixedSolution;
		if (fixAll)
		{
			Assert.True(diagnostics.Length > 1);
			var document = GetDocument(solution, diagnostics[0]);
			fixedSolution = await ApplyFixAllAsync(document, FixAllScope.Solution);
		}
		else
		{
			var diagnostic = Assert.Single(diagnostics);
			var action = Assert.Single(await GetCodeActions(GetDocument(solution, diagnostic), diagnostic));
			Assert.Equal("Make type partial", action.Title);
			fixedSolution = await ApplyAsync(action);
		}

		var documents = fixedSolution.Projects.Single().Documents.OrderBy(d => d.Name, StringComparer.Ordinal).ToArray();
		Assert.Equal(expected.Length, documents.Length);
		for (var i = 0; i < expected.Length; i++)
			Assert.Equal(Usings + expected[i], (await documents[i].GetTextAsync()).ToString());

		var (_, remaining) = await GetDiagnostics(fixedSolution);
		Assert.Empty(remaining);
	}

	static Solution CreateSolution(string[] sources) => CreateSolution([sources]);

	static Solution CreateSolution(string[][] sourcesByProject)
	{
		var solution = new AdhocWorkspace().CurrentSolution;
		for (var projectIndex = 0; projectIndex < sourcesByProject.Length; projectIndex++)
		{
			var compilation = SourceGeneratorDriver.CreateMauiCompilation($"QueryPartialFixTests{Guid.NewGuid():N}");
			var projectId = ProjectId.CreateNewId();
			var project = solution
				.AddProject(projectId, $"Project{projectIndex}", compilation.AssemblyName!, LanguageNames.CSharp)
				.GetProject(projectId)!
				.WithCompilationOptions(compilation.Options)
				.WithParseOptions(new CSharpParseOptions(LanguageVersion.Preview))
				.WithMetadataReferences(compilation.References)
				.WithAnalyzerReferences([new QueryPropertyGeneratorReference()]);
			var sources = sourcesByProject[projectIndex];
			for (var i = 0; i < sources.Length; i++)
				project = project.AddDocument($"Model{i}.cs", Usings + sources[i], filePath: $"Project{projectIndex}/Model{i}.cs").Project;
			solution = project.Solution;
		}
		return solution;
	}

	static async Task<(Solution Solution, ImmutableArray<Diagnostic> Diagnostics)> GetDiagnostics(Solution solution)
	{
		var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
		foreach (var project in solution.Projects)
		{
			var compilation = await project.GetCompilationAsync();
			GeneratorDriver driver = CSharpGeneratorDriver.Create([new QueryPropertyGenerator().AsSourceGenerator()]);
			diagnostics.AddRange(driver.RunGenerators(compilation!).GetRunResult().Diagnostics);
		}
		return (solution, diagnostics.ToImmutable());
	}

	static async Task<List<CodeAction>> GetCodeActions(Document document, Diagnostic diagnostic)
	{
		var actions = new List<CodeAction>();
		var context = new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), CancellationToken.None);
		await new MakeQueryPropertyTypePartialCodeFixProvider().RegisterCodeFixesAsync(context);
		return actions;
	}

	static Document GetDocument(Solution solution, Diagnostic diagnostic) =>
		(diagnostic.Location.SourceTree is { } tree ? solution.GetDocument(tree) : null)
		?? solution.Projects.SelectMany(p => p.Documents).Single(d => d.FilePath == diagnostic.Location.GetLineSpan().Path);

	static async Task<Solution> ApplyFixAllAsync(Document document, FixAllScope scope)
	{
		var provider = new MakeQueryPropertyTypePartialCodeFixProvider();
		var context = new FixAllContext(
			document,
			provider,
			scope,
			nameof(MakeQueryPropertyTypePartialCodeFixProvider),
			provider.FixableDiagnosticIds,
			new EmptyDiagnosticProvider(),
			CancellationToken.None);
		var action = await provider.GetFixAllProvider().GetFixAsync(context);
		return await ApplyAsync(action!);
	}

	static async Task<Solution> ApplyAsync(CodeAction action) =>
		Assert.Single((await action.GetOperationsAsync(CancellationToken.None)).OfType<ApplyChangesOperation>()).ChangedSolution;

	sealed class QueryPropertyGeneratorReference(ISourceGenerator? additionalGenerator = null) : AnalyzerReference
	{
		static readonly ImmutableArray<ISourceGenerator> Generators = [new QueryPropertyGenerator().AsSourceGenerator()];
		readonly ImmutableArray<ISourceGenerator> _generators = additionalGenerator is null ? Generators : Generators.Add(additionalGenerator);

		public override string? FullPath => null;
		public override object Id => nameof(QueryPropertyGeneratorReference);
		public override ImmutableArray<DiagnosticAnalyzer> GetAnalyzers(string language) => [];
		public override ImmutableArray<DiagnosticAnalyzer> GetAnalyzersForAllLanguages() => [];
		public override ImmutableArray<ISourceGenerator> GetGenerators(string language) =>
			language == LanguageNames.CSharp ? _generators : [];
		public override ImmutableArray<ISourceGenerator> GetGeneratorsForAllLanguages() => _generators;
	}

	sealed class GeneratedModelGenerator(bool partial = true) : IIncrementalGenerator
	{
		public void Initialize(IncrementalGeneratorInitializationContext context) =>
			context.RegisterPostInitializationOutput(context =>
				context.AddSource("GeneratedModel.g.cs", partial ? "public partial class Model { }" : "public class Model { }"));
	}

	sealed class EmptyDiagnosticProvider : FixAllContext.DiagnosticProvider
	{
		public override Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
			Task.FromResult<IEnumerable<Diagnostic>>([]);
		public override Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken cancellationToken) =>
			Task.FromResult<IEnumerable<Diagnostic>>([]);
		public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken cancellationToken) => Task.FromResult<IEnumerable<Diagnostic>>([]);
	}
}
