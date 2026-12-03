using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Maui.Controls.SourceGen.UnitTests.HotReload;
using Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;
using Microsoft.Maui.Dispatching;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

// The subscriber of an expression binding reads the objects that the handlers of the legacy constructor read,
// but observes every member chain independently, also when an object of another chain is null or a member throws.
[Collection("XamlHotReloadTests")]
public class CSharpExpressionListenersTests : SourceGenXamlInitializeComponentTestBase, IDisposable
{
	public CSharpExpressionListenersTests() => DispatcherProvider.SetCurrent(new StubDispatcherProvider());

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

	const string CodeBehind =
"""
#nullable enable
using System.ComponentModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

namespace Test
{
	public class Item : INotifyPropertyChanged
	{
		public string Name { get; set; } = "";
		public string Value { get; set; } = "";
		public bool HasValue { get; set; }
		public string ReadOnlyName => Name;
		public System.Collections.ObjectModel.ObservableCollection<Item> Children { get; set; } = new();
		public event PropertyChangedEventHandler? PropertyChanged;
		public void Notify(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
	}

	public class ViewModel : INotifyPropertyChanged
	{
		public Item? First { get; set; }
		public Item Second { get; set; } = new Item();
		public System.DateTime? Date { get; set; }
		public System.Collections.Generic.List<System.DateTime?> NullableDates { get; set; } = new();
		public int Count { get; set; }
		public string Name { get; set; } = "";
		public dynamic? Dynamic { get; set; }
		public System.Collections.ObjectModel.ObservableCollection<Item> Items { get; set; } = new();
		public System.Collections.ObjectModel.ObservableCollection<Item> GetItems() => Items;
		public System.Collections.Generic.Dictionary<string, Item> Lookup { get; set; } = new();
		public System.Collections.Generic.List<System.Collections.Generic.List<Item>> Nested { get; set; } = new();
		public System.Collections.Generic.List<string> Names { get; set; } = new();
		public System.Collections.Generic.IReadOnlyList<string> ReadOnly { get; set; } = new string[0];
		public System.Collections.Generic.IReadOnlyList<Item> ReadOnlyItems { get; set; } = new Item[0];
		public System.Collections.Generic.IReadOnlyDictionary<string, string> ReadOnlyLookup { get; set; } = new System.Collections.Generic.Dictionary<string, string>();
		public System.Collections.Generic.IReadOnlyList<Microsoft.Maui.Thickness> ReadOnlyMargins { get; set; } = new Microsoft.Maui.Thickness[0];
		public System.Collections.Generic.List<Microsoft.Maui.Thickness> Margins { get; set; } = new();
		public Item[] Array { get; set; } = new Item[0];
		public Microsoft.Maui.Thickness[] ArrayMargins { get; set; } = new Microsoft.Maui.Thickness[0];
		public event PropertyChangedEventHandler? PropertyChanged;
		public void Notify(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
	}

	[XamlProcessing(XamlInflator.SourceGen)]
	public partial class TestPage : ContentPage
	{
		public TestPage() => InitializeComponent();
	}
}
""";

	[Fact]
	public void NullOrThrowingMemberInOneChainDoesNotStopTheOthers()
	{
		AssertSubscriber("{= First != null ? First.Name : Second.Name}", 4,
			"__listeners.Listen(__source, \"First\");",
			"object? __part1;",
			"try { __part1 = __source.First; } catch (global::System.Exception) { __part1 = null; }",
			"__listeners.Listen(__part1, \"Name\");",
			"__listeners.Listen(__source, \"Second\");",
			"object? __part2;",
			"try { __part2 = __source.Second; } catch (global::System.Exception) { __part2 = null; }",
			"__listeners.Listen(__part2, \"Name\");");
	}

	[Fact]
	public void NullableValueIsNotReadWhileSubscribing()
	{
		// The handlers read Date for HasValue and Value, and Date.Value for Year, which throws when there's no value.
		AssertSubscriber("{= Date.HasValue ? Date.Value.Year : Count}", 5,
			"__listeners.Listen(__source, \"Date\");",
			"try { _ = __source.Date; } catch (global::System.Exception) { }",
			"try { _ = __source.Date; } catch (global::System.Exception) { }",
			"try { _ = __source.Date; } catch (global::System.Exception) { }",
			"__listeners.Listen(__source, \"Count\");");
	}

