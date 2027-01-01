using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Maui.Controls.BindingSourceGen;
using Microsoft.Maui.Dispatching;
using Xunit;

namespace BindingSourceGen.UnitTests;

[Collection("Dispatcher provider")]
public class AsyncBindingTests
{
	[Theory]
	[InlineData("(await vm.ReadAsync()) is { Active: true }")]
	[InlineData("(await vm.ReadAsync()) is VM(true)")]
	[InlineData("(await vm.ReadItemsAsync()) is []")]
	public void ExplicitAsyncGetterRejectsUnobservablePattern(string patternTest)
	{
		var source = $$"""
			using System.Collections.ObjectModel;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			_ = Binding.Create(static async (VM vm) => {{patternTest}} ? "active" : "inactive");
			public class VM
			{
				public bool Active => true;
				public void Deconstruct(out bool active) => active = Active;
				public Task<VM> ReadAsync() => Task.FromResult(this);
				public Task<ObservableCollection<string>> ReadItemsAsync() => Task.FromResult(new ObservableCollection<string>());
			}
			""";
		var result = SourceGenHelpers.Run(source, [new BindingSourceGenerator()]);
		Assert.Equal("BSG0015", Assert.Single(result.SourceGeneratorDiagnostics).Id);
	}

	[Fact]
	public void ExplicitAsyncGetterAcceptsEmptyPropertyPattern()
	{
		const string source = """
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM
			{
				public Task<VM> ReadAsync() => Task.FromResult(this);
			}
			public static class Scenario
			{
				public static string Run()
				{
					var label = new Label { BindingContext = new VM() };
					label.SetBinding(Label.TextProperty, static async (VM vm) => (await vm.ReadAsync()) is { } ? "ready" : "empty");
					return label.Text;
				}
			}
			""";
		Assert.Equal("ready", RunScenario(source));
	}

	[Theory]
	[InlineData("static user => user.Name", "ready")]
	[InlineData("static user => user is { Name: \"ready\" } ? \"matched\" : \"empty\"", "matched")]
	[InlineData("static user => new[] { user.Name } is [\"ready\"] ? \"matched\" : \"empty\"", "matched")]
	[InlineData("static delegate (User user) { return user.Name; }", "ready")]
	[InlineData("static _ => { static string Format() => \"local\"; return Format(); }", "local")]
	[InlineData("static _ => { static T Format<T>(T value) => value; return Format<string>(\"generic\"); }", "generic")]
	[InlineData("user => { static string Format(User value) => value.Name; return Format(user); }", "ready")]
	public void ExplicitAsyncGetterPreservesNestedStaticCallbacks(string selector, string expected)
	{
		var source = $$"""
			using System;
			using System.ComponentModel;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class User { public string Name => "ready"; }
			public sealed class VM : INotifyPropertyChanged
			{
				public string Prefix { get; private set; } = "";
				public event PropertyChangedEventHandler? PropertyChanged;
				public void ChangePrefix()
				{
					Prefix = "updated ";
					PropertyChanged?.Invoke(this, new(nameof(Prefix)));
				}
				public Task<string> Read(Func<User, string> selector) => Task.FromResult(selector(new User()));
			}
			public static class Scenario
			{
				public static string Run()
				{
					var vm = new VM();
					var label = new Label { BindingContext = vm };
					label.SetBinding(Label.TextProperty, static async (VM vm) => await vm.Read({{selector}}) + vm.Prefix);
					if (label.Text != "{{expected}}")
						throw new InvalidOperationException("Unexpected initial value.");
					vm.ChangePrefix();
					return label.Text;
				}
			}
			""";
		Assert.Equal(expected + "updated ", RunScenario(source));
	}

	[Theory]
	[InlineData("prefix")]
	[InlineData("new { prefix }.prefix")]
	[InlineData("(prefix, await Task.FromResult(0)).prefix")]
	public void ExplicitAsyncGetterPreservesStructMutationAndLocalConstants(string argument)
	{
		var source = $$"""
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public struct Counter
			{
				public int Count;
				public Task<string> Next(string prefix) => Task.FromResult(prefix + ++Count);
			}
			public class VM { public Counter Counter; }
			public static class Scenario
			{
				public static (string, int) Run()
				{
					const string prefix = "count: ";
					var vm = new VM();
					var label = new Label { BindingContext = vm };
					label.SetBinding(Label.TextProperty, static async (VM vm) => await vm.Counter.Next({{argument}}));
					return (label.Text, vm.Counter.Count);
				}
			}
			""";
		Assert.Equal(("count: 1", 1), Assert.IsType<(string, int)>(RunScenario(source)));
	}

	[Fact]
	public void ExplicitAsyncGetterObservesDynamicMemberAfterAwait()
	{
		const string source = """
			using System.Dynamic;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM
			{
				readonly dynamic _user = new ExpandoObject();
				public VM() => Rename("initial");
				public Task<dynamic> ReadAsync() => Task.FromResult<dynamic>(_user);
				public void Rename(string name) => _user.Name = name;
			}
			public static class Scenario
			{
				public static (string, string) Run()
				{
					var vm = new VM();
					var label = new Label { BindingContext = vm };
					label.SetBinding(Label.TextProperty, static async (VM vm) => (string)(await vm.ReadAsync()).Name);
					var initial = label.Text;
					vm.Rename("updated");
					return (initial, label.Text);
				}
			}
			""";
		Assert.Equal(("initial", "updated"), Assert.IsType<(string, string)>(RunScenario(source)));
	}

	[Theory]
	[InlineData("public void Refresh() => Calls++;", "", "Refresh()", 1, 0)]
	[InlineData("", "namespace Extensions { public static class Helpers { public static void Refresh(this Child child) => child.Calls++; } }", "Refresh()", 1, 0)]
	[InlineData("", "namespace Extensions { public static class Helpers { public static void Refresh(this Child child) => child.Calls++; } }", "Nested.Refresh()", 0, 1)]
	public void ExplicitAsyncGetterPreservesVoidConditionalCallback(string instanceMethod, string extension, string access, int childCalls, int nestedCalls)
	{
		var source = $$"""
			using System;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			{{(extension.Length == 0 ? "" : "using Extensions;")}}
			public class Child { public int Calls; public Child Nested { get; init; } {{instanceMethod}} }
			public class VM
			{
				public Child? Child { get; set; }
				public Task<string> Read(Action callback) { callback(); return Task.FromResult("ready"); }
			}
			public static class Scenario
			{
				public static (string, string, int, int) Run()
				{
					var label = new Label { BindingContext = new VM() };
					label.SetBinding(Label.TextProperty, static async (VM vm) => await vm.Read(() => vm.Child?.{{access}}));
					var missing = label.Text;
					var child = new Child { Nested = new Child() };
					label.BindingContext = new VM { Child = child };
					return (missing, label.Text, child.Calls, child.Nested.Calls);
				}
			}
			{{extension}}
			""";
		Assert.Equal(("ready", "ready", childCalls, nestedCalls), Assert.IsType<(string, string, int, int)>(RunScenario(source)));
	}

	[Theory]
	[InlineData("() => vm.Child?.Nested.Refresh()")]
	[InlineData("() => { vm.Child?.Nested?.Refresh(); }")]
	public void ExplicitAsyncGetterObservesReceiverInVoidConditionalCallback(string callback)
	{
		var source = $$"""
			using System;
			using System.ComponentModel;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class Child : INotifyPropertyChanged
			{
				public Child? Nested { get; private set; }
				public int Calls { get; private set; }
				public event PropertyChangedEventHandler? PropertyChanged;
				public void Refresh() => Calls++;
				public void ReplaceNested(Child? child)
				{
					Nested = child;
					PropertyChanged?.Invoke(this, new(nameof(Nested)));
				}
			}
			public sealed class VM
			{
				public Child? Child { get; init; }
				public Task<string> Read(Action callback) { callback(); return Task.FromResult("ready"); }
			}
			public static class Scenario
			{
				public static (string, int, int) Run()
				{
					var label = new Label { BindingContext = new VM() };
					label.SetBinding(Label.TextProperty, static async (VM vm) => await vm.Read({{callback}}));
					var missing = label.Text;
					var parent = new Child();
					var original = new Child();
					parent.ReplaceNested(original);
					label.BindingContext = new VM { Child = parent };
					var replacement = new Child();
					parent.ReplaceNested(replacement);
					return (missing, original.Calls, replacement.Calls);
				}
			}
			""";
		Assert.Equal(("ready", 1, 1), Assert.IsType<(string, int, int)>(RunScenario(source)));
	}

