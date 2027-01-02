using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.Maui.Controls.SourceGen;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen.SourceGeneratorDriver;

namespace Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;

public class BindingDiagnosticsTests : SourceGenTestsBase
{
	private record AdditionalXamlFile(string Path, string Content, string? RelativePath = null, string? TargetPath = null, string? ManifestResourceName = null, string? TargetFramework = null, string? NoWarn = null)
		: AdditionalFile(Text: SourceGeneratorDriver.ToAdditionalText(Path, Content), Kind: "Xaml", RelativePath: RelativePath ?? Path, TargetPath: TargetPath, ManifestResourceName: ManifestResourceName, TargetFramework: TargetFramework, NoWarn: NoWarn);

	[Fact]
	public void BindingPropertyNotFound_ReportsCorrectDiagnostic()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:test="clr-namespace:Test"
	x:Class="Test.TestPage"
	x:DataType="test:ViewModel">
	<Label Text="{Binding NonExistentProperty}" />
</ContentPage>
""";

		var csharp =
"""
namespace Test;

public partial class TestPage : Microsoft.Maui.Controls.ContentPage { }

public class ViewModel 
{
	public string Name { get; set; }
}
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(csharp, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml), assertNoCompilationErrors: false);

		// Should have a diagnostic for property not found
		var diagnostic = result.Diagnostics.FirstOrDefault(d => d.Id == "MAUIG2045");
		Assert.NotNull(diagnostic);
		Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);

		var message = diagnostic.GetMessage();
		Assert.Contains("NonExistentProperty", message, System.StringComparison.Ordinal);
		Assert.Contains("ViewModel", message, System.StringComparison.Ordinal);
	}

	[Fact]
	public void BindingToRelayCommandGeneratedFromOnAsyncMethod_DoesNotReportPropertyNotFound()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:test="clr-namespace:Test"
	x:Class="Test.TestPage"
	x:DataType="test:ViewModel">
	<Button Command="{Binding SaveCommand}" />
</ContentPage>
""";

		var csharp = @"
namespace CommunityToolkit.Mvvm.Input
{
	[System.AttributeUsage(System.AttributeTargets.Method)]
	public class RelayCommandAttribute : System.Attribute { }
}

namespace Test
{
	public partial class TestPage : Microsoft.Maui.Controls.ContentPage { }

	public class ViewModel
	{
		[CommunityToolkit.Mvvm.Input.RelayCommand]
		private System.Threading.Tasks.Task OnSaveAsync() => System.Threading.Tasks.Task.CompletedTask;
	}
}
";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(csharp, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml), assertNoCompilationErrors: false);

		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2045");
	}

	[Fact]
	public void BindingIndexerNotClosed_ReportsCorrectDiagnostic()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:test="clr-namespace:Test"
	x:Class="Test.TestPage"
	x:DataType="test:ViewModel">
	<Label Text="{Binding Items[0}" />
</ContentPage>
""";

		var csharp =
"""
namespace Test;

public partial class TestPage : Microsoft.Maui.Controls.ContentPage { }

public class ViewModel 
{
	public string[] Items { get; set; }
}
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(csharp, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml), assertNoCompilationErrors: false);

		// Should have a diagnostic for indexer not closed
		var diagnostic = result.Diagnostics.FirstOrDefault(d => d.Id == "MAUIG2041");
		Assert.NotNull(diagnostic);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);

		var message = diagnostic.GetMessage();
		Assert.Contains("closing bracket", message, System.StringComparison.Ordinal);
	}

	[Fact]
	public void BindingIndexerEmpty_ReportsCorrectDiagnostic()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:test="clr-namespace:Test"
	x:Class="Test.TestPage"
	x:DataType="test:ViewModel">
	<Label Text="{Binding Items[]}" />
</ContentPage>
""";

		var csharp =
