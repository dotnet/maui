using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen.SourceGeneratorDriver;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class ReadOnlyBindablePropertyWarningTests : SourceGenXamlInitializeComponentTestBase
{
	const string DefaultCodeBehind =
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
""";

	const string CustomControlsCodeBehind =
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

public class MyControl : View
{
	static readonly BindablePropertyKey StatusPropertyKey = BindableProperty.CreateReadOnly(nameof(Status), typeof(string), typeof(MyControl), null);
	public static readonly BindableProperty StatusProperty = StatusPropertyKey.BindableProperty;
	public string Status => (string)GetValue(StatusProperty);

	public static readonly BindableProperty CountProperty = BindableProperty.CreateReadOnly(nameof(Count), typeof(int), typeof(MyControl), 0).BindableProperty;
	public int Count => (int)GetValue(CountProperty);

	public static readonly BindableProperty LevelProperty = BindableProperty.Create(nameof(Level), typeof(int), typeof(MyControl), 0);
	public int Level => (int)GetValue(LevelProperty);
}
""";

	const string LibraryCode =
"""
using Microsoft.Maui.Controls;

namespace TestLibrary;

public class LibraryControl : View
{
	static readonly BindablePropertyKey StatusPropertyKey = BindableProperty.CreateReadOnly(nameof(Status), typeof(string), typeof(LibraryControl), null);
	public static readonly BindableProperty StatusProperty = StatusPropertyKey.BindableProperty;
	public string Status => (string)GetValue(StatusProperty);

	public static readonly BindableProperty LevelProperty = BindableProperty.Create(nameof(Level), typeof(int), typeof(LibraryControl), 0);
	public int Level => (int)GetValue(LevelProperty);

	public static readonly BindableProperty ModeProperty = BindableProperty.Create(nameof(Mode), typeof(int), typeof(LibraryControl), 0);
	public int Mode
	{
		get => (int)GetValue(ModeProperty);
		internal set => SetValue(ModeProperty, value);
	}

	public static readonly BindableProperty CountProperty = BindableProperty.CreateReadOnly(nameof(Count), typeof(int), typeof(LibraryControl), 0).BindableProperty;
	public int Count => (int)GetValue(CountProperty);

	public class Nested : View
	{
		static readonly BindablePropertyKey StatusPropertyKey = BindableProperty.CreateReadOnly(nameof(Status), typeof(string), typeof(Nested), null);
		public static readonly BindableProperty StatusProperty = StatusPropertyKey.BindableProperty;
		public string Status => (string)GetValue(StatusProperty);
	}
}

public class DerivedFromNested : LibraryControl.Nested
{
}
""";

	static readonly Lazy<MetadataReference> LibraryReference = new(() =>
	{
		var library = CreateMauiCompilation("TestLibrary").AddSyntaxTrees(CSharpSyntaxTree.ParseText(LibraryCode));
		using var stream = new MemoryStream();
		var emitResult = library.Emit(stream);
		Assert.True(emitResult.Success, string.Join(Environment.NewLine, emitResult.Diagnostics));
		return MetadataReference.CreateFromImage(stream.ToArray());
	});

	static GeneratorDriverRunResult RunGeneratorWithLibrary(string content, MetadataReference? reference = null)
	{
		var compilation = CreateMauiCompilation()
			.AddReferences(reference ?? LibraryReference.Value)
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(DefaultCodeBehind));
		var xaml = Page(content).Replace("xmlns:local=\"clr-namespace:Test\"", "xmlns:lib=\"clr-namespace:TestLibrary;assembly=TestLibrary\"", StringComparison.Ordinal);
		var xamlFile = new AdditionalXamlFile(Path.Combine(Environment.CurrentDirectory, "Test.xaml"), xaml, RelativePath: "Test.xaml", ManifestResourceName: $"{compilation.AssemblyName}.Test.xaml");
		return RunGenerator<XamlGenerator>(compilation, xamlFile);
	}

	static string Page(string content) =>
$$"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:local="clr-namespace:Test"
	x:Class="Test.TestPage">
	{{content}}
