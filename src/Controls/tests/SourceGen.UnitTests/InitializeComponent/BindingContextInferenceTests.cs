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
public class Factories
{
	public static ChildViewModel Create() => new();
	public static ChildViewModel Create(string name) => new() { Name = name };
	public static ChildViewModel Create(int id) => new();
	public static ChildViewModel Mixed(string name) => new() { Name = name };
	public static ParentViewModel Mixed(int id) => new();
	public static object Untyped() => new ChildViewModel();
}
public class FirstConverter : IMultiValueConverter
{
	public object? Convert(object?[] values, System.Type targetType, object? parameter, System.Globalization.CultureInfo culture) => values[0];
	public object?[] ConvertBack(object? value, System.Type[] targetTypes, object? parameter, System.Globalization.CultureInfo culture) => [];
}
public class IdentityConverter : IValueConverter
{
	public object? Convert(object? value, System.Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value;
	public object? ConvertBack(object? value, System.Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value;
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
		Assert.Contains("BindingSlim<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("<global::Test.ParentViewModel, string>", generated, StringComparison.Ordinal);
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
		Assert.DoesNotContain("TypedBinding", generated, StringComparison.Ordinal);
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
		Assert.DoesNotContain("<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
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
		Assert.DoesNotContain("TypedBinding", generated, StringComparison.Ordinal);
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
		Assert.Contains($"BindingSlim<{type}, string>", generated, StringComparison.Ordinal);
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
		Assert.Contains("BindingSlim<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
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
		Assert.DoesNotContain("TypedBinding", generated, StringComparison.Ordinal);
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
		Assert.Contains("BindingSlim<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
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
		Assert.DoesNotContain("TypedBinding", generated, StringComparison.Ordinal);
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
			Assert.DoesNotContain("TypedBinding", generated, StringComparison.Ordinal);
			Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
		}
		else
			Assert.Contains("BindingSlim<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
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
		Assert.Contains("BindingSlim<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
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
		Assert.DoesNotContain("<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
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
		Assert.Contains("BindingSlim<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("<global::Test.ChildExtension", generated, StringComparison.Ordinal);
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
		// A markup extension that could observe the binding extension keeps it, which only a TypedBinding reads.
		Assert.Contains(source == "{local:Child}" ? "TypedBinding<global::Test.ChildViewModel, string>" : "BindingSlim<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("<global::Test.ChildExtension", generated, StringComparison.Ordinal);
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
		Assert.Contains("BindingSlim<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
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
		Assert.Contains("BindingSlim<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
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
		Assert.DoesNotContain("TypedBinding", generated, StringComparison.Ordinal);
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
		Assert.DoesNotContain("TypedBinding", generated, StringComparison.Ordinal);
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
		Assert.DoesNotContain("TypedBinding", generated, StringComparison.Ordinal);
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
		Assert.DoesNotContain("BindingSlim<global::Test.ChildViewModel", generated, StringComparison.Ordinal);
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
		Assert.DoesNotContain("BindingSlim<global::Test.ChildViewModel", generated, StringComparison.Ordinal);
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
		Assert.DoesNotContain("TypedBinding", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("<local:Factories x:FactoryMethod=\"Create\" />")]
	[InlineData("<local:Factories x:FactoryMethod=\"Create\"><x:Arguments><x:String>a</x:String></x:Arguments></local:Factories>")]
	public void FactoryMethodReturnTypeIsInferredWhenAllOverloadsAgree(string factory)
	{
		var (_, generated) = RunGenerator(Page($$"""
<VerticalStackLayout>
  <VerticalStackLayout.BindingContext>
    {{factory}}
  </VerticalStackLayout.BindingContext>
  <Label Text="{Binding Name}" />
</VerticalStackLayout>
"""), Code);
		Assert.NotNull(generated);
		Assert.Contains("BindingSlim<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("<global::Test.Factories", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("<local:Factories x:FactoryMethod=\"Mixed\"><x:Arguments><x:String>a</x:String></x:Arguments></local:Factories>")]
	[InlineData("<local:Factories x:FactoryMethod=\"Untyped\" />")]
	public void FactoryMethodIsNotInferredWhenReturnTypeIsNotProvable(string factory)
	{
		var (_, generated) = RunGenerator(Page($$"""
<VerticalStackLayout>
  <VerticalStackLayout.BindingContext>
    {{factory}}
  </VerticalStackLayout.BindingContext>
  <Label Text="{Binding Name}" />
</VerticalStackLayout>
"""), Code);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	const string OnPlatformElement = """
<VerticalStackLayout>
  <VerticalStackLayout.BindingContext>
    <OnPlatform x:TypeArguments="local:ChildViewModel">
      <On Platform="iOS"><local:ChildViewModel /></On>
    </OnPlatform>
  </VerticalStackLayout.BindingContext>
  <Label Text="{Binding Name}" />
</VerticalStackLayout>
""";

	[Fact]
	public void OnPlatformElementInfersBranchSelectedForTargetPlatform()
	{
		var (_, generated) = RunGenerator(Page(OnPlatformElement), Code, targetFramework: "net10.0-ios");
		Assert.NotNull(generated);
		Assert.Contains("BindingSlim<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("<global::Microsoft.Maui.Controls.OnPlatform", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void OnPlatformElementWithoutBranchForTargetPlatformIsNotInferred()
	{
		var (_, generated) = RunGenerator(Page(OnPlatformElement), Code, targetFramework: "net10.0-android");
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("{OnIdiom Phone={x:Static local:Sources.Child}, Default={StaticResource Child}}", "")]
	[InlineData("{OnPlatform iOS={x:Static local:Sources.Child}, Default={StaticResource Child}}", "")]
	[InlineData("{OnPlatform iOS={x:Static local:Sources.Child}, Default={x:Static local:Sources.Parent}}", "net10.0-ios")]
	public void ConditionalMarkupIsInferredWhenTheProvidedValueTypeIsProvable(string source, string targetFramework)
	{
		var (_, generated) = RunGenerator(Page($$"""
<ContentPage.Resources>
  <local:ChildViewModel x:Key="Child" />
  <local:IdentityConverter x:Key="Conv" />
</ContentPage.Resources>
<VerticalStackLayout BindingContext="{{source}}">
  <Label Text="{Binding Name}" />
</VerticalStackLayout>
"""), Code, targetFramework: targetFramework);
		Assert.NotNull(generated);
		Assert.Contains("BindingSlim<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("{OnIdiom Phone={x:Static local:Sources.Child}, Default={x:Static local:Sources.Parent}}", "")]
	[InlineData("{OnPlatform iOS={x:Static local:Sources.Child}, Default={x:Static local:Sources.Parent}}", "")]
	[InlineData("{OnIdiom Default={x:Static local:Sources.Child}, Converter={StaticResource Conv}}", "")]
	[InlineData("{OnIdiom Phone={x:Static local:Sources.Child}, Default={Binding Child}}", "")]
	[InlineData("{OnPlatform Android={x:Static local:Sources.Child}}", "net10.0-ios")]
	public void ConditionalMarkupIsNotInferredWhenTheProvidedValueTypeIsNotProvable(string source, string targetFramework)
	{
		var (_, generated) = RunGenerator(Page($$"""
<ContentPage.Resources>
  <local:ChildViewModel x:Key="Child" />
  <local:IdentityConverter x:Key="Conv" />
</ContentPage.Resources>
<VerticalStackLayout BindingContext="{{source}}">
  <Label Text="{Binding Name}" />
</VerticalStackLayout>
"""), Code, targetFramework: targetFramework);
		Assert.NotNull(generated);
		Assert.DoesNotContain("<global::Test.ChildViewModel, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("<global::Test.ParentViewModel, string>", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void MultiBindingChildSelfSourceIsTheTargetElement()
	{
		var (result, generated) = RunGenerator(Page("""
<ContentPage.Resources>
  <local:FirstConverter x:Key="First" />
</ContentPage.Resources>
<Label>
  <Label.Text>
    <MultiBinding Converter="{StaticResource First}">
      <Binding Path="StyleId" Source="{RelativeSource Self}" />
    </MultiBinding>
  </Label.Text>
</Label>
"""), Code);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Microsoft.Maui.Controls.Label, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("<global::Microsoft.Maui.Controls.MultiBinding", generated, StringComparison.Ordinal);
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2045");
	}

	[Theory]
	[InlineData("""
<Label>
  <Label.Triggers>
    <DataTrigger TargetType="Label" Binding="{Binding StyleId, Source={RelativeSource Self}}" Value="a">
      <Setter Property="TextColor" Value="Red" />
    </DataTrigger>
  </Label.Triggers>
</Label>
""")]
	[InlineData("""
<Label>
  <Label.Triggers>
    <MultiTrigger TargetType="Label">
      <MultiTrigger.Conditions>
        <BindingCondition Binding="{Binding StyleId, Source={RelativeSource Self}}" Value="a" />
      </MultiTrigger.Conditions>
      <Setter Property="TextColor" Value="Red" />
    </MultiTrigger>
  </Label.Triggers>
</Label>
""")]
	public void ElementTriggerSelfSourceIsTheOwningElement(string body)
	{
		var (result, generated) = RunGenerator(Page(body), Code);
		Assert.NotNull(generated);
		Assert.Contains("TypedBinding<global::Microsoft.Maui.Controls.Label, string>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("<global::Microsoft.Maui.Controls.DataTrigger", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("<global::Microsoft.Maui.Controls.BindingCondition", generated, StringComparison.Ordinal);
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2045");
	}

	[Theory]
	[InlineData("""
<ContentPage.Resources>
  <Style x:Key="S" TargetType="Label">
    <Style.Triggers>
      <DataTrigger TargetType="Label" Binding="{Binding StyleId, Source={RelativeSource Self}}" Value="a">
        <Setter Property="TextColor" Value="Red" />
      </DataTrigger>
    </Style.Triggers>
  </Style>
</ContentPage.Resources>
<Label Style="{StaticResource S}" />
""")]
	[InlineData("""
<ContentPage.Resources>
  <Style x:Key="S" TargetType="Label">
    <Setter Property="Text" Value="{Binding StyleId, Source={RelativeSource Self}}" />
  </Style>
</ContentPage.Resources>
<Label Style="{StaticResource S}" />
""")]
	public void StyleSelfSourceIsNotInferred(string body)
	{
		var (_, generated) = RunGenerator(Page(body), Code);
		Assert.NotNull(generated);
		Assert.DoesNotContain("TypedBinding", generated, StringComparison.Ordinal);
	}
}