"""
namespace Test;

public partial class TestPage : Microsoft.Maui.Controls.ContentPage { }

public class ViewModel 
{
	public string[] Items { get; set; }
}
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(csharp, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml), assertNoCompilationErrors: false);

		// Should have a diagnostic for indexer empty
		var diagnostic = result.Diagnostics.FirstOrDefault(d => d.Id == "MAUIG2042");
		Assert.NotNull(diagnostic);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);

		var message = diagnostic.GetMessage();
		Assert.Contains("did not contain arguments", message, System.StringComparison.Ordinal);
	}

	[Fact]
	public void DuplicateXName_ReportsCorrectDiagnostic()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<StackLayout>
		<Label x:Name="MyLabel" Text="First"/>
		<Label x:Name="MyLabel" Text="Second"/>
	</StackLayout>
</ContentPage>
""";

		var compilation = CreateMauiCompilation();
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml), assertNoCompilationErrors: false);

		// Should have a diagnostic for duplicate name
		var diagnostic = result.Diagnostics.FirstOrDefault(d => d.Id == "MAUIG2064");
		Assert.NotNull(diagnostic);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);

		var message = diagnostic.GetMessage();
		Assert.Contains("MyLabel", message, System.StringComparison.Ordinal);
		Assert.Contains("already exists", message, System.StringComparison.Ordinal);
	}

	[Fact]
	public void BindingWithXDataTypeFromOuterScope_ReportsWarning()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:test="clr-namespace:Test"
	x:Class="Test.TestPage"
	x:DataType="test:ViewModel">
	<ContentPage.Resources>
		<DataTemplate x:Key="MyTemplate">
			<Label Text="{Binding Name}" />
		</DataTemplate>
	</ContentPage.Resources>
</ContentPage>
""";

		var csharp =
"""
namespace Test;

public partial class TestPage : Microsoft.Maui.Controls.ContentPage { }

public class ViewModel 
{
	public string Name { get; set; }
}
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(csharp, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml), assertNoCompilationErrors: false);

		// Should have a warning for x:DataType from outer scope
		var diagnostic = result.Diagnostics.FirstOrDefault(d => d.Id == "MAUIG2024");
		Assert.NotNull(diagnostic);
		Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
	}

	[Fact]
	public void BindingWithXReferenceSourceInDataTemplate_DoesNotReportFalsePositive()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:test="clr-namespace:Test"
	x:Class="Test.TestPage"
	x:Name="PageRoot"
	x:DataType="test:ViewModel">
	<CollectionView ItemsSource="{Binding Items}">
		<CollectionView.ItemTemplate>
			<DataTemplate x:DataType="test:ItemModel">
				<Button Text="{Binding Name}"
						Command="{Binding Source={x:Reference PageRoot}, Path=BindingContext.SelectItemCommand}"
						CommandParameter="{Binding .}" />
			</DataTemplate>
		</CollectionView.ItemTemplate>
	</CollectionView>
</ContentPage>
""";

		var csharp =
"""
namespace Test;

public partial class TestPage : Microsoft.Maui.Controls.ContentPage { }

public class ViewModel
{
	public System.Collections.Generic.List<ItemModel> Items { get; set; }
	public Microsoft.Maui.Controls.Command SelectItemCommand { get; set; }
}

public class ItemModel
{
	public string Name { get; set; }
}
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(csharp, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml), assertNoCompilationErrors: false);

		// x:Reference resolves to ContentPage; BindingContext is 'object', so SelectItemCommand
		// can't be resolved statically. MAUIG2045 is suppressed for x:Reference bindings.
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2045" && d.GetMessage().Contains("ItemModel", StringComparison.Ordinal));
	}

	[Fact]
	public void BindingWithXReferenceToNonRootElement_ResolvesCorrectType()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:test="clr-namespace:Test"
	x:Class="Test.TestPage"
	x:DataType="test:ViewModel">
	<StackLayout>
		<Label x:Name="StatusLabel" Text="Ready" />
		<CollectionView ItemsSource="{Binding Items}">
			<CollectionView.ItemTemplate>
				<DataTemplate x:DataType="test:ItemModel">
					<Label Text="{Binding Source={x:Reference StatusLabel}, Path=Text}" />
				</DataTemplate>
			</CollectionView.ItemTemplate>
		</CollectionView>
	</StackLayout>
