using System;
using System.Linq;
using System.Reflection;
using Microsoft.Maui.ApplicationModel;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests.HotReload;

[Collection("XamlHotReloadTests")]
public class Maui40733Tests
{
	const string PageSource = """
		using System.Collections.Generic;
		using System.Collections.ObjectModel;
		using Microsoft.Maui.Controls;

		namespace Test40733;

		public partial class MainPage : ContentPage
		{
			public MainPage() => InitializeComponent();
		}

		[ContentProperty(nameof(Rows))]
		public class FormSection : ContentView
		{
			public ObservableCollection<View> Rows { get; } = [];
		}

		[ContentProperty(nameof(Rows))]
		public class SettableFormSection : ContentView
		{
			public IList<View> Rows { get; set; } = new List<View>();
		}

		[ContentProperty(nameof(Body))]
		public class ReadOnlyBody : ContentView
		{
			public View Body { get; } = new Label();
		}

		[ContentProperty(nameof(Body))]
		public class BindableBody : ContentView
		{
			public static readonly BindableProperty BodyProperty =
				BindableProperty.Create(nameof(Body), typeof(View), typeof(BindableBody));
			public View Body => (View)GetValue(BodyProperty);
		}

		public class RowExtension : Microsoft.Maui.Controls.Xaml.IMarkupExtension<View>
		{
			public View ProvideValue(System.IServiceProvider serviceProvider) => new Label();
			object Microsoft.Maui.Controls.Xaml.IMarkupExtension.ProvideValue(System.IServiceProvider serviceProvider) => ProvideValue(serviceProvider);
		}

		public interface IRow { }

		public class RowLabel : Label, IRow { }

		public class RowCollection : IEnumerable<View>
		{
			readonly List<View> _items = [];
			public void Add(View view) => _items.Add(view);
			public void Add(IRow row) => _items.Add((View)row);
			public IEnumerator<View> GetEnumerator() => _items.GetEnumerator();
			System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
		}

		[ContentProperty(nameof(Rows))]
		public class RowSection : ContentView
		{
			public RowCollection Rows { get; } = new();
		}

		[ContentProperty(nameof(Rows))]
		public class AssignedRowSection : ContentView
		{
			public RowCollection Rows { get; set; } = null!;
		}

		[ContentProperty(nameof(Rows))]
		public class BindableAssignedRowSection : ContentView
		{
			public static readonly BindableProperty RowsProperty =
				BindableProperty.Create(nameof(Rows), typeof(RowCollection), typeof(BindableAssignedRowSection));
			public RowCollection Rows
			{
				get => (RowCollection)GetValue(RowsProperty);
				set => SetValue(RowsProperty, value);
			}
		}

		public class ViewList : List<View> { }

		[ContentProperty(nameof(Rows))]
		public class InterfaceRowSection : ContentView
		{
			public IList<View> Rows { get; set; } = null!;
		}

		[ContentProperty(nameof(Rows))]
		public class DefaultRowSection : ContentView
		{
			public RowCollection Rows { get; set; } = new();
		}

		public class ProvidedRowsExtension : RowCollection, Microsoft.Maui.Controls.Xaml.IMarkupExtension<View>
		{
			public View ProvideValue(System.IServiceProvider serviceProvider) => new Label();
			object Microsoft.Maui.Controls.Xaml.IMarkupExtension.ProvideValue(System.IServiceProvider serviceProvider) => ProvideValue(serviceProvider);
		}

		public struct ValueRows : IEnumerable<View>
		{
			public void Add(View view) { }
			public IEnumerator<View> GetEnumerator() => ((IEnumerable<View>)System.Array.Empty<View>()).GetEnumerator();
			System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
		}

		[ContentProperty(nameof(Rows))]
		public class ValueRowSection : ContentView
		{
			public ValueRows Rows { get; set; }
		}

		public class ResourceRows : Microsoft.Maui.Controls.Internals.DynamicResource, IEnumerable<View>
		{
			public ResourceRows() : base("RowsKey") { }
			public void Add(View view) { }
			public IEnumerator<View> GetEnumerator() => ((IEnumerable<View>)System.Array.Empty<View>()).GetEnumerator();
			System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
		}

		[ContentProperty(nameof(Rows))]
		public class DynamicRowSection : ContentView
		{
			public static readonly BindableProperty RowsProperty =
				BindableProperty.Create(nameof(Rows), typeof(ResourceRows), typeof(DynamicRowSection));
			public ResourceRows Rows
			{
				get => (ResourceRows)GetValue(RowsProperty);
				set => SetValue(RowsProperty, value);
			}
		}

		public class ConvertibleResourceRows : RowCollection
		{
			public static implicit operator ConvertibleResourceRows(Microsoft.Maui.Controls.Internals.DynamicResource resource) => new();
		}

		[ContentProperty(nameof(Rows))]
		public class ExactDynamicRowSection : ContentView
		{
			public static readonly BindableProperty RowsProperty =
				BindableProperty.Create(nameof(Rows), typeof(ConvertibleResourceRows), typeof(ExactDynamicRowSection));
			public ConvertibleResourceRows Rows
			{
				get => (ConvertibleResourceRows)GetValue(RowsProperty);
				set => SetValue(RowsProperty, value);
			}
		}

		public class ElementCollection : ICollection<View>
		{
			readonly List<View> _items = [];
			public void Add(Element element) => _items.Add((View)element);
			void ICollection<View>.Add(View view) => throw new System.InvalidOperationException();
			public int Count => _items.Count;
			public bool IsReadOnly => false;
			public void Clear() => _items.Clear();
			public bool Contains(View item) => _items.Contains(item);
			public void CopyTo(View[] array, int arrayIndex) => _items.CopyTo(array, arrayIndex);
			public bool Remove(View item) => _items.Remove(item);
			public IEnumerator<View> GetEnumerator() => _items.GetEnumerator();
			System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
		}

		[ContentProperty(nameof(Rows))]
		public class ElementSection : ContentView
		{
			public ElementCollection Rows { get; } = new();
		}

		public class NonGenericRows : System.Collections.IEnumerable
		{
			readonly List<View> _items = [];
			public void Add(object view) => _items.Add((View)view);
			public void Add(View view) => throw new System.InvalidOperationException("Wrong Add overload");
			public System.Collections.IEnumerator GetEnumerator() => _items.GetEnumerator();
		}

		[ContentProperty(nameof(Rows))]
		public class NonGenericSection : ContentView
		{
			public NonGenericRows Rows { get; } = new();
		}

		public class GenericRows : IEnumerable<View>
		{
			readonly List<View> _items = [];
			public void Add(object view) => _items.Add((View)view);
			public void Add(Label label) => throw new System.InvalidOperationException("Wrong Add overload");
			public IEnumerator<View> GetEnumerator() => _items.GetEnumerator();
			System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
		}

		[ContentProperty(nameof(Rows))]
		public class GenericSection : ContentView
		{
			public GenericRows Rows { get; } = new();
		}
		""";