	[Fact]
	public void DynamicObjectIsObservedWithoutDynamicDispatch()
	{
		// A dynamic argument would bind the call on the ref struct at runtime, which doesn't compile.
		AssertSubscriber("{= Dynamic.Name}", 2,
			"__listeners.Listen(__source, \"Dynamic\");",
			"object? __part1;",
			"try { __part1 = __source.Dynamic; } catch (global::System.Exception) { __part1 = null; }",
			"__listeners.Listen(__part1, \"Name\");");
	}

	[Fact]
	public void OwnerWhoseTypeCannotBeResolvedIsReadAsBeforeWithoutAffectingTheOtherChains()
	{
		// The type of Dynamic.Child is unknown, so it is read as the handler of the legacy constructor read it, and observed.
		AssertSubscriber("{= First != null ? First.Name + Dynamic.Child.Name : Second.Name}", 7,
			"__listeners.Listen(__source, \"First\");",
			"object? __part1;",
			"try { __part1 = __source.First; } catch (global::System.Exception) { __part1 = null; }",
			"__listeners.Listen(__part1, \"Name\");",
			"__listeners.Listen(__source, \"Dynamic\");",
			"object? __part2;",
			"try { __part2 = __source.Dynamic; } catch (global::System.Exception) { __part2 = null; }",
			"__listeners.Listen(__part2, \"Child\");",
			"object? __part3;",
			"try { __part3 = __source.Dynamic.Child; } catch (global::System.Exception) { __part3 = null; }",
			"__listeners.Listen(__part3, \"Name\");",
			"__listeners.Listen(__source, \"Second\");",
			"object? __part4;",
			"try { __part4 = __source.Second; } catch (global::System.Exception) { __part4 = null; }",
			"__listeners.Listen(__part4, \"Name\");");
	}

	[Fact]
	public void ObjectThatCannotNotifyIsReadButNotObserved()
	{
		AssertSubscriber("{= Name.Length}", 2,
			"__listeners.Listen(__source, \"Name\");",
			"try { _ = __source.Name; } catch (global::System.Exception) { }");
	}

	[Theory]
	[InlineData("Items[0].Name", "__source.Items[0].Name", "string")]
	[InlineData("Items[-1].Name", "__source.Items[-1].Name", "string")]
	[InlineData("Items[-2147483648].Name", "__source.Items[-2147483648].Name", "string")]
	[InlineData("Items[0x0].Name", "__source.Items[0x0].Name", "string")]
	[InlineData("Lookup['first'].Name", "__source.Lookup[\"first\"].Name", "string")]
	[InlineData("Lookup['a.b'].Name", "__source.Lookup[\"a.b\"].Name", "string")]
	[InlineData("Lookup['x'].Name", "__source.Lookup[\"x\"].Name", "string")]
	[InlineData("Names[0]", "__source.Names[0]", "string")]
	[InlineData("Items?[0].Name", "__source.Items?[0].Name", "string")]
	[InlineData("Items[0]?.Name", "__source.Items[0]?.Name", "string")]
	[InlineData("Nested[0][1].Name", "__source.Nested[0][1].Name", "string")]
	[InlineData("Nested?[0]?[1]?.Name", "__source.Nested?[0]?[1]?.Name", "string")]
	[InlineData("Array[0].Name", "__source.Array[0].Name", "string")]
	[InlineData("ReadOnlyItems[0].Name", "__source.ReadOnlyItems[0].Name", "string")]
	[InlineData("Second.Children[0].Name", "__source.Second.Children[0].Name", "string")]
	[InlineData("Items[0].Children[1].Name", "__source.Items[0].Children[1].Name", "string")]
	[InlineData("ArrayMargins[0].Top", "__source.ArrayMargins[0].Top", "double")]
	public void IndexedPathsGenerateTypedGetterAndSetter(string expression, string accessor, string type)
	{
		var (result, output) = RunGenerator(CreateXaml(expression, "Entry"), CodeBehind);
		Assert.Empty(result.Diagnostics);
		Assert.Contains($"TypedBinding<global::Test.ViewModel, {type}>", output, StringComparison.Ordinal);
		Assert.Contains($"(__source, __value) => {accessor} = __value,", output, StringComparison.Ordinal);
	}

