using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.Maui.Controls.BindingSourceGen;
using Xunit;

namespace Microsoft.Maui.Controls.BindingSourceGen.UnitTests;

public class ConfigurationTests
{
	[Theory]
	[InlineData(null, true)]
	[InlineData("true", true)]
	[InlineData("false", false)]
	public void BindingInterceptorsSupportControlsGeneratedOutput(string? setting, bool generatesOutput)
	{
		var compilation = SourceGenHelpers.CreateCompilation("""
			using Microsoft.Maui.Controls;
			public sealed class Model
			{
				public static void Main()
				{
					var label = new Label();
					label.SetBinding(Label.RotationProperty, static (string value) => value.Length);
				}
			}
			""");
		var parseOptions = new CSharpParseOptions(LanguageVersion.Preview).WithFeatures(
			[new KeyValuePair<string, string>("InterceptorsNamespaces", "Microsoft.Maui.Controls.Generated")]);
		var options = setting is null
			? Array.Empty<(string Key, string Value)>()
			: [("build_property._MauiBindingInterceptorsSupport", setting)];
		GeneratorDriver driver = CSharpGeneratorDriver.Create(
			[new BindingSourceGenerator().AsSourceGenerator()],
			parseOptions: parseOptions,
			optionsProvider: new GlobalOptionsProvider(options));

		driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var updatedCompilation, out _, cancellationToken: TestContext.Current.CancellationToken);
		var result = driver.GetRunResult();

		Assert.Empty(result.Diagnostics);
		Assert.Equal(generatesOutput, result.GeneratedTrees.Any(tree => tree.FilePath.Contains("BindingSourceGen-", StringComparison.Ordinal)));
		Assert.Empty(updatedCompilation.GetDiagnostics(cancellationToken: TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error));
	}

	sealed class GlobalOptionsProvider((string Key, string Value)[] options) : AnalyzerConfigOptionsProvider
	{
		readonly Options _global = new(options.ToDictionary(option => option.Key, option => option.Value));

		public override AnalyzerConfigOptions GlobalOptions => _global;
		public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => Options.Empty;
		public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => Options.Empty;

		sealed class Options(Dictionary<string, string> values) : AnalyzerConfigOptions
		{
			public static readonly Options Empty = new([]);
			public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value) => values.TryGetValue(key, out value);
		}
	}
}
