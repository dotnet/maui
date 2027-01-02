using System;
using System.CodeDom.Compiler;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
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

	const string ModelCode = """
		#nullable enable
		using System;
		using System.ComponentModel;
		using System.Diagnostics.CodeAnalysis;
		using System.Threading;
		using System.Threading.Tasks;
		using Microsoft.Maui.Controls;
		namespace Test;
		public class User : INotifyPropertyChanged
		{
			public void Deconstruct(out string name, out bool active) => (name, active) = (Name, true);
			public Task<string> NameTask { get; init; } = Task.FromResult("restored");
			string name = "ready";
			public string Name { get => name; set { name = value; PropertyChanged?.Invoke(this, new(nameof(Name))); } }
			public event PropertyChangedEventHandler? PropertyChanged;
		}
		public sealed class Registry
		{
			readonly bool ready;
			public Registry(bool ready) => this.ready = ready;
			[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)]
			public Type this[int index] => ready ? typeof(User) : throw new IndexOutOfRangeException();
		}
		public class VM : INotifyPropertyChanged
		{
			public User? Child { get; private set; }
			public void RestoreChild(bool faulted)
			{
				Child = faulted ? new User { NameTask = Task.FromException<string>(new NullReferenceException("producer fault")) } : new User();
				PropertyChanged?.Invoke(this, new(nameof(Child)));
			}
			public Task<string>[] IndexedValues { get; private set; } = [];
			public void RestoreIndex(bool faulted)
			{
				IndexedValues = [faulted ? Task.FromException<string>(new IndexOutOfRangeException("producer fault")) : Task.FromResult("restored")];
				PropertyChanged?.Invoke(this, new(nameof(IndexedValues)));
			}
			public System.Collections.Generic.Dictionary<int, User> IndexedUsers { get; } = new();
			public void RestoreIndexedUser(bool faulted)
			{
				IndexedUsers[0] = faulted ? new User { NameTask = Task.FromException<string>(new System.Collections.Generic.KeyNotFoundException("producer fault")) } : new User();
				PropertyChanged?.Invoke(this, new(nameof(IndexedUsers)));
			}
			public Task<User[]> AwaitedUsers { get; private set; } = Task.FromResult(Array.Empty<User>());
			public void RestoreAwaitedUser(bool faulted)
			{
				AwaitedUsers = faulted ? Task.FromException<User[]>(new IndexOutOfRangeException("producer fault"))
					: Task.FromResult(new[] { new User { Name = "restored" } });
				PropertyChanged?.Invoke(this, new(nameof(AwaitedUsers)));
			}
			public Task<Registry> AwaitedTypes { get; private set; } = Task.FromResult(new Registry(false));
			public void RestoreAwaitedType(bool faulted)
			{
				AwaitedTypes = faulted ? Task.FromException<Registry>(new IndexOutOfRangeException("producer fault"))
					: Task.FromResult(new Registry(true));
				PropertyChanged?.Invoke(this, new(nameof(AwaitedTypes)));
			}
			public User User { get; } = new();
			public string Name => User.Name;
			public bool Active => true;
			public int Count => 1;
			public string Other => "other ";
			public Task<string> ReadWithFactory(Func<Func<string>, string> callback)
				=> Task.FromResult(callback(() => "ready"));
			public Task<string> ReadWithFormatter(Func<string, string> callback)
				=> Task.FromResult(callback("ready"));
			string prefix = "";
			public string Prefix { get => prefix; set { prefix = value; PropertyChanged?.Invoke(this, new(nameof(Prefix))); } }
			public Task<string> Value { get; } = Task.FromResult("ready");
			public ValueTask<string> Deferred => new("ready");
			public Values Changes { get; } = new();
			public CancellationToken LastToken { get; private set; }
			public CancellationToken SetterToken { get; private set; }
			public bool WasCanceled { get; private set; }
			public int Calls { get; private set; }
			public string? Written { get; private set; }
			readonly TaskCompletionSource<User> pending = new();
			public Task<User> GetUserDataAsync(CancellationToken ct)
			{
				WasCanceled = Calls > 0 && LastToken.IsCancellationRequested;
				LastToken = ct;
				Calls++;
				return Task.FromResult(User);
			}
			public Task<string> Read(string prefix, CancellationToken ct) => Task.FromResult(prefix + "ready");
			public string PathFor(string value, CancellationToken ct) => ct.CanBeCanceled ? value : "missing token";
			public bool PathReady => true;
			public string Path => User.Name;
			public Task<User> GetPendingUserDataAsync(CancellationToken ct) { LastToken = ct; return pending.Task; }
			public void CompletePending() => pending.SetResult(User);
			public void RefreshPending() => PropertyChanged?.Invoke(this, new(nameof(GetPendingUserDataAsync)));
			public void Refresh() => PropertyChanged?.Invoke(this, new(nameof(GetUserDataAsync)));
			public void Save(string value) => Written = value;
			public void SaveWithToken(string value, CancellationToken ct) { Written = value; SetterToken = ct; }
			public Task SaveAsync(string value) { Written = value; return Task.CompletedTask; }
			public bool TrySave(string value) { Written = value; return true; }
			public ValueTask SaveValueTask(string value) { Written = value; return ValueTask.CompletedTask; }
			public Task SaveMixed(int value) => throw new InvalidOperationException();
			public void SaveMixed(string value) => Written = value;
			public void SaveMixedAsync(int value) => throw new InvalidOperationException();
			public Task SaveMixedAsync(string value) => SaveAsync(value);
			public Task SaveObject(string value, CancellationToken ct) => throw new InvalidOperationException();
			public Task SaveObject(object value, CancellationToken ct) => SaveAsyncWithToken(value.ToString()!, ct);
			public void SaveFormatted(FormattableString value, CancellationToken ct) => Written = value.Format;
			public Task SaveAsyncWithToken(string value, CancellationToken ct)
			{
				Written = value;
				SetterToken = ct;
				return Task.CompletedTask;
			}
			public Task SaveAsyncOptionalToken(string value, CancellationToken ct = default)
				=> SaveAsyncWithToken(value, ct);
			public Task SaveOptionalFlag(object value) => throw new InvalidOperationException();
			public Task SaveOptionalFlag(string value, bool validate = true) => SaveAsync(validate ? value : "not validated");
			public Task SaveTokenAndOptionalFlag(object value, CancellationToken ct) => throw new InvalidOperationException();
			public Task SaveTokenAndOptionalFlag(string value, CancellationToken ct, bool validate = true)
				=> SaveAsyncWithToken(validate ? value : "not validated", ct);
			public void SaveOverloaded(object value) => throw new InvalidOperationException();
			public Task SaveOverloaded(string value, CancellationToken ct = default)
				=> SaveAsyncWithToken(value, ct);
			public void SaveWithIncompatibleLegacyOverload(int value) => throw new InvalidOperationException();
			public Task SaveWithIncompatibleLegacyOverload(string value, CancellationToken ct = default)
				=> SaveAsyncWithToken(value, ct);
			public event PropertyChangedEventHandler? PropertyChanged;
		}
		public sealed class Values : IObservable<string>, IDisposable
		{
			public IDisposable Subscribe(IObserver<string> observer) { observer.OnNext("ready"); return this; }
			public void Dispose() { }
		}
		public class ValueView : View
		{
			public static readonly BindableProperty ValueProperty = BindableProperty.Create(nameof(Value), typeof(object), typeof(ValueView));
			public object? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
		}
		public partial class TestPage : ContentPage
		{
			Task<string>? Cached => null;
			string PagePrefix => "page ";
			string Format() => "outer";
			string Format(string value) => value;
			string FormatName(int form) => form == 1 ? "short" : throw new InvalidOperationException("The long name is not loaded.");
			public int Loads { get; private set; }
			Task<string> LoadAsync(CancellationToken token)
			{
				Loads++;
				return Task.FromResult(token.CanBeCanceled ? "loaded " : "missing token ");
			}
			Task<string> LoadAsync(string request, CancellationToken token)
				=> Task.FromResult(token.CanBeCanceled ? request + "ready" : "missing token");
			Task<string> LoadAsync(string request)
			{
				Loads++;
				return Task.FromResult(request + "ready");
			}
			Task<string> Prefix(string request) => LoadAsync(request);
			Task<string> LoadCallback(Func<string, string> callback)
			{
				Loads++;
				return Task.FromResult(callback("page"));
			}
			static class Loader
			{
				public static Task<string> Load(Task<string> value) => value;
			}
			public TestPage() => InitializeComponent();
		}
		""";

	static string PageXaml(string expression, bool raw = false, bool nameRoot = false, bool typed = true) => $$"""
		<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			xmlns:test="clr-namespace:Test"
			x:Class="Test.TestPage"{{(typed ? " x:DataType=\"test:VM\"" : "")}}{{(nameRoot ? " x:Name=\"Root\"" : "")}}>
			{{(raw ? $"<test:ValueView Value=\"{expression}\" />" : $"<Entry Text=\"{expression}\" />")}}
		</ContentPage>
		""";

	static (ContentPage Page, string Output, object Model) Compile(string expression, bool raw = false,
		string modelCode = ModelCode, string? attribute = null, string? sibling = null, bool nameRoot = false, bool typed = true,
		string? xaml = null)
	{
		var compilation = SourceGeneratorDriver.CreateMauiCompilation($"ExplicitAsyncXaml_{Guid.NewGuid():N}")
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(modelCode, cancellationToken: TestContext.Current.CancellationToken));
		if (attribute is not null)
			compilation = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(attribute, cancellationToken: TestContext.Current.CancellationToken));
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation,
			new AdditionalXamlFile(Path.Combine(Environment.CurrentDirectory, "Test.xaml"), xaml ?? PageXaml(expression, raw, nameRoot, typed)),
			assertNoCompilationErrors: sibling is null);
		Assert.Empty(result.Diagnostics);
		var output = result.Results.Single().GeneratedSources.Single(source => source.HintName.EndsWith(".xsg.cs", StringComparison.Ordinal)).SourceText.ToString();
		using var image = new MemoryStream();
		if (sibling is not null)
			compilation = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(sibling, cancellationToken: TestContext.Current.CancellationToken));
		var emitted = compilation.AddSyntaxTrees(result.GeneratedTrees).Emit(image, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics) + Environment.NewLine + output);
		var assembly = Assembly.Load(image.ToArray());
		var page = Assert.IsAssignableFrom<ContentPage>(Activator.CreateInstance(assembly.GetType("Test.TestPage")!));
		var model = Activator.CreateInstance(assembly.GetType("Test.VM")!)!;
		page.BindingContext = model;
		return (page, output, model);
	}

	[Theory]
	[InlineData("await", """public string @await => "ready";""")]
	[InlineData("await[0]", """public string[] @await => ["ready"];""")]
	[InlineData("await.Name", "public User @await => User;")]
	public void AwaitPropertyNameRemainsAStringBinding(string path, string property)
	{
		var model = ModelCode.Replace("public string Name => User.Name;", property, StringComparison.Ordinal);
		var (page, output, _) = Compile($"{{Binding Path={path}}}", modelCode: model, typed: false);
		Assert.DoesNotContain("asyncGetter:", output, StringComparison.Ordinal);
		Assert.Equal("ready", Assert.IsType<Entry>(page.Content).Text);
	}

	[Theory]
	[InlineData("{Binding Path=Messages[await approval].Name, Mode=TwoWay, StringFormat='{0}'}", true)]
	[InlineData("{Binding Messages[await approval].Name, Mode=OneWay}", false)]
	public void AwaitInLiteralIndexerKeyRemainsAStringPath(string expression, bool typed)
	{
		var model = ModelCode.Replace("public string Name => User.Name;", """
			public System.Collections.Generic.Dictionary<string, User> Messages { get; } =
				new() { ["await approval"] = new User() };
			""", StringComparison.Ordinal);
		var (page, output, _) = Compile(expression, modelCode: model, typed: typed);
		Assert.DoesNotContain("asyncGetter:", output, StringComparison.Ordinal);
		if (typed)
			Assert.Contains("[\"await approval\"]", output, StringComparison.Ordinal);
		Assert.Equal("ready", Assert.IsType<Entry>(page.Content).Text);
	}

	[Theory]
	[InlineData("{Binding Path=[await approval]}", "ready")]
	[InlineData("{Binding [await approval].Length}", "5")]
	public void AwaitInRootIndexerKeyRemainsAStringPath(string expression, string expected)
	{
		var model = ModelCode.Replace("public string Name => User.Name;", """
			public string this[string key] => key == "await approval" ? "ready" : throw new ArgumentException(key);
			""", StringComparison.Ordinal);
		var (page, output, _) = Compile(expression, modelCode: model, typed: false);
		Assert.DoesNotContain("asyncGetter:", output, StringComparison.Ordinal);
		Assert.Equal(expected, Assert.IsType<Entry>(page.Content).Text);
	}

	[Theory]
	[InlineData("{= Messages[await Value]}")]
	[InlineData("{Binding Path=(Messages[await Value])}")]
	public void AwaitInIndexerExpressionStillCompiles(string expression)
	{
		var model = ModelCode.Replace("public string Name => User.Name;", """
			public System.Collections.Generic.Dictionary<string, string> Messages { get; } =
				new() { ["ready"] = "value from awaited key" };
			""", StringComparison.Ordinal);
		var (page, output, _) = Compile(expression, modelCode: model);
		Assert.Contains("asyncGetter:", output, StringComparison.Ordinal);
		Assert.Equal("value from awaited key", Assert.IsType<Entry>(page.Content).Text);
	}

	[Fact]
	public void SynchronousExpressionDoesNotCaptureASecondCallToTheSamePageMethod()
	{
		var (page, _, _) = Compile("{= Active ? this.FormatName(1) : this.FormatName(2), BindBack=Save}");
		Assert.Equal("short", Assert.IsType<Entry>(page.Content).Text);
	}

	[Fact]
	public void AwaitNamedPageMethodDoesNotRequireDataType()
	{
		var model = ModelCode.Replace("string PagePrefix => \"page \";", "string @await(string value) => value;", StringComparison.Ordinal);
		var (page, output, _) = Compile("{= await('ready')}", modelCode: model, typed: false);
		Assert.DoesNotContain("asyncGetter:", output, StringComparison.Ordinal);
		Assert.Equal("ready", Assert.IsType<Entry>(page.Content).Text);
	}

	[Theory]
	[InlineData("await!", "ready")]
	[InlineData("(await!)", "ready")]
	[InlineData("await !", "ready")]
	[InlineData("await!.ToString()", "ready")]
	[InlineData("await! + ' suffix'", "ready suffix")]
	[InlineData("await ! + ' suffix'", "ready suffix")]
	[InlineData("await! + ' suffix'", "ready suffix", true)]
	public void NullForgivingAwaitNamedPropertyRemainsSynchronous(string expression, string expected, bool typed = false)
	{
		var member = typed ? "public string Name => User.Name;" : "string PagePrefix => \"page \";";
		var model = ModelCode.Replace(member, "public string? @await => \"ready\";", StringComparison.Ordinal);
		var markup = $"{{= {expression}}}";
		var xaml = PageXaml(markup, typed: typed).Replace("<Entry ", "<Label ", StringComparison.Ordinal);
		var (page, output, _) = Compile(markup, modelCode: model, xaml: xaml);
		Assert.DoesNotContain("asyncGetter:", output, StringComparison.Ordinal);
		Assert.Equal(expected, Assert.IsType<Label>(page.Content).Text);
	}

	[Fact]
	public void MalformedAwaitWithoutMatchingMemberStillRequiresDataType()
	{
		var (result, _) = RunGenerator(PageXaml("{= await!}", typed: false), ModelCode);
		Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error
			&& diagnostic.GetMessage().Contains("Explicit asynchronous bindings require x:DataType.", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("await + 0.25", 0.5)]
	[InlineData("await - 0.125", 0.125)]
	public void AwaitNamedPagePropertyInArithmeticDoesNotRequireDataType(string expression, double expected)
	{
		var code = ModelCode.Replace("string PagePrefix => \"page \";", "double @await => 0.25;", StringComparison.Ordinal);
		var xaml = PageXaml(expression, typed: false).Replace($"<Entry Text=\"{expression}\" />",
			$"<Slider Value=\"{{= {expression}}}\" />", StringComparison.Ordinal);
		var (page, output, _) = Compile(expression, modelCode: code, xaml: xaml);
		Assert.DoesNotContain("asyncGetter:", output, StringComparison.Ordinal);
		Assert.Equal(expected, Assert.IsType<Slider>(page.Content).Value);
	}

	[Fact]
	public void InapplicableAwaitNamedPageMethodDoesNotHideExplicitAwait()
	{
		var model = ModelCode.Replace("string PagePrefix => \"page \";", "string @await(string value) => \"wrong\";", StringComparison.Ordinal);
		var (page, output, _) = Compile("{= await (Value)}", modelCode: model);
		Assert.Contains("asyncGetter:", output, StringComparison.Ordinal);
		Assert.Equal("ready", Assert.IsType<Entry>(page.Content).Text);
	}

	[Fact]
	public void BindingPathAwaitIsNotHiddenByPageMethod()
	{
		var model = ModelCode.Replace("string PagePrefix => \"page \";", "string @await(Task<string> value) => \"wrong\";", StringComparison.Ordinal);
		var (page, output, _) = Compile("{Binding Path=await (Value)}", modelCode: model);
		Assert.Contains("asyncGetter:", output, StringComparison.Ordinal);
		Assert.Equal("ready", Assert.IsType<Entry>(page.Content).Text);
	}

	[Fact]
	public void LocalCommandWithAsyncCallbackDoesNotRequireDataType()
	{
		const string xaml = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" x:Class="Test.TestPage">
				<Button Command="{= new Microsoft.Maui.Controls.Command(async () => await this.SaveAsync())}" />
			</ContentPage>
			""";
		var code = ModelCode.Replace("Task<string>? Cached => null;", """
			public bool Saved { get; private set; }
			Task SaveAsync() { Saved = true; return Task.CompletedTask; }
			""", StringComparison.Ordinal);
		var (page, output, _) = Compile("", modelCode: code, xaml: xaml);
		Assert.DoesNotContain("asyncGetter:", output, StringComparison.Ordinal);
		Assert.IsType<Command>(Assert.IsType<Button>(page.Content).Command).Execute(null);
		Assert.Equal(true, page.GetType().GetProperty("Saved")!.GetValue(page));
	}

	[Fact]
	public void AsyncPageCaptureDoesNotShadowPatternVariable()
	{
		var (page, _, _) = Compile("{= (await Value) is var __capture_PagePrefix ? __capture_PagePrefix + this.PagePrefix : 'empty'}");
		Assert.Equal("readypage ", Assert.IsType<Entry>(page.Content).Text);
	}

	[Theory]
	[InlineData("Path ==")]
	[InlineData("Path==")]
	public void PositionalAsyncBindingCanComparePropertyNamedPath(string comparison)
	{
		var (page, _, _) = Compile($"{{Binding {comparison} await Value, Mode=OneWay}}", raw: true);
		var view = page.Content!;
		var value = view.GetType().GetProperty("Value")!;
		Assert.True(Assert.IsType<bool>(value.GetValue(view)));
	}

	[Theory]
	[InlineData("{Binding Path=(await GetUserDataAsync(ct)).Name}", "asyncGetter:")]
	[InlineData("{= (await GetUserDataAsync(ct)).Name}", "asyncGetter:")]
	[InlineData("{Binding Path=await Read(Prefix, ct)}", "asyncGetter:")]
	[InlineData("{= await Read(Prefix, ct)}", "asyncGetter:")]
	[InlineData("{Binding Path=await Deferred}", "asyncGetter:")]
	[InlineData("{Binding PathFor(await Value, ct), Mode=OneWay}", "asyncGetter:")]
	[InlineData("{Binding PathReady ? await Value : 'disabled', Mode=OneWay}", "asyncGetter:")]
	[InlineData("{= await Deferred}", "asyncGetter:")]
	[InlineData("{= await Loader.Load(Value)}", "asyncGetter:")]
	[InlineData("{= await (this.Cached ?? Value)}", "asyncGetter:")]
	public void ExplicitAsyncSyntaxProducesValues(string expression, string expected)
	{
		var (page, output, _) = Compile(expression);
		Assert.Contains(expected, output, StringComparison.Ordinal);
		Assert.Contains("TypedBinding<global::Test.VM, string>", output, StringComparison.Ordinal);
		Assert.Equal("ready", Assert.IsType<Entry>(page.Content).Text);
		var entry = Assert.IsType<Entry>(page.Content);
		entry.Text = "edited";
		Assert.Equal("edited", entry.Text);
	}

	[Theory]
	[InlineData("'prefix, '", "prefix, ready")]
	[InlineData("&quot;a'b'c&quot;", "a'b'cready")]
	[InlineData("&quot;&quot;&quot;a&quot;b'c'd&quot;&quot;&quot;", "a\"b'c'dready")]
	public void ExplicitBindingPathPreservesQuotedArguments(string argument, string expected)
	{
		var (page, output, _) = Compile($"{{Binding Path=await Read({argument}, ct), Mode=OneWay}}");
		Assert.Contains("asyncGetter:", output, StringComparison.Ordinal);
		Assert.Equal(expected, Assert.IsType<Entry>(page.Content).Text);
	}

	[Fact]
	public void FirstNamedBindingArgumentMayContainAwaitAsLiteralText()
	{
		var (page, _, _) = Compile("{Binding FallbackValue=await approval, Path=Missing}", typed: false);
		Assert.Equal("await approval", Assert.IsType<Entry>(page.Content).Text);
	}

	[Fact]
	public void SingleQuotedBindingInterpolationKeepsTheOriginalMarkupBoundary()
	{
		var (page, output, _) = Compile(
			"{Binding Path=$'Name: &quot;{await GetPendingUserDataAsync(ct)}&quot;', FallbackValue='waiting, now'}");
		Assert.Contains("asyncGetter:", output, StringComparison.Ordinal);
		Assert.Equal("waiting, now", Assert.IsType<Entry>(page.Content).Text);
	}

	[Fact]
	public void CustomBindingExtensionKeepsOrdinaryPathParsing()
	{
		const string expression = "{test:Binding Path=await 'x'}";
		const string extension = """

			public sealed class BindingExtension : Microsoft.Maui.Controls.Xaml.IMarkupExtension<string>
			{
				public string Path { get; set; } = "";
				public string ProvideValue(IServiceProvider serviceProvider) => Path;
				object Microsoft.Maui.Controls.Xaml.IMarkupExtension.ProvideValue(IServiceProvider serviceProvider) => ProvideValue(serviceProvider);
			}
			""";
		var (page, _, _) = Compile(expression, modelCode: ModelCode + extension);
		Assert.Equal("await x", Assert.IsType<Entry>(page.Content).Text);
	}

	[Theory]
	[InlineData("{= $&quot;it's {await Read('prefix, ', ct)}&quot;}", "it's prefix, ready")]
	[InlineData("{= $'{await Read('prefix, ', ct)}'}", "prefix, ready")]
	[InlineData("{= $'&quot;{await Read($'prefix {1}, ', ct)}&quot;'}", "\"prefix 1, ready\"")]
	[InlineData("{= $@'it''s &quot;quoted&quot; {await Read('prefix, ', ct)}'}", "it's \"quoted\" prefix, ready")]
	public void AsyncInterpolationTranslatesQuotesInLiteralTextAndExpressionHoles(string expression, string expected)
	{
		var (page, output, _) = Compile(expression);
		Assert.Contains("asyncGetter:", output, StringComparison.Ordinal);
		Assert.Equal(expected, Assert.IsType<Entry>(page.Content).Text);
	}

	[Fact]
	public void ExplicitBindingPathProjectsBindingContextOfXReference()
	{
		var (page, output, _) = Compile("{Binding Path=await BindingContext.Value, Source={x:Reference Root}}", nameRoot: true);
		Assert.Contains("asyncGetter:", output, StringComparison.Ordinal);
		Assert.Equal("ready", Assert.IsType<Entry>(page.Content).Text);
	}

	[Fact]
	public void CancellationAwareBindBackUsesFallbackUntilSynchronousPathIsAvailable()
	{
		var (page, _, model) = Compile("{Binding Path=Child.Name, BindBack=SaveAsyncWithToken, FallbackValue=Loading, Mode=TwoWay}");
		var entry = Assert.IsType<Entry>(page.Content);
		Assert.Equal("Loading", entry.Text);
		model.GetType().GetMethod("RestoreChild")!.Invoke(model, [false]);
		Assert.Equal("ready", entry.Text);
		entry.Text = "edited";
		Assert.Equal("edited", model.GetType().GetProperty("Written")!.GetValue(model));
	}

	[Fact]
	public void CancellationAwareBindBackKeepsReferencedContextPath()
	{
		var code = ModelCode
			.Replace("public string Name => User.Name;", "public string Title => Prefix + \"model\";", StringComparison.Ordinal)
			.Replace("new(nameof(Prefix))", "new(nameof(Title))", StringComparison.Ordinal)
			.Replace("string PagePrefix => \"page \";", """
				public string? SavedTitle { get; private set; }
				public Task SaveTitle(string value, CancellationToken ct)
				{
					SavedTitle = ct.CanBeCanceled ? value : null;
					return Task.CompletedTask;
				}
				""", StringComparison.Ordinal);
		var (page, output, model) = Compile("{Binding BindingContext.Title, Source={x:Reference Root}, BindBack=SaveTitle, Mode=TwoWay}", modelCode: code, nameRoot: true);
		page.Title = "page";
		var entry = Assert.IsType<Entry>(page.Content);
		Assert.Contains("asyncSetter:", output, StringComparison.Ordinal);
		Assert.Equal("model", entry.Text);
		model.GetType().GetProperty("Prefix")!.SetValue(model, "new ");
		Assert.Equal("new model", entry.Text);
		entry.Text = "edited";
		Assert.Equal("edited", page.GetType().GetProperty("SavedTitle")!.GetValue(page));
	}

	[Theory]
	[InlineData("{Binding Value}", "Value")]
	[InlineData("{= Value}", "Value")]
	[InlineData("{= ((Value))}", "Value")]
	[InlineData("{Binding Changes}", "Changes")]
	[InlineData("{= Changes}", "Changes")]
	public void RawTaskAndObservableValuesRemainRaw(string expression, string member)
	{
		var (page, output, model) = Compile(expression, raw: true);
		Assert.DoesNotContain("asyncGetter:", output, StringComparison.Ordinal);
		Assert.Same(model.GetType().GetProperty(member)!.GetValue(model), page.Content!.GetType().GetProperty("Value")!.GetValue(page.Content));
	}

	[Theory]
	[InlineData("{Binding Path=(await GetUserDataAsync(ct)).Name}")]
	[InlineData("{= (await GetUserDataAsync(ct)).Name}")]
	public void DependenciesAfterAwaitReevaluateWholeGetterAndCancelPreviousToken(string expression)
	{
		var (page, output, model) = Compile(expression);
		Assert.Contains("__context.Listen", output, StringComparison.Ordinal);
		var type = model.GetType();
		Assert.Equal(1, type.GetProperty("Calls")!.GetValue(model));
		var user = type.GetProperty("User")!.GetValue(model)!;
		user.GetType().GetProperty("Name")!.SetValue(user, "changed");
		Assert.Equal("changed", Assert.IsType<Entry>(page.Content).Text);
		Assert.Equal(2, type.GetProperty("Calls")!.GetValue(model));
		Assert.Equal(true, type.GetProperty("WasCanceled")!.GetValue(model));
		type.GetMethod("Refresh")!.Invoke(model, null);
		Assert.Equal(3, type.GetProperty("Calls")!.GetValue(model));
	}

	[Theory]
	[InlineData("{= (await this.LoadAsync(ct)) + Name}", "loaded ready", 1)]
	[InlineData("{= false ? await this.LoadAsync(token: ct) : Name}", "ready", 0)]
	[InlineData("{= false ? await this.LoadCallback(ct => ct) : Name}", "ready", 1)]
	[InlineData("{= false ? await this.LoadAsync('constant ') : Name}", "ready", 1)]
	public void AsyncExpressionPassesCurrentTokenToPageMethod(string expression, string text, int calls)
	{
		var (page, _, _) = Compile(expression);
		Assert.Equal(text, Assert.IsType<Entry>(page.Content).Text);
		Assert.Equal(calls, page.GetType().GetProperty("Loads")!.GetValue(page));
	}

	[Theory]
	[InlineData("this.Format")]
	[InlineData("Format")]
	public void PageMethodWithAwaitedArgumentRunsInAsyncGetter(string method)
	{
		var (page, _, _) = Compile($"{{= {method}(await global::System.Threading.Tasks.Task.FromResult('ready'))}}");
		Assert.Equal("ready", Assert.IsType<Entry>(page.Content).Text);
	}

	[Theory]
	[InlineData("{= (await Value) is var __result ? __result : 'empty'}")]
	[InlineData("{= (await Value) is var ct ? ct : 'empty'}")]
	[InlineData("{= !((await Value) is string ct) ? 'empty' : ct}")]
	[InlineData("{= (await GetUserDataAsync(ct)).Name is var __cancellationToken ? await ReadWithFormatter(ct => ct == __cancellationToken ? ct : 'wrong') : 'empty'}")]
	public void ExplicitAwaitProbeAvoidsLocalIdentifierCollision(string expression)
	{
		var (page, _, _) = Compile(expression);
		Assert.Equal("ready", Assert.IsType<Entry>(page.Content).Text);
	}

	[Theory]
	[InlineData("{= await this.LoadAsync(ct) + await ReadWithFormatter(__root => __root)}", "loaded ready")]
	[InlineData("{= await ReadWithFormatter(__root => this.LoadAsync(__root).Result)}", "readyready")]
	[InlineData("{Binding Path=await ReadWithFormatter(__source => Prefix + __source)}", "ready")]
	public void ExplicitAwaitKeepsCallerCallbackIdentifiers(string expression, string expected)
	{
		var (page, _, _) = Compile(expression);
		Assert.Equal(expected, Assert.IsType<Entry>(page.Content).Text);
	}

	[Theory]
	[InlineData("{Binding Path=await Value, BindBack=SavePending, Mode=TwoWay}")]
	[InlineData("{= await Value, BindBack=SavePending}")]
	[InlineData("{Binding Path=await Value, BindBack=SavePendingWithToken, Mode=TwoWay}")]
	public async Task GenericTaskBindBackWaitsBeforeRefreshing(string expression)
	{
		var code = ModelCode.Replace("""public Task<string> Value { get; } = Task.FromResult("ready");""", """
			public Task<string> Value { get; private set; } = Task.FromResult("ready");
			readonly TaskCompletionSource<bool> save = new();
			public async Task<bool> SavePending(string value)
			{
				await save.Task;
				Value = Task.FromResult(value.ToUpperInvariant());
				return true;
			}
			public Task<bool> SavePendingWithToken(string value, CancellationToken token)
				=> token.CanBeCanceled ? SavePending(value) : throw new InvalidOperationException("Missing setter token");
			public void CompleteSave() => save.SetResult(true);
			""", StringComparison.Ordinal);
		var (page, _, model) = Compile(expression, modelCode: code);
		var entry = Assert.IsType<Entry>(page.Content);
		Assert.Equal("ready", entry.Text);
		var refreshed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		entry.TextChanged += (_, change) =>
		{
			if (change.NewTextValue == "EDITED")
				refreshed.TrySetResult();
		};
		entry.Text = "edited";
		Assert.Equal("edited", entry.Text);
		model.GetType().GetMethod("CompleteSave")!.Invoke(model, null);
		await refreshed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
		Assert.Equal("EDITED", entry.Text);
	}

	[MetadataUpdateTheory]
	[InlineData("{= await this.LoadAsync(ct) + await ReadWithFormatter(__root => __root)}", "loaded ready")]
	[InlineData("{= await ReadWithFormatter(__root => this.LoadAsync(__root).Result)}", "readyready")]
	[InlineData("{Binding Path=await ReadWithFormatter(__source => Prefix + __source)}", "ready")]
	public void HotReloadKeepsCallerCallbackIdentifiers(string expression, string expected)
	{
		using var harness = new XamlHotReloadTestHarness(nameof(HotReloadKeepsCallerCallbackIdentifiers), "Test.TestPage", ModelCode);
		var generation = harness.Generate(PageXaml("initial"), PageXaml(expression));
		harness.RunLive(generation, live =>
		{
			var updated = live.GetInstance<ContentPage>();
			updated.BindingContext = Activator.CreateInstance(updated.GetType().Assembly.GetType("Test.VM")!)!;
			live.ApplyUpdate<ContentPage>(1);
			Assert.Equal(expected, Assert.IsType<Entry>(updated.Content).Text);
		});
	}

	[Theory]
	[InlineData("{= await ReadWithFormatter(s => this.Format(s))}")]
	[InlineData("{= await ReadWithFormatter(s => { var text = s; return Format(text); })}")]
	public void AsyncExpressionPreservesCallerLocals(string expression)
	{
		var (page, _, _) = Compile(expression);
		Assert.Equal("ready", Assert.IsType<Entry>(page.Content).Text);
	}

	[Theory]
	[InlineData("{Binding Path=await Read(Prefix, ct)}")]
	[InlineData("{= await Read(Prefix, ct)}")]
	[InlineData("{= await this.LoadAsync(Prefix, ct)}")]
	[InlineData("{= await this.LoadAsync(Prefix)}")]
	[InlineData("{= await LoadAsync(Prefix)}")]
	[InlineData("{= await this.Prefix(Prefix)}")]
	public void AsyncBindingRefreshesWhenOnlyTheMethodArgumentChanges(string expression)
	{
		var (page, _, model) = Compile(expression);
		var entry = Assert.IsType<Entry>(page.Content);
		Assert.Equal("ready", entry.Text);
		model.GetType().GetProperty("Prefix")!.SetValue(model, "changed ");
		Assert.Equal("changed ready", entry.Text);
	}

	[Theory]
	[InlineData("{= Active ? await Value : Count, BindBack=SaveObject}")]
	[InlineData("{Binding Path=Active ? await Value : Count, BindBack=SaveObject}")]
	public void AsyncBindBackProvidesContextualTypeForMixedConditional(string expression)
	{
		var (page, output, model) = Compile(expression);
		Assert.Contains("TypedBinding<global::Test.VM, object>", output, StringComparison.Ordinal);
		var entry = Assert.IsType<Entry>(page.Content);
		Assert.Equal("ready", entry.Text);
		entry.Text = "edited";
		Assert.Equal("edited", model.GetType().GetProperty("Written")!.GetValue(model));
	}

	[MetadataUpdateTheory]
	[InlineData(false, "static user => user.Name")]
	[InlineData(true, "static user => user.Name")]
	[InlineData(false, "static user => user is { Name: 'ready' } ? 'ready' : 'empty'")]
	[InlineData(true, "static user => user is { Name: 'ready' } ? 'ready' : 'empty'")]
	[InlineData(false, "User => User.Name")]
	[InlineData(true, "(@User) => User.Name")]
	[InlineData(false, "user => user is { } User ? User.Name : 'empty'")]
	[InlineData(true, "user => user is { } User ? User.Name : 'empty'")]
	[InlineData(false, "_ => (from User in QueryUsers select User.Name).First")]
	[InlineData(true, "_ => (from QueryUsers in QueryUsers select QueryUsers into User select User.Name).First")]
	[InlineData(false, "__context => __context.Name")]
	[InlineData(true, "__context => { var __context_ = __context; return __context_.Name; }")]
	[InlineData(false, "static delegate (SelectorUser user) { return user.Name; }")]
	[InlineData(true, "static delegate (SelectorUser user) { return user.Name; }")]
	[InlineData(false, "static user => { static string Format() => 'ready'; return Format(); }")]
	[InlineData(true, "static user => { static T Format&lt;T&gt;(T value) => value; return Format&lt;string&gt;(user.Name); }")]
	[InlineData(false, "_ => { foreach (var Users in Users) return Users.Name; return 'empty'; }")]
	[InlineData(true, "_ => { foreach (var User in Users) return User.Name; return 'empty'; }")]
	[InlineData(false, "_ => { for (int Limit = 0; Limit &lt; 1; Limit++) { } return 'ready'; }")]
	[InlineData(true, "_ => { for (int Limit = 0; Limit &lt; 1; Limit++) { } return 'ready'; }")]
	[InlineData(false, "_ => { foreach (var (User, index) in UserPairs) return User.Name; return 'empty'; }")]
	[InlineData(true, "_ => { foreach (var (User, index) in UserPairs) return User.Name; return 'empty'; }")]
	public void ExplicitAsyncGetterPreservesNestedCallback(bool bindingPath, string selector)
	{
		var code = ModelCode.Replace("using System;", "using System;\nusing SelectorUser = Test.User;", StringComparison.Ordinal)
			.Replace("namespace Test;", """
			namespace Test;
			public sealed class QuerySource<T>(T value)
			{
				public QuerySource<TResult> Select<TResult>(Func<T, TResult> selector) => new(selector(value));
				public T First => value;
			}
			""", StringComparison.Ordinal)
			.Replace("public string Name => User.Name;", """
			public string Name => User.Name;
			public Task<string> ReadWithSelector(Func<User, string> selector) => Task.FromResult(selector(new User()));
			""", StringComparison.Ordinal);
		code = code.Replace("public User User { get; } = new();", """
			public int OuterUserReads { get; private set; }
			public User User { get { OuterUserReads++; return new() { Name = "outer" }; } }
			public User[] Users => [new User()];
			public QuerySource<User> QueryUsers => new(new User());
			public (User, int)[] UserPairs => [(new User(), 0)];
			public int Limit => 3;
			""", StringComparison.Ordinal);
		var expression = $"{{{(bindingPath ? "Binding Path=" : "= ")}await ReadWithSelector({selector}) + Prefix}}";
		var (page, _, model) = Compile(expression, modelCode: code);
		Assert.Equal("ready", Assert.IsType<Entry>(page.Content).Text);
		model.GetType().GetProperty("Prefix")!.SetValue(model, " updated");
		Assert.Equal("ready updated", Assert.IsType<Entry>(page.Content).Text);
		Assert.Equal(0, model.GetType().GetProperty("OuterUserReads")!.GetValue(model));

		using var harness = new XamlHotReloadTestHarness(nameof(ExplicitAsyncGetterPreservesNestedCallback), "Test.TestPage", code);
		var generation = harness.Generate(PageXaml("literal"), PageXaml(expression));
		harness.RunLive(generation, live =>
		{
			var updated = live.GetInstance<ContentPage>();
			var updatedModel = Activator.CreateInstance(updated.GetType().Assembly.GetType("Test.VM")!)!;
			updated.BindingContext = updatedModel;
			live.ApplyUpdate<ContentPage>(1);
			Assert.Equal("ready", Assert.IsType<Entry>(updated.Content).Text);
			updatedModel.GetType().GetProperty("Prefix")!.SetValue(updatedModel, " updated");
			Assert.Equal("ready updated", Assert.IsType<Entry>(updated.Content).Text);
			Assert.Equal(0, updatedModel.GetType().GetProperty("OuterUserReads")!.GetValue(updatedModel));
		});
	}

	[Theory]
	[InlineData("{= (await GetUserDataAsync(ct)) is { } ? 'ready' : 'empty'}")]
	[InlineData("{Binding Path=(await GetUserDataAsync(ct)) is { } ? 'ready' : 'empty'}")]
	public void ExplicitAsyncGetterAcceptsEmptyPropertyPattern(string expression)
	{
		var (page, _, _) = Compile(expression);
		Assert.Equal("ready", Assert.IsType<Entry>(page.Content).Text);
	}

	[Theory]
	[InlineData("{= (await GetUserDataAsync(ct)) is { Name: 'ready' }}", "property")]
	[InlineData("{Binding Path=(await GetUserDataAsync(ct)) is { Name: 'ready' }}", "property")]
	[InlineData("{= (await GetItemsAsync()) is []}", "list")]
	[InlineData("{Binding Path=(await GetItemsAsync()) is []}", "list")]
	[InlineData("{= (await GetUserDataAsync(ct)) is ('ready', true)}", "positional")]
	[InlineData("{Binding Path=(await GetUserDataAsync(ct)) is (&quot;ready&quot;, true)}", "positional")]
	public void ExplicitAsyncGetterRejectsUnobservablePattern(string expression, string patternKind)
	{
		var code = ModelCode.Replace("public string Name => User.Name;", """
			public string Name => User.Name;
			public Task<System.Collections.ObjectModel.ObservableCollection<string>> GetItemsAsync() => Task.FromResult(new System.Collections.ObjectModel.ObservableCollection<string>());
			""", StringComparison.Ordinal);
		var (result, _) = RunGenerator(PageXaml(expression), code);
		Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error
			&& diagnostic.GetMessage().Contains($"cannot observe members read by a {patternKind} pattern", StringComparison.Ordinal));
	}

	const string PageCallbackBinding = "{= ReadWithFormatterSync(s => this.FormatForBinding(s)), BindBack=SaveAsyncWithToken}";

	static string PageCallbackModelCode() =>
		ModelCode.Replace("public string Name => User.Name;", """
			public string Name => User.Name;
			public string ReadWithFormatterSync(Func<string, string> formatter) => formatter(Name);
			""", StringComparison.Ordinal)
			.Replace("public TestPage() => InitializeComponent();", """
			string FormatForBinding(string value) => "[" + value + "]";
			public TestPage() => InitializeComponent();
			""", StringComparison.Ordinal);

	[Fact]
	public void SynchronousGetterKeepsPageCallInsideCallbackWithCancellationAwareBindBack()
	{
		var (page, output, model) = Compile(PageCallbackBinding, modelCode: PageCallbackModelCode());
		Assert.Contains("asyncSetter:", output, StringComparison.Ordinal);
		var entry = Assert.IsType<Entry>(page.Content);
		Assert.Equal("[ready]", entry.Text);
		entry.Text = "edited";
		Assert.Equal("edited", model.GetType().GetProperty("Written")!.GetValue(model));
	}

	[MetadataUpdateFact]
	public void HotReloadKeepsPageCallInsideCallbackWithCancellationAwareBindBack()
	{
		using var harness = new XamlHotReloadTestHarness(nameof(HotReloadKeepsPageCallInsideCallbackWithCancellationAwareBindBack), "Test.TestPage", PageCallbackModelCode());
		var generation = harness.Generate(PageXaml("literal"), PageXaml(PageCallbackBinding));
		harness.RunLive(generation, live =>
		{
			var updated = live.GetInstance<ContentPage>();
			updated.BindingContext = Activator.CreateInstance(updated.GetType().Assembly.GetType("Test.VM")!)!;
			live.ApplyUpdate<ContentPage>(1);
			Assert.Equal("[ready]", Assert.IsType<Entry>(updated.Content).Text);
		});
	}

	[Theory]
	[InlineData("{Binding Path=(await GetPendingUserDataAsync(ct)).Name, FallbackValue=pending}")]
	[InlineData("{= (await GetPendingUserDataAsync(ct)).Name}")]
	public async Task PendingAwaitTracksResultPropertiesAndCancelsSupersededEvaluation(string expression)
	{
		var (page, _, model) = Compile(expression);
		var entry = Assert.IsType<Entry>(page.Content);
		Assert.Equal(expression.StartsWith("{Binding", StringComparison.Ordinal) ? "pending" : null, entry.Text);
		var type = model.GetType();
		var token = (System.Threading.CancellationToken)type.GetProperty("LastToken")!.GetValue(model)!;
		type.GetMethod("RefreshPending")!.Invoke(model, null);
		Assert.True(token.IsCancellationRequested);
		var delivered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		entry.PropertyChanged += (_, args) =>
		{
			if (args.PropertyName == nameof(Entry.Text) && entry.Text == "ready")
				delivered.TrySetResult();
		};
		type.GetMethod("CompletePending")!.Invoke(model, null);
		await delivered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
		Assert.Equal("ready", entry.Text);
		var user = type.GetProperty("User")!.GetValue(model)!;
		user.GetType().GetProperty("Name")!.SetValue(user, "changed");
		Assert.Equal("changed", entry.Text);
	}

	[Theory]
	[InlineData("Settings[theme]")]
	[InlineData("Settings[dark.theme]")]
	[InlineData("[theme]")]
	public void BindBackWithTokenPreservesLiteralIndexerKey(string path)
	{
		const string members = """
			public System.Collections.Generic.Dictionary<string, string> Settings { get; } =
				new() { ["theme"] = "ready", ["dark.theme"] = "ready" };
			public string this[string key] => Settings[key];
			public string theme => "not a literal key";
			""";
		var (page, _, model) = Compile($"{{Binding Path={path}, BindBack=SaveWithToken, Mode=TwoWay}}",
			modelCode: ModelCode.Replace("public string Name => User.Name;", members, StringComparison.Ordinal));
		var entry = Assert.IsType<Entry>(page.Content);
		Assert.Equal("ready", entry.Text);
		entry.Text = "edited";
		Assert.Equal("edited", model.GetType().GetProperty("Written")!.GetValue(model));
		Assert.True(Assert.IsType<System.Threading.CancellationToken>(model.GetType().GetProperty("SetterToken")!.GetValue(model)).CanBeCanceled);
	}

	[Theory]
	[InlineData("SaveOptionalFlag", false)]
	[InlineData("SaveTokenAndOptionalFlag", true)]
	public void BindBackPassesArgumentsSelectedByOverloadResolution(string method, bool expectsToken)
	{
		var (page, _, model) = Compile($"{{Binding Path=await Value, BindBack={method}, Mode=TwoWay}}");
		var entry = Assert.IsType<Entry>(page.Content);
		Assert.Equal("ready", entry.Text);
		entry.Text = "edited";
		var type = model.GetType();
		Assert.Equal("edited", type.GetProperty("Written")!.GetValue(model));
		Assert.Equal(expectsToken, ((System.Threading.CancellationToken)type.GetProperty("SetterToken")!.GetValue(model)!).CanBeCanceled);
	}

	[Theory]
	[InlineData(false, false, "Save")]
	[InlineData(true, false, "Save")]
	[InlineData(false, true, "Save")]
	[InlineData(true, true, "Save")]
	[InlineData(false, false, "SaveAsync")]
	[InlineData(true, false, "SaveAsync")]
	[InlineData(false, true, "SaveAsync")]
	[InlineData(true, true, "SaveAsync")]
	[InlineData(false, true, "SaveMixed")]
	[InlineData(true, true, "SaveMixedAsync")]
	[InlineData(false, false, "SaveWithToken")]
	[InlineData(true, false, "SaveWithToken")]
	[InlineData(false, true, "SaveWithToken")]
	[InlineData(true, true, "SaveWithToken")]
	[InlineData(false, false, "SaveAsyncWithToken")]
	[InlineData(true, false, "SaveAsyncWithToken")]
	[InlineData(false, true, "SaveAsyncWithToken")]
	[InlineData(true, true, "SaveAsyncWithToken")]
	[InlineData(false, false, "SaveAsyncOptionalToken")]
	[InlineData(true, false, "SaveAsyncOptionalToken")]
	[InlineData(false, true, "SaveAsyncOptionalToken")]
	[InlineData(true, true, "SaveAsyncOptionalToken")]
	public void BindBackSupportsSyncAndTaskMethodsWithOptionalToken(bool expressionSyntax, bool asyncGetter, string method)
	{
		var getter = asyncGetter ? "(await GetUserDataAsync(ct)).Name" : "Name";
		var expression = expressionSyntax ? $"{{= {getter}, BindBack={method}}}" : $"{{Binding Path={getter}, BindBack={method}}}";
		var (page, _, model) = Compile(expression);
		var entry = Assert.IsType<Entry>(page.Content);
		Assert.Equal("ready", entry.Text);
		entry.Text = "edited";
		Assert.Equal("edited", model.GetType().GetProperty("Written")!.GetValue(model));
		if (method.EndsWith("Token", StringComparison.Ordinal))
			Assert.True(((System.Threading.CancellationToken)model.GetType().GetProperty("SetterToken")!.GetValue(model)!).CanBeCanceled);
	}

	[MetadataUpdateTheory]
	[InlineData("{= await Loader.Load(Value)}")]
	[InlineData("{= await (this.Cached ?? Value)}")]
	[InlineData("{= (await GetUserDataAsync(ct)).Name}")]
	[InlineData("{Binding Path=(await GetUserDataAsync(ct)).Name}")]
	[InlineData("{= (await GetUserDataAsync(ct)).Name, BindBack=SaveAsyncWithToken}")]
	[InlineData("{Binding Path=(await GetUserDataAsync(ct)).Name, BindBack=SaveAsyncWithToken}")]
	[InlineData("{= (await this.LoadAsync(ct)) + Name}", "loaded ready")]
	[InlineData("{= await this.LoadAsync(Prefix)}", "ready", "changed ready")]
	[InlineData("{= await ReadWithFactory(Format => Format())}", "ready")]
	[InlineData("{= await this.LoadAsync(Prefix) + 'this.LoadAsync(Prefix)'}",
		"readythis.LoadAsync(Prefix)", "changed readythis.LoadAsync(Prefix)")]
	[InlineData("{= await this.LoadAsync(Prefix) + await this.LoadAsync(Other)}",
		"readyother ready", "changed readyother ready")]
	[InlineData("{= await this.LoadAsync(this.PagePrefix + Prefix)}",
		"page ready", "page changed ready")]
	public void HotReloadUsesExplicitAsyncBindingContract(string expression, string expected = "ready", string? expectedAfterPrefixChange = null)
	{
		var (initialized, _, _) = Compile(expression);
		Assert.Equal(expected, Assert.IsType<Entry>(initialized.Content).Text);

		using var harness = new XamlHotReloadTestHarness(nameof(HotReloadUsesExplicitAsyncBindingContract), "Test.TestPage", ModelCode);
		var generation = harness.Generate(PageXaml("initial"), PageXaml(expression));
		Assert.Contains("TypedBinding<global::Test.VM, string>", generation[1].UpdateComponentSource!, StringComparison.Ordinal);
		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var model = Activator.CreateInstance(page.GetType().Assembly.GetType("Test.VM")!)!;
			page.BindingContext = model;
			live.ApplyUpdate<ContentPage>(1);
			var entry = Assert.IsType<Entry>(page.Content);
			Assert.Equal(expected, entry.Text);
			if (expectedAfterPrefixChange is not null)
			{
				model.GetType().GetProperty("Prefix")!.SetValue(model, "changed ");
				Assert.Equal(expectedAfterPrefixChange, entry.Text);
			}
			if (expression.Contains("BindBack", StringComparison.Ordinal))
			{
				entry.Text = "edited";
				Assert.Equal("edited", model.GetType().GetProperty("Written")!.GetValue(model));
			}
		});
	}

	[Theory]
	[InlineData("{Binding Name, BindBack=SaveAsync}")]
	[InlineData("{= Name, BindBack=SaveAsync}")]
	[InlineData("{Binding Name, BindBack=TrySave}")]
	[InlineData("{= Name, BindBack=SaveValueTask}")]
	[InlineData("{= Name, BindBack=SaveMixed}")]
	[InlineData("{Binding Name, BindBack=SaveMixedAsync}")]
	[InlineData("{Binding Name, BindBack=SaveOverloaded}")]
	[InlineData("{= Name, BindBack=SaveOverloaded}")]
	[InlineData("{Binding Name, BindBack=SaveWithIncompatibleLegacyOverload}")]
	[InlineData("{= Name, BindBack=SaveWithIncompatibleLegacyOverload}")]
	public void LegacyBindBackDiscardsReturnValueWithoutRefreshing(string expression)
	{
		var (page, output, model) = Compile(expression);
		Assert.DoesNotContain("asyncSetter:", output, StringComparison.Ordinal);
		var entry = Assert.IsType<Entry>(page.Content);
		entry.Text = "edited";
		Assert.Equal("edited", entry.Text);
		Assert.Equal("edited", model.GetType().GetProperty("Written")!.GetValue(model));
		Assert.False(Assert.IsType<System.Threading.CancellationToken>(model.GetType().GetProperty("SetterToken")!.GetValue(model)).CanBeCanceled);
	}

	[Fact]
	public void CancellationAwareBindBackContextuallyTypesConditionalGetter()
	{
		var (page, output, model) = Compile("{= Active ? Name : Count, BindBack=SaveObject}");
		Assert.Contains("asyncSetter:", output, StringComparison.Ordinal);
		var entry = Assert.IsType<Entry>(page.Content);
		Assert.Equal("ready", entry.Text);
		entry.Text = "edited";
		Assert.Equal("edited", model.GetType().GetProperty("Written")!.GetValue(model));
	}

	[Theory]
	[InlineData("{Binding ., BindBack=SaveSelf, Mode=TwoWay}")]
	[InlineData("{Binding BindBack=SaveSelf, Mode=TwoWay}")]
	public void CancellationAwareBindBackSupportsSelfBinding(string expression)
	{
		var code = ModelCode.Replace("public void Save(string value)", """
			public VM? SelfWritten { get; private set; }
			public Task SaveSelf(VM value, CancellationToken ct)
			{
				SelfWritten = value;
				SetterToken = ct;
				return Task.CompletedTask;
			}
			public void Save(string value)
			""", StringComparison.Ordinal);
		var (page, _, model) = Compile(expression, raw: true, modelCode: code);
		var view = page.Content!;
		var value = view.GetType().GetProperty("Value")!;
		Assert.Same(model, value.GetValue(view));
		var edited = Activator.CreateInstance(model.GetType())!;
		value.SetValue(view, edited);
		Assert.Same(edited, model.GetType().GetProperty("SelfWritten")!.GetValue(model));
		Assert.True(Assert.IsType<System.Threading.CancellationToken>(model.GetType().GetProperty("SetterToken")!.GetValue(model)).CanBeCanceled);
	}

	[Theory]
	[InlineData("{= $'Name: {Name}', BindBack=SaveFormatted}")]
	[InlineData("{= $'Name: {await Value}', BindBack=SaveFormatted}")]
	[InlineData("{Binding Path=$'Name: {await Value}', BindBack=SaveFormatted}")]
	[InlineData("{Binding Path=$&quot;Name: {await Value}&quot;, BindBack=SaveFormatted}")]
	public void CancellationAwareBindBackPreservesContextualInterpolation(string expression)
	{
		var (page, output, _) = Compile(expression, raw: true);
		Assert.Contains("TypedBinding<global::Test.VM, global::System.FormattableString>", output, StringComparison.Ordinal);
		var value = page.Content!.GetType().GetProperty("Value")!.GetValue(page.Content);
		Assert.Equal("Name: {0}", Assert.IsAssignableFrom<FormattableString>(value).Format);
	}

	[MetadataUpdateTheory]
	[InlineData("{= $'Name: {await Value}', BindBack=SaveFormatted}")]
	[InlineData("{Binding Path=$&quot;Name: {await Value}&quot;, BindBack=SaveFormatted}")]
	public void HotReloadPreservesAsyncBindBackContextualInterpolation(string expression)
	{
		using var harness = new XamlHotReloadTestHarness(nameof(HotReloadPreservesAsyncBindBackContextualInterpolation), "Test.TestPage", ModelCode);
		var generation = harness.Generate(PageXaml("literal", raw: true), PageXaml(expression, raw: true));
		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			page.BindingContext = Activator.CreateInstance(page.GetType().Assembly.GetType("Test.VM")!);
			live.ApplyUpdate<ContentPage>(1);
			var value = page.Content!.GetType().GetProperty("Value")!.GetValue(page.Content);
			Assert.Equal("Name: {0}", Assert.IsAssignableFrom<FormattableString>(value).Format);
		});
	}

	[MetadataUpdateTheory]
	[InlineData("{Binding Path=await NameTask}")]
	[InlineData("{= await NameTask}")]
	public void ExplicitAwaitSupportsSiblingGeneratedPropertiesInInitializationAndHotReload(string expression)
	{
		var code = ModelCode.Replace("class VM :", "partial class VM :", StringComparison.Ordinal)
			.Replace("public Task<string> Value", "[CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] Task<string> _nameTask = Task.FromResult(\"initial\");\n\tpublic Task<string> Value", StringComparison.Ordinal);
		const string attribute = """
			namespace CommunityToolkit.Mvvm.ComponentModel;
			public sealed class ObservablePropertyAttribute : System.Attribute { }
			""";
		const string sibling = """
				namespace Test;
				public partial class VM
				{
					public System.Threading.Tasks.Task<string> NameTask => _nameTask;
					public void ChangeNameTask()
					{
						_nameTask = System.Threading.Tasks.Task.FromResult("updated");
						PropertyChanged?.Invoke(this, new(nameof(NameTask)));
					}
				}
				""";
		var (initialized, _, _) = Compile(expression, modelCode: code, attribute: attribute, sibling: sibling);
		Assert.Equal("initial", Assert.IsType<Entry>(initialized.Content).Text);

		using var harness = new XamlHotReloadTestHarness(nameof(ExplicitAwaitSupportsSiblingGeneratedPropertiesInInitializationAndHotReload), "Test.TestPage", code, attribute)
		{
			SiblingGeneratedSource = sibling,
		};
		var generation = harness.Generate(PageXaml("literal"), PageXaml(expression));
		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var model = Activator.CreateInstance(page.GetType().Assembly.GetType("Test.VM")!)!;
			page.BindingContext = model;
			Assert.Equal("literal", Assert.IsType<Entry>(page.Content).Text);
			live.ApplyUpdate<ContentPage>(1);
			Assert.Equal("initial", Assert.IsType<Entry>(page.Content).Text);
			model.GetType().GetMethod("ChangeNameTask")!.Invoke(model, null);
			Assert.Equal("updated", Assert.IsType<Entry>(page.Content).Text);
		});
	}

	[MetadataUpdateTheory]
	[InlineData("{Binding Path=await Child?.NameTask, FallbackValue=pending}", "pending", "restored")]
	[InlineData("{= await Child?.NameTask}", null, "restored")]
	[InlineData("{Binding Path=(await Value) + (Child?.GeneratedCount ?? 42)}", "ready42", "ready7")]
	[InlineData("{= (await Value) + (Child?.GeneratedCount ?? 42)}", "ready42", "ready7")]
	[InlineData("{Binding Path=await Child?.GeneratedUser.NameTask, FallbackValue=pending}", "pending", "restored")]
	[InlineData("{= await Child?.GeneratedUser.NameTask}", null, "restored")]
	[InlineData("{= (await Value) + (Child?.GeneratedUser.Count ?? 42)}", "ready42", "ready7")]
	[InlineData("{= await Child?.GeneratedUsers[0].NameTask}", null, "restored")]
	[InlineData("{= await Child?.GeneratedFactory().NameTask}", null, "restored")]
	public void ExplicitAwaitSupportsConditionalSiblingGeneratedProperties(string expression, string? initial, string restored)
	{
		var code = ModelCode.Replace("public class User :", """
			public sealed class NestedUser
			{
				public Task<string> NameTask => Task.FromResult("restored");
				public int Count => 7;
			}
			public partial class User :
			""", StringComparison.Ordinal)
			.Replace("public Task<string> NameTask { get; init; }", """
				[CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] Task<string> _nameTask = Task.FromResult("restored");
				[CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] int _generatedCount = 7;
				[CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] NestedUser _generatedUser = new();
				[CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] NestedUser[] _generatedUsers = [new()];
				[CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] Func<NestedUser> _generatedFactory = static () => new();
				public Task<string> ExistingNameTask { get; init; }
				""", StringComparison.Ordinal)
			.Replace("new User { NameTask =", "new User { ExistingNameTask =", StringComparison.Ordinal);
		const string attribute = """
			namespace CommunityToolkit.Mvvm.ComponentModel;
			public sealed class ObservablePropertyAttribute : System.Attribute { }
			""";
		const string sibling = """
			namespace Test;
			public partial class User
			{
				public System.Threading.Tasks.Task<string> NameTask => _nameTask;
				public int GeneratedCount => _generatedCount;
				public NestedUser GeneratedUser => _generatedUser;
				public NestedUser[] GeneratedUsers => _generatedUsers;
				public System.Func<NestedUser> GeneratedFactory => _generatedFactory;
			}
			""";
		var (initialized, _, model) = Compile(expression, modelCode: code, attribute: attribute, sibling: sibling);
		Assert.Equal(initial, Assert.IsType<Entry>(initialized.Content).Text);
		model.GetType().GetMethod("RestoreChild")!.Invoke(model, [false]);
		Assert.Equal(restored, Assert.IsType<Entry>(initialized.Content).Text);

		using var harness = new XamlHotReloadTestHarness(nameof(ExplicitAwaitSupportsConditionalSiblingGeneratedProperties), "Test.TestPage", code, attribute)
		{
			SiblingGeneratedSource = sibling,
		};
		var generation = harness.Generate(PageXaml("literal"), PageXaml(expression));
		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var liveModel = Activator.CreateInstance(page.GetType().Assembly.GetType("Test.VM")!)!;
			page.BindingContext = liveModel;
			live.ApplyUpdate<ContentPage>(1);
			Assert.Equal(initial, Assert.IsType<Entry>(page.Content).Text);
			liveModel.GetType().GetMethod("RestoreChild")!.Invoke(liveModel, [false]);
			Assert.Equal(restored, Assert.IsType<Entry>(page.Content).Text);
		});
	}

	[MetadataUpdateFact]
	public void RawConditionalSiblingGeneratedValueTaskPreservesNull()
	{
		const string expression = "{= (Child?.Deferred)}";
		const string attribute = """
			namespace CommunityToolkit.Mvvm.ComponentModel;
			public sealed class ObservablePropertyAttribute : System.Attribute { }
			""";
		const string sibling = """
			namespace Test;
			public partial class User
			{
				public System.Threading.Tasks.ValueTask<string> Deferred => _deferred;
			}
			""";
		var code = ModelCode.Replace("public class User :", "public partial class User :", StringComparison.Ordinal)
			.Replace("public Task<string> NameTask", """
				[CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] ValueTask<string> _deferred = new("restored");
				public Task<string> NameTask
				""", StringComparison.Ordinal)
			.Replace("typeof(object), typeof(ValueView));", "typeof(object), typeof(ValueView), \"fallback\");", StringComparison.Ordinal);
		var (initialized, _, model) = Compile(expression, raw: true, modelCode: code, attribute: attribute, sibling: sibling);
		AssertValue(initialized, model);

		using var harness = new XamlHotReloadTestHarness(nameof(RawConditionalSiblingGeneratedValueTaskPreservesNull), "Test.TestPage", code, attribute)
		{
			SiblingGeneratedSource = sibling,
		};
		var generation = harness.Generate(PageXaml("literal", raw: true), PageXaml(expression, raw: true));
		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var liveModel = Activator.CreateInstance(page.GetType().Assembly.GetType("Test.VM")!)!;
			page.BindingContext = liveModel;
			live.ApplyUpdate<ContentPage>(1);
			AssertValue(page, liveModel);
		});

		static void AssertValue(ContentPage page, object model)
		{
			var view = page.Content!;
			var property = (BindableProperty)view.GetType().GetField("ValueProperty")!.GetValue(null)!;
			Assert.Null(view.GetValue(property));
			model.GetType().GetMethod("RestoreChild")!.Invoke(model, [false]);
			Assert.Equal("restored", Assert.IsType<ValueTask<string>>(view.GetValue(property)).Result);
		}
	}

	[Theory]
	[InlineData("{Binding Path=await Child.NameTask, FallbackValue=pending}", "pending", "RestoreChild")]
	[InlineData("{= await Child.NameTask}", null, "RestoreChild")]
	[InlineData("{Binding Path=await IndexedValues[0], FallbackValue=pending}", "pending", "RestoreIndex")]
	[InlineData("{= await IndexedValues[0]}", null, "RestoreIndex")]
	[InlineData("{Binding Path=await IndexedValues[0].ConfigureAwait(false), FallbackValue=pending}", "pending", "RestoreIndex")]
	[InlineData("{= await IndexedValues[0].ConfigureAwait(false)}", null, "RestoreIndex")]
	[InlineData("{= await IndexedValues?[0]}", null, "RestoreIndex")]
	[InlineData("{Binding Path=await IndexedUsers[0].NameTask, FallbackValue=pending}", "pending", "RestoreIndexedUser")]
	[InlineData("{= await IndexedUsers[0].NameTask}", null, "RestoreIndexedUser")]
	[InlineData("{Binding Path=(await AwaitedUsers)[0].Name, FallbackValue=pending}", "pending", "RestoreAwaitedUser")]
	[InlineData("{= (await AwaitedUsers)[0].Name}", null, "RestoreAwaitedUser")]
	[InlineData("{= (await AwaitedTypes)[0].GetMethods().Length > 0 ? &quot;restored&quot; : &quot;empty&quot;}", null, "RestoreAwaitedType")]
	public void GeneratedMissingPathKeepsFallbackWithoutMaskingProducerFault(string expression, string? fallback, string restoreMethod)
	{
		var failures = new System.Collections.Generic.List<string>();
		void OnFailure(object? _, Microsoft.Maui.Controls.Xaml.Diagnostics.BindingBaseErrorEventArgs args)
		{
			if (args.Binding.GetType().GenericTypeArguments.FirstOrDefault()?.FullName == "Test.VM")
				failures.Add(args.Message);
		}
		const string key = "Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics";
		AppContext.TryGetSwitch(key, out var previous);
		AppContext.SetSwitch(key, true);
		Microsoft.Maui.Controls.Xaml.Diagnostics.BindingDiagnostics.BindingFailed += OnFailure;
		try
		{
			var (page, _, model) = Compile(expression);
			Assert.Equal(fallback, Assert.IsType<Entry>(page.Content).Text);
			Assert.Empty(failures);
			var restore = model.GetType().GetMethod(restoreMethod)!;
			restore.Invoke(model, [true]);
			Assert.Equal(fallback, Assert.IsType<Entry>(page.Content).Text);
			Assert.Contains("producer fault", Assert.Single(failures), StringComparison.Ordinal);
			restore.Invoke(model, [false]);
			Assert.Equal("restored", Assert.IsType<Entry>(page.Content).Text);
		}
		finally
		{
			Microsoft.Maui.Controls.Xaml.Diagnostics.BindingDiagnostics.BindingFailed -= OnFailure;
			AppContext.SetSwitch(key, previous);
		}
	}

	[Theory]
	[InlineData("{= await Name}")]
	[InlineData("{Binding Path=await Name}")]
	public void InvalidExplicitAsyncExpressionsReportDiagnostic(string expression)
	{
		var (result, _) = RunGenerator(PageXaml(expression), ModelCode);
		Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error);
	}

	[MetadataUpdateTheory]
	[InlineData("{Binding Path=await IndexedValues[0], FallbackValue=pending}", "pending")]
	[InlineData("{= await IndexedValues[0]}", null)]
	[InlineData("{Binding Path=(await AwaitedUsers)[0].Name, FallbackValue=pending}", "pending", "RestoreAwaitedUser")]
	[InlineData("{= (await AwaitedUsers)[0].Name}", null, "RestoreAwaitedUser")]
	public void HotReloadRecoversMissingAsyncIndex(string expression, string? fallback, string restoreMethod = "RestoreIndex")
	{
		using var harness = new XamlHotReloadTestHarness(nameof(HotReloadRecoversMissingAsyncIndex), "Test.TestPage", ModelCode);
		var generation = harness.Generate(PageXaml("literal"), PageXaml(expression));
		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var model = Activator.CreateInstance(page.GetType().Assembly.GetType("Test.VM")!)!;
			page.BindingContext = model;
			live.ApplyUpdate<ContentPage>(1);
			Assert.Equal(fallback, Assert.IsType<Entry>(page.Content).Text);
			model.GetType().GetMethod(restoreMethod)!.Invoke(model, [false]);
			Assert.Equal("restored", Assert.IsType<Entry>(page.Content).Text);
		});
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
