using System;
using System.Linq;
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
