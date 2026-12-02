using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class ReadOnlyBindablePropertyWarningTests : SourceGenXamlInitializeComponentTestBase
{
	const string DefaultCodeBehind =
"""
using System;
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

	const string CustomControlsCodeBehind =
"""
using System;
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

public class MyControl : View
{
	static readonly BindablePropertyKey StatusPropertyKey = BindableProperty.CreateReadOnly(nameof(Status), typeof(string), typeof(MyControl), null);
	public static readonly BindableProperty StatusProperty = StatusPropertyKey.BindableProperty;
	public string Status => (string)GetValue(StatusProperty);

	public static readonly BindableProperty CountProperty = BindableProperty.CreateReadOnly(nameof(Count), typeof(int), typeof(MyControl), 0).BindableProperty;
	public int Count => (int)GetValue(CountProperty);

	public static readonly BindableProperty LevelProperty = BindableProperty.Create(nameof(Level), typeof(int), typeof(MyControl), 0);
	public int Level => (int)GetValue(LevelProperty);
}
""";

	static string Page(string content) =>
$$"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:local="clr-namespace:Test"
	x:Class="Test.TestPage">
	{{content}}
</ContentPage>
""";

	[Theory]
	[InlineData("Height")]
	[InlineData("Width")]
	[InlineData("X")]
	[InlineData("Y")]
	public void SettingReadOnlyVisualElementProperty_EmitsWarning(string property)
	{
		var (result, _) = RunGenerator(Page($"""<Button {property}="1" Text="Hi" />"""), DefaultCodeBehind);

		var warning = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2026");
		Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
		Assert.Contains($"\"{property}\"", warning.GetMessage(), StringComparison.Ordinal);
		Assert.Contains("Button", warning.GetMessage(), StringComparison.Ordinal);
		Assert.EndsWith("Test.xaml", warning.Location.GetLineSpan().Path, StringComparison.Ordinal);
		Assert.Equal(6, warning.Location.GetLineSpan().StartLinePosition.Line);
	}

	[Fact]
	public void SettingReadOnlyPropertyWithPropertyElement_EmitsWarning()
	{
		var (result, _) = RunGenerator(Page("""<Button Text="Hi"><Button.Height>1</Button.Height></Button>"""), DefaultCodeBehind);

		Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2026");
	}

	[Theory]
	[InlineData("""<local:MyControl Status="busy" />""", "Status")]
	[InlineData("""<local:MyControl Count="3" />""", "Count")]
	public void SettingReadOnlyPropertyOfSourceControl_EmitsWarning(string element, string property)
	{
		var (result, _) = RunGenerator(Page(element), CustomControlsCodeBehind);

		var warning = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2026");
		Assert.Contains($"\"{property}\"", warning.GetMessage(), StringComparison.Ordinal);
		Assert.Contains("MyControl", warning.GetMessage(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("""<Button HeightRequest="1" WidthRequest="2" Text="Hi" />""")]
	[InlineData("""<Button Height="{Binding ActualHeight, Mode=OneWayToSource}" />""")]
	[InlineData("""<Button><Button.Triggers><Trigger TargetType="Button" Property="IsEnabled" Value="False" /></Button.Triggers></Button>""")]
	[InlineData("""<Grid><Button Grid.Row="1" /></Grid>""")]
	public void SettingWritableOrBoundProperty_DoesNotEmitWarning(string content)
	{
		var (result, _) = RunGenerator(Page(content), DefaultCodeBehind);

		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIX2026");
	}

	[Fact]
	public void SettingWritablePropertyWithoutClrSetterOfSourceControl_DoesNotEmitWarning()
	{
		// The CLR property is getter-only, but the BindableProperty itself is writable, so SetValue works at runtime
		var (result, _) = RunGenerator(Page("""<local:MyControl Level="3" />"""), CustomControlsCodeBehind);

		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIX2026");
	}

	[Theory]
	[InlineData("MAUIX2026")]
	[InlineData("2026")]
	public void SettingReadOnlyProperty_WithNoWarn_SuppressesWarning(string noWarn)
	{
		var (result, _) = RunGenerator(Page("""<Button Height="1" />"""), DefaultCodeBehind, noWarn: noWarn);

		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIX2026");
	}
}
