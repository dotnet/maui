using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.SourceGen;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen.SourceGeneratorDriver;

namespace Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;

public class XmlParserErrorTests : SourceGenTestsBase
{
	private record AdditionalXamlFile(string Path, string Content, string? RelativePath = null, string? TargetPath = null, string? ManifestResourceName = null, string? TargetFramework = null, string? NoWarn = null)
		: AdditionalFile(Text: SourceGeneratorDriver.ToAdditionalText(Path, Content), Kind: "Xaml", RelativePath: RelativePath ?? Path, TargetPath: TargetPath, ManifestResourceName: ManifestResourceName, TargetFramework: TargetFramework, NoWarn: NoWarn);

	[Theory]
	[InlineData("""<ContentPage.Resources><StyleSheet Source="theme.css">label { color: red; }</StyleSheet></ContentPage.Resources>""",
		"MAUIG1001", "StyleSheet cannot specify both Source and inline content")]
	[InlineData("""<ContentPage.Resources><ResourceDictionary Source="Theme.xaml;assembly=MissingAssembly" /></ContentPage.Resources>""",
		"MAUIG1001", "assembly 'MissingAssembly' was not found")]
	[InlineData("<ContentPage.Resources><ResourceDictionary\nSource=\"Theme.xaml;assembly=\" /></ContentPage.Resources>",
		"MAUIG1001", "requires an assembly name after ';assembly='.", 4)]
	[InlineData("""<Label x:FactoryMethod="{x:Null}" />""",
		"MAUIG1001", "x:FactoryMethod must be a literal method name")]
	[InlineData("""<Label Text="{x:Reference Missing}" />""",
		"MAUIG1001", "Name 'Missing' not found")]
	[InlineData("<Label><Label.BindingContext><x:Reference\nName=\"Missing\" /></Label.BindingContext></Label>",
		"MAUIG1001", "Name 'Missing' not found", 4, true)]
	[InlineData("<Label\nlocal:MissingOwner.Row=\"1\" />",
		"MAUIX2000", "MissingOwner", 4, true)]
	public void InvalidXamlReportsLocatedDiagnostic(string content, string id, string message, int line = 3, bool linked = false)
	{
		const string pageCode = """
			namespace Test;
			public partial class TestPage : Microsoft.Maui.Controls.ContentPage { }
			""";
		const string logicalPath = "Test.xaml";
		var path = linked ? Path.Combine(Environment.CurrentDirectory, "Source", logicalPath) : logicalPath;
		var xaml = $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				xmlns:local="using:Test" x:Class="Test.TestPage">
				{{content}}
			</ContentPage>
			""";
		var compilation = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(pageCode, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation,
			new AdditionalXamlFile(path, xaml, RelativePath: logicalPath, TargetPath: logicalPath), assertNoCompilationErrors: false);

		Assert.Contains(result.Diagnostics, d => d.Id == id && d.Severity == DiagnosticSeverity.Error
			&& d.GetMessage().Contains(message, StringComparison.Ordinal)
			&& d.Location.GetLineSpan().Path == path
			&& d.Location.GetLineSpan().StartLinePosition.Line == line);
	}

	[Fact]
	public void UnclosedTagReportsErrorWithCorrectLocationAndMessage()
	{
		// XAML with an unclosed Label tag (missing > or /> or </Label>)
		// This simulates a common XML syntax error
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<Label Text="foo"
</ContentPage>
""";

		var compilation = CreateMauiCompilation();
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml));

		// Should have an error diagnostic
		var errors = result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
		Assert.Single(errors);

		var diagnostic = errors[0];

		// Verify diagnostic ID for XAML parser error
		Assert.Equal("MAUIG1001", diagnostic.Id);

		// Get the location information
		var location = diagnostic.Location.GetLineSpan();
		var message = diagnostic.GetMessage();

		// Output for debugging
		System.Console.WriteLine($"Line (0-indexed): {location.StartLinePosition.Line}");
		System.Console.WriteLine($"Character (0-indexed): {location.StartLinePosition.Character}");
		System.Console.WriteLine($"Message: {message}");

		// The error message should mention the XML parsing error
		// The XmlException says: "Name cannot begin with the '<' character, hexadecimal value 0x3C. Line 7, position 1."
		Assert.Contains("Name cannot begin with the '<' character", message, System.StringComparison.Ordinal);

		// PR #13797 fix: The location should be extracted from XmlException
		// and the duplicate "Line X, position Y" should be stripped from the message
		Assert.Equal(6, location.StartLinePosition.Line); // Line 7 in 1-indexed = line 6 in 0-indexed
		Assert.Equal(0, location.StartLinePosition.Character); // Position 1 from XmlException maps to Roslyn's zero-based column 0
		Assert.DoesNotContain("Line 7, position 1", message, System.StringComparison.Ordinal);
	}

	[Fact]
	public void MissingClosingTagReportsErrorWithCorrectLocation()
	{
		// Another common XML error: tag opened but never closed
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<StackLayout>
		<Label Text="Hello"/>
""";

		var compilation = CreateMauiCompilation();
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml));

		// Should have an error diagnostic
		var errors = result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
		Assert.Single(errors);

		var diagnostic = errors[0];
		Assert.Equal("MAUIG1001", diagnostic.Id);

		var message = diagnostic.GetMessage();
		var location = diagnostic.Location.GetLineSpan();

		System.Console.WriteLine($"Message: {message}");
		System.Console.WriteLine($"Location: Line {location.StartLinePosition.Line}, Char {location.StartLinePosition.Character}");

		// The error should mention unexpected end of file
		Assert.Contains("Unexpected end of file", message, System.StringComparison.Ordinal);

		// And should NOT have duplicate line position info
		// The message should not end with " Line X, position Y."
		Assert.DoesNotContain("Line ", message.Substring(message.Length - 20), System.StringComparison.Ordinal);
	}
}
