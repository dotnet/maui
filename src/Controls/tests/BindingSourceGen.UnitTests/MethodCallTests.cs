using System.ComponentModel;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.BindingSourceGen;
using Microsoft.Maui.Dispatching;
using Xunit;

namespace BindingSourceGen.UnitTests;

[Collection("Dispatcher provider")]
public class MethodCallTests
{
	[Theory]
	[InlineData("vm.ReadName()", false)]
	[InlineData("vm.ReadName().FirstName", true)]
	[InlineData("vm?.ReadName()?.FirstName", true)]
	[InlineData("vm.ReadValue().FirstName", false)]
	[InlineData("vm?.ReadValue().FirstName", false)]
	[InlineData("vm.ReadValue().Person.FirstName", true)]
	[InlineData("vm.ReadValue().Nested.Person.FirstName", false)]
	[InlineData("vm.ReadPeople()[0].FirstName", true)]
	[InlineData("vm.ReadName().ReadName().FirstName", true)]
	[InlineData("(vm.ReadObject() as Person)?.FirstName", true)]
	public void GeneratesMethodPaths(string path, bool writable)
	{
		var source = $$"""
			using Microsoft.Maui.Controls;
			var label = new Label();
			label.SetBinding(Label.TextProperty, static (Person vm) => {{path}});

			public class Person
			{
				public string FirstName { get; set; } = "";
				public Person ReadName() => this;
				public Name ReadValue() => new Name();
				public Person[] ReadPeople() => new[] { this };
				public object ReadObject() => this;
			}
			public struct Name
			{
				public string FirstName { get; set; }
				public Person Person { get; set; }
				public Nested Nested { get; set; }
			}
			public struct Nested
			{
				public Person Person { get; set; }
			}
			""";

		var result = SourceGenHelpers.Run(source);

		AssertExtensions.AssertNoDiagnostics(result);
		Assert.NotNull(result.Binding);
		Assert.Equal(writable, result.Binding.SetterOptions.IsWritable);
		Assert.Contains(result.Binding.Path, part => part is MethodCall or ConditionalAccess { Part: MethodCall });
	}

