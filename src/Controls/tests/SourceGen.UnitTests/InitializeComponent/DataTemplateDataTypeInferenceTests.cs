using System;
using System.Linq;
using Xunit;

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

namespace Test;

[XamlProcessing(XamlInflator.SourceGen)]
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

public sealed class ItemViewModel
{
	public string Name { get; set; } = "Item";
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
""";

	const string ItemBinding = "TypedBinding<global::Test.ItemViewModel, string>";
	const string PageBinding = "TypedBinding<global::Test.PageViewModel, string>";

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
	[InlineData("{Binding Items, Mode=OneWay}")]
	[InlineData("{Binding ItemArray}")]
	[InlineData("{Binding NullableItems}")]
	[InlineData("{Binding Nested.Items}")]
	public void CollectionViewItemTemplateInfersItemType(string itemsSource)
	{
		var xaml = Page(
$"""
	<CollectionView ItemsSource="{itemsSource}">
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
	<CollectionView>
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
		Assert.Contains("TypedBinding<global::Test.ItemGroup, string>", generated, StringComparison.Ordinal);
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
		Assert.Equal(2, Count(generated!, "TypedBinding<global::Test.ItemGroup, string>"));
		Assert.Contains(ItemBinding, generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ListViewWithViewCellInfersItemType()
	{
		var xaml = Page(
"""
	<ListView ItemsSource="{Binding Items}">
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
	<CollectionView ItemsSource="{Binding Groups}">
		<CollectionView.ItemTemplate>
			<DataTemplate>
				<VerticalStackLayout>
					<Label Text="{Binding Title}" />
					<CollectionView ItemsSource="{Binding .}">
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
		Assert.Contains("TypedBinding<global::Test.ItemGroup, string>", generated, StringComparison.Ordinal);
		Assert.Contains(ItemBinding, generated, StringComparison.Ordinal);
	}

	[Theory]
	// Anything that can change what reaches the template at runtime disables inference.
	[InlineData("<CollectionView ItemsSource=\"{Binding Untyped}\">")]
	[InlineData("<CollectionView ItemsSource=\"{Binding Objects}\">")]
	[InlineData("<CollectionView ItemsSource=\"{Binding Items, Converter={StaticResource Conv}}\">")]
	[InlineData("<CollectionView ItemsSource=\"{Binding Items, Source={x:Reference Root}}\">")]
	[InlineData("<CollectionView ItemsSource=\"{Binding Items}\" BindingContext=\"{Binding Nested}\">")]
	[InlineData("<CollectionView ItemsSource=\"{Binding Items}\" IsGrouped=\"{Binding Grouped}\">")]
	[InlineData("<CollectionView ItemsSource=\"{Binding Groups}\" IsGrouped=\"{Binding Grouped}\">")]
	[InlineData("<local:MyItemsControl ItemsSource=\"{Binding Items}\">")]
	public void DoesNotInferWhenTheItemTypeIsNotProvable(string openingTag)
	{
		var closingTag = openingTag.StartsWith("<local:", StringComparison.Ordinal) ? "</local:MyItemsControl>" : "</CollectionView>";
		var propertyPrefix = openingTag.StartsWith("<local:", StringComparison.Ordinal) ? "local:MyItemsControl" : "CollectionView";
		var xaml = Page(
$"""
	<ContentPage.Resources>
		<local:IdentityConverter x:Key="Conv" />
	</ContentPage.Resources>
	{openingTag}
		<{propertyPrefix}.ItemTemplate>
			<DataTemplate>
				<Label Text="{"{Binding Name}"}" />
			</DataTemplate>
		</{propertyPrefix}.ItemTemplate>
	{closingTag}
""");

		var code = Code + """

namespace Test
{
	public sealed class IdentityConverter : IValueConverter
	{
		public object? Convert(object? value, System.Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value;
		public object? ConvertBack(object? value, System.Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value;
	}
}
""";

		var (result, generated) = RunGenerator(xaml.Replace("x:Class=\"Test.TestPage\"", "x:Class=\"Test.TestPage\" x:Name=\"Root\"", StringComparison.Ordinal), code);

		Assert.NotNull(generated);
		Assert.DoesNotContain(ItemBinding, generated, StringComparison.Ordinal);
		// The template keeps the pre-existing behavior: outer x:DataType plus the MAUIG2024 warning.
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