</ContentPage>
""";

	[Theory]
	[InlineData("Height")]
	[InlineData("Width")]
	[InlineData("X")]
	[InlineData("Y")]
	public void SettingReadOnlyVisualElementProperty_EmitsWarning(string property)
	{
		var (result, _) = RunGenerator(Page($"""<Button {property}="1" Text="Hi" />"""), DefaultCodeBehind);

		var warning = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2026");
		Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
		Assert.Contains($"\"{property}\"", warning.GetMessage(), StringComparison.Ordinal);
		Assert.Contains("Button", warning.GetMessage(), StringComparison.Ordinal);
		Assert.EndsWith("Test.xaml", warning.Location.GetLineSpan().Path, StringComparison.Ordinal);
		Assert.Equal(6, warning.Location.GetLineSpan().StartLinePosition.Line);
	}

	[Fact]
	public void SettingReadOnlyPropertyWithPropertyElement_EmitsWarning()
	{
		var (result, _) = RunGenerator(Page("""<Button Text="Hi"><Button.Height>1</Button.Height></Button>"""), DefaultCodeBehind);

		Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2026");
	}

	[Theory]
	[InlineData("""<local:MyControl Status="busy" />""", "Status")]
	[InlineData("""<local:MyControl Count="3" />""", "Count")]
	public void SettingReadOnlyPropertyOfSourceControl_EmitsWarning(string element, string property)
	{
		var (result, _) = RunGenerator(Page(element), CustomControlsCodeBehind);

		var warning = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2026");
		Assert.Contains($"\"{property}\"", warning.GetMessage(), StringComparison.Ordinal);
		Assert.Contains("MyControl", warning.GetMessage(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("""<Button HeightRequest="1" WidthRequest="2" Text="Hi" />""")]
	[InlineData("""<Button Height="{Binding ActualHeight, Mode=OneWayToSource}" />""")]
	[InlineData("""<Button><Button.Triggers><Trigger TargetType="Button" Property="IsEnabled" Value="False" /></Button.Triggers></Button>""")]
	[InlineData("""<Grid><Button Grid.Row="1" /></Grid>""")]
	public void SettingWritableOrBoundProperty_DoesNotEmitWarning(string content)
	{
		var (result, _) = RunGenerator(Page(content), DefaultCodeBehind);

		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIX2026");
	}

	[Fact]
	public void SettingReadOnlyPropertyWithRuntimeResolvedBinding_WarnsOnlyForLiteral()
	{
		// The application resource is not visible to the generator as a typed Binding.
		const string application = """

