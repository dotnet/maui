using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

// https://github.com/dotnet/maui/issues/41388
public class Maui41388Tests : SourceGenXamlInitializeComponentTestBase
{
	const string CodeBehind =
"""
global using System;
using System.ComponentModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

[assembly: XmlnsDefinition("http://schemas.microsoft.com/dotnet/maui/global", "TestApp")]

namespace TestApp;

public enum Size { Small, Large }

public class Trip
{
	public bool IsCurrent { get; set; }
}

public class ViewModel : INotifyPropertyChanged
{
	public Size Size { get; set; }
	public Trip? Trip { get; set; }
	public event PropertyChangedEventHandler? PropertyChanged;
}

[XamlProcessing(XamlInflator.SourceGen)]
public partial class TestPage : ContentPage
{
	public TestPage() => InitializeComponent();
}
""";

	static string Page(string content) =>
$$"""
<?xml version="1.0" encoding="utf-8" ?>
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/maui/global"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:TestApp"
             x:Class="TestApp.TestPage"
             x:DataType="local:ViewModel">
    {{content}}
</ContentPage>
""";

	[Theory]
	[InlineData("{Size == Size.Large}", false)]
	[InlineData("{Size == Size.Large}", true)]
	[InlineData("{Size != Size.Large}", false)]
	[InlineData("{Size != Size.Large}", true)]
	[InlineData("{Trip?.IsCurrent != true}", false)]
	[InlineData("{Trip?.IsCurrent != true}", true)]
	public void IdentifierThatIsAlsoATypeNameIsParsedAsExpression(string expression, bool incrementalHotReload)
	{
		var (result, generated) = RunGenerator(Page($"<Label IsVisible=\"{expression}\" />"), CodeBehind, enableIncrementalHotReload: incrementalHotReload);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding", generated, StringComparison.Ordinal);
		if (expression.Contains("Size.Large", StringComparison.Ordinal))
		{
			// Size.Large must bind to the enum member, not to the instance property (C# "Color Color" rule)
			Assert.Contains("global::TestApp.Size.Large", generated, StringComparison.Ordinal);
			Assert.DoesNotContain("__source.Size.Large", generated, StringComparison.Ordinal);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void NamedElementPassedAsMethodArgumentIsNotAStandaloneAttachedProperty(bool incrementalHotReload)
	{
		var xaml = Page("""
			<VerticalStackLayout>
			    <Entry x:Name="Entry" />
			    <Label IsVisible="{String.IsNullOrEmpty(Entry.Text)}" />
			</VerticalStackLayout>
			""");

		var (result, _) = RunGenerator(xaml, CodeBehind, enableIncrementalHotReload: incrementalHotReload);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
	}
}
