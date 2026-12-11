using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.SourceGen;
using Microsoft.Maui.Graphics;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen.SourceGeneratorDriver;

namespace Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;

public class SourceGenCssTests : SourceGenTestsBase
{
	private record AdditionalCssFile(string Path, string Content, string? RelativePath = null, string? TargetPath = null, string? ManifestResourceName = null, string? TargetFramework = null)
		: AdditionalFile(Text: SourceGeneratorDriver.ToAdditionalText(Path, Content), Kind: "Css", RelativePath: RelativePath ?? Path, TargetPath: TargetPath, ManifestResourceName: ManifestResourceName ?? Path, TargetFramework: TargetFramework, NoWarn: "");

	private record AdditionalXamlFile(string Path, string Content, string? RelativePath = null, string? TargetPath = null, string? ManifestResourceName = null, string? TargetFramework = null)
		: AdditionalFile(Text: SourceGeneratorDriver.ToAdditionalText(Path, Content), Kind: "Xaml", RelativePath: RelativePath ?? Path, TargetPath: TargetPath, ManifestResourceName: ManifestResourceName ?? Path, TargetFramework: TargetFramework, NoWarn: "");

	[Fact]
	public void TestStyleSheetSource_RootedPathCompilesWithoutInternalApiCalls()
	{
		var xaml =
"""
<?xml version="1.0" encoding="utf-8" ?>
<ContentPage
    xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
    x:Class="Test.MainPage">
    <ContentPage.Resources>
        <StyleSheet Source="/Resources/Styles/Styles.css" />
    </ContentPage.Resources>
</ContentPage>
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var xamlFile = new AdditionalXamlFile("Views/MainPage.xaml", xaml, RelativePath: @"Views\MainPage.xaml");
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, xamlFile, assertNoCompilationErrors: true);

		Assert.Empty(result.Diagnostics);

		var generated = result.Results.Single().GeneratedSources.Single(gs => gs.HintName.EndsWith(".xsg.cs", StringComparison.OrdinalIgnoreCase)).SourceText.ToString();

		Assert.Contains("global::Microsoft.Maui.Controls.StyleSheets.StyleSheet.FromResource(\"Resources/Styles/Styles.css\", typeof(global::Test.MainPage).Assembly,", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("RDSourceTypeConverter.GetResourcePath", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("XamlResourceIdAttribute.GetPathForType", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void TestStyleSheetSource_RelativePathResolvesAgainstXamlPath()
	{
		var xaml =
"""
<?xml version="1.0" encoding="utf-8" ?>
<ContentPage
    xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
    x:Class="Test.SubPage">
    <ContentPage.Resources>
        <StyleSheet Source="../Resources/Styles/Styles.css" />
        <StyleSheet Source="Local.css" />
    </ContentPage.Resources>
</ContentPage>
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var xamlFile = new AdditionalXamlFile("Views/SubPage.xaml", xaml, RelativePath: @"Views\SubPage.xaml");
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, xamlFile, assertNoCompilationErrors: true);

		Assert.Empty(result.Diagnostics);

		var generated = result.Results.Single().GeneratedSources.Single(gs => gs.HintName.EndsWith(".xsg.cs", StringComparison.OrdinalIgnoreCase)).SourceText.ToString();