	[Fact]
	public void AsyncGetterRefreshesWhenOnlyTheMethodArgumentChanges()
	{
		const string source = """
			using System.ComponentModel;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public class VM : INotifyPropertyChanged
			{
				public string Prefix { get; private set; } = "before";
				public Task<string> Read(string value) => Task.FromResult(value);
				public event PropertyChangedEventHandler? PropertyChanged;
				public void ChangePrefix()
				{
					Prefix = "after";
					PropertyChanged?.Invoke(this, new(nameof(Prefix)));
				}
			}
			public static class Scenario
			{
				public static (string, string) Run()
				{
					var vm = new VM();
					var label = new Label { BindingContext = vm };
					label.SetBinding(Label.TextProperty, static async (VM vm) => await vm.Read(vm.Prefix));
					var before = label.Text;
					vm.ChangePrefix();
					return (before, label.Text);
				}
			}
			""";
		Assert.Equal(("before", "after"), Assert.IsType<(string, string)>(RunScenario(source)));
	}

	[Theory]
	[InlineData("vm.Child.Format", "first")]
	[InlineData("vm.Child.FormatWith", "first!")]
	[InlineData("vm.Child.FormatByRef", "first!")]
	[InlineData("new { Name = \"anonymous\" }.FormatAnonymous", "anonymous")]
	public void AsyncGetterBindsImportedExtensionMethodGroupToOriginalReceiver(string methodGroup, string expected)
	{
		var source = $$"""
			using System;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			using Extensions;
			public sealed class Child(string value) { public string Value => value; }
			public delegate ref string FormatDelegate(ref string value);
			public sealed class VM
			{
				public Child Child { get; private set; } = new("first");
				public Task<string> Read(Func<string> callback)
				{
					Child = new("replaced");
					return Task.FromResult(callback());
				}
				public Task<string> Read(Func<string, string> callback)
				{
					Child = new("replaced");
					return Task.FromResult(callback("!"));
				}
				public Task<string> Read(FormatDelegate callback)
				{
					Child = new("replaced");
					var value = "!";
					ref var result = ref callback(ref value);
					return Task.FromResult(result);
				}
			}
			namespace Extensions
			{
				public static class Helpers
				{
					public static string Format(this Child child) => child.Value;
					public static string FormatAnonymous<T>(this T value) => (string)typeof(T).GetProperty("Name")!.GetValue(value)!;
					public static string FormatWith<T>(this Child child, T suffix) => child.Value + suffix;
					public static ref string FormatByRef(this Child child, ref string value)
					{
						value = child.Value + value;
						return ref value;
					}
				}
			}
			public static class Scenario
			{
				public static string Run()
				{
					var label = new Label { BindingContext = new VM() };
					label.SetBinding(Label.TextProperty, static async (VM vm) => await vm.Read({{methodGroup}}));
					return label.Text;
				}
			}
			""";
		Assert.Equal(expected, RunScenario(source));
	}

	[Fact]
	public void AsyncSetterOnGeneratedNamedTargetPreservesDelegateKindAndArity()
	{
		const string source = """
			using System.Threading;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public class VM
			{
				public Task<string> Value => Task.FromResult("ready");
				public string Written { get; private set; } = "";
				public Task SaveAsync(string value, CancellationToken token = default)
				{
					Written = token.CanBeCanceled ? "token:" + value : value;
					return Task.CompletedTask;
				}
			}
			public partial class Scenario
			{
				public static string Run()
				{
					var vm = new VM();
					var scenario = new Scenario();
					scenario.Named.BindingContext = vm;
					scenario.Named.SetBinding(Entry.TextProperty, static async (VM vm) => await vm.Value,
						asyncSetter: static async (vm, value) => await vm.SaveAsync(value));
					scenario.Named.Text = "first";
					var first = vm.Written;
					scenario.Named.SetBinding(Entry.TextProperty, static async (VM vm) => await vm.Value,
						asyncSetter: static async (vm, value, token) => await vm.SaveAsync(value, token));
					scenario.Named.Text = "second";
					return first + "," + vm.Written;
				}
			}
			""";
		const string sibling = """
			public partial class Scenario { private Microsoft.Maui.Controls.Entry Named = new(); }
			""";
		Assert.Equal("first,token:second", RunScenario(source, sibling));
	}

	[Theory]
	[InlineData("string", "\"initial\"", "(await vm.Values)[0] = \"written\"", "")]
	[InlineData("Cell", "new Cell { Text = \"initial\" }", "(await vm.Values)[0].Set(\"written\")", ".Text")]
	public void ExplicitAsyncGetterCanWriteAnAwaitedArrayElement(string type, string initial, string write, string member)
	{
		var source = $$"""
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public struct Cell
			{
				public string Text;
				public string Set(string value) => Text = value;
			}
			public sealed class VM { public Task<{{type}}[]> Values { get; } = Task.FromResult(new[] { {{initial}} }); }
			public static class Scenario
			{
				public static string Run()
				{
					var vm = new VM();
					var label = new Label { BindingContext = vm };
					label.SetBinding(Label.TextProperty, static async (VM vm) => {{write}});
					return label.Text + "," + vm.Values.Result[0]{{member}};
				}
			}
			""";
		Assert.Equal("written,written", RunScenario(source));
	}

	[Fact]
	public void ExplicitAsyncGetterKeepsFallbackWhenReceiverIsMissing()
	{
		const string source = """
			using System.ComponentModel;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class Child { public Task<string> Name { get; } = Task.FromResult("restored"); }
			public sealed class VM : INotifyPropertyChanged
			{
				public Child? Child { get; private set; }
				public event PropertyChangedEventHandler? PropertyChanged;
				public void Restore() { Child = new(); PropertyChanged?.Invoke(this, new(nameof(Child))); }
			}
			public static class Scenario
			{
				public static (string, string) Run()
				{
					var vm = new VM();
					var label = new Label { BindingContext = vm };
					var binding = Binding.Create(static async (VM vm) => await vm.Child!.Name);
					binding.FallbackValue = "pending";
					label.SetBinding(Label.TextProperty, binding);
					var pending = label.Text;
					vm.Restore();
					return (pending, label.Text);
				}
			}
			""";
		Assert.Equal(("pending", "restored"), Assert.IsType<(string, string)>(RunScenario(source)));
	}

	[Theory]
	[InlineData("Task<string>[]", "[]", "[value]", "IndexOutOfRangeException", true)]
	[InlineData("Task<string>[]", "[]", "[value]", "IndexOutOfRangeException", false)]
	[InlineData("Dictionary<int, Task<string>>", "new()", "new() { [0] = value }", "KeyNotFoundException", true)]
	[InlineData("Dictionary<int, Task<string>>", "new()", "new() { [0] = value }", "KeyNotFoundException", false)]
	[InlineData("Task<string>[]", "[]", "[value]", "IndexOutOfRangeException", true, ".ConfigureAwait(false)")]
	[InlineData("Dictionary<int, Task<string>>", "new()", "new() { [0] = value }", "KeyNotFoundException", false, ".ConfigureAwait(false)")]
	[InlineData("ValueTask<string>[]", "[]", "[new ValueTask<string>(value)]", "IndexOutOfRangeException", false, ".ConfigureAwait(false)")]
	[InlineData("string[]", "Task.FromResult(Array.Empty<string>())", "Wrap(value)", "IndexOutOfRangeException", true, "", "(await vm.Values)")]
	[InlineData("string[]", "Task.FromResult(Array.Empty<string>())", "Wrap(value)", "IndexOutOfRangeException", true, "", "(await vm.Factory)()")]
	public void ExplicitAsyncGetterDistinguishesMissingIndexFromFaults(string collection, string empty, string restored, string exception, bool create, string continuation = "", string? awaitedReceiver = null)
	{
		var getter = awaitedReceiver is not null
			? $"static async (VM vm) => {awaitedReceiver}[await vm.GetKey()]"
			: "static async (VM vm) => await vm.Values[await vm.GetKey()]" + continuation;
		var collectionType = awaitedReceiver is not null ? $"Task<{collection}>" : collection;
		var factory = awaitedReceiver is null ? "" : """
			public Task<Func<string[]>> Factory => ReadFactory();
			async Task<Func<string[]>> ReadFactory()
			{
				var values = await Values;
				return () => values;
			}
			""";
		var bind = create
			? $"entry.SetBinding(Entry.TextProperty, Binding.Create({getter}, fallbackValue: \"pending\"));"
			: $"entry.SetBinding(Entry.TextProperty, {getter}, fallbackValue: \"pending\");";
		var source = $$"""
			using System;
			using System.Collections.Generic;
			using System.ComponentModel;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM : INotifyPropertyChanged
			{
				public {{collectionType}} Values { get; private set; } = {{empty}};
				{{factory}}
				public event PropertyChangedEventHandler? PropertyChanged;
				public bool FailKey { get; set; }
				public Task<int> GetKey() => FailKey ? Task.FromException<int>(new {{exception}}("key fault")) : Task.FromResult(0);
				static async Task<string[]> Wrap(Task<string> value) => [await value];
				public void SetValue(Task<string> value)
				{
					Values = {{restored}};
					PropertyChanged?.Invoke(this, new(nameof(Values)));
					{{(awaitedReceiver is not null ? "PropertyChanged?.Invoke(this, new(nameof(Factory)));" : "")}}
				}
			}
			public static class Scenario
			{
				public static (string, string) Run()
				{
					var vm = new VM();
					var entry = new Entry { BindingContext = vm };
					{{bind}}
					var pending = entry.Text;
					vm.SetValue(Task.FromResult("restored"));
					var ready = entry.Text;
					vm.SetValue(Task.FromException<string>(new {{exception}}("producer fault")));
					vm.FailKey = true;
					vm.SetValue(Task.FromResult("unused"));
					return (pending, ready);
				}
			}
			""";
		var failures = new List<string>();
		void OnFailure(object? _, Microsoft.Maui.Controls.Xaml.Diagnostics.BindingBaseErrorEventArgs args)
		{
			if (args.Binding.GetType().GenericTypeArguments.FirstOrDefault()?.FullName == "VM")
				failures.Add(args.Message);
		}
		const string key = "Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics";
		AppContext.TryGetSwitch(key, out var previous);
		AppContext.SetSwitch(key, true);
		Microsoft.Maui.Controls.Xaml.Diagnostics.BindingDiagnostics.BindingFailed += OnFailure;
		try
		{
			Assert.Equal(("pending", "restored"), Assert.IsType<(string, string)>(RunScenario(source)));
			Assert.Collection(failures,
				message => Assert.Contains("producer fault", message, StringComparison.Ordinal),
				message => Assert.Contains("key fault", message, StringComparison.Ordinal));
		}
		finally
		{
			Microsoft.Maui.Controls.Xaml.Diagnostics.BindingDiagnostics.BindingFailed -= OnFailure;
			AppContext.SetSwitch(key, previous);
		}
	}