</ContentPage>
""";

		var csharp =
"""
namespace Test;

public partial class TestPage : Microsoft.Maui.Controls.ContentPage { }

public class ViewModel
{
	public System.Collections.Generic.List<ItemModel> Items { get; set; }
}

public class ItemModel
{
	public string Name { get; set; }
}
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(csharp, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml), assertNoCompilationErrors: false);

		// Path=Text resolves against Label (the x:Reference target), not ItemModel (x:DataType).
		// Label.Text exists, so there should be no MAUIG2045 at all.
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2045");
	}

	[Theory]
	[InlineData("NumberOfTapRequired", true)]
	[InlineData("NumberOfTapsRequired", false)]
	[InlineData("BindingContext.DisplayName", false)]
	public void BindingWithXReferenceToSealedSource_ReportsOnlyMissingDirectProperty(string path, bool shouldWarn)
	{
		var xaml = $$$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TestPage">
				<Label Text="{Binding {{{path}}}, Source={x:Reference Tap}}">
					<Label.GestureRecognizers>
						<TapGestureRecognizer x:Name="Tap" />
					</Label.GestureRecognizers>
				</Label>
			</ContentPage>
			""";
		const string csharp = """
			namespace Test;
			public partial class TestPage : Microsoft.Maui.Controls.ContentPage { }
			""";
		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(csharp, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml));

		if (!shouldWarn)
		{
			Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2045");
			return;
		}

		var diagnostic = Assert.Single(result.Diagnostics, d => d.Id == "MAUIG2045");
		Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
		Assert.Contains(path, diagnostic.GetMessage(), StringComparison.Ordinal);
		Assert.Contains("TapGestureRecognizer", diagnostic.GetMessage(), StringComparison.Ordinal);
	}

	[Fact]
	public void BindingWithRelativeSourceAncestorTypeInvalidPath_ReportsPropertyNotFound()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:test="clr-namespace:Test"
	x:Class="Test.TestPage"
	x:DataType="test:ViewModel">
	<ContentPage.Resources>
		<DataTemplate x:Key="MyTemplate">
			<Label Text="{Binding Source={RelativeSource AncestorType={x:Type test:TestPage}}, Path=NonExistentProperty}" />
		</DataTemplate>
	</ContentPage.Resources>
</ContentPage>
""";

		var csharp =
"""
namespace Test;

public sealed partial class TestPage : Microsoft.Maui.Controls.ContentPage { }

public class ViewModel
{
	public string Name { get; set; }
}
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(csharp, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml), assertNoCompilationErrors: false);

		// AncestorType=TestPage is sealed, so no derived runtime ancestor can exist — the path is
		// provably wrong on that type, so MAUIG2045 must fire, consistent with x:DataType binding
		// behavior.
		var diagnostic = result.Diagnostics.FirstOrDefault(d => d.Id == "MAUIG2045");
		Assert.NotNull(diagnostic);
		Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);

		var message = diagnostic.GetMessage();
		Assert.Contains("NonExistentProperty", message, System.StringComparison.Ordinal);
		Assert.Contains("TestPage", message, System.StringComparison.Ordinal);
	}

	[Fact]
	public void BindingWithRelativeSourceAncestorTypeMatchingIssue36818Repro_SuppressesPropertyNotFound()
	{
		// XAML root is `BasePage : ContentPage`, and `BasePage` declares `SelectedItem`.
		// The binding declares AncestorType={x:Type ContentPage} (the framework base type, not the
		// derived BasePage). At runtime the resolved ancestor is the BasePage instance, so the
		// binding is valid — MAUIG2045 must NOT fire, since ContentPage is unsealed and BasePage (a
		// real derived type present in this same compilation) legitimately supplies SelectedItem.
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<views:BasePage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:views="clr-namespace:Test.Views"
	xmlns:test="clr-namespace:Test"
	x:Class="Test.Views.ControlsPage"
	x:DataType="test:ViewModel">
	<ContentView>
		<CollectionView SelectedItem="{Binding SelectedItem, Source={RelativeSource AncestorType={x:Type ContentPage}}, Mode=TwoWay}" />
	</ContentView>
</views:BasePage>
""";

		var csharp =
"""
using System.Windows.Input;

namespace Test.Views;

public partial class BasePage : Microsoft.Maui.Controls.ContentPage
{
	public static readonly Microsoft.Maui.Controls.BindableProperty SelectedItemProperty =
		Microsoft.Maui.Controls.BindableProperty.Create(nameof(SelectedItem), typeof(object), typeof(BasePage));

	public object SelectedItem
	{
		get => GetValue(SelectedItemProperty);
		set => SetValue(SelectedItemProperty, value);
	}

	public ICommand NavigateCommand { get; set; }
}

namespace Test;

public class ViewModel
{
	public string Name { get; set; }
}
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(csharp, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("ControlsPage.xaml", xaml), assertNoCompilationErrors: false);

		// ContentPage (the declared AncestorType) is unsealed and does not declare SelectedItem, but
		// the real derived type BasePage does — MAUIG2045 must be suppressed.
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2045");
	}

	[Fact]
	public void BindingWithRelativeSourceUnresolvedAncestorTypeInvalidPath_SuppressesPropertyNotFound()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:test="clr-namespace:Test"
	x:Class="Test.TestPage"
	x:DataType="test:ViewModel">
	<ContentPage.Resources>
		<DataTemplate x:Key="MyTemplate">
			<Label Text="{Binding Source={RelativeSource AncestorType=NonExistentAncestorType}, Path=NonExistentProperty}" />
		</DataTemplate>
	</ContentPage.Resources>
</ContentPage>
""";

		var csharp =
"""
namespace Test;

public partial class TestPage : Microsoft.Maui.Controls.ContentPage { }

public class ViewModel
{
	public string Name { get; set; }
}
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(csharp, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml), assertNoCompilationErrors: false);

		// AncestorType="NonExistentAncestorType" cannot be resolved to a type, so no type inference
		// was possible for this binding — MAUIG2045 must stay suppressed even though Path is invalid,
		// since this binding was never compiled before (it always fell back to runtime Binding).
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2045");
	}

	[Fact]
	public void BindingIndexerTypeUnsupported_ReportsCorrectDiagnostic()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:test="clr-namespace:Test"
	x:Class="Test.TestPage"
	x:DataType="test:ViewModel">
	<Label Text="{Binding User[0]}" />
</ContentPage>
""";

		var csharp =
"""
namespace Test;

public partial class TestPage : Microsoft.Maui.Controls.ContentPage { }

public class ViewModel 
{
	public User User { get; set; }
}

public class User
{
	public string Name { get; set; }
}
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(csharp, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml), assertNoCompilationErrors: false);

		// Should have a diagnostic for unsupported indexer type
		var diagnostic = result.Diagnostics.FirstOrDefault(d => d.Id == "MAUIG2043");
		Assert.NotNull(diagnostic);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
	}

	// https://github.com/dotnet/maui/issues/26649
	[Theory]
	[InlineData("Editor", "SomeText", "TwoWay", "TwoWay")]
	[InlineData("Editor", "SomeText", "OneWayToSource", "OneWayToSource")]
	[InlineData("Editor", "ReadOnlyText", "TwoWay", "TwoWay")]
	[InlineData("Editor", "InitText", "TwoWay", "TwoWay")]
	[InlineData("Editor", "User.Name", "TwoWay", "TwoWay")]
	[InlineData("Label", "SomeText", "TwoWay", "TwoWay")]
	[InlineData("Editor", "SomeText", null, "TwoWay (default for Editor.Text)")]
	[InlineData("Editor", "SomeText", "Default", "TwoWay (default for Editor.Text)")]
	[InlineData("Entry", "ReadOnlyText", null, "TwoWay (default for Entry.Text)")]
	[InlineData("test:TwoWayControl", "SomeText", null, "TwoWay (default for TwoWayControl.Text)")]
	[InlineData("test:NamedTwoWayControl", "SomeText", null, "TwoWay (default for NamedTwoWayControl.Text)")]
	[InlineData("Editor", "SomeText", "OneWay", null)]
	[InlineData("Editor", "SomeText", "OneTime", null)]
	[InlineData("Label", "SomeText", null, null)]
	[InlineData("Label", "SomeText", "Default", null)]
	[InlineData("test:ReadOnlyControl", "SomeText", null, "OneWayToSource (default for ReadOnlyControl.Text)")]
	[InlineData("test:OneWayControl", "SomeText", null, null)]
	[InlineData("Editor", "WritableText", "TwoWay", null)]
	[InlineData("Editor", "WritableText", null, null)]
	[InlineData("Editor", ".", "TwoWay", null)]
	[InlineData("Editor", "User.Email", "OneWayToSource", null)]
	public void BindingToSourceWithoutPublicSetter_ReportsDiagnostic(string element, string path, string? mode, string? expectedMode)
	{
		var modeAttribute = mode is null ? "" : $", Mode={mode}";
		var xaml =
$"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:test="clr-namespace:Test"
	x:Class="Test.TestPage"
	x:DataType="test:ViewModel">
	<{element} Text="{"{"}Binding {path}{modeAttribute}{"}"}" />
</ContentPage>
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(NotWritableSourceCode, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml), assertNoCompilationErrors: false);

		var diagnostics = result.Diagnostics.Where(d => d.Id == "MAUIG2046").ToArray();
		if (expectedMode is null)
		{
			Assert.Empty(diagnostics);
			return;
		}

		var diagnostic = Assert.Single(diagnostics);
		Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
		Assert.Equal($"Binding: \"{path}\" on \"global::Test.ViewModel\" has no public set accessor usable after initialization, so the {expectedMode} binding cannot update the source. Set Mode=OneWay, or provide a public set accessor (not an init accessor).", diagnostic.GetMessage());
		Assert.Equal(8, diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1);
	}

	[Theory]
	[InlineData("", "TwoWay (default for Slider.Value)")]
	[InlineData(" Mode=\"\"", "TwoWay (default for Slider.Value)")]
	[InlineData(" Mode=\" TwoWay \"", "TwoWay")]
	[InlineData(" Mode=\" OneWayToSource \"", "OneWayToSource")]
	[InlineData(" Mode=\" Default \"", "TwoWay (default for Slider.Value)")]
	[InlineData(" Mode=\" OneWay \"", null)]
	public void BindingToSourceWithoutPublicSetter_ReportsDiagnosticForPropertyElement(string modeAttribute, string? expectedMode)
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
	<Slider>
		<Slider.Value>
			<Binding Path="Progress"{{modeAttribute}} />
		</Slider.Value>
	</Slider>
</ContentPage>
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(NotWritableSourceCode, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml));

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		if (expectedMode is not null)
			Assert.Contains($"the {expectedMode} binding", Assert.Single(result.Diagnostics, d => d.Id == "MAUIG2046").GetMessage(), StringComparison.Ordinal);
		else
			Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2046");
	}

	[Fact]
	public void BindingToSourceWithoutPublicSetter_ExternalPropertyDefaultIsUnknown()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:test="clr-namespace:Test"
             xmlns:external="clr-namespace:External;assembly=ExternalControls"
             x:Class="Test.TestPage" x:DataType="test:ViewModel">
	<external:CustomView Text="{Binding ReadOnlyText}" />
</ContentPage>
""";
		const string externalCode =
"""
using Microsoft.Maui.Controls;

namespace External;

public class CustomView : View
{
	public static readonly BindableProperty TextProperty = BindableProperty.Create(nameof(Text), typeof(string), typeof(CustomView));
	public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
}
""";
		var cancellationToken = TestContext.Current.CancellationToken;
		var externalCompilation = CreateMauiCompilation("ExternalControls")
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(externalCode, cancellationToken: cancellationToken));
		var compilation = CreateMauiCompilation()
			.AddReferences(externalCompilation.ToMetadataReference())
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(NotWritableSourceCode, cancellationToken: cancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml));

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error || d.Id == "MAUIG2046");
		Assert.Contains(result.GeneratedTrees, tree => tree.ToString().Contains("CreateTypedBindingFrom_", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("Label", " Mode=\"TwoWay\"", "", false, "TwoWay (inherited from MultiBinding)")]
	[InlineData("Label", " Mode=\"TwoWay\"", " Mode=\"\"", false, "TwoWay (inherited from MultiBinding)")]
	[InlineData("Entry", " Mode=\"\"", "", false, "TwoWay (default for Entry.Text)")]
	[InlineData("Label", " Mode=\"\"", " Mode=\"\"", false, null)]
	[InlineData("Label", "", " Mode=\"Default\"", false, null)]
	[InlineData("Entry", "", " Mode=\"Default\"", true, "TwoWay (default for Entry.Text)")]
	[InlineData("Entry", " Mode=\"OneWay\"", "", false, null)]
	[InlineData("Label", " Mode=\"TwoWay\"", " Mode=\"OneWay\"", true, null)]
	[InlineData("Label", " Mode=\" TwoWay \"", " Mode=\" Default \"", false, "TwoWay (inherited from MultiBinding)")]
	[InlineData("Label", " Mode=\" OneWayToSource \"", "", false, "OneWayToSource (inherited from MultiBinding)")]
	[InlineData("Entry", " Mode=\" Default \"", "", false, "TwoWay (default for Entry.Text)")]
	[InlineData("Entry", " Mode=\" OneWay \"", "", false, null)]
	public void BindingToSourceWithoutPublicSetter_MultiBindingUsesEffectiveMode(
		string target, string outerMode, string childMode, bool explicitCollection, string? expectedMode)
	{
		var child = $"<Binding Path=\"ReadOnlyText\" x:DataType=\"test:ViewModel\"{childMode} />";
		var children = explicitCollection ? $"<MultiBinding.Bindings>{child}{child}</MultiBinding.Bindings>" : child;
		var xaml =
$$"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:test="clr-namespace:Test"
             x:Class="Test.TestPage">
	<{{target}}>
		<{{target}}.Text>
			<MultiBinding Converter="{test:TextConverter}"{{outerMode}}>
				{{children}}
			</MultiBinding>
		</{{target}}.Text>
	</{{target}}>
</ContentPage>
""";
		const string converterCode =
"""
public class TextConverter : IMultiValueConverter
{
	public object Convert(object[] values, System.Type targetType, object parameter, System.Globalization.CultureInfo culture) => values[0];
	public object[] ConvertBack(object value, System.Type[] targetTypes, object parameter, System.Globalization.CultureInfo culture) => [value];
}
""";
		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(NotWritableSourceCode + "\n" + converterCode, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml));

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		var diagnostics = result.Diagnostics.Where(d => d.Id == "MAUIG2046").ToArray();
		Assert.Equal(expectedMode is null ? 0 : explicitCollection ? 2 : 1, diagnostics.Length);
		if (expectedMode is not null)
			Assert.All(diagnostics, d => Assert.Contains(expectedMode, d.GetMessage(), StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("Entry", false, true)]
	[InlineData("Label", false, false)]
	[InlineData("Entry", true, true)]
	[InlineData("Label", true, false)]
	[InlineData("Entry", true, false, " Mode=\"OneWay\"")]
	public void BindingToSourceWithoutPublicSetter_UsesSetterProperty(string target, bool implicitValue, bool expectsWarning, string modeAttribute = "")
	{
		var setter = implicitValue
			? $$"""<Setter Property="Text"><Binding Path="ReadOnlyText" x:DataType="test:ViewModel"{{modeAttribute}} /></Setter>"""
			: """<Setter Property="Text" Value="{Binding ReadOnlyText, x:DataType=test:ViewModel}" />""";
		var xaml =
$$"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:test="clr-namespace:Test"
             x:Class="Test.TestPage">
	<ContentPage.Resources>
		<Style TargetType="{{target}}">
			{{setter}}
		</Style>
	</ContentPage.Resources>
</ContentPage>
""";
		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(NotWritableSourceCode, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml));

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		if (expectsWarning)
			Assert.Contains("TwoWay (default for Entry.Text)", Assert.Single(result.Diagnostics, d => d.Id == "MAUIG2046").GetMessage(), StringComparison.Ordinal);
		else
			Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2046");
	}

	[Fact]
	public void BindingToSourceWithoutPublicSetter_UsesBindableContentProperty()
	{
		const string xaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:test="clr-namespace:Test"
             x:Class="Test.TestPage" x:DataType="test:ViewModel">
	<test:TwoWayControl>
		<Binding Path="ReadOnlyText" />
	</test:TwoWayControl>
</ContentPage>
""";
		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(NotWritableSourceCode, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml));

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		var diagnostic = Assert.Single(result.Diagnostics, d => d.Id == "MAUIG2046");
		Assert.Contains("TwoWay (default for TwoWayControl.Text)", diagnostic.GetMessage(), StringComparison.Ordinal);
	}

	const string NotWritableSourceCode =
"""
using Microsoft.Maui.Controls;

namespace Test;

public partial class TestPage : ContentPage { }

public class ViewModel
{
	public string SomeText { get; private set; } = string.Empty;
	public string ReadOnlyText => string.Empty;
	public string InitText { get; init; } = string.Empty;
	public string WritableText { get; set; } = string.Empty;
	public double Progress { get; private set; }
	public User User { get; } = new User();
}

public class User
{
	public string Name { get; internal set; } = string.Empty;
	public string Email { get; set; } = string.Empty;
}

[ContentProperty(nameof(Text))]
public class TwoWayControl : View
{
	public static readonly BindableProperty TextProperty = BindableProperty.Create(nameof(Text), typeof(string), typeof(TwoWayControl), null, BindingMode.TwoWay);
	public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
}

public class NamedTwoWayControl : View
{
	public static readonly BindableProperty TextProperty = BindableProperty.Create(nameof(Text), typeof(string), typeof(NamedTwoWayControl), defaultBindingMode: BindingMode.TwoWay);
	public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
}

public class ReadOnlyControl : View
{
	static readonly BindablePropertyKey TextPropertyKey = BindableProperty.CreateReadOnly(nameof(Text), typeof(string), typeof(ReadOnlyControl), null);
	public static readonly BindableProperty TextProperty = TextPropertyKey.BindableProperty;
	public string Text => (string)GetValue(TextProperty);
}

public class OneWayControl : View
{
	public static readonly BindableProperty TextProperty = BindableProperty.Create(nameof(Text), typeof(string), typeof(OneWayControl));
	public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
}
""";

	[Fact]
	public void BindingToSourceWithoutPublicSetter_RespectsNoWarn()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:test="clr-namespace:Test"
	x:Class="Test.TestPage"
	x:DataType="test:ViewModel">
	<Editor Text="{Binding SomeText, Mode=TwoWay}" />
</ContentPage>
""";

		var csharp =
"""
namespace Test;

public partial class TestPage : Microsoft.Maui.Controls.ContentPage { }

public class ViewModel
{
	public string SomeText { get; private set; } = string.Empty;
}
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(csharp, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml, NoWarn: "MAUIG2046"), assertNoCompilationErrors: false);

		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIG2046");
	}
}
