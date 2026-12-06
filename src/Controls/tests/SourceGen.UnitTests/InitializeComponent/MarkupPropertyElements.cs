using System;
using System.Linq;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class MarkupPropertyElements : SourceGenXamlInitializeComponentTestBase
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

	static string Page(string body) =>
$"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<ContentPage.Resources>
		<Color x:Key="accent">Red</Color>
	</ContentPage.Resources>
	<VerticalStackLayout>
		<Label x:Name="source" />
		{body}
	</VerticalStackLayout>
</ContentPage>
""";

	[Theory]
	[InlineData(
		"""<Label><Label.TextColor><x:Static><x:Static.Member>Colors.Red</x:Static.Member></x:Static></Label.TextColor></Label>""",
		"var staticExtension = global::Microsoft.Maui.Graphics.Colors.Red;")]
	[InlineData(
		"""<CollectionView><CollectionView.ItemsSource><x:Array><x:Array.Type><x:Type><x:Type.TypeName>Label</x:Type.TypeName></x:Type></x:Array.Type></x:Array></CollectionView.ItemsSource></CollectionView>""",
		"new global::Microsoft.Maui.Controls.Label[]")]
	[InlineData(
		"""<Label><Label.TextColor><StaticResource><StaticResource.Key>accent</StaticResource.Key></StaticResource></Label.TextColor></Label>""",
		"Label.TextColorProperty, color")]
	[InlineData(
		"""<Label><Label.BindingContext><x:Reference><x:Reference.Name>source</x:Reference.Name></x:Reference></Label.BindingContext></Label>""",
		"BindingContextProperty, label")]
	public void MarkupExtensionPropertiesAsPropertyElements(string body, string expectedFragment)
	{
		var (result, generated) = RunGenerator(Page(body), Code);
		Assert.Empty(result.Diagnostics);
		Assert.Contains(expectedFragment, generated, StringComparison.Ordinal);
	}
}
