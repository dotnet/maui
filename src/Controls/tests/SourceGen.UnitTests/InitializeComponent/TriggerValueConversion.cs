using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen.SourceGeneratorDriver;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

// Trigger.Value and PropertyCondition.Value are object, so their strings used to be converted at run time, where
// FontSizeConverter throws without a service provider. They are now converted at build time against Property.
public class TriggerValueConversion : SourceGenXamlInitializeComponentTestBase
{
	const string TestXaml = """
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" x:Class="Test.TestPage">
	<Label x:Name="label">
		<Label.Triggers>
			<Trigger TargetType="Label" Property="FontSize" Value="12">
				<Setter Property="Text" Value="T1" />
			</Trigger>
			<Trigger TargetType="Label" Property="TextColor" Value="Red">
				<Setter Property="Text" Value="T2" />
			</Trigger>
			<MultiTrigger TargetType="Label">
				<MultiTrigger.Conditions>
					<PropertyCondition Property="FlowDirection" Value="RightToLeft" />
					<PropertyCondition Property="Margin" Value="1,2" />
				</MultiTrigger.Conditions>
				<Setter Property="Text" Value="T3" />
			</MultiTrigger>
			<DataTrigger TargetType="Label" Binding="{Binding Source={x:Reference label}, Path=Text}" Value="T1">
				<Setter Property="TextColor" Value="Blue" />
			</DataTrigger>
		</Label.Triggers>
	</Label>
</ContentPage>
""";

	const string TestCode = """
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

	[Fact]
	public void ConditionValuesAreConvertedToTheirProperty()
	{
		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(TestCode, cancellationToken: TestContext.Current.CancellationToken));
		var xamlFile = new AdditionalXamlFile(
			System.IO.Path.Combine(Environment.CurrentDirectory, "Test.xaml"), TestXaml,
			RelativePath: "Test.xaml",
			ManifestResourceName: $"{compilation.AssemblyName}.Test.xaml");
		var result = RunGenerator<XamlGenerator>(compilation, xamlFile);
		var generated = result.Results.SingleOrDefault().GeneratedSources
			.SingleOrDefault(gs => gs.HintName.EndsWith(".xsg.cs")).SourceText?.ToString();

		Assert.NotNull(generated);
		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		Assert.Contains("trigger1.Value = 12D;", generated, StringComparison.Ordinal);
		Assert.Contains(".Value = global::Microsoft.Maui.Graphics.Colors.Red;", generated, StringComparison.Ordinal);
		Assert.Contains(".Value = global::Microsoft.Maui.FlowDirection.RightToLeft;", generated, StringComparison.Ordinal);
		Assert.Contains(".Value = new global::Microsoft.Maui.Thickness(1, 2);", generated, StringComparison.Ordinal);
		// A DataTrigger has no Property: its value is compared with the bound value at run time.
		Assert.Contains(".Value = \"T1\";", generated, StringComparison.Ordinal);
	}
}
