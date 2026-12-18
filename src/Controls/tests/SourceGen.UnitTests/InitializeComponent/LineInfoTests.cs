using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class LineInfoTests : SourceGenXamlInitializeComponentTestBase
{
	[Theory]
	[InlineData("MainPage.xaml", "FontSize", "=\"!!!\"", "!!!", "\n")]
	[InlineData("Linked/MainPage.xaml", "FontSize", " =\r\n        '!\r\n        &amp;!!'", "!\r\n        &amp;!!", "\r\n")]
	[InlineData("Views/MainPage.xaml", "Opacity", "=\"invalid\"", "invalid", "\n")]
	public void ConversionErrorPointsToPhysicalXamlAttributeValue(string relativePath, string property, string assignment, string rawValue, string newline)
	{
		var xaml = string.Join(newline,
			"<ContentPage xmlns=\"http://schemas.microsoft.com/dotnet/2021/maui\"",
			"             xmlns:x=\"http://schemas.microsoft.com/winfx/2009/xaml\"",
			"             x:Class=\"Test.MainPage\">",
			$"    <Label Text=\"!!!\" {property}{assignment} />",
			"</ContentPage>");
		var compilation = SourceGeneratorDriver.CreateMauiCompilation()
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(
				"namespace Test; public partial class MainPage : Microsoft.Maui.Controls.ContentPage { }",
				cancellationToken: TestContext.Current.CancellationToken));
		var physicalPath = Path.Combine(Environment.CurrentDirectory, "Source", "MainPage.xaml");
		var before = new AdditionalXamlFile(physicalPath, xaml.Replace(assignment, "=\"1\"", StringComparison.Ordinal), RelativePath: relativePath, TargetPath: relativePath,
			Lineinfo: "disable", EnableIncrementalHotReload: true);
		var after = SourceGeneratorDriver.ToAdditionalText(physicalPath, xaml);
		var (initial, result) = SourceGeneratorDriver.RunGeneratorWithChanges<XamlGenerator>(compilation,
			(driver, current) => (driver.ReplaceAdditionalText(before.Text, after), current), before);
		Assert.DoesNotContain(initial.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		var diagnostics = result.Diagnostics.Where(d => d.Id == "MAUIG1010").ToArray();
		var expectedSpan = new TextSpan(xaml.IndexOf(rawValue, xaml.IndexOf(property, StringComparison.Ordinal), StringComparison.Ordinal), rawValue.Length);
		var expectedLineSpan = SourceText.From(xaml).Lines.GetLinePositionSpan(expectedSpan);

		Assert.NotEmpty(diagnostics);
		Assert.All(diagnostics, diagnostic =>
		{
			var location = diagnostic.Location.GetLineSpan();
			Assert.Equal(physicalPath, location.Path);
			Assert.Equal(expectedSpan, diagnostic.Location.SourceSpan);
			Assert.Equal(expectedLineSpan, location.Span);
		});
	}

	[Fact]
	public void EventHandlerErrorMapsToXamlByDefault()
	{
		var xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             x:Class="Test.TestPage">
    <Button Clicked="OnCounterClicked" />
</ContentPage>
""";
		var code =
"""
using System;
using Microsoft.Maui.Controls;

namespace Test;

public partial class TestPage : ContentPage
{
    [Obsolete("Not supported", true)]
    void OnCounterClicked(object sender, EventArgs e) { }
}
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation()
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));
		var physicalPath = Path.Combine(Environment.CurrentDirectory, "Source", "Test.xaml");
		var xamlFile = new AdditionalXamlFile(physicalPath, xaml, RelativePath: "Test.xaml", TargetPath: "Test.xaml", Lineinfo: "default");
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, xamlFile, assertNoCompilationErrors: false);
		var error = Assert.Single(compilation.AddSyntaxTrees(result.GeneratedTrees).GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Id == "CS0619"));
		var location = error.Location.GetMappedLineSpan();

		Assert.Equal(physicalPath, location.Path);
		Assert.Equal(3, location.StartLinePosition.Line);
	}

	[Theory]
	[InlineData("Source/Test.xaml")]
	[InlineData("Linked/Test.xaml")]
	public void EventHandlerWarningMapsToPhysicalXamlFile(string targetPath)
	{
		var xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             x:Class="Test.TestPage">
    <Button Clicked="OnCounterClicked" />
</ContentPage>
""";
		var code =
"""
using System;
using Microsoft.Maui.Controls;

namespace Test;

public partial class TestPage : ContentPage
{
    public TestPage() => InitializeComponent();
    void OnCounterClicked(object sender, EventArgs e) { }
}
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation()
			.WithOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable))
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));
		var physicalPath = Path.Combine(Environment.CurrentDirectory, "Source", "Test.xaml");
		var xamlFile = new AdditionalXamlFile(physicalPath, xaml, RelativePath: targetPath, TargetPath: targetPath, Lineinfo: "default");
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, xamlFile);
		var diagnostics = compilation.AddSyntaxTrees(result.GeneratedTrees).GetDiagnostics(TestContext.Current.CancellationToken);
		var warning = Assert.Single(diagnostics.Where(d => d.Id == "CS8622"));
		var location = warning.Location.GetMappedLineSpan();

		Assert.Equal(physicalPath, location.Path);
		Assert.Equal(3, location.StartLinePosition.Line);
	}

	[Fact]
	public void NamedFontSizeWarningsMapToTheXamlAttribute()
	{
		const string attribute = "FontSize=\"Large\"";
		var xaml =
$$"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             x:Class="Test.MainPage">
    <Label Text="Hello, World!"
           {{attribute}} />
</ContentPage>
""";
		const string code = """
namespace Test;
public partial class MainPage : Microsoft.Maui.Controls.ContentPage { }
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation()
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));
		var physicalPath = Path.Combine(Environment.CurrentDirectory, "Source", "MainPage.xaml");
		var xamlFile = new AdditionalXamlFile(physicalPath, xaml, RelativePath: "MainPage.xaml", TargetPath: "MainPage.xaml", Lineinfo: "default");
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, xamlFile);
		var warnings = compilation.AddSyntaxTrees(result.GeneratedTrees).GetDiagnostics(TestContext.Current.CancellationToken)
			.Where(d => d.Id == "CS0612").ToArray();

		Assert.Equal(3, warnings.Length);
		var attributeLine = xaml.Split('\n')[4];
		var attributeColumn = attributeLine.IndexOf(attribute, StringComparison.Ordinal);
		Assert.All(warnings, warning =>
		{
			var location = warning.Location.GetMappedLineSpan();
			Assert.Equal(physicalPath, location.Path);
			Assert.Equal(4, location.StartLinePosition.Line);
			Assert.Equal(4, location.EndLinePosition.Line);
			Assert.Equal(attributeColumn, location.StartLinePosition.Character);
			Assert.InRange(location.EndLinePosition.Character, attributeColumn + 1, attributeColumn + attribute.Length);
		});
	}

	// https://github.com/dotnet/maui/issues/41613
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ErrorInMultiLineGeneratedCodeMapsToNodeLine(bool lastElement)
	{
		var others = "        <Label Text=\"Second\" />\n        <Label Text=\"Third\" />\n";
		var xaml =
$"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:Model">
    <VerticalStackLayout>
{(lastElement ? others : "")}        <Label Text="{"{"}Name.Nope{"}"}" />
{(lastElement ? "" : others)}    </VerticalStackLayout>
</ContentPage>
""";
		var code =
"""
using Microsoft.Maui.Controls;

namespace Test;

public class Model
{
    public string Name { get; set; } = "";
}

public partial class TestPage : ContentPage
{
}
""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation()
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));
		var physicalPath = Path.Combine(Environment.CurrentDirectory, "Source", "Test.xaml");
		var xamlFile = new AdditionalXamlFile(physicalPath, xaml, RelativePath: "Test.xaml", TargetPath: "Test.xaml", Lineinfo: "default");
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, xamlFile, assertNoCompilationErrors: false);
		var error = Assert.Single(compilation.AddSyntaxTrees(result.GeneratedTrees).GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Id == "CS1061"));
		var location = error.Location.GetMappedLineSpan();

		var expectedLine = xaml.Split('\n').ToList().FindIndex(l => l.Contains("Name.Nope", StringComparison.Ordinal));
		Assert.Equal(physicalPath, location.Path);
		Assert.Equal(expectedLine, location.StartLinePosition.Line);
		Assert.Equal(expectedLine, location.EndLinePosition.Line);
	}

	[Fact]
	public void MixedLineEndingsDoNotAffectLineMapping()
	{
		const string prefix = "class Test {\n#line 5 \"Test.xaml\"\n";
		const string literal = "const string Text = @\"a\r\nb\";\n";
		const string field = "int Value = Missing;\n";
		const string suffix = "#line default\n}";

		var rewritten = LineDirectives.RepeatPerLine(prefix + literal + field + suffix);
		Assert.Equal(prefix + literal + "#line 5 \"Test.xaml\"\n" + field + suffix, rewritten);

		var tree = CSharpSyntaxTree.ParseText(rewritten, cancellationToken: TestContext.Current.CancellationToken);
		var compilation = SourceGeneratorDriver.CreateMauiCompilation().AddSyntaxTrees(tree);
		var error = Assert.Single(compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Id == "CS0103"));
		var location = error.Location.GetMappedLineSpan();
		Assert.Equal("Test.xaml", location.Path);
		Assert.Equal(4, location.StartLinePosition.Line);
	}

	[Fact]
	public void InsertedDirectiveUsesPreviousSeparatorBeforeUnterminatedLine()
	{
		const string prefix = "#line 5 \"Test.xaml\"\r\nFirst();\r\n";
		const string lastLine = "Second();";

		Assert.Equal(prefix + "#line 5 \"Test.xaml\"\r\n" + lastLine,
			LineDirectives.RepeatPerLine(prefix + lastLine));
	}

	[Fact]
	public void LineDirectivesAreRepeatedPerLineButNotInsideVerbatimStrings()
	{
		var code = string.Join("\n",
			"#line 5 \"Test.xaml\"",
			"\tlabel.SetBinding(Label.TextProperty,",
			"\t\tnew Binding(@\"a",
			"b\"\"",
			"c\"),",
			"#line 6 \"Test.xaml\"",
			"\t\tfoo(),",
			"#line default",
			"\t\tbar());",
			"#line default",
			"var x = 1;");

		var expected = string.Join("\n",
			"#line 5 \"Test.xaml\"",
			"\tlabel.SetBinding(Label.TextProperty,",
			"#line 5 \"Test.xaml\"",
			"\t\tnew Binding(@\"a",
			"b\"\"",
			"c\"),",
			"#line 6 \"Test.xaml\"",
			"\t\tfoo(),",
			"#line 5 \"Test.xaml\"",
			"\t\tbar());",
			"#line default",
			"var x = 1;");

		Assert.Equal(expected, LineDirectives.RepeatPerLine(code));
	}

	[Theory]
	[InlineData("\"\"\"\n#line default\n\"\"\"")]
	[InlineData("$\"\"\"\n{1}\n#line default\n\"\"\"")]
	[InlineData("$$\"\"\"\"\n{{1}}\n\"\"\"\n\"\"\"\"")]
	[InlineData("@$\"{\"first\"}\nsecond\"")]
	[InlineData("$@\"{\"first\"}\nsecond\"")]
	public void LineDirectivesPreserveMultilineLiterals(string literal)
	{
		const string directive = "#line 5 \"Test.xaml\"\n";
		const string prefix = "class Test {\n" + directive + "string Text = ";
		const string suffix = "int Value = 1;\n#line default\n}";

		var rewritten = LineDirectives.RepeatPerLine(prefix + literal + ";\n" + suffix);
		var tree = CSharpSyntaxTree.ParseText(rewritten, cancellationToken: TestContext.Current.CancellationToken);
		Assert.Empty(tree.GetDiagnostics(TestContext.Current.CancellationToken));
		Assert.Equal(prefix + literal + ";\n" + directive + suffix, rewritten);
	}

	[Fact]
	public void DiagnosticShowsLocationInInputXamlFile()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
    xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
    x:Class="Test.TestPage">
    <ContentPage.Resources>
        <ResourceDictionary>
            <ResourceDictionary.MergedDictionaries>
                <ResourceDictionary Source="Resources/Styles\Colors.xaml" />
            </ResourceDictionary.MergedDictionaries>
        </ResourceDictionary>
    </ContentPage.Resources>
