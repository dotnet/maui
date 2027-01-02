using System;
using System.IO;
using System.Linq;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

/// <summary>
/// {Binding} and {TemplateBinding} values known at compile time are passed to the generated binding directly,
/// without allocating a BindingExtension or TemplateBindingExtension.
/// </summary>
public class BindingExtensionInliningTests : SourceGenXamlInitializeComponentTestBase
{
	const string Code =
"""
#nullable enable
using System;
using System.Globalization;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

namespace Test;

public partial class TestPage : ContentPage
{
	public TestPage() => InitializeComponent();

	string CurrentParameter { get; set; } = "old";

	ViewModel CreateSource()
	{
		CurrentParameter = "new";
		return new ViewModel { Name = "name" };
	}

	IValueConverter CreateConverter() => new TestConverter();
}

public class ViewModel
{
	public string? Name { get; set; }
	public int Count { get; set; }
}

public class TestConverter : IValueConverter
{
	public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => $"{value}-{parameter}";
	public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value;
}

public class ConverterMarkup : IMarkupExtension<IValueConverter>
{
	public IValueConverter ProvideValue(IServiceProvider serviceProvider) => new TestConverter();
	object IMarkupExtension.ProvideValue(IServiceProvider serviceProvider) => ProvideValue(serviceProvider);
}
""";

