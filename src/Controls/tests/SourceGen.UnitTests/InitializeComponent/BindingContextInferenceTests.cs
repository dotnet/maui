using System;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class BindingContextInferenceTests : SourceGenXamlInitializeComponentTestBase
{
	const string Code = """
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;
namespace Test;
public partial class TestPage : ContentPage
{
	public TestPage() => InitializeComponent();
	public ChildViewModel Child { get; set; } = new();
}
public class SelfView : ContentView
{
	public ChildViewModel Child { get; set; } = new();
}
public class ParentViewModel
{
	public ChildViewModel Child { get; set; } = new();
	public string Name { get; set; } = "";
}
public class ChildViewModel
{
	public string Name { get; set; } = "";
}
public static class Sources
{
	public static ChildViewModel Child { get; } = new();
	public static ParentViewModel Parent { get; } = new();
	public static object Unknown { get; } = new ChildViewModel();
}
public abstract class SourceExtension<T> : IMarkupExtension<T>
{
	public abstract T ProvideValue(System.IServiceProvider services);
	object IMarkupExtension.ProvideValue(System.IServiceProvider services) => new ParentViewModel();
}
public class ChildExtension : SourceExtension<ChildViewModel>
{
	public bool Name => false;
	public override ChildViewModel ProvideValue(System.IServiceProvider services) => new();
	public static object CreateUnknown() => new ChildViewModel();
}
public class ObjectExtension : SourceExtension<object>
{
	public override object ProvideValue(System.IServiceProvider services) => new ChildViewModel();
}
public class DynamicExtension : SourceExtension<dynamic>
{
	public override dynamic ProvideValue(System.IServiceProvider services) => new ChildViewModel();
}
public class UntypedExtension : IMarkupExtension
{
	public object ProvideValue(System.IServiceProvider services) => new ChildViewModel();
}
public class DynamicResourceSourceExtension : SourceExtension<Microsoft.Maui.Controls.Internals.DynamicResource>
{
	public override Microsoft.Maui.Controls.Internals.DynamicResource ProvideValue(System.IServiceProvider services) => new("Child");
}
public class RelativeSourceValueExtension : SourceExtension<RelativeBindingSource>
{
	public override RelativeBindingSource ProvideValue(System.IServiceProvider services) => RelativeBindingSource.Self;
}
public class BindingValueExtension : SourceExtension<Binding>
{
	public override Binding ProvideValue(System.IServiceProvider services) => new("Child");
}
""";

	static string Page(string contents, string dataType = "x:DataType=\"local:ParentViewModel\"") => $$"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:Test"
             x:Class="Test.TestPage" {{dataType}}>
  {{contents}}
</ContentPage>
""";

	[Theory]
	[InlineData("{Binding Child}")]
	[InlineData("{x:Static local:Sources.Child}")]
	public void BindingContextTypeIsInferredWhenProvable(string source)
	{
		var (_, generated) = RunGenerator(Page($$"""
<VerticalStackLayout BindingContext="{{source}}">
  <Label Text="{Binding Name}" />
</VerticalStackLayout>
"""), Code);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<global::Test.ParentViewModel, string>", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ObjectTypedBindingContextFallsBackToReflection()
	{
		var (_, generated) = RunGenerator(Page("""
<VerticalStackLayout BindingContext="{x:Static local:Sources.Unknown}">
  <Label Text="{Binding Name}" />
</VerticalStackLayout>
"""), Code);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void OneWayToSourceDoesNotInferBindingContextType()
	{
		var (_, generated) = RunGenerator(Page("""
<VerticalStackLayout BindingContext="{Binding Child, Mode=OneWayToSource}">
  <Label Text="{Binding Name}" />
</VerticalStackLayout>
"""), Code);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ExplicitNullPreventsBindingContextInference()
	{
		var (_, generated) = RunGenerator(Page("""
<VerticalStackLayout BindingContext="{x:Static local:Sources.Child}">
  <Label Text="{Binding Name}" />
</VerticalStackLayout>
""", "x:DataType=\"{x:Null}\""), Code);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("{StaticResource Child}", "global::Test.ChildViewModel", "Name")]
	[InlineData("{x:Reference Caption}", "global::Microsoft.Maui.Controls.Label", "Text")]
	public void SameFileBindingContextSourceIsInferred(string source, string type, string path)
	{
		var (_, generated) = RunGenerator(Page($$"""
<ContentPage.Resources>
  <local:ChildViewModel x:Key="Child" />
</ContentPage.Resources>
<VerticalStackLayout>
  <Label x:Name="Caption" />
  <VerticalStackLayout BindingContext="{{source}}">
    <Label Text="{Binding {{path}}}" />
  </VerticalStackLayout>
</VerticalStackLayout>
"""), Code);
		Assert.NotNull(generated);
		Assert.Contains($"TypedBinding<{type}, string>", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void SameFileStaticResourceBindingSourceIsInferred()
	{
		var (_, generated) = RunGenerator(Page("""
<ContentPage.Resources>
  <local:ChildViewModel x:Key="Child" />
</ContentPage.Resources>
<Label Text="{Binding Name, Source={StaticResource Child}}" />
"""), Code);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("{StaticResource Child}")]
	[InlineData("{x:Reference Caption}")]
	public void NullDataTypePreventsSameFileSourceInference(string source)
	{
		var (_, generated) = RunGenerator(Page($$"""
<ContentPage.Resources>
  <local:ChildViewModel x:Key="Child" />
</ContentPage.Resources>
<VerticalStackLayout>
  <Label x:Name="Caption" />
  <VerticalStackLayout BindingContext="{{source}}">
    <Label Text="{Binding Text}" />
  </VerticalStackLayout>
</VerticalStackLayout>
""", "x:DataType=\"{x:Null}\""), Code);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("{Binding Child, Source={RelativeSource Self}}", "local:SelfView")]
	[InlineData("{Binding Child, Source={RelativeSource AncestorType={x:Type local:ParentViewModel}, Mode=FindAncestorBindingContext}}", "VerticalStackLayout")]
	[InlineData("{Binding Child, Source={RelativeSource AncestorType={x:Type local:TestPage}, Mode=FindAncestor}}", "VerticalStackLayout")]
	public void RelativeSourceBindingContextTypeIsInferred(string source, string element)
	{
		var (_, generated) = RunGenerator(Page($$"""
<{{element}} BindingContext="{{source}}">
  <Label Text="{Binding Name}" />
</{{element}}>
"""), Code);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("{Binding Child, Source={RelativeSource Self}}", "local:SelfView")]
	[InlineData("{Binding Child, Source={RelativeSource AncestorType={x:Type local:ParentViewModel}, Mode=FindAncestorBindingContext}}", "VerticalStackLayout")]
	[InlineData("{Binding Child, Source={RelativeSource AncestorType={x:Type local:TestPage}, Mode=FindAncestor}}", "VerticalStackLayout")]
	public void NullDataTypePreventsRelativeBindingContextInference(string source, string element)
	{
		var (_, generated) = RunGenerator(Page($$"""
<{{element}} BindingContext="{{source}}">
  <Label Text="{Binding Name}" />
</{{element}}>
""", "x:DataType=\"{x:Null}\""), Code);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	public void TemplatedParentBindingContextRespectsNullDataType(bool inheritedNull, bool localNull)
	{
		var binding = localNull
			? "{Binding Child, Source={RelativeSource TemplatedParent}, x:DataType={x:Null}}"
			: "{Binding Child, Source={RelativeSource TemplatedParent}}";
		var (_, generated) = RunGenerator(Page($$"""
<ContentPage.Resources>
  <ControlTemplate x:Key="Template" TargetType="local:TestPage">
    <VerticalStackLayout BindingContext="{{binding}}">
      <Label Text="{Binding Name}" />
    </VerticalStackLayout>
  </ControlTemplate>
</ContentPage.Resources>
<Label />
""", inheritedNull ? "x:DataType=\"{x:Null}\"" : ""), Code);
		Assert.NotNull(generated);
		if (inheritedNull || localNull)
		{
			Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
			Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
		}
		else
			Assert.Contains("TypedBinding<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("{Binding Child, Source={StaticResource Parent}}")]
	[InlineData("{Binding Child, Source={x:Static local:Sources.Parent}}")]
	[InlineData("{Binding Child, Source={x:Reference Host}}")]
	public void SourcedBindingContextPathIsInferred(string binding)
	{
		var (_, generated) = RunGenerator(Page($$"""
<ContentPage.Resources>
  <local:ParentViewModel x:Key="Parent" />
</ContentPage.Resources>
<VerticalStackLayout>
  <local:SelfView x:Name="Host" />
  <VerticalStackLayout BindingContext="{{binding}}">
    <Label Text="{Binding Name}" />
  </VerticalStackLayout>
</VerticalStackLayout>
""", ""), Code);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("{Binding Child, x:DataType={x:Null}}", "VerticalStackLayout")]
	[InlineData("{Binding Child, Source={RelativeSource Self}, x:DataType={x:Null}}", "local:SelfView")]
	[InlineData("{Binding Child, Source={RelativeSource AncestorType={x:Type local:TestPage}, Mode=FindAncestor}, x:DataType={x:Null}}", "VerticalStackLayout")]
	[InlineData("{Binding Child, Source={RelativeSource AncestorType={x:Type local:ParentViewModel}, Mode=FindAncestorBindingContext}, x:DataType={x:Null}}", "VerticalStackLayout")]
	[InlineData("{Binding Child, Source={StaticResource Parent}, x:DataType={x:Null}}", "VerticalStackLayout")]
	[InlineData("{Binding Child, Source={x:Static local:Sources.Parent}, x:DataType={x:Null}}", "VerticalStackLayout")]
	[InlineData("{Binding Child, Source={x:Reference Host}, x:DataType={x:Null}}", "VerticalStackLayout")]
	public void BindingLocalNullPreventsSourcedBindingContextInference(string binding, string element)
	{
		var (_, generated) = RunGenerator(Page($$"""
<ContentPage.Resources>
  <local:ParentViewModel x:Key="Parent" />
</ContentPage.Resources>
<VerticalStackLayout>
  <local:SelfView x:Name="Host" />
  <{{element}} BindingContext="{{binding}}">
    <Label Text="{Binding Name}" />
  </{{element}}>
</VerticalStackLayout>
"""), Code);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("{local:Child}")]
	[InlineData("{StaticResource Child}")]
	[InlineData("{Binding ., Source={local:Child}}")]
	public void GenericMarkupResultIsInferredForBindingContext(string source)
	{
		var (_, generated) = RunGenerator(Page($$"""
<ContentPage.Resources>
  <local:ChildExtension x:Key="Child" />
</ContentPage.Resources>
<VerticalStackLayout BindingContext="{{source}}">
  <Label Text="{Binding Name}" />
</VerticalStackLayout>
"""), Code);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<global::Test.ChildExtension", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("{local:Child}")]
	[InlineData("{StaticResource Child}")]
	public void GenericMarkupResultIsInferredForExplicitSource(string source)
	{
		var (_, generated) = RunGenerator(Page($$"""
<ContentPage.Resources>
  <local:ChildExtension x:Key="Child" />
</ContentPage.Resources>
<Label Text="{Binding Name, Source={{source}}}" />
"""), Code);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<global::Test.ChildExtension", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void GenericMarkupPropertyElementResultIsInferred()
	{
		var (_, generated) = RunGenerator(Page("""
<VerticalStackLayout>
  <VerticalStackLayout.BindingContext>
    <local:ChildExtension />
  </VerticalStackLayout.BindingContext>
  <Label Text="{Binding Name}" />
</VerticalStackLayout>
"""), Code);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
		Assert.Contains("global::Microsoft.Maui.Controls.Xaml.IMarkupExtension<global::Test.ChildViewModel>", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ConstructedExplicitSourceIsInferred()
	{
		var (_, generated) = RunGenerator(Page("""
<Label>
  <Label.Text>
    <Binding Path="Name">
      <Binding.Source>
        <local:ChildViewModel />
      </Binding.Source>
    </Binding>
  </Label.Text>
</Label>
"""), Code);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("DynamicResourceSource", "Key")]
	[InlineData("RelativeSourceValue", "Mode")]
	[InlineData("BindingValue", "Path")]
	public void MarkupInstructionsAreNotInferredAsSourceObjects(string extension, string path)
	{
		var (_, generated) = RunGenerator(Page($$$"""
<VerticalStackLayout>
  <VerticalStackLayout BindingContext="{local:{{{extension}}}}">
    <Label Text="{Binding {{{path}}}}" />
  </VerticalStackLayout>
  <Label Text="{Binding {{{path}}}, Source={local:{{{extension}}}}}" />
</VerticalStackLayout>
"""), Code);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Object")]
	[InlineData("Dynamic")]
	[InlineData("Untyped")]
	public void UnprovableMarkupResultsStayReflectionBased(string extension)
	{
		var (_, generated) = RunGenerator(Page($$$"""
<ContentPage.Resources>
  <local:{{{extension}}}Extension x:Key="Unknown" />
</ContentPage.Resources>
<VerticalStackLayout>
  <VerticalStackLayout BindingContext="{local:{{{extension}}}}">
    <Label Text="{Binding Name}" />
  </VerticalStackLayout>
  <VerticalStackLayout BindingContext="{StaticResource Unknown}">
    <Label Text="{Binding Name}" />
  </VerticalStackLayout>
  <Label Text="{Binding Name, Source={local:{{{extension}}}}}" />
  <Label Text="{Binding Name, Source={StaticResource Unknown}}" />
</VerticalStackLayout>
"""), Code);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("{local:Child}", "x:DataType=\"{x:Null}\"", "")]
	[InlineData("{StaticResource Child}", "x:DataType=\"{x:Null}\"", "")]
	[InlineData("{local:Child}", "", ", x:DataType={x:Null}")]
	[InlineData("{StaticResource Child}", "", ", x:DataType={x:Null}")]
	public void NullDataTypePreventsGenericMarkupInference(string source, string scope, string bindingDataType)
	{
		var (_, generated) = RunGenerator(Page($$"""
<ContentPage.Resources>
  <local:ChildExtension x:Key="Child" />
</ContentPage.Resources>
<VerticalStackLayout>
  <VerticalStackLayout BindingContext="{{source}}">
    <Label Text="{Binding Name{{bindingDataType}}}" />
  </VerticalStackLayout>
  <Label Text="{Binding Name, Source={{source}}{{bindingDataType}}}" />
</VerticalStackLayout>
""", scope), Code);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void BindingLocalNullPreventsGenericMarkupBindingContextInference()
	{
		var (_, generated) = RunGenerator(Page("""
<VerticalStackLayout BindingContext="{Binding ., Source={local:Child}, x:DataType={x:Null}}">
  <Label Text="{Binding Name}" />
</VerticalStackLayout>
"""), Code);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding<global::Test.ChildViewModel", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ExplicitDataTypeOverridesGenericMarkupResult()
	{
		var (_, generated) = RunGenerator(Page("""
<VerticalStackLayout BindingContext="{local:Child}" x:DataType="local:ParentViewModel">
  <Label Text="{Binding Name}" />
  <Label Text="{Binding Name, Source={local:Child}, x:DataType=local:ParentViewModel}" />
</VerticalStackLayout>
"""), Code);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Test.ParentViewModel, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<global::Test.ChildViewModel", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void FactoryCreatedMarkupDoesNotInferFromDeclaringType()
	{
		var (_, generated) = RunGenerator(Page("""
<VerticalStackLayout>
  <VerticalStackLayout.BindingContext>
    <local:ChildExtension x:FactoryMethod="CreateUnknown" />
  </VerticalStackLayout.BindingContext>
  <Label Text="{Binding Name}" />
  <Label>
    <Label.Text>
      <Binding Path="Name">
        <Binding.Source>
          <local:ChildExtension x:FactoryMethod="CreateUnknown" />
        </Binding.Source>
      </Binding>
    </Label.Text>
  </Label>
</VerticalStackLayout>
"""), Code);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}
}