</ContentPage>
""";

		var (result, _) = RunGenerator(xaml, string.Empty);

		var generatedCode = result.GeneratedTrees.Single(tree => Path.GetFileName(tree.FilePath) == "Test.xaml.xsg.cs").ToString();
		var expectedFilePath = Path.Combine(Environment.CurrentDirectory, "Test.xaml");
		Assert.True(generatedCode.Contains(@$"#line 9 ""{expectedFilePath}""", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("Debug", "default", null, true)]
	[InlineData("Release", "default", null, true)]
	[InlineData("Debug", "false", null, false)]
	[InlineData("Release", "disable", null, false)]
	[InlineData("Release", "true", null, true)]
	[InlineData("Release", "enable", null, true)]
	[InlineData("Debug", "false", "enable", true)]
	[InlineData("Release", "true", "disable", false)]
	[InlineData("Debug", "disable", "true", true)]
	[InlineData("Release", "enable", "false", false)]
	public void LineInfoDefaultsAndOverrides(string configuration, string lineInfo, string? lineInfoMetadata, bool expected)
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
    xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
    x:Class="Test.TestPage">
    <ContentPage.Resources>
        <ResourceDictionary>
            <ResourceDictionary.MergedDictionaries>
                <ResourceDictionary Source="Resources/Styles\Colors.xaml" />
            </ResourceDictionary.MergedDictionaries>
        </ResourceDictionary>
    </ContentPage.Resources>
</ContentPage>
""";

		var compilation = SourceGeneratorDriver.CreateMauiCompilation();
		var xamlFile = new AdditionalXamlFile(Path.Combine(Environment.CurrentDirectory, "Test.xaml"), xaml,
			RelativePath: "Test.xaml", ManifestResourceName: $"{compilation.AssemblyName}.Test.xaml",
			Lineinfo: lineInfo, LineInfoMetadata: lineInfoMetadata, Configuration: configuration);
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, xamlFile);

		var generatedCode = result.GeneratedTrees.Single(tree => Path.GetFileName(tree.FilePath) == "Test.xaml.xsg.cs").ToString();
		var expectedFilePath = Path.Combine(Environment.CurrentDirectory, "Test.xaml");
		Assert.Equal(expected, generatedCode.Contains(@$"#line 9 ""{expectedFilePath}""", StringComparison.Ordinal));
	}
}
