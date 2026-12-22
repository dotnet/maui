using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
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
		public string Describe() => Name;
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
		public string Format(string? first, string? second) => first + second;
		public Item Pick(string? first, string? second) => Second;
		public Item ReadItem() => Second;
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

	[Theory]
	[InlineData("Dynamic.Name")]
	[InlineData("Dynamic?.Child.Name")]
	[InlineData("Child?.Dynamic.Name")]
	[InlineData("Dynamic.GetName()")]
	[InlineData("Dynamic.GetName(0)")]
	[InlineData("Dynamic.GetByteName(0)")]
	[InlineData("Dynamic.GetNullableName(null)")]
	[InlineData("Dynamic.GetName(Argument)")]
	[InlineData("Dynamic[0]")]
	[InlineData("Dynamic[DynamicArgument]")]
	[InlineData("Dynamic[DynamicArgument, 0]")]
	[InlineData("Child?.Dynamic.GetName(Argument)")]
	[InlineData("Callback()")]
	[InlineData("Callback(Argument)")]
	[InlineData("TypedCallback.Invoke(Argument)")]
	public void DynamicMemberUsesFallbackOnlyWhenItsReceiverIsNull(string expression)
	{
		var checkMissingChild = expression == "Dynamic?.Child.Name" ? "true" : "false";
		var callbackType = expression == "Callback(Argument)" ? "Func<int, string>" : "Func<string>";
		var code = $$"""
			#nullable enable
			using System;
			using Microsoft.Maui.Controls;
			namespace Test;
			public class Model
			{
				public Model Child => this;
				public dynamic? Dynamic { get; init; }
				public dynamic? Callback => Dynamic is Item item ? ({{callbackType}})item.GetName : null;
				public Func<int, string>? TypedCallback => Dynamic is Item item ? item.GetName : null;
				public int Argument => FailArgument ? throw new InvalidOperationException("argument") : 0;
				public dynamic DynamicArgument => FailArgument ? throw new InvalidOperationException("argument") : (byte)0;
				public bool FailArgument { get; init; }
			}
			public class Item
			{
				public bool Throw { get; init; }
				public Item? Child => MissingChild ? null : this;
				public bool MissingChild { get; init; }
				public string Name => Throw ? throw new InvalidOperationException("accessor") : "live";
				public string GetName() => Name;
				public string GetName(int value) => Name;
				public string GetByteName(byte value) => Name;
				public string GetNullableName(string? value) => Name;
				public string this[byte index] => Name;
				public string this[long index] => "wrong overload";
				public string this[byte index, byte other] => Name;
				public string this[byte index, long other] => "wrong overload";
			}
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
				public static string?[] Run()
				{
					var page = new TestPage { BindingContext = new Model() };
					var label = (Label)page.Content;
					var missing = label.Text;
					if ({{checkMissingChild}})
					{
						page.BindingContext = new Model { Dynamic = new Item { MissingChild = true } };
						missing = label.Text;
					}
					page.BindingContext = new Model { Dynamic = new Item() };
					var present = label.Text;
					try { page.BindingContext = new Model { Dynamic = new Item { Throw = true } }; }
					catch (InvalidOperationException ex)
					{
						try { page.BindingContext = new Model { FailArgument = true }; }
						catch (InvalidOperationException argument) { return [missing, present, ex.Message, argument.Message]; }
						return [missing, present, ex.Message];
					}
					return [missing, present, "exception was swallowed"];
				}
			}
			""";
		string?[] expected = expression.Contains("Argument", StringComparison.Ordinal)
			? [null, "live", "accessor", "argument"]
			: [null, "live", "accessor"];
		Assert.Equal(expected, RunGeneratedScenario(BindingXaml($"{{= {expression}}}"), code, usesDynamic: true));
	}

	[Fact]
	public void ExtensionBlockMethodCanHandleNullReceiver()
	{
		var values = RunGeneratedScenario(BindingXaml("{= Child.Caption()}"), """
			#nullable enable
			using Microsoft.Maui.Controls;
			namespace Test;
			public class Model
			{
				public Model? Child { get; init; }
				public string Name => "live";
			}
			public static class ModelExtensions
			{
				extension(Model? child)
				{
					public string Caption() => child?.Name ?? "none";
				}
			}
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
				public static string?[] Run()
				{
					var page = new TestPage { BindingContext = new Model() };
					var label = (Label)page.Content;
					var missing = label.Text;
					page.BindingContext = new Model { Child = new Model() };
					return [missing, label.Text];
				}
			}
			""");
		Assert.Equal(["none", "live"], values);
	}

	[Theory]
	[InlineData("ref")]
	[InlineData("out")]
	public void DynamicCallAcceptsDynamicReferenceField(string modifier)
	{
		var values = RunGeneratedScenario(BindingXaml($"{{= Dynamic.Store({modifier} Value)}}"), $$"""
			using Microsoft.Maui.Controls;
			namespace Test;
			public class Model
			{
				public dynamic Dynamic { get; init; }
				public dynamic Value;
				public string Store({{modifier}} object value) { value = "updated"; return "live"; }
			}
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
				public static string?[] Run()
				{
					var page = new TestPage { BindingContext = new Model() };
					var label = (Label)page.Content;
					var fallback = label.Text;
					var source = new Model { Dynamic = new Model() };
					page.BindingContext = source;
					return [fallback, label.Text, (string)source.Value];
				}
			}
			""", usesDynamic: true);
		Assert.Equal([null, "live", "updated"], values);
	}

	[Theory]
	[InlineData("ref", "Values[Index]")]
	[InlineData("out", "Values[Index]")]
	[InlineData("ref", "Owner.Value")]
	[InlineData("out", "Owner.Value")]
	[InlineData("ref", "Owner.Value", "dynamic", "object")]
	[InlineData("out", "Owner.Value", "dynamic", "object")]
	public void DynamicCallEvaluatesComputedReferenceBeforeCheckingNullReceiver(string modifier, string location, string fieldType = "int", string parameterType = "int")
	{
		var storedLocation = location == "Values[Index]" ? "Values[0]" : "Value";
		var code = $$"""
			using System;
			using Microsoft.Maui.Controls;
			namespace Test;
			public class Model
			{
				// Count the location reads after capturing the receiver, not the subscription walk.
				public dynamic Dynamic { get { LocationReads = 0; return field; } init; }
				public int[] Values { get; } = [0];
				public {{fieldType}} Value;
				public int LocationReads;
				public bool Throw { get; init; }
				public int Index { get { ReadLocation(); return 0; } }
				public Model Owner { get { ReadLocation(); return this; } }
				void ReadLocation()
				{
					LocationReads++;
					if (Throw)
						throw new InvalidOperationException("location");
				}
				public string Store({{modifier}} {{parameterType}} value) { value = 7; return "live"; }
			}
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
				public static string[] Run()
				{
					var missingSource = new Model();
					var page = new TestPage { BindingContext = missingSource };
					var missing = ((Label)page.Content).Text;
					var source = new Model { Dynamic = new Model() };
					page.BindingContext = source;
					var live = ((Label)page.Content).Text;
					var stored = source.{{storedLocation}};
					try { page.BindingContext = new Model { Throw = true }; }
					catch (InvalidOperationException ex)
					{
						return [missing, live, ((object)stored).ToString(), ex.Message,
							missingSource.LocationReads.ToString(), source.LocationReads.ToString()];
					}
					return [missing, live, ((object)stored).ToString(), "exception was swallowed"];
				}
			}
			""";
		Assert.Equal([null, "live", "7", "location", "1", "1"],
			RunGeneratedScenario(BindingXaml($"{{= Dynamic.Store({modifier} {location})}}"), code, usesDynamic: true));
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
	[InlineData("text", "0")]
	[InlineData("__mauiArgumentUnavailable", "0")]
	[InlineData("__mauiBindingReceiver0", "Child.Read(0)")]
	[InlineData("@__mauiArgumentUnavailable", "0")]
	[InlineData("__mauiArg0", "0")]
	[InlineData("@__mauiArg0", "0")]
	[InlineData("__MauiMissingTypeReceiver", "0")]
	[InlineData("@__MauiMissingTypeReceiver", "0")]
	[InlineData("__MauiCheckArgumentReceiver", "Child.Number")]
	[InlineData("__MauiCheckRefArgument0", "ref Number")]
	[InlineData("__MauiCheckConvertedArgument0", "Value")]
	[InlineData("__MauiMissingTypeReceiver", "ref Number")]
	[InlineData("__MauiMissingTypeReceiver", "Value")]
	public void InstanceCallPreservesOutVariableScope(string local, string argument)
	{
		const string code = """
			using Microsoft.Maui.Controls;
			namespace Test;
			public struct Token
			{
				public static implicit operator int(Token _) => 0;
			}
			public class Model
			{
				public Model Child { get; set; }
				public int Number;
				public Token Value => default;
				public int Read(int value) => value;
				public string Format(out string text, ref int value) => Format(out text, value);
				public string Format(out string text, int value)
				{
					text = "out";
					return value.ToString();
				}
			}
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
				public static string?[] Run()
				{
					var page = new TestPage { BindingContext = new Model() };
					var fallback = ((Label)page.Content).Text;
					page.BindingContext = new Model { Child = new Model() };
					return [fallback, ((Label)page.Content).Text];
				}
			}
			""";
		Assert.Equal([null, "0out"], RunGeneratedScenario(BindingXaml($"{{= Child.Format(out var {local}, {argument}) + {local}}}"), code));
	}

	[Theory]
	[InlineData("", "INTERPOLATION", "", false, false, "child: value root")]
	[InlineData("", "INTERPOLATION", "", true, false, null)]
	[InlineData("", "INTERPOLATION", "", true, true, "constructor failed")]
	[InlineData("int prefix, ", "0, INTERPOLATION", "", false, false, "child: value root")]
	[InlineData("int prefix, ", "0, INTERPOLATION", "", true, false, null)]
	[InlineData("int prefix, ", "prefix: 0, value: INTERPOLATION", "", true, true, "constructor failed")]
	[InlineData("", "INTERPOLATION", ", int flags = 0", true, false, null)]
	[InlineData("", "INTERPOLATION", ", int flags = 0", true, true, "constructor failed")]
	public void InstanceCallPreservesReceiverDependentInterpolatedStringHandler(
		string leadingParameter, string arguments, string trailingParameter, bool missing, bool throws, string? expected)
	{
		var code = $$"""
			#nullable enable
			using System;
			using System.Runtime.CompilerServices;
			using Microsoft.Maui.Controls;
			namespace Test;
			[InterpolatedStringHandler]
			public ref struct Handler
			{
				public static int Attempts;
				public static readonly InvalidOperationException Failure = new("constructor failed");
				string _text;
				public Handler(int literalLength, int formattedCount, Model? receiver)
				{
					Attempts++;
					if (receiver is null && {{(throws ? "true" : "false")}})
						throw Failure;
					_text = receiver?.Name ?? "";
				}
				public void AppendLiteral(string value) => _text += value;
				public void AppendFormatted(string value) => _text += value;
				public override string ToString() => _text;
			}
			public class Model
			{
				public Model? Child { get; init; }
				public string Name { get; init; } = "";
				public string Format({{leadingParameter}}[InterpolatedStringHandlerArgument("")] Handler value{{trailingParameter}}) => value.ToString();
			}
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
				public static string?[] Run()
				{
					var page = new TestPage();
					try
					{
						page.BindingContext = new Model { Child = {{(missing ? "null" : "new Model { Name = \"child: \" }")}}, Name = "root" };
					}
					catch (InvalidOperationException exception) when (ReferenceEquals(exception, global::Test.Handler.Failure))
					{
						return [exception.Message, global::Test.Handler.Attempts.ToString()];
					}
					return [((Label)page.Content).Text, global::Test.Handler.Attempts.ToString()];
				}
			}
			""";
		var callArguments = arguments.Replace("INTERPOLATION", "$&quot;value {Name}&quot;", StringComparison.Ordinal);
		Assert.Equal([expected, "1"], RunGeneratedScenario(BindingXaml($"{{= Child.Format({callArguments})}}"), code));
	}

	[Theory]
	[InlineData("Child.Describe(Name)", "__source.Name")]
	[InlineData("Child.Describe(value: Name)", "__source.Name")]
	[InlineData("Child.Describe(Name, expression: 'explicit')", "explicit")]
	[InlineData("Child.DescribeOverload(Name)", "__source.Name")]
	public void InstanceCallPreservesCallerArgumentExpression(string expression, string expected)
	{
		const string code = """
			#nullable enable
			using System.Runtime.CompilerServices;
			using Microsoft.Maui.Controls;
			namespace Test;
			public class Model
			{
				public Model? Child { get; init; }
				public string Name => "value";
				public string Describe(string value, [CallerArgumentExpression("value")] string expression = "") => expression;
				public string DescribeOverload(string value, [CallerArgumentExpression("value")] object? expression = null) => (string)expression!;
				public string DescribeOverload(object value, string expression) => "wrong overload";
			}
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
				public static string?[] Run()
				{
					var page = new TestPage { BindingContext = new Model { Child = new Model() } };
					var present = ((Label)page.Content).Text;
					page.BindingContext = new Model();
					return [present, ((Label)page.Content).Text];
				}
			}
			""";
		Assert.Equal([expected, null], RunGeneratedScenario(BindingXaml($"{{= {expression}}}"), code));
	}

	[Theory]
	[InlineData("Items[0]", "0")]
	[InlineData("Items[index: 0L]", "0L")]
	[InlineData("Items[0, expression: 'explicit']", "explicit")]
	[InlineData("Items?[Child.Index]", "__source.Child.Index")]
	public void IndexerPreservesCallerArgumentExpression(string expression, string expected)
	{
		const string code = """
			#nullable enable
			using System.Runtime.CompilerServices;
			using Microsoft.Maui.Controls;
			namespace Test;
			public class Indexer
			{
				public string this[int index, [CallerArgumentExpression("index")] string expression = ""] => expression;
				public string this[long index, [CallerArgumentExpression("index")] object? expression = null] => (string)expression!;
				public string this[long index, string expression] => "wrong overload";
			}
			public class Model
			{
				public Indexer? Items { get; init; }
				public Model? Child { get; init; }
				public int Index => 0;
			}
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
				public static string?[] Run()
				{
					var page = new TestPage { BindingContext = new Model { Items = new(), Child = new() } };
					var present = ((Label)page.Content).Text;
					page.BindingContext = new Model();
					return [present, ((Label)page.Content).Text];
				}
			}
			""";
		Assert.Equal([expected, null], RunGeneratedScenario(BindingXaml($"{{= {expression}}}"), code));
	}

	[Fact]
	public void LateBoundInstanceCallChecksStaticReceiverAfterArguments()
	{
		const string code = """
			#nullable enable
			using System;
			using Microsoft.Maui.Controls;
			namespace Test;
			public class Model
			{
				public Model? Child { get; init; }
				public bool Throw { get; init; }
				public dynamic Argument => Throw ? throw new NullReferenceException("argument") : "value";
				public string Format(string value, int suffix) => value + suffix;
				public string Format(object value, int suffix) => "wrong overload";
			}
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
				public static string?[] Run()
				{
					var page = new TestPage { BindingContext = new Model { Child = new Model() } };
					var present = ((Label)page.Content).Text;
					page.BindingContext = new Model();
					var fallback = ((Label)page.Content).Text;
					try { page.BindingContext = new Model { Throw = true }; }
					catch (NullReferenceException ex) { return [present, fallback, ex.Message]; }
					return [present, fallback, "exception was swallowed"];
				}
			}
			""";
		Assert.Equal(["value0", null, "argument"], RunGeneratedScenario(BindingXaml("{= Child.Format(Argument, 0)}"), code, usesDynamic: true));
	}

	[Fact]
	public void InstanceCallEvaluatesAnonymousArgumentBeforeCheckingNullReceiver()
	{
		const string code = """
			#nullable enable
			using System;
			using Microsoft.Maui.Controls;
			namespace Test;
			public class Model
			{
				public Model? Child { get; init; }
				public bool Throw { get; init; }
				public string Argument => Throw ? throw new InvalidOperationException("argument") : "value";
				public string Read<T>(T value) => typeof(T) == typeof(object) ? "inference lost" : value!.ToString()!;
			}
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
				public static string?[] Run()
				{
					var page = new TestPage { BindingContext = new Model { Child = new() } };
					var present = ((Label)page.Content).Text;
					page.BindingContext = new Model();
					var fallback = ((Label)page.Content).Text;
					try { page.BindingContext = new Model { Throw = true }; }
					catch (InvalidOperationException ex) { return [present, fallback, ex.Message]; }
					return [present, fallback, "exception was swallowed"];
				}
			}
			""";
		Assert.Equal(["{ Text = value }", null, "argument"],
			RunGeneratedScenario(BindingXaml("{= Child.Read(new { Text = Argument })}"), code));
	}

	[Fact]
	public void InstanceCallPerformsImplicitUserConversionBeforeCheckingNullReceiver()
	{
		const string code = """
			#nullable enable
			using System;
			using Microsoft.Maui.Controls;
			namespace Test;
			public class ArgumentBase
			{
				public bool Throw { get; init; }
				public static implicit operator string(ArgumentBase value)
					=> value.Throw ? throw new InvalidOperationException("conversion") : "converted";
			}
			public class Argument : ArgumentBase
			{
				public static explicit operator string(Argument value) => "wrong conversion";
			}
			public class Model
			{
				public Model? Child { get; init; }
				public Argument Value { get; init; } = new();
				public string Format(string value) => value;
			}
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
				public static string?[] Run()
				{
					var page = new TestPage { BindingContext = new Model { Child = new() } };
					var present = ((Label)page.Content).Text;
					page.BindingContext = new Model();
					var fallback = ((Label)page.Content).Text;
					try { page.BindingContext = new Model { Value = new Argument { Throw = true } }; }
					catch (InvalidOperationException ex) { return [present, fallback, ex.Message]; }
					return [present, fallback, "exception was swallowed"];
				}
			}
			""";
		Assert.Equal(["converted", null, "conversion"], RunGeneratedScenario(BindingXaml("{= Child.Format(Value)}"), code));
	}

	[Fact]
	public void InstanceCallPreservesImplicitConversionDataflowAnnotations()
	{
		const string code = """
			using System;
			using System.Diagnostics.CodeAnalysis;
			using Microsoft.Maui.Controls;
			namespace Test;
			public class Token
			{
				[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)]
				public static implicit operator Type(Token token) => typeof(Model);
			}
			public class Model
			{
				public Model Child { get; init; }
				public Token Value { get; } = new();
				public string Describe([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type type) => type.Name;
			}
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
				public static string[] Run()
					=> [((Label)new TestPage { BindingContext = new Model { Child = new Model() } }.Content).Text];
			}
			""";
		var values = RunGeneratedScenario(BindingXaml("{= Child.Describe(Value)}"), code, tree =>
		{
			var helper = Assert.Single(tree.GetRoot().DescendantNodes().OfType<LocalFunctionStatementSyntax>(),
				local => local.Identifier.ValueText.StartsWith("__MauiCheckConvertedArgument", StringComparison.Ordinal));
			var returnAnnotation = Assert.Single(helper.AttributeLists, list => list.Target?.Identifier.ValueText == "return");
			var parameterAnnotation = Assert.Single(helper.ParameterList.Parameters[0].AttributeLists);
			Assert.Contains("DynamicallyAccessedMemberTypes)512", returnAnnotation.ToString(), StringComparison.Ordinal);
			Assert.Equal(Assert.Single(returnAnnotation.Attributes).ToString(), Assert.Single(parameterAnnotation.Attributes).ToString());
		});
		Assert.Equal(["Model"], values);
	}

	[Theory]
	[InlineData("ref", false, "Values[0]")]
	[InlineData("ref", true, "Values[0]")]
	[InlineData("in", false, "Values[0]")]
	[InlineData("ref", false, "Values.Read()")]
	public void InstanceCallPreservesByRefDataflowAnnotations(string modifier, bool annotateProperty, string argument)
	{
		var code = $$"""
			using System;
			using System.Diagnostics.CodeAnalysis;
			using Microsoft.Maui.Controls;
			namespace Test;
			public class Slots
			{
				[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)]
				static Type type = typeof(Model);
				{{(annotateProperty ? "[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)]" : "")}}
				public ref Type this[int index]
				{
					{{(annotateProperty ? "" : "[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)]")}}
					get => ref type;
				}
				[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)]
				public ref Type Read() => ref type;
			}
			public class Model
			{
				public Model Child { get; init; }
				public Slots Values { get; } = new();
				public string Describe([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] {{modifier}} Type type) => type.Name;
			}
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
				public static string[] Run()
					=> [((Label)new TestPage { BindingContext = new Model { Child = new Model() } }.Content).Text];
			}
			""";
		var values = RunGeneratedScenario(BindingXaml($"{{= Child.Describe({modifier} {argument})}}"), code, tree =>
		{
			var helper = Assert.Single(tree.GetRoot().DescendantNodes().OfType<LocalFunctionStatementSyntax>(),
				local => local.Identifier.ValueText.StartsWith("__MauiCheckRefArgument", StringComparison.Ordinal));
			var returnAnnotation = Assert.Single(helper.AttributeLists, list => list.Target?.Identifier.ValueText == "return");
			var parameterAnnotation = Assert.Single(helper.ParameterList.Parameters[0].AttributeLists);
			Assert.Contains("DynamicallyAccessedMemberTypes)512", returnAnnotation.ToString(), StringComparison.Ordinal);
			Assert.Equal(Assert.Single(returnAnnotation.Attributes).ToString(), Assert.Single(parameterAnnotation.Attributes).ToString());
		});
		Assert.Equal(["Model"], values);
	}

	[Theory]
	[InlineData("Child.Format(Value)", "", "", "value", "0")]
	[InlineData("Child.FormatByRef(Value)", "", "", "value", "0")]
	[InlineData("Child.Format(Value, out _)", ", out string text", "text = value;", "value", "0")]
	[InlineData("Child.Format(Value, out var text) + text", ", out string text", "text = value;", "valuevalue", "0")]
	[InlineData("Child.Format(Value, 0)", ", in int flags", "", "value", "0")]
	[InlineData("Child.Format(Value, Flags)", ", in int flags", "Flags = 2; value += flags;", "value2", "0")]
	[InlineData("Child.Format(Value, in Values[0])", ", in int flags", "", "value", "0")]
	[InlineData("Child.Format(Value, in Flags)", ", in int flags", "", "value", "0")]
	[InlineData("Child.Format(Value, ref Values[0])", ", ref int flags", "flags++;", "value", "1")]
	[InlineData("Child.FormatByRef(Value, ref Values[0])", ", ref int flags", "flags++;", "value", "1")]
	[InlineData("Child.Format(Value, ref ReferenceValues[0])", ", ref int flags", "flags++;", "value", "1")]
	[InlineData("Child.Format(Value, out Values[0])", ", out int flags", "flags = 7;", "value", "7")]
	[InlineData("Child.Format(Value, out ReferenceValues[0])", ", out int flags", "flags = 7;", "value", "7")]
	public void InstanceCallEvaluatesArgumentsBeforeCheckingNullReceiver(
		string expression, string parameter, string assignment, string expectedText, string expectedElement)
	{
		var code = $$"""
			#nullable enable
			using System;
			using Microsoft.Maui.Controls;
			namespace Test;
			public class Model
			{
				public bool HasChild { get; init; }
				public Model? Child => HasChild ? this : null;
				public int[] Values { get; } = [0];
				public int Flags;
				public ReferenceArray ReferenceValues => new(Values);
				public bool Throw { get; init; }
				public string Value => Throw ? throw new InvalidOperationException("argument") : "value";
				public string Format(string value{{parameter}}) { {{assignment}} return value; }
				string _text = "";
				public ref string FormatByRef(string value{{parameter}}) { {{assignment}} _text = value; return ref _text; }
			}
			public class ReferenceArray(int[] values)
			{
				public ref int this[int index] => ref values[index];
			}
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
				public static string?[] Run()
				{
					var page = new TestPage { BindingContext = new Model() };
					var label = (Label)page.Content;
					var fallback = label.Text;
					var live = new Model { HasChild = true };
					page.BindingContext = live;
					var text = label.Text;
					try { page.BindingContext = new Model { Throw = true }; }
					catch (InvalidOperationException ex) { return [fallback, text, live.Values[0].ToString(), ex.Message]; }
					return [fallback, text, live.Values[0].ToString(), "exception was swallowed"];
				}
			}
			""";
		Assert.Equal([null, expectedText, expectedElement, "argument"], RunGeneratedScenario(BindingXaml($"{{= {expression}}}"), code));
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

	static string?[] RunGeneratedScenario(string xaml, string code, Action<SyntaxTree>? inspectGeneratedTree = null, bool usesDynamic = false)
	{
		var compilation = SourceGeneratorDriver.CreateMauiCompilation($"ArgumentDependencies_{Guid.NewGuid():N}")
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));
		if (usesDynamic)
			compilation = compilation.AddReferences(
				MetadataReference.CreateFromFile(typeof(System.Runtime.CompilerServices.DynamicAttribute).Assembly.Location),
				MetadataReference.CreateFromFile(typeof(Microsoft.CSharp.RuntimeBinder.Binder).Assembly.Location));
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation,
			new AdditionalXamlFile(Path.Combine(Environment.CurrentDirectory, "Test.xaml"), xaml));
		Assert.Empty(result.Diagnostics);
		if (inspectGeneratedTree is not null)
			inspectGeneratedTree(Assert.Single(result.GeneratedTrees, tree => tree.GetRoot().DescendantNodes()
				.OfType<MethodDeclarationSyntax>().Any(method => method.Identifier.ValueText == "InitializeComponent" && method.Body is not null)));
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

	[Theory]
	[InlineData("Items[0].Name", "__source.Items[0].Name", "string")]
	[InlineData("Items[-1].Name", "__source.Items[-1].Name", "string")]
	[InlineData("Items[-2147483648].Name", "__source.Items[-2147483648].Name", "string")]
	[InlineData("Items[0x0].Name", "__source.Items[0x0].Name", "string")]
	[InlineData("Lookup['first'].Name", "__source.Lookup[\"first\"].Name", "string")]
	[InlineData("Lookup['a.b'].Name", "__source.Lookup[\"a.b\"].Name", "string")]
	[InlineData("Lookup['x'].Name", "__source.Lookup[\"x\"].Name", "string")]
	[InlineData("Names[0]", "__source.Names[0]", "string")]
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
		Assert.Equal(accessor, GetAssignedPath(output));
	}

	[Fact]
	public void IndexedStructElementIsCopiedBack()
	{
		var (result, output) = RunGenerator(CreateXaml("Margins[0].Top", "Entry"), CodeBehind);
		Assert.Empty(result.Diagnostics);
		const string receiver = "__MauiCheckArgumentReceiver(__source.Margins, ref __mauiArgumentUnavailable)";
		Assert.Contains($"var __t0 = {receiver}[0]; __t0.Top = __value; {receiver}[0] = __t0;", output, StringComparison.Ordinal);
	}

	[Fact]
	public void ConditionalIndexerSetterGuardsTheElement()
	{
		var (result, output) = RunGenerator(CreateXaml("Items?[0].Name", "Entry"), CodeBehind);
		Assert.Empty(result.Diagnostics);
		Assert.Contains("if (__source.Items is not { } __owner1) return;", output, StringComparison.Ordinal);
		Assert.Contains("__MauiCheckArgumentReceiver(__owner1[0], ref __mauiArgumentUnavailable).Name = __value", output, StringComparison.Ordinal);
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
		Assert.Equal("__source.Lookup[\"first\"].Name", GetAssignedPath(update));
		Assert.Contains("when (__mauiArgumentUnavailable)", update, StringComparison.Ordinal);
		Assert.Contains("\"Item[first]\"", update, StringComparison.Ordinal);
	}

	static string GetAssignedPath(string? generated)
	{
		Assert.NotNull(generated);
		var assignments = CSharpSyntaxTree.ParseText(generated).GetRoot().DescendantNodes()
			.OfType<AssignmentExpressionSyntax>().Where(assignment => assignment.Right.ToString() == "__value");
		var assignment = Assert.Single(assignments);
		ExpressionSyntax target = assignment;
		while (target.Parent is ConditionalAccessExpressionSyntax conditional && conditional.WhenNotNull == target)
			target = conditional;
		return new RemoveReceiverGuards().Visit(target.ReplaceNode(assignment, assignment.Left))!.ToString();
	}

	sealed class RemoveReceiverGuards : CSharpSyntaxRewriter
	{
		public override SyntaxNode? VisitInvocationExpression(InvocationExpressionSyntax node)
			=> node.Expression is IdentifierNameSyntax { Identifier.ValueText: "__MauiCheckArgumentReceiver" }
				? Visit(node.ArgumentList.Arguments[0].Expression)!.WithTriviaFrom(node)
				: base.VisitInvocationExpression(node);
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
		Assert.Equal("__source.Names[0]", GetAssignedPath(output));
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
		// A TypedBinding passes the listener count positionally, a slim binding by name.
		Assert.Contains(lines[start - 1], new[] { $"{listenerCount},", $"listenerCount: {listenerCount}," });
		Assert.Equal("{", lines[start + 1]);

		var end = lines.FindIndex(start, static line => line is "}));" or "}");
		Assert.Equal(new[] { "if (__source is null) return;" }.Concat(statements), lines.Skip(start + 2).Take(end - start - 2));
	}
}
