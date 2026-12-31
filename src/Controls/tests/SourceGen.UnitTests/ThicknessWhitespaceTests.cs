using System;
using Microsoft.Maui.Converters;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class ThicknessWhitespaceTests : SourceGenXamlInitializeComponentTestBase
{
	[Theory]
	[InlineData("1 2", "new global::Microsoft.Maui.Thickness(2, 1)")]
	[InlineData("1 2 3", "new global::Microsoft.Maui.Thickness(2, 1, 2, 3)")]
	[InlineData("1 2 3 4", "new global::Microsoft.Maui.Thickness(4, 1, 2, 3)")]
	[InlineData(" -1.5 2.5 3.5 4.5 ", "new global::Microsoft.Maui.Thickness(4.5, -1.5, 2.5, 3.5)")]
	[InlineData("1,2", "new global::Microsoft.Maui.Thickness(1, 2)")]
	[InlineData("1,2,3,4", "new global::Microsoft.Maui.Thickness(1, 2, 3, 4)")]
	public void CompiledThicknessMatchesRuntimeSyntax(string input, string expected)
	{
		Assert.IsType<Thickness>(new ThicknessTypeConverter().ConvertFromInvariantString(input));
		var xaml = $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" x:Class="Test.TestPage">
			  <Label Margin="{{input}}" />
			</ContentPage>
			""";
		var code = """
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;
			namespace Test;
			[XamlProcessing(XamlInflator.SourceGen)]
			public partial class TestPage : ContentPage
			{
			    public TestPage() => InitializeComponent();
			}
			""";
		var (result, generated) = RunGenerator(xaml, code);
		Assert.Empty(result.Diagnostics);
		Assert.Contains(expected, generated, StringComparison.Ordinal);
	}
}
