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
			var provider = new MakeQueryPropertyTypePartialCodeFixProvider();
			var document = GetDocument(solution, diagnostics[0]);
			var context = new FixAllContext(
				document,
				provider,
				FixAllScope.Solution,
				nameof(MakeQueryPropertyTypePartialCodeFixProvider),
				provider.FixableDiagnosticIds,
				new FixedDiagnosticProvider(diagnostics),
				CancellationToken.None);
			var action = await provider.GetFixAllProvider().GetFixAsync(context);
			fixedSolution = await ApplyAsync(action!);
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

	static Solution CreateSolution(string[] sources)
	{
		var compilation = SourceGeneratorDriver.CreateMauiCompilation($"QueryPartialFixTests{Guid.NewGuid():N}");
		var project = new AdhocWorkspace()
			.AddProject(compilation.AssemblyName!, LanguageNames.CSharp)
			.WithCompilationOptions(compilation.Options)
			.WithParseOptions(new CSharpParseOptions(LanguageVersion.Preview))
			.WithMetadataReferences(compilation.References);
		for (var i = 0; i < sources.Length; i++)
			project = project.AddDocument($"Model{i}.cs", Usings + sources[i], filePath: $"Model{i}.cs").Project;
		return project.Solution;
	}

	static async Task<(Solution Solution, ImmutableArray<Diagnostic> Diagnostics)> GetDiagnostics(Solution solution)
	{
		var compilation = await solution.Projects.Single().GetCompilationAsync();
		GeneratorDriver driver = CSharpGeneratorDriver.Create([new QueryPropertyGenerator().AsSourceGenerator()]);
		var diagnostics = driver.RunGenerators(compilation!).GetRunResult().Diagnostics;
		return (solution, diagnostics);
	}

	static async Task<List<CodeAction>> GetCodeActions(Document document, Diagnostic diagnostic)
	{
		var actions = new List<CodeAction>();
		var context = new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), CancellationToken.None);
		await new MakeQueryPropertyTypePartialCodeFixProvider().RegisterCodeFixesAsync(context);
		return actions;
	}

	static Document GetDocument(Solution solution, Diagnostic diagnostic) =>
		solution.Projects.Single().Documents.Single(d => d.FilePath == diagnostic.Location.GetLineSpan().Path);

	static async Task<Solution> ApplyAsync(CodeAction action) =>
		Assert.Single((await action.GetOperationsAsync(CancellationToken.None)).OfType<ApplyChangesOperation>()).ChangedSolution;

	sealed class FixedDiagnosticProvider(ImmutableArray<Diagnostic> diagnostics) : FixAllContext.DiagnosticProvider
	{
		public override Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken cancellationToken) => Task.FromResult<IEnumerable<Diagnostic>>(diagnostics);
		public override Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken cancellationToken) =>
			Task.FromResult(diagnostics.Where(d => d.Location.GetLineSpan().Path == document.FilePath));
		public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken cancellationToken) => Task.FromResult<IEnumerable<Diagnostic>>([]);
	}
}
