using System;
using System.IO;
using System.Reflection;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;
using Microsoft.Maui.Dispatching;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

[Collection("XamlHotReloadTests")]
public class NamedElementBindingTests : SourceGenXamlInitializeComponentTestBase, IDisposable
{
	public NamedElementBindingTests() => DispatcherProvider.SetCurrent(new StubDispatcherProvider());

	public void Dispose() => DispatcherProvider.SetCurrent(null);

	sealed class StubDispatcher : IDispatcher
	{
		public bool IsDispatchRequired => false;
		public bool Dispatch(Action action) { action(); return true; }
		public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);
		public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
	}

	sealed class StubDispatcherProvider : IDispatcherProvider
	{
		public IDispatcher GetForCurrentThread() => new StubDispatcher();
	}

	const string Code = """
using System;
using Microsoft.Maui.Controls;
using System.ComponentModel;
namespace Test;
public partial class TestPage : ContentPage
{
	public TestPage() => InitializeComponent();
}
public class ViewModel : INotifyPropertyChanged
{
	int count;
	public int Count
	{
		get => count;
		set { count = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count))); }
	}
	public event PropertyChangedEventHandler? PropertyChanged;
}
public class ModelExtension : Microsoft.Maui.Controls.Xaml.IMarkupExtension<ViewModel>
{
	public ViewModel ProvideValue(IServiceProvider services) => new() { Count = 7 };
	object Microsoft.Maui.Controls.Xaml.IMarkupExtension.ProvideValue(IServiceProvider services)
		=> throw new NotSupportedException("The generic interface must be used.");
}
""";

	[Theory]
	[InlineData("{Other.Text}", false)]
	[InlineData("{Other.Text}", true)]
	[InlineData("{Root.BindingContext.Count}", false)]
	[InlineData("{Root.BindingContext.Count}", true)]
	public void NullDataTypeForcesStringBasedNamedElementBinding(string expression, bool onTarget)
	{
		var pageDataType = onTarget ? "local:ViewModel" : "{x:Null}";
		var targetDataType = onTarget ? "x:DataType=\"{x:Null}\"" : "";
		var (_, generated) = RunGenerator($$"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage" x:Name="Root" x:DataType="{{pageDataType}}">
  <VerticalStackLayout>
    <Label x:Name="Other" />
    <Entry {{targetDataType}} Text="{{expression}}" />
  </VerticalStackLayout>
</ContentPage>
""", Code);
		Assert.NotNull(generated);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("x:DataType=\"{x:Null}\"")]
	public void NamedElementBindingTracksChangesAndWritesBack(string dataType)
	{
		var page = CreatePage($$"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             x:Class="Test.TestPage" {{dataType}}>
  <VerticalStackLayout>
    <Label x:Name="Other" Text="initial" />
    <Entry Text="{Other.Text}" />
  </VerticalStackLayout>
</ContentPage>
""");
		var layout = Assert.IsType<VerticalStackLayout>(page.Content);
		var source = Assert.IsType<Label>(layout.Children[0]);
		var target = Assert.IsType<Entry>(layout.Children[1]);
		Assert.Equal("initial", target.Text);
		source.Text = "updated";
		Assert.Equal("updated", target.Text);
		target.Text = "edited";
		Assert.Equal("edited", source.Text);
	}

	[Fact]
	public void TemplateLocalNameUsesCurrentNamescope()
	{
		var page = CreatePage("""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             x:Class="Test.TestPage">
  <VerticalStackLayout>
    <Label x:Name="Other" Text="outer" />
    <CollectionView>
      <CollectionView.ItemTemplate>
        <DataTemplate>
          <VerticalStackLayout>
            <Label x:Name="Other" Text="inner" />
            <Entry Text="{Other.Text}" />
          </VerticalStackLayout>
        </DataTemplate>
      </CollectionView.ItemTemplate>
    </CollectionView>
  </VerticalStackLayout>
</ContentPage>
""");
		var layout = Assert.IsType<VerticalStackLayout>(page.Content);
		var collection = Assert.IsType<CollectionView>(layout.Children[1]);
		var template = Assert.IsType<VerticalStackLayout>(collection.ItemTemplate.CreateContent());
		var source = Assert.IsType<Label>(template.Children[0]);
		var target = Assert.IsType<Entry>(template.Children[1]);
		Assert.Equal("inner", target.Text);
		target.Text = "changed";
		Assert.Equal("changed", source.Text);
		Assert.Equal("outer", Assert.IsType<Label>(layout.Children[0]).Text);
	}

	[Fact]
	public void SelfBindingInStyleUsesTheStyledElement()
	{
		var page = CreatePage("""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             x:Class="Test.TestPage">
  <Button>
    <Button.Style>
      <Style TargetType="Button">
        <Setter Property="CommandParameter" Value="{Binding Source={RelativeSource Self}}" />
      </Style>
    </Button.Style>
  </Button>
</ContentPage>
""");
		var button = Assert.IsType<Button>(page.Content);
		Assert.Same(button, button.CommandParameter);
	}

	[Theory]
	[InlineData("local:ViewModel")]
	[InlineData("{x:Null}")]
	public void BindingContextValueTypeTracksContextAndPropertyChanges(string dataType)
	{
		var page = CreatePage($$"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage" x:Name="Root" x:DataType="{{dataType}}">
  <Entry Text="{Root.BindingContext.Count}" />
</ContentPage>
""");
		var viewModelType = page.GetType().Assembly.GetType("Test.ViewModel")!;
		var count = viewModelType.GetProperty("Count")!;
		var first = Activator.CreateInstance(viewModelType)!;
		count.SetValue(first, 3);
		page.BindingContext = first;
		var entry = Assert.IsType<Entry>(page.Content);
		Assert.Equal("3", entry.Text);
		count.SetValue(first, 5);
		Assert.Equal("5", entry.Text);
		var second = Activator.CreateInstance(viewModelType)!;
		count.SetValue(second, 9);
		page.BindingContext = second;
		Assert.Equal("9", entry.Text);
		entry.Text = "11";
		Assert.Equal(11, count.GetValue(second));
	}

	[Fact]
	public void SameFileResourceBindingContextTracksChanges()
	{
		var page = CreatePage("""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage">
  <ContentPage.Resources>
    <local:ViewModel x:Key="Model" />
  </ContentPage.Resources>
  <VerticalStackLayout BindingContext="{StaticResource Model}">
    <Label Text="{Binding Count}" />
  </VerticalStackLayout>
</ContentPage>
""");
		var model = page.Resources["Model"];
		var label = Assert.IsType<Label>(Assert.IsType<VerticalStackLayout>(page.Content).Children[0]);
		Assert.Equal("0", label.Text);
		model.GetType().GetProperty("Count")!.SetValue(model, 12);
		Assert.Equal("12", label.Text);
	}

	[Fact]
	public void SameFileResourceBindingSourceTracksChanges()
	{
		var page = CreatePage("""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage">
  <ContentPage.Resources>
    <local:ViewModel x:Key="Model" />
  </ContentPage.Resources>
  <Label Text="{Binding Count, Source={StaticResource Model}}" />
</ContentPage>
""");
		var model = page.Resources["Model"];
		var label = Assert.IsType<Label>(page.Content);
		Assert.Equal("0", label.Text);
		model.GetType().GetProperty("Count")!.SetValue(model, 12);
		Assert.Equal("12", label.Text);
	}

	[Fact]
	public void ReferencedElementBindingContextTracksChanges()
	{
		var page = CreatePage("""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             x:Class="Test.TestPage">
  <VerticalStackLayout>
    <Label x:Name="Source" Text="first" />
    <VerticalStackLayout BindingContext="{x:Reference Source}">
      <Label Text="{Binding Text}" />
    </VerticalStackLayout>
  </VerticalStackLayout>
</ContentPage>
""");
		var layout = Assert.IsType<VerticalStackLayout>(page.Content);
		var source = Assert.IsType<Label>(layout.Children[0]);
		var label = Assert.IsType<Label>(Assert.IsType<VerticalStackLayout>(layout.Children[1]).Children[0]);
		Assert.Equal("first", label.Text);
		source.Text = "second";
		Assert.Equal("second", label.Text);
	}

	[Theory]
	[InlineData("{local:Model}")]
	[InlineData("{StaticResource Model}")]
	public void TypedMarkupBindingUsesGenericInterfaceResultAndTracksChanges(string source)
	{
		var xaml = $$"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage">
  <ContentPage.Resources>
    <local:ModelExtension x:Key="Model" />
  </ContentPage.Resources>
  <VerticalStackLayout BindingContext="{{source}}">
    <Label Text="{Binding Count}" />
  </VerticalStackLayout>
</ContentPage>
""";
		var (_, generated) = RunGenerator(xaml, Code);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Test.ViewModel, string?>", generated, StringComparison.Ordinal);
		Assert.Contains("getter: source => ((source.Count).ToString(), true)", generated, StringComparison.Ordinal);

		var page = CreatePage(xaml);
		var layout = Assert.IsType<VerticalStackLayout>(page.Content);
		var label = Assert.IsType<Label>(layout.Children[0]);
		Assert.Equal("7", label.Text);
		layout.BindingContext.GetType().GetProperty("Count")!.SetValue(layout.BindingContext, 12);
		Assert.Equal("12", label.Text);
	}

	static ContentPage CreatePage(string xaml)
	{
		var compilation = SourceGeneratorDriver.CreateMauiCompilation($"NamedElement_{Guid.NewGuid():N}")
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(Code, cancellationToken: TestContext.Current.CancellationToken));
		var file = new AdditionalXamlFile(Path.Combine(Environment.CurrentDirectory, "Test.xaml"), xaml);
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, file);
		Assert.Empty(result.Diagnostics);
		using var stream = new MemoryStream();
		var emitted = compilation.AddSyntaxTrees(result.GeneratedTrees).Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
		var assembly = Assembly.Load(stream.ToArray());
		return Assert.IsAssignableFrom<ContentPage>(Activator.CreateInstance(assembly.GetType("Test.TestPage")!));
	}
}
