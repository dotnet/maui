using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen.SourceGeneratorDriver;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class RemovedXamlValuesTests : SourceGenXamlInitializeComponentTestBase
{
	const string DefaultCodeBehind =
"""
using System;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

namespace Test;

[XamlProcessing(XamlInflator.SourceGen)]
public partial class TestPage : ContentPage
{
	public TestPage()
	{
		InitializeComponent();
	}
}
""";

	[Theory]
	[InlineData("Default")]
	[InlineData("Micro")]
	[InlineData("Small")]
	[InlineData("Medium")]
	[InlineData("Large")]
	[InlineData("Body")]
	[InlineData("Header")]
	[InlineData("Title")]
	[InlineData("Subtitle")]
	[InlineData("Caption")]
	public void NamedFontSize_EmitsError(string namedSize)
	{
		var xaml =
$$"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<Label FontSize="{{namedSize}}" />
</ContentPage>
""";

		var (result, _) = RunGenerator(xaml, DefaultCodeBehind);

		var error = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2025");
		Assert.Equal(DiagnosticSeverity.Error, error.Severity);
		Assert.Contains($"\"{namedSize}\"", error.GetMessage(), StringComparison.Ordinal);
		Assert.Contains("numeric FontSize", error.GetMessage(), StringComparison.Ordinal);
		Assert.Contains("issues/30927", error.GetMessage(), StringComparison.Ordinal);
		Assert.EndsWith("Test.xaml", error.Location.GetLineSpan().Path, StringComparison.Ordinal);
		Assert.Equal(5, error.Location.GetLineSpan().StartLinePosition.Line);
	}

	[Fact]
	public void NamedFontSize_CaseInsensitiveAndStyleSetter_EmitsError()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<ContentPage.Resources>
		<Style TargetType="Label">
			<Setter Property="Label.FontSize" Value="Large" />
		</Style>
	</ContentPage.Resources>
	<Label FontSize="medium" />
</ContentPage>
""";

		var (result, _) = RunGenerator(xaml, DefaultCodeBehind);

		var errors = result.Diagnostics.Where(d => d.Id == "MAUIX2025").ToArray();
		Assert.Equal(2, errors.Length);
		Assert.Contains(errors, e => e.GetMessage().Contains("\"Large\"", StringComparison.Ordinal));
		Assert.Contains(errors, e => e.GetMessage().Contains("\"Medium\"", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("12")]
	[InlineData("18.5")]
	[InlineData("0")]
	public void NumericFontSize_DoesNotEmitError(string fontSize)
	{
		var xaml =
$$"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<Label FontSize="{{fontSize}}" />
</ContentPage>
""";

		var (result, _) = RunGenerator(xaml, DefaultCodeBehind);

		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIX2025");
	}

	[Theory]
	[InlineData("MAUIX2025")]
	[InlineData("2025")]
	[InlineData("XC0618")]
	[InlineData("0618")]
	public void NamedFontSize_WithNoWarn_StillEmitsError(string noWarn)
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<Label FontSize="Large" />
</ContentPage>
""";

		var (result, _) = RunGenerator(xaml, DefaultCodeBehind, noWarn: noWarn);

		Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2025" && d.Severity == DiagnosticSeverity.Error);
	}

	[Fact]
	public void NamedFontSize_DoesNotEmitObsoleteDiagnosticsFromGeneratedCode()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<VerticalStackLayout>
		<Label FontSize="Large" />
		<Button FontSize="Small" />
	</VerticalStackLayout>
</ContentPage>
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(DefaultCodeBehind, cancellationToken: TestContext.Current.CancellationToken));

		var xamlPath = Path.Combine(Environment.CurrentDirectory, "Test.xaml");
		var additionalFile = new AdditionalXamlFile(
			xamlPath,
			xaml,
			RelativePath: "Test.xaml",
			ManifestResourceName: $"{compilation.AssemblyName}.Test.xaml");

		GeneratorDriver driver = CSharpGeneratorDriver.Create([new XamlGenerator().AsSourceGenerator()])
			.AddAdditionalTexts([additionalFile.Text])
			.WithUpdatedAnalyzerConfigOptions(CreateAnalyzerConfigOptionsProvider(additionalFile));

		driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var updatedCompilation, out var generatorDiagnostics, cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(2, generatorDiagnostics.Count(d => d.Id == "MAUIX2025"));
		Assert.DoesNotContain(updatedCompilation.GetDiagnostics(cancellationToken: TestContext.Current.CancellationToken), d => d.Id is "CS0612" or "CS0618" or "CS0619");
	}

	[Theory]
	[InlineData(ReportDiagnostic.Suppress)]
	[InlineData(ReportDiagnostic.Warn)]
	public void RemovedValues_IgnoreRoslynDiagnosticOptions(ReportDiagnostic reportDiagnostic)
	{
		const string xaml =
"""
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<Label FontSize="Large" HorizontalOptions="FillAndExpand" />
</ContentPage>
""";
		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(DefaultCodeBehind, cancellationToken: TestContext.Current.CancellationToken));
		compilation = compilation.WithOptions(compilation.Options.WithSpecificDiagnosticOptions(
			compilation.Options.SpecificDiagnosticOptions
				.SetItem("MAUIX2025", reportDiagnostic)
				.SetItem("MAUIX2030", reportDiagnostic)));

		var additionalFile = new AdditionalXamlFile(
			Path.Combine(Environment.CurrentDirectory, "Test.xaml"),
			xaml,
			RelativePath: "Test.xaml",
			ManifestResourceName: $"{compilation.AssemblyName}.Test.xaml");

		var driver = CSharpGeneratorDriver.Create([new XamlGenerator().AsSourceGenerator()])
			.AddAdditionalTexts([additionalFile.Text])
			.WithUpdatedAnalyzerConfigOptions(CreateAnalyzerConfigOptionsProvider(additionalFile));

		driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out var diagnostics, cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(DiagnosticSeverity.Error, Assert.Single(diagnostics, d => d.Id == "MAUIX2025").Severity);
		Assert.Equal(DiagnosticSeverity.Error, Assert.Single(diagnostics, d => d.Id == "MAUIX2030").Severity);
	}

	[Theory]
	[InlineData("StartAndExpand")]
	[InlineData("CenterAndExpand")]
	[InlineData("EndAndExpand")]
	[InlineData("FillAndExpand")]
	public void LayoutOptionsAndExpand_EmitsError(string option)
	{
		var xaml =
$$"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<Label HorizontalOptions="{{option}}" />
</ContentPage>
""";

		var (result, _) = RunGenerator(xaml, DefaultCodeBehind, noWarn: "MAUIX2030");

		var error = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2030");
		Assert.Equal(DiagnosticSeverity.Error, error.Severity);
		Assert.Contains($"\"{option}\"", error.GetMessage(), StringComparison.Ordinal);
		Assert.Contains("issues/41007", error.GetMessage(), StringComparison.Ordinal);
		Assert.Equal(5, error.Location.GetLineSpan().StartLinePosition.Line);
	}
}
