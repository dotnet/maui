using System;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

/// <summary>
/// {Binding BindingContext.X, Source={x:Reference e}} is compiled by casting BindingContext to e's x:DataType
/// (https://github.com/dotnet/maui/issues/34490, https://github.com/dotnet/maui/issues/23711).
/// </summary>
public class XReferenceBindingContextTests : SourceGenXamlInitializeComponentTestBase
{
	const string Code =
"""
using System.Collections.ObjectModel;
using System.Windows.Input;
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
	public ICommand? DeleteCommand { get; set; }
	public string Title { get; set; } = "Page";
	public ObservableCollection<ItemViewModel> Items { get; } = new();
	public ItemViewModel Selected { get; } = new();
}

public sealed class ItemViewModel
{
	public string Name { get; set; } = "Item";
}
""";

	const string CommandBinding = "TypedBinding<global::Test.TestPage, global::System.Windows.Input.ICommand?>";

	static string Page(string body, string rootAttributes = "x:DataType=\"local:PageViewModel\"") =>
$"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:Name="Root"
             {rootAttributes}>
{body}
</ContentPage>
""";

	const string ItemsWithDeleteButton =
"""
	<CollectionView ItemsSource="{Binding Items}">
		<CollectionView.ItemTemplate>
			<DataTemplate>
				<Button Text="{Binding Name}" Command="{Binding BindingContext.DeleteCommand, Source={x:Reference Root}}" CommandParameter="{Binding .}" />
			</DataTemplate>
		</CollectionView.ItemTemplate>
	</CollectionView>
""";

	[Fact]
	public void BindingContextPathIsCompiledWithCast()
	{
		var (result, generated) = RunGenerator(Page(ItemsWithDeleteButton), Code);

		Assert.NotNull(generated);
		Assert.Contains(CommandBinding, generated, StringComparison.Ordinal);
		Assert.Contains("as global::Test.PageViewModel", generated, StringComparison.Ordinal);
		Assert.Contains("TypedBinding<global::Test.ItemViewModel, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2024" || d.Id == "MAUIG2045");
	}

	[Fact]
	public void NamedElementBindingContextExpressionIsCompiledAsLiveBinding()
	{
		const string body =
"""
	<CollectionView ItemsSource="{Binding Items}">
		<CollectionView.ItemTemplate>
			<DataTemplate>
				<Button CommandParameter="{Root.BindingContext.Selected}" />
			</DataTemplate>
		</CollectionView.ItemTemplate>
	</CollectionView>
""";
		var (result, generated) = RunGenerator(Page(body), Code);

		Assert.Empty(result.Diagnostics);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Microsoft.Maui.Controls.ContentPage, global::Test.ItemViewModel>", generated, StringComparison.Ordinal);
		Assert.Contains("Source = this.Root", generated, StringComparison.Ordinal);
		Assert.Contains("__source.BindingContext as global::Test.PageViewModel", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ReferencedElementInsideScopeUsesInheritedDataType()
	{
		var xaml = Page(
"""
	<VerticalStackLayout x:Name="Host">
		<Label Text="{Binding BindingContext.Title, Source={x:Reference Host}}" />
	</VerticalStackLayout>
""");

		var (_, generated) = RunGenerator(xaml, Code);

		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Microsoft.Maui.Controls.VerticalStackLayout, string?>", generated, StringComparison.Ordinal);
		Assert.Contains("as global::Test.PageViewModel", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void NoDataTypeOnReferencedElementFallsBackToReflection()
	{
		var xaml = Page(
"""
	<CollectionView>
		<CollectionView.ItemTemplate>
			<DataTemplate x:DataType="local:ItemViewModel">
				<Button Command="{Binding BindingContext.DeleteCommand, Source={x:Reference Root}}" />
			</DataTemplate>
		</CollectionView.ItemTemplate>
	</CollectionView>
""", rootAttributes: "");

		var (_, generated) = RunGenerator(xaml, Code);

		Assert.NotNull(generated);
		Assert.DoesNotContain(CommandBinding, generated, StringComparison.Ordinal);
	}

	[Fact]
	public void OverriddenBindingContextIsNotTrusted()
	{
		var xaml = Page(
"""
	<VerticalStackLayout x:Name="Host" BindingContext="{Binding Selected}">
		<Label Text="{Binding BindingContext.Title, Source={x:Reference Host}}" />
	</VerticalStackLayout>
""");

		var (_, generated) = RunGenerator(xaml, Code);

		Assert.NotNull(generated);
		Assert.DoesNotContain("as global::Test.PageViewModel", generated, StringComparison.Ordinal);
	}
}