	[Fact]
	public void IndexedStructElementIsCopiedBack()
	{
		var (result, output) = RunGenerator(CreateXaml("Margins[0].Top", "Entry"), CodeBehind);
		Assert.Empty(result.Diagnostics);
		Assert.Contains("var __t0 = __source.Margins[0]; __t0.Top = __value; __source.Margins[0] = __t0;", output, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Name!.Length", "int")]
	[InlineData("Items![0].Name", "string")]
	public void NullForgivingPathsPreserveTheirResultType(string expression, string type)
	{
		var (result, output) = RunGenerator(CreateXaml(expression), CodeBehind);
		Assert.Empty(result.Diagnostics);
		Assert.Contains($"TypedBinding<global::Test.ViewModel, {type}>", output, StringComparison.Ordinal);
	}

	[Fact]
	public void IndexedPathsGenerateHotReloadGetterSetterAndListeners()
	{
		using var harness = new XamlHotReloadTestHarness(nameof(IndexedPathsGenerateHotReloadGetterSetterAndListeners), "Test.TestPage", CodeBehind);
		var generations = harness.Generate(CreateXaml("Name", "Entry"), CreateXaml("Lookup['first'].Name", "Entry"));
		var update = generations[1].UpdateComponentSource;
		Assert.Contains("TypedBinding<global::Test.ViewModel, string>", update, StringComparison.Ordinal);
		Assert.Contains("(__source, __value) => __source.Lookup[\"first\"].Name = __value,", update, StringComparison.Ordinal);
		Assert.Contains("\"Item[first]\"", update, StringComparison.Ordinal);
	}

	[Fact]
	public void NullConditionalIndexedStructElementIsGuardedAndCopiedBack()
	{
		var (result, output) = RunGenerator(CreateXaml("Margins?[0].Top", "Entry"), CodeBehind);
		Assert.Empty(result.Diagnostics);
		Assert.Contains("TypedBinding<global::Test.ViewModel, double>", output, StringComparison.Ordinal);
		Assert.Contains("is { } __result ? (__result, true) : (default, false)", output, StringComparison.Ordinal);
		Assert.Contains("if (__source.Margins is not { } __owner1) return;", output, StringComparison.Ordinal);
		Assert.Contains("var __t0 = __owner1[0]; __t0.Top = __value; __owner1[0] = __t0;", output, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("ReadOnly[0]", "MAUIX2010", "string")]
	[InlineData("ReadOnlyLookup['first']", "MAUIX2010", "string")]
	[InlineData("Items[0].ReadOnlyName", "MAUIX2010", "string")]
	[InlineData("ReadOnlyMargins[0].Top", "MAUIX2018", "double")]
	public void ReadOnlyIndexedPathReportsNormalSetterDiagnostic(string expression, string diagnosticId, string type)
	{
		var (result, output) = RunGenerator(CreateXaml(expression, "Entry"), CodeBehind);
		Assert.Single(result.Diagnostics, diagnostic => diagnostic.Id == diagnosticId);
		Assert.DoesNotContain("= __value", output, StringComparison.Ordinal);
		Assert.Contains($"TypedBinding<global::Test.ViewModel, {type}>", output, StringComparison.Ordinal);
	}

	[Fact]
	public void ComputedIndicesRemainOneWayWithoutFabricatedMemberHandlers()
	{
		var (result, output) = RunGenerator(CreateXaml("Items[Count].Name", "Entry"), CodeBehind);
		Assert.Single(result.Diagnostics, diagnostic => diagnostic.Id == "MAUIX2010");
		Assert.Contains("__listeners.Listen(__source, \"Items\");", output, StringComparison.Ordinal);
		Assert.Contains("__listeners.Listen(__source, \"Count\");", output, StringComparison.Ordinal);
		Assert.DoesNotContain("__listeners.Listen(__source, \"Name\");", output, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("(Items)[0].Name", "Name")]
	[InlineData("GetItems()[0].Name + Count", "Count")]
	public void IndexedListenerReceiversCompile(string expression, string observedProperty)
	{
		var (result, output) = RunGenerator(CreateXaml(expression), CodeBehind);
		Assert.Empty(result.Diagnostics);
		Assert.DoesNotContain("__source[0]", output, StringComparison.Ordinal);
		Assert.Matches($"__listeners\\.Listen\\(__\\w+, \"{observedProperty}\"\\);", output);
	}

	[Theory]
	[InlineData("Date?.TimeOfDay.TotalSeconds", "try { _ = __source.Date?.TimeOfDay; }")]
	[InlineData("(Date?.TimeOfDay).Value.TotalSeconds", "try { _ = __source.Date; }")]
	public void ConditionalListenerReceiversCompile(string expression, string expectedListener)
	{
		var (result, output) = RunGenerator(CreateXaml(expression), CodeBehind);
		Assert.Empty(result.Diagnostics);
		Assert.Contains(expectedListener, output, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Name")]
	[InlineData("Value")]
	[InlineData("HasValue")]
	public void ParenthesizedConditionalIndexerStillObservesItemChanges(string property)
	{
		var (result, output) = RunGenerator(CreateXaml($"(Items?[0]).{property}"), CodeBehind);
		Assert.Empty(result.Diagnostics);
		Assert.Matches($"__listeners\\.Listen\\(__part\\d+, \"{property}\"\\);", output);
	}

	[Theory]
	[InlineData("(NullableDates?[0]).Value.Year")]
	[InlineData("(NullableDates?[0]).HasValue")]
	public void ParenthesizedConditionalIndexerPreservesLiftedNullableAccess(string expression)
	{
		var (result, output) = RunGenerator(CreateXaml(expression), CodeBehind);
		Assert.Empty(result.Diagnostics);
		Assert.DoesNotContain("= __source.NullableDates?[0].Value", output, StringComparison.Ordinal);
	}

	[Fact]
	public void IndexerNotificationsUseTheDeclaredMetadataName()
	{
		const string namedIndexer =
"""
namespace Test
{
	public class NamedItems : System.ComponentModel.INotifyPropertyChanged
	{
		[System.Runtime.CompilerServices.IndexerName("Entry")]
		public Item this[int index] { get => new Item(); set { } }
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
	}
}
""";
		var code = CodeBehind.Replace("System.Collections.ObjectModel.ObservableCollection<Item>", "NamedItems", StringComparison.Ordinal) + namedIndexer;
		var (result, output) = RunGenerator(CreateXaml("Items[0].Name"), code);
		Assert.Empty(result.Diagnostics);
		Assert.Contains("__listeners.Listen(__part1, \"Entry\");", output, StringComparison.Ordinal);
		Assert.Contains("__listeners.Listen(__part2, \"Entry[0]\");", output, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(@"\u0085", "\u0085")]
	[InlineData(@"\u2028", "\u2028")]
	[InlineData(@"\u2029", "\u2029")]
	public void IndexedListenerPreservesEscapedNewlineKey(string escapedKey, string key)
	{
		const string notifyingLookup =
"""
namespace Test
{
	public class NotifyingLookup : System.ComponentModel.INotifyPropertyChanged
	{
		public Item this[string key] => new Item();
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
	}
}
""";
		var code = CodeBehind.Replace("System.Collections.Generic.Dictionary<string, Item>", "NotifyingLookup", StringComparison.Ordinal) + notifyingLookup;
		var (result, output) = RunGenerator(CreateXaml($"Lookup['{escapedKey}'].Name"), code);
		Assert.Empty(result.Diagnostics);
		var cancellationToken = TestContext.Current.CancellationToken;
		var listenerNames = CSharpSyntaxTree.ParseText(output!, cancellationToken: cancellationToken).GetRoot(cancellationToken).DescendantNodes()
			.OfType<InvocationExpressionSyntax>()
			.Where(invocation => invocation.Expression.ToString() == "__listeners.Listen")
			.Select(invocation => ((LiteralExpressionSyntax)invocation.ArgumentList.Arguments[1].Expression).Token.ValueText);
		Assert.Contains($"Item[{key}]", listenerNames);
	}

	[Fact]
	public void IndexerOverloadBindsOnTheConcreteReceiver()
	{
		const string collection =
"""
namespace Test
{
	public class Values : System.Collections.Generic.IReadOnlyList<string>, INotifyPropertyChanged
	{
		[System.Runtime.CompilerServices.IndexerName("Number")]
		public string this[object index] => "";
		[System.Runtime.CompilerServices.IndexerName("Number")]
		public int this[long index] { get => 42; set { } }
		string System.Collections.Generic.IReadOnlyList<string>.this[int index] => "";
		public int Count => 1;
		public System.Collections.Generic.IEnumerator<string> GetEnumerator() { yield return ""; }
		System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
		public event PropertyChangedEventHandler? PropertyChanged;
	}
}
""";
		var code = CodeBehind.Replace("System.Collections.Generic.List<string> Names", "Values Names", StringComparison.Ordinal) + collection;
		var (result, output) = RunGenerator(CreateXaml("Names[0]", "Entry"), code);
		Assert.Empty(result.Diagnostics);
		Assert.Contains("TypedBinding<global::Test.ViewModel, int>", output, StringComparison.Ordinal);
		Assert.Contains("__source.Names[0] = __value", output, StringComparison.Ordinal);
		Assert.Contains("\"Number[0]\"", output, StringComparison.Ordinal);
	}

	[Fact]
	public void IndexedPathObservesCollectionReplacementIndexerAndElement()
	{
		AssertSubscriber("{= Items[0].Name}", 4,
			"__listeners.Listen(__source, \"Items\");",
			"object? __part1;",
			"try { __part1 = __source.Items; } catch (global::System.Exception) { __part1 = null; }",
			"__listeners.Listen(__part1, \"Item\");",
			"object? __part2;",
			"try { __part2 = __source.Items; } catch (global::System.Exception) { __part2 = null; }",
			"__listeners.Listen(__part2, \"Item[0]\");",
			"object? __part3;",
			"try { __part3 = __source.Items?[0]; } catch (global::System.Exception) { __part3 = null; }",
			"__listeners.Listen(__part3, \"Name\");");
	}

	[Theory]
	[InlineData("Items[0].Name", "Items", false)]
	[InlineData("Items?[0]?.Name", "Items", false)]
	[InlineData("Lookup['first'].Name", "Lookup", false)]
	[InlineData("Items[0].Name", "Items", true)]
	[InlineData("Lookup[first].Name", "Lookup", true)]
	public void IndexedBindingsTrackChangesAndWriteBackAtRuntime(string expression, string collectionProperty, bool compiledBinding)
	{
		const string runtimeTypes =
"""
namespace Test
{
	public class NotifyingCollection : System.Collections.ObjectModel.ObservableCollection<Item>
	{
		public Item this[string key] { get => this[0]; set => this[0] = value; }
		public void Notify(string property) => OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(property));
	}
}
""";
		var code = CodeBehind.Replace("System.Collections.ObjectModel.ObservableCollection<Item>", "NotifyingCollection", StringComparison.Ordinal)
			.Replace("System.Collections.Generic.Dictionary<string, Item>", "NotifyingCollection", StringComparison.Ordinal)
			.Replace("dynamic?", "object?", StringComparison.Ordinal)
			.Replace("[XamlProcessing(XamlInflator.SourceGen)]", "", StringComparison.Ordinal) + runtimeTypes;
		var compilation = SourceGeneratorDriver.CreateMauiCompilation($"ExpressionIndexers_{Guid.NewGuid():N}")
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation,
			new AdditionalXamlFile(Path.Combine(Environment.CurrentDirectory, "Test.xaml"), CreateXaml(expression, "Entry", compiledBinding)));
		Assert.Empty(result.Diagnostics);
		using var stream = new MemoryStream();
		var emitted = compilation.AddSyntaxTrees(result.GeneratedTrees).Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
		var assembly = Assembly.Load(stream.ToArray());
		var page = Assert.IsAssignableFrom<ContentPage>(Activator.CreateInstance(assembly.GetType("Test.TestPage")!));
		dynamic vm = Activator.CreateInstance(assembly.GetType("Test.ViewModel")!)!;
		dynamic item = Activator.CreateInstance(assembly.GetType("Test.Item")!)!;
		item.Name = "initial";
		dynamic collection = vm.GetType().GetProperty(collectionProperty).GetValue(vm);
		collection.Add(item);
		page.BindingContext = vm;
		var entry = Assert.IsType<Entry>(page.Content);
		Assert.Equal("initial", entry.Text);

		item.Name = "changed";
		item.Notify("Name");
		Assert.Equal("changed", entry.Text);
		entry.Text = "written back";
		Assert.Equal("written back", (string)item.Name);

		foreach (var notification in new[] { "Item", "Item[]", collectionProperty == "Items" ? "Item[0]" : "Item[first]" })
		{
			item.Name = notification;
			collection.Notify(notification);
			Assert.Equal(notification, entry.Text);
		}

		dynamic replacement = Activator.CreateInstance(assembly.GetType("Test.Item")!)!;
		replacement.Name = "replacement";
		collection[0] = replacement;
		Assert.Equal("replacement", entry.Text);
		item.Name = "detached";
		item.Notify("Name");
		Assert.Equal("replacement", entry.Text);

		dynamic newCollection = Activator.CreateInstance(assembly.GetType("Test.NotifyingCollection")!)!;
		newCollection.Add(item);
		vm.GetType().GetProperty(collectionProperty).SetValue(vm, newCollection);
		vm.Notify(collectionProperty);
		Assert.Equal("detached", entry.Text);
		entry.Text = "new collection";
		Assert.Equal("new collection", (string)item.Name);
		Assert.Equal("replacement", (string)replacement.Name);
		if (expression.Contains('?', StringComparison.Ordinal))
		{
			vm.GetType().GetProperty(collectionProperty).SetValue(vm, null);
			vm.Notify(collectionProperty);
			Assert.Null(entry.Text);
			entry.Text = "ignored while null";
			vm.GetType().GetProperty(collectionProperty).SetValue(vm, newCollection);
			vm.Notify(collectionProperty);
			Assert.Equal("new collection", entry.Text);
		}
	}

	static string CreateXaml(string expression, string control = "Label", bool compiledBinding = false) =>
$$"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:test="clr-namespace:Test"
	x:Class="Test.TestPage" x:DataType="test:ViewModel">
	<{{control}} Text="{{(compiledBinding ? "{Binding " + expression + "}" : "{= " + expression + "}")}}" />
</ContentPage>
""";

	void AssertSubscriber(string expression, int listenerCount, params string[] statements)
	{
		var xaml =
$$"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:test="clr-namespace:Test"
	x:Class="Test.TestPage"
	x:DataType="test:ViewModel">
	<Label Text="{{expression}}" />
</ContentPage>
""";

		var (result, output) = RunGenerator(xaml, CodeBehind);
		Assert.Empty(result.Diagnostics);
		Assert.NotNull(output);

		var lines = output!.Split('\n').Select(static line => line.Trim()).ToList();
		var start = lines.FindIndex(static line => line.EndsWith("ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners __listeners) =>", StringComparison.Ordinal));
		Assert.True(start > 0, "The binding has no subscriber.");
		Assert.Equal($"{listenerCount},", lines[start - 1]);
		Assert.Equal("{", lines[start + 1]);

		var end = lines.IndexOf("}));", start);
		Assert.Equal(new[] { "if (__source is null) return;" }.Concat(statements), lines.Skip(start + 2).Take(end - start - 2));
	}
}
