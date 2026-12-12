using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.Maui.Controls.SourceGen;

using static Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen.SourceGeneratorDriver;

namespace Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;

static class Program
{
	static void Main(string[] args)
	{
		if (args.Length > 0 && args[0] == "--sibling-assignment")
		{
			SiblingAssignmentHarness.Run();
			return;
		}

		var job = Job.Default
			.WithId("SourceGen")
			.WithLaunchCount(3)
			.WithWarmupCount(10)
			.WithIterationCount(15)
			.WithArguments(
			[
				new MsBuildArgument("/p:IncludeAndroidTargetFrameworks=false"),
				new MsBuildArgument("/p:IncludeIosTargetFrameworks=false"),
				new MsBuildArgument("/p:IncludeMacCatalystTargetFrameworks=false"),
				new MsBuildArgument("/p:IncludeWindowsTargetFrameworks=false"),
			]);
		BenchmarkSwitcher
			.FromAssembly(typeof(Program).Assembly)
			.Run(args, ManualConfig.Create(DefaultConfig.Instance).AddJob(job));
	}
}

[MemoryDiagnoser]
[MinColumn, MaxColumn, MeanColumn, MedianColumn]
public class XamlGeneratorBenchmarks
{
	const int FileCount = 24;
	const int ElementsPerFile = 32;

	Compilation _compilation = null!;
	GeneratorDriver _unchangedDriver = null!;
	GeneratorDriver _xamlEditDriver = null!;
	GeneratorDriver _bodyEditDriver = null!;
	GeneratorDriver _signatureEditDriver = null!;
	GeneratorDriver _inheritedDataTypeDriver = null!;
	AdditionalFile[] _files = null!;
	AdditionalFile[] _inheritedDataTypeFiles = null!;
	AdditionalFile _currentXamlFile = null!;
	Compilation _currentBodyCompilation = null!;
	Compilation _currentSignatureCompilation = null!;
	bool _bodyUpdated;
	bool _signatureAdded;

	[GlobalSetup]
	public void Setup()
	{
		_files = Enumerable.Range(0, FileCount)
			.Select(index => CreateXamlFile(index, "Initial"))
			.ToArray();
		_inheritedDataTypeFiles = Enumerable.Range(0, FileCount)
			.Select(CreateInheritedDataTypeXamlFile)
			.ToArray();
		var helperTree = CSharpSyntaxTree.ParseText(
			"public class Helper { public void Work() { var value = 1; } }",
			path: "Helper.cs");
		var pageTree = CSharpSyntaxTree.ParseText(
			string.Concat(Enumerable.Range(0, FileCount)
				.Select(index => $"namespace Test {{ public partial class Page{index} {{ }} }}"))
				+ " namespace Test { public sealed class ViewModel { public string Name { get; set; } = \"Name\"; } }",
			path: "Pages.cs");
		_compilation = CreateMauiCompilation().AddSyntaxTrees(helperTree, pageTree);

		_unchangedDriver = CreateDriver(_files).RunGenerators(_compilation);
		_xamlEditDriver = CreateDriver(_files).RunGenerators(_compilation);
		_bodyEditDriver = CreateDriver(_files).RunGenerators(_compilation);
		_signatureEditDriver = CreateDriver(_files).RunGenerators(_compilation);
		_inheritedDataTypeDriver = CreateDriver(_inheritedDataTypeFiles).RunGenerators(_compilation);
		_currentXamlFile = _files[0];
		_currentBodyCompilation = _compilation;
		_currentSignatureCompilation = _compilation;
	}

	[Benchmark(Baseline = true)]
	public void Cold()
		=> _ = CreateDriver(_files).RunGenerators(_compilation).GetRunResult();

	[Benchmark]
	public void ColdWithInheritedXDataType()
		=> _ = CreateDriver(_inheritedDataTypeFiles).RunGenerators(_compilation).GetRunResult();

	[Benchmark]
	public void Unchanged()
	{
		_unchangedDriver = _unchangedDriver.RunGenerators(_compilation);
		_ = _unchangedDriver.GetRunResult();
	}

	[Benchmark]
	public void SingleXamlPropertyEdit()
	{
		var replacement = CreateXamlFile(0, ReferenceEquals(_currentXamlFile, _files[0]) ? "Updated" : "Initial");
		_xamlEditDriver = _xamlEditDriver
			.ReplaceAdditionalText(_currentXamlFile.Text, replacement.Text)
			.RunGenerators(_compilation);
		_currentXamlFile = replacement;
		_ = _xamlEditDriver.GetRunResult();
	}

	[Benchmark]
	public void CSharpMethodBodyEdit()
	{
		_bodyUpdated = !_bodyUpdated;
		var replacement = CSharpSyntaxTree.ParseText(
			$"public class Helper {{ public void Work() {{ var value = {(_bodyUpdated ? 2 : 1)}; }} }}",
			path: "Helper.cs");
		_currentBodyCompilation = _currentBodyCompilation.ReplaceSyntaxTree(
			_currentBodyCompilation.SyntaxTrees.Single(tree => tree.FilePath == "Helper.cs"),
			replacement);
		_bodyEditDriver = _bodyEditDriver.RunGenerators(_currentBodyCompilation);
		_ = _bodyEditDriver.GetRunResult();
	}