		Assert.Contains("global::Microsoft.Maui.Controls.StyleSheets.StyleSheet.FromResource(\"Resources/Styles/Styles.css\", typeof(global::Test.SubPage).Assembly,", generated, StringComparison.Ordinal);
		Assert.Contains("global::Microsoft.Maui.Controls.StyleSheets.StyleSheet.FromResource(\"Views/Local.css\", typeof(global::Test.SubPage).Assembly,", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void TestCodeBehindGenerator_BasicCss()
	{
		var css =
"""
h1 {color: purple;
    background-color: lightcyan;
    font-weight: 800;
}
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var cssFile = new AdditionalCssFile("Test.css", css);
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, cssFile);

		Assert.False(result.Diagnostics.Any());

		var generated = result.Results.Single().GeneratedSources.Single(gs => gs.HintName.EndsWith(".sg.cs", StringComparison.OrdinalIgnoreCase) && !gs.HintName.Contains("compiled", StringComparison.Ordinal)).SourceText.ToString();

		Assert.Contains($"XamlResourceId(\"{cssFile.ManifestResourceName}\", \"{cssFile.Path}\"", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void TestCodeBehindGenerator_ModifiedCss()
	{
		var css =
"""
h1 {color: purple;
    background-color: lightcyan;
    font-weight: 800;
}
""";
		var newCss =
"""
h1 {color: red;
    background-color: lightcyan;
    font-weight: 800;
}
""";
		var cssFile = new AdditionalCssFile("Test.css", css);
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var result = SourceGeneratorDriver.RunGeneratorWithChanges<XamlGenerator>(compilation, ApplyChanges, cssFile);

		var result1 = result.result1.Results.Single();
		var result2 = result.result2.Results.Single();
		var output1 = result1.GeneratedSources.Single(gs => gs.HintName.EndsWith(".sg.cs", StringComparison.OrdinalIgnoreCase) && !gs.HintName.Contains("compiled", StringComparison.Ordinal)).SourceText.ToString();
		var output2 = result2.GeneratedSources.Single(gs => gs.HintName.EndsWith(".sg.cs", StringComparison.OrdinalIgnoreCase) && !gs.HintName.Contains("compiled", StringComparison.Ordinal)).SourceText.ToString();

		// Assert.True(result1.TrackedSteps.All(s => s.Value.Single().Outputs.Single().Reason == IncrementalStepRunReason.New));
		Assert.Equal(output1, output2);

		Assert.Contains($"XamlResourceId(\"{cssFile.ManifestResourceName}\", \"{cssFile.Path}\"", output1, StringComparison.Ordinal);

		(GeneratorDriver, Compilation) ApplyChanges(GeneratorDriver driver, Compilation compilation)
		{
			var newCssFile = new AdditionalCssFile("Test.css", newCss);
			driver = driver.ReplaceAdditionalText(cssFile.Text, newCssFile.Text);
			return (driver, compilation);
		}

		var expectedReasons = new Dictionary<string, IncrementalStepRunReason>
		{
			{ TrackingNames.ProjectItemProvider, IncrementalStepRunReason.Modified },
			{ TrackingNames.CssProjectItemProvider, IncrementalStepRunReason.Modified }
		};

		VerifyStepRunReasons(result2, expectedReasons);
	}

	[Fact]
	public void CompiledCss_GeneratesFactory()
	{
		var css =
"""
.primary { background-color: #FF5733; font-size: 16; }
label { color: white; }
#myButton { opacity: 0.8; }
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var cssFile = new AdditionalCssFile("Styles.css", css, ManifestResourceName: "MyApp.Styles.css", TargetPath: "Styles.css");
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, cssFile);

		Assert.False(result.Diagnostics.Any());

		var compiledSource = result.Results.Single().GeneratedSources
			.Single(gs => gs.HintName.Contains("compiled", StringComparison.Ordinal)).SourceText.ToString();

		// Should contain the factory class
		Assert.Contains("__CompiledCss_Styles", compiledSource, StringComparison.Ordinal);
		Assert.Contains("GetStyleSheet", compiledSource, StringComparison.Ordinal);
		Assert.Contains("CreateCompiled", compiledSource, StringComparison.Ordinal);
		Assert.Contains("RegisterCompiled", compiledSource, StringComparison.Ordinal);

		// Should contain the pre-parsed selector and declarations
		Assert.Contains(".primary", compiledSource, StringComparison.Ordinal);
		Assert.Contains("background-color", compiledSource, StringComparison.Ordinal);
		Assert.Contains("#FF5733", compiledSource, StringComparison.Ordinal);
		Assert.Contains("font-size", compiledSource, StringComparison.Ordinal);
		Assert.Contains("label", compiledSource, StringComparison.Ordinal);
		Assert.Contains("color", compiledSource, StringComparison.Ordinal);
		Assert.Contains("#myButton", compiledSource, StringComparison.Ordinal);
		Assert.Contains("opacity", compiledSource, StringComparison.Ordinal);

		// Should also still have XamlResourceId for backward compat
		Assert.Contains("XamlResourceId", compiledSource, StringComparison.Ordinal);
	}

	[Fact]
	public void CompiledCss_EmptyStylesheet()
	{
		var css = "/* just a comment */";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var cssFile = new AdditionalCssFile("Empty.css", css, ManifestResourceName: "MyApp.Empty.css", TargetPath: "Empty.css");
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, cssFile);

		Assert.False(result.Diagnostics.Any());

		var compiledSource = result.Results.Single().GeneratedSources
			.Single(gs => gs.HintName.Contains("compiled", StringComparison.Ordinal)).SourceText.ToString();

		Assert.Contains("__CompiledCss_Empty", compiledSource, StringComparison.Ordinal);
		Assert.Contains("Array.Empty", compiledSource, StringComparison.Ordinal);
	}

