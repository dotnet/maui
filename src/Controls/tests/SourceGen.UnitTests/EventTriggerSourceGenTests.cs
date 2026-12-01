using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.SourceGen;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen.SourceGeneratorDriver;

namespace Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;

public class EventTriggerSourceGenTests
{
	record AdditionalXamlFile(string Path, string Content, string? RelativePath = null, string TrimmableStyles = "true")
		: AdditionalFile(
			Text: SourceGeneratorDriver.ToAdditionalText(Path, Content),
			Kind: "Xaml",
			RelativePath: RelativePath ?? Path,
			TargetPath: null,
			ManifestResourceName: null,
			TargetFramework: null,
			NoWarn: null,
			TrimmableStyles: TrimmableStyles);

	[Theory]
	[InlineData("true")]
	[InlineData("false")]
	public void GeneratesExactDelegateSubscriptionsForAllKnownTargets(string trimmableStyles)
	{
		var targetCode =
"""
#nullable enable
namespace Test;

public delegate bool ComplexEventHandler(int number, ref readonly long token, ref string text, out int result,
	scoped ref int value, scoped global::System.Span<int> buffer, scoped in int offset, scoped ref readonly int length);

public class EventTarget : global::Microsoft.Maui.Controls.View
{
	public event ComplexEventHandler? Complex;
	public static event global::System.EventHandler? StaticChanged;
}

public class DerivedEventTarget : global::Microsoft.Maui.Controls.View
{
	public event global::System.EventHandler? Changed;
}

public class ShadowingEventTarget : DerivedEventTarget
{
	public new event global::System.Action? Changed;
}

public class PropertyShadowingEventTarget : DerivedEventTarget
{
	public new int Changed { get; set; }
}

public class GenericEventTarget<T> : global::Microsoft.Maui.Controls.View
{
	public event global::System.Action<T, T, T>? Triplet;
}

public sealed class TestAction : global::Microsoft.Maui.Controls.TriggerAction<global::Microsoft.Maui.Controls.BindableObject>
{
	protected override void Invoke(global::Microsoft.Maui.Controls.BindableObject sender)
	{
	}
}

public sealed partial class TestPage : global::Microsoft.Maui.Controls.ContentPage
{
}
""";

		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:local="clr-namespace:Test"
	x:Class="Test.TestPage">
	<ContentPage.Resources>
		<Style TargetType="local:EventTarget">
			<Style.Triggers>
				<EventTrigger Event="Complex">
					<local:TestAction />
				</EventTrigger>
			</Style.Triggers>
		</Style>
		<Style TargetType="{x:Type local:GenericEventTarget(x:String)}">
			<Style.Triggers>
				<EventTrigger Event="Triplet">
					<local:TestAction />
				</EventTrigger>
			</Style.Triggers>
		</Style>
	</ContentPage.Resources>
	<ContentPage.Triggers>
		<EventTrigger Event="Appearing">
			<local:TestAction />
		</EventTrigger>
	</ContentPage.Triggers>
	<VerticalStackLayout>
		<local:EventTarget>
			<local:EventTarget.Triggers>
				<EventTrigger Event="StaticChanged">
					<local:TestAction />
				</EventTrigger>
			</local:EventTarget.Triggers>
		</local:EventTarget>
		<local:ShadowingEventTarget>
			<local:ShadowingEventTarget.Triggers>
				<EventTrigger Event="Changed">
					<local:TestAction />
				</EventTrigger>
			</local:ShadowingEventTarget.Triggers>
		</local:ShadowingEventTarget>
		<local:PropertyShadowingEventTarget>
			<local:PropertyShadowingEventTarget.Triggers>
				<EventTrigger Event="Changed">
					<local:TestAction />
				</EventTrigger>
			</local:PropertyShadowingEventTarget.Triggers>
		</local:PropertyShadowingEventTarget>
	</VerticalStackLayout>
</ContentPage>
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(targetCode, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml, TrimmableStyles: trimmableStyles));

		Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "MAUIX2026");
		var generatedCode = GetGeneratedCode(result);
		Assert.Contains("EventTrigger.Create<global::Test.EventTarget, global::Test.ComplexEventHandler>", generatedCode, StringComparison.Ordinal);
		Assert.Contains("ref readonly long __eventArg1", generatedCode, StringComparison.Ordinal);
		Assert.Contains("ref string __eventArg2", generatedCode, StringComparison.Ordinal);
		Assert.Contains(", out int __eventArg3", generatedCode, StringComparison.Ordinal);
		Assert.Contains("scoped ref int __eventArg4", generatedCode, StringComparison.Ordinal);
		Assert.Contains("scoped global::System.Span<int> __eventArg5", generatedCode, StringComparison.Ordinal);
		Assert.Contains("scoped in int __eventArg6", generatedCode, StringComparison.Ordinal);
		Assert.Contains("scoped ref readonly int __eventArg7", generatedCode, StringComparison.Ordinal);
		Assert.Contains("__eventArg3 = default!;", generatedCode, StringComparison.Ordinal);
		Assert.Contains("return default!;", generatedCode, StringComparison.Ordinal);
		Assert.Contains("EventTrigger.Create<global::Test.EventTarget, global::System.EventHandler>", generatedCode, StringComparison.Ordinal);
		Assert.Contains("global::Test.EventTarget.StaticChanged += handler", generatedCode, StringComparison.Ordinal);
		Assert.Contains("global::Test.EventTarget.StaticChanged -= handler", generatedCode, StringComparison.Ordinal);
		Assert.Contains("true);", generatedCode, StringComparison.Ordinal);
		Assert.Contains("EventTrigger.Create<global::Test.GenericEventTarget<string>, global::System.Action<string, string, string>>", generatedCode, StringComparison.Ordinal);
		Assert.Contains("EventTrigger.Create<global::Test.TestPage, global::System.EventHandler>", generatedCode, StringComparison.Ordinal);
		Assert.Contains("EventTrigger.Create<global::Test.ShadowingEventTarget, global::System.Action>", generatedCode, StringComparison.Ordinal);
		Assert.Contains("((global::Test.DerivedEventTarget)target).Changed += handler", generatedCode, StringComparison.Ordinal);
		Assert.Contains("((global::Test.DerivedEventTarget)target).Changed -= handler", generatedCode, StringComparison.Ordinal);
		Assert.DoesNotContain("var eventTrigger = new global::Microsoft.Maui.Controls.EventTrigger();", generatedCode, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("<x:String x:Key=\"OtherResource\">value</x:String>")]
	public void StandaloneEventTriggerResourceDoesNotInferPageAsTarget(string otherResource)
	{
		var xaml = $$"""
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<ContentPage.Resources>
		<EventTrigger x:Key="ReusableTrigger" Event="BindingContextChanged" />
		{{otherResource}}
	</ContentPage.Resources>
</ContentPage>
""";
		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(), new AdditionalXamlFile("Test.xaml", xaml));
		Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Id == "MAUIX2026");
		var generatedCode = GetGeneratedCode(result);
		Assert.Contains("new global::Microsoft.Maui.Controls.EventTrigger()", generatedCode, StringComparison.Ordinal);
		Assert.DoesNotContain("EventTrigger.Create<", generatedCode, StringComparison.Ordinal);
	}

	[Fact]
	public void GeneratesEventTriggerForNullableGenericDelegateArguments()
	{
		var targetCode =
"""
#nullable enable
namespace Test;

public class EventTarget : global::Microsoft.Maui.Controls.View
{
	public event global::System.Action<global::System.Collections.Generic.List<string?>?>? Changed;
}
""";
		var xaml =
"""
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:local="clr-namespace:Test"
	x:Class="Test.TestPage">
	<local:EventTarget>
		<local:EventTarget.Triggers>
			<EventTrigger Event="Changed" />
		</local:EventTarget.Triggers>
	</local:EventTarget>
</ContentPage>
""";
		var compilation = (CSharpCompilation)CreateMauiCompilation()
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(targetCode, cancellationToken: TestContext.Current.CancellationToken));
		compilation = compilation.WithOptions(compilation.Options.WithSpecificDiagnosticOptions(
			ImmutableDictionary<string, ReportDiagnostic>.Empty.Add("CS8622", ReportDiagnostic.Error)));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml));

		Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "MAUIX2026");
		Assert.Contains(
			"EventTrigger.Create<global::Test.EventTarget, global::System.Action<global::System.Collections.Generic.List<string?>?>>",
			GetGeneratedCode(result), StringComparison.Ordinal);
	}

	[Fact]
	public void RuntimeStyleTargetFallsBackToMutableEventTrigger()
	{
		var targetCode =
"""
namespace Test;

public class EventTarget : global::Microsoft.Maui.Controls.View
{
	public event global::System.EventHandler StaticChanged;
}

public static class EventTypes
{
	public static readonly global::System.Type EventTarget = typeof(global::Test.EventTarget);
}

public sealed class TestAction : global::Microsoft.Maui.Controls.TriggerAction<global::Microsoft.Maui.Controls.BindableObject>
{
	protected override void Invoke(global::Microsoft.Maui.Controls.BindableObject sender)
	{
	}
}
""";

		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:local="clr-namespace:Test"
	x:Class="Test.TestPage">
	<ContentPage.Resources>
		<Style x:Key="RuntimeStyle" TargetType="{x:Static local:EventTypes.EventTarget}">
			<Style.Triggers>
				<EventTrigger Event="StaticChanged">
					<local:TestAction />
				</EventTrigger>
			</Style.Triggers>
		</Style>
	</ContentPage.Resources>
</ContentPage>
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(targetCode, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml));

		Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Id == "MAUIX2026");
		var generatedCode = GetGeneratedCode(result);
		Assert.Contains("var eventTrigger = new global::Microsoft.Maui.Controls.EventTrigger();", generatedCode, StringComparison.Ordinal);
		Assert.Contains("eventTrigger.Event = \"StaticChanged\";", generatedCode, StringComparison.Ordinal);
		Assert.DoesNotContain("EventTrigger.Create<global::Test.EventTarget", generatedCode, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("true", "")]
	[InlineData("false", "<EventTrigger Event=\"Pressed\" />")]
	public void BaseQualifiedTriggersPropertyUsesOwnerTarget(string trimmableStyles, string secondTrigger)
	{
		var xaml =
$$"""
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<Button>
		<VisualElement.Triggers>
			<EventTrigger Event="Clicked" />
			{{secondTrigger}}
		</VisualElement.Triggers>
	</Button>
</ContentPage>
""";
		var result = RunGenerator<XamlGenerator>(CreateMauiCompilation(), new AdditionalXamlFile("Test.xaml", xaml, TrimmableStyles: trimmableStyles));

		Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "MAUIX2026");
		var generatedCode = GetGeneratedCode(result);
		Assert.Contains("EventTrigger.Create<global::Microsoft.Maui.Controls.Button, global::System.EventHandler>", generatedCode, StringComparison.Ordinal);
		Assert.Contains("target.Clicked += handler", generatedCode, StringComparison.Ordinal);
		Assert.Contains("target.Clicked -= handler", generatedCode, StringComparison.Ordinal);
		Assert.DoesNotContain("new global::Microsoft.Maui.Controls.EventTrigger()", generatedCode, StringComparison.Ordinal);
	}

	[Fact]
	public void ExplicitInterfaceEventFallsBackToReflectionTrigger()
	{
		var targetCode =
"""
namespace Test;

public interface IChanged
{
	event global::System.EventHandler Changed;
}

public class ExplicitEventTarget : global::Microsoft.Maui.Controls.View, IChanged
{
	event global::System.EventHandler IChanged.Changed
	{
		add { }
		remove { }
	}
}
""";

		var xaml =
"""
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:local="clr-namespace:Test"
	x:Class="Test.TestPage">
	<local:ExplicitEventTarget>
		<local:ExplicitEventTarget.Triggers>
			<EventTrigger Event="Changed" />
		</local:ExplicitEventTarget.Triggers>
	</local:ExplicitEventTarget>
</ContentPage>
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(targetCode, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml));

		Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Id == "MAUIX2026");
		var generatedCode = GetGeneratedCode(result);
		Assert.DoesNotContain("EventTrigger.Create<global::Test.ExplicitEventTarget", generatedCode, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.EventTrigger()", generatedCode, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("void", "int*[]", true)]
	[InlineData("void", "int*[,][]", true)]
	[InlineData("void", "delegate*<void>[]", true)]
	[InlineData("void", "global::System.Collections.Generic.List<int*[]>", true)]
	[InlineData("int*[]", "int", false)]
	public void PointerArrayEventUsesReflectionOnlyForParameters(string returnType, string parameterType, bool expectsFallback)
	{
		var targetCode = $$"""
namespace Test;

public unsafe delegate {{returnType}} ChangedHandler({{parameterType}} values);

public class EventTarget : global::Microsoft.Maui.Controls.View
{
	public event ChangedHandler Changed;
}
""";

		var xaml =
"""
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:local="clr-namespace:Test"
	x:Class="Test.TestPage">
	<local:EventTarget>
		<local:EventTarget.Triggers>
			<EventTrigger Event="Changed" />
		</local:EventTarget.Triggers>
	</local:EventTarget>
</ContentPage>
""";

		var compilation = (CSharpCompilation)CreateMauiCompilation()
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(targetCode, cancellationToken: TestContext.Current.CancellationToken));
		compilation = compilation.WithOptions(compilation.Options.WithAllowUnsafe(true));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml));

		var generatedCode = GetGeneratedCode(result);
		if (expectsFallback)
		{
			Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Id == "MAUIX2026");
			Assert.Contains("new global::Microsoft.Maui.Controls.EventTrigger()", generatedCode, StringComparison.Ordinal);
			Assert.Contains("eventTrigger.Event = \"Changed\";", generatedCode, StringComparison.Ordinal);
			Assert.DoesNotContain("EventTrigger.Create<", generatedCode, StringComparison.Ordinal);
		}
		else
		{
			Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Id == "MAUIX2026");
			Assert.Contains("EventTrigger.Create<global::Test.EventTarget, global::Test.ChangedHandler>", generatedCode, StringComparison.Ordinal);
		}
	}

	static string GetGeneratedCode(GeneratorDriverRunResult result)
		=> result.GeneratedTrees
			.Single(tree => tree.FilePath.EndsWith(".xsg.cs", StringComparison.Ordinal))
			.GetText()
			.ToString();
}
