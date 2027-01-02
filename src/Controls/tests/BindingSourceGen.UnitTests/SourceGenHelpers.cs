using System.Collections.Immutable;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.BindingSourceGen;
using Xunit;


internal record CodeGeneratorResult(
	Dictionary<string, string> GeneratedFiles,
	ImmutableArray<Diagnostic> SourceCompilationDiagnostics,
	ImmutableArray<Diagnostic> SourceGeneratorDiagnostics,
	ImmutableArray<Diagnostic> GeneratedCodeCompilationDiagnostics,
	Compilation GeneratedCompilation,
	BindingInvocationDescription? Binding);

internal static class SourceGenHelpers
{
	internal const string BindingGeneratedSourceHintNamePrefix = "BindingSourceGen-";

	private static readonly CSharpParseOptions ParseOptions = new CSharpParseOptions(LanguageVersion.Preview).WithFeatures(
				[new KeyValuePair<string, string>("InterceptorsNamespaces", "Microsoft.Maui.Controls.Generated")]);

	internal static List<string> StepsForComparison = [TrackingNames.Bindings, TrackingNames.BindingsWithDiagnostics];

	internal static CSharpGeneratorDriver CreateDriver(IEnumerable<ISourceGenerator> generators, CSharpParseOptions? parseOptions = null)
	{
		return CSharpGeneratorDriver.Create(
			generators: generators,
			driverOptions: new GeneratorDriverOptions(disabledOutputs: IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true),
			parseOptions: parseOptions ?? ParseOptions);
	}

	internal static CodeGeneratorResult Run(string source)
	{
		return Run(source, new[] { new BindingSourceGenerator() });
	}

	internal static CodeGeneratorResult Run(Dictionary<string, string> sources)
	{
		return Run(CreateCompilation(sources), new[] { new BindingSourceGenerator() });
	}

	internal static string GetGeneratedBindingSource(CodeGeneratorResult result)
	{
		return GetGeneratedBindingFile(result).Value;
	}

	internal static KeyValuePair<string, string> GetGeneratedBindingFile(CodeGeneratorResult result)
	{
		return result.GeneratedFiles.Single(source => source.Key.StartsWith(BindingGeneratedSourceHintNamePrefix, StringComparison.Ordinal));
	}

	internal static string GetStableBindingId(BindingInvocationDescription? binding)
	{
		Assert.NotNull(binding);
		Assert.NotNull(binding.SimpleLocation);

		return ComputeStableHash($"{binding.SimpleLocation.FilePath}|{binding.SimpleLocation.Line}|{binding.SimpleLocation.Column}");
	}

	private static string ComputeStableHash(string text)
	{
		const ulong offsetBasis = 14695981039346656037;
		const ulong prime = 1099511628211;

		unchecked
		{
			var hash = offsetBasis;
			foreach (var character in text)
			{
				hash ^= character;
				hash *= prime;
			}

			return hash.ToString("x16");
		}
	}

	internal static CodeGeneratorResult Run(string source, IEnumerable<IIncrementalGenerator> generators)
	{
		// Function assumes the first generator in a list is BindingSourceGenerator
		Assert.NotEmpty(generators);
		Assert.IsType<BindingSourceGenerator>(generators.First());

		return Run(CreateCompilation(source), generators);
	}

	private static CodeGeneratorResult Run(Compilation inputCompilation, IEnumerable<IIncrementalGenerator> generators)
	{
		var driver = CreateDriver(generators.Select(g => g.AsSourceGenerator()), (CSharpParseOptions?)inputCompilation.SyntaxTrees.FirstOrDefault()?.Options);

		var result = driver.RunGeneratorsAndUpdateCompilation(inputCompilation, out Compilation compilation, out _).GetRunResult().Results.FirstOrDefault();
		var generatedCode = result.GeneratedSources.FirstOrDefault().SourceText.ToString();

		var trackedSteps = result.TrackedSteps;
		var resultBinding = trackedSteps.TryGetValue("Bindings", out ImmutableArray<IncrementalGeneratorRunStep> value)
			? (BindingInvocationDescription)value[0].Outputs[0].Value
			: null;

		return new CodeGeneratorResult(
			GeneratedFiles: result.GeneratedSources.ToDictionary(source => source.HintName, source => source.SourceText.ToString()),
			SourceCompilationDiagnostics: inputCompilation.GetDiagnostics(),
			SourceGeneratorDiagnostics: result.Diagnostics,
			GeneratedCodeCompilationDiagnostics: compilation.GetDiagnostics(),
			GeneratedCompilation: compilation,
			Binding: resultBinding);
	}

	internal static CodeGeneratorResult RunWithMemorySafetyRules(string source, bool updatedMemorySafetyRules, bool allowUnsafe)
	{
		var parseOptions = updatedMemorySafetyRules
			? ParseOptions.WithFeatures(ParseOptions.Features.Append(new KeyValuePair<string, string>("updated-memory-safety-rules", "")))
			: ParseOptions;
		var compilation = CreateCompilationFromSyntaxTrees([CSharpSyntaxTree.ParseText(source, parseOptions, path: @"Path\To\Program.cs")]);
		compilation = compilation.WithOptions(((CSharpCompilationOptions)compilation.Options)
			.WithOutputKind(OutputKind.DynamicallyLinkedLibrary)
			.WithAllowUnsafe(allowUnsafe));

		return Run(compilation, new[] { new BindingSourceGenerator() });
	}

	private static CSharpCompilation CreateCompilationFromSyntaxTrees(List<SyntaxTree> syntaxTrees)
		=> CSharpCompilation.Create("compilation",
			syntaxTrees,
			[
				MetadataReference.CreateFromFile(typeof(Microsoft.Maui.Controls.BindableObject).GetTypeInfo().Assembly.Location),
				MetadataReference.CreateFromFile(typeof(INotifyPropertyChanged).GetTypeInfo().Assembly.Location),
				MetadataReference.CreateFromFile(typeof(object).GetTypeInfo().Assembly.Location),
				MetadataReference.CreateFromFile(AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName("System.Runtime")).Location),
			],
			new CSharpCompilationOptions(OutputKind.ConsoleApplication)
			.WithNullableContextOptions(NullableContextOptions.Enable));


	internal static Compilation CreateCompilation(string source)
	{
		return CreateCompilationFromSyntaxTrees([CSharpSyntaxTree.ParseText(source, ParseOptions, path: @"Path\To\Program.cs")]);
	}

	internal static Compilation CreateCompilation(Dictionary<string, string> sources)
	{
		var syntaxTrees = sources.Select(s => CSharpSyntaxTree.ParseText(s.Value, ParseOptions, path: s.Key)).ToList();
		return CreateCompilationFromSyntaxTrees(syntaxTrees);
	}
}
