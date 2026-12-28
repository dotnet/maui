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
				.SetItem("MAUIX2031", reportDiagnostic)));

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
		Assert.Equal(DiagnosticSeverity.Error, Assert.Single(diagnostics, d => d.Id == "MAUIX2031").Severity);
	}

	[Theory]
	[InlineData("FontSize", "12", "Large", "MAUIX2025")]
	[InlineData("HorizontalOptions", "Fill", "FillAndExpand", "MAUIX2031")]
	public void RuntimeOnPlatformLiteralUsesDestinationConverter(string property, string fallback, string retiredValue, string diagnosticId)
	{
		var xaml = $$$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TestPage">
				<VerticalStackLayout>
					<Label {{{property}}}="{OnPlatform Default={{{fallback}}}, WinUI={{{retiredValue}}}}"
					       Text="{OnPlatform Default=Ready, WinUI={{{retiredValue}}}}" />
					<Label {{{property}}}="{OnPlatform Default={{{fallback}}}, WinUI={{{retiredValue}}}, Converter={StaticResource customConverter}}" />
				</VerticalStackLayout>
			</ContentPage>
			""";

		var (result, _) = RunGenerator(xaml, DefaultCodeBehind, targetFramework: "net12.0-windows10.0.19041.0");

		var diagnostic = Assert.Single(result.Diagnostics, d => d.Id == diagnosticId);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Contains(retiredValue, diagnostic.GetMessage(), StringComparison.Ordinal);
		Assert.Equal(4, diagnostic.Location.GetLineSpan().StartLinePosition.Line);
	}

	[Theory]
	[InlineData("FontSize", "12", "Large", "MAUIX2025")]
	[InlineData("HorizontalOptions", "Fill", "FillAndExpand", "MAUIX2031")]
	public void RuntimeOnIdiomLiteralUsesDestinationConverter(string property, string fallback, string retiredValue, string diagnosticId)
	{
		var xaml = $$$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TestPage">
				<VerticalStackLayout>
					<Label {{{property}}}="{OnIdiom Default={{{fallback}}}, Phone={{{retiredValue}}}}"
					       Text="{OnIdiom Default=Ready, Phone={{{retiredValue}}}}" />
					<Label {{{property}}}="{OnIdiom Default={{{fallback}}}, Phone={{{retiredValue}}}, Converter={StaticResource customConverter}}" />
				</VerticalStackLayout>
			</ContentPage>
			""";

		var (result, _) = RunGenerator(xaml, DefaultCodeBehind, targetFramework: "net12.0-android");

		var diagnostic = Assert.Single(result.Diagnostics, d => d.Id == diagnosticId);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Contains(retiredValue, diagnostic.GetMessage(), StringComparison.Ordinal);
		Assert.Equal(4, diagnostic.Location.GetLineSpan().StartLinePosition.Line);
	}

	[Theory]
	[InlineData("{OnIdiom Default=12, Phone={OnPlatform Default=16, Android=Large}}")]
	[InlineData("{OnPlatform Default=16, Android={OnIdiom Default=12, Phone=Large}}")]
	public void RetiredNestedLiteralInPrunedViewUsesDestinationConverter(string expression)
	{
		var xaml = $$$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TestPage">
				<OnPlatform x:TypeArguments="View">
					<On Platform="Android"><Label FontSize="12" /></On>
					<On Platform="iOS">
						<VerticalStackLayout>
							<Label FontSize="{{{expression}}}" />
							<Label Text="{{{expression}}}" />
							<Label FontSize="{OnIdiom Default=12, Phone={OnPlatform Android=16, iOS=Large}}" />
						</VerticalStackLayout>
					</On>
				</OnPlatform>
			</ContentPage>
			""";

		var (result, _) = RunGenerator(xaml, DefaultCodeBehind, targetFramework: "net12.0-android");

		var diagnostic = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2025");
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Equal(7, diagnostic.Location.GetLineSpan().StartLinePosition.Line);
	}

	[Theory]
	[InlineData("{OnIdiom Default=12, Desktop={OnPlatform Default=16, WinUI=Large}}")]
	[InlineData("{OnPlatform Default=16, WinUI={OnIdiom Default=12, Desktop=Large}}")]
	public void RetiredNestedLiteralInRetainedExtensionUsesDestinationConverter(string expression)
	{
		var xaml = $$$$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TestPage">
				<VerticalStackLayout>
					<Label FontSize="{{{{expression}}}}" />
					<Label Text="{{{{expression}}}}" />
					<Label FontSize="{OnIdiom Default=12, Desktop={OnPlatform Default=16, WinUI=Large}, Converter={StaticResource customConverter}}" />
					<Label FontSize="{OnIdiom Default=12, Desktop={OnPlatform Default=16, WinUI=Large, Converter={StaticResource customConverter}}}" />
				</VerticalStackLayout>
			</ContentPage>
			""";

		var (result, _) = RunGenerator(xaml, DefaultCodeBehind, targetFramework: "net12.0-windows10.0.19041.0");

		var diagnostic = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2025");
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Equal(4, diagnostic.Location.GetLineSpan().StartLinePosition.Line);
	}

	[Theory]
	[InlineData("net12.0-android")]
	[InlineData("net12.0-ios")]
	public void RetiredOnIdiomLiteralsInPlatformViewsAreReportedOnce(string targetFramework)
	{
		const string xaml = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TestPage">
				<OnPlatform x:TypeArguments="View">
					<On Platform="Android"><Label FontSize="12" /></On>
					<On Platform="iOS">
						<VerticalStackLayout>
							<Label FontSize="{OnIdiom Default=12, Phone=Large}"
							       HorizontalOptions="{OnIdiom FillAndExpand, Phone=Fill}"
							       Text="{OnIdiom Default=Ready, Phone=Large}" />
							<Label FontSize="{OnIdiom Default=12, Phone=Large, Converter={StaticResource customConverter}}" />
						</VerticalStackLayout>
					</On>
				</OnPlatform>
			</ContentPage>
			""";

		var (result, _) = RunGenerator(xaml, DefaultCodeBehind, targetFramework: targetFramework);

		var font = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2025");
		var layout = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2031");
		Assert.Equal(DiagnosticSeverity.Error, font.Severity);
		Assert.Equal(DiagnosticSeverity.Error, layout.Severity);
		Assert.Equal(7, font.Location.GetLineSpan().StartLinePosition.Line);
		Assert.Equal(8, layout.Location.GetLineSpan().StartLinePosition.Line);
	}

	[Theory]
	[InlineData("net12.0-android")]
	[InlineData("net12.0-ios")]
	public void RetiredLiteralsInPlatformViewsAreReportedOnce(string targetFramework)
	{
		const string xaml = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TestPage">
				<OnPlatform x:TypeArguments="View">
					<On Platform="Android"><Label FontSize="12" Text="Large" /></On>
					<On Platform="iOS"><Label FontSize="Large" HorizontalOptions="FillAndExpand" /></On>
				</OnPlatform>
			</ContentPage>
			""";

		var (result, _) = RunGenerator(xaml, DefaultCodeBehind, targetFramework: targetFramework);

		var font = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2025");
		var layout = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2031");
		Assert.Equal(DiagnosticSeverity.Error, font.Severity);
		Assert.Equal(DiagnosticSeverity.Error, layout.Severity);
		Assert.Equal(5, font.Location.GetLineSpan().StartLinePosition.Line);
		Assert.Equal(5, layout.Location.GetLineSpan().StartLinePosition.Line);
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

		var (result, _) = RunGenerator(xaml, DefaultCodeBehind, noWarn: "MAUIX2031");

		var error = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2031");
		Assert.Equal(DiagnosticSeverity.Error, error.Severity);
		Assert.Contains($"\"{option}\"", error.GetMessage(), StringComparison.Ordinal);
		Assert.Contains("issues/41007", error.GetMessage(), StringComparison.Ordinal);
		Assert.Equal(5, error.Location.GetLineSpan().StartLinePosition.Line);
	}
}
