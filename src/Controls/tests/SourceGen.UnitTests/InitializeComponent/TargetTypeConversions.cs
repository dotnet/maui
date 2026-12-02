using System.Linq;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class TargetTypeConversions : SourceGenXamlInitializeComponentTestBase
{
	const string Code =
"""
#nullable enable
using System;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;
using Microsoft.Maui.Graphics;

namespace Test;

public class Item
{
	public int Count { get; set; }
	public int? MaybeCount { get; set; }
	public int ReadOnlyCount => Count;
	public Color Swatch { get; set; } = Colors.Red;
	public Hue Hue { get; set; }
}

public struct Hue
{
	public static implicit operator Microsoft.Maui.Thickness(Hue hue) => new(4);
}

[XamlProcessing(XamlInflator.SourceGen)]
public partial class TestPage : ContentPage
{
	public TestPage() => InitializeComponent();
}
""";

	string Generate(string body, string? expectedDiagnostic = null)
	{
		var xaml =
$"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:test="clr-namespace:Test"
	x:Class="Test.TestPage"
	x:DataType="test:Item">
	<ContentPage.Resources>
		<Color x:Key="LocalColor">Red</Color>
		<x:Double x:Key="LocalDouble">4</x:Double>
	</ContentPage.Resources>
	{body}
</ContentPage>
""";
		var (result, generated) = RunGenerator(xaml, Code);
		if (expectedDiagnostic is null)
			Assert.Empty(result.Diagnostics);
		else
		{
			var diagnostic = Assert.Single(result.Diagnostics);
			Assert.Equal("MAUIG2046", diagnostic.Id);
			Assert.Contains(expectedDiagnostic, diagnostic.GetMessage(), System.StringComparison.Ordinal);
		}
		return generated!;
	}

	const string ColorToBrush = "(global::Microsoft.Maui.Controls.Brush)(global::Microsoft.Maui.Graphics.Color)__xsgValue";

	[Fact]
	public void ResourceOfAnotherTypeIsConverted()
	{
		var generated = Generate("""<Border Stroke="{StaticResource LocalColor}" Padding="{StaticResource LocalDouble}" />""");

		Assert.Contains($"border.SetValue(global::Microsoft.Maui.Controls.Border.StrokeProperty, (color1 switch {{ global::Microsoft.Maui.Graphics.Color __xsgValue => {ColorToBrush}, _ => null }}));", generated, System.StringComparison.Ordinal);
		Assert.Contains("SetValue(global::Microsoft.Maui.Controls.Border.PaddingProperty, (global::Microsoft.Maui.Thickness)(double)", generated, System.StringComparison.Ordinal);
	}

	[Fact]
	public void ResourceResolvedAtRuntimeIsConvertedByType()
	{
		var generated = Generate("""
			<Border>
				<Border.Style>
					<Style TargetType="Border">
						<Setter Property="Stroke" Value="{AppThemeBinding Light={StaticResource AppColor}, Dark={StaticResource LocalColor}}" />
						<Setter Property="Background" Value="{StaticResource AppColor}" />
						<Setter Property="BackgroundColor" Value="{StaticResource AppColor}" />
					</Style>
				</Border.Style>
			</Border>
			""");

		// Light: the type of the resource is only known at runtime; Dark: it is a Color.
		Assert.Contains($"Light = (object0 switch {{ global::Microsoft.Maui.Graphics.Color __xsgValue => (object)(global::Microsoft.Maui.Controls.Brush)__xsgValue, var __xsgValue => __xsgValue }})", generated, System.StringComparison.Ordinal);
		Assert.Contains($"Dark = (color1 switch {{ global::Microsoft.Maui.Graphics.Color __xsgValue => {ColorToBrush}, _ => null }})", generated, System.StringComparison.Ordinal);
		Assert.Contains(".Value = (object1 switch { global::Microsoft.Maui.Graphics.Color __xsgValue", generated, System.StringComparison.Ordinal);

		// The runtime converts to Color with its type converter: nothing to do at compile time.
		Assert.Contains(".Value = (object)object2;", generated, System.StringComparison.Ordinal);
	}

	[Fact]
	public void OneWayBindingConvertsInItsGetter()
	{
		var generated = Generate("""<Label Text="{Binding Count, Mode=OneWay}" />""");

		Assert.Contains("new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::Test.Item, string?>(", generated, System.StringComparison.Ordinal);
		Assert.Contains("getter: source => ((source.Count).ToString(), true),", generated, System.StringComparison.Ordinal);
		Assert.DoesNotContain("DefaultBindingMode", generated, System.StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<global::Test.Item, int>", generated, System.StringComparison.Ordinal);
	}

	[Fact]
	public void BindingWithDefaultModeChecksThePropertyAtRuntime()
	{
		var generated = Generate("""<BoxView Background="{Binding Swatch}" />""");

		Assert.Contains("if (global::Microsoft.Maui.Controls.VisualElement.BackgroundProperty.DefaultBindingMode is global::Microsoft.Maui.Controls.BindingMode.OneWay or global::Microsoft.Maui.Controls.BindingMode.OneTime)", generated, System.StringComparison.Ordinal);
		Assert.Contains("TypedBinding<global::Test.Item, global::Microsoft.Maui.Controls.Brush?>(", generated, System.StringComparison.Ordinal);
		Assert.Contains($"getter: source => (((source.Swatch) switch {{ global::Microsoft.Maui.Graphics.Color __xsgValue => {ColorToBrush}, _ => null }}), true),", generated, System.StringComparison.Ordinal);
		// The binding can be TwoWay: it then writes back in the type of the source.
		Assert.Contains("TypedBinding<global::Test.Item, global::Microsoft.Maui.Graphics.Color>(", generated, System.StringComparison.Ordinal);
	}

	[Fact]
	public void BindingToReadOnlyPathConvertsAndReportsTwoWayDiagnostic()
	{
		var generated = Generate("""<Slider Value="{Binding ReadOnlyCount}" />""", "TwoWay (default for Slider.Value)");

		Assert.Contains("getter: source => ((double)(source.ReadOnlyCount), true),", generated, System.StringComparison.Ordinal);
		Assert.DoesNotContain("DefaultBindingMode", generated, System.StringComparison.Ordinal);
	}

	[Fact]
	public void UserDefinedOperatorOfTheSourceTypeIsUsed()
	{
		var generated = Generate("""<Border Padding="{Binding Hue, Mode=OneTime}" />""");

		Assert.Contains("getter: source => ((global::Microsoft.Maui.Thickness)(global::Test.Hue)(source.Hue), true),", generated, System.StringComparison.Ordinal);
		Assert.Contains("listenerCount: 0,", generated, System.StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("""<Label Text="{Binding Count, Mode=TwoWay}" />""")]
	[InlineData("""<Label Text="{Binding Count, StringFormat='{0:N0}'}" />""")]
	[InlineData("""<Label Text="{Binding Count, TargetNullValue='none'}" />""")]
	[InlineData("""<Label Text="{Binding MaybeCount}" />""")]
	[InlineData("""<Label Text="{Binding Count, Converter={x:Null}}" />""")]
	public void BindingKeepsTheTypeOfTheSource(string body)
	{
		var generated = Generate(body);

		Assert.DoesNotContain("string?>(", generated, System.StringComparison.Ordinal);
		Assert.DoesNotContain("ToString()", generated, System.StringComparison.Ordinal);
	}
}
