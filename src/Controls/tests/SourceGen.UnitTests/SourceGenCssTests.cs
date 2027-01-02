using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Microsoft.Maui.Controls.SourceGen;
using Microsoft.Maui.Controls.SourceGen.Css;
using Microsoft.Maui.Graphics;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen.SourceGeneratorDriver;

namespace Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;

public class SourceGenCssTests : SourceGenTestsBase
{
	private record AdditionalCssFile(string Path, string Content, string? RelativePath = null, string? TargetPath = null, string? ManifestResourceName = null, string? TargetFramework = null, bool? Enhanced = null)
		: AdditionalFile(Text: SourceGeneratorDriver.ToAdditionalText(Path, Content), Kind: "Css", RelativePath: RelativePath ?? Path, TargetPath: TargetPath, ManifestResourceName: ManifestResourceName ?? Path, TargetFramework: TargetFramework, NoWarn: "", EnhancedCss: Enhanced);

	private record AdditionalXamlFile(string Path, string Content, string? RelativePath = null, string? TargetPath = null, string? ManifestResourceName = null, string? TargetFramework = null, bool? Enhanced = null)
		: AdditionalFile(Text: SourceGeneratorDriver.ToAdditionalText(Path, Content), Kind: "Xaml", RelativePath: RelativePath ?? Path, TargetPath: TargetPath, ManifestResourceName: ManifestResourceName ?? Path, TargetFramework: TargetFramework, NoWarn: "", EnhancedCss: Enhanced);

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

		var generated = result.Results.Single().GeneratedSources.Single(gs => gs.HintName.EndsWith(".css.sg.cs", StringComparison.OrdinalIgnoreCase)).SourceText.ToString();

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
		var output1 = result1.GeneratedSources.Single(gs => gs.HintName.EndsWith(".css.sg.cs", StringComparison.OrdinalIgnoreCase)).SourceText.ToString();
		var output2 = result2.GeneratedSources.Single(gs => gs.HintName.EndsWith(".css.sg.cs", StringComparison.OrdinalIgnoreCase)).SourceText.ToString();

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

	static string CompiledSource(GeneratorDriverRunResult result)
		=> result.Results.Single().GeneratedSources.Single(gs => gs.HintName.EndsWith(".css.compiled.sg.cs", StringComparison.Ordinal)).SourceText.ToString();

	[Fact]
	public void CompiledCssRegistersRulesForTheResourcePath()
	{
		var css =
"""
.primary { background-color: #FF5733; font-size: 16; }
label { color: white; }
""";
		var cssFile = new AdditionalCssFile("Styles/App.css", css, ManifestResourceName: "MyApp.Styles.App.css", TargetPath: "Styles/App.css");
		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(), cssFile);

		Assert.Empty(result.Diagnostics);
		var source = CompiledSource(result);
		Assert.Contains("[global::System.Runtime.CompilerServices.ModuleInitializer]", source, StringComparison.Ordinal);
		Assert.Contains("RegisterCompiled(typeof(__CompiledCss_Styles_App_", source, StringComparison.Ordinal);
		Assert.Contains(".Assembly, \"Styles/App.css\", GetRules)", source, StringComparison.Ordinal);
		Assert.Contains("if (global::Microsoft.Maui.Controls.StyleSheets.StyleSheet.IsCompiledCssEnabled)", source, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.StyleSheets.CompiledCssRule(\".primary \", ", source, StringComparison.Ordinal);
		Assert.Contains("KeyValuePair<string, string>(\"background-color\", \"#FF5733\")", source, StringComparison.Ordinal);
		// The resource id attribute is emitted once, by the CSS code-behind.
		Assert.DoesNotContain("XamlResourceId", source, StringComparison.Ordinal);
	}

	[Fact]
	public void CompiledCssForCommentOnlyStylesheetHasNoRules()
	{
		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(), new AdditionalCssFile("Empty.css", "/* just a comment */", TargetPath: "Empty.css"));