public class App : Application
{
	public App()
	{
		Resources["HeightBinding"] = new Binding("ActualHeight", BindingMode.OneWayToSource);
	}
}
""";
		var (result, generated) = RunGenerator(Page("""
			<Grid>
				<Button Height="{StaticResource HeightBinding}" />
				<Button Width="1" />
			</Grid>
			"""), DefaultCodeBehind + application);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		var warning = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2026");
		Assert.Contains("\"Width\"", warning.GetMessage(), StringComparison.Ordinal);
		Assert.Contains(".SetValue(global::Microsoft.Maui.Controls.VisualElement.HeightProperty,", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Binding")]
	[InlineData("object")]
	public void SettingReadOnlyPropertyWithBindingExpression_WarnsOnlyForLiteral(string bindingType)
	{
		var codeBehind = $$"""
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;

			namespace Test;

			[XamlProcessing(XamlInflator.SourceGen)]
			public partial class TestPage : ContentPage
			{
				public TestPage() => InitializeComponent();
				public {{bindingType}} HeightBinding => new Binding("ActualHeight", BindingMode.OneWayToSource);
			}
			""";

		var (result, generated) = RunGenerator(Page("""
			<Grid>
				<Button Height="{this.HeightBinding}" Width="1" />
			</Grid>
			"""), codeBehind);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		var warning = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2026");
		Assert.Contains("\"Width\"", warning.GetMessage(), StringComparison.Ordinal);
		Assert.Contains(".SetValue(global::Microsoft.Maui.Controls.VisualElement.HeightProperty, this.HeightBinding);", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void SettingWritablePropertyWithoutClrSetterOfSourceControl_DoesNotEmitWarning()
	{
		// The CLR property is getter-only, but the BindableProperty itself is writable, so SetValue works at runtime
		var (result, _) = RunGenerator(Page("""<local:MyControl Level="3" />"""), CustomControlsCodeBehind);

		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIX2026");
	}

	[Theory]
	[InlineData("""<lib:LibraryControl Status="busy" />""", "LibraryControl")]
	[InlineData("""<lib:DerivedFromNested Status="busy" />""", "DerivedFromNested")] // BP declared on a nested base type
	public void SettingReadOnlyPropertyOfReferencedControl_EmitsWarning(string element, string type)
	{
		var result = RunGeneratorWithLibrary(element);

		var warning = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2026");
		Assert.Contains("\"Status\"", warning.GetMessage(), StringComparison.Ordinal);
		Assert.Contains(type, warning.GetMessage(), StringComparison.Ordinal);
	}

	[Fact]
	public void SettingReadOnlyPropertyOfCompilationReferencedControl_EmitsWarning()
	{
		var library = CreateMauiCompilation("TestLibrary").AddSyntaxTrees(CSharpSyntaxTree.ParseText(LibraryCode, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGeneratorWithLibrary("""<lib:LibraryControl Status="busy" />""", library.ToMetadataReference());

		var generatorResult = Assert.Single(result.Results);
		Assert.Null(generatorResult.Exception);
		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		var warning = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2026");
		Assert.Contains("\"Status\"", warning.GetMessage(), StringComparison.Ordinal);
		Assert.Contains(generatorResult.GeneratedSources,
			source => source.SourceText.ToString().Contains(".SetValue(global::TestLibrary.LibraryControl.StatusProperty,", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("""<lib:LibraryControl Level="3" />""")] // writable BP, get-only CLR property
	[InlineData("""<lib:LibraryControl Mode="3" />""")] // writable BP, internal CLR setter
	[InlineData("""<lib:LibraryControl Count="3" />""")] // read-only, but without a key field it can't be proven from metadata
	public void SettingPropertyOfReferencedControlNotProvablyReadOnly_DoesNotEmitWarning(string element)
	{
		var result = RunGeneratorWithLibrary(element);

		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIX2026");
	}

	[Fact]
	public void SettingWritablePropertyWithInternalClrSetter_DoesNotEmitWarning()
	{
		// LongPressGestureRecognizer.State has an internal CLR setter, but StateProperty is writable
		var (result, _) = RunGenerator(Page("""<Label><Label.GestureRecognizers><LongPressGestureRecognizer State="Started" /></Label.GestureRecognizers></Label>"""), DefaultCodeBehind);

		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIX2026");
	}

	[Fact]
	public void FrameworkReadOnlyBindableProperties_FollowKeyFieldConvention()
	{
		// The metadata check relies on read-only FooProperty fields being declared next to a FooPropertyKey field
		var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
		var properties = typeof(BindableObject).Assembly.GetTypes()
			.Where(t => !t.ContainsGenericParameters)
			.SelectMany(t => t.GetFields(flags))
			.Where(f => f.IsPublic && f.FieldType == typeof(BindableProperty) && f.Name.EndsWith("Property", StringComparison.Ordinal))
			.Select(f => (field: f, bp: (BindableProperty)f.GetValue(null)!))
			// Skip aliases of BPs declared on another type (e.g. VisualElement.NavigationProperty); those are not diagnosed
			.Where(p => p.bp.DeclaringType == p.field.DeclaringType)
			.ToList();
		var mismatches = properties
			.Where(p => p.bp.IsReadOnly != (p.field.DeclaringType!.GetField(p.field.Name + "Key", flags)?.FieldType == typeof(BindablePropertyKey)))
			.Select(p => $"{p.field.DeclaringType!.FullName}.{p.field.Name}")
			.ToList();

		Assert.Contains(properties, p => p.bp == VisualElement.HeightProperty);
		Assert.True(properties.Count(p => p.bp.IsReadOnly) > 10);
		Assert.Empty(mismatches);
	}

	[Theory]
	[InlineData("MAUIX2026")]
	[InlineData("2026")]
	public void SettingReadOnlyProperty_WithNoWarn_SuppressesWarning(string noWarn)
	{
		var (result, _) = RunGenerator(Page("""<Button Height="1" />"""), DefaultCodeBehind, noWarn: noWarn);

		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIX2026");
	}
}
