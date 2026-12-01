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
	[InlineData("SomeText", "TwoWay", true)]
	[InlineData("SomeText", "OneWayToSource", true)]
	[InlineData("ReadOnlyText", "TwoWay", true)]
	[InlineData("InitText", "TwoWay", true)]
	[InlineData("User.Name", "TwoWay", true)]
	[InlineData("SomeText", "OneWay", false)]
	[InlineData("SomeText", "OneTime", false)]
	[InlineData("SomeText", "Default", false)]
	[InlineData("SomeText", null, false)]
	[InlineData("WritableText", "TwoWay", false)]
	[InlineData(".", "TwoWay", false)]
	[InlineData("User.Email", "OneWayToSource", false)]
	public void BindingToSourceWithoutPublicSetter_ReportsDiagnostic(string path, string? mode, bool expectDiagnostic)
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
	<Editor Text="{"{"}Binding {path}{modeAttribute}{"}"}" />
</ContentPage>
""";

		var csharp =
"""
namespace Test;

public partial class TestPage : Microsoft.Maui.Controls.ContentPage { }

public class ViewModel
{
	public string SomeText { get; private set; } = string.Empty;
	public string ReadOnlyText => string.Empty;
	public string InitText { get; init; } = string.Empty;
	public string WritableText { get; set; } = string.Empty;
	public User User { get; } = new User();
}

public class User
{
	public string Name { get; internal set; } = string.Empty;
	public string Email { get; set; } = string.Empty;
}
""";

		var compilation = CreateMauiCompilation()
			.AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(csharp, cancellationToken: TestContext.Current.CancellationToken));
		var result = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("Test.xaml", xaml), assertNoCompilationErrors: false);

		var diagnostics = result.Diagnostics.Where(d => d.Id == "MAUIG2046").ToArray();
		if (!expectDiagnostic)
		{
			Assert.Empty(diagnostics);
			return;
		}

		var diagnostic = Assert.Single(diagnostics);
		Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
		var message = diagnostic.GetMessage();
		Assert.Contains(path, message, StringComparison.Ordinal);
		Assert.Contains("Test.ViewModel", message, StringComparison.Ordinal);
		Assert.Contains(mode!, message, StringComparison.Ordinal);
		Assert.Equal(8, diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1);
	}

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