		Assert.Empty(result.Diagnostics);
		Assert.Contains("global::System.Array.Empty<global::Microsoft.Maui.Controls.StyleSheets.CompiledCssRule>()", CompiledSource(result), StringComparison.Ordinal);
	}

	[Fact]
	public void CompiledCssSameFileNameInDifferentFoldersGeneratesDistinctClasses()
	{
		var cssA = new AdditionalCssFile("Views/app.css", "label { color: red; }", TargetPath: "Views/app.css");
		var cssB = new AdditionalCssFile("Styles/app.css", "label { color: blue; }", TargetPath: "Styles/app.css");
		// RunGenerator asserts that the output compiles, i.e. no duplicate type definitions
		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(), [cssA, cssB]);

		var classNames = result.Results.Single().GeneratedSources
			.Where(gs => gs.HintName.EndsWith(".css.compiled.sg.cs", StringComparison.Ordinal))
			.Select(gs => System.Text.RegularExpressions.Regex.Match(gs.SourceText.ToString(), @"internal static class (\w+)").Groups[1].Value)
			.ToArray();
		Assert.Equal(2, classNames.Length);
		Assert.NotEqual(classNames[0], classNames[1]);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void CompiledCssHintNamesDoNotCollideWithCssMetadata(bool enhanced)
	{
		var app = new AdditionalCssFile("Styles/app.css", "label { color: red; }", ManifestResourceName: "App", TargetPath: "Styles/app.css", Enhanced: enhanced);
		var compiled = new AdditionalCssFile("Styles/app.compiled.css", "label { color: blue; }", ManifestResourceName: "Compiled", TargetPath: "Styles/app.compiled.css", Enhanced: enhanced);
		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(), [app, compiled]);

		Assert.Empty(result.Diagnostics);
		var sources = result.Results.Single().GeneratedSources;
		foreach (var path in new[] { "Styles/app.css", "Styles/app.compiled.css" })
		{
			Assert.Single(sources, s => s.SourceText.ToString().Contains("XamlResourceId", StringComparison.Ordinal)
				&& s.SourceText.ToString().Contains($"\"{path}\"", StringComparison.Ordinal));
			Assert.Single(sources, s => s.SourceText.ToString().Contains($".Assembly, \"{path}\", GetRules", StringComparison.Ordinal));
		}
	}

	[Theory]
	[InlineData('\u0085', "0085")]
	[InlineData('\u2028', "2028")]
	[InlineData('\u2029', "2029")]
	public void CompiledCssEscapesCSharpNewlines(char newline, string escape)
	{
		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(), new AdditionalCssFile("Styles.css", $"label {{ font-family: A{newline}B; }}", TargetPath: "Styles.css"));
		Assert.Contains($"A\\u{escape}B", CompiledSource(result), StringComparison.Ordinal);
	}

	[Fact]
	public void CssResourceWithoutCompiledRuntimeUsesLegacyMetadata()
	{
		var compilation = CreateMauiCompilation();
		var controls = compilation.References.Single(r => r.Display == typeof(Button).Assembly.Location);
		compilation = compilation.RemoveReferences(controls);
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalCssFile("Legacy.css", "label { color: red; }", TargetPath: "Legacy.css"),
			assertNoCompilationErrors: false);
		Assert.DoesNotContain(result.GeneratedTrees, t => t.FilePath.EndsWith(".css.compiled.sg.cs", StringComparison.Ordinal));
		Assert.Contains(result.GeneratedTrees, t => t.ToString().Contains("XamlResourceId", StringComparison.Ordinal));
	}

	[Fact]
	public void CssResourceWithoutModuleInitializerUsesLegacyMetadata()
	{
		const string api = """
			namespace Microsoft.Maui.Controls
			{
				public sealed class XmlnsDefinitionAttribute(string xmlNamespace, string target) : System.Attribute { }
				public sealed class XmlnsPrefixAttribute(string xmlNamespace, string prefix) : System.Attribute { }
			}
			namespace Microsoft.Maui.Controls.StyleSheets
			{
				public sealed class CompiledCssRule(string selector, System.Collections.Generic.KeyValuePair<string, string>[] declarations);
				public class StyleSheet
				{
					public static StyleSheet CreateCompiled(CompiledCssRule[] rules) => throw new System.NotImplementedException();
					public static bool IsCompiledCssEnabled => true;
					public static void RegisterCompiled(System.Reflection.Assembly assembly, string path, System.Func<CompiledCssRule[]> factory) { }
				}
			}
			namespace Microsoft.Maui.Controls.Xaml
			{
				public sealed class XamlResourceIdAttribute : System.Attribute
				{
					public XamlResourceIdAttribute(string resourceId, string path, System.Type type) { }
				}
			}
			""";
		var reference = MetadataReference.CreateFromFile(Path.Combine(AppContext.BaseDirectory, "ReferenceAssemblies", "netstandard.dll"));
		var compilation = CSharpCompilation.Create("LegacyCss",
			syntaxTrees: [CSharpSyntaxTree.ParseText(api, cancellationToken: TestContext.Current.CancellationToken)],
			references: [reference],
			options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		Assert.True(CssCodeGenerator.CanEmitCompiledCss(compilation));
		Assert.Null(compilation.GetTypeByMetadataName("System.Runtime.CompilerServices.ModuleInitializerAttribute"));

		var result = RunGenerator<XamlGenerator>(compilation,
			new AdditionalCssFile("Legacy.css", "label { color: red; }", ManifestResourceName: "LegacyCss.Legacy.css", TargetPath: "Legacy.css"));

		var metadata = Assert.Single(result.GeneratedTrees, t => t.FilePath.EndsWith("Legacy.css.sg.cs", StringComparison.Ordinal));
		Assert.Contains("XamlResourceId(\"LegacyCss.Legacy.css\", \"Legacy.css\", null)", metadata.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(result.GeneratedTrees, t => t.FilePath.EndsWith(".css.compiled.sg.cs", StringComparison.Ordinal));
		Assert.Empty(compilation.AddSyntaxTrees(result.GeneratedTrees).GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error));
	}

	[Fact]
	public void CompiledCssRegenerationUpdatesAndCompiles()
	{
		var css = new AdditionalCssFile("Mutable.css", "label { color: red; }", TargetPath: "Mutable.css");
		var edited = new AdditionalCssFile("Mutable.css", "label { color: blue; }", TargetPath: "Mutable.css");
		var (_, updated, output, _) = RunGeneratorWithChangesAndUpdateCompilation<XamlGenerator>(CreateMauiCompilation(),
			(driver, input) => (driver.ReplaceAdditionalText(css.Text, edited.Text), input), css);
		Assert.Contains("\"blue\"", updated.GeneratedTrees.Single(t => t.FilePath.EndsWith(".css.compiled.sg.cs", StringComparison.Ordinal)).ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(output.GetDiagnostics(TestContext.Current.CancellationToken), d => d.Severity == DiagnosticSeverity.Error
			&& d.Location.SourceTree?.FilePath.EndsWith(".css.compiled.sg.cs", StringComparison.Ordinal) == true);
	}

	[Theory]
	[InlineData("@media (min-width: 768px) { label { color: red; } }", "at-rules are not supported.", 1, 1)]
	[InlineData("label { color: red; }\nlabel:hover { color: blue; }", "invalid selector 'label:hover'.", 2, 1)]
	[InlineData("label { color: red; color: blue; }", "property 'color' is declared more than once in the same rule.", 1, 21)]
	[InlineData("{ color: red; }\n{ color: blue; }", "more than one rule has an empty selector.", 2, 1)]
	[InlineData("label { color: red; } }", "invalid selector '}'.", 1, 23)]
	[InlineData("label { color: red; } [disabled] { color: blue; }", "invalid selector '[disabled]'.", 1, 23)]
	[InlineData("label.{color:red;} label{opacity:0.5;}", "invalid selector 'label.'.", 1, 1)]
	public void CssRejectedByRuntimeParserIsNotCompiled(string css, string message, int line, int column)
	{
		Assert.ThrowsAny<Exception>(() => Microsoft.Maui.Controls.StyleSheets.StyleSheet.FromString(css));

		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(), new AdditionalCssFile("Bad.css", css, TargetPath: "Bad.css"));

		Assert.DoesNotContain(result.GeneratedTrees, t => t.FilePath.EndsWith(".css.compiled.sg.cs", StringComparison.Ordinal));
		var diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal("MAUIG1050", diagnostic.Id);
		Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
		Assert.Contains(message, diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
		var position = diagnostic.Location.GetLineSpan().StartLinePosition;
		Assert.Equal((line, column), (position.Line + 1, position.Character + 1));
	}

	[Fact]
	public void CssDeclarationWithoutSemicolonIsReportedAsIgnored()
	{
		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(), new AdditionalCssFile("Unterminated.css", "label {\n  color: red;\n  font-size: 20\n}", TargetPath: "Unterminated.css"));

		var diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal("MAUIG1051", diagnostic.Id);
		Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
		Assert.Contains("'font-size'", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
		Assert.Equal(2, diagnostic.Location.GetLineSpan().StartLinePosition.Line);
		Assert.DoesNotContain("font-size", CompiledSource(result), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("label { color: red; }", true, true)]
	[InlineData("label {", false, true)]
	[InlineData("label /* { */", false, false)]
	public void InlineXamlCssIsCompiled(string css, bool hasRules, bool requiresCss)
	{
		var xaml = $$"""
<?xml version="1.0" encoding="utf-8" ?>
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" x:Class="Test.InlinePage">
	<ContentPage.Resources>
		<StyleSheet>{{css}}</StyleSheet>
	</ContentPage.Resources>
</ContentPage>
""";
		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(), new AdditionalXamlFile("InlinePage.xaml", xaml));

		if (!hasRules && requiresCss)
			Assert.Equal("MAUIG1051", Assert.Single(result.Diagnostics).Id);
		else
			Assert.Empty(result.Diagnostics);

		var generated = result.GeneratedTrees.Single(t => t.FilePath.EndsWith(".xsg.cs", StringComparison.OrdinalIgnoreCase));
		var guards = generated.GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<ConditionalExpressionSyntax>().Where(
			node => node.Condition.ToString() == "global::Microsoft.Maui.Controls.StyleSheets.StyleSheet.IsCompiledCssEnabled");
		if (!requiresCss)
		{
			Assert.Empty(guards);
			Assert.Contains("StyleSheet.CreateCompiled(global::System.Array.Empty<", generated.ToString(), StringComparison.Ordinal);
			return;
		}

		var guard = Assert.Single(guards);
		Assert.Contains("StyleSheet.CreateCompiled(", guard.WhenTrue.ToString(), StringComparison.Ordinal);
		Assert.Contains(hasRules ? "\"color\", \"red\"" : "global::System.Array.Empty<", guard.WhenTrue.ToString(), StringComparison.Ordinal);
		Assert.IsType<ThrowExpressionSyntax>(guard.WhenFalse);
		Assert.DoesNotContain("CompiledCssRule", guard.WhenFalse.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public void InlineXamlCssRejectedByRuntimeParserIsParsedAtRuntime()
	{
		var xaml =
"""
<?xml version="1.0" encoding="utf-8" ?>
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" x:Class="Test.InlinePage">
	<ContentPage.Resources>
		<StyleSheet>@media (min-width: 768px) { label { color: red; } }</StyleSheet>
	</ContentPage.Resources>
</ContentPage>
""";
		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(), new AdditionalXamlFile("InlinePage.xaml", xaml));

		Assert.Equal("MAUIG1050", Assert.Single(result.Diagnostics).Id);
		var generated = result.Results.Single().GeneratedSources.Single(gs => gs.HintName.EndsWith(".xsg.cs", StringComparison.OrdinalIgnoreCase)).SourceText.ToString();
		Assert.Contains("StyleSheet.FromString(@\"@media", generated, StringComparison.Ordinal);
	}

	public static TheoryData<string> CssAcceptedByRuntimeParser => new()
	{
		"",
		"label",
		".primary { background-color: #FF5733; font-size: 16; }\nlabel { color: white; }\n#myButton { opacity: 0.8; }",
		".a, .b { color: red; } stacklayout > label { font-size: 20; }",
		"* { color: red; } stacklayout label + button ~ entry { color: blue; } ^contentview { color: green; } .a .b{color:red;}",
		"label{color:red;background-color:blue;}",
		"label { color: red }",
		"label { color: red ; font-size:12; }",
		"/* header */ label /* between */ .a { /* inside */ color: red /* note; with } braces */; }",
		"label { background-image: url(http://example.com/a.png); }",
		"{ color: red; } label { color: blue; }",
		"label { : red; color: ; ; }",
		"-x { color: red; }",
		"label\r\n{\r\n\tcolor: red;\r\n}\r\n",
		"label { font-family: \"Open Sans\"; -maui-placeholder: a\\b; }",
		"label { color: red; ",
		"label { color: red; } button",
		"label { color: red; } button.",
	};

	[Theory]
	[MemberData(nameof(CssAcceptedByRuntimeParser))]
	public void CompiledCssBuildsTheSameStyleSheetAsTheRuntimeParser(string css)
	{
		var expected = Describe(Microsoft.Maui.Controls.StyleSheets.StyleSheet.FromString(css));

		var compilation = CreateMauiCompilation($"CompiledCss{Guid.NewGuid():N}");
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalCssFile("Equivalence.css", css, TargetPath: "Equivalence.css"));
		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning);

		using var stream = new MemoryStream();
		var emit = compilation.AddSyntaxTrees(result.GeneratedTrees).Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));
		var assembly = Assembly.Load(stream.ToArray());
		var factory = assembly.GetTypes().Single(t => t.Name.StartsWith("__CompiledCss_", StringComparison.Ordinal));
		var rules = (Microsoft.Maui.Controls.StyleSheets.CompiledCssRule[])factory.GetMethod("GetRules", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null)!;

		Assert.Equal(expected, Describe(Microsoft.Maui.Controls.StyleSheets.StyleSheet.CreateCompiled(rules)));
	}

	[Theory]
	[InlineData("@media (min-width: 768px) { label { color: red; } }", true)]
	[InlineData("label:hover { color: blue; }", true)]
	[InlineData("label { color: red; color: blue; }", true)]
	[InlineData("label { color: red; } [disabled] { color: blue; }", false)]
	[InlineData("@import \"unfinished\\", false)]
	public void CssRejectedByRuntimeParserHintsAtEnhancedCssWhenItSupportsIt(string css, bool hint)
	{
		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(), new AdditionalCssFile("Bad.css", css, TargetPath: "Bad.css"));

		var diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal("MAUIG1050", diagnostic.Id);
		var message = diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture);
		Assert.Equal(hint, message.Contains("MauiEnhancedCssEnabled", StringComparison.Ordinal));
	}

	public static TheoryData<string> EnhancedCss => new()
	{
		"",
		":root { --accent: #512BD4; } label { color: var(--accent) !important; }",
		"@charset \"utf-8\"; @import \"theme.css\"; @import url(other.css); label { color: red }",
		"label { color: red; } @media screen\n  and (min-width: 768px), (prefers-color-scheme: dark) { label, .b { color: blue; } } label { color: green; }",
		"button:not(:disabled):hover, [class~=x] > label:first-child { font: italic 700 1rem/1.2 \"Open Sans\", sans-serif; margin: calc(1rem + 2px) 0; }",
		"label { font-family: \"A\\\"B\"; content: '}'; } /* } */ @font-face { font-family: x; } @supports (display: grid) { label { color: red; } }",
		"label { color: red; ",
		"@import \"unfinished\\",
	};

	[Theory]
	[MemberData(nameof(EnhancedCss))]
	public void EnhancedCompiledCssHasTheRulesOfTheRuntimeParser(string css)
	{
		var compilation = CreateMauiCompilation($"EnhancedCss{Guid.NewGuid():N}");
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalCssFile("Styles/Enhanced.css", css, TargetPath: "Styles/Enhanced.css", Enhanced: true));
		Assert.DoesNotContain(result.Diagnostics, d => d.Severity >= DiagnosticSeverity.Warning);
		Assert.Contains("RegisterCompiledEnhancedCss(", CompiledSource(result), StringComparison.Ordinal);
		Assert.Contains("""
			if (global::Microsoft.Maui.Controls.StyleSheets.StyleSheet.IsCompiledCssEnabled && global::Microsoft.Maui.Controls.StyleSheets.StyleSheet.IsCompiledEnhancedCssEnabled)
			                global::Microsoft.Maui.Controls.StyleSheets.StyleSheet.RegisterCompiledEnhancedCss(
			""", CompiledSource(result), StringComparison.Ordinal);

		using var stream = new MemoryStream();
		var emit = compilation.AddSyntaxTrees(result.GeneratedTrees).Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));
		var factory = Assembly.Load(stream.ToArray()).GetTypes().Single(t => t.Name.StartsWith("__CompiledCss_", StringComparison.Ordinal));
		var rules = (Microsoft.Maui.Controls.StyleSheets.CompiledCssRule[])factory.GetMethod("GetRules", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null)!;

		var parsed = Microsoft.Maui.Controls.StyleSheets.CssSheetParser.Parse(css);
		Assert.Equal(parsed.Rules.Select(r => (r.Selector, r.Media ?? "", string.Join(";", r.Declarations))),
			rules.Select(r => (r.Selector, r.Media ?? "", string.Join(";", r.Declarations))));
		foreach (var import in parsed.Imports)
			Assert.Contains($"\"{import}\"", CompiledSource(result), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(true, "label { color: red; }", false)]
	[InlineData(false, "label { color: red; }", false)]
	[InlineData(false, "label {", true)]
	public void EnhancedCssFallsBackWhenEnhancedApisAreMissing(bool hasLegacyGuard, string css, bool hasIgnoredRule)
	{
		var xaml = $$"""
<local:LegacyCssPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" xmlns:local="clr-namespace:Test" x:Class="Test.InlinePage">
	<local:LegacyCssPage.Sheet>
		<StyleSheet>{{css}}</StyleSheet>
	</local:LegacyCssPage.Sheet>
</local:LegacyCssPage>
""";
		var guard = hasLegacyGuard ? "public static bool IsCompiledCssEnabled => true;" : "";
		var legacyCssApi = CSharpSyntaxTree.ParseText($$"""
namespace Microsoft.Maui.Controls.StyleSheets
{
	public sealed class CompiledCssRule(string selector, System.Collections.Generic.KeyValuePair<string, string>[] declarations);

	public sealed class StyleSheet
	{
		public static StyleSheet CreateCompiled(CompiledCssRule[] rules) => throw new System.NotImplementedException();
		public static StyleSheet FromString(string css) => throw new System.NotImplementedException();
		{{guard}}
		public static void RegisterCompiled(System.Reflection.Assembly assembly, string path, System.Func<CompiledCssRule[]> factory) => throw new System.NotImplementedException();
	}
}

namespace Test
{
	public class LegacyCssPage : Microsoft.Maui.Controls.ContentPage
	{
		public Microsoft.Maui.Controls.StyleSheets.StyleSheet Sheet { get; set; }
	}
}
""", cancellationToken: TestContext.Current.CancellationToken);
		var compilation = CreateMauiCompilation().AddSyntaxTrees(legacyCssApi);
		var result = RunGenerator<XamlGenerator>(compilation,
			[new AdditionalCssFile("Legacy.css", "label { color: red; }", TargetPath: "Legacy.css", Enhanced: true),
			 new AdditionalXamlFile("InlinePage.xaml", xaml, Enhanced: true)]);

		if (hasIgnoredRule)
			Assert.Equal("MAUIG1051", Assert.Single(result.Diagnostics).Id);
		else
			Assert.Empty(result.Diagnostics);
		var inline = result.GeneratedTrees.Single(t => t.FilePath.EndsWith(".xsg.cs", StringComparison.OrdinalIgnoreCase)).ToString();
		if (hasLegacyGuard)
		{
			var compiled = CompiledSource(result);
			Assert.Contains("StyleSheet.RegisterCompiled(", compiled, StringComparison.Ordinal);
			Assert.DoesNotContain("RegisterCompiledEnhancedCss(", compiled, StringComparison.Ordinal);
			Assert.Contains("StyleSheet.CreateCompiled(", inline, StringComparison.Ordinal);
		}
		else
		{
			Assert.DoesNotContain(result.GeneratedTrees, t => t.FilePath.EndsWith(".css.compiled.sg.cs", StringComparison.Ordinal));
			Assert.Contains($"StyleSheet.FromString(@\"{css}\")", inline, StringComparison.Ordinal);
			Assert.DoesNotContain("StyleSheet.CreateCompiled(", inline, StringComparison.Ordinal);
		}
		Assert.DoesNotContain("CreateCompiledEnhancedCss(", inline, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("label { color: red; }")]
	[InlineData("@media (min-width: 20px) { label { color: red; } }")]
	public void EnhancedCssUsesRuntimeParsingWhenFeatureGuardIsMissing(string css)
	{
		var xaml = $$"""
<local:UnguardedCssPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" xmlns:local="clr-namespace:Test" x:Class="Test.InlinePage">
	<local:UnguardedCssPage.Sheet>
		<StyleSheet>{{css}}</StyleSheet>
	</local:UnguardedCssPage.Sheet>
</local:UnguardedCssPage>
""";
		var unguardedApi = CSharpSyntaxTree.ParseText("""
namespace Microsoft.Maui.Controls.StyleSheets
{
	public sealed class CompiledCssRule(string selector, System.Collections.Generic.KeyValuePair<string, string>[] declarations, string media);

	public sealed class StyleSheet
	{
		public static StyleSheet CreateCompiled(CompiledCssRule[] rules) => throw new System.NotImplementedException();
		public static StyleSheet CreateCompiledEnhancedCss(CompiledCssRule[] rules, string css) => throw new System.NotImplementedException();
		public static StyleSheet FromString(string css) => throw new System.NotImplementedException();
		public static bool IsCompiledCssEnabled => true;
		public static void RegisterCompiled(System.Reflection.Assembly assembly, string path, System.Func<CompiledCssRule[]> factory) { }
		public static void RegisterCompiledEnhancedCss(System.Reflection.Assembly assembly, string path, System.Func<CompiledCssRule[]> factory, string[] imports) { }
	}
}

namespace Test
{
	public class UnguardedCssPage : Microsoft.Maui.Controls.ContentPage
	{
		public Microsoft.Maui.Controls.StyleSheets.StyleSheet Sheet { get; set; }
	}
}
""", cancellationToken: TestContext.Current.CancellationToken);
		var compilation = CreateMauiCompilation().AddSyntaxTrees(unguardedApi);
		var result = RunGenerator<XamlGenerator>(compilation,
			[new AdditionalCssFile("Styles.css", css, TargetPath: "Styles.css", Enhanced: true),
			 new AdditionalXamlFile("InlinePage.xaml", xaml, Enhanced: true)]);

		Assert.Empty(result.Diagnostics);
		Assert.DoesNotContain(result.GeneratedTrees, t => t.FilePath.EndsWith(".css.compiled.sg.cs", StringComparison.Ordinal));
		Assert.Contains(result.GeneratedTrees, t => t.ToString().Contains("XamlResourceId", StringComparison.Ordinal));
		var inline = result.GeneratedTrees.Single(t => t.FilePath.EndsWith(".xsg.cs", StringComparison.OrdinalIgnoreCase)).ToString();
		Assert.Contains("StyleSheet.FromString(", inline, StringComparison.Ordinal);
		Assert.DoesNotContain("CreateCompiledEnhancedCss(", inline, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("""@import url("theme(1).css");""")]
	[InlineData("""@import url(theme\(1\).css);""")]
	public void EnhancedCssRegistersImportUrlsWithParentheses(string css)
	{
		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(),
			new AdditionalCssFile("Imports.css", css, TargetPath: "Imports.css", Enhanced: true));

		Assert.Empty(result.Diagnostics);
		Assert.Contains("\"theme(1).css\"", CompiledSource(result), StringComparison.Ordinal);
	}

	[Fact]
	public void EnhancedCssCompilesCommentSeparatedSelectorTokens()
	{
		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(),
			new AdditionalCssFile("Comments.css", "label/**/.primary { color: red; } label /**/.secondary { color: blue; }",
				TargetPath: "Comments.css", Enhanced: true));

		Assert.Empty(result.Diagnostics);
		var compiled = CompiledSource(result);
		Assert.Contains("\"label.primary\"", compiled, StringComparison.Ordinal);
		Assert.Contains("\"label .secondary\"", compiled, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("label::before", "label::before")]
	[InlineData("label:not(#)", "label:not(#)")]
	[InlineData("label//**/*#missing", "#missing")]
	public void EnhancedCssReportsIgnoredRulesAsInformation(string invalidSelector, string diagnosticSelector)
	{
		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(),
			new AdditionalCssFile("Partial.css", $"label {{ color: red; }}\n{invalidSelector} {{ color: blue; }}", TargetPath: "Partial.css", Enhanced: true));

		var diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal("MAUIG1051", diagnostic.Id);
		Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
		Assert.Contains(diagnosticSelector, diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
		Assert.Equal(1, diagnostic.Location.GetLineSpan().StartLinePosition.Line);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void CssLimitsMalformedInputDiagnosticsWithoutLosingLaterRules(bool enhanced)
	{
		const int limit = CssParser.MaxEnhancedDiagnostics;
		var css = string.Concat(Enumerable.Repeat("  }\r\n", limit + 20)) + "label { color: red; }";
		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(),
			new AdditionalCssFile("Malformed.css", css, TargetPath: "Malformed.css", Enhanced: enhanced));

		if (!enhanced)
		{
			var diagnostic = Assert.Single(result.Diagnostics);
			Assert.Equal("MAUIG1050", diagnostic.Id);
			Assert.DoesNotContain("MauiEnhancedCssEnabled", diagnostic.GetMessage(), StringComparison.Ordinal);
			return;
		}

		Assert.Equal(limit + 1, result.Diagnostics.Length);
		Assert.All(result.Diagnostics, diagnostic => Assert.Equal("MAUIG1051", diagnostic.Id));
		Assert.Equal(new LinePosition(0, 2), result.Diagnostics[0].Location.GetLineSpan().StartLinePosition);
		Assert.Equal(new LinePosition(limit - 1, 2), result.Diagnostics[limit - 1].Location.GetLineSpan().StartLinePosition);
		Assert.Equal(new LinePosition(limit, 2), result.Diagnostics[limit].Location.GetLineSpan().StartLinePosition);
		Assert.Contains("suppressed", result.Diagnostics[limit].GetMessage(), StringComparison.Ordinal);
		Assert.Contains("\"label\"", CompiledSource(result), StringComparison.Ordinal);
	}

	[Fact]
	public void ValidRulesDoNotConsumeTheEnhancedCssDiagnosticBudget()
	{
		const int validRules = CssParser.MaxEnhancedDiagnostics + 1;
		var css = string.Concat(Enumerable.Repeat("label { color: red; }\n", validRules))
			+ "{ invalid; }\n label::before { color: blue; }";
		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(),
			new AdditionalCssFile("LateIssues.css", css, TargetPath: "LateIssues.css", Enhanced: true));

		Assert.Equal(
			new[] { new LinePosition(validRules, 0), new LinePosition(validRules, 2), new LinePosition(validRules + 1, 1) },
			result.Diagnostics.Select(diagnostic => diagnostic.Location.GetLineSpan().StartLinePosition));
	}

	[Fact]
	public void EnhancedInlineXamlCssIsCompiled()
	{
		const string css = "@media (min-width: 768px) { label:hover { color: red; } }";
		var xaml = $$"""
<?xml version="1.0" encoding="utf-8" ?>
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" x:Class="Test.InlinePage">
	<ContentPage.Resources>
		<StyleSheet>{{css}}</StyleSheet>
	</ContentPage.Resources>
</ContentPage>
""";
		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(), new AdditionalXamlFile("InlinePage.xaml", xaml, Enhanced: true));

		Assert.Empty(result.Diagnostics);
		var generated = result.GeneratedTrees.Single(t => t.FilePath.EndsWith(".xsg.cs", StringComparison.OrdinalIgnoreCase));
		var guard = Assert.Single(generated.GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<ConditionalExpressionSyntax>(),
			node => node.Condition.ToString().Contains("StyleSheet.IsCompiledEnhancedCssEnabled", StringComparison.Ordinal));
		Assert.Contains("StyleSheet.IsCompiledCssEnabled", guard.Condition.ToString(), StringComparison.Ordinal);
		Assert.Contains("StyleSheet.CreateCompiledEnhancedCss(", guard.WhenTrue.ToString(), StringComparison.Ordinal);
		Assert.Contains("\"(min-width: 768px)\"", guard.WhenTrue.ToString(), StringComparison.Ordinal);
		Assert.Contains($"StyleSheet.FromString(\"{css}\")", guard.WhenFalse.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("CompiledCssRule", guard.WhenFalse.ToString(), StringComparison.Ordinal);
	}

	[CollectionDefinition("Enhanced CSS runtime", DisableParallelization = true)]
	public class EnhancedCssRuntimeCollection;

	[Collection("Enhanced CSS runtime")]
	public class EnhancedCssRuntimeTests
	{
		[Theory]
		[InlineData("label {", true)]
		[InlineData("label /* { */", false)]
		public void GeneratedLegacyInlineCssPreservesDisabledBehavior(string css, bool throws)
		{
			const string cssSwitch = "Microsoft.Maui.RuntimeFeature.IsCssEnabled";
			const string enhancedSwitch = "Microsoft.Maui.RuntimeFeature.IsEnhancedCssEnabled";
			var xaml = $$"""
				<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" x:Class="Test.InlinePage">
					<ContentPage.Resources>
						<StyleSheet>{{css}}</StyleSheet>
					</ContentPage.Resources>
				</ContentPage>
				""";
			var code = """
				namespace Test;
				public partial class InlinePage : Microsoft.Maui.Controls.ContentPage
				{
					public InlinePage() => InitializeComponent();
				}
				""";
			var compilation = CreateMauiCompilation($"LegacyInlineCss{Guid.NewGuid():N}")
				.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));
			var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("InlinePage.xaml", xaml));
			using var stream = new MemoryStream();
			var emit = compilation.AddSyntaxTrees(result.GeneratedTrees).Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
			Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));

			var type = Assembly.Load(stream.ToArray()).GetType("Test.InlinePage", throwOnError: true)!;
			var previousCss = Microsoft.Maui.Controls.StyleSheets.StyleSheet.IsCompiledCssEnabled;
			AppContext.TryGetSwitch(enhancedSwitch, out var previousEnhanced);
			try
			{
				AppContext.SetSwitch(enhancedSwitch, false);
				AppContext.SetSwitch(cssSwitch, true);
				Assert.IsAssignableFrom<ContentPage>(Activator.CreateInstance(type));
				AppContext.SetSwitch(cssSwitch, false);
				if (throws)
				{
					var exception = Assert.Throws<TargetInvocationException>(() => Activator.CreateInstance(type));
					Assert.IsType<NotSupportedException>(exception.InnerException);
				}
				else
					Assert.IsAssignableFrom<ContentPage>(Activator.CreateInstance(type));
			}
			finally
			{
				AppContext.SetSwitch(cssSwitch, previousCss);
				AppContext.SetSwitch(enhancedSwitch, previousEnhanced);
			}
		}

		[Theory]
		[InlineData(2, true)]
		[InlineData(32, true)]
		[InlineData(33, false)]
		public void GeneratedEnhancedCssBoundsNestedNegationWithoutDroppingLaterRules(int depth, bool accepted)
		{
			var selector = "label" + string.Concat(Enumerable.Repeat(":not(", depth))
				+ (depth % 2 == 0 ? ".example" : ".excluded") + new string(')', depth);
			var css = $"{selector} {{ opacity: 0.5; }} label {{ color: red; }}";
			var compilation = CreateMauiCompilation($"NestedCss{Guid.NewGuid():N}");
			var result = RunGenerator<XamlGenerator>(compilation,
				new AdditionalCssFile("Nested.css", css, TargetPath: "Nested.css", Enhanced: true));

			if (accepted)
				Assert.Empty(result.Diagnostics);
			else
			{
				var diagnostic = Assert.Single(result.Diagnostics);
				Assert.Equal("MAUIG1051", diagnostic.Id);
				Assert.Contains(selector, diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
			}

			using var stream = new MemoryStream();
			var emit = compilation.AddSyntaxTrees(result.GeneratedTrees).Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
			Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));
			var factory = Assembly.Load(stream.ToArray()).GetTypes().Single(t => t.Name.StartsWith("__CompiledCss_", StringComparison.Ordinal));
			var rules = (Microsoft.Maui.Controls.StyleSheets.CompiledCssRule[])factory.GetMethod("GetRules", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null)!;
			var label = new Label { StyleClass = ["example"] };
			var page = new ContentPage { Content = label };

			const string enhancedSwitch = "Microsoft.Maui.RuntimeFeature.IsEnhancedCssEnabled";
			AppContext.TryGetSwitch(enhancedSwitch, out var previousEnhanced);
			try
			{
				AppContext.SetSwitch(enhancedSwitch, true);
				page.Resources.Add(Microsoft.Maui.Controls.StyleSheets.StyleSheet.CreateCompiledEnhancedCss(rules, ""));
			}
			finally
			{
				AppContext.SetSwitch(enhancedSwitch, previousEnhanced);
			}

			Assert.Equal(accepted ? 0.5 : 1, label.Opacity);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void CompiledCssResourcesAreIsolatedAcrossLoadContexts(bool enhanced)
		{
			const string path = "Styles/App.css";
			const string enhancedSwitch = "Microsoft.Maui.RuntimeFeature.IsEnhancedCssEnabled";
			var compilation = CreateMauiCompilation($"CssPlugin{Guid.NewGuid():N}");
			var first = new AssemblyLoadContext("RedCssPlugin", isCollectible: true);
			var second = new AssemblyLoadContext("BlueCssPlugin", isCollectible: true);
			AppContext.TryGetSwitch(enhancedSwitch, out var previous);
			AppContext.SetSwitch(enhancedSwitch, enhanced);
			try
			{
				var redAssembly = Load(first, "label { color: red; }");
				var blueAssembly = Load(second, "label { color: blue; }");
				Assert.Equal(redAssembly.FullName, blueAssembly.FullName);
				Assert.Equal(Colors.Red, Apply(redAssembly));
				Assert.Equal(Colors.Blue, Apply(blueAssembly));
			}
			finally
			{
				AppContext.SetSwitch(enhancedSwitch, previous);
				first.Unload();
				second.Unload();
			}

			Assembly Load(AssemblyLoadContext context, string css)
			{
				var generated = RunGenerator<XamlGenerator>(compilation, new AdditionalCssFile(path, css, TargetPath: path, Enhanced: enhanced));
				using var stream = new MemoryStream();
				var emit = compilation.AddSyntaxTrees(generated.GeneratedTrees).Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
				Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));
				stream.Position = 0;
				var assembly = context.LoadFromStream(stream);
				RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
				return assembly;
			}

			static Color Apply(Assembly assembly)
			{
				var label = new Label();
				var page = new ContentPage { Content = label };
				page.Resources.Add(Microsoft.Maui.Controls.StyleSheets.StyleSheet.FromResource(path, assembly));
				return label.TextColor;
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void ModuleInitializerDoesNotRegisterRulesWhenRequiredCssSwitchIsDisabled(bool enhanced, bool cssEnabled)
		{
			const string path = "Disabled.css";
			const string cssSwitch = "Microsoft.Maui.RuntimeFeature.IsCssEnabled";
			const string enhancedSwitch = "Microsoft.Maui.RuntimeFeature.IsEnhancedCssEnabled";
			var compilation = CreateMauiCompilation($"DisabledCss{Guid.NewGuid():N}");
			var generated = RunGenerator<XamlGenerator>(compilation,
				new AdditionalCssFile(path, "label { color: red; }", TargetPath: path, Enhanced: enhanced));
			using var stream = new MemoryStream();
			var emit = compilation.AddSyntaxTrees(generated.GeneratedTrees).Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
			Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));

			var previousCss = Microsoft.Maui.Controls.StyleSheets.StyleSheet.IsCompiledCssEnabled;
			AppContext.TryGetSwitch(enhancedSwitch, out var previousEnhanced);
			try
			{
				AppContext.SetSwitch(cssSwitch, cssEnabled);
				AppContext.SetSwitch(enhancedSwitch, enhanced && !cssEnabled);
				var assembly = Assembly.Load(stream.ToArray());
				RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);

				// Neither an embedded resource nor a registration is available after the initializer.
				AppContext.SetSwitch(cssSwitch, true);
				AppContext.SetSwitch(enhancedSwitch, enhanced);
				var parseException = typeof(ContentPage).Assembly.GetType("Microsoft.Maui.Controls.Xaml.XamlParseException", throwOnError: true)!;
				Assert.Throws(parseException, () => Microsoft.Maui.Controls.StyleSheets.StyleSheet.FromResource(path, assembly));
			}
			finally
			{
				AppContext.SetSwitch(cssSwitch, previousCss);
				AppContext.SetSwitch(enhancedSwitch, previousEnhanced);
			}
		}

		[Theory]
		[InlineData(true, "label { color: red !important; color: blue; }")]
		[InlineData(false, "label { color: red !important; color: blue; }")]
		[InlineData(true, ":root { --accent: red; } .title { color: var(--accent) !important; } #title { color: blue; }")]
		[InlineData(false, ":root { --accent: red; } .title { color: var(--accent) !important; } #title { color: blue; }")]
		public void CompiledCssPreservesImportantDeclaration(bool inline, string css)
		{
			const string cssPath = "Important.css";
			var sheet = inline ? $"<StyleSheet>{css}</StyleSheet>" : $"<StyleSheet Source=\"{cssPath}\" />";
			var xaml = $$"""
				<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" x:Class="Test.ImportantPage">
					<ContentPage.Resources>
						{{sheet}}
					</ContentPage.Resources>
					<Label StyleId="title" StyleClass="title" />
				</ContentPage>
				""";
			var code = """
				namespace Test;
				public partial class ImportantPage : Microsoft.Maui.Controls.ContentPage
				{
					public ImportantPage() => InitializeComponent();
				}
				""";
			var compilation = CreateMauiCompilation($"ImportantCss{Guid.NewGuid():N}")
				.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));
			var xamlFile = new AdditionalXamlFile("ImportantPage.xaml", xaml, Enhanced: true);
			AdditionalFile[] files = inline
				? [xamlFile]
				: [xamlFile, new AdditionalCssFile(cssPath, css, TargetPath: cssPath, Enhanced: true)];
			var result = RunGenerator<XamlGenerator>(compilation, files);
			Assert.Empty(result.Diagnostics);
			if (inline)
				Assert.Contains(result.GeneratedTrees, tree => tree.ToString().Contains("StyleSheet.CreateCompiledEnhancedCss(", StringComparison.Ordinal));
			else
				Assert.Contains("StyleSheet.RegisterCompiledEnhancedCss(", CompiledSource(result), StringComparison.Ordinal);

			// The resource case deliberately has no embedded fallback.
			using var stream = new MemoryStream();
			var emit = compilation.AddSyntaxTrees(result.GeneratedTrees).Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
			Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));

			const string enhancedSwitch = "Microsoft.Maui.RuntimeFeature.IsEnhancedCssEnabled";
			AppContext.TryGetSwitch(enhancedSwitch, out var previous);
			AppContext.SetSwitch(enhancedSwitch, true);
			try
			{
				var type = Assembly.Load(stream.ToArray()).GetType("Test.ImportantPage", throwOnError: true)!;
				var page = Assert.IsAssignableFrom<ContentPage>(Activator.CreateInstance(type));
				Assert.Equal(Colors.Red, Assert.IsType<Label>(page.Content).TextColor);
			}
			finally
			{
				AppContext.SetSwitch(enhancedSwitch, previous);
			}
		}
	}

	static readonly Assembly ControlsAssembly = typeof(Microsoft.Maui.Controls.StyleSheets.StyleSheet).Assembly;
	static readonly Type SelectorType = ControlsAssembly.GetType("Microsoft.Maui.Controls.StyleSheets.Selector", throwOnError: true)!;

	// The runtime representation is internal: describe selector trees and declarations structurally.
	static string Describe(Microsoft.Maui.Controls.StyleSheets.StyleSheet sheet)
	{
		var styles = (IDictionary)typeof(Microsoft.Maui.Controls.StyleSheets.StyleSheet).GetProperty("Styles", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(sheet)!;
		var sb = new StringBuilder();
		foreach (DictionaryEntry entry in styles)
		{
			sb.Append(DescribeSelector(entry.Key)).Append(" {");
			var declarations = (IDictionary<string, string>)entry.Value!.GetType().GetProperty("Declarations")!.GetValue(entry.Value)!;
			foreach (var declaration in declarations)
				sb.Append(" [").Append(declaration.Key).Append("]:[").Append(declaration.Value).Append(']');
			sb.AppendLine(" }");
		}
		return sb.ToString();
	}

	static string DescribeSelector(object selector)
	{
		foreach (var name in new[] { "All", "Invalid" })
			if (ReferenceEquals(SelectorType.GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null), selector))
				return name;

		var type = selector.GetType();
		var value = type.GetProperty("ClassName") ?? type.GetProperty("IdName") ?? type.GetProperty("ElementName");
		if (value != null)
			return $"{type.Name}({value.GetValue(selector)})";
		var left = type.GetProperty("Left")!.GetValue(selector)!;
		var right = type.GetProperty("Right")!.GetValue(selector)!;
		return $"{type.Name}({DescribeSelector(left)}, {DescribeSelector(right)})";
	}
}
