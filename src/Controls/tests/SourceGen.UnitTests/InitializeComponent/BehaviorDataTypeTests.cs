using System;
using System.Linq;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

// Behaviors do not inherit the attached element's BindingContext, so bindings inside
// them must not inherit the enclosing x:DataType either.
public class BehaviorDataTypeTests : SourceGenXamlInitializeComponentTestBase
{
	const string Code =
"""
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

namespace Test;

[XamlProcessing(XamlInflator.SourceGen)]
public sealed partial class TestPage : ContentPage
{
	public TestPage() => InitializeComponent();
}

public sealed class PageViewModel
{
	public string Title { get; set; } = "Page";
}

public sealed class BehaviorViewModel
{
	public string Command { get; set; } = "Run";
}

public sealed class CommandBehavior : Behavior<View>
{
	public static readonly BindableProperty CommandProperty =
		BindableProperty.Create(nameof(Command), typeof(object), typeof(CommandBehavior));

	public object Command
	{
		get => GetValue(CommandProperty);
		set => SetValue(CommandProperty, value);
	}
}
""";

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public void BindingInBehaviorDoesNotInheritEnclosingXDataType(int behaviorCount)
	{
		var behaviors = string.Concat(Enumerable.Repeat("<local:CommandBehavior Command=\"{Binding Command}\" />", behaviorCount));
		var xaml =
$$"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:PageViewModel">
	<Label Text="{Binding Title}">
		<Label.Behaviors>
			{{behaviors}}
		</Label.Behaviors>
	</Label>
</ContentPage>
""";

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2045");
		Assert.Empty(result.Diagnostics);
		Assert.NotNull(generated);
		Assert.Contains("BindingSlim<global::Test.PageViewModel, string>", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("<global::Test.PageViewModel, object>", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void BindingInBehaviorDoesNotUseEnclosingXDataTypeWhenThePathExistsThere()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:PageViewModel">
	<Label>
		<Label.Behaviors>
			<local:CommandBehavior Command="{Binding Title}" />
		</Label.Behaviors>
	</Label>
</ContentPage>
""";

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.Empty(result.Diagnostics);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("BindingSlim", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void BehaviorWithOwnXDataTypeCompilesTyped()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:PageViewModel">
	<Label>
		<Label.Behaviors>
			<local:CommandBehavior x:DataType="local:BehaviorViewModel" Command="{Binding Command}" />
		</Label.Behaviors>
	</Label>
</ContentPage>
""";

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.Empty(result.Diagnostics);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Test.BehaviorViewModel, string>", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void BehaviorWithStaticResourceBindingContextCompilesTyped()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:PageViewModel">
	<ContentPage.Resources>
		<local:BehaviorViewModel x:Key="BehaviorModel" />
	</ContentPage.Resources>
	<Label>
		<Label.Behaviors>
			<local:CommandBehavior BindingContext="{StaticResource BehaviorModel}" Command="{Binding Command}" />
		</Label.Behaviors>
	</Label>
</ContentPage>
""";

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.Empty(result.Diagnostics);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Test.BehaviorViewModel, string>", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ReferenceBindingInBehaviorStaysTyped()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:PageViewModel">
	<Label x:Name="titleLabel">
		<Label.Behaviors>
			<local:CommandBehavior Command="{Binding Text, Source={x:Reference titleLabel}}" />
		</Label.Behaviors>
	</Label>
</ContentPage>
""";

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.Empty(result.Diagnostics);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Microsoft.Maui.Controls.Label, string>", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void RelativeSourceSelfBindingInBehaviorStaysTyped()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="local:PageViewModel">
	<Label>
		<Label.Behaviors>
			<local:CommandBehavior Command="{Binding Command, Source={RelativeSource Self}}" />
		</Label.Behaviors>
	</Label>
</ContentPage>
""";

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.Empty(result.Diagnostics);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Test.CommandBehavior, object>", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ExplicitNullXDataTypeStillForcesStringBindingsInBehaviors()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage"
             x:DataType="{x:Null}">
	<ContentPage.Resources>
		<local:BehaviorViewModel x:Key="BehaviorModel" />
	</ContentPage.Resources>
	<Label>
		<Label.Behaviors>
			<local:CommandBehavior BindingContext="{StaticResource BehaviorModel}" Command="{Binding Command}" />
		</Label.Behaviors>
	</Label>
</ContentPage>
""";

		var (result, generated) = RunGenerator(xaml, Code);

		Assert.Empty(result.Diagnostics);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("BindingSlim", generated, StringComparison.Ordinal);
	}
}
