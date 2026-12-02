using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;
using Microsoft.Maui.Dispatching;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

// The subscriber of an expression binding reads the objects that the handlers of the legacy constructor read,
// but observes every member chain independently, also when an object of another chain is null or a member throws.
public class CSharpExpressionListenersTests : SourceGenXamlInitializeComponentTestBase
{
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
		public string Describe() => Name;
		public event PropertyChangedEventHandler? PropertyChanged;
	}

	public class ViewModel : INotifyPropertyChanged
	{
		public Item? First { get; set; }
		public Item Second { get; set; } = new Item();
		public System.DateTime? Date { get; set; }
		public int Count { get; set; }
		public string Name { get; set; } = "";
		public dynamic? Dynamic { get; set; }
		public string Format(string? first, string? second) => first + second;
		public Item Pick(string? first, string? second) => Second;
		public Item ReadItem() => Second;
		public event PropertyChangedEventHandler? PropertyChanged;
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

	[Fact]
	public void MethodArgumentsObserveIndependentPaths()
	{
		AssertSubscriber("{= Format(First.Name, Second.Name)}", 5,
			"__listeners.Listen(__source, \"First\");",
			"object? __part1;",
			"try { __part1 = __source.First; } catch (global::System.Exception) { __part1 = null; }",
			"__listeners.Listen(__part1, \"Name\");",
			"__listeners.Listen(__source, \"Second\");",
			"object? __part2;",
			"try { __part2 = __source.Second; } catch (global::System.Exception) { __part2 = null; }",
			"__listeners.Listen(__part2, \"Name\");",
			"__listeners.Listen(__source, \"Format\");");
	}

	[Theory]
	[InlineData("{= Format(First?.Name, Second?.Name)}")]
	[InlineData("{= Format(First?.Name, First?.Name) + Format(Second?.Name, '')}")]
	public void ConditionalMethodArgumentsObserveReceiversAndLeaves(string expression)
	{
		// Name also exists on ViewModel, but the leaves belong to the arguments, not to the root.
		AssertSubscriber(expression, 5,
			"__listeners.Listen(__source, \"First\");",
			"object? __part1;",
			"try { __part1 = __source.First; } catch (global::System.Exception) { __part1 = null; }",
			"__listeners.Listen(__part1, \"Name\");",
			"__listeners.Listen(__source, \"Second\");",
			"object? __part2;",
			"try { __part2 = __source.Second; } catch (global::System.Exception) { __part2 = null; }",
			"__listeners.Listen(__part2, \"Name\");",
			"__listeners.Listen(__source, \"Format\");");
	}

	[Theory]
	[InlineData("{= Format(First?.Name, Second?.Name)}")]
	[InlineData("{Binding Path='Format(First?.Name, Second?.Name)'}")]
	[InlineData("{= Pick(First?.Name, Second?.Name).Name}")]
	[InlineData("{Binding Path='Pick(First?.Name, Second?.Name).Name'}")]
	[InlineData("{= Second.Pick(First?.Name, Second?.Name).Name}")]
	[InlineData("{Binding Path='Second.Pick(First?.Name, Second?.Name).Name'}")]
	[InlineData("{= Pick&lt;int&gt;(First?.Name, Second?.Name).Name}")]
	[InlineData("{Binding Path='Pick&lt;int&gt;(First?.Name, Second?.Name).Name'}")]
	[InlineData("{= Pick(Items[0]?.Name, Second?.Name).Name}")]
	[InlineData("{Binding Path='Pick(Items[0]?.Name, Second?.Name).Name'}")]
	public void ArgumentChangesRefreshAndRewireGeneratedBinding(string expression)
	{
		var xaml = $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:test="clr-namespace:Test"
			             x:Class="Test.TestPage" x:DataType="test:Model">
			    <Label Text="{{expression}}" />
			</ContentPage>
			""";
		const string code = """
			#nullable enable
			using System.ComponentModel;
			using Microsoft.Maui.Controls;
			namespace Test;
			public class Model : INotifyPropertyChanged
			{
				public Model? First { get; set; }
				public Model? Second { get; set; }
				public Model?[] Items => new[] { First };
				public string Name { get; set; } = "";
				public string Format(string? first, string? second) => first + ":" + second;
				public Model Pick(string? first, string? second) => new Model { Name = Format(first, second) };
				public Model Pick<T>(string? first, string? second) => Pick(first, second);
				public event PropertyChangedEventHandler? PropertyChanged;
				public void Raise(string property)
				{
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
					if (property == "First")
						PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Items"));
				}
			}
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
				public static string?[] Run()
				{
					var first = new Model { Name = "A" };
					var second = new Model { Name = "en" };
					var source = new Model { First = first, Second = second };
					var page = new TestPage { BindingContext = source };
					var label = (Label)page.Content;
					var values = new string?[8];
					values[0] = label.Text;
					first.Name = "B"; first.Raise("Name"); values[1] = label.Text;
					second.Name = "fr"; second.Raise("Name"); values[2] = label.Text;
					source.First = null; source.Raise("First"); values[3] = label.Text;
					second.Name = "de"; second.Raise("Name"); values[4] = label.Text;
					source.First = new Model { Name = "C" }; source.Raise("First"); values[5] = label.Text;
					first.Name = "Detached"; first.Raise("Name"); values[6] = label.Text;
					label.RemoveBinding(Label.TextProperty);
					second.Name = "Removed"; second.Raise("Name"); values[7] = label.Text;
					return values;
				}
			}
			""";
		Assert.Equal(["A:en", "B:en", "B:fr", ":fr", ":de", "C:de", "C:de", "C:de"], RunGeneratedScenario(xaml, code));
	}

	[Theory]
	[InlineData("a&gt;b", "a>b")]
	[InlineData("a&lt;b", "a<b")]
	[InlineData("a//b", "a//b")]
	public void CompiledBindingUsesLiteralDictionaryKeyAndObservesTheLeaf(string xamlKey, string key)
	{
		var values = RunGeneratedScenario(BindingXaml($"{{Binding Path='Data[{xamlKey}].Name'}}"), $$"""
			using System.Collections.Generic;
			using Microsoft.Maui.Controls;
			namespace Test;
			public class Model
			{
				public Dictionary<string, Item> Data { get; } = new() { ["{{key}}"] = new Item() };
			}
			public class Item : BindableObject
			{
				public string Name { get; private set; } = "Before";
				public void Rename() { Name = "After"; OnPropertyChanged(nameof(Name)); }
			}
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
				public static string?[] Run()
				{
					var source = new Model();
					var page = new TestPage { BindingContext = source };
					var label = (Label)page.Content;
					var before = label.Text;
					source.Data["{{key}}"].Rename();
					return new[] { before, label.Text };
				}
			}
			""");
		Assert.Equal(["Before", "After"], values);
	}

	[Theory]
	[InlineData("Items[0].Name", "Items[0] = replacement;")]
	[InlineData("Custom[0].Name", "Custom.Replace(replacement);")]
	[InlineData("Custom?[0].Name", "Custom.Replace(replacement);")]
	[InlineData("First?.Children[0].Name", "First!.ReplaceChildren(replacement);")]
	[InlineData("First?.ReadItem().Name", "First!.ReplaceItem(replacement);")]
	public void ArgumentOwnerNotificationRewiresTheLeaf(string path, string replace)
	{
		var values = RunGeneratedScenario(BindingXaml($"{{= Format({path})}}"), $$"""
			#nullable enable
			using System.Collections.ObjectModel;
			using System.Runtime.CompilerServices;
			using Microsoft.Maui.Controls;
			namespace Test;
			public class Item : BindableObject
			{
				public Item(string name) => Name = name;
				public string Name { get; private set; }
				public void Rename(string value) { Name = value; OnPropertyChanged(nameof(Name)); }
			}
			public class CustomItems : BindableObject
			{
				Item _item;
				public CustomItems(Item item) => _item = item;
				[IndexerName("Entry")]
				public Item this[int index] => _item;
				public void Replace(Item item) { _item = item; OnPropertyChanged("Entry[0]"); }
			}
			public class Holder : BindableObject
			{
				Item _item;
				public Holder(Item item) { _item = item; Children = [item]; }
				public Item[] Children { get; private set; }
				public Item ReadItem() => _item;
				public void ReplaceChildren(Item item) { Children = [item]; OnPropertyChanged(nameof(Children)); }
				public void ReplaceItem(Item item) { _item = item; OnPropertyChanged(nameof(ReadItem)); }
			}
			public class Model
			{
				public Model(Item item) { Items = [item]; Custom = new(item); First = new(item); }
				public ObservableCollection<Item> Items { get; }
				public CustomItems Custom { get; }
				public Holder? First { get; }
				public string? Format(string? name) => name;
				public void Replace(Item replacement) { {{replace}} }
			}
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
				public static string?[] Run()
				{
					var original = new Item("A");
					var source = new Model(original);
					var page = new TestPage { BindingContext = source };
					var label = (Label)page.Content;
					var initial = label.Text;
					original.Rename("B");
					var firstChange = label.Text;
					var replacement = new Item("C");
					source.Replace(replacement);
					var afterReplacement = label.Text;
					replacement.Rename("D");
					return new[] { initial, firstChange, afterReplacement, label.Text };
				}
			}
			""");
		Assert.Equal(["A", "B", "C", "D"], values);
	}

	static string BindingXaml(string expression) => $$"""
		<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
		             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
		             xmlns:test="clr-namespace:Test"
		             x:Class="Test.TestPage" x:DataType="test:Model">
		    <Label Text="{{expression}}" />
		</ContentPage>
		""";

	static string?[] RunGeneratedScenario(string xaml, string code)
	{
		var compilation = SourceGeneratorDriver.CreateMauiCompilation($"ArgumentDependencies_{Guid.NewGuid():N}")
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation,
			new AdditionalXamlFile(Path.Combine(Environment.CurrentDirectory, "Test.xaml"), xaml));
		Assert.Empty(result.Diagnostics);
		using var stream = new MemoryStream();
		var emitted = compilation.AddSyntaxTrees(result.GeneratedTrees).Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
		var assembly = Assembly.Load(stream.ToArray());
		var previous = DispatcherProvider.Current;
		DispatcherProvider.SetCurrent(new ImmediateDispatcher());
		try
		{
			return Assert.IsType<string?[]>(assembly.GetType("Test.TestPage")!.GetMethod("Run")!.Invoke(null, null));
		}
		finally
		{
			DispatcherProvider.SetCurrent(previous);
		}
	}

	sealed class ImmediateDispatcher : IDispatcherProvider, IDispatcher
	{
		public IDispatcher GetForCurrentThread() => this;
		public bool IsDispatchRequired => false;
		public bool Dispatch(Action action) { action(); return true; }
		public bool DispatchDelayed(TimeSpan delay, Action action) => throw new NotSupportedException();
		public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
	}

	[Fact]
	public void MethodArgumentsAndReturnedPropertiesAreObservedTogether()
	{
		AssertSubscriber("{= Pick(First.Name, Second.Name).Name}", 6,
			"__listeners.Listen(__source, \"Pick\");",
			"object? __part1;",
			"try { __part1 = __source.Pick(__source.First.Name, __source.Second.Name); } catch (global::System.Exception) { __part1 = null; }",
			"__listeners.Listen(__part1, \"Name\");",
			"__listeners.Listen(__source, \"First\");",
			"object? __part2;",
			"try { __part2 = __source.First; } catch (global::System.Exception) { __part2 = null; }",
			"__listeners.Listen(__part2, \"Name\");",
			"__listeners.Listen(__source, \"Second\");",
			"object? __part3;",
			"try { __part3 = __source.Second; } catch (global::System.Exception) { __part3 = null; }",
			"__listeners.Listen(__part3, \"Name\");");
	}

	[Fact]
	public void MethodCallIsRefreshedByNotificationNamedAfterTheMethod()
	{
		// Like WinUI x:Bind function bindings and compiled SetBinding lambdas.
		AssertSubscriber("{= ReadItem()}", 1,
			"__listeners.Listen(__source, \"ReadItem\");");
	}

	[Fact]
	public void MemberOfMethodResultIsObservedOnTheResult()
	{
		AssertSubscriber("{= ReadItem().Name}", 2,
			"__listeners.Listen(__source, \"ReadItem\");",
			"object? __part1;",
			"try { __part1 = __source.ReadItem(); } catch (global::System.Exception) { __part1 = null; }",
			"__listeners.Listen(__part1, \"Name\");");
	}

	[Fact]
	public void MethodCallOnMemberIsObservedOnTheMember()
	{
		AssertSubscriber("{= Second.Describe()}", 2,
			"__listeners.Listen(__source, \"Second\");",
			"object? __part1;",
			"try { __part1 = __source.Second; } catch (global::System.Exception) { __part1 = null; }",
			"__listeners.Listen(__part1, \"Describe\");");
	}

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
