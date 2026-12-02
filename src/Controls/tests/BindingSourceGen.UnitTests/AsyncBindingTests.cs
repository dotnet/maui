using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.BindingSourceGen;
using Microsoft.Maui.Dispatching;
using Xunit;

namespace BindingSourceGen.UnitTests;

public class AsyncBindingTests
{
	[Theory]
	[InlineData("Task<string>", "Task.FromResult(\"ready\")", "vm.Value", false)]
	[InlineData("Task<string>", "Task.FromResult(\"ready\")", "vm.Read()", true)]
	[InlineData("ValueTask<string>", "new ValueTask<string>(\"ready\")", "vm.Value", true)]
	[InlineData("IObservable<string>", "new Values()", "vm.Value", false)]
	[InlineData("Values", "new Values()", "vm.Value", true)]
	[InlineData("StructValues", "new StructValues()", "vm.Value", false)]
	[InlineData("StructValues", "new StructValues()", "vm.Value", true)]
	[InlineData("Task<string>?", "Task.FromResult(\"ready\")", "vm.Value", false)]
	public void GeneratedBindingUnwrapsLeaf(string type, string value, string path, bool create)
	{
		var expression = create
			? $"label.SetBinding(Label.TextProperty, Binding.Create(static (VM vm) => {path}));"
			: $"label.SetBinding(Label.TextProperty, static (VM vm) => {path});";
		var source = $$"""
			using System;
			{{(type.StartsWith("Task", StringComparison.Ordinal) || type.StartsWith("ValueTask", StringComparison.Ordinal) ? "using System.Threading.Tasks;" : "")}}
			using Microsoft.Maui.Controls;
			public class VM
			{
				public {{type}} Value => {{value}};
				public {{type}} Read() => Value;
			}
			public sealed class Values : IObservable<string>, IDisposable
			{
				public IDisposable Subscribe(IObserver<string> observer) { observer.OnNext("ready"); return this; }
				public void Dispose() { }
			}
			public readonly struct StructValues : IObservable<string>
			{
				public IDisposable Subscribe(IObserver<string> observer) => new Values().Subscribe(observer);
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
		Assert.Null(result.Binding.AsyncKind);
		Assert.Null(result.Binding.AsyncResultType);
		var (preserved, subscriptionCount) = Assert.IsType<(bool, int)>(RunScenario(source));
		Assert.True(preserved);
		Assert.Equal(0, subscriptionCount);
	}

	static object? RunScenario(string source)
	{
		var compilation = ((CSharpCompilation)SourceGenHelpers.CreateCompilation(source))
			.WithAssemblyName($"AsyncBinding_{Guid.NewGuid():N}")
			.WithOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
		var driver = SourceGenHelpers.CreateDriver([new BindingSourceGenerator().AsSourceGenerator()]);
		driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics, TestContext.Current.CancellationToken);
		Assert.Empty(diagnostics);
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
