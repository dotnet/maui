using System;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class RelativeSourceBindingOnNonElementWarningTests : SourceGenXamlInitializeComponentTestBase
{
	const string CodeBehind =
"""
using System;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

namespace Test;

[XamlProcessing(XamlInflator.SourceGen)]
public partial class TestPage : ContentPage
{
	public TestPage()
	{
		InitializeComponent();
	}
}

public class CommandBehavior : Behavior<View>
{
	public static readonly BindableProperty CommandProperty = BindableProperty.Create(nameof(Command), typeof(object), typeof(CommandBehavior));
	public object Command { get => GetValue(CommandProperty); set => SetValue(CommandProperty, value); }
}

public class TouchBehavior : PlatformBehavior<View>
{
	public static readonly BindableProperty CommandProperty = BindableProperty.Create(nameof(Command), typeof(object), typeof(TouchBehavior));
	public object Command { get => GetValue(CommandProperty); set => SetValue(CommandProperty, value); }
}
""";

	const string OrdinaryRelativeSource = """

public sealed class RelativeSource
{
}
""";

	const string CustomRelativeSourceExtension = """

public sealed class RelativeSourceExtension : IMarkupExtension
{
	public object ProvideValue(IServiceProvider serviceProvider) => new object();
}
""";

	static string Page(string content) =>
$$"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:local="clr-namespace:Test"
	x:Name="page"
	x:Class="Test.TestPage">
	{{content}}
</ContentPage>
""";

	[Theory]
	[InlineData("CommandBehavior", "{Binding BindingContext, Source={RelativeSource AncestorType={x:Type ContentPage}}}", "RelativeBindingSourceMode.FindAncestor,")]
	[InlineData("TouchBehavior", "{Binding BindingContext, Source={RelativeSource AncestorType={x:Type ContentPage}}}", "RelativeBindingSourceMode.FindAncestor,")]
	[InlineData("CommandBehavior", "{Binding Source={RelativeSource Mode=FindAncestorBindingContext, AncestorType={x:Type ContentPage}}}", "RelativeBindingSourceMode.FindAncestorBindingContext,")]
	[InlineData("CommandBehavior", "{Binding StyleId, Source={RelativeSource Self}}", "RelativeBindingSource.Self")]
	[InlineData("CommandBehavior", "{Binding StyleId, Source={RelativeSource TemplatedParent}}", "RelativeBindingSource.TemplatedParent")]
	public void RelativeSourceBindingOnBehavior_DoesNotEmitWarning(string behavior, string binding, string expectedSource)
	{
		var (result, generated) = RunGenerator(Page($"""<Label><Label.Behaviors><local:{behavior} Command="{binding}" /></Label.Behaviors></Label>"""), CodeBehind);

		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIX2027");
		Assert.Contains(expectedSource, generated, StringComparison.Ordinal);
	}

	[Fact]
	public void RelativeSourceBindingWithPropertyElementSyntax_EmitsWarning()
	{
		var (result, _) = RunGenerator(Page("""
			<Grid>
				<Grid.RowDefinitions>
					<RowDefinition>
						<RowDefinition.Height>
							<Binding Path="BindingContext">
								<Binding.Source>
									<RelativeSource Mode="FindAncestor" AncestorType="{x:Type ContentPage}" />
								</Binding.Source>
							</Binding>
						</RowDefinition.Height>
					</RowDefinition>
				</Grid.RowDefinitions>
			</Grid>
			"""), CodeBehind);

		Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2027");
	}

	[Theory]
	[InlineData("{Binding BindingContext, Source={RelativeSource AncestorType={x:Type ContentPage}}}")]
	[InlineData("{TemplateBinding Height}")]
	public void RelativeSourceBindingOnNonElementBindableObject_EmitsWarning(string binding)
	{
		var (result, _) = RunGenerator(Page($$"""
			<Grid>
				<Grid.RowDefinitions>
					<RowDefinition Height="{{binding}}" />
				</Grid.RowDefinitions>
			</Grid>
			"""), CodeBehind);

		var warning = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2027");
		Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
		Assert.Contains("\"Height\"", warning.GetMessage(), StringComparison.Ordinal);
		Assert.Contains("RowDefinition", warning.GetMessage(), StringComparison.Ordinal);
		Assert.Contains("x:Reference", warning.GetMessage(), StringComparison.Ordinal);
		Assert.EndsWith("Test.xaml", warning.Location.GetLineSpan().Path, StringComparison.Ordinal);
		Assert.Equal(9, warning.Location.GetLineSpan().StartLinePosition.Line);
	}

	[Theory]
	[InlineData("""<Binding Source="{local:RelativeSource}" />""", CustomRelativeSourceExtension)]
	[InlineData("""<Binding><Binding.Source><local:RelativeSource /></Binding.Source></Binding>""", OrdinaryRelativeSource)]
	public void CustomRelativeSource_DoesNotEmitWarning(string binding, string sourceType)
	{
		var (result, _) = RunGenerator(Page($$"""
			<Grid>
				<Grid.RowDefinitions>
					<RowDefinition x:DataType="{x:Null}">
						<RowDefinition.Height>{{binding}}</RowDefinition.Height>
					</RowDefinition>
				</Grid.RowDefinitions>
			</Grid>
			"""), CodeBehind + "\n" + sourceType);

		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIX2027");
	}

	[Fact]
	public void RelativeSourceBindingWithClrNamespacePropertyElement_EmitsWarning()
	{
		var (result, _) = RunGenerator(Page("""
			<Grid xmlns:mx="clr-namespace:Microsoft.Maui.Controls.Xaml;assembly=Microsoft.Maui.Controls.Xaml">
				<Grid.RowDefinitions>
					<RowDefinition>
						<RowDefinition.Height>
							<mx:BindingExtension>
								<mx:BindingExtension.Source>
									<RelativeSource Mode="Self" />
								</mx:BindingExtension.Source>
							</mx:BindingExtension>
						</RowDefinition.Height>
					</RowDefinition>
				</Grid.RowDefinitions>
			</Grid>
			"""), CodeBehind);

		Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2027");
	}

	[Theory]
	[InlineData("""<Label Text="{Binding Title, Source={RelativeSource AncestorType={x:Type ContentPage}}}" />""")]
	[InlineData("""<Label><Label.Behaviors><local:CommandBehavior Command="{Binding BindingContext, Source={x:Reference page}}" /></Label.Behaviors></Label>""")]
	[InlineData("""<Label><Label.Behaviors><local:TouchBehavior Command="{Binding Foo}" /></Label.Behaviors></Label>""")]
	[InlineData("""<Label><Label.Triggers><DataTrigger TargetType="Label" Binding="{Binding Title, Source={RelativeSource AncestorType={x:Type ContentPage}}}" Value="x" /></Label.Triggers></Label>""")]
	[InlineData("""<Label><Label.Text><MultiBinding StringFormat="{}{0}"><Binding Path="Title" Source="{RelativeSource AncestorType={x:Type ContentPage}}" /></MultiBinding></Label.Text></Label>""")]
	public void SupportedBindings_DoNotEmitWarning(string content)
	{
		var (result, _) = RunGenerator(Page(content), CodeBehind);

		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIX2027");
	}
}
