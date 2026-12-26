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
using System.Globalization;
using System.Windows.Input;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;
namespace Test;
public partial class TestPage : ContentPage
{
	public TestPage() => InitializeComponent();
}
public class Model : INotifyPropertyChanged
{
	ICommand? deleteCommand;
	string? name;
	Model? child;
	public ICommand? DeleteCommand
	{
		get => deleteCommand;
		set { deleteCommand = value; PropertyChanged?.Invoke(this, new(nameof(DeleteCommand))); }
	}
	public string? Name
	{
		get => name;
		set { name = value; PropertyChanged?.Invoke(this, new(nameof(Name))); }
	}
	public Model? Child
	{
		get => child;
		set { child = value; PropertyChanged?.Invoke(this, new(nameof(Child))); }
	}
	public ObservableCollection<Model> Items { get; } = new();
	public ObservableCollection<Group> Groups { get; } = new();
	public string ParentContext => "item context";
	public object? RecordedValue { get; private set; }
	public string ReadName() => Name ?? string.Empty;
	public string FormatName(string? value) => $"[{value}]";
	public string FormatCount(int value) => value.ToString();
	public string? Identity(string? value) => value;
	public void SetName(string? value) => Name = value;
	public System.Threading.Tasks.Task<string?> NameTask => System.Threading.Tasks.Task.FromResult(Name);
	public bool SetterTokenCanBeCanceled { get; private set; }
	public System.Threading.CancellationToken SetterToken { get; private set; }
	public System.Threading.Tasks.Task? PendingWrite { get; set; }
	public System.Threading.Tasks.Task Save(string? value, System.Threading.CancellationToken token)
	{
		SetterTokenCanBeCanceled = token.CanBeCanceled;
		SetterToken = token;
		if (PendingWrite is not null)
			return PendingWrite;
		Name = value;
		return System.Threading.Tasks.Task.CompletedTask;
	}
	public async System.Threading.Tasks.Task<string?> SaveResult(string? value, System.Threading.CancellationToken token)
	{
		SetterTokenCanBeCanceled = token.CanBeCanceled;
		SetterToken = token;
		if (PendingWrite is not null)
		{
			await PendingWrite;
			return value;
		}
		Name = value;
		return value;
	}
	public void RecordValue(object? value) => RecordedValue = value;
	public System.Threading.Tasks.Task RecordModel(Model value, System.Threading.CancellationToken token)
	{
		SetterTokenCanBeCanceled = token.CanBeCanceled;
		SetterToken = token;
		RecordedValue = value;
		return System.Threading.Tasks.Task.CompletedTask;
	}
	public event PropertyChangedEventHandler? PropertyChanged;
}
public class Group : INotifyPropertyChanged
{
	ICommand? groupCommand;
	public ICommand? GroupCommand
	{
		get => groupCommand;
		set { groupCommand = value; PropertyChanged?.Invoke(this, new(nameof(GroupCommand))); }
	}
	public ObservableCollection<Item> Items { get; } = new();
	public event PropertyChangedEventHandler? PropertyChanged;
}
public class Item { }
public class PrefixConverter : IValueConverter
{
	public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => $"{parameter}:{value}";
	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value;
}
public class TemplateHost : ContentView
{
	public DataTemplate? Template { get; set; }
}
public class ParentContextExtension : IMarkupExtension
{
	public object ProvideValue(IServiceProvider serviceProvider) => "custom extension";
}
public static class Paths { public static string Command => "DeleteCommand"; }
""";

	const string Body = """
