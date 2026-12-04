using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class SourceInfoRegistrationTests : SourceGenXamlInitializeComponentTestBase
{
	const string Code =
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

	[Fact]
	public void SourceInfoUriIsSharedAcrossObjects()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<VerticalStackLayout>
		<Label />
		<Button />
	</VerticalStackLayout>
</ContentPage>
""";

		var (_, generated) = RunGenerator(xaml, Code);

		Assert.Single(Regex.Matches(generated!, @"static global::System\.Uri\? __xamlSourceInfoUri;"));
		var registrations = generated!.Split('\n').Where(l => l.Contains("VisualDiagnostics.RegisterSourceInfo(", System.StringComparison.Ordinal)).ToList();
		Assert.Equal(4, registrations.Count);
		Assert.All(registrations, l => Assert.Contains("__xamlSourceInfoUri ??= new global::System.Uri(", l, System.StringComparison.Ordinal));
	}

	[Fact]
	public void SourceInfoSkipsValueTypesButKeepsStringsAndMarkupExtensions()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:local="clr-namespace:Test"
	x:Class="Test.TestPage">
	<ContentPage.Resources>
		<x:Double x:Key="size">12</x:Double>
		<x:String x:Key="text">Hello</x:String>
		<Color x:Key="accent">Red</Color>
	</ContentPage.Resources>
	<VerticalStackLayout>
		<Label Text="{Binding Name}" />
		<Label Text="{local:Greeting}" />
	</VerticalStackLayout>
</ContentPage>
""";

		var code = Code + """

public class GreetingExtension : IMarkupExtension<string>
{
	public string ProvideValue(IServiceProvider serviceProvider) => "Hello";
	object IMarkupExtension.ProvideValue(IServiceProvider serviceProvider) => ProvideValue(serviceProvider);
}
""";

		var (_, generated) = RunGenerator(xaml, code);

		var registered = Regex.Matches(generated!, @"VisualDiagnostics\.RegisterSourceInfo\((\w+)!")
			.Cast<Match>()
			.Select(m => m.Groups[1].Value)
			.ToList();

		Assert.Contains("greetingExtension", registered);
		Assert.DoesNotContain(registered, v => v.StartsWith("double", System.StringComparison.Ordinal));
		Assert.Contains(registered, v => v.StartsWith("string", System.StringComparison.Ordinal));
		// The binding produced by the extension, reference-type resources and visual elements keep their source info.
		Assert.Contains("bindingBase", registered);
		Assert.Contains(registered, v => v.StartsWith("color", System.StringComparison.Ordinal));
		Assert.Contains("label", registered);
		Assert.Contains("__root", registered);
	}
}
