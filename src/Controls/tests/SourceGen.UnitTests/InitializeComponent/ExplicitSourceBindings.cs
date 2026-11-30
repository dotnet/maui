using System;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class ExplicitSourceBindings : SourceGenXamlInitializeComponentTestBase
{
	[Fact]
	public void ExplicitSourcesDoNotUseInheritedXDataType()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:local="clr-namespace:Test"
	x:Class="Test.TestPage"
	x:DataType="local:MainViewModel">
	<ContentPage.Resources>
		<x:String x:Key="AppName">MyApp</x:String>
	</ContentPage.Resources>
	<VerticalStackLayout>
		<Label Text="{Binding Source={StaticResource AppName}}" />
		<Label Text="{Binding Source={x:Static local:Texts.Greeting}}" />
		<Label>
			<Label.Text>
				<MultiBinding StringFormat="{}{0}: {1}">
					<Binding Source="name" />
					<Binding Path="Name" />
				</MultiBinding>
			</Label.Text>
		</Label>
		<Label Text="{Binding Source={StaticResource AppName}, Path=Length}" />
	</VerticalStackLayout>
</ContentPage>
""";

		var code =
"""
#nullable enable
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

public class MainViewModel
{
	public string Name => "Jane";
}

public static class Texts
{
	public static string Greeting => "Hello";
}
""";

		var (result, generated) = RunGenerator(xaml, code);

		Assert.NotNull(generated);
		Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "MAUIG2045");
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain(
			"TypedBinding<global::Test.MainViewModel, global::Test.MainViewModel>",
			generated,
			StringComparison.Ordinal);
	}

	[Fact]
	public void ExplicitSourceCanUseBindingLocalXDataType()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:local="clr-namespace:Test"
	x:Class="Test.TestPage"
	x:DataType="local:MainViewModel">
	<ContentPage.Resources>
		<x:String x:Key="AppName">MyApp</x:String>
	</ContentPage.Resources>
	<Label Text="{Binding Source={StaticResource AppName}, x:DataType=x:String, Path=Length}" />
</ContentPage>
""";

		var code =
"""
#nullable enable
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

public class MainViewModel
{
}
""";

		var (result, generated) = RunGenerator(xaml, code);

		Assert.NotNull(generated);
		Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "MAUIG2045");
		Assert.Contains("TypedBinding<", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<global::Test.MainViewModel", generated, StringComparison.Ordinal);
	}
}