<CollectionView ItemsSource="{Binding Items}" IsGrouped="False">
  <CollectionView.ItemTemplate>
    <DataTemplate x:DataType="local:Model">
      <Button Command="{Binding DeleteCommand, Source={ParentContext}}" CommandParameter="{Binding .}" />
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
		SetCommand(replacementModel, replacementCommand);
		Assert.Same(replacementCommand, first.Command);
		SetCommand(replacementModel, command);
		page.BindingContext = null;
		Assert.Null(first.Command);
		Assert.Same(secondItem, first.CommandParameter);
		page.BindingContext = replacementModel;
		Assert.Same(command, first.Command);
	}

	[Fact]
	public void OwnerContextOverrideIsUsedInsteadOfPageContext()
	{
		var xaml = Page(Body.Replace(
			"""<CollectionView ItemsSource="{Binding Items}" IsGrouped="False">""",
			"""<CollectionView BindingContext="{Binding Child}" ItemsSource="{Binding Items}" IsGrouped="False">""",
			StringComparison.Ordinal));
		var page = CreatePage(xaml);
		var modelType = page.GetType().Assembly.GetType("Test.Model")!;
		var outer = Activator.CreateInstance(modelType)!;
		var child = Activator.CreateInstance(modelType)!;
		var pageCommand = new Command(() => { });
		var childCommand = new Command(() => { });
		modelType.GetProperty("DeleteCommand")!.SetValue(outer, pageCommand);
		modelType.GetProperty("DeleteCommand")!.SetValue(child, childCommand);
		modelType.GetProperty("Child")!.SetValue(outer, child);
		page.BindingContext = outer;
		var button = Assert.IsType<Button>(((CollectionView)page.Content).ItemTemplate.CreateContent());
		Assert.Same(childCommand, button.Command);

		var replacement = Activator.CreateInstance(modelType)!;
		var replacementCommand = new Command(() => { });
		modelType.GetProperty("DeleteCommand")!.SetValue(replacement, replacementCommand);
		modelType.GetProperty("Child")!.SetValue(outer, replacement);
		Assert.Same(replacementCommand, button.Command);
	}

	[Fact]
	public void NestedTemplateCapturesNearestDeclarationOwner()
	{
		var page = CreatePage(Page("""
<CollectionView ItemsSource="{Binding Groups}" IsGrouped="False">
  <CollectionView.ItemTemplate>
    <DataTemplate x:DataType="local:Group">
      <CollectionView ItemsSource="{Binding Items}" IsGrouped="False">
        <CollectionView.ItemTemplate>
          <DataTemplate x:DataType="local:Item">
            <Button Command="{Binding GroupCommand, Source={ParentContext}}" CommandParameter="{Binding .}" />
          </DataTemplate>
        </CollectionView.ItemTemplate>
      </CollectionView>
    </DataTemplate>
  </CollectionView.ItemTemplate>
</CollectionView>
"""));
		var outerCollection = Assert.IsType<CollectionView>(page.Content);
		var model = Activator.CreateInstance(page.GetType().Assembly.GetType("Test.Model")!)!;
		var outerCommand = new Command(() => { });
		model.GetType().GetProperty("DeleteCommand")!.SetValue(model, outerCommand);
		page.BindingContext = model;
		var innerCollection = Assert.IsType<CollectionView>(outerCollection.ItemTemplate.CreateContent());
		var groupType = page.GetType().Assembly.GetType("Test.Group")!;
		var group = Activator.CreateInstance(groupType)!;
		var innerCommand = new Command(() => { });
		groupType.GetProperty("GroupCommand")!.SetValue(group, innerCommand);
		innerCollection.BindingContext = group;
		var button = Assert.IsType<Button>(innerCollection.ItemTemplate.CreateContent());
		var item = Activator.CreateInstance(page.GetType().Assembly.GetType("Test.Item")!)!;
		button.BindingContext = item;
		Assert.Same(innerCommand, button.Command);
		Assert.Same(item, button.CommandParameter);

		var replacement = Activator.CreateInstance(groupType)!;
		var replacementCommand = new Command(() => { });
		groupType.GetProperty("GroupCommand")!.SetValue(replacement, replacementCommand);
		innerCollection.BindingContext = replacement;
		Assert.Same(replacementCommand, button.Command);
		Assert.Same(item, button.CommandParameter);
	}

	[Fact]
	public void BindingOptionsArePreserved()
	{
		var page = CreatePage(Page("""
<ContentPage.Resources>
  <local:PrefixConverter x:Key="prefix" />
</ContentPage.Resources>
<CollectionView ItemsSource="{Binding Items}" IsGrouped="False">
  <CollectionView.ItemTemplate>
    <DataTemplate x:DataType="local:Model">
      <VerticalStackLayout>
        <Entry Text="{Binding Name, Source={ParentContext}, Mode=TwoWay, UpdateSourceEventName=Completed}" />
        <Label Text="{Binding Name, Source={ParentContext}, Converter={StaticResource prefix}, ConverterParameter=outer}" />
        <Label Text="{Binding Name, Source={ParentContext}, TargetNullValue='no name', FallbackValue=missing}" />
      </VerticalStackLayout>
    </DataTemplate>
  </CollectionView.ItemTemplate>
</CollectionView>
"""));
		var model = Activator.CreateInstance(page.GetType().Assembly.GetType("Test.Model")!)!;
		var name = model.GetType().GetProperty("Name")!;
		name.SetValue(model, "initial");
		page.BindingContext = model;
		var row = Assert.IsType<VerticalStackLayout>(((CollectionView)page.Content).ItemTemplate.CreateContent());
		row.BindingContext = Activator.CreateInstance(model.GetType());
		var entry = Assert.IsType<Entry>(row.Children[0]);
		var label = Assert.IsType<Label>(row.Children[1]);
		var nullableLabel = Assert.IsType<Label>(row.Children[2]);
		Assert.Equal("initial", entry.Text);
		Assert.Equal("outer:initial", label.Text);
		Assert.Equal("initial", nullableLabel.Text);

		entry.Text = "changed";
		Assert.Equal("changed", name.GetValue(model));
		Assert.Equal("outer:changed", label.Text);
		name.SetValue(model, null);
		Assert.Equal("no name", nullableLabel.Text);

		var reference = new Label();
		reference.SetBinding(Label.TextProperty, new Binding("BindingContext.Name", source: page.Content)
		{
			TargetNullValue = "no name",
			FallbackValue = "missing",
		});
		page.BindingContext = null;
		Assert.Equal("missing", reference.Text);
		Assert.Equal(reference.Text, nullableLabel.Text);
	}

	[Fact]
	public void BindingLocalDataTypeOverridesTheDeclarationOwnersType()
	{
		var xaml = Page("""
<CollectionView>
  <CollectionView.ItemTemplate>
    <DataTemplate x:DataType="local:Item">
      <Label Text="{Binding Name, Source={ParentContext}, x:DataType=local:Model}" />
    </DataTemplate>
  </CollectionView.ItemTemplate>
</CollectionView>
""", "x:Object");
		var (_, generated) = Generate(xaml);
		Assert.Contains("TypedBinding<global::Microsoft.Maui.Controls.CollectionView,", generated, StringComparison.Ordinal);
		Assert.Contains("is not global::Test.Model", generated, StringComparison.Ordinal);

		var page = CreatePage(xaml);
		var assembly = page.GetType().Assembly;
		var outer = Activator.CreateInstance(assembly.GetType("Test.Model")!)!;
		outer.GetType().GetProperty("Name")!.SetValue(outer, "outer");
		page.BindingContext = outer;
		var row = Assert.IsType<Label>(((CollectionView)page.Content).ItemTemplate.CreateContent());
		row.BindingContext = Activator.CreateInstance(assembly.GetType("Test.Item")!);
		Assert.Equal("outer", row.Text);
	}

	[Theory]
	[InlineData("Name", "Save")]
	[InlineData("await NameTask", "Save")]
	[InlineData("await NameTask", "SaveResult")]
	public void ParentContextProjectsAsyncGetterAndCancellationAwareBindBack(string path, string bindBack)
	{
		var page = CreatePage(Page($$"""
<CollectionView>
  <CollectionView.ItemTemplate>
    <DataTemplate x:DataType="local:Item">
      <Entry Text="{Binding Path={{path}}, Source={ParentContext}, BindBack={{bindBack}}, Mode=TwoWay, FallbackValue=missing}" />
    </DataTemplate>
  </CollectionView.ItemTemplate>
</CollectionView>
"""));
		var modelType = page.GetType().Assembly.GetType("Test.Model")!;
		var first = Activator.CreateInstance(modelType)!;
		var second = Activator.CreateInstance(modelType)!;
		var name = modelType.GetProperty("Name")!;
		name.SetValue(first, "first");
		name.SetValue(second, "second");
		var collection = Assert.IsType<CollectionView>(page.Content);
		page.BindingContext = first;
		var entry = Assert.IsType<Entry>(collection.ItemTemplate.CreateContent());
		Assert.Equal("first", entry.Text);
		var completion = new System.Threading.Tasks.TaskCompletionSource();
		modelType.GetProperty("PendingWrite")!.SetValue(first, completion.Task);
		entry.Text = "pending";
		Assert.Equal("pending", entry.Text);
		var pendingToken = Assert.IsType<System.Threading.CancellationToken>(modelType.GetProperty("SetterToken")!.GetValue(first));
		Assert.True(pendingToken.CanBeCanceled);
		name.SetValue(first, "refresh");
		Assert.False(pendingToken.IsCancellationRequested);
		page.BindingContext = null;
		Assert.True(pendingToken.IsCancellationRequested);
		completion.SetResult();
		Assert.Equal("missing", entry.Text);
		page.BindingContext = second;
		Assert.Equal("second", entry.Text);
		entry.Text = "edited";
		Assert.Equal("edited", name.GetValue(second));
		Assert.Equal("refresh", name.GetValue(first));
		Assert.True(Assert.IsType<bool>(modelType.GetProperty("SetterTokenCanBeCanceled")!.GetValue(second)));
	}

	[Fact]
	public void UpdateSourceEventNameIsPreservedByParentContextBinding()
	{
		var (_, generated) = Generate(Page(Body.Replace(
			"Source={ParentContext}}", "Source={ParentContext}, UpdateSourceEventName=Completed}", StringComparison.Ordinal)));
		Assert.Contains("UpdateSourceEventName = extension.UpdateSourceEventName", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void MissingIntermediateParentPathUsesFallbackAndRecovers()
	{
		var xaml = Page(Body.Replace(
			"""<Button Command="{Binding DeleteCommand, Source={ParentContext}}" CommandParameter="{Binding .}" />""",
			"""<Label Text="{Binding Child.Name, Source={ParentContext}, FallbackValue=missing, TargetNullValue='no name'}" />""",
			StringComparison.Ordinal));
		var page = CreatePage(xaml);
		var modelType = page.GetType().Assembly.GetType("Test.Model")!;
		var outer = Activator.CreateInstance(modelType)!;
		page.BindingContext = outer;
		var label = Assert.IsType<Label>(((CollectionView)page.Content).ItemTemplate.CreateContent());
		Assert.Equal("missing", label.Text);

		var child = Activator.CreateInstance(modelType)!;
		modelType.GetProperty("Child")!.SetValue(outer, child);
		Assert.Equal("no name", label.Text);
		modelType.GetProperty("Name")!.SetValue(child, "child");
		Assert.Equal("child", label.Text);
		modelType.GetProperty("Child")!.SetValue(outer, null);
		Assert.Equal("missing", label.Text);
	}

	[Fact]
	public void ParentIndexerUsesFallbackAndTracksCollectionChanges()
	{
		var xaml = Page(Body.Replace(
			"""<Button Command="{Binding DeleteCommand, Source={ParentContext}}" CommandParameter="{Binding .}" />""",
			"""<Label Text="{Binding Items[0].Name, Source={ParentContext}, FallbackValue=missing, TargetNullValue='no name'}" />""",
			StringComparison.Ordinal));
		var page = CreatePage(xaml);
		var modelType = page.GetType().Assembly.GetType("Test.Model")!;
		var outer = Activator.CreateInstance(modelType)!;
		page.BindingContext = outer;
		var label = Assert.IsType<Label>(((CollectionView)page.Content).ItemTemplate.CreateContent());
		Assert.Equal("missing", label.Text);

		var items = Assert.IsAssignableFrom<System.Collections.IList>(modelType.GetProperty("Items")!.GetValue(outer));
		var item = Activator.CreateInstance(modelType)!;
		items.Add(item);
		Assert.Equal("no name", label.Text);
		modelType.GetProperty("Name")!.SetValue(item, "first");
		Assert.Equal("first", label.Text);
		items.Clear();
		Assert.Equal("missing", label.Text);
	}

	[Theory]
	[InlineData("{Binding Source={ParentContext}}")]
	[InlineData("{Binding ., Source={ParentContext}}")]
	public void BindingWithoutPathTracksTheWholeParentContext(string binding)
	{
		var xaml = Page(Body.Replace("{Binding .}", binding, StringComparison.Ordinal));
		var page = CreatePage(xaml);
		var modelType = page.GetType().Assembly.GetType("Test.Model")!;
		var outer = Activator.CreateInstance(modelType)!;
		page.BindingContext = outer;
		var button = Assert.IsType<Button>(((CollectionView)page.Content).ItemTemplate.CreateContent());
		button.BindingContext = Activator.CreateInstance(modelType);
		Assert.Same(outer, button.CommandParameter);

		var replacement = Activator.CreateInstance(modelType)!;
		page.BindingContext = replacement;
		Assert.Same(replacement, button.CommandParameter);
	}

	[Fact]
	public void TwoWaySelfBindingDoesNotReplaceParentContext()
	{
		var xaml = Page(Body.Replace("{Binding .}", "{Binding ., Source={ParentContext}, Mode=TwoWay}", StringComparison.Ordinal));
		var page = CreatePage(xaml);
		var modelType = page.GetType().Assembly.GetType("Test.Model")!;
		var outer = Activator.CreateInstance(modelType)!;
		page.BindingContext = outer;
		var collection = Assert.IsType<CollectionView>(page.Content);
		var button = Assert.IsType<Button>(collection.ItemTemplate.CreateContent());
		button.CommandParameter = Activator.CreateInstance(modelType);
		Assert.Same(outer, collection.BindingContext);
	}

	[Fact]
	public void OneTimeParentBindingDoesNotTrackLaterChanges()
	{
		var xaml = Page(Body.Replace("Source={ParentContext}}", "Source={ParentContext}, Mode=OneTime}", StringComparison.Ordinal));
		var page = CreatePage(xaml);
		var modelType = page.GetType().Assembly.GetType("Test.Model")!;
		var outer = Activator.CreateInstance(modelType)!;
		var initial = new Command(() => { });
		var replacement = new Command(() => { });
		modelType.GetProperty("DeleteCommand")!.SetValue(outer, initial);
		page.BindingContext = outer;
		var button = Assert.IsType<Button>(((CollectionView)page.Content).ItemTemplate.CreateContent());
		Assert.Same(initial, button.Command);
		modelType.GetProperty("DeleteCommand")!.SetValue(outer, replacement);
		Assert.Same(initial, button.Command);
	}

	[Fact]
	public void ItemTypeCanBeInferredSeparatelyFromParentContext()
	{
		var xaml = Page(Body.Replace("""<DataTemplate x:DataType="local:Model">""", "<DataTemplate>", StringComparison.Ordinal));
		var (_, generated) = Generate(xaml);
		Assert.Contains("TypedBinding<global::Microsoft.Maui.Controls.CollectionView, global::System.Windows.Input.ICommand?>", generated, StringComparison.Ordinal);
		Assert.Contains("OneWayBindingSlim<global::Test.Model, object?>", generated, StringComparison.Ordinal);

		var page = CreatePage(xaml);
		var modelType = page.GetType().Assembly.GetType("Test.Model")!;
		var outer = Activator.CreateInstance(modelType)!;
		var item = Activator.CreateInstance(modelType)!;
		var command = new Command(() => { });
		modelType.GetProperty("DeleteCommand")!.SetValue(outer, command);
		page.BindingContext = outer;
		var button = Assert.IsType<Button>(((CollectionView)page.Content).ItemTemplate.CreateContent());
		button.BindingContext = item;
		Assert.Same(command, button.Command);
		Assert.Same(item, button.CommandParameter);
	}

	[Fact]
	public void SupportsOtherInlineDataTemplateProperties()
	{
		var page = CreatePage(Page("""
<local:TemplateHost>
  <local:TemplateHost.Template>
    <DataTemplate x:DataType="local:Item">
      <Button Command="{Binding DeleteCommand, Source={ParentContext}}" />
    </DataTemplate>
  </local:TemplateHost.Template>
</local:TemplateHost>
"""));
		var host = Assert.IsAssignableFrom<ContentView>(page.Content);
		var model = Activator.CreateInstance(page.GetType().Assembly.GetType("Test.Model")!)!;
		var command = new Command(() => { });
		model.GetType().GetProperty("DeleteCommand")!.SetValue(model, command);
		page.BindingContext = model;
		var template = Assert.IsType<DataTemplate>(host.GetType().GetProperty("Template")!.GetValue(host));
		var button = Assert.IsType<Button>(template.CreateContent());
		Assert.Same(command, button.Command);
	}

	[Fact]
	public void SupportsBindableLayoutItemTemplate()
	{
		var page = CreatePage(Page("""
<VerticalStackLayout>
  <BindableLayout.ItemTemplate>
    <DataTemplate x:DataType="local:Item">
      <Button Command="{Binding DeleteCommand, Source={ParentContext}}" />
    </DataTemplate>
  </BindableLayout.ItemTemplate>
</VerticalStackLayout>
"""));
		var host = Assert.IsType<VerticalStackLayout>(page.Content);
		var model = Activator.CreateInstance(page.GetType().Assembly.GetType("Test.Model")!)!;
		var command = new Command(() => { });
		model.GetType().GetProperty("DeleteCommand")!.SetValue(model, command);
		page.BindingContext = model;
		var button = Assert.IsType<Button>(BindableLayout.GetItemTemplate(host).CreateContent());
		Assert.Same(command, button.Command);
	}

	[Fact]
	public void BindingElementSyntaxUsesTheSameParentSource()
	{
		var xaml = Page(Body.Replace(
			"""<Button Command="{Binding DeleteCommand, Source={ParentContext}}" CommandParameter="{Binding .}" />""",
			"""
<Button CommandParameter="{Binding .}">
  <Button.Command>
    <Binding Path="DeleteCommand" Source="{ParentContext}" />
  </Button.Command>
</Button>
""",
			StringComparison.Ordinal));
		var page = CreatePage(xaml);
		var modelType = page.GetType().Assembly.GetType("Test.Model")!;
		var outer = Activator.CreateInstance(modelType)!;
		var item = Activator.CreateInstance(modelType)!;
		var command = new Command(() => { });
		modelType.GetProperty("DeleteCommand")!.SetValue(outer, command);
		page.BindingContext = outer;
		var button = Assert.IsType<Button>(((CollectionView)page.Content).ItemTemplate.CreateContent());
		button.BindingContext = item;
		Assert.Same(command, button.Command);
		Assert.Same(item, button.CommandParameter);
	}

	[Fact]
	public void BindingElementSourceAndExpressionBindBackCoexistInTemplate()
	{
		var page = CreatePage(Page("""
<CollectionView>
  <CollectionView.ItemTemplate>
    <DataTemplate x:DataType="local:Model">
      <VerticalStackLayout>
        <Button CommandParameter="{Binding .}">
          <Button.Command><Binding Path="DeleteCommand" Source="{ParentContext}" /></Button.Command>
        </Button>
        <Entry Text="{= Name, BindBack=SetName}" />
      </VerticalStackLayout>
    </DataTemplate>
  </CollectionView.ItemTemplate>
</CollectionView>
"""));
		var modelType = page.GetType().Assembly.GetType("Test.Model")!;
		var name = modelType.GetProperty("Name")!;
		var outer = Activator.CreateInstance(modelType)!;
		var item = Activator.CreateInstance(modelType)!;
		var command = new Command(() => { });
		modelType.GetProperty("DeleteCommand")!.SetValue(outer, command);
		name.SetValue(outer, "outer");
		name.SetValue(item, "item");
		page.BindingContext = outer;

		var row = Assert.IsType<VerticalStackLayout>(((CollectionView)page.Content).ItemTemplate.CreateContent());
		row.BindingContext = item;
		var button = Assert.IsType<Button>(row.Children[0]);
		var entry = Assert.IsType<Entry>(row.Children[1]);
		Assert.Same(command, button.Command);
		Assert.Same(item, button.CommandParameter);
		Assert.Equal("item", entry.Text);
		entry.Text = "changed";
		Assert.Equal("changed", name.GetValue(item));
		Assert.Equal("outer", name.GetValue(outer));
	}

	[Theory]
	[InlineData("FormatName(Name)", "[outer]", "[changed]", "[replacement]")]
	[InlineData("FormatName(Identity(Name))", "[outer]", "[changed]", "[replacement]")]
	[InlineData("FormatName(null)", "[]", "[]", "[]")]
	public void ParentContextMethodArgumentsTrackOuterContext(string path, string initial, string changed, string replaced)
	{
		var xaml = Page("""
<CollectionView>
  <CollectionView.ItemTemplate>
    <DataTemplate x:DataType="local:Model">
      <Label Text="{Binding Path='FormatName(Name)', Source={ParentContext}, FallbackValue=missing}" />
    </DataTemplate>
  </CollectionView.ItemTemplate>
</CollectionView>
""").Replace("FormatName(Name)", path, StringComparison.Ordinal);
		var page = CreatePage(xaml);
		var modelType = page.GetType().Assembly.GetType("Test.Model")!;
		var name = modelType.GetProperty("Name")!;
		var outer = Activator.CreateInstance(modelType)!;
		var item = Activator.CreateInstance(modelType)!;
		name.SetValue(outer, "outer");
		name.SetValue(item, "item");
		page.BindingContext = outer;

		var label = Assert.IsType<Label>(((CollectionView)page.Content).ItemTemplate.CreateContent());
		label.BindingContext = item;
		Assert.Equal(initial, label.Text);
		name.SetValue(outer, "changed");
		Assert.Equal(changed, label.Text);

		var replacement = Activator.CreateInstance(modelType)!;
		name.SetValue(replacement, "replacement");
		page.BindingContext = replacement;
		Assert.Equal(replaced, label.Text);
		name.SetValue(outer, "old");
		Assert.Equal(replaced, label.Text);
		page.BindingContext = null;
		Assert.Equal("missing", label.Text);
	}

	[Fact]
	public void ParentContextMethodArgumentFallsBackForNullReceiver()
	{
		var page = CreatePage(Page("""
<CollectionView>
  <CollectionView.ItemTemplate>
    <DataTemplate x:DataType="local:Model">
      <Label Text="{Binding Path='FormatName(Child.Name)', Source={ParentContext}, FallbackValue=missing}" />
    </DataTemplate>
  </CollectionView.ItemTemplate>
</CollectionView>
"""));
		var modelType = page.GetType().Assembly.GetType("Test.Model")!;
		var outer = Activator.CreateInstance(modelType)!;
		page.BindingContext = outer;
		var label = Assert.IsType<Label>(((CollectionView)page.Content).ItemTemplate.CreateContent());
		Assert.Equal("missing", label.Text);

		var child = Activator.CreateInstance(modelType)!;
		modelType.GetProperty("Name")!.SetValue(child, "nested");
		var childProperty = modelType.GetProperty("Child")!;
		childProperty.SetValue(outer, child);
		Assert.Equal("[nested]", label.Text);

		childProperty.SetValue(outer, null);
		Assert.Equal("missing", label.Text);
	}

	[Fact]
	public void ParentContextMethodArgumentsTrackNestedValueTypeChanges()
	{
		var page = CreatePage(Page("""
<CollectionView>
  <CollectionView.ItemTemplate>
    <DataTemplate x:DataType="local:Model">
      <Label Text="{Binding Path='FormatCount(Items.Count)', Source={ParentContext}, FallbackValue=missing}" />
    </DataTemplate>
  </CollectionView.ItemTemplate>
</CollectionView>
"""));
		var modelType = page.GetType().Assembly.GetType("Test.Model")!;
		var outer = Activator.CreateInstance(modelType)!;
		page.BindingContext = outer;
		var label = Assert.IsType<Label>(((CollectionView)page.Content).ItemTemplate.CreateContent());
		Assert.Equal("0", label.Text);

		var items = Assert.IsAssignableFrom<System.Collections.IList>(modelType.GetProperty("Items")!.GetValue(outer));
		items.Add(Activator.CreateInstance(modelType)!);
		Assert.Equal("1", label.Text);
		page.BindingContext = null;
		Assert.Equal("missing", label.Text);
	}

	[Fact]
	public void ParentContextBindBackUpdatesOuterContext()
	{
		var page = CreatePage(Page("""
<CollectionView>
  <CollectionView.ItemTemplate>
    <DataTemplate x:DataType="local:Model">
      <Entry Text="{Binding ReadName(), Source={ParentContext}, BindBack=SetName, Mode=TwoWay}" />
    </DataTemplate>
  </CollectionView.ItemTemplate>
</CollectionView>
"""));
		var modelType = page.GetType().Assembly.GetType("Test.Model")!;
		var name = modelType.GetProperty("Name")!;
		var outer = Activator.CreateInstance(modelType)!;
		var item = Activator.CreateInstance(modelType)!;
		name.SetValue(outer, "outer");
		name.SetValue(item, "item");
		page.BindingContext = outer;

		var entry = Assert.IsType<Entry>(((CollectionView)page.Content).ItemTemplate.CreateContent());
		entry.BindingContext = item;
		Assert.Equal("outer", entry.Text);
		entry.Text = "changed";
		Assert.Equal("changed", name.GetValue(outer));
		Assert.Equal("item", name.GetValue(item));

		var replacement = Activator.CreateInstance(modelType)!;
		name.SetValue(replacement, "replacement");
		page.BindingContext = replacement;
		Assert.Equal("replacement", entry.Text);
		entry.Text = "new";
		Assert.Equal("new", name.GetValue(replacement));
		Assert.Equal("changed", name.GetValue(outer));
		page.BindingContext = null;
		entry.Text = "ignored";
		Assert.Equal("new", name.GetValue(replacement));
		page.BindingContext = new object();
		entry.Text = "ignored again";
		Assert.Equal("new", name.GetValue(replacement));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ParentContextMethodAndBindBackGenerateWithHotReload(bool hotReload)
	{
		var (_, generated) = Generate(Page("""
<CollectionView>
  <CollectionView.ItemTemplate>
    <DataTemplate x:DataType="local:Model">
      <Entry Text="{Binding Path='FormatName(Name)', Source={ParentContext}, BindBack=SetName, Mode=TwoWay}" />
    </DataTemplate>
  </CollectionView.ItemTemplate>
</CollectionView>
"""), hotReload: hotReload);
		Assert.Contains("parentContext.SetName(value)", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("RelativeBindingSource", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ParentContextSelfBindingCanUseBindBackWithoutReplacingContext()
	{
		var page = CreatePage(Page(Body.Replace(
			"{Binding .}", "{Binding ., Source={ParentContext}, BindBack=RecordValue, Mode=TwoWay}", StringComparison.Ordinal)));
		var modelType = page.GetType().Assembly.GetType("Test.Model")!;
		var outer = Activator.CreateInstance(modelType)!;
		var item = Activator.CreateInstance(modelType)!;
		page.BindingContext = outer;
		var collection = Assert.IsType<CollectionView>(page.Content);
		var button = Assert.IsType<Button>(collection.ItemTemplate.CreateContent());
		Assert.Same(outer, button.CommandParameter);

		button.CommandParameter = item;
		Assert.Same(item, modelType.GetProperty("RecordedValue")!.GetValue(outer));
		Assert.Same(outer, collection.BindingContext);
	}

	[Fact]
	public void ParentContextSelfBindingCanUseCancellationAwareBindBack()
	{
		var page = CreatePage(Page(Body.Replace(
			"{Binding .}", "{Binding ., Source={ParentContext}, BindBack=RecordModel, Mode=TwoWay}", StringComparison.Ordinal)));
		var modelType = page.GetType().Assembly.GetType("Test.Model")!;
		var outer = Activator.CreateInstance(modelType)!;
		var item = Activator.CreateInstance(modelType)!;
		page.BindingContext = outer;
		var collection = Assert.IsType<CollectionView>(page.Content);
		var button = Assert.IsType<Button>(collection.ItemTemplate.CreateContent());
		Assert.Same(outer, button.CommandParameter);

		button.CommandParameter = item;
		Assert.Same(item, modelType.GetProperty("RecordedValue")!.GetValue(outer));
		Assert.True((bool)modelType.GetProperty("SetterTokenCanBeCanceled")!.GetValue(outer)!);
		Assert.Same(outer, collection.BindingContext);
	}

	[Fact]
	public void MissingParentContextBindBackReportsOuterTypeOnce()
	{
		var xaml = Page(Body.Replace(
			"{Binding DeleteCommand, Source={ParentContext}}",
			"{Binding ReadName(), Source={ParentContext}, BindBack=Missing}", StringComparison.Ordinal));
		var (result, generated) = Generate(xaml, expectErrors: true);
		var diagnostic = Assert.Single(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
		Assert.Equal("MAUIX2029", diagnostic.Id);
		Assert.Contains("global::Test.Model", diagnostic.GetMessage(), StringComparison.Ordinal);
		Assert.DoesNotContain("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void BindingElementSourcePreservesExistingPagePropertyExpression()
	{
		var (_, generated) = Generate(Page("""
<Label>
  <Label.Text>
    <Binding Path="." Source="{ParentContext}" />
  </Label.Text>
</Label>
"""), preview: false, additionalCode: """
namespace Test;
public partial class TestPage { public object ParentContext => this; }
""");
		Assert.Contains(".Source = ParentContext;", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void BindingElementSourcePreservesGloballyImportedStaticPropertyWithoutPreview()
	{
		var page = CreatePage(Page("""
<Label>
  <Label.Text>
    <Binding Path="Name" Source="{ParentContext}" />
  </Label.Text>
</Label>
"""), preview: false, additionalCode: """
global using static Test.BindingSources;
namespace Test;
public static class BindingSources
{
	public static object ParentContext { get; } = new Model { Name = "imported source" };
}
""");
		Assert.Equal("imported source", Assert.IsType<Label>(page.Content).Text);
	}

	[Fact]
	public void BindingElementSourcePreservesPrefixedCustomMarkup()
	{
		var page = CreatePage(Page("""
<Label>
  <Label.Text>
    <Binding Path="." Source="{local:ParentContext}" />
  </Label.Text>
</Label>
"""));
		Assert.Equal("custom extension", Assert.IsType<Label>(page.Content).Text);
	}

	[Fact]
	public void BindingElementSourceOutsideTemplateProducesDiagnostic()
	{
		var (result, generated) = Generate(Page("""
<Button>
  <Button.Command>
    <Binding Path="DeleteCommand" Source="{ParentContext}" />
  </Button.Command>
</Button>
"""), expectErrors: true);
		Assert.Contains(result.Diagnostics, d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error
			&& d.GetMessage().Contains("inline DataTemplate", StringComparison.Ordinal));
		Assert.DoesNotContain("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void PreviewOptInIsRequired()
	{
		var (result, _) = Generate(Page(Body), preview: false, expectErrors: true);
		Assert.Contains(result.Diagnostics, d => d.GetMessage().Contains("requires EnablePreviewFeatures=true", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("""<Button Command="{Binding DeleteCommand, Source={ParentContext}}" />""", "local:Model")]
	[InlineData(Body, "{x:Null}")]
	[InlineData("""
<ContentPage.Resources>
  <DataTemplate x:Key="Row"><Button Command="{Binding DeleteCommand, Source={ParentContext}}" /></DataTemplate>
</ContentPage.Resources>
""", "local:Model")]
	[InlineData("""
<CollectionView>
  <CollectionView.ItemTemplate>
    <DataTemplate>
      <CollectionView>
        <CollectionView.ItemTemplate>
          <DataTemplate x:DataType="local:Model">
            <Button Command="{Binding DeleteCommand, Source={ParentContext}}" />
          </DataTemplate>
        </CollectionView.ItemTemplate>
      </CollectionView>
    </DataTemplate>
  </CollectionView.ItemTemplate>
</CollectionView>
""", "local:Model")]
	public void UnsupportedScopesProduceDiagnostic(string body, string dataType)
	{
		var (result, _) = Generate(Page(body, dataType), expectErrors: true);
		Assert.Contains(result.Diagnostics, d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error
			&& d.GetMessage().Contains("ParentContext", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("{Binding Missing, Source={ParentContext}}", "Missing")]
	[InlineData("{Binding DeleteCommand, Source={ParentContext Level=2}}", "arguments")]
	[InlineData("{Binding DeleteCommand, Source={ParentContext}, x:DataType={x:Null}}", "x:DataType")]
	[InlineData("{Binding Path={x:Static local:Paths.Command}, Source={ParentContext}}", "path")]
	public void InvalidParentBindingsProduceErrorsWithoutReflectionFallback(string binding, string message)
	{
		var (result, generated) = Generate(Page(Body.Replace("{Binding DeleteCommand, Source={ParentContext}}", binding, StringComparison.Ordinal)), expectErrors: true);
		Assert.Contains(result.Diagnostics, d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error
			&& d.GetMessage().Contains(message, StringComparison.OrdinalIgnoreCase));
		Assert.DoesNotContain("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ExistingNamedElementTakesPrecedenceWithoutPreviewOptIn()
	{
		var (_, generated) = Generate(Page("""
<Button x:Name="outer" Text="row" CommandParameter="{outer.Text}" />
"""), preview: false);
		Assert.Contains("OneWayBindingSlim<global::Microsoft.Maui.Controls.Button, object?>", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Internals.SourcedBindingSlim(", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ExistingPrefixedExtensionAndBarePropertyStillWork()
	{
		var page = CreatePage(Page("""
<VerticalStackLayout>
  <Label Text="{local:ParentContext}" />
  <Label Text="{ParentContext}" />
</VerticalStackLayout>
"""));
		page.BindingContext = Activator.CreateInstance(page.GetType().Assembly.GetType("Test.Model")!);
		var layout = Assert.IsType<VerticalStackLayout>(page.Content);
		Assert.Equal("custom extension", Assert.IsType<Label>(layout.Children[0]).Text);
		Assert.Equal("item context", Assert.IsType<Label>(layout.Children[1]).Text);
	}

	static (Microsoft.CodeAnalysis.GeneratorDriverRunResult Result, string Generated) Generate(
		string xaml, bool preview = true, bool hotReload = false, bool expectErrors = false, string? additionalCode = null)
	{
		var compilation = SourceGeneratorDriver.CreateMauiCompilation($"OuterContext_{Guid.NewGuid():N}")
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(Code, cancellationToken: TestContext.Current.CancellationToken));
		if (additionalCode is not null)
			compilation = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(additionalCode, cancellationToken: TestContext.Current.CancellationToken));
		var file = new AdditionalXamlFile(Path.Combine(Environment.CurrentDirectory, "Test.xaml"), xaml,
			EnablePreviewFeatures: preview, EnableIncrementalHotReload: hotReload);
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, file, assertNoCompilationErrors: !expectErrors);
		if (!expectErrors)
			Assert.Empty(result.Diagnostics);
		return (result, string.Join(Environment.NewLine, result.GeneratedTrees.Select(t => t.ToString())));
	}

	static ContentPage CreatePage(string xaml, bool preview = true, string? additionalCode = null)
	{
		var compilation = SourceGeneratorDriver.CreateMauiCompilation($"OuterContextRuntime_{Guid.NewGuid():N}")
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(Code, cancellationToken: TestContext.Current.CancellationToken));
		if (additionalCode is not null)
			compilation = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(additionalCode, cancellationToken: TestContext.Current.CancellationToken));
		var file = new AdditionalXamlFile(Path.Combine(Environment.CurrentDirectory, "Test.xaml"), xaml, EnablePreviewFeatures: preview);
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, file);
		Assert.Empty(result.Diagnostics);
		using var stream = new MemoryStream();
		var emitted = compilation.AddSyntaxTrees(result.GeneratedTrees).Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
		var assembly = Assembly.Load(stream.ToArray());
		return Assert.IsAssignableFrom<ContentPage>(Activator.CreateInstance(assembly.GetType("Test.TestPage")!));
	}
}