	static string Page(string sections) => $$"""
		<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
		             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
		             xmlns:local="clr-namespace:Test40733"
		             x:Class="Test40733.MainPage">
		    <VerticalStackLayout>
		        <local:FormSection>
		            <Label Text="Row 1" />
		        </local:FormSection>
		{{sections}}
		    </VerticalStackLayout>
		</ContentPage>
		""";

	static string TablePage(string content, string labelText) => $$"""
		<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
		             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
		             x:Class="Test40733.MainPage">
		    <VerticalStackLayout>
		        <TableView>{{content}}</TableView>
		        <Label Text="{{labelText}}" />
		    </VerticalStackLayout>
		</ContentPage>
		""";

	const string AddedSection = """
		        <local:FormSection>
		            <Label Text="A" />
		            <Label Text="B" />
		        </local:FormSection>
		""";

	[Fact]
	public void AddingElementWithGetterOnlyCollectionContentProperty_AddsEveryChild()
	{
		using var harness = new XamlHotReloadTestHarness(
			nameof(AddingElementWithGetterOnlyCollectionContentProperty_AddsEveryChild), "Test40733.MainPage", PageSource);
		var generation = harness.Generate(Page(""), Page(AddedSection));

		var update = generation[1].UpdateComponentSource;
		Assert.NotNull(update);
		Assert.DoesNotContain(".Rows =", update, StringComparison.Ordinal);
		Assert.Contains("Text = \"A\"", update, StringComparison.Ordinal);
		Assert.Contains("Text = \"B\"", update, StringComparison.Ordinal);
		harness.Compile(generation[1]);
	}

