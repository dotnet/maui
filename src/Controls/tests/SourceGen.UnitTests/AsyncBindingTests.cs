using System;
using System.CodeDom.Compiler;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.SourceGen.UnitTests.HotReload;
using Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;
using Microsoft.Maui.Dispatching;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

[Collection("XamlHotReloadTests")]
public class AsyncBindingTests : SourceGenXamlInitializeComponentTestBase, IDisposable
{
	readonly IDispatcherProvider _previousDispatcher = DispatcherProvider.Current;
	public AsyncBindingTests() => DispatcherProvider.SetCurrent(new ImmediateDispatcher());
	public void Dispose() => DispatcherProvider.SetCurrent(_previousDispatcher);

	[Theory]
	[InlineData("Task<string>", "Task.FromResult(\"ready\")", "{Binding Value}", "asyncGetter:")]
	[InlineData("ValueTask<string>", "new ValueTask<string>(\"ready\")", "{Binding Value}", ".AsTask()")]
	[InlineData("IObservable<string>", "new Values()", "{Binding Value}", "observableGetter:")]
	[InlineData("Task<string>", "Task.FromResult(\"ready\")", "{= Value}", "asyncGetter:")]
	[InlineData("Task<string>", "Task.FromResult(\"ready\")", "{= ((Value))}", "asyncGetter:")]
	[InlineData("Task<string>", "Task.FromResult(\"ready\")", "{= Flag ? Value : Read()}", "asyncGetter:")]
	[InlineData("Task<string>", "Task.FromResult(\"ready\")", "{= this.Cached ?? Value}", "asyncGetter:")]
	[InlineData("ValueTask<string>", "new ValueTask<string>(\"ready\")", "{= Value}", ".AsTask()")]
	[InlineData("ValueTask<string>", "new ValueTask<string>(\"ready\")", "{= (Value)}", ".AsTask()")]
	[InlineData("ValueTask<string>", "new ValueTask<string>(\"ready\")", "{= Child?.Value}", ".AsTask()")]
	[InlineData("IObservable<string>", "new Values()", "{= Value}", "observableGetter:")]
	[InlineData("IObservable<string>", "new Values()", "{= (Value)}", "observableGetter:")]
	[InlineData("Task<string>", "Task.FromResult(\"ready\")", "{= Read()}", "asyncGetter:")]
	[InlineData("Task<string>", "Task.FromResult(\"ready\")", "{= Loader.Load(Value)}", "asyncGetter:")]
	[InlineData("Task<string>", "Task.FromResult(\"ready\")", "{Binding Read()}", "asyncGetter:")]
	[InlineData("ValueTask<string>", "new ValueTask<string>(\"ready\")", "{Binding Read()}", ".AsTask()")]
	[InlineData("IObservable<string>", "new Values()", "{Binding Read()}", "observableGetter:")]
	public void AllXamlSyntaxesUnwrapAsyncLeaves(string type, string value, string expression, string expected)
	{
		var code = $$"""
			#nullable enable
			using System;
			using System.ComponentModel;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;
			namespace Test;
			public class VM : INotifyPropertyChanged
			{
				public bool Flag => true;
				public VM? Child => new();
				public {{type}} Value => {{value}};
				public {{type}} Read() => Value;
				public event PropertyChangedEventHandler? PropertyChanged;
			}
			public sealed class Values : IObservable<string>, IDisposable
			{
				public IDisposable Subscribe(IObserver<string> observer) { observer.OnNext("ready"); return this; }
				public void Dispose() { }
			}
			public partial class TestPage : ContentPage
			{
				static class Loader
				{
					public static Task<string> Load(Task<string> value) => value;
				}

				{{type}}? Cached => default;
				public TestPage() => InitializeComponent();
			}
			""";
		var xaml = $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				xmlns:test="clr-namespace:Test"
				x:Class="Test.TestPage" x:DataType="test:VM">
				<Entry Text="{{expression}}" />
			</ContentPage>
			""";
		var compilation = SourceGeneratorDriver.CreateMauiCompilation($"AsyncXaml_{Guid.NewGuid():N}")
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation,
			new AdditionalXamlFile(Path.Combine(Environment.CurrentDirectory, "Test.xaml"), xaml));
		var output = result.Results.Single().GeneratedSources.Single(source => source.HintName.EndsWith(".xsg.cs", StringComparison.Ordinal)).SourceText.ToString();
		Assert.Empty(result.Diagnostics);
		Assert.NotNull(output);
		Assert.Contains(expected, output, StringComparison.Ordinal);
		Assert.Contains("TypedBinding<global::Test.VM, string>", output, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<global::Test.VM, global::System.Threading.Tasks.", output, StringComparison.Ordinal);

		using var image = new MemoryStream();
		var emitted = compilation.AddSyntaxTrees(result.GeneratedTrees).Emit(image, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
		var assembly = Assembly.Load(image.ToArray());
		var page = Assert.IsAssignableFrom<ContentPage>(Activator.CreateInstance(assembly.GetType("Test.TestPage")!));
		page.BindingContext = Activator.CreateInstance(assembly.GetType("Test.VM")!);
		var entry = Assert.IsType<Entry>(page.Content);
		Assert.Equal("ready", entry.Text);
		entry.Text = "edited";
		Assert.Equal("edited", entry.Text);

		if (expression.StartsWith("{= ", StringComparison.Ordinal))
		{
			using var buffer = new StringWriter();
			using var writer = new IndentedTextWriter(buffer);
			var path = expression.Substring("{= ".Length).TrimEnd('}');
			SetPropertyHelpers.SetExpressionBindingForUC(writer, "entry", "global::Microsoft.Maui.Controls.Entry.TextProperty",
				path.Replace("&lt;", "<", StringComparison.Ordinal).Replace("&gt;", ">", StringComparison.Ordinal),
				compilation.GetTypeByMetadataName("Test.VM")!, compilation.GetTypeByMetadataName("Test.TestPage")!, compilation);
			Assert.Contains(expected, buffer.ToString(), StringComparison.Ordinal);
		}
	}

	[MetadataUpdateFact]
	public void HotReloadedBindingUnwrapsPageNestedHelperResult()
	{
		static string PageXaml(string text) => $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				xmlns:test="clr-namespace:Test"
				x:Class="Test.TestPage" x:DataType="test:VM">
				<Label Text="{{text}}" />
			</ContentPage>
			""";
		const string code = """
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			namespace Test;
			public class VM { public string Value => "ready"; }
			public partial class TestPage : ContentPage
			{
				static class Loader
				{
					public static Task<string> Load(string value) => Task.FromResult(value);
				}
				public TestPage() => InitializeComponent();
			}
			""";
		using var harness = new XamlHotReloadTestHarness(nameof(HotReloadedBindingUnwrapsPageNestedHelperResult), "Test.TestPage", code);
		var generation = harness.Generate(PageXaml("initial"), PageXaml("{= Loader.Load(Value)}"));
		Assert.Contains("TypedBinding<global::Test.VM, string>", generation[1].UpdateComponentSource!, StringComparison.Ordinal);
		Assert.Contains("asyncGetter:", generation[1].UpdateComponentSource!, StringComparison.Ordinal);
		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			page.BindingContext = Activator.CreateInstance(page.GetType().Assembly.GetType("Test.VM")!);
			live.ApplyUpdate<ContentPage>(1);
			Assert.Equal("ready", Assert.IsType<Label>(page.Content).Text);
		});
	}

	[Theory]
	[InlineData("{Binding Child.Value, FallbackValue=missing}", "missing", "0")]
	[InlineData("{= Child?.Value}", null, "0")]
	[InlineData("{Binding Child.Stream, FallbackValue=missing}", "missing", "ready")]
	[InlineData("{= Child?.Stream}", null, "ready")]
	[InlineData("{= Wrapper?.Child.Stream}", null, "ready")]
	public void MissingAsyncReceiverRestoresOnChildChange(string expression, string? missing, string expected)
		=> AssertMissingAsyncReceiver(expression, missing, expected, hotReload: false);

	[MetadataUpdateTheory]
	[InlineData("{Binding Child.Value, FallbackValue=missing}", "missing", "0")]
	[InlineData("{Binding Child.Stream, FallbackValue=missing}", "missing", "ready")]
	[InlineData("{= Child?.Stream}", null, "ready")]
	[InlineData("{= Wrapper?.Child.Stream}", null, "ready")]
	public void HotReloadedBindingRestoresMissingAsyncReceiver(string expression, string? missing, string expected)
		=> AssertMissingAsyncReceiver(expression, missing, expected, hotReload: true);

	static void AssertMissingAsyncReceiver(string expression, string? missing, string expected, bool hotReload)
	{
		static string PageXaml(string text) => $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				xmlns:test="clr-namespace:Test"
				x:Class="Test.TestPage" x:DataType="test:VM">
				<Label Text="{{text}}" />
			</ContentPage>
			""";
		const string code = """
			#nullable enable
			using System;
			using System.ComponentModel;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			namespace Test;
			public class VM : INotifyPropertyChanged
			{
				public ChildModel? Child { get; private set; }
				public ChildWrapper? Wrapper => Child is { } child ? new ChildWrapper(child) : null;
				public event PropertyChangedEventHandler? PropertyChanged;
				public void SetChild(bool present)
				{
					Child = present ? new ChildModel() : null;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Child)));
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Wrapper)));
				}
				public void ReplaceStream() => Child!.ReplaceStream();
			}
			public readonly record struct ChildWrapper(ChildModel Child);
			public class ChildModel : INotifyPropertyChanged
			{
				public ValueTask<int> Value => default;
				public Values Stream { get; private set; } = new("ready");
				public event PropertyChangedEventHandler? PropertyChanged;
				public void ReplaceStream()
				{
					Stream = new("replacement");
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Stream)));
				}
			}
			public readonly struct Values(string value) : IObservable<string>, IDisposable
			{
				public IDisposable Subscribe(IObserver<string> observer) { observer.OnNext(value); return this; }
				public void Dispose() { }
			}
			public partial class TestPage : ContentPage { public TestPage() => InitializeComponent(); }
			""";
		var xaml = PageXaml(expression);
		if (hotReload)
		{
			using var harness = new XamlHotReloadTestHarness(nameof(HotReloadedBindingRestoresMissingAsyncReceiver), "Test.TestPage", code);
			var generation = harness.Generate(PageXaml("initial"), xaml);
			Assert.NotNull(generation[1].UpdateComponentSource);
			harness.RunLive(generation, live =>
			{
				var updatedPage = live.GetInstance<ContentPage>();
				Assert.Equal("initial", Assert.IsType<Label>(updatedPage.Content).Text);
				AssertReceiverChanges(updatedPage, missing, expected, () => live.ApplyUpdate<ContentPage>(1));
			});
			return;
		}

		var compilation = SourceGeneratorDriver.CreateMauiCompilation($"AsyncXaml_{Guid.NewGuid():N}")
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation,
			new AdditionalXamlFile(Path.Combine(Environment.CurrentDirectory, "Test.xaml"), xaml));
		Assert.Empty(result.Diagnostics);
		using var image = new MemoryStream();
		var emitted = compilation.AddSyntaxTrees(result.GeneratedTrees).Emit(image, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
		var assembly = Assembly.Load(image.ToArray());
		var page = Assert.IsAssignableFrom<ContentPage>(Activator.CreateInstance(assembly.GetType("Test.TestPage")!));
		AssertReceiverChanges(page, missing, expected);
	}

	static void AssertReceiverChanges(ContentPage page, string? missing, string expected, Action? applyUpdate = null)
	{
		var modelType = page.GetType().Assembly.GetType("Test.VM")!;
		var model = Activator.CreateInstance(modelType)!;
		var setChild = modelType.GetMethod("SetChild")!;
		page.BindingContext = model;
		applyUpdate?.Invoke();
		var label = Assert.IsType<Label>(page.Content);
		Assert.Equal(missing, label.Text);
		setChild.Invoke(model, [true]);
		Assert.Equal(expected, label.Text);
		if (expected == "ready")
		{
			modelType.GetMethod("ReplaceStream")!.Invoke(model, null);
			Assert.Equal("replacement", label.Text);
		}
		setChild.Invoke(model, [false]);
		Assert.Equal(missing, label.Text);
		setChild.Invoke(model, [true]);
		Assert.Equal(expected, label.Text);
	}

	[Theory]
	[InlineData("((NameTask))", true)]
	[InlineData("(NameTask)!", true)]
	[InlineData("Flag ? NameTask : (OtherTask)", true)]
	[InlineData("Flag ? NameTask : default", true)]
	[InlineData("Flag ? (default) : NameTask", true)]
	[InlineData("Flag ? Value : default", true)]
	[InlineData("Flag ? default : Value", true)]
	[InlineData("Flag ? default : Name", false)]
	[InlineData("Flag ? NameTask : null", true)]
	[InlineData("Flag ? (null) : NameTask", true)]
	[InlineData("Flag ? DeferredValue : null", false)]
	[InlineData("Flag ? null : DeferredValue", false)]
	[InlineData("Flag ? Name : null", false)]
	[InlineData("(Flag ? NameTask : OtherTask)!", true)]
	[InlineData("Flag ? NameTask : CountTask", false)]
	[InlineData("NameTask ?? OtherTask", true)]
	[InlineData("NameTask ?? (Flag ? OtherTask : NameTask)", true)]
	[InlineData("NameTask ?? (object)CountTask", false)]
	public void SiblingGeneratedAsyncExpressionIsClassifiedDuringInitializationAndHotReload(string expression, bool isAsync)
	{
		static string PageXaml(string expression) => $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				xmlns:test="clr-namespace:Test"
				x:Class="Test.TestPage" x:DataType="test:VM">
				<Label Text="{= {{expression}}}" />
			</ContentPage>
			""";
		const string code = """
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			namespace CommunityToolkit.Mvvm.ComponentModel
			{
				[System.AttributeUsage(System.AttributeTargets.Field)]
				public sealed class ObservablePropertyAttribute : System.Attribute { }
			}
			namespace Test
			{
				public partial class VM
				{
					public bool Flag { get; set; }
					[CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
					private Task<string> _nameTask = Task.FromResult("ready");
					[CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
					private Task<string> _otherTask = Task.FromResult("other");
					[CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
					private Task<int> _countTask = Task.FromResult(1);
					[CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
					private ValueTask<string> _value = new ValueTask<string>("value");
					[CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
					private ValueTask<string>? _deferredValue = new ValueTask<string>("value");
					[CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
					private string _name = "ready";
				}
				public partial class TestPage : ContentPage { public TestPage() => InitializeComponent(); }
			}
			""";
		const string siblingOutput = """

			namespace Test
			{
				public partial class VM
				{
					public Task<string> NameTask => _nameTask;
					public Task<string> OtherTask => _otherTask;
					public Task<int> CountTask => _countTask;
					public ValueTask<string> Value => _value;
					public ValueTask<string>? DeferredValue => _deferredValue;
					public string Name => _name;
				}
			}
			""";
		using var harness = new XamlHotReloadTestHarness(nameof(SiblingGeneratedAsyncExpressionIsClassifiedDuringInitializationAndHotReload),
			"Test.TestPage", code);
		var generation = harness.GenerateAllowingDiagnostics(PageXaml("Name"), PageXaml(expression));

		var bindingType = isAsync ? "TypedBinding<global::Test.VM, string>" : "TypedBinding<global::Test.VM, object>";
		Assert.Contains(bindingType, generation[1].InitializeComponentSource!, StringComparison.Ordinal);
		Assert.Equal(isAsync, generation[1].InitializeComponentSource!.Contains("asyncGetter:", StringComparison.Ordinal));
		Assert.Contains(bindingType, generation[1].UpdateComponentSource!, StringComparison.Ordinal);
		Assert.Equal(isAsync, generation[1].UpdateComponentSource!.Contains("asyncGetter:", StringComparison.Ordinal));
		// Sibling output is present in the final compilation, not in XamlGenerator's input.
		harness.Compile(generation[1] with { PageSource = code + siblingOutput });
	}

	[Fact]
	public void TaskUsedInsideASynchronousExpressionIsNotUnwrapped()
	{
		const string xaml = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				xmlns:test="clr-namespace:Test"
				x:Class="Test.TestPage" x:DataType="test:VM">
				<Label IsVisible="{= Read() is null}" />
			</ContentPage>
			""";
		const string code = """
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;
			namespace Test;
			public class VM { public Task<string> Read() => Task.FromResult("ready"); }
			public partial class TestPage : ContentPage { public TestPage() => InitializeComponent(); }
			""";
		var (result, output) = RunGenerator(xaml, code);
		Assert.Empty(result.Diagnostics);
		Assert.DoesNotContain("asyncGetter:", output!, StringComparison.Ordinal);

		using var buffer = new StringWriter();
		using var writer = new IndentedTextWriter(buffer);
		var compilation = SourceGeneratorDriver.CreateMauiCompilation($"AsyncHotReload_{Guid.NewGuid():N}")
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));
		SetPropertyHelpers.SetExpressionBindingForUC(writer, "label", "global::Microsoft.Maui.Controls.Label.IsVisibleProperty",
			"Read() is null", compilation.GetTypeByMetadataName("Test.VM")!,
			compilation.GetTypeByMetadataName("Test.TestPage")!, compilation);
		Assert.Contains("__source.Read() is null", buffer.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("asyncGetter:", buffer.ToString(), StringComparison.Ordinal);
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
