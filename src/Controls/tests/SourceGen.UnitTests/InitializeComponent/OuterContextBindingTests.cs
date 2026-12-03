using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Input;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;
using Microsoft.Maui.Dispatching;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

[Collection("XamlHotReloadTests")]
public class OuterContextBindingTests : SourceGenXamlInitializeComponentTestBase, IDisposable
{
	public OuterContextBindingTests() => DispatcherProvider.SetCurrent(new StubDispatcherProvider());

	public void Dispose() => DispatcherProvider.SetCurrent(null);

	sealed class StubDispatcherProvider : IDispatcherProvider
	{
		public IDispatcher GetForCurrentThread() => new StubDispatcher();
	}

	sealed class StubDispatcher : IDispatcher
	{
		public bool IsDispatchRequired => false;
		public bool Dispatch(Action action) { action(); return true; }
		public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);
		public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
	}

	const string Code = """
#nullable enable
using System;
using System.ComponentModel;
using System.Collections.ObjectModel;
using System.Windows.Input;
using Microsoft.Maui.Controls;
namespace Test;
public partial class TestPage : ContentPage
{
	public TestPage() => InitializeComponent();
}
public class Model : INotifyPropertyChanged
{
	ICommand? deleteCommand;
	public ICommand? DeleteCommand
	{
		get => deleteCommand;
		set { deleteCommand = value; PropertyChanged?.Invoke(this, new(nameof(DeleteCommand))); }
	}
	public ObservableCollection<Model> Items { get; } = new();
	public event PropertyChangedEventHandler? PropertyChanged;
}
""";

	const string Body = """
<CollectionView ItemsSource="{Binding Items}" IsGrouped="False">
  <CollectionView.ItemTemplate>
    <DataTemplate x:DataType="local:Model">
      <Button Command="{outer.DeleteCommand}" CommandParameter="{Binding .}" />
    </DataTemplate>
  </CollectionView.ItemTemplate>
</CollectionView>
""";

	static string Page(string body, string dataType = "local:Model") => $$"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage" x:DataType="{{dataType}}">
  {{body}}
</ContentPage>
""";

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UsesCompiledDeclarationSiteSourceWithoutAncestorLookup(bool hotReload)
	{
		var (_, generated) = Generate(Page(Body), hotReload: hotReload);
		Assert.Contains("TypedBinding<global::Microsoft.Maui.Controls.CollectionView, global::System.Windows.Input.ICommand?>", generated, StringComparison.Ordinal);
		Assert.Contains("as global::Test.Model", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("RelativeBindingSource", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("FindByName", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void RecycledRowsTrackItemAndLiveOuterContextIndependently()
	{
		var page = CreatePage(Page(Body));
		var collection = Assert.IsType<CollectionView>(page.Content);
		var modelType = page.GetType().Assembly.GetType("Test.Model")!;
		object Model() => Activator.CreateInstance(modelType)!;
		void SetCommand(object model, ICommand? command) => modelType.GetProperty("DeleteCommand")!.SetValue(model, command);

		var outer = Model();
		var firstItem = Model();
		var secondItem = Model();
		object? executed = null;
		var command = new Command<object>(item => executed = item);
		SetCommand(outer, command);
		page.BindingContext = outer;

		// No visual parent is assigned: this must not depend on attaching the row.
		var first = Assert.IsType<Button>(collection.ItemTemplate.CreateContent());
		var second = Assert.IsType<Button>(collection.ItemTemplate.CreateContent());
		first.BindingContext = firstItem;
		second.BindingContext = secondItem;
		Assert.Same(command, first.Command);
		Assert.Same(command, second.Command);
		Assert.Same(firstItem, first.CommandParameter);
		Assert.Same(secondItem, second.CommandParameter);
		first.Command.Execute(first.CommandParameter);
		Assert.Same(firstItem, executed);

		first.BindingContext = secondItem;
		Assert.Same(secondItem, first.CommandParameter);
		Assert.Same(command, first.Command);

		var replacementCommand = new Command(() => { });
		SetCommand(outer, replacementCommand);
		Assert.Same(replacementCommand, first.Command);
		Assert.Same(replacementCommand, second.Command);

		var replacementModel = Model();
		SetCommand(replacementModel, command);
		page.BindingContext = replacementModel;
		Assert.Same(command, first.Command);
		SetCommand(outer, replacementCommand);
		Assert.Same(command, first.Command);
		page.BindingContext = null;
		Assert.Null(first.Command);
		Assert.Same(secondItem, first.CommandParameter);
		page.BindingContext = replacementModel;
		Assert.Same(command, first.Command);
	}

	[Fact]
	public void NestedTemplateCapturesNearestDeclarationOwner()
	{
		var page = CreatePage(Page(Body.Replace(
			"""<Button Command="{outer.DeleteCommand}" CommandParameter="{Binding .}" />""",
			Body, StringComparison.Ordinal)));
		var outerCollection = Assert.IsType<CollectionView>(page.Content);
		var innerCollection = Assert.IsType<CollectionView>(outerCollection.ItemTemplate.CreateContent());
		var model = Activator.CreateInstance(page.GetType().Assembly.GetType("Test.Model")!)!;
		var command = new Command(() => { });
		model.GetType().GetProperty("DeleteCommand")!.SetValue(model, command);
		innerCollection.BindingContext = model;
		var button = Assert.IsType<Button>(innerCollection.ItemTemplate.CreateContent());
		Assert.Same(command, button.Command);
	}

	[Fact]
	public void PreviewOptInIsRequired()
	{
		var (result, _) = Generate(Page(Body), preview: false, expectErrors: true);
		Assert.Contains(result.Diagnostics, d => d.GetMessage().Contains("requires EnablePreviewFeatures=true", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("""<Button Command="{outer.DeleteCommand}" />""", "local:Model")]
	[InlineData(Body, "{x:Null}")]
	[InlineData("""