	[Fact]
	public void ExplicitAsyncGetterReportsUnexpectedIndexerException()
	{
		const string source = """
			using System;
			using System.Collections.Generic;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class IndexerFaultSource
			{
				public IndexerFaultSource Values => this;
				public Task<string> this[int index] => index == 0
					? throw new KeyNotFoundException()
					: throw new InvalidOperationException("indexer fault");
			}
			public static class Scenario
			{
				public static (string, string) Run()
				{
					var entry = new Entry { BindingContext = new IndexerFaultSource() };
					entry.SetBinding(Entry.TextProperty, static async (IndexerFaultSource vm) => await vm.Values[0], fallbackValue: "missing");
					var missing = entry.Text;
					entry.SetBinding(Entry.TextProperty, static async (IndexerFaultSource vm) => await vm.Values[1], fallbackValue: "faulted");
					return (missing, entry.Text);
				}
			}
			""";
		var failures = new List<string>();
		void OnFailure(object? _, Microsoft.Maui.Controls.Xaml.Diagnostics.BindingBaseErrorEventArgs args)
		{
			if (args.Binding.GetType().GenericTypeArguments.FirstOrDefault()?.FullName == "IndexerFaultSource")
				failures.Add(args.Message);
		}
		const string key = "Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics";
		AppContext.TryGetSwitch(key, out var previous);
		AppContext.SetSwitch(key, true);
		Microsoft.Maui.Controls.Xaml.Diagnostics.BindingDiagnostics.BindingFailed += OnFailure;
		try
		{
			Assert.Equal(("missing", "faulted"), Assert.IsType<(string, string)>(RunScenario(source)));
			Assert.Contains("indexer fault", Assert.Single(failures), StringComparison.Ordinal);
		}
		finally
		{
			Microsoft.Maui.Controls.Xaml.Diagnostics.BindingDiagnostics.BindingFailed -= OnFailure;
			AppContext.SetSwitch(key, previous);
		}
	}

	[Theory]
	[InlineData("new[] { Task.FromResult(new { vm.Name }) }[0]")]
	[InlineData("vm.CreateStore(new { vm.Name })[0]")]
	[InlineData("vm.CreateKeyedStore(new { Id = 0 }, new { vm.Name })[new { Id = 0 }]")]
	public void ExplicitAsyncGetterSupportsAnonymousTypesInIndexedPaths(string access)
	{
		var source = $$"""
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class Store<T>(T value)
			{
				public Task<T> this[byte key] => Task.FromResult(value);
				public Task<T> this[long key] => throw new System.InvalidOperationException("wrong indexer");
			}
			public sealed class KeyedStore<TKey, T>(T value)
			{
				public Task<T> this[TKey key] => Task.FromResult(value);
				public Task<T> this[object key] => throw new System.InvalidOperationException("wrong indexer");
			}
			public sealed class VM
			{
				public string Name => "ready";
				public Store<T> CreateStore<T>(T value) => new(value);
				public KeyedStore<TKey, T> CreateKeyedStore<TKey, T>(TKey key, T value) => new(value);
			}
			public static class Scenario
			{
				public static string Run()
				{
					var label = new Label { BindingContext = new VM() };
					label.SetBinding(Label.TextProperty,
						Binding.Create(static async (VM vm) => (await {{access}}).Name));
					return label.Text;
				}
			}
			""";
		Assert.Equal("ready", RunScenario(source));
	}

	[Theory]
	[InlineData("vm.Values[vm.Key]", "Values[0]", "other")]
	[InlineData("vm.Values[0]", "Values[0]")]
	[InlineData("vm.Values?[0]", "Values[]")]
	public void ExplicitAsyncGetterObservesNamedIndexer(string access, string notification, string afterDifferentIndex = "initial")
	{
		var source = $$"""
			using System.ComponentModel;
			using System.Runtime.CompilerServices;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public class Store : INotifyPropertyChanged
			{
				public string Value = "initial";
				[IndexerName("Values")]
				public Task<string> this[int index] => Task.FromResult(Value);
				public event PropertyChangedEventHandler? PropertyChanged;
				public void Change(string name, string value)
				{
					Value = value;
					PropertyChanged?.Invoke(this, new(name));
				}
			}
			public class VM
			{
				public Store Values { get; } = new();
				public int Key => 0;
			}
			public static class Scenario
			{
				public static (string, string, string) Run()
				{
					var vm = new VM();
					var label = new Label { BindingContext = vm };
					label.SetBinding(Label.TextProperty, static async (VM vm) => await ({{access}})!);
					var initial = label.Text;
					vm.Values.Change("Values[1]", "other");
					var differentIndex = label.Text;
					vm.Values.Change("{{notification}}", "updated");
					return (initial, differentIndex, label.Text);
				}
			}
			""";
		Assert.Equal(("initial", afterDifferentIndex, "updated"), Assert.IsType<(string, string, string)>(RunScenario(source)));
	}

	[Theory]
	[InlineData("Task<string>", "Task.FromResult(\"ready\")", "vm.Value", false)]
	[InlineData("Task<string>", "Task.FromResult(\"ready\")", "vm.Read()", true)]
	[InlineData("ValueTask<string>", "new ValueTask<string>(\"ready\")", "vm.Value", true)]
	[InlineData("Task<string>?", "Task.FromResult(\"ready\")", "vm.Value", false)]
	public void GeneratedAsyncBindingAwaitsTaskValues(string type, string value, string path, bool create)
	{
		var getter = $"static async (VM vm) => await {path}!";
		var expression = create
			? $"label.SetBinding(Label.TextProperty, Binding.Create({getter}));"
			: $"label.SetBinding(Label.TextProperty, {getter});";
		var source = $$"""
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public class VM
			{
				public {{type}} Value => {{value}};
				public {{type}} Read() => Value;
			}
			public static class Scenario
			{
				public static string Run()
				{
					var label = new Label { BindingContext = new VM() };
					{{expression}}
					return label.Text;
				}
			}
			""";

		var result = SourceGenHelpers.Run(source + "\npublic class Program { public static void Main() { } }");
		AssertExtensions.AssertNoDiagnostics(result);
		Assert.NotNull(result.Binding);
		Assert.Equal("string", result.Binding.AsyncResultType?.GlobalName);
		Assert.False(result.Binding.SetterOptions.IsWritable);

		Assert.Equal("ready", RunScenario(source));
	}

