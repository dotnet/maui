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

public static class Sources
{
	public static PageViewModel Typed { get; } = new();
	public static object Unknown { get; } = new PageViewModel();
}
public sealed class UnknownExtension : IMarkupExtension
{
	public object ProvideValue(System.IServiceProvider serviceProvider) => new PageViewModel();
}
""";

	const string CommandBinding = "BindingSlim<global::Test.TestPage, global::System.Windows.Input.ICommand?>";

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
	<CollectionView ItemsSource="{Binding Items}" IsGrouped="False">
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
		Assert.Contains("BindingSlim<global::Test.ItemViewModel, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2024" || d.Id == "MAUIG2045");
	}

	[Fact]
	public void NamedElementBindingContextExpressionIsCompiledAsLiveBinding()
	{
		const string body =
"""
	<CollectionView ItemsSource="{Binding Items}" IsGrouped="False">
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
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(\"BindingContext.Selected\", source:", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("as global::Test.PageViewModel", generated, StringComparison.Ordinal);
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
		Assert.Contains("BindingSlim<global::Microsoft.Maui.Controls.VerticalStackLayout, string?>", generated, StringComparison.Ordinal);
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

	[Fact]
	public void IntermediateBindingContextOverrideIsNotTrusted()
	{
		var xaml = Page(
"""
	<VerticalStackLayout BindingContext="{Binding Selected}">
		<VerticalStackLayout x:Name="Host">
			<Label Text="{Binding BindingContext.Title, Source={x:Reference Host}}" />
		</VerticalStackLayout>
	</VerticalStackLayout>
""");
		var (_, generated) = RunGenerator(xaml, Code);
		Assert.NotNull(generated);
		Assert.DoesNotContain("as global::Test.PageViewModel", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("StyleId, Source={x:Reference Root}")]
	[InlineData("BindingContext.Title, Source={x:Reference Root}")]
	[InlineData("StyleId, Source={RelativeSource Self}")]
	[InlineData("StyleId, Source={RelativeSource AncestorType={x:Type ContentPage}}")]
	[InlineData("Title, Source={RelativeSource AncestorType={x:Type local:PageViewModel}, Mode=FindAncestorBindingContext}")]
	[InlineData("Title, Source={x:Static local:Sources.Typed}")]
	[InlineData("Title, Source={StaticResource Model}")]
	public void NullDataTypeDisablesSourceInference(string binding)
	{
		foreach (var local in new[] { false, true })
		{
			var dataType = local ? "x:DataType=\"local:PageViewModel\"" : "x:DataType=\"{x:Null}\"";
			var suffix = local ? ", x:DataType={x:Null}" : "";
			var xaml = Page($"<ContentPage.Resources><local:PageViewModel x:Key=\"Model\" /></ContentPage.Resources><Label Text=\"{{Binding {binding}{suffix}}}\" />", dataType);
			var (_, generated) = RunGenerator(xaml, Code);
			Assert.NotNull(generated);
			Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
			Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
			Assert.DoesNotContain("BindingSlim<", generated, StringComparison.Ordinal);
		}
	}

	[Fact]
	public void BindingLocalDataTypeTakesPrecedenceOverReferenceType()
	{
		var xaml = Page("""
	<Label Text="{Binding Title, Source={x:Reference Root}, x:DataType=local:PageViewModel}" />
""");
		var (_, generated) = RunGenerator(xaml, Code);
		Assert.NotNull(generated);
		Assert.Contains("BindingSlim<global::Test.PageViewModel, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("BindingSlim<global::Test.TestPage,", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void InvalidBindingLocalDataTypeReportsTypeResolution()
	{
		var xaml = Page("""
	<Label Text="{Binding Title, Source={x:Reference Root}, x:DataType=local:MissingViewModel}" />
""");
		var (result, generated) = RunGenerator(xaml, Code, assertNoCompilationErrors: false);
		Assert.NotNull(generated);
		Assert.Contains(result.Diagnostics, d => d.Id == "MAUIX2000");
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("BindingSlim<", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Typed", true)]
	[InlineData("Unknown", false)]
	public void StaticSourceUsesOnlyAProvableDeclaredType(string member, bool compiled)
	{
		var xaml = Page($"<Label Text=\"{{Binding Title, Source={{x:Static local:Sources.{member}}}}}\" />");
		var (_, generated) = RunGenerator(xaml, Code);
		Assert.NotNull(generated);
		if (compiled)
			Assert.Contains("BindingSlim<global::Test.PageViewModel, string>", generated, StringComparison.Ordinal);
		else
		{
			Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
			Assert.DoesNotContain("BindingSlim<", generated, StringComparison.Ordinal);
			Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
		}
	}

	[Fact]
	public void MarkupExtensionResourceSourceFallsBackToReflection()
	{
		var xaml = Page("""
	<ContentPage.Resources>
		<local:UnknownExtension x:Key="Model" />
	</ContentPage.Resources>
	<Label Text="{Binding Title, Source={StaticResource Model}}" />
""");
		var (_, generated) = RunGenerator(xaml, Code);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("BindingSlim<", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("{Binding StyleId, Source={RelativeSource TemplatedParent}}")]
	[InlineData("{TemplateBinding StyleId}")]
	public void NullDataTypeDisablesTemplatedParentInference(string binding)
	{
		var xaml = Page($$"""
	<ContentPage.Resources>
		<ControlTemplate x:Key="Template" TargetType="ContentPage">
			<Label Text="{{binding}}" />
		</ControlTemplate>
	</ContentPage.Resources>
	<Label />
""", "x:DataType=\"{x:Null}\"");
		var (_, generated) = RunGenerator(xaml, Code);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("BindingSlim<", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("{Binding StyleId, Source={RelativeSource TemplatedParent}, x:DataType={x:Null}}")]
	[InlineData("{TemplateBinding StyleId, x:DataType={x:Null}}")]
	public void BindingLocalNullDisablesTemplatedParentInference(string binding)
	{
		var xaml = Page($$"""
	<ContentPage.Resources>
		<ControlTemplate x:Key="Template" TargetType="ContentPage">
			<Label Text="{{binding}}" />
		</ControlTemplate>
	</ContentPage.Resources>
	<Label />
""");
		var (_, generated) = RunGenerator(xaml, Code);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("BindingSlim<", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void BareAncestorTypeUsesRelativeSourceNamespace()
	{
		var xaml = Page("""
	<Label xmlns:vm="clr-namespace:Test"
	       Text="{Binding Title, Source={RelativeSource AncestorType=vm:PageViewModel}}" />
""", "");
		var (result, generated) = RunGenerator(xaml, Code);
		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error);
		Assert.NotNull(generated);
		Assert.Contains("BindingSlim<global::Test.PageViewModel, string>", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void BareAncestorTypeUsesNamespaceDeclaredOnRelativeSource()
	{
		var xaml = Page("""
	<Label>
		<Label.Text>
			<BindingExtension Path="Title">
				<BindingExtension.Source>
					<RelativeSource xmlns:vm="clr-namespace:Test" AncestorType="vm:PageViewModel" />
				</BindingExtension.Source>
			</BindingExtension>
		</Label.Text>
	</Label>
""", "");
		var (result, generated) = RunGenerator(xaml, Code);
		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error);
		Assert.NotNull(generated);
		Assert.Contains("BindingSlim<global::Test.PageViewModel, string>", generated, StringComparison.Ordinal);
	}
}
