using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class RuntimeParityTypeConvertersTests : SourceGenXamlInitializeComponentTestBase
{
	const string Shapes = "global::Microsoft.Maui.Controls.Shapes";
	const string CornerRadius = "global::Microsoft.Maui.CornerRadius";
	const string SolidColorBrush = "global::Microsoft.Maui.Controls.SolidColorBrush";

	const string Code =
"""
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

	string Generate(string attributes, string element = "Border")
	{
		var xaml =
$"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<{element} {attributes} />
</ContentPage>
""";
		var (result, generated) = RunGenerator(xaml, Code);
		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		Assert.NotNull(generated);
		return generated!;
	}

	[Theory]
	[InlineData("RoundRectangle 20", $"new {Shapes}.RoundRectangle {{ CornerRadius = new {CornerRadius}(20) }}")]
	[InlineData(" roundrectangle  ", $"new {Shapes}.RoundRectangle {{ CornerRadius = new {CornerRadius}() }}")]
	[InlineData("RoundRectangle 10,20,30,40", $"new {Shapes}.RoundRectangle {{ CornerRadius = new {CornerRadius}(10, 20, 30, 40) }}")]
	[InlineData("RoundRectangle 5,6", $"new {Shapes}.RoundRectangle {{ CornerRadius = new {CornerRadius}(5) }}")]
	[InlineData("RoundRectangle 1 2", $"new {Shapes}.RoundRectangle {{ CornerRadius = new {CornerRadius}(1, 2, 2, 1) }}")]
	[InlineData("RoundRectangle 1 2 3", $"new {Shapes}.RoundRectangle {{ CornerRadius = new {CornerRadius}(1, 2, 2, 3) }}")]
	[InlineData("RoundRectangle 1.5 2 3 4", $"new {Shapes}.RoundRectangle {{ CornerRadius = new {CornerRadius}(1.5, 2, 3, 4) }}")]
	[InlineData("12.5", $"new {Shapes}.RoundRectangle {{ CornerRadius = new {CornerRadius}(12.5) }}")]
	[InlineData("Ellipse", $"new {Shapes}.Ellipse()")]
	[InlineData("Rectangle", $"new {Shapes}.Rectangle()")]
	[InlineData("Line", $"new {Shapes}.Line()")]
	[InlineData("Path", $"new {Shapes}.Path()")]
	[InlineData("Polygon", $"new {Shapes}.Polygon()")]
	[InlineData("Polyline", $"new {Shapes}.Polyline()")]
	public void StrokeShapeIsCompiled(string value, string expected)
	{
		var generated = Generate($"StrokeShape=\"{value}\"");

		Assert.Contains(expected, generated, StringComparison.Ordinal);
		Assert.DoesNotContain("StrokeShapeTypeConverter", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Line 1,2,3,4")]
	[InlineData("Polygon 0,0 10,0 10,10")]
	[InlineData("Path M 0,0 L 10,10")]
	[InlineData("RoundRectangle 1,2,3,4,5")]
	[InlineData("RoundRectangle abc")]
	[InlineData("Hexagon")]
	public void StrokeShapeFallsBackToRuntimeConverter(string value)
	{
		var generated = Generate($"StrokeShape=\"{value}\"");

		Assert.Contains($"new {Shapes}.StrokeShapeTypeConverter()).ConvertFromInvariantString(\"{value}\")", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Transparent", $"new {SolidColorBrush}(global::Microsoft.Maui.Graphics.Colors.Transparent)")]
	[InlineData(" red ", $"new {SolidColorBrush}(global::Microsoft.Maui.Graphics.Colors.Red)")]
	[InlineData("grey", $"new {SolidColorBrush}(global::Microsoft.Maui.Graphics.Colors.Grey)")]
	[InlineData("#FF0000", $"new {SolidColorBrush}(new global::Microsoft.Maui.Graphics.Color(1f, 0f, 0f, 1f)")]
	[InlineData("rgba(255, 0, 0, 0.5)", $"new {SolidColorBrush}(new global::Microsoft.Maui.Graphics.Color(1f, 0f, 0f, 0.5f)")]
	[InlineData("rgba(255,0,0,NaN)", $"new {SolidColorBrush}(new global::Microsoft.Maui.Graphics.Color(1f, 0f, 0f, float.NaN)")]
	public void BrushIsCompiled(string value, string expected)
	{
		var generated = Generate($"Background=\"{value}\"");

		Assert.Contains(expected, generated, StringComparison.Ordinal);
		Assert.DoesNotContain("BrushTypeConverter", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("linear-gradient(90deg, Red, Blue)")]
	[InlineData("Color.Red")]
	[InlineData("RGBA(255, 0, 0, 0.5)")]
	[InlineData("NotAColor")]
	[InlineData("Default")]
	public void BrushFallsBackToRuntimeConverter(string value)
	{
		var generated = Generate($"Background=\"{value}\"");

		Assert.Contains($"new global::Microsoft.Maui.Controls.BrushTypeConverter()).ConvertFromInvariantString(\"{value}\")", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("True", "true")]
	[InlineData(" visible ", "true")]
	[InlineData("false", "false")]
	[InlineData("Hidden", "false")]
	[InlineData("COLLAPSE", "false")]
	public void VisibilityIsCompiled(string value, string expected)
	{
		var generated = Generate($"IsVisible=\"{value}\"", "Label");

		Assert.Contains($"SetValue(global::Microsoft.Maui.Controls.VisualElement.IsVisibleProperty, {expected});", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("VisibilityConverter", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void InvalidVisibilityFallsBackToRuntimeConverter()
	{
		var generated = Generate("IsVisible=\"maybe\"", "Label");

		Assert.Contains("new global::Microsoft.Maui.Controls.VisualElement.VisibilityConverter().ConvertFromInvariantString(\"maybe\")", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void StyleSetterValuesAreCompiled()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<ContentPage.Resources>
		<Style x:Key="style" TargetType="Border">
			<Setter Property="StrokeShape" Value="RoundRectangle 8" />
			<Setter Property="Background" Value="Blue" />
		</Style>
	</ContentPage.Resources>
</ContentPage>
""";
		var (result, generated) = RunGenerator(xaml, Code);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		Assert.Contains($"Value = new {Shapes}.RoundRectangle {{ CornerRadius = new {CornerRadius}(8) }}", generated, StringComparison.Ordinal);
		Assert.Contains($"Value = new {SolidColorBrush}(global::Microsoft.Maui.Graphics.Colors.Blue)", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("ConvertFromInvariantString", generated, StringComparison.Ordinal);
	}
}
