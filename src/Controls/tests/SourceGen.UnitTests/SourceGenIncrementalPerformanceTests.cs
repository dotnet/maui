using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.SourceGen;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen.SourceGeneratorDriver;

namespace Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;

public class SourceGenIncrementalPerformanceTests
{
	[Fact]
	public void PropertyOnlyXamlEditRegeneratesOnlyChangedPage()
	{
		var files = Enumerable.Range(0, 4)
			.Select(index => CreateXamlFile(index, "Initial"))
			.ToArray();
		var compilation = CreateCompilationWithPages(files.Length);

		var (first, second) = RunGeneratorWithChanges<XamlGenerator>(
			compilation,
			(driver, current) =>
			{
				var replacement = CreateXamlFile(0, "Updated");
				return (driver.ReplaceAdditionalText(files[0].Text, replacement.Text), current);
			},
			files);

		AssertTrackedReason(second, TrackingNames.CompilationWithCodeBehindProvider, IncrementalStepRunReason.Cached);
		AssertModifiedOutputs(second, expected: 1, fileCount: files.Length);
		Assert.Contains("Initial", GetInitializeComponent(first, "Page0.xaml"), StringComparison.Ordinal);
		Assert.Contains("Updated", GetInitializeComponent(second, "Page0.xaml"), StringComparison.Ordinal);
		Assert.Contains("Initial", GetInitializeComponent(second, "Page1.xaml"), StringComparison.Ordinal);
	}

	[Fact]
	public void CSharpEditInvalidatesAggregateCompilation()
	{
		var before = CSharpSyntaxTree.ParseText(
			"public class Helper { public void Work() { var value = 1; } }",
			path: "Helper.cs",
			cancellationToken: TestContext.Current.CancellationToken);
		var after = CSharpSyntaxTree.ParseText(
			"public class Helper { public void Work() { var value = 2; } }",
			path: "Helper.cs",
			cancellationToken: TestContext.Current.CancellationToken);
		var files = Enumerable.Range(0, 4)
			.Select(index => CreateXamlFile(index, "Unchanged"))
			.ToArray();
		var compilation = CreateCompilationWithPages(files.Length).AddSyntaxTrees(before);

		var (first, second) = RunGeneratorWithChanges<XamlGenerator>(
			compilation,
			(driver, current) => (driver, current.ReplaceSyntaxTree(before, after)),
			files);

		AssertTrackedReason(second, TrackingNames.CompilationWithCodeBehindProvider, IncrementalStepRunReason.Modified);
		AssertModifiedOutputs(second, expected: files.Length, fileCount: files.Length);
		Assert.Equal(GetInitializeComponent(first, "Page0.xaml"), GetInitializeComponent(second, "Page0.xaml"));
	}

	[Fact]
	public void GeneratedCodeBehindChangeInvalidatesAggregateCompilation()
	{
		var initial = CreateXamlFile(0, "Initial");
		var files = new[] { initial, CreateXamlFile(1, "Initial") };
		var replacement = CreateXamlFile(0, "Updated", fieldName: "updatedField");
		var compilation = CreateCompilationWithPages(files.Length);

		var (_, second) = RunGeneratorWithChanges<XamlGenerator>(
			compilation,
			(driver, current) => (driver.ReplaceAdditionalText(initial.Text, replacement.Text), current),
			files);

		AssertTrackedReason(second, TrackingNames.CompilationWithCodeBehindProvider, IncrementalStepRunReason.Modified);
		AssertModifiedOutputs(second, expected: files.Length, fileCount: files.Length);
	}

	static Compilation CreateCompilationWithPages(int count)
	{
		var source = string.Concat(Enumerable.Range(0, count)
			.Select(index => $"namespace Test {{ public partial class Page{index} {{ }} }}"));
		return CreateMauiCompilation().AddSyntaxTrees(
			CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken));
	}

	static void AssertTrackedReason(GeneratorDriverRunResult runResult, string trackingName, IncrementalStepRunReason expected)
	{
		var result = Assert.Single(runResult.Results);
		Assert.True(result.TrackedSteps.TryGetValue(trackingName, out var steps));
		Assert.Equal(expected, Assert.Single(Assert.Single(steps).Outputs).Reason);
	}

	static void AssertModifiedOutputs(GeneratorDriverRunResult runResult, int expected, int fileCount)
	{
		var result = Assert.Single(runResult.Results);
		Assert.True(result.TrackedSteps.TryGetValue(TrackingNames.XamlSourceProviderForIC, out var steps));
		var outputs = steps.SelectMany(static step => step.Outputs).ToArray();

		Assert.Equal(fileCount, outputs.Length);
		Assert.Equal(expected, outputs.Count(static output => output.Reason is IncrementalStepRunReason.Modified or IncrementalStepRunReason.New));
	}

	static string GetInitializeComponent(GeneratorDriverRunResult runResult, string xamlPath)
		=> Assert.Single(runResult.Results)
			.GeneratedSources
			.Single(source => source.HintName.EndsWith($"{xamlPath}.xsg.cs", StringComparison.Ordinal))
			.SourceText
			.ToString();

	static AdditionalFile CreateXamlFile(int index, string text, string? fieldName = null)
		=> new(
			ToAdditionalText($"Page{index}.xaml",
				$$"""
				<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				             x:Class="Test.Page{{index}}">
					<VerticalStackLayout>
						<Label{{(fieldName is null ? string.Empty : $" x:Name=\"{fieldName}\"")}} Text="{{text}}" />
						<Label Text="Unchanged" />
					</VerticalStackLayout>
				</ContentPage>
				"""),
			"Xaml",
			$"Page{index}.xaml",
			$"Page{index}.xaml",
			$"Test.Page{index}.xaml",
			"net12.0",
			null);
}
