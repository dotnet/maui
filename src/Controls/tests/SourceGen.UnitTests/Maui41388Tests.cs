using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen.SourceGeneratorDriver;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

// https://github.com/dotnet/maui/issues/41388
public class Maui41388Tests : SourceGenXamlInitializeComponentTestBase
{
	const string CodeBehind =
"""
global using System;
using System.ComponentModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

[assembly: XmlnsDefinition("http://schemas.microsoft.com/dotnet/maui/global", "TestApp")]

namespace TestApp;

public enum Size { Small, Large }

public class Trip
{
	public bool IsCurrent { get; set; }
}

public class ViewModel : INotifyPropertyChanged
{
	public Size Size { get; set; }
	public Trip? Trip { get; set; }
	public event PropertyChangedEventHandler? PropertyChanged;
}

[XamlProcessing(XamlInflator.SourceGen)]
public partial class TestPage : ContentPage
{
	public TestPage() => InitializeComponent();
}
""";

	static string Page(string content) =>
$$"""
<?xml version="1.0" encoding="utf-8" ?>
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/maui/global"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:TestApp"
             x:Class="TestApp.TestPage"
             x:DataType="local:ViewModel">
    {{content}}
</ContentPage>
""";

	[Theory]
	[InlineData("{Size == Size.Large}", false)]
	[InlineData("{Size == Size.Large}", true)]
	[InlineData("{Size != Size.Large}", false)]
	[InlineData("{Size != Size.Large}", true)]
	[InlineData("{Trip?.IsCurrent != true}", false)]
	[InlineData("{Trip?.IsCurrent != true}", true)]
	[InlineData("{Size .Equals(Size.Large)}", false)]
	[InlineData("{Size .Equals(Size.Large)}", true)]
	[InlineData("{Size > Size.Small}", false)]
	[InlineData("{Size > Size.Small}", true)]
	[InlineData("{Size GT Size.Small}", false)]
	[InlineData("{Size GT Size.Small}", true)]
	public void IdentifierThatIsAlsoATypeNameIsParsedAsExpression(string expression, bool incrementalHotReload)
	{
		var (result, generated) = RunGenerator(Page($"<Label IsVisible=\"{expression}\" />"), CodeBehind, enableIncrementalHotReload: incrementalHotReload);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding", generated, StringComparison.Ordinal);
		if (expression.Contains("Size.", StringComparison.Ordinal))
		{
			// Size.Large must bind to the enum member, not to the instance property (C# "Color Color" rule)
			Assert.Contains("global::TestApp.Size.", generated, StringComparison.Ordinal);
			Assert.DoesNotContain("__source.Size.Large", generated, StringComparison.Ordinal);
			Assert.DoesNotContain("__source.Size.Small", generated, StringComparison.Ordinal);
		}
	}