	[Theory]
	[InlineData("Task<string>", "Task.FromResult(\"ready\")")]
	[InlineData("ValueTask<string>", "new ValueTask<string>(\"ready\")")]
	[InlineData("IObservable<string>", "new Values()")]
	public void RawTaskAndObservableBindingsPreserveTheirValues(string type, string value)
	{
		var source = $$"""
			using System;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM { public {{type}} Value { get; } = {{value}}; }
			public sealed class Values : IObservable<string>
			{
				public IDisposable Subscribe(IObserver<string> observer) => throw new Exception("Must not subscribe.");
			}
			public sealed class Scenario : BindableObject
			{
				public static readonly BindableProperty ResultProperty = BindableProperty.Create("Result", typeof(object), typeof(Scenario));
				public static bool Run()
				{
					var vm = new VM();
					var target = new Scenario { BindingContext = vm };
					target.SetBinding(ResultProperty, static (VM vm) => vm.Value);
					return Equals(vm.Value, target.GetValue(ResultProperty));
				}
			}
			""";
		Assert.Equal(true, RunScenario(source));
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void AwaitedIntermediateResultSupportsOptionalGetterToken(bool create, bool token)
	{
		var getter = token
			? "static async (VM vm, CancellationToken ct) => (await vm.ReadAsync(ct)).Name"
			: "static async (VM vm) => (await vm.ReadAsync(CancellationToken.None)).Name";
		var call = create ? $"Binding.Create<VM, string>({getter})" : getter;
		var source = $$"""
			using System.Threading;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class User { public string Name => "ready"; }
			public sealed class VM
			{
				public Task<User> ReadAsync(CancellationToken ct) => Task.FromResult(new User());
			}
			public static class Scenario
			{
				public static string Run()
				{
					var label = new Label { BindingContext = new VM() };
					label.SetBinding(Label.TextProperty, {{call}});
					return label.Text;
				}
			}
			""";
		Assert.Equal("ready", RunScenario(source));
	}

	[Theory]
	[InlineData("static async (VM @class) => (await @class.ReadAsync()).Name")]
	[InlineData("static async (VM __mauiCancellationToken) => (await __mauiCancellationToken.ReadAsync()).Name")]
	[InlineData("static async (VM @class, CancellationToken __mauiAsyncContext) => (await @class.ReadAsync(__mauiAsyncContext)).Name")]
	public void GetterParameterNamesDoNotCollideWithGeneratedLocals(string getter)
	{
		var source = $$"""
			using System.Threading;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class User { public string Name => "ready"; }
			public sealed class VM
			{
				public Task<User> ReadAsync(CancellationToken ct = default) => Task.FromResult(new User());
			}
			public static class Scenario
			{
				public static string Run()
				{
					var label = new Label { BindingContext = new VM() };
					label.SetBinding(Label.TextProperty, {{getter}});
					return label.Text;
				}
			}
			""";
		Assert.Equal("ready", RunScenario(source));
	}

	[Theory]
	[InlineData("(await vm.ReadAsync(ct)).Name")]
	[InlineData("(await vm.ReadAsync(ct))?.Name ?? \"missing\"")]
	public void DependenciesAfterAwaitRemainObserved(string expression)
	{
		var source = $$"""
			using System.ComponentModel;
			using System.Threading;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class User : INotifyPropertyChanged
			{
				string _name = "ready";
				public string Name
				{
					get => _name;
					set { _name = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name))); }
				}
				public event PropertyChangedEventHandler? PropertyChanged;
			}
			public sealed class VM
			{
				public User User { get; } = new();
				public Task<User> ReadAsync(CancellationToken ct) => Task.FromResult(User);
			}
			public static class Scenario
			{
				public static string Run()
				{
					var vm = new VM();
					var label = new Label { BindingContext = vm };
					label.SetBinding(Label.TextProperty, static async (VM vm, CancellationToken ct) => {{expression}});
					if (label.Text != "ready") return "initial failed";
					vm.User.Name = "changed";
					return label.Text;
				}
			}
			""";
		Assert.Equal("changed", RunScenario(source));
	}

	[Fact]
	public void ConditionalAwaitTracksTheCurrentChildRatherThanItsParent()
	{
		const string source = """
			using System.ComponentModel;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class Child : INotifyPropertyChanged
			{
				public string Name { get; private set; } = "ready";
				public event PropertyChangedEventHandler? PropertyChanged;
				public void Rename(string name) { Name = name; PropertyChanged?.Invoke(this, new(nameof(Name))); }
			}
			public sealed class Parent : INotifyPropertyChanged
			{
				public Child Child { get; private set; } = new();
				public event PropertyChangedEventHandler? PropertyChanged;
				public void RaiseName() => PropertyChanged?.Invoke(this, new("Name"));
				public void ReplaceChild() { Child = new(); PropertyChanged?.Invoke(this, new(nameof(Child))); }
			}
			public sealed class VM
			{
				public Parent Parent { get; } = new();
				public int Reads { get; private set; }
				public Task<Parent> ReadAsync() { Reads++; return Task.FromResult(Parent); }
			}
			public static class Scenario
			{
				public static string Run()
				{
					var vm = new VM();
					var label = new Label { BindingContext = vm };
					label.SetBinding(Label.TextProperty, static async (VM vm) => (await vm.ReadAsync())?.Child.Name ?? "missing");
					var oldChild = vm.Parent.Child;
					if (label.Text != "ready") return "initial failed";
					vm.Parent.RaiseName();
					if (vm.Reads != 1) return "parent Name observed";
					oldChild.Rename("changed");
					if (label.Text != "changed") return "child Name not observed";
					vm.Parent.ReplaceChild();
					if (label.Text != "ready") return "replacement not observed";
					var reads = vm.Reads;
					oldChild.Rename("stale");
					if (vm.Reads != reads) return "old child still observed";
					vm.Parent.Child.Rename("replacement");
					return label.Text;
				}
			}
			""";
		Assert.Equal("replacement", RunScenario(source));
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void LegacyActionSetterStillDiscardsReturnedTask(bool create, bool named)
	{
		var arguments = named
			? "getter: static (VM vm) => vm.Name, setter: static (VM vm, string value) => vm.SaveAsync(value)"
			: "static (VM vm) => vm.Name, static (VM vm, string value) => vm.SaveAsync(value)";
		var binding = create ? $"Binding.Create({arguments})" : arguments;
		var source = $$"""
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM
			{
				public string Name => "initial";
				public string? Written { get; private set; }
				public Task SaveAsync(string value) { Written = value; return Task.CompletedTask; }
			}
			public static class Scenario
			{
				public static (string, string) Run()
				{
					var vm = new VM();
					var entry = new Entry { BindingContext = vm };
					entry.SetBinding(Entry.TextProperty, {{binding}});
					entry.Text = "edit";
					return (entry.Text, vm.Written);
				}
			}
			""";
		Assert.Equal(("edit", "edit"), Assert.IsType<(string, string)>(RunScenario(source)));
	}

	[Theory]
	[InlineData("vm.Tasks.First()")]
	[InlineData("vm.LoadAsync(new Request<string>())")]
	[InlineData("Read<string>()")]
	public void ExplicitAsyncGetterPreservesCallerImports(string expression)
	{
		var source = $$"""
			using System.Linq;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			using Requests;
			using static Requests.Factory;
			namespace Requests
			{
				public sealed class Request<T> { }
				public static class Factory
				{
					public static Task<string> Read<T>() => Task.FromResult("ready");
				}
			}
			public sealed class VM
			{
				public Task<string>[] Tasks => new[] { Task.FromResult("ready") };
				public Task<string> LoadAsync(Request<string> request) => Task.FromResult("ready");
			}
			public static class Scenario
			{
				public static string Run()
				{
					var label = new Label { BindingContext = new VM() };
					label.SetBinding(Label.TextProperty, Binding.Create(static async (VM vm) => await {{expression}}));
					return label.Text;
				}
			}
			""";
		Assert.Equal("ready", RunScenario(source));
	}

	[Theory]
	[InlineData("Load(this object value)", "Load(VM value)", "")]
	[InlineData("Load<T>(this T value)", "Load(VM value)", "")]
	[InlineData("Load(this object value, object argument)", "Load(object value, string argument)", "\"x\"")]
	[InlineData("Load(this object value, object argument)", "Load(object value, string argument)", "argument: \"x\"")]
	[InlineData("Load(this VM value, object argument, params int[] rest)", "Load(VM value, object argument, int rest)", "\"x\", 1")]
	[InlineData("Load(this VM value, int first, int second, params int[] rest)", "Load(VM value, int first, int second, int rest)", "1, 2, 3")]
	[InlineData("Load(this VM value, params int[] rest)", "Load(VM value)", "")]
	[InlineData("Load(this VM value, int count = 1)", "Load(VM value)", "")]
	[InlineData("Load(this VM value, int count = 1, params int[] rest)", "Load(VM value)", "")]
	[InlineData("Load(this VM value, params global::System.Collections.Generic.IEnumerable<int> rest)", "Load(VM value, int rest)", "1")]
	[InlineData("Load(this VM value, params global::System.Collections.Generic.IEnumerable<int> rest)", "Load(VM value, int[] rest)", "1")]
	[InlineData("Load(this VM value, params global::System.ReadOnlySpan<int> rest)", "Load(VM value)", "")]
	public void ExplicitAsyncGetterKeepsReducedExtensionOverOrdinaryStaticOverload(string signature, string ordinary, string arguments)
	{
		var source = $$"""
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM { }
			public static class Extensions
			{
				public static Task<string> {{signature}} => Task.FromResult("extension");
				public static Task<string> {{ordinary}} => Task.FromResult("ordinary");
			}
			public static class Scenario
			{
				public static string Run()
				{
					var label = new Label { BindingContext = new VM() };
					label.SetBinding(Label.TextProperty, Binding.Create(static async (VM vm) => await vm.Load({{arguments}})));
					return label.Text;
				}
			}
			""";
		Assert.Equal("extension", RunScenario(source));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ExplicitAsyncGetterKeepsCallerInformation(bool extension)
	{
		var source = $$"""
			using System.Runtime.CompilerServices;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM
			{
				public string Name => "ready";
			{{(extension ? "} public static class Extensions {" : "")}}
				public {{(extension ? "static " : "")}}Task<string> Load({{(extension ? "this VM vm, " : "")}}string value, int count = 1,
					[CallerArgumentExpression(nameof(value))] string expression = "", [CallerMemberName] string member = "")
					=> Task.FromResult($"{count}:{member}:{expression}");
			}
			public static class Scenario
			{
				public static string Run()
				{
					var label = new Label { BindingContext = new VM() };
					label.SetBinding(Label.TextProperty, Binding.Create(static async (VM vm) => await vm.Load(vm.Name)));
					return label.Text;
				}
			}
			""";
		Assert.Equal("1:Run:vm.Name", RunScenario(source));
	}

	[Theory]
	[InlineData("new Request(vm.Name)")]
	[InlineData("new(vm.Name)")]
	[InlineData("new Request { Value = \"ready\" }")]
	public void ExplicitAsyncGetterKeepsConstructorCallerInformation(string creation)
	{
		var source = $$"""
			using System.Runtime.CompilerServices;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM { public string Name => "ready"; }
			public sealed class Request(string value = "",
				[CallerArgumentExpression(nameof(value))] string expression = "", [CallerMemberName] string member = "")
			{
				public string Value { get; init; } = value;
				public string Result => $"{Value}:{member}:{expression}";
			}
			public static class Scenario
			{
				public static string Run()
				{
					var label = new Label { BindingContext = new VM() };
					label.SetBinding(Label.TextProperty, Binding.Create(static async (VM vm) =>
						(await Task.FromResult<Request>({{creation}})).Result));
					return label.Text;
				}
			}
			""";
		Assert.Equal(creation.Contains("vm.Name", StringComparison.Ordinal) ? "ready:Run:vm.Name" : "ready:Run:", RunScenario(source));
	}

	[Fact]
	public void ExplicitAsyncGetterSupportsRefLikeExtensionReceivers()
	{
		const string source = """
			using System;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM { public string Text => "ready"; }
			public static class Extensions
			{
				public static Task<string> LoadAsync(this ReadOnlySpan<char> value) => Task.FromResult(value.ToString());
			}
			public static class Scenario
			{
				public static string Run()
				{
					var label = new Label { BindingContext = new VM() };
					label.SetBinding(Label.TextProperty, Binding.Create(static async (VM vm) => await vm.Text.AsSpan().LoadAsync()));
					return label.Text;
				}
			}
			""";
		Assert.Equal("ready", RunScenario(source));
	}

	[Theory]
	[InlineData("Task.FromResult(__mauiConditional000.Child?.Name)")]
	[InlineData("RunCallback(() => __mauiConditional000.Child?.Refresh())")]
	public void ExplicitAsyncGetterReservesConditionalReceiverNames(string expression)
	{
		var source = $$"""
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM
			{
				public VM Child => null;
				public string Name => "ready";
				public void Refresh() { }
			}
			public static class Scenario
			{
				public static Task<string> RunCallback(System.Action callback)
				{
					callback();
					return Task.FromResult("ready");
				}
				public static string Run()
				{
					var label = new Label { BindingContext = new VM() };
					label.SetBinding(Label.TextProperty,
						Binding.Create(static async (VM __mauiConditional000) => await {{expression}}));
					return label.Text ?? "ready";
				}
			}
			""";
		var receiverOffset = source.IndexOf("__mauiConditional000.Child?", StringComparison.Ordinal);
		var name = $"__mauiConditional{receiverOffset}";
		Assert.Equal("__mauiConditional000".Length, name.Length);
		Assert.Equal("ready", RunScenario(source.Replace("__mauiConditional000", name, StringComparison.Ordinal),
			checkGenerated: text => Assert.Contains($"is {{ }} {name}_", text, StringComparison.Ordinal)));
	}

	[Fact]
	public void ExplicitAsyncGetterPreservesKnownReflectionReceiver()
	{
		const string source = """
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM { public string Name => "ready"; }
			public static class Scenario
			{
				public static string Run()
				{
					var label = new Label { BindingContext = new VM() };
					label.SetBinding(Label.TextProperty, Binding.Create(static async (VM vm) =>
						await Task.FromResult((typeof(VM)!).GetProperties().Length.ToString())));
					return label.Text;
				}
			}
			""";
		Assert.Equal("1", RunScenario(source, checkGenerated: text => Assert.Contains("(typeof(global::VM)!).GetProperties()", text, StringComparison.Ordinal)));
	}

	[Fact]
	public void ExplicitAsyncGetterPreservesAnnotatedReflectionReceiver()
	{
		const string source = """
			using System;
			using System.Diagnostics.CodeAnalysis;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM
			{
				[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)]
				public Type ModelType => typeof(Model);
			}
			public sealed class Model { public string Name => "ready"; }
			public static class Scenario
			{
				public static string Run()
				{
					var label = new Label { BindingContext = new VM() };
					label.SetBinding(Label.TextProperty, Binding.Create(static async (VM vm) =>
						await Task.FromResult(vm.ModelType.GetProperties().Length.ToString())));
					return label.Text;
				}
			}
			""";
		Assert.Equal("1", RunScenario(source, checkGenerated: text =>
			Assert.Contains("""ListenRequired(vm, "ModelType").ModelType.GetProperties()""", text, StringComparison.Ordinal)));
	}

	[Theory]
	[InlineData("DynamicallyAccessedMemberTypes.PublicProperties", "GetProperties", DynamicallyAccessedMemberTypes.PublicProperties, false)]
	[InlineData("DynamicallyAccessedMemberTypes.PublicMethods", "GetMethods", DynamicallyAccessedMemberTypes.PublicMethods, false)]
	[InlineData("DynamicallyAccessedMemberTypes.PublicMethods", "GetMethods", DynamicallyAccessedMemberTypes.PublicMethods, true)]
	[InlineData("DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.PublicProperties", "GetMethods", DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.PublicProperties, false)]
	[InlineData(null, "GetProperties", DynamicallyAccessedMemberTypes.None, false)]
	public void ExplicitAsyncGetterPreservesAnnotatedReflectionIndexer(string? flags, string reflectionMethod, DynamicallyAccessedMemberTypes expectedFlags, bool nullableGetter)
	{
		var annotation = flags is null ? "" : $"[DynamicallyAccessedMembers({flags})]";
		var source = $$"""
			using System;
			using System.Collections.Generic;
			using System.ComponentModel;
			using System.Diagnostics.CodeAnalysis;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM
			{
				public Registry Registry { get; } = new();
				public Task<Registry> TypesTask => Task.FromResult(Registry);
			}
			public sealed class Model { public string Name => "ready"; }
			public sealed class Registry : INotifyPropertyChanged
			{
				bool ready;
				{{(nullableGetter ? "" : annotation)}}
				public Type{{(nullableGetter ? "?" : "")}} this[int index]
				{
					{{(nullableGetter ? $"[return: DynamicallyAccessedMembers({flags})]" : "")}}
					get => ready ? typeof(Model) : throw new KeyNotFoundException();
				}
				public event PropertyChangedEventHandler? PropertyChanged;
				public void Load()
				{
					ready = true;
					PropertyChanged?.Invoke(this, new("Item[]"));
				}
			}
			public static class Scenario
			{
				public static (string, string) Run()
				{
					var vm = new VM();
					var label = new Label { BindingContext = vm };
					label.SetBinding(Label.TextProperty, static async (VM model) =>
						(await model.TypesTask)[0]{{(nullableGetter ? "!" : "")}}.{{reflectionMethod}}().Length > 0 ? "ready" : "empty", fallbackValue: "missing");
					var missing = label.Text;
					vm.Registry.Load();
					return (missing, label.Text);
				}
			}
			""";
		Assert.Equal(("missing", "ready"), Assert.IsType<(string, string)>(RunScenario(source, checkGeneratedCompilation: (compilation, trees) =>
		{
			var reflectionCall = Assert.Single(trees.SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<MemberAccessExpressionSyntax>()),
				member => member.Name.Identifier.ValueText == reflectionMethod);
			var receiver = Assert.IsAssignableFrom<IMethodSymbol>(compilation.GetSemanticModel(reflectionCall.SyntaxTree).GetSymbolInfo(reflectionCall.Expression).Symbol);
			var annotationType = compilation.GetTypeByMetadataName(typeof(DynamicallyAccessedMembersAttribute).FullName!);
			var attributes = receiver.GetReturnTypeAttributes().Where(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, annotationType));
			if (expectedFlags == DynamicallyAccessedMemberTypes.None)
				Assert.Empty(attributes);
			else
				Assert.Equal((int)expectedFlags, Assert.Single(attributes).ConstructorArguments[0].Value);
		})));
	}

	[Theory]
	[InlineData("await vm.NameTask")]
	[InlineData("await (vm?.NameTask ?? Task.FromResult(\"missing\"))")]
	public void ExplicitAsyncGetterObservesSiblingGeneratedProperty(string expression)
	{
		var source = $$"""
			using System;
			using System.ComponentModel;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class ObservablePropertyAttribute : Attribute { }
			public sealed partial class VM : INotifyPropertyChanged
			{
				[ObservableProperty] Task<string> _nameTask = Task.FromResult("ready");
				public event PropertyChangedEventHandler? PropertyChanged;
				public void Rename()
				{
					_nameTask = Task.FromResult("changed");
					PropertyChanged?.Invoke(this, new(nameof(NameTask)));
				}
			}
			public static class Scenario
			{
				public static string Run()
				{
					var vm = new VM();
					var label = new Label { BindingContext = vm };
					label.SetBinding(Label.TextProperty, Binding.Create(static async Task<string> (VM vm) => {{expression}}));
					if (label.Text != "ready") return "initial failed";
					vm.Rename();
					return label.Text;
				}
			}
			""";
		const string sibling = """
			public sealed partial class VM
			{
				public System.Threading.Tasks.Task<string> NameTask => _nameTask;
			}
			""";
		Assert.Equal("changed", RunScenario(source, sibling));
	}

	[Theory]
	[InlineData("await vm.User.NameTask", false)]
	[InlineData("await (vm.User?.NameTask)!", false)]
	[InlineData("await (vm.User?.Nested.NameTask)!", true)]
	public void ExplicitAsyncGetterObservesReadsAfterSiblingGeneratedProperty(string expression, bool nested)
	{
		var source = $$"""
			using System;
			using System.ComponentModel;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class ObservablePropertyAttribute : Attribute { }
			public sealed partial class VM
			{
				[ObservableProperty] User _user = new();
			}
			public sealed class User : UserBase
			{
				public UserBase Nested { get; private set; } = new();
				public void ReplaceNested()
				{
					Nested = new();
					Nested.Rename();
					Notify(nameof(Nested));
				}
			}
			public class UserBase : INotifyPropertyChanged
			{
				public Task<string> NameTask { get; private set; } = Task.FromResult("ready");
				public event PropertyChangedEventHandler? PropertyChanged;
				public void Rename(string value = "changed")
				{
					NameTask = Task.FromResult(value);
					Notify(nameof(NameTask));
				}
				protected void Notify(string name) => PropertyChanged?.Invoke(this, new(name));
			}
			public static class Scenario
			{
				public static string Run()
				{
					var vm = new VM();
					var label = new Label { BindingContext = vm };
					label.SetBinding(Label.TextProperty, Binding.Create(static async Task<string> (VM vm) => {{expression}}));
					if (label.Text != "ready") return "initial failed";
					{{(nested ? """
						vm.User.ReplaceNested();
						if (label.Text != "changed") return "replacement failed";
						vm.User.Nested.Rename("nested update");
						""" : "vm.User.Rename();")}}
					return label.Text;
				}
			}
			""";
		const string sibling = "public sealed partial class VM { public User User => _user; }";
		Assert.Equal(nested ? "nested update" : "changed", RunScenario(source, sibling));
	}

	[Theory]
	[InlineData("int")]
	[InlineData("int?")]
	public void ExplicitAsyncGetterObservesLiftedValueAfterSiblingGeneratedProperty(string propertyType)
	{
		var source = $$"""
			using System;
			using System.ComponentModel;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class ObservablePropertyAttribute : Attribute { }
			public sealed partial class VM { [ObservableProperty] User? _user = new(); }
			public sealed class User : INotifyPropertyChanged
			{
				public Counter Nested { get; private set; } = new() { Count = 1 };
				public event PropertyChangedEventHandler? PropertyChanged;
				public void Replace()
				{
					Nested = new() { Count = 2 };
					PropertyChanged?.Invoke(this, new(nameof(Nested)));
				}
			}
			public sealed class Counter : INotifyPropertyChanged
			{
				public {{propertyType}} Count { get; set; }
				public event PropertyChangedEventHandler? PropertyChanged;
				public void Increment()
				{
					Count++;
					PropertyChanged?.Invoke(this, new(nameof(Count)));
				}
			}
			public static class Scenario
			{
				public static (string, string, string) Run()
				{
					var vm = new VM();
					var label = new Label { BindingContext = vm };
					label.SetBinding(Label.TextProperty, Binding.Create(static async Task<int?> (VM vm)
						=> await Task.FromResult(vm.User?.Nested.Count)));
					var initial = label.Text;
					vm.User!.Replace();
					var replacement = label.Text;
					vm.User.Nested.Increment();
					return (initial, replacement, label.Text);
				}
			}
			""";
		const string sibling = "public sealed partial class VM { public User? User => _user; }";
		Assert.Equal(("1", "2", "3"), Assert.IsType<(string, string, string)>(RunScenario(source, sibling)));
	}

	[Theory]
	[InlineData("(await (vm.Child?.EchoAsync(new { Name = \"ready\" }) ?? Task.FromResult(new { Name = \"missing\" }))).Name")]
	[InlineData("(await Task.FromResult(vm.Child?.Echo(new { Name = \"ready\" })))?.Name ?? \"missing\"")]
	[InlineData("(await Task.FromResult(vm.Child?.EchoPair(new { Name = \"ready\" })))?.Item1.Name ?? \"missing\"")]
	public void ExplicitAsyncGetterPreservesConditionalAccessWithAnonymousResult(string expression)
	{
		var source = $$"""
			using System.ComponentModel;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM { public Child? Child { get; init; } }
			public sealed class Child : INotifyPropertyChanged
			{
				public int Calls { get; private set; }
				public Task<T> EchoAsync<T>(T value) { Calls++; return Task.FromResult(value); }
				public T Echo<T>(T value) { Calls++; return value; }
				public (T, int) EchoPair<T>(T value) => (value, ++Calls);
				public event PropertyChangedEventHandler? PropertyChanged;
				public void Refresh() => PropertyChanged?.Invoke(this, new(null));
			}
			public static class Scenario
			{
				public static (string, string, int, int) Run()
				{
					var child = new Child();
					var label = new Label();
					label.SetBinding(Label.TextProperty, Binding.Create(static async (VM vm) => {{expression}}));
					label.BindingContext = new VM();
					var missing = label.Text;
					label.BindingContext = new VM { Child = child };
					var callsAfterAssignment = child.Calls;
					child.Refresh();
					return (missing, label.Text, callsAfterAssignment, child.Calls);
				}
			}
			""";
		Assert.Equal(("missing", "ready", 1, 2), Assert.IsType<(string, string, int, int)>(RunScenario(source)));
	}

	[Theory]
	[InlineData("await Read()")]
	[InlineData("await Run(Read)")]
	public void ExplicitAsyncGetterReportsEnclosingLocalFunctionAtTheCaller(string expression)
	{
		var source = $$"""
			using System;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM { }
			public class Program
			{
				public static BindingBase Make()
				{
					static Task<string> Read() => Task.FromResult("ready");
					return Binding.Create(static async (VM vm) => {{expression}});
				}
				public static Task<string> Run(Func<Task<string>> read) => read();
				public static void Main() { }
			}
			""";
		var diagnostic = Assert.Single(SourceGenHelpers.Run(source).SourceGeneratorDiagnostics);
		Assert.Equal("BSG0017", diagnostic.Id);
		Assert.Equal("Read", source.Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length));
	}

