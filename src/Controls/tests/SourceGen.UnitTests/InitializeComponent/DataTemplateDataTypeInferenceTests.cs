using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen.SourceGeneratorDriver;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class DataTemplateDataTypeInferenceTests : SourceGenXamlInitializeComponentTestBase
{
	const string Code =
"""
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

[assembly: XmlnsDefinition("http://schemas.microsoft.com/dotnet/2021/maui", "Test")]

namespace Test;

public sealed partial class TestPage : ContentPage
{
	public TestPage() => InitializeComponent();
}

public sealed class PageViewModel
{
	public string Name { get; set; } = "Page";
	public ObservableCollection<ItemViewModel> Items { get; } = new();
	public ItemViewModel[] ItemArray { get; } = [];
	public IReadOnlyList<ItemViewModel>? NullableItems { get; set; }
	public List<ItemGroup> Groups { get; } = new();
	public IEnumerable Untyped { get; } = new List<object>();
	public List<object> Objects { get; } = new();
	public Nested Nested { get; } = new();
	public bool Grouped { get; set; }
}

public sealed class Nested
{
	public List<ItemViewModel> Items { get; } = new();
}

public class ItemBase
{
	public string Name { get; set; } = "Item";
}

public sealed class ItemViewModel : ItemBase
{
}

public sealed class ItemGroup : List<ItemViewModel>
{
	public string Title { get; set; } = "Group";
}

public sealed class MyItemsControl : ContentView
{
	public IEnumerable? ItemsSource { get; set; }
	public DataTemplate? ItemTemplate { get; set; }
}

public sealed class IdentityConverter : IValueConverter
{
	public object? Convert(object? value, System.Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value;
	public object? ConvertBack(object? value, System.Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value;
}
public sealed class ItemsExtension : IMarkupExtension
{
	public object ProvideValue(System.IServiceProvider serviceProvider) => new List<string>();
}
""";

	const string ItemBinding = "BindingSlim<global::Test.ItemViewModel, string>";
	const string PageBinding = "BindingSlim<global::Test.PageViewModel, string>";

	static (GeneratorDriverRunResult result, string? generated) RunWithInferenceOption(string xaml, bool? enabled, string noWarn = "")
	{
		var compilation = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(Code));
		var file = new AdditionalFile(ToAdditionalText("Test.xaml", xaml), "Xaml", "Test.xaml",
			TargetPath: null, ManifestResourceName: $"{compilation.AssemblyName}.Test.xaml",
			TargetFramework: null, NoWarn: noWarn, InferDataTemplateDataType: enabled);
		var result = RunGenerator<XamlGenerator>(compilation, file);
		var generated = result.Results.Single().GeneratedSources.Single(s => s.HintName.EndsWith(".xsg.cs", StringComparison.Ordinal)).SourceText.ToString();
		return (result, generated);
	}

	[Theory]
	[InlineData(null, "Items")]
	[InlineData(true, "Items")]
	[InlineData(false, "Items")]
	[InlineData(false, "Untyped")]
	public void TemplateInferenceSwitchControlsInheritedType(bool? enabled, string itemsSource)
	{
		var xaml = Page($$"""
	<CollectionView ItemsSource="{Binding {{itemsSource}}}" IsGrouped="False">
		<CollectionView.ItemTemplate>
			<DataTemplate>
				<Label Text="{Binding Name}" />
			</DataTemplate>
		</CollectionView.ItemTemplate>
	</CollectionView>
""");
		var (result, generated) = RunWithInferenceOption(xaml, enabled);

		Assert.NotNull(generated);
		Assert.Contains(enabled == false ? PageBinding : ItemBinding, generated, StringComparison.Ordinal);
		Assert.DoesNotContain(enabled == false ? ItemBinding : PageBinding, generated, StringComparison.Ordinal);
		Assert.Equal(enabled == false, result.Diagnostics.Any(d => d.Id == "MAUIG2024"));
	}

	[Theory]
	[InlineData("local:ItemGroup", "Title", "Test.ItemGroup")]
	[InlineData("local:ItemBase", "Name", "Test.ItemBase")]
	public void DifferentExplicitTypeReportsInfoOnceAndStillWins(string dataType, string path, string explicitType)
	{
		var xaml = Page($$"""
	<CollectionView ItemsSource="{Binding Items}" IsGrouped="False">
		<CollectionView.ItemTemplate>
			<DataTemplate x:DataType="{{dataType}}">
				<VerticalStackLayout>
					<Label Text="{Binding {{path}}}" />
					<Label Text="{Binding {{path}}}" />
				</VerticalStackLayout>
			</DataTemplate>
		</CollectionView.ItemTemplate>
	</CollectionView>
""");
		var (result, generated) = RunGenerator(xaml, Code);

		var diagnostic = Assert.Single(result.Diagnostics, d => d.Id == "MAUIG2047");
		Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
		Assert.Contains($"x:DataType \"global::{explicitType}\"", diagnostic.GetMessage(), StringComparison.Ordinal);
		Assert.Contains("ItemsSource suggests \"global::Test.ItemViewModel\"", diagnostic.GetMessage(), StringComparison.Ordinal);
		Assert.Contains("CollectionView.ItemTemplate", diagnostic.GetMessage(), StringComparison.Ordinal);
		Assert.Contains("The explicit x:DataType is used", diagnostic.GetMessage(), StringComparison.Ordinal);
		Assert.Equal("Test.xaml", diagnostic.Location.GetLineSpan().Path);
		Assert.Equal(Array.FindIndex(xaml.Split('\n'), line => line.Contains("<DataTemplate", StringComparison.Ordinal)),
			diagnostic.Location.GetLineSpan().StartLinePosition.Line);
		Assert.NotNull(generated);
		Assert.Contains($"BindingSlim<global::{explicitType}, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain(ItemBinding, generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("local:ItemViewModel", "False", true, "")]
	[InlineData("local:ItemBase", "False", false, "")]
	[InlineData("local:ItemBase", "{Binding Grouped}", true, "")]
	[InlineData("local:ItemBase", "False", true, "MAUIG2047")]
	public void TemplateMismatchIsNotReportedWhenEqualDisabledUnprovableOrSuppressed(string dataType, string grouped, bool enabled, string noWarn)
	{
		var xaml = Page($$"""
	<CollectionView ItemsSource="{Binding Items}" IsGrouped="{{grouped}}">
		<CollectionView.ItemTemplate>
			<DataTemplate x:DataType="{{dataType}}">
				<Label Text="{Binding Name}" />
			</DataTemplate>
		</CollectionView.ItemTemplate>
	</CollectionView>
""");
		var (result, generated) = RunWithInferenceOption(xaml, enabled, noWarn);

		Assert.NotNull(generated);
		Assert.Contains($"BindingSlim<global::Test.{dataType.Substring("local:".Length)}, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2047");
	}

	[Theory]
	[InlineData("GroupHeaderTemplate")]
	[InlineData("GroupFooterTemplate")]
	public void GroupTemplateMismatchIdentifiesTemplateProperty(string templateProperty)
	{
		var xaml = Page($$"""
	<CollectionView ItemsSource="{Binding Groups}" IsGrouped="True">
		<CollectionView.{{templateProperty}}>
			<DataTemplate x:DataType="local:ItemViewModel">
				<Label Text="{Binding Name}" />
			</DataTemplate>
		</CollectionView.{{templateProperty}}>
	</CollectionView>
""");
		var (result, generated) = RunGenerator(xaml, Code);

		Assert.NotNull(generated);
		var diagnostic = Assert.Single(result.Diagnostics, d => d.Id == "MAUIG2047");
		Assert.Contains($"CollectionView.{templateProperty}", diagnostic.GetMessage(), StringComparison.Ordinal);
		Assert.Contains("global::Test.ItemGroup", diagnostic.GetMessage(), StringComparison.Ordinal);
		Assert.Contains(ItemBinding, generated, StringComparison.Ordinal);
	}

	[Fact]
	public void TemplateWithItsOwnBindingContextDoesNotReportMismatch()
	{
		var xaml = Page("""
	<CollectionView ItemsSource="{Binding Items}" IsGrouped="False">
		<CollectionView.ItemTemplate>
			<DataTemplate x:DataType="local:ItemGroup" BindingContext="{Binding Groups[0]}">
				<Label Text="{Binding Title}" />
			</DataTemplate>
		</CollectionView.ItemTemplate>
	</CollectionView>
""");
		var (result, generated) = RunGenerator(xaml, Code);

		Assert.NotNull(generated);
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2047");
	}

	static string Page(string body) =>
$"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:PageViewModel">
{body}
</ContentPage>
""";

	[Theory]
	[InlineData("{Binding Items}")]
	[InlineData("{Binding Path=Items}")]
	[InlineData("{Binding Path='Items'}")]
	[InlineData("{Binding Items, Mode=OneWay}")]
	[InlineData("{Binding ItemArray}")]
	[InlineData("{Binding NullableItems}")]
	[InlineData("{Binding Nested.Items}")]
	public void CollectionViewItemTemplateInfersItemType(string itemsSource)
	{
		var xaml = Page(
$"""
	<CollectionView ItemsSource="{itemsSource}" IsGrouped="False">
		<CollectionView.ItemTemplate>
			<DataTemplate>
				<Label Text="{"{Binding Name}"}" />
			</DataTemplate>
		</CollectionView.ItemTemplate>
	</CollectionView>
""");

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.NotNull(generated);
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2024");
		Assert.Contains(ItemBinding, generated, StringComparison.Ordinal);
		Assert.DoesNotContain(PageBinding, generated, StringComparison.Ordinal);
	}

	[Fact]
	public void BindingElementSyntaxInfersItemType()
	{
		var xaml = Page(
"""
	<CollectionView IsGrouped="False">
		<CollectionView.ItemsSource>
			<Binding Path="Items" />
		</CollectionView.ItemsSource>
		<CollectionView.ItemTemplate>
			<DataTemplate>
				<Label Text="{Binding Name}" />
			</DataTemplate>
		</CollectionView.ItemTemplate>
	</CollectionView>
""");

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.NotNull(generated);
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2024");
		Assert.Contains(ItemBinding, generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ExplicitXDataTypeWins()
	{
		var xaml = Page(
"""
	<CollectionView ItemsSource="{Binding Items}">
		<CollectionView.ItemTemplate>
			<DataTemplate x:DataType="local:ItemGroup">
				<Label Text="{Binding Title}" />
			</DataTemplate>
		</CollectionView.ItemTemplate>
	</CollectionView>
""");

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.NotNull(generated);
		Assert.Contains("BindingSlim<global::Test.ItemGroup, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain(ItemBinding, generated, StringComparison.Ordinal);
	}

	[Fact]
	public void GroupedCollectionViewInfersGroupAndItemTypes()
	{
		var xaml = Page(
"""
	<CollectionView ItemsSource="{Binding Groups}" IsGrouped="True">
		<CollectionView.GroupHeaderTemplate>
			<DataTemplate>
				<Label Text="{Binding Title}" />
			</DataTemplate>
		</CollectionView.GroupHeaderTemplate>
		<CollectionView.GroupFooterTemplate>
			<DataTemplate>
				<Label Text="{Binding Title}" />
			</DataTemplate>
		</CollectionView.GroupFooterTemplate>
		<CollectionView.ItemTemplate>
			<DataTemplate>
				<Label Text="{Binding Name}" />
			</DataTemplate>
		</CollectionView.ItemTemplate>
	</CollectionView>
""");

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.NotNull(generated);
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2024");
		Assert.Equal(2, Count(generated!, "BindingSlim<global::Test.ItemGroup, string>"));
		Assert.Contains(ItemBinding, generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ListViewWithViewCellInfersItemType()
	{
		var xaml = Page(
"""
	<ListView ItemsSource="{Binding Items}" IsGroupingEnabled="False">
		<ListView.ItemTemplate>
			<DataTemplate>
				<ViewCell>
					<Label Text="{Binding Name}" />
				</ViewCell>
			</DataTemplate>
		</ListView.ItemTemplate>
	</ListView>
""");

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.NotNull(generated);
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2024");
		Assert.Contains(ItemBinding, generated, StringComparison.Ordinal);
	}

	[Fact]
	public void CarouselViewInfersItemTypeWithoutGroupingProperty()
	{
		var xaml = Page(
"""
	<CarouselView ItemsSource="{Binding Items}">
		<CarouselView.ItemTemplate>
			<DataTemplate>
				<Label Text="{Binding Name}" />
			</DataTemplate>
		</CarouselView.ItemTemplate>
	</CarouselView>
""");

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.NotNull(generated);
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2024");
		Assert.Contains(ItemBinding, generated, StringComparison.Ordinal);
		Assert.DoesNotContain(PageBinding, generated, StringComparison.Ordinal);
	}

	[Fact]
	public void BindableLayoutInfersItemType()
	{
		var xaml = Page(
"""
	<VerticalStackLayout BindableLayout.ItemsSource="{Binding Items}">
		<BindableLayout.ItemTemplate>
			<DataTemplate>
				<Label Text="{Binding Name}" />
			</DataTemplate>
		</BindableLayout.ItemTemplate>
	</VerticalStackLayout>
""");

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.NotNull(generated);
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2024");
		Assert.Contains(ItemBinding, generated, StringComparison.Ordinal);
	}

	[Fact]
	public void InferredTypePropagatesIntoNestedTemplates()
	{
		var xaml = Page(
"""
	<CollectionView ItemsSource="{Binding Groups}" IsGrouped="False">
		<CollectionView.ItemTemplate>
			<DataTemplate>
				<VerticalStackLayout>
					<Label Text="{Binding Title}" />
					<CollectionView ItemsSource="{Binding .}" IsGrouped="False">
						<CollectionView.ItemTemplate>
							<DataTemplate>
								<Label Text="{Binding Name}" />
							</DataTemplate>
						</CollectionView.ItemTemplate>
					</CollectionView>
				</VerticalStackLayout>
			</DataTemplate>
		</CollectionView.ItemTemplate>
	</CollectionView>
""");

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.NotNull(generated);
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2024");
		Assert.Contains("BindingSlim<global::Test.ItemGroup, string>", generated, StringComparison.Ordinal);
		Assert.Contains(ItemBinding, generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ExplicitSourceInsideInferredTemplateDoesNotUseItemType()
	{
		var xaml = Page("""
	<ContentPage.Resources>
		<local:PageViewModel x:Key="Source" />
	</ContentPage.Resources>
	<CollectionView ItemsSource="{Binding Items}" IsGrouped="False">
		<CollectionView.ItemTemplate>
			<DataTemplate>
				<Label Text="{Binding Name, Source={StaticResource Source}}" />
			</DataTemplate>
		</CollectionView.ItemTemplate>
	</CollectionView>
""");
		var (_, generated) = RunGenerator(xaml, Code);
		Assert.NotNull(generated);
		// A binding with a Source reads the type of the source.
		Assert.DoesNotContain("<global::Test.ItemViewModel, string>", generated, StringComparison.Ordinal);
		Assert.Contains("BindingSlim<global::Test.PageViewModel, string>", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void NullDataTypeDisablesTemplateInference(bool enabled)
	{
		var xaml = Page("""
	<CollectionView ItemsSource="{Binding Items}" IsGrouped="False" x:DataType="{x:Null}">
		<CollectionView.ItemTemplate>
			<DataTemplate>
				<Label Text="{Binding Name}" />
			</DataTemplate>
		</CollectionView.ItemTemplate>
	</CollectionView>
""");
		var (result, generated) = RunWithInferenceOption(xaml, enabled);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("BindingSlim", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2047");
	}

	[Theory]
	[InlineData(" x:DataType=\"{x:Null}\"", "{Binding Name}", true)]
	[InlineData(" x:DataType=\"{x:Null}\"", "{Binding Name}", false)]
	[InlineData("", "{Binding Name, x:DataType={x:Null}}", true)]
	[InlineData("", "{Binding Name, x:DataType={x:Null}}", false)]
	public void NullDataTypeOnTemplateOrBindingDisablesItemInference(string templateDataType, string binding, bool enabled)
	{
		var xaml = Page($$"""
	<CollectionView ItemsSource="{Binding Items}" IsGrouped="False">
		<CollectionView.ItemTemplate>
			<DataTemplate{{templateDataType}}>
				<Label Text="{{binding}}" />
			</DataTemplate>
		</CollectionView.ItemTemplate>
	</CollectionView>
""");
		var (result, generated) = RunWithInferenceOption(xaml, enabled);
		Assert.NotNull(generated);
		Assert.DoesNotContain(ItemBinding, generated, StringComparison.Ordinal);
		Assert.DoesNotContain(PageBinding, generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2047");
	}

	[Theory]
	// Anything that can change what reaches the template at runtime disables inference.
	[InlineData("<CollectionView ItemsSource=\"{Binding Untyped}\" IsGrouped=\"False\">")]
	[InlineData("<CollectionView ItemsSource=\"{Binding Objects}\" IsGrouped=\"False\">")]
	[InlineData("<CollectionView ItemsSource=\"{Binding Items, Converter={StaticResource Conv}}\" IsGrouped=\"False\">")]
	[InlineData("<CollectionView ItemsSource=\"{Binding Items, Source={x:Reference Root}}\" IsGrouped=\"False\">")]
	[InlineData("<CollectionView ItemsSource=\"{Binding Items, TargetNullValue={StaticResource Conv}}\" IsGrouped=\"False\">")]
	[InlineData("<CollectionView ItemsSource=\"{Binding Items, FallbackValue={StaticResource Conv}}\" IsGrouped=\"False\">")]
	[InlineData("<CollectionView ItemsSource=\"{Binding Items}\" BindingContext=\"{Binding Nested}\" IsGrouped=\"False\">")]
	[InlineData("<CollectionView ItemsSource=\"{Binding Items}\">")]
	[InlineData("<CollectionView ItemsSource=\"{Binding Items}\" IsGrouped=\"{Binding Grouped}\">")]
	[InlineData("<CollectionView ItemsSource=\"{Binding Groups}\" IsGrouped=\"{Binding Grouped}\">")]
	[InlineData("<CollectionView ItemsSource=\"{Binding Items}\" Style=\"{StaticResource GroupStyle}\">")]
	[InlineData("<CollectionView ItemsSource=\"{Items}\" IsGrouped=\"False\">")]
	[InlineData("<local:MyItemsControl ItemsSource=\"{Binding Items}\">")]
	public void DoesNotInferWhenTheItemTypeIsNotProvable(string openingTag)
	{
		var closingTag = openingTag.StartsWith("<local:", StringComparison.Ordinal) ? "</local:MyItemsControl>" : "</CollectionView>";
		var propertyPrefix = openingTag.StartsWith("<local:", StringComparison.Ordinal) ? "local:MyItemsControl" : "CollectionView";
		var xaml = Page(
$"""
	<ContentPage.Resources>
		<local:IdentityConverter x:Key="Conv" />
		<Style x:Key="GroupStyle" TargetType="CollectionView">
			<Setter Property="IsGrouped" Value="True" />
		</Style>
	</ContentPage.Resources>
	{openingTag}
		<{propertyPrefix}.ItemTemplate>
			<DataTemplate>
				<Label Text="{"{Binding Name}"}" />
			</DataTemplate>
		</{propertyPrefix}.ItemTemplate>
	{closingTag}
""");

		var input = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(Code, cancellationToken: TestContext.Current.CancellationToken));
		Assert.DoesNotContain(input.GetDiagnostics(TestContext.Current.CancellationToken), d => d.Severity == DiagnosticSeverity.Error && d.Id != "CS0103");
		var (result, generated) = RunGenerator(xaml.Replace("x:Class=\"Test.TestPage\"", "x:Class=\"Test.TestPage\" x:Name=\"Root\"", StringComparison.Ordinal), Code);

		Assert.NotNull(generated);
		Assert.DoesNotContain(ItemBinding, generated, StringComparison.Ordinal);
		if (openingTag.Contains("{Items}", StringComparison.Ordinal))
			Assert.Contains("global::Test.ItemsExtension", generated, StringComparison.Ordinal);
		if (!openingTag.StartsWith("<local:", StringComparison.Ordinal))
			Assert.DoesNotContain(PageBinding, generated, StringComparison.Ordinal);
		Assert.Contains(result.Diagnostics, d => d.Id == "MAUIG2024");
	}

	[Theory]
	[InlineData("FallbackValue")]
	[InlineData("TargetNullValue")]
	public void BindingElementWithReplacementDoesNotInferItemType(string replacement)
	{
		var xaml = Page($$"""
	<CollectionView IsGrouped="False">
		<CollectionView.ItemsSource>
			<Binding Path="Items" {{replacement}}="{x:Null}" />
		</CollectionView.ItemsSource>
		<CollectionView.ItemTemplate>
			<DataTemplate><Label Text="{Binding Name}" /></DataTemplate>
		</CollectionView.ItemTemplate>
	</CollectionView>
""");
		var (result, generated) = RunGenerator(xaml, Code);
		Assert.NotNull(generated);
		Assert.DoesNotContain(ItemBinding, generated, StringComparison.Ordinal);
		Assert.DoesNotContain(PageBinding, generated, StringComparison.Ordinal);
		Assert.Contains(result.Diagnostics, d => d.Id == "MAUIG2024");
	}

	static int Count(string value, string search)
	{
		var count = 0;
		var index = 0;
		while ((index = value.IndexOf(search, index, StringComparison.Ordinal)) >= 0)
		{
			count++;
			index += search.Length;
		}

		return count;
	}
}