	static string Page(string content, string resources = "") =>
$"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:test="clr-namespace:Test"
	x:Class="Test.TestPage"
	x:Name="page"
	x:DataType="test:ViewModel">
	<ContentPage.Resources>
		<test:TestConverter x:Key="converter" />
		{resources}
	</ContentPage.Resources>
	<VerticalStackLayout>
		{content}
	</VerticalStackLayout>
</ContentPage>
""";

	string Generate(string content, string resources = "")
	{
		var (result, generated) = RunGenerator(Page(content, resources), Code);
		Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
		Assert.NotNull(generated);
		return generated!;
	}

	[Fact]
	public void CompiledBindingPassesPropertyValuesDirectly()
	{
		var generated = Generate("""
		<Label Text="{Binding Name, Mode=OneWay, Converter={StaticResource converter}, ConverterParameter=param, StringFormat='{0}!', FallbackValue=fallback, TargetNullValue=empty}" />
		""");

		Assert.DoesNotContain("BindingExtension()", generated, StringComparison.Ordinal);
		Assert.Contains("CreateTypedBindingFrom_bindingExtension(global::Microsoft.Maui.Controls.BindingMode.OneWay, (global::Microsoft.Maui.Controls.IValueConverter)testConverter1, \"param\", \"{0}!\", \"fallback\", \"empty\")", generated, StringComparison.Ordinal);
		Assert.Contains("CreateTypedBindingFrom_bindingExtension(global::Microsoft.Maui.Controls.BindingMode mode, global::Microsoft.Maui.Controls.IValueConverter? converter, global::System.Object? converterParameter, global::System.String? stringFormat, global::System.Object? fallbackValue, global::System.Object? targetNullValue)", generated, StringComparison.Ordinal);
		Assert.Contains("TargetNullValue = targetNullValue,", generated, StringComparison.Ordinal);
		Assert.Contains("Converter = converter,", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void NonLiteralModeIsCheckedAtRuntime()
	{
		var generated = Generate("""
		<Entry Text="{Binding Name, Mode={x:Static BindingMode.TwoWay}}" />
		""");

		Assert.DoesNotContain("BindingExtension()", generated, StringComparison.Ordinal);
		Assert.Contains("if (ShouldUseSetter(mode))", generated, StringComparison.Ordinal);
		Assert.Contains("CreateTypedBindingFrom_bindingExtension(global::Microsoft.Maui.Controls.BindingMode mode)", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ReferenceAndRelativeSourcesAreInlined()
	{
		var generated = Generate("""
		<Label Text="{Binding Title, Source={x:Reference page}}" />
		<Label Text="{Binding Title, Source={RelativeSource AncestorType={x:Type test:TestPage}}}" />
		""");

		Assert.DoesNotContain("BindingExtension()", generated, StringComparison.Ordinal);
		Assert.Contains("global::Microsoft.Maui.Controls.Internals.OneWayBindingSlim<global::Test.TestPage, string>", generated, StringComparison.Ordinal);
		Assert.Contains("? new global::Microsoft.Maui.Controls.Internals.SourcedBindingSlim(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("CreateTypedBindingFrom_", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void StringPathBindingIsCreatedFromPropertyValues()
	{
		var generated = Generate("""
		<Label x:DataType="{x:Null}" Text="{Binding Missing, Converter={StaticResource converter}, ConverterCulture=fr-FR, UpdateSourceEventName=Changed, Source={x:Reference page}}" />
		""");

		Assert.DoesNotContain("BindingExtension()", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(\"Missing\", global::Microsoft.Maui.Controls.BindingMode.Default, (global::Microsoft.Maui.Controls.IValueConverter)testConverter1, null, null, (object)testPage)", generated, StringComparison.Ordinal);
		Assert.Contains("{ UpdateSourceEventName = \"Changed\", ConverterCulture = ", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void BindingExpressionsAreEvaluatedInXamlOrder()
	{
		var xaml = Page("""
		<Label x:Name="resultLabel">
			<Label.Text>
				<Binding x:DataType="{x:Null}" Path="Name"
					Source="{this.CreateSource()}" ConverterParameter="{this.CurrentParameter}"
					Converter="{StaticResource converter}" />
			</Label.Text>
		</Label>
		""");

		var cancellationToken = TestContext.Current.CancellationToken;
		var compilation = SourceGeneratorDriver.CreateMauiCompilation()
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(Code, cancellationToken: cancellationToken));
		var file = new AdditionalXamlFile(Path.Combine(Environment.CurrentDirectory, "Test.xaml"), xaml);
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, file);
		Assert.Empty(result.Diagnostics);

		using var stream = new MemoryStream();
		var emit = compilation.AddSyntaxTrees(result.GeneratedTrees).Emit(stream, cancellationToken: cancellationToken);
		Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));
		stream.Position = 0;
		var loadContext = new AssemblyLoadContext(nameof(BindingExpressionsAreEvaluatedInXamlOrder), isCollectible: true);
		try
		{
			var assembly = loadContext.LoadFromStream(stream);
			var page = Assert.IsAssignableFrom<ContentPage>(Activator.CreateInstance(assembly.GetType("Test.TestPage")!));
			Assert.Equal("name-new", page.FindByName<Label>("resultLabel").Text);
		}
		finally
		{
			loadContext.Unload();
		}
	}

	[Fact]
	public void TemplateBindingExpressionsAreEvaluatedInXamlOrder()
	{
		var generated = Generate("""
		<ContentView>
			<ContentView.ControlTemplate>
				<ControlTemplate x:DataType="{x:Null}">
					<Label>
						<Label.Text>
							<TemplateBinding Path="Content" ConverterParameter="{this.CurrentParameter}"
								Converter="{this.CreateConverter()}" />
						</Label.Text>
					</Label>
				</ControlTemplate>
			</ContentView.ControlTemplate>
		</ContentView>
		""");

		var parameter = generated.IndexOf("this.CurrentParameter", StringComparison.Ordinal);
		var converter = generated.IndexOf("this.CreateConverter()", StringComparison.Ordinal);
		Assert.True(parameter >= 0, $"The ConverterParameter expression was not emitted:{Environment.NewLine}{generated}");
		Assert.True(converter > parameter, $"Converter was not emitted after ConverterParameter:{Environment.NewLine}{generated}");
	}

	[Fact]
	public void TemplateBindingIsInlined()
	{
		var generated = Generate("""
		<ContentView>
			<ContentView.ControlTemplate>
				<ControlTemplate x:DataType="ContentView">
					<Label Text="{TemplateBinding Content, StringFormat='{0}'}" />
				</ControlTemplate>
			</ContentView.ControlTemplate>
		</ContentView>
		""");

		Assert.DoesNotContain("TemplateBindingExtension()", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(\"Content\", global::Microsoft.Maui.Controls.BindingMode.Default, null, null, \"{0}\", global::Microsoft.Maui.Controls.RelativeBindingSource.TemplatedParent)", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ElementSyntaxConverterIsInlined()
	{
		var generated = Generate("""
		<Label>
			<Label.Text>
				<Binding Path="Name">
					<Binding.Converter>
						<test:TestConverter />
					</Binding.Converter>
				</Binding>
			</Label.Text>
		</Label>
		""");

		// A converter element that sets nothing is shared by every binding, which is a slim binding.
		Assert.DoesNotContain("BindingExtension()", generated, StringComparison.Ordinal);
		Assert.Contains("converter: (global::Microsoft.Maui.Controls.IValueConverter)global::Microsoft.Maui.Controls.Internals.ConverterHelper.GetInstance<global::Test.TestConverter>(),", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void CustomMarkupExtensionValueKeepsTheExtension()
	{
		var generated = Generate("""
		<Label Text="{Binding Name, Converter={test:ConverterMarkup}}" />
		""");

		Assert.Contains("var bindingExtension = new global::Microsoft.Maui.Controls.Xaml.BindingExtension();", generated, StringComparison.Ordinal);
		Assert.Contains("CreateTypedBindingFrom_bindingExtension(bindingExtension)", generated, StringComparison.Ordinal);
	}
}