	[Theory]
	[InlineData("#nullable enable")]
	[InlineData("#nullable disable")]
	public void ObservesReceiverAndReturnedProperties(string nullable)
	{
		var result = SourceGenHelpers.Run($$"""
			{{nullable}}
			using Microsoft.Maui.Controls;
			var label = new Label();
			label.SetBinding(Label.TextProperty, static (Person vm) => vm.ReadName().FirstName);

			public class Person
			{
				public string FirstName { get; set; } = "";
				public Person ReadName() => this;
			}
			""");

		AssertExtensions.AssertNoDiagnostics(result);
		var code = SourceGenHelpers.GetGeneratedBindingSource(result);
		Assert.Contains("listeners.Listen(source, \"ReadName\");", code, StringComparison.Ordinal);
		Assert.Contains("listeners.Listen(part1, \"FirstName\");", code, StringComparison.Ordinal);
		Assert.Contains(nullable == "#nullable enable" ? "source.ReadName()" : "source?.ReadName()", code, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("vm.ReadName(1 + vm.Value)", "public int Value; public string ReadName(int value) => \"\";")]
	[InlineData("vm.ReadName(value: 1)", "public string ReadName(int value) => \"\";")]
	[InlineData("vm.ReadName(ref vm.Value)", "public int Value; public string ReadName(ref int value) => \"\";")]
	[InlineData("vm.ReadName((int?)vm.Value)", "public int Value; public string ReadName(int? value) => \"\";")]
	[InlineData("vm.ReadName(1)", "public string ReadName(params int[] values) => \"\";")]
	[InlineData("vm.ReadName()", "public string ReadName(int value = 0) => \"\";")]
	[InlineData("vm.ReadName()", "public string ReadName(params int[] values) => \"\";")]
	[InlineData("Person.ReadName()", "public static string ReadName() => \"\";")]
	[InlineData("vm.ReadName()", "public System.Func<string> ReadName = () => \"\";")]
	public void RejectsUnsupportedInvocations(string path, string member)
	{
		var result = SourceGenHelpers.Run($$"""
			using Microsoft.Maui.Controls;
			var label = new Label();
			label.SetBinding(Label.TextProperty, static (Person vm) => {{path}});

			public class Person
			{
				{{member}}
			}
			""");

		var diagnostic = Assert.Single(result.SourceGeneratorDiagnostics);
		Assert.Equal("BSG0001", diagnostic.Id);
	}

	[Theory]
	[InlineData("vm.Read<Person>().FirstName", "Read<global::Person>()", true)]
	[InlineData("vm.Read<string>().Length", "Read<string>()", false)]
	[InlineData("vm.Read<int?[]>()[0]", "Read<int?[]>()", true)]
	[InlineData("vm.Read<System.Collections.Generic.List<Person>>()[0].FirstName", "Read<global::System.Collections.Generic.List<global::Person>>()", true)]
	[InlineData("vm.Read<(int Id, Person Owner)>().Owner.FirstName", "Read<(int Id, global::Person Owner)>()", true)]
	[InlineData("vm.Pair<Person, string>().FirstName", "Pair<global::Person, string>()", true)]
	public void SupportsClosedGenericMethods(string path, string call, bool writable)
	{
		var result = SourceGenHelpers.Run($$"""
			#nullable enable
			using Microsoft.Maui.Controls;
			var label = new Label();
			label.SetBinding(Label.TextProperty, static (Person vm) => {{path}});

			public class Person
			{
				public string FirstName { get; set; } = "";
				public T Read<T>() => default!;
				public T1 Pair<T1, T2>() => default!;
			}
			""");

		AssertExtensions.AssertNoDiagnostics(result);
		Assert.NotNull(result.Binding);
		Assert.Equal(writable, result.Binding.SetterOptions.IsWritable);
		var code = SourceGenHelpers.GetGeneratedBindingSource(result);
		Assert.True(code.Contains(call, StringComparison.Ordinal), code);
	}

	[Theory]
	[InlineData("vm.Read<T>()")]
	[InlineData("vm.Read<Hidden>()")]
	[InlineData("vm.Read<Hidden[]>()")]
	[InlineData("vm.Read<System.Collections.Generic.List<Hidden>>()")]
	public void RejectsGenericMethodsWithOpenOrInaccessibleTypeArguments(string path)
	{
		var result = SourceGenHelpers.Run($$"""
			using Microsoft.Maui.Controls;

			public class Person
			{
				public string Read<T>() => "";

				private class Hidden { }

				public static void Bind<T>(Label label)
					=> label.SetBinding(Label.TextProperty, static (Person vm) => {{path}});
			}
			""");

		var diagnostic = Assert.Single(result.SourceGeneratorDiagnostics);
		Assert.Equal("BSG0001", diagnostic.Id);
	}

	[Fact]
	public void RejectsTypeArgumentsNestedInOpenGenericTypes()
	{
		var result = SourceGenHelpers.Run($$"""
			using Microsoft.Maui.Controls;

			public class Person
			{
				public string Read<T>() => "";
			}

			public class Outer<T>
			{
				public class Inner { }

				public static void Bind(Label label)
					=> label.SetBinding(Label.TextProperty, static (Person vm) => vm.Read<Inner>());
			}
			""");

		var diagnostic = Assert.Single(result.SourceGeneratorDiagnostics);
		Assert.Equal("BSG0001", diagnostic.Id);
	}

	[Theory]
	[InlineData("#nullable enable")]
	[InlineData("#nullable disable")]
	public void GeneratesArgumentPathsAndConstants(string nullable)
	{
		var result = SourceGenHelpers.Run($$"""
			{{nullable}}
			using Microsoft.Maui.Controls;
			var label = new Label();
			label.SetBinding(Label.TextProperty, static (Person vm) => vm.Pick(vm.Child.Name, vm.Values[0], -2, "Hello", System.DayOfWeek.Monday).Name);
			public class Person
			{
				public Person Child { get; set; } = null!;
				public string Name { get; set; } = "";
				public int[] Values { get; set; } = [];
				public Person Pick(string name, int value, int offset, string prefix, System.DayOfWeek day) => this;
			}
			""");
		AssertExtensions.AssertNoDiagnostics(result);
		Assert.True(result.Binding!.SetterOptions.IsWritable);
		var code = SourceGenHelpers.GetGeneratedBindingSource(result);
		Assert.Contains("\"Child\"", code, StringComparison.Ordinal);
		Assert.Contains("\"Name\"", code, StringComparison.Ordinal);
		Assert.Contains("\"Values\"", code, StringComparison.Ordinal);
		Assert.Contains("__MauiCheckArgumentReceiver(source.Child, ref __mauiArgumentUnavailable).Name", code, StringComparison.Ordinal);
		Assert.Contains("(global::System.DayOfWeek)(1)", code, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("vm.Pick(vm.Number).Text")]
	[InlineData("vm.Pick(vm.Child?.Number).Text")]
	[InlineData("vm.Pick(vm.Pick(vm.Number).Number).Text")]
	[InlineData("vm.Pick(vm.Read(System.DayOfWeek.Monday).Number).Text")]
	[InlineData("vm.Read<int?>(vm.Child?.Number).Text")]
	[InlineData("vm.Read<double>(double.NaN).Text")]
	[InlineData("vm.Read<double>(double.PositiveInfinity).Text")]
	[InlineData("vm.Read<float>(float.NegativeInfinity).Text")]
	[InlineData("vm.Read<string?>(null).Text")]
	[InlineData("vm.Read<Model>(vm).Text")]
	[InlineData("vm.Read<object>(1f).Text")]
	[InlineData("vm.Read<object>(79228162514264337593543950335m).Text")]
	public void PreservesArgumentTypesAndNestedCalls(string path)
	{
		var result = SourceGenHelpers.Run($$"""
			#nullable enable
			using Microsoft.Maui.Controls;
			var label = new Label();
			label.SetBinding(Label.TextProperty, static (Model vm) => {{path}});
			public class Model
			{
				public int Number { get; set; }
				public Model? Child { get; set; }
				public string Text { get; set; } = "";
				public Model Pick(int value) => this;
				public Model Pick(int? value) => this;
				public Model Read<T>(T value) => this;
			}
			""");
		AssertExtensions.AssertNoDiagnostics(result);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void ArgumentReadsRespectMemorySafety(bool updatedRules, bool acceptsObligations)
	{
		var path = acceptsObligations ? "unsafe(vm.Pick(vm.Number).Text)" : "vm.Pick(vm.Number).Text";
		var result = SourceGenHelpers.RunWithMemorySafetyRules($$"""
			#nullable enable
			using Microsoft.Maui.Controls;
			public class Model
			{
				public unsafe int Number => 1;
				public string Text { get; set; } = "";
				public Model Pick(int number) => this;
				public static unsafe void Bind(Label label)
					=> label.SetBinding(Label.TextProperty, static (Model vm) => {{path}});
			}
			""", updatedRules, allowUnsafe: true);
		if (updatedRules && !acceptsObligations)
		{
			Assert.Equal("BSG0012", Assert.Single(result.SourceGeneratorDiagnostics).Id);
		}
		else
		{
			AssertExtensions.AssertNoDiagnostics(result);
		}
	}

	[Fact]
	public void NullReceiverDoesNotStopArgumentSubscriptions()
	{
		var values = RunScenario("""
			using System.ComponentModel;
			using Microsoft.Maui.Controls;
			public class Node : INotifyPropertyChanged
			{
				public Node? Receiver { get; set; }
				public Node Argument { get; set; } = null!;
				public string Name { get; set; } = "";
				public string Format(string name) => Name + name;
				public event PropertyChangedEventHandler? PropertyChanged;
				public void Raise(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var argument = new Node { Name = "A" };
					var vm = new Node { Argument = argument };
					var label = new Label { BindingContext = vm };
					label.SetBinding(Label.TextProperty, static (Node p) => p.Receiver?.Format(p.Argument.Name), BindingMode.OneWay);
					var initial = label.Text;
					vm.Receiver = new Node { Name = "Prefix:" };
					argument.Name = "B";
					argument.Raise("Name");
					var updated = label.Text;
					vm.Raise("Unrelated");
					return new[] { initial, updated, label.Text };
				}
			}
			""");
		Assert.Equal([null, "Prefix:B", "Prefix:B"], values);
	}

	[Fact]
	public void ThrowingArgumentDoesNotStopReceiverAndSiblingSubscriptions()
	{
		var values = RunScenario("""
			using System;
			using System.ComponentModel;
			using Microsoft.Maui.Controls;
			public class Node : INotifyPropertyChanged
			{
				public Node? Receiver { get; set; }
				public Node Sibling { get; set; } = null!;
				public string Name { get; set; } = "";
				public Node GetArgument() => Receiver ?? throw new InvalidOperationException();
				public string Format(string first, string second) => first + second;
				public event PropertyChangedEventHandler? PropertyChanged;
				public void Raise(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var vm = new Node { Sibling = new Node { Name = "A" } };
					var label = new Label { BindingContext = vm };
					label.SetBinding(Label.TextProperty,
						static (Node p) => p.Receiver?.Format(p.GetArgument().Name, p.Sibling.Name), BindingMode.OneWay);
					var initial = label.Text;
					vm.Receiver = new Node { Name = "Prefix:" };
					vm.Raise("Receiver");
					var receiverUpdated = label.Text;
					vm.Receiver = null;
					vm.Raise("Receiver");
					vm.Receiver = new Node { Name = "Second:" };
					vm.Sibling.Name = "B";
					vm.Sibling.Raise("Name");
					return new[] { initial, receiverUpdated, label.Text };
				}
			}
			""");
		Assert.Equal([null, "Prefix:A", "Second:B"], values);
	}

	[Fact]
	public void NullObjectInPathFallsBackAndGetterExceptionsAreThrown()
	{
		var values = RunScenario("""
			using System;
			using System.ComponentModel;
			using Microsoft.Maui.Controls;
			public class Node : INotifyPropertyChanged
			{
				public Node Child { get; set; } = null!;
				public Node? Conditional { get; set; }
				public bool Throw { get; set; }
				public string Name => Throw ? ((string)null!).Trim() : "Name";
				public event PropertyChangedEventHandler? PropertyChanged;
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var vm = new Node();
					var label = new Label { BindingContext = vm };
					label.SetBinding(Label.TextProperty, static (Node p) => p.Child.Name, BindingMode.OneWay, fallbackValue: "Fallback");
					var nullChild = label.Text;
					label.SetBinding(Label.TextProperty, static (Node p) => p.Conditional?.Child.Name, BindingMode.OneWay, fallbackValue: "Fallback", targetNullValue: "Null");
					var nullConditional = label.Text;
					string? thrown = null;
					try
					{
						label.BindingContext = new Node { Child = new Node { Throw = true } };
						label.SetBinding(Label.TextProperty, static (Node p) => p.Child.Name, BindingMode.OneWay, fallbackValue: "Fallback");
					}
					catch (NullReferenceException)
					{
						thrown = "NullReferenceException";
					}

					return new[] { nullChild, nullConditional, thrown };
				}
			}
			""");
		Assert.Equal(["Fallback", "Null", "NullReferenceException"], values);
	}

	[Fact]
	public void ConditionalMethodArgumentPassesNullWithoutFallingBack()
	{
		var values = RunScenario("""
			#nullable enable
			using Microsoft.Maui.Controls;
			public class Node
			{
				public Node? Child { get; set; }
				public Node Next { get; set; } = null!;
				public string Name { get; set; } = "";
				public Node Pick(string? name) => new Node { Name = name ?? "null argument" };
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var label = new Label { BindingContext = new Node() };
					label.SetBinding(Label.TextProperty, static (Node p) => p.Pick(p.Child?.Next.Name).Name,
						BindingMode.OneWay, fallbackValue: "fallback");
					var result = label.Text;
					label.BindingContext = new Node { Child = new Node() };
					return new[] { result, label.Text };
				}
			}
			""");
		Assert.Equal(["null argument", "fallback"], values);
	}

	[Theory]
	[InlineData("p.Child.Name")]
	[InlineData("p.Optional?.Child.Name")]
	[InlineData("p.Pick(p.Child.Name).Name")]
	[InlineData("p.Pick(p.Optional?.Child.Name).Name")]
	public void GeneratedTwoWaySetterSkipsNullIntermediate(string path)
	{
		var values = RunScenario($$"""
			#nullable enable
			using Microsoft.Maui.Controls;
			public class Node
			{
				public Node? Optional { get; set; }
				public Node Child { get; set; } = null!;
				public string Name { get; set; } = "";
				public Node Pick(string? name) => Child;
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var source = new Node { Child = new Node { Name = "initial" } };
					source.Optional = source;
					var label = new Label { BindingContext = source };
					label.SetBinding(Label.TextProperty, static (Node p) => {{path}},
						BindingMode.TwoWay, fallbackValue: "fallback");
					var initial = label.Text;
					source.Child = null!;
					label.Text = "ignored";
					var whenMissing = label.Text;
					source.Child = new Node();
					label.Text = "written";
					return new[] { initial, whenMissing, source.Child.Name };
				}
			}
			""");
		Assert.Equal(["initial", "ignored", "written"], values);
	}

	[Fact]
	public void GeneratedTwoWayStructSetterReevaluatesTheCollectionForWriteBack()
	{
		var values = RunScenario("""
			#nullable enable
			using System.Collections.Generic;
			using Microsoft.Maui.Controls;
			public struct Margin
			{
				public double Left { get; set; }
				public double Top { get; set; }
			}
			public class Model
			{
				public int Reads;
				public IList<Margin> First { get; } = new Margin[1];
				public IList<Margin> Second { get; } = new Margin[1];
				public IList<Margin> Margins => Reads++ % 2 == 0 ? First : Second;
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var source = new Model();
					var label = new Label { BindingContext = source };
					label.SetBinding(Label.RotationProperty, static (Model vm) => vm.Margins[0].Top, BindingMode.TwoWay);
					source.First[0] = new Margin { Left = 1, Top = 1 };
					source.Second[0] = new Margin { Left = 2, Top = 2 };
					source.Reads = 0;
					label.Rotation = 3;
					return [source.Reads.ToString(), $"{source.First[0].Left}:{source.First[0].Top}",
						$"{source.Second[0].Left}:{source.Second[0].Top}"];
				}
			}
			""");
		// Label.Rotation is a BindableProperty<double>, so this is a slim binding, which reads the path only to write back:
		// the copy comes from First, and the reevaluated collection that it's written back to is Second.
		Assert.Equal(["2", "1:1", "1:3"], values);
	}

	[Fact]
	public void GeneratedStructSetterRepeatsGuardedConditionalArgumentForCopyBack()
	{
		var values = RunScenario("""
			#nullable enable
			using Microsoft.Maui.Controls;
			public struct Margin { public double Top { get; set; } }
			public class Node
			{
				public Node? Optional { get; set; }
				public Node Child { get; set; } = null!;
				public string Name { get; set; } = "receiver";
				public Margin Margin { get; set; }
				public string Calls = "";
				public Node Pick(string? name)
				{
					Calls += name ?? "null";
					return this;
				}
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var source = new Node { Optional = new Node { Child = new Node() } };
					var label = new Label { BindingContext = source };
					label.SetBinding(Label.RotationProperty, static (Node p) => p.Pick(p.Optional?.Child.Name).Margin.Top,
						BindingMode.OneWayToSource);
					source.Calls = "";
					label.Rotation = 3;
					return [source.Calls, source.Margin.Top.ToString()];
				}
			}
			""");
		Assert.Equal(["receiverreceiver", "3"], values);
	}

	[Fact]
	public void GeneratedSetterEvaluatesArgumentsBeforeCheckingNullCallReceiver()
	{
		var values = RunScenario("""
			#nullable enable
			using System;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public static readonly InvalidOperationException Failure = new("argument");
				public bool Fail { get; set; }
				public Node Child { get; set; } = null!;
				public string Name { get; set; } = "";
				public string Read => Fail ? throw Failure : "read";
				public Node Pick(string value) => this;
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var source = new Node();
					source.Child = source;
					var label = new Label { BindingContext = source };
					label.SetBinding(Label.TextProperty, static (Node p) => p.Child.Pick(p.Read).Name, BindingMode.OneWayToSource);
					var original = source.Name;
					source.Child = null!;
					label.Text = "ignored";
					source.Fail = true;
					try { label.Text = "edit"; }
					catch (InvalidOperationException ex) { return [ReferenceEquals(ex, Node.Failure).ToString(), (source.Name == original).ToString()]; }
					return ["swallowed"];
				}
			}
			""");
		Assert.Equal(["True", "True"], values);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void GeneratedBindingDoesNotProbeArgumentsAfterUserException(bool getter, bool terminalCall)
	{
		var values = RunScenario($$"""
			#nullable enable
			using System;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public static readonly NullReferenceException Failure = new("user exception");
				public bool Fail { get; set; }
				public Node First => this;
				public Node Second => Fail ? null! : this;
				public string Read => Fail ? throw Failure : "read";
				public string Name { get; set; } = "";
				public Node Pick(string first, string second) => this;
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var source = new Node();
					var label = new Label { BindingContext = source };
					{{(getter ? "" : """
					label.SetBinding(Label.TextProperty, static (Node p) => p.Pick(p.First.Read, p.Second.Name).Name,
						BindingMode.OneWayToSource);
					""")}}
					source.Fail = true;
					try
					{
						{{(getter ? $$"""
						label.SetBinding(Label.TextProperty, static (Node p) => p.Pick(p.First.Read, p.Second.Name){{(terminalCall ? "" : ".Name")}},
							BindingMode.OneTime, fallbackValue: "fallback");
						""" : """label.Text = "edit";""")}}
					}
					catch (NullReferenceException ex) { return [ReferenceEquals(ex, Node.Failure).ToString()]; }
					return ["swallowed"];
				}
			}
			""");
		Assert.Equal(["True"], values);
	}

	[Theory]
	[InlineData("class")]
	[InlineData("struct")]
	public void GuardedConditionalArgumentCanAppearInMultipleSubscriberPrefixes(string resultKind)
	{
		var values = RunScenario($$"""
			#nullable enable
			using Microsoft.Maui.Controls;
			public class Node
			{
				public Node? Optional { get; set; }
				public Node Child { get; set; } = null!;
				public string Name { get; set; } = "";
				public Result Pick(string? name) => new Result { Child = new Leaf { Name = name ?? "missing" } };
			}
			public {{resultKind}} Result
			{
				public Leaf Child { get; set; }
			}
			public {{resultKind}} Leaf
			{
				public string Name { get; set; }
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var source = new Node { Optional = new Node { Child = new Node { Name = "expected" } } };
					var label = new Label { BindingContext = source };
					label.SetBinding(Label.TextProperty, static (Node p) => p.Pick(p.Optional?.Child.Name).Child.Name,
						BindingMode.OneWay, fallbackValue: "fallback");
					return [label.Text];
				}
			}
			""");
		Assert.Equal(["expected"], values);
	}

	[Theory]
	[InlineData("enable", "p.Items[0].Name", false)]
	[InlineData("enable", "p.Items[0].Name", true)]
	[InlineData("enable", "p[0].Name", false)]
	[InlineData("enable", "p[0].Name", true)]
	[InlineData("disable", "p.Child.Name", false)]
	[InlineData("disable", "p.Child.Name", true)]
	[InlineData("enable", "p.Parent?.Child.Name", false)]
	[InlineData("enable", "p.Parent?.Child.Name", true)]
	[InlineData("enable", "((Node)p.BoxedSelf)?.Child.Name", false)]
	[InlineData("enable", "((Node)p.BoxedSelf)?.Child.Name", true)]
	[InlineData("enable", "(p.BoxedSelf as Node)?.Child.Name", false)]
	[InlineData("enable", "(p.BoxedSelf as Node)?.Child.Name", true)]
	[InlineData("enable", "p.PrivateChild.Name", false)]
	[InlineData("enable", "p.PrivateChild.Name", true)]
	[InlineData("enable", "p.Child.PrivateName", false)]
	[InlineData("enable", "p.Child.PrivateName", true)]
	[InlineData("disable", "p.Child.PrivateName", false)]
	[InlineData("enable", "p.Child.@class", false)]
	[InlineData("enable", "p.Next.Name", false)]
	[InlineData("enable", "(p.AlternatingParent?.Children)[0].Name", false)]
	[InlineData("enable", "(p.AlternatingParent?.Children)[0].Name", true)]
	[InlineData("enable", "(p.Parent?.Child).Name", false)]
	[InlineData("enable", "(p.Parent?.Child).Name", true)]
	[InlineData("enable", "p.ReadChild().Name", false)]
	[InlineData("enable", "p.ReadChild().Name", true)]
	[InlineData("enable", "p.ReadChild(0).Name", false)]
	[InlineData("enable", "p.ReadChild(0).Name", true)]
	[InlineData("enable", "((Node)p.BoxedChild).Name", false)]
	[InlineData("enable", "((Node)p.BoxedChild).Name", true)]
	[InlineData("enable", "(p.BoxedChild as Node).Name", false)]
	[InlineData("enable", "(p.BoxedChild as Node).Name", true)]
	[InlineData("enable", "p.StructHolder.Child.Name", false)]
	[InlineData("enable", "p.StructHolder.Child.Name", true)]
	[InlineData("enable", "p.Indexed?[0].Name", false)]
	[InlineData("enable", "p.Indexed?[0].Name", true)]
	[InlineData("enable", "p.IndexedArray?[0].Name", false)]
	[InlineData("enable", "p.IndexedArray?[0].Name", true)]
	public void GeneratedOneTimeBindingReadsAlternatingReceiversOnce(string nullable, string path, bool swallow)
	{
		var values = RunScenario($$"""
			#nullable {{nullable}}
			using System;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public int Reads;
				public string Name { get; } = "live";
				public Node Child => Reads++ % 2 == 0 ? null! : this;
				public object BoxedChild => Child;
				public object BoxedSelf => this;
				Node PrivateChild => Child;
				string PrivateName => Name;
				string @class => Name;
				public Node[] Children => [this];
				public Node AlternatingParent => Child;
				public static BindingBase CreateBinding() => Binding.Create(static (Node p) => {{path}},
					BindingMode.OneTime, fallbackValue: "fallback", targetNullValue: "short circuit");
				public Holder StructHolder => new(this);
				public Node? Parent => this;
				public Node ReadChild() => Child;
				public Node ReadChild(int _) => Child;
				public Node[] Items => Reads++ % 2 == 0 ? null! : [this];
				public Node? Indexed => this;
				public Node[]? IndexedArray => Reads++ % 2 == 0 ? [null!] : [this];
				public Node this[int index] => Reads++ % 2 == 0 ? null! : this;
			}
			public readonly struct Holder(Node owner)
			{
				public Node Child => owner.Child;
			}
			public static class NodeExtensions
			{
				extension(Node node) { public Node Next => node.Child; }
			}
			public static class Scenario
			{
				public static string[] Run()
				{
					const string key = "Microsoft.Maui.Controls.SwallowCompiledBindingExceptions";
					AppContext.TryGetSwitch(key, out var previous);
					AppContext.SetSwitch(key, {{(swallow ? "true" : "false")}});
					try
					{
						var source = new Node();
						var label = new Label { BindingContext = source };
						label.SetBinding(Label.TextProperty, Node.CreateBinding());
						var first = label.Text;
						label.BindingContext = null;
						label.BindingContext = source;
						return [first, label.Text, source.Reads.ToString()];
					}
					finally { AppContext.SetSwitch(key, previous); }
				}
			}
			""");
		Assert.Equal(["fallback", "live", "2"], values);
	}

	[Fact]
	public void GeneratedGetterDoesNotTurnAnInvalidExplicitCastIntoFallback()
	{
		var values = RunScenario("""
			#nullable enable
			using System;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public object Child { get; } = new object();
				public string Name => "live";
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var label = new Label { BindingContext = new Node() };
					try
					{
						label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => ((Node)p.Child).Name,
							BindingMode.OneTime, fallbackValue: "fallback"));
					}
					catch (InvalidCastException) { return ["invalid cast"]; }
					return [label.Text];
				}
			}
			""");
		Assert.Equal(["invalid cast"], values);
	}

	[Theory]
	[InlineData("System.Type", "typeof(Model)")]
	[InlineData("System.Reflection.TypeDelegator", "new System.Reflection.TypeDelegator(typeof(Model))")]
	public void AnnotatedMethodArgumentReceiverStaysOnOriginalDataflowPath(string type, string value)
	{
		var result = SourceGenHelpers.Run($$"""
			#nullable enable
			using System.Diagnostics.CodeAnalysis;
			using Microsoft.Maui.Controls;
			var binding = Binding.Create(static (Model p) => p.Pick(p.ReflectedType.GetProperties().Length).Name, BindingMode.OneWay);

			public class Model
			{
				[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)]
				public {{type}} ReflectedType => {{value}};
				public Model Pick(int count) => this;
				public string Name => "";
			}
			""");
		AssertExtensions.AssertNoDiagnostics(result);
		var code = SourceGenHelpers.GetGeneratedBindingSource(result);
		var subscriber = code.IndexOf("subscriber: static", StringComparison.Ordinal);
		Assert.True(subscriber >= 0);
		Assert.Contains("(source.ReflectedType ?? throw __MauiMissingTypeReceiver(ref __mauiArgumentUnavailable)).GetProperties()", code.Substring(subscriber), StringComparison.Ordinal);
		Assert.DoesNotContain("__MauiCheckArgumentReceiver(source.ReflectedType", code, StringComparison.Ordinal);
	}

	[Fact]
	public void GeneratedConditionalGetterDistinguishesShortCircuitFromMissingReceiver()
	{
		var values = RunScenario("""
			#nullable enable
			using Microsoft.Maui.Controls;
			public class Node
			{
				public Node? Parent { get; set; }
				public Node Child { get; set; } = null!;
				public string Name { get; } = "live";
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var label = new Label { BindingContext = new Node() };
					label.SetBinding(Label.TextProperty, static (Node p) => p.Parent?.Child.Name,
						BindingMode.OneTime, fallbackValue: "fallback", targetNullValue: "short circuit");
					var shortCircuit = label.Text;
					label.BindingContext = new Node { Parent = new Node() };
					return [shortCircuit, label.Text];
				}
			}
			""");
		Assert.Equal(["short circuit", "fallback"], values);
	}

	[Fact]
	public void GeneratedBindingPreservesNamedIndexerOverload()
	{
		var values = RunScenario("""
			using Microsoft.Maui.Controls;
			public class Model
			{
				public Model Items => this;
				public string this[int other] => "int";
				public string this[long key] => "long";
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var label = new Label { BindingContext = new Model() };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Model p) => p.Items[key: 0], BindingMode.OneTime));
					return [label.Text];
				}
			}
			""");
		Assert.Equal(["long"], values);
	}

	[Theory]
	[InlineData("(p.Parent?.Child).Name")]
	[InlineData("((p.Parent?.Child.Next)).Name")]
	[InlineData("(p.Parent?.Child?.Next).Name")]
	[InlineData("(p.Parent?.ReadChild()).Name")]
	[InlineData("(p.Parent?.Child).Read()")]
	[InlineData("(p.Parent?.Child).Read(\"live\")")]
	[InlineData("(p.Parent?.Child?.Next).Read(\"live\")")]
	[InlineData("p.Format((p.Parent?.Child).Read(\"live\"))")]
	[InlineData("(p.Parent?[0])[0].Name")]
	[InlineData("p.Format((p.Parent?.Child).Name)")]
	public void ParenthesizedConditionalResultFallsBackWhenDereferenced(string getter)
	{
		var values = RunScenario($$"""
			using Microsoft.Maui.Controls;
			public class Node
			{
				public Node Parent { get; init; }
				public Node Child { get; init; }
				public Node[] this[int index] => [Child];
				public Node Next => this;
				public string Name => "live";
				public Node ReadChild() => Child;
				public string Read() => Name;
				public string Read(string value) => value;
				public string Format(string value) => value ?? "received null";
			}
			public static class Scenario
			{
				public static string[] Run()
				{
					var label = new Label { BindingContext = new Node() };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => {{getter}},
						BindingMode.OneTime, fallbackValue: "fallback"));
					var nullParent = label.Text;
					label.BindingContext = new Node { Parent = new Node() };
					var nullChild = label.Text;
					label.BindingContext = new Node { Parent = new Node { Child = new Node() } };
					return [nullParent, nullChild, label.Text];
				}
			}
			""");
		Assert.Equal(["fallback", "fallback", "live"], values);
	}

	[Theory]
	[InlineData("(p.Parent?.Child).Read(p.Argument)")]
	[InlineData("(p.Parent?.Child?.Next).Read(p.Argument)")]
	[InlineData("p.Read((p.Parent?.Child).Read(p.Argument))")]
	public void GroupedConditionalCallEvaluatesArgumentsBeforeCheckingNullReceiver(string getter)
	{
		var values = RunScenario($$"""
			using System;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public Node Parent => null;
				public Node Child => this;
				public Node Next => this;
				public int Reads;
				public string Argument
				{
					get { Reads++; return Throw ? throw new NullReferenceException("argument") : "live"; }
				}
				public bool Throw { get; init; }
				public string Read(string value) => value;
			}
			public static class Scenario
			{
				public static string[] Run()
				{
					var source = new Node();
					var label = new Label { BindingContext = source };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => {{getter}},
						BindingMode.OneTime, fallbackValue: "fallback"));
					var missing = label.Text;
					try { label.BindingContext = new Node { Throw = true }; }
					catch (NullReferenceException ex) { return [missing, source.Reads.ToString(), ex.Message]; }
					return [missing, source.Reads.ToString(), "exception was swallowed"];
				}
			}
			""");
		Assert.Equal(["fallback", "1", "argument"], values);
	}

	[Fact]
	public void GroupedConditionalAnnotatedCallPreservesReceiverBoundary()
	{
		var values = RunScenario("""
			using System;
			using System.Diagnostics.CodeAnalysis;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public Node Parent { get; init; }
				public Node Child { get; init; }
				public NullReferenceException Error { get; init; }
				[RequiresUnreferencedCode("trim")]
				public string Read(string value) => Error is { } error ? throw error : value;
			}
			public static class Scenario
			{
				[RequiresUnreferencedCode("trim")]
				public static string[] Run()
				{
					var label = new Label { BindingContext = new Node() };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => (p.Parent?.Child).Read("live"),
						BindingMode.OneTime, fallbackValue: "fallback"));
					var missingParent = label.Text;
					label.BindingContext = new Node { Parent = new Node() };
					var missingChild = label.Text;
					label.BindingContext = new Node { Parent = new Node { Child = new Node() } };
					var current = label.Text;
					var failure = new NullReferenceException("call body");
					try { label.BindingContext = new Node { Parent = new Node { Child = new Node { Error = failure } } }; }
					catch (NullReferenceException ex) when (ReferenceEquals(ex, failure))
					{
						return [missingParent, missingChild, current, ex.Message];
					}
					return [missingParent, missingChild, current, label.Text];
				}
			}
			""");
		Assert.Equal(["fallback", "fallback", "live", "call body"], values);
	}

	[Fact]
	public void GroupedConditionalAnnotatedCallDoesNotReplayMethodReceiver()
	{
		var values = RunScenario("""
			using System;
			using System.Diagnostics.CodeAnalysis;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public Node Parent { get; init; }
				public int Reads;
				public NullReferenceException Failure { get; } = new("user exception");
				public Node ReadChild() { Reads++; return this; }
				[RequiresUnreferencedCode("trim")]
				public string Read(string value) => throw Failure;
			}
			public static class Scenario
			{
				[RequiresUnreferencedCode("trim")]
				public static string[] Run()
				{
					var label = new Label { BindingContext = new Node() };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => (p.Parent?.ReadChild()).Read("live"),
						BindingMode.OneTime, fallbackValue: "fallback"));
					var fallback = label.Text;
					var parent = new Node();
					try { label.BindingContext = new Node { Parent = parent }; }
					catch (NullReferenceException ex) when (ReferenceEquals(ex, parent.Failure))
					{
						return [fallback, parent.Reads.ToString(), ex.Message];
					}
					return [fallback, parent.Reads.ToString(), label.Text];
				}
			}
			""");
		Assert.Equal(["fallback", "1", "user exception"], values);
	}

	[Theory]
	[InlineData("global ", "(p.Parent?.Child)")]
	[InlineData("global ", "p.Child")]
	[InlineData("", "p.Child")]
	[InlineData("", "p.Child", true)]
	public void BindingPassesNullToExtensionCall(string import, string receiver, bool chained = false)
	{
		var values = RunScenario($$"""
			#nullable enable
			{{import}}using Extensions;
			using Microsoft.Maui.Controls;
			public class Node : BindableObject
			{
				public Node? Parent { get; init; }
				public Node? Child { get; init; }
				public string Name => "argument";
			}
			namespace Extensions
			{
				public static class NodeExtensions
				{
					extension(Node? node)
					{
						public string Read(string value) => node is null ? $"extension:{value}" : node.Name;
						public Node ReadNode() => node ?? new Node();
					}
				}
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var label = new Label { BindingContext = new Node() };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => {{receiver}}{{(chained ? ".ReadNode().Name" : ".Read(p.Name)")}},
						BindingMode.{{(chained ? "OneWay" : "OneTime")}}, fallbackValue: "fallback"));
					return [label.Text];
				}
			}
			""");
		Assert.Equal([chained ? "argument" : "extension:argument"], values);
	}

	[Theory]
	[InlineData("", "")]
	[InlineData("int offset", "0")]
	[InlineData("string key", "p.Name")]
	[InlineData("string key", "p.Name", "Microsoft.Maui.Controls")]
	[InlineData("", "", "Microsoft.Maui.Controls", ".", "<T>", "<int>")]
	[InlineData("", "", "Microsoft.Maui.Controls", "?.")]
	public void FileLocalExtensionResultUsesFallbackWithoutSwallowingUserExceptions(
		string parameters, string arguments, string extensionNamespace = "Extensions", string access = ".", string typeParameters = "", string typeArguments = "")
	{
		var values = RunScenario($$"""
			#nullable enable
			using System;
			{{(extensionNamespace == "Extensions" ? "using Extensions;" : "")}}
			using Microsoft.Maui.Controls;
			public class Node
			{
				public bool MissingChild { get; init; }
				public Node Child => MissingChild ? null! : this;
				public Node? Result { get; init; }
				public NullReferenceException? Error { get; init; }
				public string Name => "live";
			}
			namespace {{extensionNamespace}}
			{
				public static class NodeExtensions
				{
					extension(Node node)
					{
						public Node ReadNode{{typeParameters}}({{parameters}}) => node.Error is { } error ? throw error : node.Result!;
					}
				}
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var label = new Label { BindingContext = new Node() };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => p.Child{{access}}ReadNode{{typeArguments}}({{arguments}}).Name,
						BindingMode.OneTime, fallbackValue: "fallback", targetNullValue: "null"));
					var fallback = label.Text;
					label.BindingContext = new Node { Result = new Node() };
					var recovered = label.Text;
					if ({{(access == "?." ? "true" : "false")}})
					{
						label.BindingContext = new Node { MissingChild = true };
						if (label.Text != "null")
							throw new InvalidOperationException("Expected conditional access to short-circuit successfully");
					}
					var error = new NullReferenceException("extension body");
					try { label.BindingContext = new Node { Error = error }; }
					catch (NullReferenceException ex) when (ReferenceEquals(ex, error))
					{
						return [fallback, recovered, ex.Message];
					}
					return [fallback, recovered, label.Text];
				}
			}
			""");
		Assert.Equal(["fallback", "live", "extension body"], values);
	}

	[Theory]
	[InlineData("enable", "Microsoft.Maui.Controls", ".", "")]
	[InlineData("disable", "Microsoft.Maui.Controls", ".", "")]
	[InlineData("enable", "Microsoft.Maui", "?.", "using Microsoft.Maui;")]
	[InlineData("disable", "Microsoft.Maui", "?.", "using Microsoft.Maui;")]
	[InlineData("enable", "Microsoft", "?.", "using Microsoft;")]
	[InlineData("enable", "", "?.", "")]
	public void OneWayBindingObservesPropertyAfterNamespaceVisibleExtension(string nullable, string extensionNamespace, string access, string extensionImport)
	{
		var values = RunScenario($$"""
			#nullable {{nullable}}
			using Microsoft.Maui.Controls;
			{{extensionImport}}

			{{(extensionNamespace.Length == 0 ? "" : $"namespace {extensionNamespace} {{")}}
			public static class NodeExtensions
			{
				extension(Node node)
				{
					public Node ReadNode() => node.Child;
				}
			}
			{{(extensionNamespace.Length == 0 ? "" : "}")}}

			public class Node : BindableObject
			{
				public Node Child { get; init; } = null!;
				public string Name { get; set; } = "initial";
				public void Rename(string name)
				{
					Name = name;
					OnPropertyChanged(nameof(Name));
				}
			}

			public static class Scenario
			{
				public static string[] Run()
				{
					var result = new Node();
					var child = new Node { Child = result };
					var label = new Label { BindingContext = new Node { Child = child } };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => p.Child{{access}}ReadNode().Name, BindingMode.OneWay));
					var initial = label.Text;
					result.Rename("updated");
					return [initial, label.Text];
				}
			}
			""");
		Assert.Equal(["initial", "updated"], values);
	}

	[Theory]
	[InlineData("Key.Child", "")]
	[InlineData("key: Key.Other", "")]
	[InlineData("Key.Other", ", bool optional = false")]
	[InlineData("key: Key.Other", ", bool optional = false")]
	public void GeneratedBindingReadsEnumIndexerOncePerApplication(string index, string optionalParameter)
	{
		var values = RunScenario($$"""
			#nullable enable
			using Microsoft.Maui.Controls;
			public enum Key { Child, Other }
			public class Node
			{
				public int Reads;
				public Node this[int key] => throw new System.InvalidOperationException("wrong overload");
				public Node this[Key key{{optionalParameter}}] => ++Reads % 2 == 0 ? new Node() : null!;
				public string Name => "live";
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var source = new Node();
					var label = new Label { BindingContext = source };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => p[{{index}}].Name,
						BindingMode.OneTime, fallbackValue: "fallback"));
					var fallback = label.Text;
					var firstReads = source.Reads;
					label.BindingContext = null;
					label.BindingContext = source;
					return [fallback, firstReads.ToString(), label.Text, source.Reads.ToString()];
				}
			}
			""");
		Assert.Equal(["fallback", "1", "live", "2"], values);
	}

	[Theory]
	[InlineData("key", "0")]
	[InlineData("@class", "0")]
	[InlineData("key", "0L")]
	public void GeneratedBindingReadsNamedIndexerOnceAndPreservesItsOverload(string key, string index)
	{
		var values = RunScenario($$"""
			#nullable enable
			using Microsoft.Maui.Controls;
			public class Node
			{
				public int Reads;
				public Node this[int other] => throw new System.InvalidOperationException("wrong overload");
				public Node this[long {{key}}] => ++Reads == 1 ? null! : new Node();
				public string Name => "live";
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var source = new Node();
					var label = new Label { BindingContext = source };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => p[{{key}}: {{index}}].Name,
						BindingMode.OneTime, fallbackValue: "fallback"));
					var fallback = label.Text;
					var firstReads = source.Reads;
					label.BindingContext = null;
					label.BindingContext = source;
					return [fallback, firstReads.ToString(), label.Text, source.Reads.ToString()];
				}
			}
			""");
		Assert.Equal(["fallback", "1", "live", "2"], values);
	}

	[Theory]
	[InlineData("class", "p.Format(p.Child.Name)")]
	[InlineData("struct", "p.Child.Name")]
	[InlineData("struct", "p.Child.Child.Name")]
	public void GeneratedBindingReadsNestedReceiverOnce(string kind, string getter)
	{
		var values = RunScenario($$"""
			#nullable enable
			using Microsoft.Maui.Controls;
			public class Counter
			{
				public int Reads;
				public Counter Child => this;
				public string Name => "live";
			}
			public {{kind}} Model
			{
				readonly Counter _counter;
				public Model(Counter counter) => _counter = counter;
				public Counter Child => ++_counter.Reads == 1 ? null! : _counter;
				public string Format(string value) => value;
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var counter = new Counter();
					object source = new Model(counter);
					var label = new Label { BindingContext = source };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Model p) => {{getter}},
						BindingMode.OneTime, fallbackValue: "fallback"));
					var fallback = label.Text;
					var firstReads = counter.Reads;
					label.BindingContext = null;
					label.BindingContext = source;
					return [fallback, firstReads.ToString(), label.Text, counter.Reads.ToString()];
				}
			}
			""");
		Assert.Equal(["fallback", "1", "live", "2"], values);
	}

	[Fact]
	public void GeneratedBindingPreservesIndexerCallerInformation()
	{
		var values = RunScenario("""
			#nullable enable
			using System.Runtime.CompilerServices;
			using Microsoft.Maui.Controls;
			public class Model
			{
				public const int Key = 0;
				public Model Items => this;
				public string this[int index, [CallerArgumentExpression("index")] string expression = "",
					[CallerMemberName] string caller = "", [CallerFilePath] string file = "", [CallerLineNumber] int line = 0]
					=> $"{expression}|{caller}|{file}|{line}";
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var label = new Label { BindingContext = new Model() };
					label.SetBinding(Label.TextProperty, CreateBinding());
					return [label.Text];
				}

				static BindingBase CreateBinding()
				{
			#line 123 "BindingSite.cs"
					return Binding.Create(static (Model p) => p.Items[Model.Key], BindingMode.OneTime);
				}
			}
			""");
		var result = Assert.Single(values);
		Assert.StartsWith("Model.Key|CreateBinding|", result, StringComparison.Ordinal);
		Assert.EndsWith("BindingSite.cs|123", result, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("[RequiresUnreferencedCode(\"Converts a key\"), RequiresDynamicCode(\"Converts a key\")]")]
	public void GeneratedBindingEvaluatesIndexerConversionBeforeNullReceiverCheck(string requirement)
	{
		var values = RunScenario($$"""
			using System;
			using System.Diagnostics.CodeAnalysis;
			using Microsoft.Maui.Controls;
			public readonly struct Key
			{
				public static int Conversions;
				{{requirement}}
				public static implicit operator Key(int index)
				{
					Conversions++;
					return index == 0 ? throw new InvalidOperationException("conversion failed") : default;
				}
			}
			public class Model
			{
				public static int Reads;
				public Model Items { get; set; }
				public string this[Key key] { get { Reads++; return "live"; } }
			}
			public static class Scenario
			{
				{{requirement}}
				public static string[] Run()
				{
					var source = new Model();
					var label = new Label { BindingContext = source };
					string failure = null;
					try
					{
						label.SetBinding(Label.TextProperty, Binding.Create(static (Model p) => p.Items[0],
							BindingMode.OneTime, fallbackValue: "fallback"));
					}
					catch (InvalidOperationException exception)
					{
						failure = exception.Message;
					}
					label.SetBinding(Label.TextProperty, Binding.Create(static (Model p) => p.Items[1],
						BindingMode.OneTime, fallbackValue: "fallback"));
					var fallback = label.Text;
					source.Items = source;
					label.BindingContext = null;
					label.BindingContext = source;
					return [failure, fallback, label.Text, Key.Conversions.ToString(), Model.Reads.ToString()];
				}
			}
			""", generated =>
			{
				if (requirement.Length != 0)
				{
					Assert.Contains("global::System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(\"Converts a key\")", generated, StringComparison.Ordinal);
					Assert.Contains("global::System.Diagnostics.CodeAnalysis.RequiresDynamicCode(\"Converts a key\")", generated, StringComparison.Ordinal);
				}
			});
		Assert.Equal(["conversion failed", "fallback", "live", "3", "1"], values);
	}

	[Theory]
	[InlineData("enable", "p.Items[0].Name")]
	[InlineData("enable", "p.Items[0]")]
	[InlineData("disable", "p.Items[0]")]
	public void GeneratedSetterEvaluatesIndexerConversionBeforeNullReceiverCheck(string nullable, string path)
	{
		var values = RunScenario($$"""
			#nullable {{nullable}}
			using System;
			using Microsoft.Maui.Controls;
			public readonly struct Key
			{
				public static bool Fail;
				public static implicit operator Key(int index)
					=> Fail ? throw new InvalidOperationException("conversion failed") : default;
			}
			public class Node
			{
				public string Name { get; set; } = "initial";
				public override string ToString() => Name;
			}
			public class Model
			{
				public Model Items { get; set; }
				{{(path.EndsWith(".Name", StringComparison.Ordinal)
					? "public Node this[Key key] => node; private readonly Node node = new();"
					: "public string this[Key key] { get => value; set => this.value = value; } private string value = \"initial\";")}}
			}
			public static class Scenario
			{
				public static string[] Run()
				{
					var items = new Model();
					var source = new Model { Items = items };
					var label = new Label { BindingContext = source };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Model p) => {{path}}, BindingMode.TwoWay));
					source.Items = null;
					label.Text = "ignored";
					Key.Fail = true;
					string failure = null;
					try { label.Text = "failed"; }
					catch (InvalidOperationException exception) { failure = exception.Message; }
					Key.Fail = false;
					var beforeWrite = items[0].ToString();
					source.Items = items;
					label.Text = "updated";
					return [failure, beforeWrite, items[0].ToString()];
				}
			}
			""");
		Assert.Equal(["conversion failed", "initial", "updated"], values);
	}

	[Fact]
	public void GeneratedIndexerGuardPreservesConversionDataflowAnnotations()
	{
		var values = RunScenario("""
			using System;
			using System.Diagnostics.CodeAnalysis;
			using System.Reflection;
			using Microsoft.Maui.Controls;
			public sealed class Key : TypeDelegator
			{
				Key() : base(typeof(Model)) { }
				[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)]
				public static implicit operator Key(int index) => new();
			}
			public class Model
			{
				public Model Items => this;
				public string this[[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Key key] => key.Name;
			}
			public static class Scenario
			{
				public static string[] Run()
				{
					var label = new Label { BindingContext = new Model() };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Model p) => p.Items[0], BindingMode.OneTime));
					return [label.Text];
				}
			}
			""", generated =>
			{
				const string annotation = "global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers((global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes)512)";
				Assert.Contains($"[return: {annotation}]", generated, StringComparison.Ordinal);
				Assert.Contains($"__MauiCheckConvertedArgument0([{annotation}] global::Key argument", generated, StringComparison.Ordinal);
			});
		Assert.Equal(["Model"], values);
	}

	[Fact]
	public void GeneratedBindingPreservesEscapedStringIndex()
	{
		var values = RunScenario("""
			using Microsoft.Maui.Controls;
			public class Model
			{
				public const string Key = "\"\\\n";
				public Model Items => this;
				public string Value = "original";
				public string this[string key]
				{
					get => key == Key ? Value : throw new System.ArgumentException(nameof(key));
					set => Value = key == Key ? value : throw new System.ArgumentException(nameof(key));
				}
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var source = new Model();
					var label = new Label { BindingContext = source };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Model p) => p.Items[Model.Key], BindingMode.TwoWay));
					var initial = label.Text;
					label.Text = "updated";
					return [initial, source.Value];
				}
			}
			""");
		Assert.Equal(["original", "updated"], values);
	}

	[Theory]
	[InlineData("global using Extensions;", "Extensions", "p.Next.Name")]
	[InlineData("using Microsoft.Maui.Controls;", "Microsoft.Maui.Controls", "p.Pick(p.Argument.Caption).Name")]
	public void GeneratedBindingReadsExtensionPathOnce(string import, string extensionNamespace, string path)
	{
		var values = RunScenario($$"""
			#nullable enable
			{{import}}
			using Maui = Microsoft.Maui.Controls;
			public class Node
			{
				public int Reads;
				public Node Child => ++Reads == 1 ? null! : this;
				public Node? Argument => null;
				public string Name => "live";
				public System.Exception? Failure;
				public Node Pick(string key) => Failure is { } failure ? throw failure
					: key == "key" ? Child : throw new System.ArgumentException(key);
			}
			namespace {{extensionNamespace}}
			{
				public static class NodeExtensions
				{
					extension(Node? node)
					{
						public Node Next => node!.Child;
						public string Caption => node?.Name ?? "key";
					}
				}
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var source = new Node();
					var label = new Maui.Label { BindingContext = source };
					label.SetBinding(Maui.Label.TextProperty, Maui.Binding.Create(static (Node p) => {{path}},
						Maui.BindingMode.OneTime, fallbackValue: "fallback"));
					var first = label.Text;
					var reads = source.Reads;
					label.BindingContext = null;
					label.BindingContext = source;
					var recovered = label.Text;
					string? exception = null;
					if ({{(path.Contains("Pick", StringComparison.Ordinal) ? "true" : "false")}})
					{
						var failure = new System.NullReferenceException("user exception");
						source.Failure = failure;
						label.BindingContext = null;
						try { label.BindingContext = source; }
						catch (System.NullReferenceException ex) when (ReferenceEquals(ex, failure)) { exception = ex.Message; }
					}
					return [first, reads.ToString(), recovered, source.Reads.ToString(), exception];
				}
			}
			""");
		Assert.Equal(["fallback", "1", "live", "2", path.Contains("Pick", StringComparison.Ordinal) ? "user exception" : null], values);
	}

	[Theory]
	[InlineData("")]
	[InlineData("global ")]
	public void GeneratedBindingPreservesExtensionPropertyOnNullReceiver(string import)
	{
		var values = RunScenario($$"""
			#nullable enable
			{{import}}using Extensions;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public Node Parent { get; set; } = null!;
				public Node? Child { get; set; }
				public string Name { get; } = "live";
			}
			namespace Extensions
			{
				public static class NodeExtensions
				{
					extension(Node? node)
					{
						public string Caption => node?.Name ?? "none";
					}
				}
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var source = new Node();
					var label = new Label { BindingContext = source };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => p.Child.Caption,
						BindingMode.OneTime, fallbackValue: "fallback"));
					var direct = label.Text;
					label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => p.Parent.Child.Caption,
						BindingMode.OneTime, fallbackValue: "fallback"));
					return [direct, label.Text];
				}
			}
			""");
		Assert.Equal(["none", "fallback"], values);
	}

	[Theory]
	[InlineData("p.Child.Caption", "none")]
	[InlineData("p.Pick(p.Child.Caption).Name", "selected")]
	public void GeneratedTwoWayBindingAllowsNullExtensionReceiver(string path, string initial)
	{
		var values = RunScenario($$"""
			#nullable enable
			global using Extensions;
			using System.ComponentModel;
			using Microsoft.Maui.Controls;
			public class Node : INotifyPropertyChanged
			{
				public Node? Child { get; set; }
				public Node? Result { get; set; }
				public string Name { get; set; } = "selected";
				public Node Pick(string key) => key == "none" ? Result! : throw new System.ArgumentException(key);
				public event PropertyChangedEventHandler? PropertyChanged;
				public void RaiseName() => PropertyChanged?.Invoke(this, new(nameof(Name)));
			}
			namespace Extensions
			{
				public static class NodeExtensions
				{
					public static string Fallback = "none";
					extension(Node? node)
					{
						public string Caption
						{
							get => node?.Name ?? Fallback;
							set
							{
								if (node is null) Fallback = value;
								else node.Name = value;
							}
						}
					}
				}
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var result = new Node();
					var source = new Node { Result = result };
					var label = new Label { BindingContext = source };
					label.SetBinding(Label.TextProperty, static (Node p) => {{path}}, BindingMode.TwoWay);
					var initial = label.Text;
					result.Name = "notification";
					result.RaiseName();
					var notified = label.Text;
					label.Text = "edited";
					return [initial, notified, NodeExtensions.Fallback, result.Name];
				}
			}
			""");
		Assert.Equal(initial == "none"
			? ["none", "none", "edited", "notification"]
			: new string?[] { "selected", "notification", "none", "edited" }, values);
	}

	[Theory]
	[InlineData("p.Child.Read(p.Child.Caption)", "Child")]
	[InlineData("p.Child.Read(p.Argument.Name, p.Child.Caption)", "Argument")]
	public void GeneratedOneTimeBindingKeepsFileLocalExtensionArgumentInTheCaller(string expression, string missing)
	{
		var values = RunScenario($$"""
			#nullable enable
			using Extensions;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public Node Child { get; set; } = null!;
				public Node Argument { get; set; } = null!;
				public string Name { get; } = "live";
				public string Read(string value) => value;
				public string Read(string first, string caption) => caption;
			}
			namespace Extensions
			{
				public static class NodeExtensions
				{
					extension(Node node)
					{
						public string Caption => node.Name;
					}
				}
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var source = new Node { Child = new(), Argument = new() };
					var label = new Label { BindingContext = source };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => {{expression}},
						BindingMode.OneTime, fallbackValue: "fallback"));
					var initial = label.Text;
					label.BindingContext = null;
					source.{{missing}} = null!;
					label.BindingContext = source;
					return [initial, label.Text];
				}
			}
			""");
		Assert.Equal(["live", "fallback"], values);
	}

	[Fact]
	public void GeneratedBindingRecoversFromNullMethodResultWithGlobalExtensionArgument()
	{
		var values = RunScenario("""
			#nullable enable
			global using Extensions;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public Node? Child { get; set; }
				public Node? Result { get; set; }
				public string Name => "live";
				public System.NullReferenceException? Failure { get; set; }
				public Node Pick(string key) => Failure is { } failure ? throw failure : Result!;
			}
			namespace Extensions
			{
				public static class NodeExtensions
				{
					extension(Node? node) { public string Caption => node?.Name ?? "none"; }
				}
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var source = new Node();
					var label = new Label { BindingContext = source };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => p.Pick(p.Child.Caption).Name,
						BindingMode.OneTime, fallbackValue: "fallback"));
					var fallback = label.Text;
					label.BindingContext = null;
					source.Result = new Node();
					label.BindingContext = source;
					var recovered = label.Text;
					label.BindingContext = null;
					source.Failure = new("user failure");
					try { label.BindingContext = source; }
					catch (System.NullReferenceException ex) when (ReferenceEquals(ex, source.Failure))
					{
						return [fallback, recovered, ex.Message];
					}
					return [fallback, recovered, label.Text];
				}
			}
			""");
		Assert.Equal(["fallback", "live", "user failure"], values);
	}

	[Theory]
	[InlineData("System.Type", "typeof(Model)")]
	[InlineData("System.Reflection.TypeDelegator", "new System.Reflection.TypeDelegator(typeof(Model))")]
	public void GeneratedGetterPreservesAnnotatedReflectionReceiverDataflow(string type, string value)
	{
		var result = SourceGenHelpers.Run($$"""
			using System.Diagnostics.CodeAnalysis;
			using Microsoft.Maui.Controls;

			var binding = Binding.Create(static (Model p) => p.ReflectedType.GetProperties().Length, BindingMode.OneTime);

			public class Model
			{
				[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)]
				public {{type}} ReflectedType => {{value}};
			}
			""");
		AssertExtensions.AssertNoDiagnostics(result);
		var code = SourceGenHelpers.GetGeneratedBindingSource(result);
		Assert.Contains("(source.ReflectedType ?? throw __MauiMissingTypeReceiver(ref __mauiArgumentUnavailable)).GetProperties()", code, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] private System.Type ReflectedType => typeof(Model);", "Property")]
	[InlineData("private System.Type ReflectedType { [return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] get => typeof(Model); }", "Property")]
	[InlineData("[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] private readonly System.Type ReflectedType = typeof(Model);", "Field")]
	public void GeneratedUnsafeGetterPreservesAnnotatedReflectionReceiverDataflow(string member, string accessor)
	{
		var result = SourceGenHelpers.Run($$"""
			using System.Diagnostics.CodeAnalysis;
			using Microsoft.Maui.Controls;

			var binding = Model.CreateBinding();

			public class Model
			{
				{{member}}

				public static BindingBase CreateBinding() =>
					Binding.Create(static (Model p) => p.ReflectedType.GetProperties().Length, BindingMode.OneTime);
			}
			""");
		AssertExtensions.AssertNoDiagnostics(result);
		var code = SourceGenHelpers.GetGeneratedBindingSource(result);
		Assert.Contains("[return: global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers((global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes)512)]", code, StringComparison.Ordinal);
		Assert.Contains($"(GetUnsafe{accessor}_ReflectedType(source) ?? throw __MauiMissingTypeReceiver(ref __mauiArgumentUnavailable)).GetProperties()", code, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Read()", "[RequiresUnreferencedCode(\"trim\"), RequiresDynamicCode(\"AOT\")] public string Read() => \"live\";")]
	[InlineData("Read", "public string Read { [RequiresUnreferencedCode(\"trim\"), RequiresDynamicCode(\"AOT\")] get => \"live\"; }")]
	public void GeneratedBindingDeclaresRequirementsOfAnnotatedTerminalRead(string access, string member)
	{
		var values = RunScenario($$"""
			using System.Diagnostics.CodeAnalysis;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public Node Child { get; }
				public Node() { Child = new Node(0); }
				private Node(int _) { Child = null!; }
				{{member}}
			}
			public static class Scenario
			{
				[RequiresUnreferencedCode("trim"), RequiresDynamicCode("AOT")]
				public static string?[] Run()
				{
					var label = new Label { BindingContext = new Node() };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => p.Child.{{access}}, BindingMode.OneTime));
					return [label.Text];
				}
			}
			""", generatedCode =>
			{
				Assert.Contains($".{access}, true)", generatedCode, StringComparison.Ordinal);
				Assert.Contains("[global::System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(\"trim\")]", generatedCode, StringComparison.Ordinal);
				Assert.Contains("[global::System.Diagnostics.CodeAnalysis.RequiresDynamicCode(\"AOT\")]", generatedCode, StringComparison.Ordinal);
			});
		Assert.Equal(["live"], values);
	}

	// The getter reads each receiver once, so a receiver that changes between reads can't turn the missing
	// receiver the binding saw into an exception.
	[Theory]
	[InlineData(true, true, "live")]
	[InlineData(true, false, "fallback")]
	[InlineData(false, true, "live")]
	[InlineData(false, false, "fallback")]
	public void AnnotatedGetterReadsMissingReceiverOnce(bool swallow, bool alternating, string second)
	{
		var values = RunScenario($$"""
			#nullable enable
			using System;
			using System.Diagnostics.CodeAnalysis;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public int Reads;
				public Node Child => ++Reads % 2 == 0 && {{(alternating ? "true" : "false")}} ? this : null!;
				public string Name { [RequiresUnreferencedCode("trim")] get => "live"; }
			}
			public static class Scenario
			{
				[RequiresUnreferencedCode("trim")]
				public static string?[] Run()
				{
					const string key = "Microsoft.Maui.Controls.SwallowCompiledBindingExceptions";
					AppContext.TryGetSwitch(key, out var previous);
					AppContext.SetSwitch(key, {{(swallow ? "true" : "false")}});
					try
					{
						var source = new Node();
						var label = new Label { BindingContext = source };
						label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => p.Child.Name,
							BindingMode.OneTime, fallbackValue: "fallback"));
						var first = label.Text;
						label.BindingContext = null;
						label.BindingContext = source;
						return [first, label.Text, source.Reads.ToString()];
					}
					finally { AppContext.SetSwitch(key, previous); }
				}
			}
			""");
		Assert.Equal(["fallback", second, "2"], values);
	}

	[Fact]
	public void GeneratedBindingDoesNotInheritRequirementsFromNameof()
	{
		var values = RunScenario("""
			using System.Diagnostics.CodeAnalysis;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public string Dangerous { [RequiresUnreferencedCode("trim"), RequiresDynamicCode("AOT")] get => throw new System.Exception(); }
				public string Format(string value) => value;
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var label = new Label { BindingContext = new Node() };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => p.Format(nameof(p.Dangerous)), BindingMode.OneTime));
					return [label.Text];
				}
			}
			""", generatedCode =>
			{
				Assert.DoesNotContain("RequiresUnreferencedCode", generatedCode, StringComparison.Ordinal);
				Assert.DoesNotContain("RequiresDynamicCode", generatedCode, StringComparison.Ordinal);
			});
		Assert.Equal(["Dangerous"], values);
	}

	[Fact]
	public void GeneratedBindingDeclaresRequirementsOfAnnotatedArgumentRead()
	{
		var values = RunScenario("""
			using System.Diagnostics.CodeAnalysis;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public Node Child { get; init; } = null!;
				public string Pick(string value) => value;
				[RequiresUnreferencedCode("trim"), RequiresDynamicCode("AOT")]
				public string Read() => "live";
			}
			public static class Scenario
			{
				[RequiresUnreferencedCode("trim"), RequiresDynamicCode("AOT")]
				public static string?[] Run()
				{
					var label = new Label { BindingContext = new Node() };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => p.Pick(p.Child.Read()),
						BindingMode.OneTime, fallbackValue: "fallback"));
					var missing = label.Text;
					label.BindingContext = new Node { Child = new Node() };
					return [missing, label.Text];
				}
			}
			""", generatedCode =>
			{
				Assert.Contains(".Read())", generatedCode, StringComparison.Ordinal);
				Assert.Contains("[global::System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(\"trim\")]", generatedCode, StringComparison.Ordinal);
				Assert.Contains("[global::System.Diagnostics.CodeAnalysis.RequiresDynamicCode(\"AOT\")]", generatedCode, StringComparison.Ordinal);
			});
		Assert.Equal(["fallback", "live"], values);
	}

	// An annotated read in a method argument is read once too, so a receiver that changes between reads can't turn
	// the missing receiver the binding saw into an exception.
	[Theory]
	[InlineData(true, true, "p.Pick(p.Child.Name)", "live")]
	[InlineData(true, false, "p.Pick(p.Child.Name)", "fallback")]
	[InlineData(false, true, "p.Pick(p.Child.Name)", "live")]
	[InlineData(false, false, "p.Pick(p.Child.Name)", "fallback")]
	[InlineData(false, true, "p.Wrap(p.Child.Name).Name", "live")]
	[InlineData(false, false, "p.Wrap(p.Child.Name).Name", "fallback")]
	public void AnnotatedArgumentReadsMissingReceiverOnce(bool swallow, bool alternating, string path, string second)
	{
		var values = RunScenario($$"""
			#nullable enable
			using System;
			using System.Diagnostics.CodeAnalysis;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public int Reads;
				public Node Child => ++Reads % 2 == 0 && {{(alternating ? "true" : "false")}} ? this : null!;
				public string Name { [RequiresUnreferencedCode("trim")] get => "live"; }
				public string Pick(string value) => value;
				public Node Wrap(string value) => this;
			}
			public static class Scenario
			{
				[RequiresUnreferencedCode("trim")]
				public static string?[] Run()
				{
					const string key = "Microsoft.Maui.Controls.SwallowCompiledBindingExceptions";
					AppContext.TryGetSwitch(key, out var previous);
					AppContext.SetSwitch(key, {{(swallow ? "true" : "false")}});
					try
					{
						var source = new Node();
						var label = new Label { BindingContext = source };
						label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => {{path}},
							BindingMode.OneTime, fallbackValue: "fallback"));
						var first = label.Text;
						label.BindingContext = null;
						label.BindingContext = source;
						return [first, label.Text, source.Reads.ToString()];
					}
					finally { AppContext.SetSwitch(key, previous); }
				}
			}
			""");
		Assert.Equal(["fallback", second, "2"], values);
	}

	[Theory]
	[InlineData(false, "p.Pick(p.Child.Name)", "user exception")]
	[InlineData(true, "p.Pick(p.Child.Name)", "fallback")]
	[InlineData(false, "p.Wrap(p.Child.Name).Name", "user exception")]
	[InlineData(true, "p.Wrap(p.Child.Name).Name", "fallback")]
	public void AnnotatedArgumentPropagatesUserException(bool swallow, string path, string expected)
	{
		var values = RunScenario($$"""
			#nullable enable
			using System;
			using System.Diagnostics.CodeAnalysis;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public Node Child { get; set; } = null!;
				public NullReferenceException Failure { get; } = new("user exception");
				public string Name { [RequiresUnreferencedCode("trim")] get => throw Failure; }
				public string Pick(string value) => value;
				public Node Wrap(string value) => this;
			}
			public static class Scenario
			{
				[RequiresUnreferencedCode("trim")]
				public static string?[] Run()
				{
					const string key = "Microsoft.Maui.Controls.SwallowCompiledBindingExceptions";
					AppContext.TryGetSwitch(key, out var previous);
					AppContext.SetSwitch(key, {{(swallow ? "true" : "false")}});
					try
					{
						var child = new Node();
						var label = new Label { BindingContext = new Node { Child = child } };
						try
						{
							label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => {{path}},
								BindingMode.OneTime, fallbackValue: "fallback"));
						}
						catch (NullReferenceException ex) when (ReferenceEquals(ex, child.Failure))
						{
							return [ex.Message];
						}
						return [label.Text];
					}
					finally { AppContext.SetSwitch(key, previous); }
				}
			}
			""");
		Assert.Equal([expected], values);
	}

	[Theory]
	[InlineData(false, "user exception")]
	[InlineData(true, "fallback")]
	public void AnnotatedGetterPropagatesUserException(bool swallow, string expected)
	{
		var values = RunScenario($$"""
			#nullable enable
			using System;
			using System.Diagnostics.CodeAnalysis;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public Node Child { get; set; } = null!;
				public NullReferenceException Failure { get; } = new("user exception");
				public string Name { [RequiresUnreferencedCode("trim")] get => throw Failure; }
			}
			public static class Scenario
			{
				[RequiresUnreferencedCode("trim")]
				public static string?[] Run()
				{
					const string key = "Microsoft.Maui.Controls.SwallowCompiledBindingExceptions";
					AppContext.TryGetSwitch(key, out var previous);
					AppContext.SetSwitch(key, {{(swallow ? "true" : "false")}});
					try
					{
						var child = new Node();
						var label = new Label { BindingContext = new Node { Child = child } };
						try
						{
							label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => p.Child.Name,
								BindingMode.OneTime, fallbackValue: "fallback"));
						}
						catch (NullReferenceException ex) when (ReferenceEquals(ex, child.Failure))
						{
							return [ex.Message];
						}
						return [label.Text];
					}
					finally { AppContext.SetSwitch(key, previous); }
				}
			}
			""");
		Assert.Equal([expected], values);
	}

	[Theory]
	[InlineData("string", "\"live\"", "", "live")]
	[InlineData("int", "42", "public static implicit operator Token(int value) => new(\"wrong overload\");", "42")]
	public void GeneratedBindingPreservesAnnotatedConditionalReturnConversion(string type, string value, string otherConversion, string expected)
	{
		var values = RunScenario($$"""
			#nullable enable
			using System.Diagnostics.CodeAnalysis;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public Node Child { get; init; } = null!;
				public {{type}} Value => {{value}};
			}
			public record Token(string Text)
			{
				[RequiresUnreferencedCode("trim conversion"), RequiresDynamicCode("AOT conversion")]
				public static implicit operator Token({{type}}? value) => new(value?.ToString() ?? "converted null");
				{{otherConversion}}
			}
			public class Target : BindableObject
			{
				public static readonly BindableProperty ValueProperty = BindableProperty.Create("Value", typeof(Token), typeof(Target));
			}
			public static class Scenario
			{
				[RequiresUnreferencedCode("trim conversion"), RequiresDynamicCode("AOT conversion")]
				public static string?[] Run()
				{
					var target = new Target { BindingContext = new Node() };
					target.SetBinding(Target.ValueProperty, Binding.Create<Node, Token>(static p => p.Child?.Child.Value,
						setter: static (p, value) => { }, mode: BindingMode.OneTime));
					var shortCircuit = ((Token?)target.GetValue(Target.ValueProperty))?.Text;
					target.BindingContext = new Node { Child = new Node { Child = new Node() } };
					return [shortCircuit, ((Token?)target.GetValue(Target.ValueProperty))?.Text];
				}
			}
			""", code =>
			{
				Assert.Contains("RequiresUnreferencedCode(\"trim conversion\")", code, StringComparison.Ordinal);
				Assert.Contains("RequiresDynamicCode(\"AOT conversion\")", code, StringComparison.Ordinal);
			});
		Assert.Equal(["converted null", expected], values);
	}

	[Fact]
	public void GeneratedGetterPropagatesUserExceptionAfterUnwinding()
	{
		var values = RunScenario("""
			#nullable enable
			using System;
			using Microsoft.Maui.Controls;
			public class Node
			{
				public Node Child { get; set; } = null!;
				public Func<string> Read { get; set; } = () => "";
				protected string Name => Read();
				public static void Bind(Label label) =>
					label.SetBinding(Label.TextProperty, static (Node p) => p.Next.Name,
						BindingMode.OneTime, fallbackValue: "fallback");
			}
			public static class NodeExtensions
			{
				extension(Node node)
				{
					public Node Next => node.Child;
				}
			}
			public static class Scenario
			{
				// The protected terminal getter stays in the caller, so the probe classifies it after unwinding.
				public static string?[] Run()
				{
					var source = new Node();
					var failure = new NullReferenceException("user exception");
					var child = new Node();
					source.Child = child;
					child.Read = () =>
					{
						try
						{
							source.Child = null!;
							throw failure;
						}
						finally
						{
							source.Child = child;
						}
					};
					var label = new Label { BindingContext = source };
					try
					{
						Node.Bind(label);
					}
					catch (NullReferenceException ex) when (ReferenceEquals(failure, ex))
					{
						return new[] { ex.Message };
					}
					return new[] { label.Text };
				}
			}
			""", generatedCode => Assert.Contains(
				"catch (global::System.NullReferenceException) when (!(source.Next is {} p0))",
				generatedCode, StringComparison.Ordinal));
		Assert.Equal(["user exception"], values);
	}

	[Fact]
	public void UnavailableResultDoesNotPreventArgumentChangesFromRetrying()
	{
		var values = RunScenario("""
			using System.ComponentModel;
			using Microsoft.Maui.Controls;
			public class Node : INotifyPropertyChanged
			{
				public Node Child { get; set; } = null!;
				public Node Result { get; set; } = null!;
				public string Name { get; set; } = "";
				public Node Pick(string first, string second) => Result;
				public event PropertyChangedEventHandler? PropertyChanged;
				public void Raise(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var vm = new Node { Result = new Node { Name = "Before" } };
					var label = new Label { BindingContext = vm };
					label.SetBinding(Label.TextProperty, static (Node p) => p.Pick(p.Child.Name, p.Result.Name).Name,
						BindingMode.OneWay, fallbackValue: "Fallback");
					var initial = label.Text;
					vm.Child = new Node();
					vm.Result.Name = "After";
					vm.Result.Raise("Name");
					return new[] { initial, label.Text };
				}
			}
			""");
		Assert.Equal(["Fallback", "After"], values);
	}

	[Theory]
	[InlineData("#nullable enable")]
	[InlineData("#nullable disable")]
	public void ArgumentDependenciesRefreshRewireAndWriteBack(string nullable)
	{
		var values = RunScenario($$"""
			{{nullable}}
			using System.ComponentModel;
			using Microsoft.Maui.Controls;
			public class Node : INotifyPropertyChanged
			{
				string text = "";
				public string Text { get => text; set { text = value; Raise(nameof(Text)); } }
				public Node Child { get; set; }
				public Node Result { get; set; }
				public Node Pick(string name, string culture, int offset) => Result;
				public string Format(string name, string culture) => name + ":" + culture;
				public event PropertyChangedEventHandler PropertyChanged;
				public void Raise(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
			}
			public static class Scenario
			{
				public static string[] Run()
				{
					var person = new Node { Text = "A" };
					var settings = new Node { Text = "en" };
					var vm = new Node { Child = person, Result = settings };
					var label = new Label { BindingContext = vm };
					label.SetBinding(Label.TextProperty, static (Node p) => p.Format(p.Child?.Text, p.Result?.Text), BindingMode.OneWay);
					var values = new string[12];
					values[0] = label.Text;
					person.Text = "B"; values[1] = label.Text;
					settings.Text = "fr"; values[2] = label.Text;
					vm.Child = null; vm.Raise("Child"); values[3] = label.Text;
					settings.Text = "de"; values[4] = label.Text;
					vm.Child = new Node { Text = "C" }; vm.Raise("Child"); values[5] = label.Text;
					person.Text = "Detached"; values[6] = label.Text;
					label.RemoveBinding(Label.TextProperty);
					settings.Text = "Removed"; values[7] = label.Text;
					var target = new Node { Text = "Initial" };
					vm.Result = target;
					label.SetBinding(Label.TextProperty, Binding.Create(static (Node p) => p.Pick(p.Child.Text, "fixed", 1).Text, BindingMode.TwoWay));
					values[8] = label.Text;
					label.Text = "Edited"; values[9] = target.Text;
					vm.Result = new Node { Text = "New" };
					vm.Child.Text = "D"; values[10] = label.Text;
					target.Text = "Detached result"; values[11] = label.Text;
					return values;
				}
			}
			""");
		Assert.Equal(["A:en", "B:en", "B:fr", ":fr", ":de", "C:de", "C:de", "C:de", "Initial", "Edited", "New", "New"], values);
	}

	[Fact]
	public void MethodBindingsRefreshRewireAndWriteBack()
	{
		var source = """
			using System.ComponentModel;
			using Microsoft.Maui.Controls;

			public class Person : INotifyPropertyChanged
			{
				string name = "";
				public string FirstName
				{
					get => name;
					set { name = value; Raise(nameof(FirstName)); }
				}
				public Person? Result { get; set; }
				public Person? ReadName() => Result;
				public event PropertyChangedEventHandler? PropertyChanged;
				public void Raise(string? property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
			}

			public static class Scenario
			{
				public static string?[] Run()
				{
					var values = new string?[10];
					var original = new Person { FirstName = "John" };
					var vm = new Person { Result = original };
					var label = new Label { BindingContext = vm };
					label.SetBinding(Label.TextProperty, static (Person p) => p.ReadName()?.FirstName, mode: BindingMode.TwoWay);
					values[0] = label.Text;
					original.FirstName = "Jane";
					values[1] = label.Text;
					vm.Result = new Person { FirstName = "New" };
					vm.Raise("Unrelated");
					values[2] = label.Text;
					vm.Raise(nameof(Person.ReadName));
					values[3] = label.Text;
					original.FirstName = "Detached";
					values[4] = label.Text;
					label.Text = "Edited";
					values[5] = vm.Result.FirstName;
					vm.Result = null;
					vm.Raise("");
					values[6] = label.Text;
					vm.Result = new Person { FirstName = "Restored" };
					vm.Raise(null);
					values[7] = label.Text;
					var other = new Person { Result = new Person { FirstName = "Other" } };
					label.BindingContext = other;
					vm.Result.FirstName = "Old context";
					values[8] = label.Text;
					label.RemoveBinding(Label.TextProperty);
					other.Result.FirstName = "Removed";
					values[9] = label.Text;
					return values;
				}
			}
			""";
		var values = RunScenario(source);
		Assert.Equal(["John", "Jane", "Jane", "New", "New", "Edited", null, "Restored", "Other", "Other"], values);
	}

	[Theory]
	[InlineData("OneWay", "Updated")]
	[InlineData("OneTime", "Initial")]
	public void LeafMethodHonorsMode(string mode, string expected)
	{
		var values = RunScenario($$"""
			using System.ComponentModel;
			using Microsoft.Maui.Controls;

			public class Person : INotifyPropertyChanged
			{
				public string Name = "Initial";
				public string ReadName() => Name;
				public event PropertyChangedEventHandler? PropertyChanged;
				public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var person = new Person();
					var label = new Label { BindingContext = person };
					label.SetBinding(Label.TextProperty, Binding.Create(static (Person p) => p.ReadName(), BindingMode.{{mode}}));
					var initial = label.Text;
					person.Name = "Updated";
					person.Refresh();
					return new[] { initial, label.Text };
				}
			}
			""");
		Assert.Equal(["Initial", expected], values);
	}

	[Theory]
	[InlineData("label.SetBinding(Label.TextProperty, static (Person vm) => vm.GetName(), static (vm, name) => vm.SetName(name), BindingMode.TwoWay);")]
	[InlineData("label.SetBinding(Label.TextProperty, Binding.Create(static (Person vm) => vm.GetName(), static (vm, name) => vm.SetName(name), BindingMode.TwoWay));")]
	[InlineData("label.SetBinding(Label.TextProperty, static (Person vm) => vm.GetName(), setter: Person.Write, mode: BindingMode.TwoWay);")]
	[InlineData("label.SetBinding(Label.TextProperty, Binding.Create(static (Person vm) => vm.GetName(), setter: Person.Write, mode: BindingMode.TwoWay));")]
	[InlineData("label.SetBinding(Label.TextProperty, getter: static (Person vm) => vm.GetName(), setter: Person.Write, mode: BindingMode.TwoWay);")]
	[InlineData("label.SetBinding(Label.TextProperty, Binding.Create(getter: static (Person vm) => vm.GetName(), setter: Person.Write, mode: BindingMode.TwoWay));")]
	[InlineData("label.SetBinding(Label.TextProperty, static (Person vm) => vm.Name, static (vm, name) => vm.SetName(name));")]
	public void BindBackGeneratesDelegateSetter(string call)
	{
		var result = SourceGenHelpers.Run($$"""
			using Microsoft.Maui.Controls;
			var label = new Label();
			{{call}}

			public class Person
			{
				public string Name { get; set; } = "";
				public string GetName() => Name;
				public void SetName(string name) => Name = name;
				public static void Write(Person person, string name) => person.Name = name;
			}
			""");

		AssertExtensions.AssertNoDiagnostics(result);
		Assert.NotNull(result.Binding);
		Assert.True(result.Binding.HasBindBack);
		var code = result.GeneratedFiles.Values.Single(file => file.Contains("ThrowIfNull(setter)", StringComparison.Ordinal));
		Assert.Contains("global::System.Action<global::Person, string> setter,", code, StringComparison.Ordinal);
		// Label.TextProperty is a BindableProperty<string>: SetBinding passes the setter to a TwoWayBindingSlim, and creates
		// a OneWayBindingSlim, which takes no setter, in the default mode of the property.
		if (call.Contains("Binding.Create", StringComparison.Ordinal))
			Assert.Contains("bindingSetter = setter;", code, StringComparison.Ordinal);
		else
			Assert.Equal(call.Contains("TwoWay", StringComparison.Ordinal), code.Contains("setter: setter,", StringComparison.Ordinal));
		Assert.DoesNotContain(".ReadOnlySetter;", code, StringComparison.Ordinal);
		Assert.DoesNotContain("source.Name = value", code, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("label.SetBinding(Label.TextProperty, static (Person vm) => vm.GetName(), BindingMode.TwoWay);")]
	[InlineData("label.SetBinding(Label.TextProperty, static (Person vm) => vm.GetName(), default);")]
	[InlineData("label.SetBinding(Label.TextProperty, Binding.Create(static (Person vm) => vm.GetName(), default));")]
	public void BindingsWithoutBindBackAreUnchanged(string call)
	{
		var result = SourceGenHelpers.Run($$"""
			using Microsoft.Maui.Controls;
			var label = new Label();
			{{call}}

			public class Person
			{
				public string GetName() => "";
			}
			""");

		AssertExtensions.AssertNoDiagnostics(result);
		Assert.NotNull(result.Binding);
		Assert.False(result.Binding.HasBindBack);
		var code = result.GeneratedFiles.Values.Single(file => file.Contains("GeneratedBindingInterceptors", StringComparison.Ordinal)
			&& file.Contains("InterceptsLocation", StringComparison.Ordinal));
		Assert.DoesNotContain("ThrowIfNull(setter)", code, StringComparison.Ordinal);
		// Without a mode that writes to the source, a slim binding only reads it; a TwoWay one has no setter, and reports the
		// writes that the path can't take, as the TypedBinding that Binding.Create creates does.
		var readOnlySetter = call.Contains("Binding.Create", StringComparison.Ordinal);
		Assert.Equal(readOnlySetter, code.Contains(".ReadOnlySetter;", StringComparison.Ordinal));
		Assert.Equal(!readOnlySetter, code.Contains("BindingSlim<", StringComparison.Ordinal));
		Assert.Equal(call.Contains("TwoWay", StringComparison.Ordinal), code.Contains("setter: null,", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("label.SetBinding(Label.TextProperty, static (Person p) => p.GetName(), static (p, name) => p.SetName(name), BindingMode.{0});")]
	[InlineData("label.SetBinding(Label.TextProperty, Binding.Create(static (Person p) => p.GetName(), static (p, name) => p.SetName(name), BindingMode.{0}));")]
	[InlineData("label.SetBinding(Label.TextProperty, static (Person p) => p.GetName(), setter: static (p, name) => p.SetName(name), mode: BindingMode.{0});")]
	[InlineData("label.SetBinding(Label.TextProperty, Binding.Create(static (Person p) => p.GetName(), setter: static (p, name) => p.SetName(name), mode: BindingMode.{0}));")]
	[InlineData("label.SetBinding(Label.TextProperty, static (Person p) => p.GetName(), static (Person p, object name) => p.SetName((string)name), BindingMode.{0});")]
	[InlineData("label.SetBinding(Label.TextProperty, Binding.Create(static (Person p) => p.GetName(), static (Person p, object name) => p.SetName((string)name), BindingMode.{0}));")]
	public void BindBackWritesTargetValuesThroughSetter(string call)
	{
		var values = RunScenario($$"""
			using System.ComponentModel;
			using Microsoft.Maui.Controls;

			public class Person : INotifyPropertyChanged
			{
				string _name = "Initial";
				public string GetName() => _name;
				public void SetName(string name)
				{
					_name = name;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GetName)));
				}
				public event PropertyChangedEventHandler? PropertyChanged;
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var twoWay = new Person();
					var label = new Label { BindingContext = twoWay };
					{{string.Format(System.Globalization.CultureInfo.InvariantCulture, call, "TwoWay")}}
					var initial = label.Text;
					label.Text = "Edited";
					var written = twoWay.GetName();
					twoWay.SetName("FromSource");
					var refreshed = label.Text;

					var toSource = new Person();
					label = new Label { BindingContext = toSource, Text = "Pushed" };
					{{string.Format(System.Globalization.CultureInfo.InvariantCulture, call, "OneWayToSource")}}
					var pushed = toSource.GetName();

					return new[] { initial, written, refreshed, pushed };
				}
			}
			""");
		Assert.Equal(["Initial", "Edited", "FromSource", "Pushed"], values);
	}

	[Theory]
	[InlineData("Binding.Create(static (Person p) => p.GetName(), setter: (System.Action<Person, string>)null!);")]
	[InlineData("new Label().SetBinding(Label.TextProperty, static (Person p) => p.GetName(), setter: (System.Action<Person, string>)null!);")]
	public void BindBackRejectsNullDelegate(string call)
	{
		var values = RunScenario($$"""
			using Microsoft.Maui.Controls;

			public class Person
			{
				public string GetName() => "";
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					try
					{
						{{call}}
						return new string?[] { "no exception" };
					}
					catch (System.ArgumentNullException e)
					{
						return new[] { e.ParamName };
					}
				}
			}
			""");
		Assert.Equal(["setter"], values);
	}

	internal static string?[] RunScenario(string source, Action<string>? checkGenerated = null)
	{
		var compilation = ((CSharpCompilation)SourceGenHelpers.CreateCompilation(source))
			.WithAssemblyName($"MethodBindingScenario_{Guid.NewGuid():N}")
			.WithOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable))
			.AddReferences(MetadataReference.CreateFromFile(typeof(INotifyPropertyChanged).Assembly.Location));
		var driver = SourceGenHelpers.CreateDriver([new BindingSourceGenerator().AsSourceGenerator()])
			.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
		Assert.Empty(diagnostics);
		checkGenerated?.Invoke(string.Join("\n", driver.GetRunResult().GeneratedTrees.Select(tree => tree.ToString())));
		using var stream = new MemoryStream();
		var emitted = output.Emit(stream);
		Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
		var assembly = Assembly.Load(stream.ToArray());
		// DispatcherProvider is process-wide and test classes run in parallel, so scenarios take turns.
		lock (s_dispatcherLock)
		{
			var previous = DispatcherProvider.Current;
			DispatcherProvider.SetCurrent(new ImmediateDispatcher());
			try
			{
				return Assert.IsType<string?[]>(assembly.GetType("Scenario")!.GetMethod("Run")!.Invoke(null, null));
			}
			finally
			{
				DispatcherProvider.SetCurrent(previous);
			}
		}
	}

	static readonly object s_dispatcherLock = new();

	sealed class ImmediateDispatcher : IDispatcherProvider, IDispatcher
	{
		public IDispatcher GetForCurrentThread() => this;
		public bool IsDispatchRequired => false;
		public bool Dispatch(Action action) { action(); return true; }
		public bool DispatchDelayed(TimeSpan delay, Action action) => throw new NotSupportedException();
		public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
	}
}