	// "Size" and "Asset" both resolve to types; only "Asset" is a markup extension.
	[Theory]
	[InlineData("{Size == Size.Large}", true)]
	[InlineData("{Size .Equals(Size.Large)}", true)]
	[InlineData("{Size . Equals(Size.Large)}", true)]
	[InlineData("{Size > Size.Small}", true)]
	[InlineData("{Size GT Size.Small}", true)]
	[InlineData("{Size}", false)]
	[InlineData("{Size Large}", false)]
	[InlineData("{Size Value=Large}", false)]
	[InlineData("{Size -1}", false)]
	[InlineData("{Asset}", false)]
	[InlineData("{Asset /images/logo.png}", false)]
	[InlineData("{Asset Value=Large}", false)]
	[InlineData("{Asset -1}", false)]
	[InlineData("{Binding .}", false)]
	[InlineData("{Binding (Grid.Row)}", false)]
	[InlineData("{Binding [0]}", false)]
	[InlineData("{StaticResource Key}", false)]
	[InlineData("{StaticResource ??}", false)]
	[InlineData("{StaticResource >}", false)]
	public void LeadingIdentifierIsClassifiedAsMarkupOnlyWhenItIsAMarkupExtension(string markup, bool isExpression)
	{
		var result = CSharpExpressionHelpers.ClassifyExpression(markup, name => name is "Size" or "Asset", null, name => name == "Asset");

		Assert.Equal(isExpression, result.IsExpression);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void MarkupExtensionWithOperatorLikeArgumentIsNotAnExpression(bool incrementalHotReload)
	{
		var xaml = Page("""
			<VerticalStackLayout>
			    <VerticalStackLayout.Resources>
			        <x:String x:Key="??">unknown</x:String>
			    </VerticalStackLayout.Resources>
			    <Label Text="{StaticResource ??}" />
			    <Label Text="{Asset /images/logo.png}" />
			    <Label Text="{Binding_Custom /images/custom-logo.png}" />
			</VerticalStackLayout>
			""");
		var code = CodeBehind + """

			[ContentProperty(nameof(Path))]
			public class AssetExtension : IMarkupExtension<string>
			{
				public string? Path { get; set; }
				public string ProvideValue(IServiceProvider serviceProvider) => Path ?? string.Empty;
				object IMarkupExtension.ProvideValue(IServiceProvider serviceProvider) => ProvideValue(serviceProvider);
			}

			public class Binding_CustomExtension : AssetExtension { }
			""";

		var (result, generated) = RunGenerator(xaml, code, enableIncrementalHotReload: incrementalHotReload);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding", generated, StringComparison.Ordinal);
		Assert.Contains("AssetExtension", generated, StringComparison.Ordinal);
		Assert.Contains("Binding_CustomExtension", generated, StringComparison.Ordinal);
		Assert.Contains("\"/images/custom-logo.png\"", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("?", false)]
	[InlineData("?", true)]
	[InlineData("*", false)]
	[InlineData("*", true)]
	[InlineData("/", false)]
	[InlineData("/", true)]
	public void OrdinaryMarkupTypePreservesOperatorGlyph(string glyph, bool incrementalHotReload)
	{
		var code = CodeBehind.Replace("public Size Size { get; set; }",
			"public FontImageSource FontImageSource { get; } = new();", StringComparison.Ordinal);
		var (result, generated) = RunGenerator(Page($$"""<Image Source="{FontImageSource {{glyph}}}" />"""), code,
			enableIncrementalHotReload: incrementalHotReload);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		Assert.NotNull(generated);
		Assert.Contains("new global::Microsoft.Maui.Controls.FontImageSource", generated, StringComparison.Ordinal);
		Assert.Contains($"\"{glyph}\"", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void SameNamedMemberRespectsInheritedMemberLookup(bool hidesStaticMember, bool incrementalHotReload)
	{
		var code = CodeBehind.Replace("public Size Size { get; set; }", "public Status Status { get; } = new();", StringComparison.Ordinal) + """

			public class BaseStatus
			{
				public static Status Default { get; } = new Status();
			}

			public class IntermediateStatus : BaseStatus
			{
				// INSTANCE_MEMBER
			}

			public class Status : IntermediateStatus { }
			""";
		if (hidesStaticMember)
			code = code.Replace("// INSTANCE_MEMBER", "public new Status Default => new Status();", StringComparison.Ordinal);

		var (result, generated) = RunGenerator(Page("""<Label IsVisible="{Status == Status.Default}" />"""), code,
			enableIncrementalHotReload: incrementalHotReload);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		Assert.NotNull(generated);
		Assert.Contains(hidesStaticMember ? "__source.Status.Default" : "global::TestApp.Status.Default", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void SameNamedMemberCanBeInheritedFromBaseInterface(bool incrementalHotReload)
	{
		var code = CodeBehind + """

			public interface IBaseViewModel
			{
				Size Size { get; }
			}

			public interface IViewModel : IBaseViewModel { }
			""";
		var xaml = Page("""<Label IsVisible="{Size == Size.Large}" />""")
			.Replace("local:ViewModel", "local:IViewModel", StringComparison.Ordinal);
		var (result, generated) = RunGenerator(xaml, code, enableIncrementalHotReload: incrementalHotReload);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		Assert.NotNull(generated);
		Assert.Contains("__source.Size == global::TestApp.Size.Large", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void SameNamedMethodReceiverRespectsOverloadResolution(bool useInstanceOverloads, bool incrementalHotReload)
	{
		var code = CodeBehind.Replace("public Size Size { get; set; }", """
			public Status Status { get; } = new();
			public int Count { get; set; }
			""", StringComparison.Ordinal) + """

			public class Status
			{
				public static bool Check(int count) => count > 0;
				public bool Check(string value = "") => value.Length > 0;
				public static bool CheckStatic<T>(T value) => value is not null;
			}

			public struct Score
			{
				public static implicit operator int(Score value) => 1;
			}
			""";
		var expression = "Status.Check(Count) AND Status.Check(new Score())";
		if (useInstanceOverloads)
			expression += " AND Status.Check('text') AND Status.Check() AND Status.CheckStatic('text')";
		var xaml = Page($$"""<Label IsVisible="{ {{expression}} }" />""");
		var (result, generated) = RunGenerator(xaml, code, enableIncrementalHotReload: incrementalHotReload);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		Assert.NotNull(generated);
		Assert.Contains("global::TestApp.Status.Check(__source.Count)", generated, StringComparison.Ordinal);
		Assert.Contains("global::TestApp.Status.Check(new Score())", generated, StringComparison.Ordinal);
		if (useInstanceOverloads)
		{
			Assert.Contains("__source.Status.Check(\"text\")", generated, StringComparison.Ordinal);
			Assert.Contains("__source.Status.Check()", generated, StringComparison.Ordinal);
			Assert.Contains("global::TestApp.Status.CheckStatic(\"text\")", generated, StringComparison.Ordinal);
		}
		else
			Assert.DoesNotContain("__source.Status", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ParenthesizedAttachedPropertyAfterComparisonIsNotAnInvocation()
	{
		Assert.True(CSharpExpressionHelpers.TryGetStandaloneAttachedProperty("x < y + z > (Grid.Row)",
			CreateMauiCompilation(), out var attachedProperty));
		Assert.Equal("(Grid.Row)", attachedProperty);
	}

	[Fact]
	public void LineCommentAfterGenericMethodNameDoesNotClassifyItsArgumentAsAttachedProperty()
	{
		Assert.False(CSharpExpressionHelpers.TryGetStandaloneAttachedProperty(
			"Helper.Check<string> // type argument;\n(Entry.Text)", CreateMauiCompilation(), out _));
	}

	[Theory]
	[InlineData("(int, int)", false)]
	[InlineData("(int, int)", true)]
	[InlineData("((int, int) Pair, string @class)", false)]
	[InlineData("((int, int) Pair, string @class)", true)]
	[InlineData("/*type*/ string", false)]
	[InlineData("/*type*/ string", true)]
	public void GenericTypeArgumentSyntaxDoesNotMakeInvocationArgumentAStandaloneAttachedProperty(string typeArgument, bool incrementalHotReload)
	{
		var xaml = Page($$"""
			<VerticalStackLayout>
			    <Entry x:Name="Entry" />
			    <Label Text="{Helper.Check&lt;{{typeArgument}}&gt;(Entry.Text)}" />
			</VerticalStackLayout>
			""");
		var code = CodeBehind + """

			public static class Helper
			{
				public static string Check<T>(string value) => value;
			}
			""";
		var (result, generated) = RunGenerator(xaml, code, enableIncrementalHotReload: incrementalHotReload);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		Assert.NotNull(generated);
		Assert.Contains($"Check<{typeArgument}>", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void NamedElementPassedToGenericMethodIsNotAStandaloneAttachedProperty(bool incrementalHotReload)
	{
		var xaml = Page("""
			<VerticalStackLayout>
			    <Entry x:Name="Entry" />
			    <Label Text="{Helper.Identity<string>(Entry.Text)}" />
			</VerticalStackLayout>
			""").Replace("<string>", "&lt;string&gt;", StringComparison.Ordinal);
		var code = CodeBehind + """

			public static class Helper
			{
				public static T Identity<T>(T value) => value;
			}
			""";

		var (result, generated) = RunGenerator(xaml, code, enableIncrementalHotReload: incrementalHotReload);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIX2002");
		Assert.NotNull(generated);
		Assert.Contains("Identity<string>", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void TypeAccessedThroughSameNamedMemberInInterpolationCompiles(bool incrementalHotReload)
	{
		var (result, generated) = RunGenerator(Page("<Label Text=\"{$'{Size.Large}'}\" />"), CodeBehind, enableIncrementalHotReload: incrementalHotReload);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		Assert.NotNull(generated);
		Assert.Contains("{(global::TestApp.Size.Large)}", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void NamedElementPassedAsMethodArgumentIsNotAStandaloneAttachedProperty(bool incrementalHotReload)
	{
		var xaml = Page("""
			<VerticalStackLayout>
			    <Entry x:Name="Entry" />
			    <Label IsVisible="{String.IsNullOrEmpty(Entry.Text)}" />
			</VerticalStackLayout>
			""");

		var (result, _) = RunGenerator(xaml, CodeBehind, enableIncrementalHotReload: incrementalHotReload);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
	}
}