	[Fact]
	public void ExplicitAsyncGetterReportsUnboundTypeParameterAtTheCaller()
	{
		const string source = """
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM { public Task<string> ReadAsync<T>() => Task.FromResult("ready"); }
			public class Program
			{
				public static BindingBase Make<T>() => Binding.Create(static async (VM vm) => await vm.ReadAsync<T>());
				public static void Main() { }
			}
			""";
		var diagnostic = Assert.Single(SourceGenHelpers.Run(source).SourceGeneratorDiagnostics);
		Assert.Equal("BSG0014", diagnostic.Id);
		Assert.Equal("T", source.Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length));
	}

	[Fact]
	public void ExplicitAsyncGetterCanUseNameofAnEnclosingTypeParameter()
	{
		const string source = """
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM { public Task<string> ReadAsync(string name) => Task.FromResult(name); }
			public static class Scenario
			{
				public static string Run() => Make<int>();
				static string Make<T>()
				{
					var label = new Label { BindingContext = new VM() };
					label.SetBinding(Label.TextProperty, static async (VM vm) => await vm.ReadAsync(nameof(T)));
					return label.Text;
				}
			}
			""";
		Assert.Equal("T", RunScenario(source));
	}

	[Theory]
	[InlineData("static (VM vm) => vm.Value")]
	[InlineData("static (VM vm, CancellationToken ct) => vm.Read(ct)")]
	[InlineData("static async (VM vm) => await vm.ReadAsync()")]
	[InlineData("static async (VM vm, CancellationToken ct) => await vm.ReadAsync(ct)")]
	public void GettersAndSettersSupportOptionalCancellation(string getter)
	{
		foreach (var setter in new[]
		{
			"static (vm, value) => vm.Write(value)",
			"static (vm, value, ct) => vm.Write(value, ct)",
			"static async (vm, value) => await vm.WriteAsync(value)",
			"static async (vm, value, ct) => await vm.WriteAsync(value, ct)",
		})
		{
			foreach (var create in new[] { false, true })
			{
				var setterName = setter.Contains("async", StringComparison.Ordinal) ? "asyncSetter" : "setter";
				var arguments = $"getter: {getter}, {setterName}: {setter}, mode: BindingMode.TwoWay";
				var binding = create ? $"Binding.Create({arguments})" : arguments;
				var source = $$"""
					using System.Threading;
					using System.Threading.Tasks;
					using Microsoft.Maui.Controls;
					public sealed class VM
					{
						public string Value { get; private set; } = "ready";
						public string Read(CancellationToken ct) => Value;
						public Task<string> ReadAsync(CancellationToken ct = default) => Task.FromResult(Value);
						public void Write(string value) => Value = value;
						public void Write(string value, CancellationToken ct) => Value = value;
						public Task WriteAsync(string value, CancellationToken ct = default) { Value = value; return Task.CompletedTask; }
					}
					public static class Scenario
					{
						public static string Run()
						{
							var vm = new VM();
							var entry = new Entry { BindingContext = vm };
							entry.SetBinding(Entry.TextProperty, {{binding}});
							if (entry.Text != "ready") return "getter failed";
							entry.Text = "edited";
							return vm.Value;
						}
					}
					""";
				var generated = SourceGenHelpers.Run(source + "\npublic class Program { public static void Main() { } }");
				AssertExtensions.AssertNoDiagnostics(generated);
				Assert.Equal(setter.Contains("async", StringComparison.Ordinal), generated.Binding!.BindBackReturnsTask);
				Assert.Equal("edited", RunScenario(source));
			}
		}
	}

	[Fact]
	public void TaskGetterWithValueSetterRequiresExplicitAwait()
	{
		const string source = """
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM
			{
				public Task<string> ReadAsync() => Task.FromResult("ready");
				public void Write(string value) { }
			}
			public static class Program
			{
				public static void Main() => Binding.Create(
					static (VM vm) => vm.ReadAsync(),
					static (VM vm, string value) => vm.Write(value));
			}
			""";
		var result = SourceGenHelpers.Run(source);
		Assert.Equal("BSG0013", Assert.Single(result.SourceGeneratorDiagnostics).Id);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ExplicitTaskReturnTypeWithTaskTypedSetterReportsDiagnostic(bool create)
	{
		const string arguments = "static async Task<string> (VM vm) => await vm.ReadAsync(), setter: static (vm, value) => vm.LastAssigned = value";
		var call = create ? $"Binding.Create({arguments});" : $"new Entry().SetBinding(Entry.TextProperty, {arguments});";
		var source = $$"""
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM
			{
				public Task<string> ReadAsync() => Task.FromResult("ready");
				public object? LastAssigned { get; set; }
			}
			public static class Program
			{
				public static void Main() { {{call}} }
			}
			""";
		var result = SourceGenHelpers.Run(source);
		Assert.Equal("BSG0016", Assert.Single(result.SourceGeneratorDiagnostics).Id);
	}

	[Theory]
	[InlineData(false, "setter: static (vm, value) => vm.LastAssigned = value")]
	[InlineData(true, "setter: static (vm, value) => vm.LastAssigned = value")]
	[InlineData(false, "setter: static (vm, value) => vm.LastAssigned = value", false)]
	[InlineData(true, "setter: static (vm, value) => vm.LastAssigned = value", false)]
	[InlineData(false, "setter: VM.Assign", false)]
	[InlineData(true, "setter: VM.Assign")]
	[InlineData(false, "setter: static (vm, value, ct) => vm.LastAssigned = value")]
	[InlineData(true, "setter: static (vm, value, ct) => vm.LastAssigned = value")]
	[InlineData(false, "setter: static (vm, value, ct) => vm.LastAssigned = value", false)]
	[InlineData(true, "setter: static (vm, value, ct) => vm.LastAssigned = value", false)]
	[InlineData(false, "asyncSetter: static (vm, value) => vm.AssignAsync(value)")]
	[InlineData(true, "asyncSetter: static (vm, value) => vm.AssignAsync(value)")]
	[InlineData(false, "asyncSetter: static (vm, value, ct) => vm.AssignAsync(value)")]
	[InlineData(true, "asyncSetter: static (vm, value, ct) => vm.AssignAsync(value)")]
	[InlineData(false, "asyncSetter: static (vm, value, ct) => vm.AssignAsync(value)", false)]
	[InlineData(true, "asyncSetter: static (vm, value, ct) => vm.AssignAsync(value)", false)]
	public void AsyncGetterSupportsBroadSetter(bool create, string setter, bool cancellationAware = true)
	{
		var getter = cancellationAware
			? "static async (VM vm, CancellationToken ct) => await vm.ReadAsync(ct)"
			: "static async (VM vm) => await vm.ReadAsync(default)";
		var source = $$"""
			using System.Threading;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM
			{
				public Task<string> ReadAsync(CancellationToken token) => Task.FromResult("ready");
				public object LastAssigned { get; set; }
				public static void Assign(VM vm, string value) => vm.LastAssigned = value;
				public static void Assign(VM vm, object value) => vm.LastAssigned = "wrong overload";
				public Task AssignAsync(object value) { LastAssigned = value; return Task.CompletedTask; }
			}
			public static class Scenario
			{
				public static (string, object) Run()
				{
					var vm = new VM();
					var target = new Entry { BindingContext = vm };
					{{(create ? "target.SetBinding(Entry.TextProperty, Binding.Create(" : "target.SetBinding(Entry.TextProperty, ")}}
						{{getter}},
						{{setter}},
						mode: BindingMode.TwoWay{{(create ? ")" : "")}});
					var read = target.Text;
					target.Text = "edited";
					return (read, vm.LastAssigned);
				}
			}
			""";
		Assert.Equal(("ready", "edited"), Assert.IsType<(string, object)>(RunScenario(source)));
	}

	[Fact]
	public void AsyncGetterWithPositionalDefaultDoesNotBindASetter()
	{
		const string source = """
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM { public Task<string> Value => Task.FromResult("ready"); }
			public static class Scenario
			{
				public static string Run()
				{
					var target = new Entry { BindingContext = new VM() };
					target.SetBinding(Entry.TextProperty, static async (VM vm) => await vm.Value, default);
					return target.Text;
				}
			}
			""";
		Assert.Equal("ready", RunScenario(source));
	}

	[Fact]
	public void AsyncGetterSupportsBroadSetterOnAGeneratedNamedTarget()
	{
		const string source = """
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM
			{
				public Task<string> Value => Task.FromResult("ready");
				public object LastAssigned { get; set; }
			}
			public partial class Scenario
			{
				public static object Run()
				{
					var vm = new VM();
					var scenario = new Scenario();
					scenario.Named.BindingContext = vm;
					scenario.Named.SetBinding(Entry.TextProperty, static async (VM vm) => await vm.Value,
						setter: static (vm, value) => vm.LastAssigned = value);
					scenario.Named.Text = "edited";
					return vm.LastAssigned;
				}
			}
			""";
		const string sibling = """
			public partial class Scenario { private Microsoft.Maui.Controls.Entry Named = new(); }
			""";
		Assert.Equal("edited", RunScenario(source, sibling));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void OverloadedSetterMethodGroupPrefersLegacySetter(bool create)
	{
		var source = $$"""
			using System.Threading;
			using Microsoft.Maui.Controls;
			public sealed class VM
			{
				public string Name { get; private set; } = "ready";
				public static void Write(VM vm, string value) => vm.Name = value;
				public static void Write(VM vm, string value, CancellationToken token) => vm.Name = "wrong overload";
			}
			public static class Scenario
			{
				public static (string, string) Run()
				{
					var vm = new VM();
					var target = new Entry { BindingContext = vm };
					{{(create ? "target.SetBinding(Entry.TextProperty, Binding.Create(" : "target.SetBinding(Entry.TextProperty, ")}}
						static (VM vm) => vm.Name, setter: VM.Write,
						mode: BindingMode.TwoWay{{(create ? ")" : "")}});
					var read = target.Text;
					target.Text = "edited";
					return (read, vm.Name);
				}
			}
			""";
		Assert.Equal(("ready", "edited"), Assert.IsType<(string, string)>(RunScenario(source)));
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	[InlineData(false, true, true)]
	[InlineData(true, true, true)]
	[InlineData(false, true, true, true)]
	[InlineData(true, true, true, true)]
	[InlineData(false, true, true, false, true)]
	[InlineData(true, false, true, false, true)]
	[InlineData(false, false, true, false, false, true)]
	[InlineData(true, false, true, false, false, true)]
	[InlineData(false, true, true, false, false, true)]
	[InlineData(true, true, true, false, false, true)]
	[InlineData(false, false, true, false, false, true, true)]
	[InlineData(true, false, true, false, false, true, true)]
	[InlineData(false, true, true, false, false, true, true)]
	[InlineData(true, true, true, false, false, true, true)]
	[InlineData(false, false, true, false, false, false, true)]
	[InlineData(true, false, true, false, false, false, true)]
	[InlineData(false, true, true, false, false, false, true)]
	[InlineData(true, true, true, false, false, false, true)]
	public void RawTaskGetterPreservesTask(bool create, bool cancellationAware, bool inferredSetter = false, bool valueTask = false, bool methodGroup = false, bool tokenSetter = false, bool asyncSetter = false)
	{
		var getter = cancellationAware ? "static (VM vm, CancellationToken ct) => vm.Value" : "static (VM vm) => vm.Value";
		var setter = methodGroup ? "VM.Assign"
			: asyncSetter ? (tokenSetter ? "static (vm, value, ct) => vm.AssignAsync(value)" : "static (vm, value) => vm.AssignAsync(value)")
			: tokenSetter ? "static (vm, value, ct) => vm.LastAssigned = value"
			: cancellationAware && !inferredSetter ? "static (VM vm, Task<string> value) => vm.LastAssigned = value"
			: "static (vm, value) => vm.LastAssigned = value";
		var taskType = valueTask ? "ValueTask<string>" : "Task<string>";
		var createTask = valueTask ? "new ValueTask<string>" : "Task.FromResult";
		var equal = valueTask ? "Equals" : "ReferenceEquals";
		var source = $$"""
			using System.Threading;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class VM
			{
				public {{taskType}} Value { get; } = {{createTask}}("ready");
				public object LastAssigned { get; set; }
				public static void Assign(VM vm, {{taskType}} value) => vm.LastAssigned = value;
				public static void Assign(VM vm, object value) => vm.LastAssigned = "wrong overload";
				public Task AssignAsync(object value) { LastAssigned = value; return Task.CompletedTask; }
			}
			public sealed class Scenario : BindableObject
			{
				public static readonly BindableProperty ResultProperty = BindableProperty.Create("Result", typeof(object), typeof(Scenario));
				public static bool Run()
				{
					var vm = new VM();
					var target = new Scenario { BindingContext = vm };
					{{(create ? "target.SetBinding(ResultProperty, Binding.Create(" : "target.SetBinding(ResultProperty, ")}}
						{{getter}}, {{(asyncSetter ? "asyncSetter" : "setter")}}: {{setter}},
						mode: BindingMode.TwoWay{{(create ? ")" : "")}});
					var read = {{equal}}(vm.Value, target.GetValue(ResultProperty));
					var edited = {{createTask}}("edited");
					target.SetValue(ResultProperty, edited);
					return read && {{equal}}(edited, vm.LastAssigned);
				}
			}
			""";
		Assert.Equal(true, RunScenario(source));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RawTaskSubclassPreservesValue(bool create)
	{
		var source = $$"""
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			public sealed class PendingTask() : Task<string>(() => "ready") { }
			public sealed class VM { public PendingTask Pending { get; } = new(); }
			public sealed class Scenario : BindableObject
			{
				public static readonly BindableProperty ResultProperty = BindableProperty.Create("Result", typeof(object), typeof(Scenario));
				public static bool Run()
				{
					var vm = new VM();
					var target = new Scenario { BindingContext = vm };
					{{(create ? "target.SetBinding(ResultProperty, Binding.Create(" : "target.SetBinding(ResultProperty, ")}}
						static (VM vm) => vm.Pending, mode: BindingMode.OneWay{{(create ? ")" : "")}});
					return ReferenceEquals(vm.Pending, target.GetValue(ResultProperty));
				}
			}
			""";
		Assert.Equal(true, RunScenario(source));
	}

	[Theory]
	[InlineData("", "new { Name = \"ready\" }", "Name")]
	[InlineData("", "Wrap(new { Name = \"ready\" })", "Value.Name")]
	[InlineData("using var = Payload;", "new Payload()", "Name")]
	public void AsyncGetterPreservesCallbackLocalType(string alias, string initializer, string member)
	{
		var source = $$"""
			using System;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			using static Helpers;
			{{alias}}
			public sealed class Payload { public string Name => "ready"; }
			public static class Helpers
			{
				public static (T Value, bool Success) Wrap<T>(T value) => (value, true);
			}
			public sealed class VM
			{
				public Task<string> Read(Func<string> callback) => Task.FromResult(callback());
			}
			public static class Scenario
			{
				public static string Run()
				{
					Entry entry = new() { BindingContext = new VM() };
					entry.SetBinding(Entry.TextProperty, static async (VM vm) => await vm.Read(static () =>
					{
						var item = {{initializer}};
						return item.{{member}};
					}));
					return entry.Text;
				}
			}
			""";
		Assert.Equal("ready", RunScenario(source));
	}

	[Fact]
	public void AmbiguousObservableLeafRemainsRaw()
	{
		const string source = """
			using System;
			using Microsoft.Maui.Controls;
			public sealed class VM
			{
				public AmbiguousValues Value { get; } = new();
			}
			public sealed class AmbiguousValues : IObservable<string>, IObservable<int>
			{
				public int SubscriptionCount { get; private set; }
				IDisposable IObservable<string>.Subscribe(IObserver<string> observer) =>
					Subscribe();
				IDisposable IObservable<int>.Subscribe(IObserver<int> observer) =>
					Subscribe();

				IDisposable Subscribe()
				{
					SubscriptionCount++;
					throw new InvalidOperationException("The raw binding must not subscribe.");
				}
			}
			public sealed class Scenario : BindableObject
			{
				public static readonly BindableProperty ResultProperty =
					BindableProperty.Create("Result", typeof(object), typeof(Scenario));

				public static (bool Preserved, int SubscriptionCount) Run()
				{
					var vm = new VM();
					var target = new Scenario { BindingContext = vm };
					target.SetBinding(ResultProperty, static (VM vm) => vm.Value);
					return (ReferenceEquals(vm.Value, target.GetValue(ResultProperty)), vm.Value.SubscriptionCount);
				}
			}
			""";

		var result = SourceGenHelpers.Run(source + "\npublic class Program { public static void Main() { } }");
		AssertExtensions.AssertNoDiagnostics(result);
		Assert.NotNull(result.Binding);
		Assert.Null(result.Binding.AsyncExpression);
		Assert.Null(result.Binding.AsyncResultType);
		var (preserved, subscriptionCount) = Assert.IsType<(bool, int)>(RunScenario(source));
		Assert.True(preserved);
		Assert.Equal(0, subscriptionCount);
	}

	static object? RunScenario(string source, string? sibling = null, Action<string>? checkGenerated = null,
		Action<Compilation, IEnumerable<SyntaxTree>>? checkGeneratedCompilation = null)
	{
		var compilation = ((CSharpCompilation)SourceGenHelpers.CreateCompilation(source))
			.AddReferences(MetadataReference.CreateFromFile(typeof(System.ComponentModel.INotifyPropertyChanged).Assembly.Location))
			.AddReferences(MetadataReference.CreateFromFile(typeof(Enumerable).Assembly.Location))
			.AddReferences(MetadataReference.CreateFromFile(typeof(System.Dynamic.ExpandoObject).Assembly.Location),
				MetadataReference.CreateFromFile(typeof(Microsoft.CSharp.RuntimeBinder.Binder).Assembly.Location))
			.WithAssemblyName($"AsyncBinding_{Guid.NewGuid():N}")
			.WithOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
		var driver = SourceGenHelpers.CreateDriver([new BindingSourceGenerator().AsSourceGenerator()]);
		driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics, TestContext.Current.CancellationToken);
		Assert.Empty(diagnostics);
		if (checkGenerated is not null)
			checkGenerated(string.Join("\n", output.SyntaxTrees.Skip(compilation.SyntaxTrees.Count())));
		checkGeneratedCompilation?.Invoke(output, output.SyntaxTrees.Skip(compilation.SyntaxTrees.Count()));
		if (sibling is not null)
			output = output.AddSyntaxTrees(CSharpSyntaxTree.ParseText(sibling, (CSharpParseOptions)compilation.SyntaxTrees.First().Options));
		using var stream = new MemoryStream();
		var emitted = output.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
		var previous = DispatcherProvider.Current;
		DispatcherProvider.SetCurrent(new ImmediateDispatcher());
		try
		{
			var assembly = Assembly.Load(stream.ToArray());
			return assembly.GetType("Scenario")!.GetMethod("Run")!.Invoke(null, null);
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
}