	[Benchmark]
	public void CSharpSignatureEdit()
	{
		_signatureAdded = !_signatureAdded;
		var replacement = CSharpSyntaxTree.ParseText(
			$"public class Helper {{ public void Work() {{ var value = 1; }} {(_signatureAdded ? "public void Added() { }" : "")} }}",
			path: "Helper.cs");
		_currentSignatureCompilation = _currentSignatureCompilation.ReplaceSyntaxTree(
			_currentSignatureCompilation.SyntaxTrees.Single(tree => tree.FilePath == "Helper.cs"),
			replacement);
		_signatureEditDriver = _signatureEditDriver.RunGenerators(_currentSignatureCompilation);
		_ = _signatureEditDriver.GetRunResult();
	}

	[GlobalCleanup]
	public void Cleanup()
	{
		Validate(_unchangedDriver);
		Validate(_xamlEditDriver);
		Validate(_bodyEditDriver);
		Validate(_signatureEditDriver);
		Validate(_inheritedDataTypeDriver);
	}

	static GeneratorDriver CreateDriver(AdditionalFile[] files)
		=> CSharpGeneratorDriver.Create(
				[new XamlGenerator().AsSourceGenerator()],
				driverOptions: new GeneratorDriverOptions(
					IncrementalGeneratorOutputKind.None,
					trackIncrementalGeneratorSteps: true))
			.AddAdditionalTexts([.. files.Select(static file => file.Text)])
			.WithUpdatedAnalyzerConfigOptions(new OptionsProvider(files));

	static AdditionalFile CreateXamlFile(int index, string text)
		=> new(
			ToAdditionalText($"Page{index}.xaml",
				$$"""
				<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				             x:Class="Test.Page{{index}}">
					<VerticalStackLayout>
						{{string.Concat(Enumerable.Range(0, ElementsPerFile).Select(child => $"\n\t\t\t\t<Label Text=\"{(child == 0 ? text : "Unchanged")}\" />"))}}
						<Button Text="End" />
					</VerticalStackLayout>
				</ContentPage>
				"""),
			"Xaml",
			$"Page{index}.xaml",
			$"Page{index}.xaml",
			$"Test.Page{index}.xaml",
			"net12.0",
			null);

	static AdditionalFile CreateInheritedDataTypeXamlFile(int index)
		=> new(
			ToAdditionalText($"DataTypePage{index}.xaml",
				$$"""
				<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				             xmlns:local="clr-namespace:Test"
				             x:Class="Test.Page{{index}}"
				             x:DataType="local:ViewModel">
					<VerticalStackLayout>
						{{string.Concat(Enumerable.Range(0, ElementsPerFile).Select(static _ => "\n\t\t\t\t<Label Text=\"{Binding Name}\" />"))}}
						<Button Text="End" />
					</VerticalStackLayout>
				</ContentPage>
				"""),
			"Xaml",
			$"DataTypePage{index}.xaml",
			$"DataTypePage{index}.xaml",
			$"Test.DataTypePage{index}.xaml",
			"net12.0",
			null);

	static void Validate(GeneratorDriver driver)
	{
		var result = driver.GetRunResult().Results.Single();
		var tracked = result.TrackedSteps[TrackingNames.XamlSourceProviderForIC]
			.SelectMany(static step => step.Outputs)
			.ToArray();
		var initializeComponents = result.GeneratedSources.Count(
			static source => source.HintName.EndsWith(".xsg.cs", StringComparison.Ordinal));
		if (tracked.Length != FileCount || initializeComponents != FileCount)
			throw new InvalidOperationException(
				$"Unexpected generator output: tracked={tracked.Length}, InitializeComponent={initializeComponents}.");
	}

	sealed class OptionsProvider : AnalyzerConfigOptionsProvider
	{
		readonly ImmutableDictionary<string, AdditionalFile> _files;

		public OptionsProvider(AdditionalFile[] files)
			=> _files = files.ToImmutableDictionary(static file => file.Text.Path, StringComparer.Ordinal);

		public override AnalyzerConfigOptions GlobalOptions => throw new NotSupportedException();
		public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => throw new NotSupportedException();

		public override AnalyzerConfigOptions GetOptions(AdditionalText textFile)
			=> _files.TryGetValue(textFile.Path, out var file)
				? new Options(file)
				: Options.Empty;

		sealed class Options : AnalyzerConfigOptions
		{
			public static Options Empty { get; } = new(null);
			readonly AdditionalFile? _file;

			public Options(AdditionalFile? file) => _file = file;

			public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value)
			{
				if (_file is null)
				{
					value = null;
					return false;
				}

				value = key switch
				{
					"build_metadata.additionalfiles.GenKind" => _file.Kind,
					"build_metadata.additionalfiles.TargetPath" => _file.TargetPath,
					"build_metadata.additionalfiles.ManifestResourceName" => _file.ManifestResourceName,
					"build_metadata.additionalfiles.RelativePath" => _file.RelativePath,
					"build_property.targetFramework" => _file.TargetFramework,
					"build_metadata.additionalfiles.Inflator" => _file.Inflator,
					"build_property.Configuration" => "Release",
					"build_property.EnableMauiXamlDiagnostics" => _file.EnableDiagnostics ? "true" : "false",
					"build_property.EnableMauiIncrementalHotReload" => _file.EnableIncrementalHotReload ? "true" : "false",
					_ => null,
				};
				return value is not null;
			}
		}
	}
}