	[Fact]
	public void CompiledCss_MultipleSelectors()
	{
		var css =
"""
.a, .b { color: red; }
stacklayout > label { font-size: 20; }
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var cssFile = new AdditionalCssFile("Multi.css", css, ManifestResourceName: "MyApp.Multi.css", TargetPath: "Multi.css");
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, cssFile);

		Assert.False(result.Diagnostics.Any());

		var compiledSource = result.Results.Single().GeneratedSources
			.Single(gs => gs.HintName.Contains("compiled", StringComparison.Ordinal)).SourceText.ToString();

		Assert.Contains(".a, .b", compiledSource, StringComparison.Ordinal);
		Assert.Contains("stacklayout > label", compiledSource, StringComparison.Ordinal);
	}

	[Fact]
	public void CompiledCss_CommentsAreStripped()
	{
		var css =
"""
/* This is a header comment */
.primary {
    /* inline comment */
    color: red;
    background-color: blue; /* trailing comment */
}
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var cssFile = new AdditionalCssFile("Comments.css", css, ManifestResourceName: "MyApp.Comments.css", TargetPath: "Comments.css");
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, cssFile);

		Assert.False(result.Diagnostics.Any());

		var compiledSource = result.Results.Single().GeneratedSources
			.Single(gs => gs.HintName.Contains("compiled", StringComparison.Ordinal)).SourceText.ToString();

		// Comments should not appear in output
		Assert.DoesNotContain("header comment", compiledSource, StringComparison.Ordinal);
		Assert.DoesNotContain("inline comment", compiledSource, StringComparison.Ordinal);
		Assert.DoesNotContain("trailing comment", compiledSource, StringComparison.Ordinal);