	[Fact]
	public void AddingElementWithSettableCollectionContentProperty_AddsEveryChild()
	{
		using var harness = new XamlHotReloadTestHarness(
			nameof(AddingElementWithSettableCollectionContentProperty_AddsEveryChild), "Test40733.MainPage", PageSource);
		var generation = harness.Generate(Page(""), Page(AddedSection.Replace("local:FormSection", "local:SettableFormSection", StringComparison.Ordinal)));

		var update = generation[1].UpdateComponentSource;
		Assert.NotNull(update);
		Assert.DoesNotContain(".Rows =", update, StringComparison.Ordinal);
		Assert.Contains("Text = \"B\"", update, StringComparison.Ordinal);
		harness.Compile(generation[1]);
	}

	[Fact]
	public void AddingElementWithGetterOnlyNonCollectionContentProperty_CompilesWithoutAssigningIt()
	{
		using var harness = new XamlHotReloadTestHarness(
			nameof(AddingElementWithGetterOnlyNonCollectionContentProperty_CompilesWithoutAssigningIt), "Test40733.MainPage", PageSource);
		var generation = harness.Generate(Page(""), Page("""
			        <local:ReadOnlyBody>
			            <Label Text="A" />
			        </local:ReadOnlyBody>
			"""));

		AssertPatchDiscarded(generation[1].UpdateComponentSource);
		harness.Compile(generation[1]);
	}

	[Theory]
	[InlineData("RowSection")]
	[InlineData("ElementSection")]
	public void AddingChildMatchingSeveralAddOverloads_BindsTheOverloadInitializeComponentUses(string section)
	{
		using var harness = new XamlHotReloadTestHarness(
			nameof(AddingChildMatchingSeveralAddOverloads_BindsTheOverloadInitializeComponentUses), "Test40733.MainPage", PageSource);
		var generation = harness.Generate(Page(""), Page($$"""
			        <local:{{section}}>
			            <local:RowLabel Text="A" />
			        </local:{{section}}>
			"""));

		Assert.Contains(".Rows.Add((global::Microsoft.Maui.Controls.View)", generation[1].UpdateComponentSource, StringComparison.Ordinal);
		harness.Compile(generation[1]);
	}

