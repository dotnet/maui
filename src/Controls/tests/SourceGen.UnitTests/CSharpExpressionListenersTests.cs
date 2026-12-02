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
// The runtime test replaces the process-wide dispatcher.
[Collection("XamlHotReloadTests")]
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
		public Item? Child { get; set; }
		public event PropertyChangedEventHandler? PropertyChanged;
	}

	public struct ItemWrapper
	{
		public Item Value { get; set; }
	}

	public class ViewModel : INotifyPropertyChanged
	{
		public Item? First { get; set; }
		public Item Second { get; set; } = new Item();
		public System.DateTime? Date { get; set; }
		public ItemWrapper? Wrapper { get; set; }
		public int Count { get; set; }
		public string Name { get; set; } = "";
		public dynamic? Dynamic { get; set; }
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
	public void NullablePathUsesTheChildMemberForGetterSetterAndListener()
	{
		const string xaml = """
			<ContentPage
				xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				xmlns:test="clr-namespace:Test"
				x:Class="Test.TestPage"
				x:DataType="test:ViewModel">
				<Entry Text="{= First?.Name}" />
			</ContentPage>
			""";

		var (result, output) = RunGenerator(xaml, CodeBehind);
		Assert.Empty(result.Diagnostics);
		Assert.NotNull(output);
		Assert.Contains("__source.First?.Name", output, StringComparison.Ordinal);
		Assert.Contains("__source.First?.Name = __value", output, StringComparison.Ordinal);
		Assert.Contains("__listeners.Listen(__source, \"First\");", output, StringComparison.Ordinal);
		Assert.Contains("__listeners.Listen(__part1, \"Name\");", output, StringComparison.Ordinal);
		Assert.DoesNotContain("__listeners.Listen(__source, \"Name\");", output, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("First?.Child?.Name")]
	[InlineData("First?.Child.Name")]
	[InlineData("First.Child?.Name")]
	[InlineData("(First?.Child).Name")]
	public void NullableChainsObserveEachObjectWithoutConfusingMemberNames(string path)
	{
		AssertSubscriber($"{{= {path} ?? Second.Name}}", 5,
			"__listeners.Listen(__source, \"First\");",
			"object? __part1;",
			"try { __part1 = __source.First; } catch (global::System.Exception) { __part1 = null; }",
			"__listeners.Listen(__part1, \"Child\");",
			"object? __part2;",
			"try { __part2 = __source.First?.Child; } catch (global::System.Exception) { __part2 = null; }",
			"__listeners.Listen(__part2, \"Name\");",
			"__listeners.Listen(__source, \"Second\");",
			"object? __part3;",
			"try { __part3 = __source.Second; } catch (global::System.Exception) { __part3 = null; }",
			"__listeners.Listen(__part3, \"Name\");");
	}

	[Fact]
	public void NullableAndOrdinaryChainsPreserveListenerOrder()
	{
		AssertSubscriber("{= First.Name + Second?.Name}", 4,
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
	public void GroupedAndUngroupedReferencePathsShareListeners()
	{
		AssertSubscriber("{= First?.Child.Name + (First?.Child).Name}", 4,
			"__listeners.Listen(__source, \"First\");",
			"object? __part1;",
			"try { __part1 = __source.First; } catch (global::System.Exception) { __part1 = null; }",
			"__listeners.Listen(__part1, \"Child\");",
			"object? __part2;",
			"try { __part2 = __source.First?.Child; } catch (global::System.Exception) { __part2 = null; }",
			"__listeners.Listen(__part2, \"Name\");");
	}

	[Theory]
	[InlineData("Timestamp?.Date.Year", "__source.Timestamp?.Date")]
	[InlineData("(Timestamp?.Date).Value.Year", "(__source.Timestamp?.Date)")]
	[InlineData("((Timestamp?.Date)).HasValue.ToString()", "(__source.Timestamp?.Date).HasValue")]
	public void NullableValuePathCompilesAndObservesTheSourceProperty(string path, string owner)
	{
		var xaml = $$"""
			<ContentPage
				xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				xmlns:test="clr-namespace:Test"
				x:Class="Test.TestPage"
				x:DataType="test:ViewModel">
				<Label Text="{= {{path}}}" />
			</ContentPage>
			""";
		const string code = """
			using System;
			using Microsoft.Maui.Controls;
			namespace Test;
			public sealed class ViewModel : BindableObject
			{
				public DateTime? Timestamp { get; set; }
			}
			public partial class TestPage : ContentPage { }
			""";

		var compilation = SourceGeneratorDriver.CreateMauiCompilation()
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml));
		Assert.Empty(result.Diagnostics);
		var output = Assert.Single(result.GeneratedTrees, tree => tree.FilePath.EndsWith("Test.xaml.xsg.cs", StringComparison.Ordinal)).ToString();
		Assert.Contains("__listeners.Listen(__source, \"Timestamp\");", output, StringComparison.Ordinal);
		Assert.Contains($"try {{ _ = {owner}; }} catch (global::System.Exception) {{ }}", output, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Memory?.Span.Length", "Memory", "Memory?.Span", false)]
	[InlineData("Holder.Buffer.Span.Length", "Holder", "Holder?.Buffer.Span", false)]
	[InlineData("Buffer.Span.Length", "Buffer", "Buffer.Span", true)]
	public void RefLikeIntermediateCompilesAndObservesTheSourceProperty(string path, string property, string owner, bool expectOwnerRead)
	{
		var xaml = $$"""
			<ContentPage
				xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				xmlns:test="clr-namespace:Test"
				x:Class="Test.TestPage"
				x:DataType="test:ViewModel">
				<Label Text="{= {{path}}}" />
			</ContentPage>
			""";
		const string code = """
			using System;
			using Microsoft.Maui.Controls;
			namespace Test;
			public sealed class BufferHolder : BindableObject
			{
				public ReadOnlyMemory<char> Buffer { get; set; }
			}
			public sealed class ViewModel : BindableObject
			{
				public ReadOnlyMemory<char>? Memory { get; set; }
				public BufferHolder Holder { get; } = new();
				public ReadOnlyMemory<char> Buffer { get; set; }
			}
			public partial class TestPage : ContentPage { }
			""";

		var compilation = SourceGeneratorDriver.CreateMauiCompilation()
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml));
		Assert.Empty(result.Diagnostics);
		var output = Assert.Single(result.GeneratedTrees, tree => tree.FilePath.EndsWith("Test.xaml.xsg.cs", StringComparison.Ordinal)).ToString();
		Assert.Contains($"__source.{path}", output, StringComparison.Ordinal);
		Assert.Contains($"__listeners.Listen(__source, \"{property}\");", output, StringComparison.Ordinal);
		var ownerRead = $"_ = __source.{owner};";
		if (expectOwnerRead)
			Assert.Contains(ownerRead, output, StringComparison.Ordinal);
		else
			Assert.DoesNotContain(ownerRead, output, StringComparison.Ordinal);
	}

	[Fact]
	public void NullableValuePathObservesMembersOfTheUnderlyingStruct()
	{
		AssertSubscriber("{= Wrapper?.Value.Name}", 3,
			"__listeners.Listen(__source, \"Wrapper\");",
			"object? __part1;",
			"try { __part1 = __source.Wrapper; } catch (global::System.Exception) { __part1 = null; }",
			"__listeners.Listen(__part1, \"Value\");",
			"object? __part2;",
			"try { __part2 = __source.Wrapper?.Value; } catch (global::System.Exception) { __part2 = null; }",
			"__listeners.Listen(__part2, \"Name\");");
	}

	[Fact]
	public void NullableValuePathPreservesOrdinaryHasValueAccess()
	{
		AssertSubscriber("{= Date.HasValue.ToString()}", 3,
			"__listeners.Listen(__source, \"Date\");",
			"try { _ = __source.Date; } catch (global::System.Exception) { }",
			"try { _ = __source.Date.HasValue; } catch (global::System.Exception) { }");
	}

	[Fact]
	public void NullablePathUpdatesAndWritesAtRuntime()
	{
		using var dispatcher = new SynchronousDispatcher();
		const string xaml = """
			<ContentPage
				xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				xmlns:test="clr-namespace:Test"
				x:Class="Test.TestPage"
				x:DataType="test:NullablePathViewModel">
				<Entry Text="{= First?.Name}" />
			</ContentPage>
			""";
		const string code = """
			#nullable enable
			using Microsoft.Maui.Controls;
			namespace Test;
			public sealed class NullablePathViewModel : BindableObject
			{
				NullablePathItem? _first;
				public NullablePathItem? First
				{
					get => _first;
					set { _first = value; OnPropertyChanged(); }
				}
				public string Name { get; set; } = "";
			}
			public sealed class NullablePathItem : BindableObject
			{
				string _name = "";
				public string Name
				{
					get => _name;
					set { _name = value; OnPropertyChanged(); }
				}
			}
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
			}
			""";

		var compilation = SourceGeneratorDriver.CreateMauiCompilation($"NullablePath_{Guid.NewGuid():N}")
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml));
		Assert.Empty(result.Diagnostics);
		using var stream = new MemoryStream();
		var emitted = compilation.AddSyntaxTrees(result.GeneratedTrees).Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
		var pageType = Assembly.Load(stream.ToArray()).GetType("Test.TestPage", throwOnError: true)!;
		var page = Assert.IsAssignableFrom<ContentPage>(Activator.CreateInstance(pageType));
		var entry = Assert.IsType<Entry>(page.Content);
		var viewModelType = pageType.Assembly.GetType("Test.NullablePathViewModel", throwOnError: true)!;
		var itemType = pageType.Assembly.GetType("Test.NullablePathItem", throwOnError: true)!;
		var firstProperty = viewModelType.GetProperty("First")!;
		var nameProperty = itemType.GetProperty("Name")!;
		var viewModel = Activator.CreateInstance(viewModelType)!;
		page.BindingContext = viewModel;

		var first = Activator.CreateInstance(itemType)!;
		nameProperty.SetValue(first, "first");
		firstProperty.SetValue(viewModel, first);
		Assert.Equal("first", entry.Text);
		nameProperty.SetValue(first, "updated");
		Assert.Equal("updated", entry.Text);

		var replacement = Activator.CreateInstance(itemType)!;
		nameProperty.SetValue(replacement, "replacement");
		firstProperty.SetValue(viewModel, replacement);
		Assert.Equal("replacement", entry.Text);
		nameProperty.SetValue(first, "ignored");
		Assert.Equal("replacement", entry.Text);
		entry.Text = "edited";
		Assert.Equal("edited", nameProperty.GetValue(replacement));

		firstProperty.SetValue(viewModel, null);
		firstProperty.SetValue(viewModel, first);
		Assert.Equal("ignored", entry.Text);
	}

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

	sealed class SynchronousDispatcher : IDispatcher, IDispatcherProvider, IDisposable
	{
		readonly IDispatcherProvider _previous = DispatcherProvider.Current;

		public SynchronousDispatcher() => DispatcherProvider.SetCurrent(this);
		public void Dispose() => DispatcherProvider.SetCurrent(_previous);
		public IDispatcher GetForCurrentThread() => this;
		public bool IsDispatchRequired => false;
		public bool Dispatch(Action action) { action(); return true; }
		public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);
		public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
	}
}