<ContentPage.Resources>
  <DataTemplate x:Key="Row"><Button Command="{outer.DeleteCommand}" /></DataTemplate>
</ContentPage.Resources>
""", "local:Model")]
	public void UnsupportedScopesProduceDiagnostic(string body, string dataType)
	{
		var (result, _) = Generate(Page(body, dataType), expectErrors: true);
		Assert.Contains(result.Diagnostics, d => d.GetMessage().Contains("'outer' requires an inline", StringComparison.Ordinal));
	}

	[Fact]
	public void MissingOuterMemberProducesDiagnostic()
	{
		var (result, _) = Generate(Page(Body.Replace("outer.DeleteCommand", "outer.Missing", StringComparison.Ordinal)), expectErrors: true);
		Assert.Contains(result.Diagnostics, d => d.GetMessage().Contains("Missing", StringComparison.Ordinal));
	}

	[Fact]
	public void ExistingNamedElementTakesPrecedenceWithoutPreviewOptIn()
	{
		var (_, generated) = Generate(Page("""
<Button x:Name="outer" Text="row" CommandParameter="{outer.Text}" />
"""), preview: false);
		Assert.Contains("TypedBinding<global::Microsoft.Maui.Controls.Button, string>", generated, StringComparison.Ordinal);
	}

	static (Microsoft.CodeAnalysis.GeneratorDriverRunResult Result, string Generated) Generate(
		string xaml, bool preview = true, bool hotReload = false, bool expectErrors = false)
	{
		var compilation = SourceGeneratorDriver.CreateMauiCompilation($"OuterContext_{Guid.NewGuid():N}")
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(Code, cancellationToken: TestContext.Current.CancellationToken));
		var file = new AdditionalXamlFile(Path.Combine(Environment.CurrentDirectory, "Test.xaml"), xaml,
			EnablePreviewFeatures: preview, EnableIncrementalHotReload: hotReload);
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, file, assertNoCompilationErrors: !expectErrors);
		if (!expectErrors)
			Assert.Empty(result.Diagnostics);
		return (result, string.Join(Environment.NewLine, result.GeneratedTrees.Select(t => t.ToString())));
	}

	static ContentPage CreatePage(string xaml)
	{
		var compilation = SourceGeneratorDriver.CreateMauiCompilation($"OuterContextRuntime_{Guid.NewGuid():N}")
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(Code, cancellationToken: TestContext.Current.CancellationToken));
		var file = new AdditionalXamlFile(Path.Combine(Environment.CurrentDirectory, "Test.xaml"), xaml, EnablePreviewFeatures: true);
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, file);
		Assert.Empty(result.Diagnostics);
		using var stream = new MemoryStream();
		var emitted = compilation.AddSyntaxTrees(result.GeneratedTrees).Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
		var assembly = Assembly.Load(stream.ToArray());
		return Assert.IsAssignableFrom<ContentPage>(Activator.CreateInstance(assembly.GetType("Test.TestPage")!));
	}
}
