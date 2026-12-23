using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.Xaml;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen.SourceGeneratorDriver;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class XDataTypePropagationTests : SourceGenXamlInitializeComponentTestBase
{
	const string Code =
"""
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

namespace Test;

[XamlProcessing(XamlInflator.SourceGen)]
public sealed partial class TestPage : ContentPage
{
	public string PageTitle { get; set; } = "Page";
	public TestPage() => InitializeComponent();
}

public sealed class RootViewModel
{
	public object Child { get; set; } = new();
	public string Name { get; set; } = "Root";
}

public sealed class BindingSource
{
	public int Child { get; set; }
}

public sealed class ItemViewModel
{
	public string Name { get; set; } = "Item";
}

public sealed class RequiredOwner : ContentView
{
	public required Label Item { get; set; }
}
""";

	[Fact]
	public void BindingContextUsesBindingLocalXDataType()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:RootViewModel">
	<ContentPage.Resources>
		<local:BindingSource x:Key="Source" />
	</ContentPage.Resources>
	<ContentView BindingContext="{Binding Child, Source={StaticResource Source}, x:DataType=local:BindingSource}" />
</ContentPage>
""";

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.Empty(result.Diagnostics);
		Assert.NotNull(generated);
		// The int boxes into the object of BindingContext.
		Assert.Contains("OneWayBindingSlim<global::Test.BindingSource, object?>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("<global::Test.RootViewModel,", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void BindingContextUsesBindingLocalNullDataType()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:RootViewModel">
	<VerticalStackLayout>
		<ContentView BindingContext="{Binding Child, x:DataType={x:Null}}" />
		<Label Text="{Binding Name}" />
	</VerticalStackLayout>
</ContentPage>
""";

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.Empty(result.Diagnostics);
		Assert.NotNull(generated);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
		Assert.Equal(1, Count(generated, "BindingSlim<global::Test.RootViewModel,"));
		Assert.Contains("BindingSlim<global::Test.RootViewModel, string>", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void BindingContextSkipsTargetXDataType()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:RootViewModel">
	<ContentView x:DataType="local:BindingSource"
	             BindingContext="{Binding Child}" />
</ContentPage>
""";

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.Empty(result.Diagnostics);
		Assert.NotNull(generated);
		Assert.Contains("OneWayBindingSlim<global::Test.RootViewModel, object>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("<global::Test.BindingSource,", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void UnresolvedInheritedXDataTypeReportsTypeResolution()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:MissingViewModel">
	<Label Text="{Binding Name}" />
</ContentPage>
""";

		var (result, generated) = RunGenerator(xaml, Code, assertNoCompilationErrors: false);

		Assert.NotNull(generated);
		Assert.Contains(result.Diagnostics, diagnostic =>
			diagnostic.Id == "MAUIX2000"
			&& diagnostic.GetMessage().Contains("MissingViewModel", StringComparison.Ordinal));
		Assert.DoesNotContain("TypedBinding", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("BindingSlim", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void UnresolvedXTypeReportsParserDiagnostic()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="{x:Type local:MissingViewModel}">
	<Label Text="{Binding Name}" />
</ContentPage>
""";

		var (result, _) = RunGenerator(xaml, Code, assertNoCompilationErrors: false);

		var diagnostic = Assert.Single(result.Diagnostics.Where(item => item.Id == "MAUIG1001"));
		Assert.True(
			diagnostic.GetMessage().Contains("TypeExtension which cannot be resolved", StringComparison.Ordinal),
			string.Join(Environment.NewLine, result.Diagnostics.Select(item => $"{item.Id}: {item.GetMessage()}")));
		Assert.DoesNotContain(result.Diagnostics, item => item.Id == "MAUIX2000");
	}

	[Fact]
	public void UnresolvedElementXTypeReportsParserDiagnostic()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage">
	<Label />
</ContentPage>
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(Code, cancellationToken: TestContext.Current.CancellationToken));
		var file = new AdditionalXamlFile("Test.xaml", xaml, RelativePath: "Test.xaml");
		var options = CreateAnalyzerConfigOptionsProvider(file).GetOptions(file.Text);
		var projectItem = new ProjectItem(file.Text, options);
		var diagnostics = new List<Diagnostic>();
		var rootType = compilation.GetTypeByMetadataName("Test.TestPage")!;
		var context = new SourceGenContext(
			new IndentedTextWriter(new StringWriter()),
			compilation,
			default,
			AssemblyAttributes.Empty,
			new Dictionary<XmlType, INamedTypeSymbol>(),
			rootType,
			rootType.BaseType,
			projectItem,
			diagnostics.Add);
		var root = GeneratorHelpers.ParseXaml(xaml, AssemblyAttributes.Empty)!;
		root.Accept(new XamlNodeVisitor((node, parent) => node.Parent = parent), null);
		var typeElement = new ElementNode(
			new XmlType(XamlParser.X2009Uri, "TypeExtension", null),
			XamlParser.X2009Uri,
			root.NamespaceResolver)
		{
			Parent = root,
		};
		typeElement.Properties[new XmlName("", "TypeName")] = new ValueNode(
			"local:MissingViewModel",
			root.NamespaceResolver);
		root.Properties[XmlName.xDataType] = typeElement;
		var label = Assert.Single(root.CollectionItems.OfType<ElementNode>());

		Assert.False(XDataTypeResolver.TryGetXDataType(label, context, out _, reportDiagnostics: true));
		var diagnostic = Assert.Single(diagnostics, item => item.Id == "MAUIG1001");
		Assert.Contains("TypeExtension which cannot be resolved", diagnostic.GetMessage(), StringComparison.Ordinal);
		Assert.DoesNotContain(diagnostics, item => item.Id == "MAUIX2000");
	}

	[Fact]
	public void ExplicitNullOnAncestorBlocksInheritedXDataType()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:RootViewModel">
	<VerticalStackLayout>
		<HorizontalStackLayout x:DataType="{x:Null}">
			<Label Text="{Binding Name}" />
		</HorizontalStackLayout>
		<Label Text="{Binding Name}" />
	</VerticalStackLayout>
</ContentPage>
""";

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.Empty(result.Diagnostics);
		Assert.NotNull(generated);
		Assert.Equal(1, Count(generated, "BindingSlim<global::Test.RootViewModel,"));
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void LazyTemplatesPreserveLocalAndOuterScopes()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:RootViewModel">
	<ContentPage.Resources>
		<DataTemplate x:Key="Outer">
			<Label Text="{Binding Name}" />
		</DataTemplate>
		<DataTemplate x:Key="Annotated" x:DataType="local:ItemViewModel">
			<Label Text="{Binding Name}" />
		</DataTemplate>
		<Label x:Key="LazyLabel" x:Shared="False"
		       x:DataType="local:RootViewModel"
		       Text="{Binding Name}" />
	</ContentPage.Resources>
</ContentPage>
""";

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.NotNull(generated);
		Assert.Single(result.Diagnostics.Where(diagnostic => diagnostic.Id == "MAUIG2024"));
		Assert.Equal(2, Count(generated, "BindingSlim<global::Test.RootViewModel, string>"));
		Assert.Contains("BindingSlim<global::Test.ItemViewModel, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void RelativeSourceUsesAncestorTypeAndDoesNotUseInheritedTemplateTypeForSelf()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage">
	<CollectionView>
		<CollectionView.ItemTemplate>
			<DataTemplate x:DataType="local:ItemViewModel">
				<VerticalStackLayout>
					<Label Text="{Binding PageTitle, Source={RelativeSource AncestorType={x:Type local:TestPage}}}" />
					<Label Text="{Binding Text, Source={RelativeSource Self}}" />
				</VerticalStackLayout>
			</DataTemplate>
		</CollectionView.ItemTemplate>
	</CollectionView>
</ContentPage>
""";

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.Empty(result.Diagnostics);
		Assert.NotNull(generated);
		Assert.Contains("BindingSlim<global::Test.TestPage, string>", generated, StringComparison.Ordinal);
		Assert.Contains("BindingSlim<global::Microsoft.Maui.Controls.Label, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void DataTriggerBindingInheritsEnclosingDataType()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:RootViewModel">
	<Label>
		<Label.Triggers>
			<DataTrigger TargetType="Label" Binding="{Binding Name}" Value="Root">
				<Setter Property="Text" Value="Matched" />
			</DataTrigger>
		</Label.Triggers>
	</Label>
</ContentPage>
""";

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.Empty(result.Diagnostics);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Test.RootViewModel, string>", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void XReferenceUsesReferencedTypeAndFallbackRemainsRuntime()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:RootViewModel">
	<VerticalStackLayout>
		<Slider x:Name="Source" />
		<Label Text="{Binding Value, Source={x:Reference Source}}" />
		<Label Text="{Binding Missing, Source={x:Reference Source}}" />
	</VerticalStackLayout>
</ContentPage>
""";

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "MAUIG2045");
		Assert.NotNull(generated);
		Assert.Contains("OneWayBindingSlim<global::Microsoft.Maui.Controls.Slider, string?>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("<global::Test.RootViewModel,", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void EarlyXArrayAndRequiredPropertyPassesCompileBindings()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:RootViewModel">
	<VerticalStackLayout>
		<CollectionView>
			<CollectionView.ItemsSource>
				<x:Array Type="{x:Type Label}">
					<Label Text="{Binding Name}" />
				</x:Array>
			</CollectionView.ItemsSource>
		</CollectionView>
		<local:RequiredOwner>
			<local:RequiredOwner.Item>
				<Label Text="{Binding Name}" />
			</local:RequiredOwner.Item>
		</local:RequiredOwner>
	</VerticalStackLayout>
</ContentPage>
""";

		var (result, generated) = RunGenerator(xaml, Code, enableIncrementalHotReload: true);

		Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.NotNull(generated);
		Assert.Equal(2, Count(generated, "TypedBinding<global::Test.RootViewModel, string>"));
		Assert.DoesNotContain("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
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

[Collection("XamlHotReloadTests")]
public sealed class XDataTypePropagationHotReloadTests : SourceGenXamlInitializeComponentTestBase, IDisposable
{
	const string Code =
"""
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

namespace Test;

public sealed class ViewModel
{
	public string Name { get; set; } = "Name";
	public string Other { get; set; } = "Other";
}

[XamlProcessing(XamlInflator.SourceGen)]
public sealed partial class TestPage : ContentPage
{
	public TestPage() => InitializeComponent();
}
""";

	public XDataTypePropagationHotReloadTests() => XamlHotReloadState.Reset();
	public void Dispose() => XamlHotReloadState.Reset();

	[Fact]
	public void BindingChangeUsesPrecomputedXDataType()
	{
		const string xamlV1 =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:ViewModel">
	<Label Text="{Binding Other}" />
</ContentPage>
""";
		const string xamlV2 =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:ViewModel">
	<Label Text="{Binding Name}" />
</ContentPage>
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(Code, cancellationToken: TestContext.Current.CancellationToken));
		var path = Path.Combine(Environment.CurrentDirectory, "Test.xaml");
		var oldFile = new AdditionalXamlFile(
			path,
			xamlV1,
			RelativePath: "Test.xaml",
			ManifestResourceName: $"{compilation.AssemblyName}.Test.xaml",
			EnableIncrementalHotReload: true);
		var newFile = oldFile with { Content = xamlV2, Text = ToAdditionalText(path, xamlV2) };
		var (_, result) = RunGeneratorWithChanges<XamlGenerator>(
			compilation,
			(driver, currentCompilation) =>
				(driver.ReplaceAdditionalText(oldFile.Text, newFile.Text), currentCompilation),
			oldFile);
		var updateComponent = result.Results.Single()
			.GeneratedSources.Single(source => source.HintName.EndsWith(".uc.xsg.cs", StringComparison.Ordinal))
			.SourceText.ToString();

		Assert.True(
			updateComponent.Contains("TypedBinding<global::Test.ViewModel, string>", StringComparison.Ordinal),
			updateComponent);
		Assert.DoesNotContain("new global::Microsoft.Maui.Controls.Binding(", updateComponent, StringComparison.Ordinal);
	}
}