	[MetadataUpdateTheory]
	[InlineData("NonGenericSection")]
	[InlineData("GenericSection")]
	public void AddingCollectionContent_UsesSameAddOverloadAsFreshPage(string section)
	{
		using var harness = new XamlHotReloadTestHarness(
			nameof(AddingCollectionContent_UsesSameAddOverloadAsFreshPage), "Test40733.MainPage", PageSource);
		var generation = harness.Generate(Page(""), Page($$"""
			        <local:{{section}}>
			            <Label Text="A" />
			        </local:{{section}}>
			"""));

		harness.Compile(generation[1]);
		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			live.ApplyUpdate<ContentPage>(1);
			var fresh = live.CreateInstance<ContentPage>();

			static string[] Rows(ContentPage page)
			{
				var layout = Assert.IsType<VerticalStackLayout>(page.Content);
				var section = layout.Children[1];
				var rows = (System.Collections.IEnumerable)section.GetType().GetProperty("Rows")!.GetValue(section)!;
				return rows.Cast<Label>().Select(label => label.Text).ToArray();
			}

			Assert.Equal(["A"], Rows(page));
			Assert.Equal(Rows(fresh), Rows(page));
		});
	}

	[Fact]
	public void AddingElementWithBindableContentPropertyWithoutClrSetter_SetsTheBindableProperty()
	{
		using var harness = new XamlHotReloadTestHarness(
			nameof(AddingElementWithBindableContentPropertyWithoutClrSetter_SetsTheBindableProperty), "Test40733.MainPage", PageSource);
		var generation = harness.Generate(Page(""), Page("""
			        <local:BindableBody>
			            <Label Text="A" />
			        </local:BindableBody>
			"""));

		Assert.Contains(".SetValue(global::Test40733.BindableBody.BodyProperty, ", generation[1].UpdateComponentSource, StringComparison.Ordinal);
		harness.Compile(generation[1]);
	}

	[Theory]
	[InlineData("""<Label Text="Row 1" />""", """<Button Text="Row 1" />""")]
	[InlineData("""<Label Text="Row 1" />""", """<Label Text="Row 1" /><Label Text="Row 2" />""")]
	[InlineData("""<Label Text="Row 1" /><Label Text="Row 2" />""", """<Label Text="Row 1" />""")]
	[InlineData("""<Label Text="Row 1" />""", "")]
	public void ChangingChildrenOfExistingSettableCollectionContentProperty_DiscardsPatch(string before, string after)
	{
		static string Xaml(string rows) => $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:local="clr-namespace:Test40733"
			             x:Class="Test40733.MainPage">
			    <local:SettableFormSection>{{rows}}</local:SettableFormSection>
			</ContentPage>
			""";
		using var harness = new XamlHotReloadTestHarness(
			nameof(ChangingChildrenOfExistingSettableCollectionContentProperty_DiscardsPatch), "Test40733.MainPage", PageSource);
		var generation = harness.Generate(Xaml(before), Xaml(after));

		AssertPatchDiscarded(generation[1].UpdateComponentSource);
		harness.Compile(generation[1]);
	}

	[MetadataUpdateFact]
	public void RemovingSoleTableRoot_UpdatesLiveTableAndOtherChanges()
	{
		const string root = """
			<TableRoot>
			    <TableSection>
			        <TextCell Text="Row" />
			    </TableSection>
			</TableRoot>
			""";
		const string featureSwitch = "Microsoft.Maui.RuntimeFeature.IsIncrementalHotReloadEnabled";
		AppContext.TryGetSwitch(featureSwitch, out var previousSwitch);
		var setMainThread = typeof(MainThread).GetMethod("SetCustomImplementation",
			BindingFlags.Static | BindingFlags.NonPublic, null,
			[typeof(Func<bool>), typeof(Action<Action>)], null);
		var clearMainThread = typeof(MainThread).GetMethod("ClearCustomImplementation",
			BindingFlags.Static | BindingFlags.NonPublic);
		Assert.NotNull(setMainThread);
		Assert.NotNull(clearMainThread);
		AppContext.SetSwitch(featureSwitch, true);
		try
		{
			setMainThread.Invoke(null, [() => true, (Action<Action>)(action => action())]);
			using var harness = new XamlHotReloadTestHarness(
				nameof(RemovingSoleTableRoot_UpdatesLiveTableAndOtherChanges), "Test40733.MainPage", PageSource);
			var generation = harness.Generate(TablePage(root, "Before"), TablePage("", "After"), TablePage("", "Later"));

			harness.RunLive(generation, live =>
			{
				var page = live.GetInstance<ContentPage>();
				var layout = Assert.IsType<VerticalStackLayout>(page.Content);
				var table = Assert.IsType<TableView>(layout.Children[0]);
				var label = Assert.IsType<Label>(layout.Children[1]);
				var oldRoot = table.Root;
				Assert.Single(Assert.Single(oldRoot));
				var modelChanges = 0;
				table.ModelChanged += (_, _) => modelChanges++;

				live.ApplyUpdateThroughRuntimeHandler<ContentPage>(1);

				Assert.NotSame(oldRoot, table.Root);
				Assert.Empty(table.Root);
				Assert.Equal(1, modelChanges);
				Assert.Equal("After", label.Text);

				live.ApplyUpdateThroughRuntimeHandler<ContentPage>(2);
				Assert.Equal("Later", label.Text);
			});
		}
		finally
		{
			AppContext.SetSwitch(featureSwitch, previousSwitch);
			clearMainThread.Invoke(null, null);
		}
	}

	[MetadataUpdateTheory]
	[InlineData("AssignedRowSection", "RowCollection")]
	[InlineData("BindableAssignedRowSection", "RowCollection")]
	[InlineData("InterfaceRowSection", "ViewList")]
	public void RemovingAssignedCollectionShapedContent_ClearsTheProperty(string sectionName, string collectionName)
	{
		static string Xaml(string section, string rows) => $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:local="clr-namespace:Test40733"
			             x:Class="Test40733.MainPage">
			    <local:{{section}}>{{rows}}</local:{{section}}>
			</ContentPage>
			""";
		using var harness = new XamlHotReloadTestHarness(
			nameof(RemovingAssignedCollectionShapedContent_ClearsTheProperty), "Test40733.MainPage", PageSource);
		var generation = harness.Generate(
			Xaml(sectionName, $"<local:{collectionName}><Label Text=\"A\" /></local:{collectionName}>"), Xaml(sectionName, ""));

		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var section = Assert.IsAssignableFrom<ContentView>(page.Content);
			var rowsProperty = section.GetType().GetProperty("Rows")!;
			Assert.NotNull(rowsProperty.GetValue(section));

			live.ApplyUpdate<ContentPage>(1);

			Assert.Null(rowsProperty.GetValue(section));
		});
	}

	[Fact]
	public void RemovingOnlyTableSectionFromExistingRoot_DiscardsPatch()
	{
		const string section = """<TableSection><TextCell Text="Row" /></TableSection>""";
		using var harness = new XamlHotReloadTestHarness(
			nameof(RemovingOnlyTableSectionFromExistingRoot_DiscardsPatch), "Test40733.MainPage", PageSource);
		var generation = harness.Generate(TablePage(section, "Before"), TablePage("", "Before"));

		AssertPatchDiscarded(generation[1].UpdateComponentSource);
		harness.Compile(generation[1]);
	}

	[Theory]
	[InlineData("DefaultRowSection", "<local:ProvidedRowsExtension />")]
	[InlineData("ValueRowSection", "<local:ValueRows />")]
	[InlineData("DynamicRowSection", "<local:ResourceRows />")]
	[InlineData("ExactDynamicRowSection", "<internals:DynamicResource><x:Arguments><x:String>RowsKey</x:String></x:Arguments></internals:DynamicResource>")]
	public void RemovingAmbiguousOrNonNullableCollectionContent_DiscardsPatch(string section, string content)
	{
		static string Xaml(string section, string content) => $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:local="clr-namespace:Test40733"
			             xmlns:internals="clr-namespace:Microsoft.Maui.Controls.Internals;assembly=Microsoft.Maui.Controls"
			             x:Class="Test40733.MainPage">
			    <local:{{section}}>{{content}}</local:{{section}}>
			</ContentPage>
			""";
		using var harness = new XamlHotReloadTestHarness(
			nameof(RemovingAmbiguousOrNonNullableCollectionContent_DiscardsPatch), "Test40733.MainPage", PageSource);
		var generation = harness.Generate(Xaml(section, content), Xaml(section, ""));

		AssertPatchDiscarded(generation[1].UpdateComponentSource);
		harness.Compile(generation[0]);
		harness.Compile(generation[1]);
	}

	[Fact]
	public void AddingElementWithMarkupExtensionContentChild_DiscardsPatch()
	{
		using var harness = new XamlHotReloadTestHarness(
			nameof(AddingElementWithMarkupExtensionContentChild_DiscardsPatch), "Test40733.MainPage", PageSource);
		var generation = harness.Generate(Page(""), Page("""
			        <local:FormSection>
			            <local:RowExtension />
			        </local:FormSection>
			"""));

		AssertPatchDiscarded(generation[1].UpdateComponentSource);
		harness.Compile(generation[1]);
	}

	// A patch that can't be represented falls back to a structural reset: an empty UpdateComponent()
	// whose signal type reports RequiresReload() => true (#40610).
	static void AssertPatchDiscarded(string? update)
	{
		Assert.NotNull(update);
		Assert.Contains("RequiresReload() => true", update, StringComparison.Ordinal);
		Assert.DoesNotContain("XamlComponentRegistry", update, StringComparison.Ordinal);
	}

	[MetadataUpdateFact]
	public void AddingElementWithGetterOnlyCollectionContentProperty_UpdatesLivePage()
	{
		using var harness = new XamlHotReloadTestHarness(
			nameof(AddingElementWithGetterOnlyCollectionContentProperty_UpdatesLivePage), "Test40733.MainPage", PageSource);
		var generation = harness.Generate(Page(""), Page(AddedSection));

		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var layout = Assert.IsType<VerticalStackLayout>(page.Content);
			var existing = Assert.Single(layout.Children);

			live.ApplyUpdate<ContentPage>(1);

			Assert.Equal(2, layout.Children.Count);
			Assert.Same(existing, layout.Children[0]);
			var rows = (System.Collections.Generic.IEnumerable<View>)layout.Children[1].GetType().GetProperty("Rows")!.GetValue(layout.Children[1])!;
			Assert.Equal(["A", "B"], rows.Cast<Label>().Select(label => label.Text));
		});
	}
}
