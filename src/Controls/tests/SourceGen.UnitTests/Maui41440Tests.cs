using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.Maui.Controls.SourceGen;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen.SourceGeneratorDriver;

namespace Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;

// https://github.com/dotnet/maui/issues/41440
// Generated file names flattened directory separators to '_', so Views/Foo.xaml and
// Views_Foo.xaml got the same hint name and Roslyn rejected the second AddSource.
public class Maui41440Tests : SourceGenTestsBase
{
	record AdditionalXamlFile(string Path, string Content)
		: AdditionalFile(Text: ToAdditionalText(Path, Content), Kind: "Xaml", RelativePath: Path, TargetPath: Path, ManifestResourceName: GetManifestResourceName(Path), TargetFramework: null, NoWarn: "");

	record AdditionalCssFile(string Path, string Content)
		: AdditionalFile(Text: ToAdditionalText(Path, Content), Kind: "Css", RelativePath: Path, TargetPath: Path, ManifestResourceName: GetManifestResourceName(Path), TargetFramework: null, NoWarn: "");

	static readonly char Sep = Path.DirectorySeparatorChar;

	static string GetManifestResourceName(string path) => path.Replace('\\', '.').Replace('/', '.');

	static string Page(string className) =>
$"""
<?xml version="1.0" encoding="utf-8" ?>
<ContentPage
    xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
    x:Class="{className}">
    <Label x:Name="label" Text="{className}" />
</ContentPage>
""";

	[Fact]
	public void XamlFilesWhosePathsDifferOnlyBySeparatorAndUnderscoreGetDistinctSources()
	{
		var nested = new AdditionalXamlFile($"Views{Sep}Foo.xaml", Page("App.Views.Foo"));
		var flat = new AdditionalXamlFile("Views_Foo.xaml", Page("App.Views_Foo"));

		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(), [nested, flat], checkAllGeneratedSources: true);

		Assert.Empty(result.Diagnostics);
		var hintNames = result.Results.Single().GeneratedSources.Select(s => s.HintName).ToArray();
		Assert.Equal(hintNames.Length, hintNames.Distinct(StringComparer.OrdinalIgnoreCase).Count());

		// Both code-behind (sg) and InitializeComponent (xsg) sources exist for both pages.
		Assert.Equal(2, hintNames.Count(n => n.EndsWith(".xaml.sg.cs", StringComparison.Ordinal)));
		Assert.Equal(2, hintNames.Count(n => n.EndsWith(".xaml.xsg.cs", StringComparison.Ordinal)));
		var sources = result.Results.Single().GeneratedSources.Select(s => s.SourceText.ToString()).ToArray();
		Assert.Contains(sources, s => s.Contains("partial class Foo", StringComparison.Ordinal) && s.Contains("namespace App.Views", StringComparison.Ordinal));
		Assert.Contains(sources, s => s.Contains("partial class Views_Foo", StringComparison.Ordinal));
	}

	[Fact]
	public void CssFilesWhosePathsDifferOnlyBySeparatorAndUnderscoreGetDistinctSources()
		=> AssertDistinctCssSources($"Styles{Sep}App.css", "Styles_App.css");

	[Fact]
	public void CssFileWithLiteralHashDoesNotCollideWithDisambiguatedHintName()
	{
		// F80E6C7AD8F91B8C was the disambiguator for Styles_App.css.
		AssertDistinctCssSources($"Styles{Sep}App.F80E6C7AD8F91B8C.css", "Styles_App.css");
	}

	static void AssertDistinctCssSources(string firstPath, string secondPath)
	{
		var first = new AdditionalCssFile(firstPath, "label { color: red; }");
		var second = new AdditionalCssFile(secondPath, "label { color: blue; }");

		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(), [first, second], checkAllGeneratedSources: true);

		Assert.Empty(result.Diagnostics);
		var hintNames = result.Results.Single().GeneratedSources.Select(s => s.HintName).Where(n => n.EndsWith(".css.sg.cs", StringComparison.Ordinal)).ToArray();
		Assert.Equal(2, hintNames.Length);
		Assert.Equal(2, hintNames.Distinct(StringComparer.OrdinalIgnoreCase).Count());
	}

	[Theory]
	[InlineData("MainPage.xaml", "MainPage.xaml.xsg.cs")]
	[InlineData("Views/MainPage.xaml", "Views_MainPage.xaml.xsg.cs")]
	[InlineData("Views/Sub/MainPage.xaml", "Views_Sub_MainPage.xaml.xsg.cs")]
	public void HintNamesWithoutUnderscoresAreUnchanged(string path, string expectedHintName)
	{
		var file = new AdditionalXamlFile(path.Replace('/', Sep), Page("App.MainPage"));

		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(), file, checkAllGeneratedSources: true);

		Assert.Contains(result.Results.Single().GeneratedSources, s => s.HintName == expectedHintName);
	}
}
