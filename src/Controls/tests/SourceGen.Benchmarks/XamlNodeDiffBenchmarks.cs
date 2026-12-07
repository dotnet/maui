using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Engines;
using BenchmarkDotNet.Jobs;
using Microsoft.Maui.Controls.SourceGen;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;

/// <summary>
/// Hot Reload sibling matching: 8 unnamed Labels grow to <see cref="NewCount"/> Labels while
/// every Text changes, so all pair costs tie at a nonzero value.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(Config))]
public class XamlNodeDiffSiblingMatchingBenchmarks
{
	sealed class Config : ManualConfig
	{
		// Mutator: overrides the counts of the global job so pre-fix runs (minutes per op) stay feasible.
		public Config() => AddJob(Job.Default
			.WithStrategy(RunStrategy.Monitoring)
			.WithLaunchCount(1)
			.WithWarmupCount(1)
			.WithIterationCount(3)
			.AsMutator());
	}

	const int OldCount = 8;
	const string MauiXmlns =
		"""xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" """;

	[Params(8, 12, 16, 20, 24, 100, 1000, 10000)]
	public int NewCount { get; set; }

	ElementNode _old = null!;
	ElementNode _new = null!;

	[GlobalSetup]
	public void Setup()
	{
		_old = Parse(OldCount, "Old");
		_new = Parse(NewCount, "New");
	}

	[Benchmark]
	public object? ComputeDiff() => XamlNodeDiff.ComputeDiff(_old, _new);

	static ElementNode Parse(int count, string prefix)
	{
		var labels = string.Concat(Enumerable.Range(0, count).Select(i => $"""<Label Text="{prefix}{i}" />"""));
		var xaml = $"""<ContentPage {MauiXmlns} x:Class="Test.MyPage"><VerticalStackLayout>{labels}</VerticalStackLayout></ContentPage>""";
		return GeneratorHelpers.ParseXaml(xaml, AssemblyAttributes.Empty) ?? throw new InvalidOperationException();
	}
}
