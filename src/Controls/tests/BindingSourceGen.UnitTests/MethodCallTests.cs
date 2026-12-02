using System.ComponentModel;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.BindingSourceGen;
using Microsoft.Maui.Dispatching;
using Xunit;

namespace BindingSourceGen.UnitTests;

public class MethodCallTests
{
	[Theory]
	[InlineData("vm.ReadName()", false)]
	[InlineData("vm.ReadName().FirstName", true)]
	[InlineData("vm?.ReadName()?.FirstName", true)]
	[InlineData("vm.ReadValue().FirstName", false)]
	[InlineData("vm?.ReadValue().FirstName", false)]
	[InlineData("vm.ReadValue().Person.FirstName", true)]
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
	[InlineData("vm.ReadName(1)", "public string ReadName(int value) => \"\";")]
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
	[InlineData("label.SetBinding(Label.TextProperty, static (Person vm) => vm.GetName(), bindBack: Person.Write, mode: BindingMode.TwoWay);")]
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
		var code = result.GeneratedFiles.Values.Single(file => file.Contains("bindBack", StringComparison.Ordinal));
		Assert.Contains("global::System.Action<global::Person, string> bindBack,", code, StringComparison.Ordinal);
		Assert.Contains("setter = bindBack;", code, StringComparison.Ordinal);
		Assert.DoesNotContain("Cannot set value on the source object.", code, StringComparison.Ordinal);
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
		var code = result.GeneratedFiles.Values.Single(file => file.Contains("Cannot set value", StringComparison.Ordinal));
		Assert.DoesNotContain("bindBack", code, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("label.SetBinding(Label.TextProperty, static (Person p) => p.GetName(), static (p, name) => p.SetName(name), BindingMode.{0});")]
	[InlineData("label.SetBinding(Label.TextProperty, Binding.Create(static (Person p) => p.GetName(), static (p, name) => p.SetName(name), BindingMode.{0}));")]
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

	[Fact]
	public void BindBackRejectsNullDelegate()
	{
		var values = RunScenario("""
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
						Binding.Create(static (Person p) => p.GetName(), (System.Action<Person, string>)null!);
						return new string?[] { "no exception" };
					}
					catch (System.ArgumentNullException e)
					{
						return new[] { e.ParamName };
					}
				}
			}
			""");
		Assert.Equal(["bindBack"], values);
	}

	static string?[] RunScenario(string source)
	{
		var compilation = ((CSharpCompilation)SourceGenHelpers.CreateCompilation(source))
			.WithAssemblyName($"MethodBindingScenario_{Guid.NewGuid():N}")
			.WithOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable))
			.AddReferences(MetadataReference.CreateFromFile(typeof(INotifyPropertyChanged).Assembly.Location));
		var driver = SourceGenHelpers.CreateDriver([new BindingSourceGenerator().AsSourceGenerator()]);
		driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
		Assert.Empty(diagnostics);
		using var stream = new MemoryStream();
		var emitted = output.Emit(stream);
		Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
		var assembly = Assembly.Load(stream.ToArray());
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

	sealed class ImmediateDispatcher : IDispatcherProvider, IDispatcher
	{
		public IDispatcher GetForCurrentThread() => this;
		public bool IsDispatchRequired => false;
		public bool Dispatch(Action action) { action(); return true; }
		public bool DispatchDelayed(TimeSpan delay, Action action) => throw new NotSupportedException();
		public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
	}
}