		// But properties should
		Assert.Contains("color", compiledSource, StringComparison.Ordinal);
		Assert.Contains("background-color", compiledSource, StringComparison.Ordinal);
	}

	[Fact]
	public void CompiledCss_ModifiedCss_RegeneratesFactory()
	{
		var css = ".a { color: red; }";
		var newCss = ".a { color: blue; } .b { font-size: 14; }";

		var cssFile = new AdditionalCssFile("Mod.css", css, ManifestResourceName: "MyApp.Mod.css", TargetPath: "Mod.css");
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var result = SourceGeneratorDriver.RunGeneratorWithChanges<XamlGenerator>(compilation, ApplyChanges, cssFile);

		var compiled1 = result.result1.Results.Single().GeneratedSources
			.Single(gs => gs.HintName.Contains("compiled", StringComparison.Ordinal)).SourceText.ToString();
		var compiled2 = result.result2.Results.Single().GeneratedSources
			.Single(gs => gs.HintName.Contains("compiled", StringComparison.Ordinal)).SourceText.ToString();

		// Output should differ because CSS changed
		Assert.NotEqual(compiled1, compiled2);

		// New version should have the new rule
		Assert.Contains(".b", compiled2, StringComparison.Ordinal);
		Assert.Contains("blue", compiled2, StringComparison.Ordinal);

		(GeneratorDriver, Compilation) ApplyChanges(GeneratorDriver driver, Compilation compilation)
		{
			var newCssFile = new AdditionalCssFile("Mod.css", newCss, ManifestResourceName: "MyApp.Mod.css", TargetPath: "Mod.css");
			driver = driver.ReplaceAdditionalText(cssFile.Text, newCssFile.Text);
			return (driver, compilation);
		}
	}

	[Fact]
	public void CompiledCss_WithVariables_PreservedForRuntimeResolution()
	{
		var css =
"""
:root { --primary: #FF5733; --text-color: white; }
.card { background-color: var(--primary); color: var(--text-color); }
label { color: var(--missing, blue); }
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var cssFile = new AdditionalCssFile("Theme.css", css, ManifestResourceName: "MyApp.Theme.css", TargetPath: "Theme.css");
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, cssFile);

		Assert.False(result.Diagnostics.Any());

		var compiledSource = result.Results.Single().GeneratedSources
			.Single(gs => gs.HintName.Contains("compiled", StringComparison.Ordinal)).SourceText.ToString();

		// :root selector and custom property declarations should still be in output
		Assert.Contains(":root", compiledSource, StringComparison.Ordinal);
		Assert.Contains("--primary", compiledSource, StringComparison.Ordinal);
		Assert.Contains("#FF5733", compiledSource, StringComparison.Ordinal);
		Assert.Contains("--text-color", compiledSource, StringComparison.Ordinal);

		// var() references are kept and resolved at runtime, where variables from other stylesheets are in scope
		Assert.Contains("var(--primary)", compiledSource, StringComparison.Ordinal);
		Assert.Contains("var(--text-color)", compiledSource, StringComparison.Ordinal);
		Assert.Contains("var(--missing, blue)", compiledSource, StringComparison.Ordinal);
	}

	[Fact]
	public void CompiledCss_CrossFileVariableReference_IsNotBlanked()
	{
		var css =
"""
label { color: var(--defined-in-another-file); }
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var cssFile = new AdditionalCssFile("Recursive.css", css, ManifestResourceName: "MyApp.Recursive.css", TargetPath: "Recursive.css");
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, cssFile);

		Assert.False(result.Diagnostics.Any());

		var compiledSource = result.Results.Single().GeneratedSources
			.Single(gs => gs.HintName.Contains("compiled", StringComparison.Ordinal)).SourceText.ToString();

		// A variable declared in another stylesheet must survive compilation so the runtime can resolve it
		Assert.Contains("var(--defined-in-another-file)", compiledSource, StringComparison.Ordinal);
	}

	[Fact]
	public void CompiledCss_ShorthandExpanded_AtCompileTime()
	{
		var css =
"""
button { border: 2 solid rgb(255, 0, 0); }
label { font: italic bold 16 Arial; }
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var cssFile = new AdditionalCssFile("Shorthand.css", css, ManifestResourceName: "MyApp.Shorthand.css", TargetPath: "Shorthand.css");
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, cssFile);

		Assert.False(result.Diagnostics.Any());

		var compiledSource = result.Results.Single().GeneratedSources
			.Single(gs => gs.HintName.Contains("compiled", StringComparison.Ordinal)).SourceText.ToString();

		// border shorthand should NOT appear — should be expanded to border-width and border-color
		Assert.DoesNotContain("\"border\"", compiledSource, StringComparison.Ordinal);
		Assert.Contains("border-width", compiledSource, StringComparison.Ordinal);
		Assert.Contains("border-color", compiledSource, StringComparison.Ordinal);
		Assert.Contains("\"rgb(255, 0, 0)\"", compiledSource, StringComparison.Ordinal);

		// font shorthand should NOT appear — should be expanded
		Assert.DoesNotContain("\"font\"", compiledSource, StringComparison.Ordinal);
		Assert.Contains("font-style", compiledSource, StringComparison.Ordinal);
		Assert.Contains("font-weight", compiledSource, StringComparison.Ordinal);
		Assert.Contains("font-size", compiledSource, StringComparison.Ordinal);
		Assert.Contains("font-family", compiledSource, StringComparison.Ordinal);
	}

	[Fact]
	public void CompiledCss_DeclaresImportancePerOccurrence()
	{
		const string css = "label { color: red !important; color: blue; }";
		const string fileName = "Cascade.css";
		var cssFile = new AdditionalCssFile(fileName, css, TargetPath: fileName);
		var compilation = CreateMauiCompilation(nameof(CompiledCss_DeclaresImportancePerOccurrence));
		var result = RunGenerator<XamlGenerator>(compilation, cssFile);
		Assert.Empty(result.Diagnostics);
		var updated = compilation.AddSyntaxTrees(result.GeneratedTrees);
		using var stream = new MemoryStream();
		var emit = updated.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));

		var assembly = System.Reflection.Assembly.Load(stream.ToArray());
		System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
		var sheet = StyleSheets.StyleSheet.FromResource(fileName, assembly);
		var label = new Label();
		var page = new ContentPage();
		page.Resources.Add(sheet);
		page.Content = label;
		Assert.Equal(Colors.Red, label.TextColor);
	}

	[Fact]
	public void CompiledCss_DeferredShorthandOccurrencesKeepTheirLonghands()
	{
		const string css = """
			:root { --border-color: red; --border-width: 3px; }
			button { border: var(--border-color) !important; border: var(--border-width); }
			button { border-color: blue; }
			.override-width { border-width: 5px; }
			""";
		const string fileName = "DeferredBorder.css";
		var compilation = CreateMauiCompilation(nameof(CompiledCss_DeferredShorthandOccurrencesKeepTheirLonghands));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalCssFile(fileName, css, TargetPath: fileName));
		Assert.Empty(result.Diagnostics);
		var updated = compilation.AddSyntaxTrees(result.GeneratedTrees);
		using var stream = new MemoryStream();
		var emit = updated.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));

		var assembly = System.Reflection.Assembly.Load(stream.ToArray());
		System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
		var button = new Button();
		var wider = new Button { StyleClass = new[] { "override-width" } };
		var page = new ContentPage();
		page.Resources.Add(StyleSheets.StyleSheet.FromResource(fileName, assembly));
		page.Content = new VerticalStackLayout { Children = { button, wider } };
		Assert.Equal(Colors.Red, button.BorderColor);
		Assert.Equal(3, button.BorderWidth);
		Assert.Equal(5, wider.BorderWidth);
	}

	[Fact]
	public void InlineXamlCss_DeclaresImportancePerOccurrence()
	{
		const string xaml = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" x:Class="Test.CascadePage">
			    <ContentPage.Resources>
			        <StyleSheet>label { color: red !important; color: blue; }</StyleSheet>
			    </ContentPage.Resources>
			    <Label />
			</ContentPage>
			""";
		const string code = """
			using Microsoft.Maui.Controls;
			namespace Test;
			public partial class CascadePage : ContentPage
			{
			    public CascadePage() => InitializeComponent();
			}
			""";
		const string path = "CascadePage.xaml";
		var xamlFile = new AdditionalFile(ToAdditionalText(path, xaml), "Xaml", path, path, path, null, null);
		var compilation = CreateMauiCompilation(nameof(InlineXamlCss_DeclaresImportancePerOccurrence))
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, xamlFile);
		Assert.Empty(result.Diagnostics);
		Assert.Contains(result.GeneratedTrees, tree => tree.ToString().Contains("StyleSheet.CreateCompiled", StringComparison.Ordinal));
		using var stream = new MemoryStream();
		var emit = compilation.AddSyntaxTrees(result.GeneratedTrees).Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));
		var assembly = System.Reflection.Assembly.Load(stream.ToArray());
		var page = Assert.IsAssignableFrom<ContentPage>(Activator.CreateInstance(assembly.GetType("Test.CascadePage", throwOnError: true)!));
		Assert.Equal(Colors.Red, Assert.IsType<Label>(page.Content).TextColor);
	}

	[Fact]
	public void CompiledCss_ImportantTracked_AtCompileTime()
	{
		var css =
"""
label { color: red !important; background-color: blue; }
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var cssFile = new AdditionalCssFile("Important.css", css, ManifestResourceName: "MyApp.Important.css", TargetPath: "Important.css");
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, cssFile);

		Assert.False(result.Diagnostics.Any());

		var compiledSource = result.Results.Single().GeneratedSources
			.Single(gs => gs.HintName.Contains("compiled", StringComparison.Ordinal)).SourceText.ToString();

		// !important should be stripped from the value
		Assert.DoesNotContain("!important", compiledSource, StringComparison.Ordinal);
		// But importantProperties array should be emitted
		Assert.Contains("\"color\"", compiledSource, StringComparison.Ordinal);
		// The value should be clean
		Assert.Contains("red", compiledSource, StringComparison.Ordinal);
	}

	[Fact]
	public void CompiledCss_CalcAndUnits_ResolvedAtCompileTime()
	{
		var css =
"""
label { font-size: 1.5rem; margin: calc((1rem + 2px) + 3px); padding: 20px; }
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var cssFile = new AdditionalCssFile("Units.css", css, ManifestResourceName: "MyApp.Units.css", TargetPath: "Units.css");
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, cssFile);

		Assert.False(result.Diagnostics.Any());

		var compiledSource = result.Results.Single().GeneratedSources
			.Single(gs => gs.HintName.Contains("compiled", StringComparison.Ordinal)).SourceText.ToString();

		// 1.5rem should be resolved to 24 (1.5 * 16)
		Assert.Contains("24", compiledSource, StringComparison.Ordinal);
		// calc((1rem + 2px) + 3px) = 21
		Assert.Contains("\"21\"", compiledSource, StringComparison.Ordinal);
		// raw units should NOT appear
		Assert.DoesNotContain("1.5rem", compiledSource, StringComparison.Ordinal);
		Assert.DoesNotContain("calc(", compiledSource, StringComparison.Ordinal);
		Assert.DoesNotContain("20px", compiledSource, StringComparison.Ordinal);
	}

	[Fact]
	public void CompiledCss_MediaQuery_Parsed()
	{
		var css =
"""
label { color: red; }
@media (min-width: 768px) {
  label { color: blue; font-size: 20; }
  .container { max-width: 720; }
}
@charset "UTF-8";
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var cssFile = new AdditionalCssFile("Media.css", css, ManifestResourceName: "MyApp.Media.css", TargetPath: "Media.css");
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, cssFile);

		Assert.False(result.Diagnostics.Any());

		var compiledSource = result.Results.Single().GeneratedSources
			.Single(gs => gs.HintName.Contains("compiled", StringComparison.Ordinal)).SourceText.ToString();

		// Should contain base rule
		Assert.Contains("\"color\"", compiledSource, StringComparison.Ordinal);
		Assert.Contains("\"red\"", compiledSource, StringComparison.Ordinal);

		// Should contain CompiledCssMediaGroup with the condition
		Assert.Contains("CompiledCssMediaGroup", compiledSource, StringComparison.Ordinal);
		Assert.Contains("min-width: 768px", compiledSource, StringComparison.Ordinal);

		// Should contain media group rules
		Assert.Contains("\"blue\"", compiledSource, StringComparison.Ordinal);
		Assert.Contains(".container", compiledSource, StringComparison.Ordinal);

		// @charset should be silently skipped
		Assert.DoesNotContain("charset", compiledSource, StringComparison.Ordinal);
	}

	[Fact]
	public void CompiledCss_PrefersColorScheme_MediaQuery()
	{
		var css =
"""
:root { --bg: white; }
@media (prefers-color-scheme: dark) {
  :root { --bg: #222; }
}
label { background-color: var(--bg); }
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var cssFile = new AdditionalCssFile("Theme.css", css, ManifestResourceName: "MyApp.Theme.css", TargetPath: "Theme.css");
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, cssFile);

		Assert.False(result.Diagnostics.Any());

		var compiledSource = result.Results.Single().GeneratedSources
			.Single(gs => gs.HintName.Contains("compiled", StringComparison.Ordinal)).SourceText.ToString();

		// var(--bg) is resolved at runtime so the @media override of --bg can take effect
		Assert.Contains("var(--bg)", compiledSource, StringComparison.Ordinal);
		Assert.Contains("white", compiledSource, StringComparison.Ordinal);

		// Media group with dark theme condition
		Assert.Contains("prefers-color-scheme: dark", compiledSource, StringComparison.Ordinal);
		Assert.Contains("#222", compiledSource, StringComparison.Ordinal);
	}
	[Fact]
	public void CompiledCss_ImportantWithVariable_KeepsImportantProperties()
	{
		var css =
"""
:root { --c: red; }
label { color: var(--c) !important; }
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var cssFile = new AdditionalCssFile("ImportantVar.css", css, ManifestResourceName: "MyApp.ImportantVar.css", TargetPath: "ImportantVar.css");
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, cssFile);

		Assert.False(result.Diagnostics.Any());

		var compiledSource = result.Results.Single().GeneratedSources
			.Single(gs => gs.HintName.Contains("compiled", StringComparison.Ordinal)).SourceText.ToString();

		Assert.Contains("new string[] { \"color\" }", compiledSource, StringComparison.Ordinal);
	}

	[Fact]
	public async System.Threading.Tasks.Task CompiledCss_CommentInsideValue_DoesNotHang()
	{
		var css =
"""
label { color: red /* note; with } braces */; font-size: 14; }
button { color: blue; }
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var cssFile = new AdditionalCssFile("CommentValue.css", css, ManifestResourceName: "MyApp.CommentValue.css", TargetPath: "CommentValue.css");

		var run = System.Threading.Tasks.Task.Run(() => SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, cssFile));
		var completed = await System.Threading.Tasks.Task.WhenAny(run, System.Threading.Tasks.Task.Delay(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
		Assert.True(completed == run, "Generator did not complete");

		var compiledSource = (await run).Results.Single().GeneratedSources
			.Single(gs => gs.HintName.Contains("compiled", StringComparison.Ordinal)).SourceText.ToString();

		Assert.DoesNotContain("note", compiledSource, StringComparison.Ordinal);
		Assert.Contains("\"red\"", compiledSource, StringComparison.Ordinal);
		Assert.Contains("\"font-size\"", compiledSource, StringComparison.Ordinal);
		Assert.Contains("\"blue\"", compiledSource, StringComparison.Ordinal);
	}

	[Fact]
	public void CompiledCss_SameFileNameInDifferentFolders_GeneratesDistinctClasses()
	{
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var cssA = new AdditionalCssFile("Views/app.css", "label { color: red; }", ManifestResourceName: "MyApp.Views.app.css", TargetPath: "Views/app.css");
		var cssB = new AdditionalCssFile("Styles/app.css", "label { color: blue; }", ManifestResourceName: "MyApp.Styles.app.css", TargetPath: "Styles/app.css");
		// RunGenerator asserts that the output compiles, i.e. no duplicate type definitions
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, [cssA, cssB]);

		Assert.False(result.Diagnostics.Any());

		var compiled = result.Results.Single().GeneratedSources
			.Where(gs => gs.HintName.Contains("compiled", StringComparison.Ordinal))
			.Select(gs => gs.SourceText.ToString())
			.ToArray();
		Assert.Equal(2, compiled.Length);

		static string ClassName(string source)
			=> System.Text.RegularExpressions.Regex.Match(source, @"internal static class (\w+)").Groups[1].Value;
		Assert.NotEqual(ClassName(compiled[0]), ClassName(compiled[1]));
	}

	[Theory]
	[InlineData('\u0085', "0085")]
	[InlineData('\u2028', "2028")]
	[InlineData('\u2029', "2029")]
	public void CompiledCssEscapesCSharpNewlines(char newline, string escape)
	{
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var css = new AdditionalCssFile("Styles.css", $"label {{ font-family: A{newline}B; }}");
		var result = RunGenerator<XamlGenerator>(compilation, css);
		var source = result.Results.Single().GeneratedSources.Single(s => s.HintName.EndsWith(".compiled.css.sg.cs", StringComparison.Ordinal)).SourceText;
		Assert.Contains($"A\\u{escape}B", source.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public void CompiledCssPreservesStringValuesAndDeferredShorthands()
	{
		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var css = new AdditionalCssFile("Styles.css",
			"entry { -maui-placeholder: 20px; } :root { --border: 2 solid red; } button { border: var(--border); }");
		var result = RunGenerator<XamlGenerator>(compilation, css);
		var source = result.Results.Single().GeneratedSources.Single(s => s.HintName.EndsWith(".compiled.css.sg.cs", StringComparison.Ordinal)).SourceText.ToString();
		Assert.Contains("\"-maui-placeholder\", \"20px\"", source, StringComparison.Ordinal);
		Assert.Contains("\"border\", \"var(--border)\"", source, StringComparison.Ordinal);
	}

	[Fact]
	public void CssResourceWithoutCompiledRuntimeUsesLegacyMetadata()
	{
		var compilation = CreateMauiCompilation();
		var controls = compilation.References.Single(r => r.Display == typeof(Button).Assembly.Location);
		compilation = compilation.RemoveReferences(controls);
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalCssFile("Legacy.css", "label { color: red; }"),
			assertNoCompilationErrors: false);
		Assert.DoesNotContain(result.GeneratedTrees, t => t.FilePath.EndsWith(".compiled.css.sg.cs", StringComparison.Ordinal));
		Assert.Contains(result.GeneratedTrees, t => t.ToString().Contains("XamlResourceId", StringComparison.Ordinal));
	}

	[Fact]
	public void CompiledCssRegenerationUpdatesAndCompilesFactory()
	{
		var compilation = CreateMauiCompilation();
		var css = new AdditionalCssFile("Mutable.css", "label { color: red; }");
		var edited = new AdditionalCssFile("Mutable.css", "label { color: blue; }");
		var (_, updated, output, _) = RunGeneratorWithChangesAndUpdateCompilation<XamlGenerator>(compilation,
			(driver, input) => (driver.ReplaceAdditionalText(css.Text, edited.Text), input), css);
		Assert.Contains("\"blue\"", updated.GeneratedTrees.Single(t => t.FilePath.EndsWith(".compiled.css.sg.cs", StringComparison.Ordinal)).ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(output.GetDiagnostics(TestContext.Current.CancellationToken), d => d.Severity == DiagnosticSeverity.Error
			&& d.Location.SourceTree?.FilePath.EndsWith(".compiled.css.sg.cs", StringComparison.Ordinal) == true);
	}
}
