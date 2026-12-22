using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Xunit;
using static Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen.SourceGeneratorDriver;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class MissingStaticResourceTests
{
	const string WarningId = "MAUIG2065";
	const string Resource = """<Color x:Key="Accent">Red</Color>""";
	const string Reference = """<Label TextColor="{StaticResource Accent}" />""";
	const string PageCode = """
		using Microsoft.Maui.Controls;
		namespace Test;
		public partial class Page : ContentPage
		{
			public Page() => InitializeComponent();
		}
		""";
	const string AppCode = """

		public partial class App : Application
		{
			public App() => InitializeComponent();

			protected override Window CreateWindow(IActivationState? activationState) => new Window();
		}
		""";

	[Theory]
	[InlineData(Reference, 8)]
	[InlineData("""<Label><Label.TextColor><StaticResource Key="Accent" /></Label.TextColor></Label>""", 26)]
	public void MissingKeyReportsWarningAtReference(string content, int column)
	{
		var result = Run(File("Page.xaml", Page(content)));

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		var warning = Assert.Single(result.Diagnostics, d => d.Id == WarningId);
		Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
		Assert.Contains("Accent", warning.GetMessage(), StringComparison.Ordinal);
		var location = warning.Location.GetLineSpan();
		Assert.Equal("Page.xaml", location.Path);
		Assert.Equal(new LinePosition(1, column), location.StartLinePosition);
	}

	[Theory]
	[InlineData("net12.0-ios", true)]
	[InlineData("net12.0-android", false)]
	[InlineData("net12.0-macos", false)]
	[InlineData("net12.0", true)]
	public void OnlyChecksSelectedOnPlatformMarkup(string targetFramework, bool warns)
	{
		var file = File("Page.xaml", Page("""<Label TextColor="{OnPlatform Transparent, iOS={StaticResource Accent}}" />"""))
			with { TargetFramework = targetFramework };
		var result = Run(file);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		Assert.Equal(warns ? 1 : 0, result.Diagnostics.Count(d => d.Id == WarningId));
	}

	[Theory]
	[InlineData("<ContentPage.Resources>" + Resource + "</ContentPage.Resources>" + Reference)]
	[InlineData("""<Label TextColor="{StaticResource Accent}"><Label.Resources>""" + Resource + "</Label.Resources></Label>")]
	[InlineData("<ContentPage.Resources><ResourceDictionary><ResourceDictionary.MergedDictionaries><ResourceDictionary>"
		+ Resource + "</ResourceDictionary></ResourceDictionary.MergedDictionaries></ResourceDictionary></ContentPage.Resources>" + Reference)]
	public void KeyInLocalScopeDoesNotWarn(string content)
		=> AssertNoWarning(Run(File("Page.xaml", Page(content))));

	[Fact]
	public void SourceDictionaryEditUpdatesWarningWithoutChangingConsumerCode()
	{
		var page = File("Views/Page.xaml", Page(PageResources("""<ResourceDictionary Source="../Themes/Colors.xaml" />""")));
		var dictionary = File("Themes/Colors.xaml", Dictionary(Resource));
		var editedDictionary = File("Themes/Colors.xaml", Dictionary(""));
		var app = AppXaml();
		var (before, after) = RunGeneratorWithChanges<XamlGenerator>(Compilation(extraCode: AppCode),
			(driver, compilation) => (driver.ReplaceAdditionalText(dictionary.Text, editedDictionary.Text)
				.WithUpdatedAnalyzerConfigOptions(CreateAnalyzerConfigOptionsProvider(page, editedDictionary, app)), compilation),
			page, dictionary, app);

		AssertNoWarning(before);
		Assert.Single(after.Diagnostics, d => d.Id == WarningId);
		var beforePage = Assert.Single(before.Results.Single().GeneratedSources, IsInitializeComponent);
		var afterPage = Assert.Single(after.Results.Single().GeneratedSources, IsInitializeComponent);
		Assert.Equal(beforePage.SourceText.ToString(), afterPage.SourceText.ToString());
	}

	[Theory]
	[InlineData(Resource, false)]
	[InlineData("""<Color x:Key="Other">Red</Color>""", true)]
	public void SearchesApplicationResources(string content, bool warns)
	{
		var app = File("App.xaml", $$"""
			<Application xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" x:Class="Test.App">
				<Application.Resources>{{content}}</Application.Resources>
			</Application>
			""");
		var result = RunGenerator<XamlGenerator>(Compilation(extraCode: """

			public partial class App : Application
			{
				public App() => InitializeComponent();

				protected override Window CreateWindow(IActivationState? activationState) => new Window();
			}
			"""), [File("Page.xaml", Page(Reference)), app]);

		Assert.Equal(warns ? 1 : 0, result.Diagnostics.Count(d => d.Id == WarningId));
	}

	[Fact]
	public void LibraryWithoutApplicationXamlDoesNotWarn()
		=> AssertNoWarning(RunGenerator<XamlGenerator>(Compilation(), File("Page.xaml", Page(Reference))));

	[Fact]
	public void ApplicationXamlWithoutKeyWarns()
	{
		var result = RunGenerator<XamlGenerator>(Compilation(extraCode: AppCode), [File("Page.xaml", Page(Reference)), AppXaml()]);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		Assert.Single(result.Diagnostics, d => d.Id == WarningId);
	}

	[Fact]
	public void UnresolvedSourceDoesNotWarn()
	{
		var result = Run(File("Page.xaml", Page(PageResources("""<ResourceDictionary Source="Unknown.xaml" />"""))));
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == WarningId);
	}

	[Theory]
	[InlineData("""<Color x:Key="One" old:Key="Two">Red</Color>""", null)]
	[InlineData("""<OnPlatform x:Key="One" x:TypeArguments="Color" Default="{undeclared:Color}" />""", "net12.0-android")]
	[InlineData("""<OnPlatform x:Key="One" x:TypeArguments="Color"><On Platform="{x:Static x:String.Empty}" Value="Red" /></OnPlatform>""", "net12.0-android")]
	public void MalformedUnrelatedFileDoesNotStopMissingKeyDiagnostic(string content, string? targetFramework)
	{
		var malformed = File("Malformed.xaml", $$"""
			<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" xmlns:old="http://schemas.microsoft.com/winfx/2006/xaml">
				{{content}}
			</ResourceDictionary>
			""") with { TargetFramework = targetFramework };
		var result = RunGenerator<XamlGenerator>(Compilation(extraCode: AppCode), [File("Page.xaml", Page(Reference)), malformed, AppXaml()]);

		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "CS8785");
		Assert.Contains(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error &&
			d.Location.GetLineSpan().Path == "Malformed.xaml");
		Assert.Single(result.Diagnostics, d => d.Id == WarningId && d.Location.GetLineSpan().Path == "Page.xaml");
	}

	[Fact]
	public void CodePopulatedDictionaryDoesNotWarn()
	{
		var code = PageCode + """

			public sealed class CustomDictionary : ResourceDictionary
			{
				public CustomDictionary() => Add("Accent", Microsoft.Maui.Graphics.Colors.Red);
			}
			""";
		var result = RunGenerator<XamlGenerator>(Compilation(code),
			File("Page.xaml", Page(PageResources("<local:CustomDictionary />"))));
		AssertNoWarning(result);
	}

	[Fact]
	public void CodeBehindResourceDoesNotWarn()
	{
		var code = PageCode.Replace("=> InitializeComponent();", """
			{
				Resources.Add("Accent", Microsoft.Maui.Graphics.Colors.Red);
				InitializeComponent();
			}
			""", StringComparison.Ordinal);
		AssertNoWarning(RunGenerator<XamlGenerator>(Compilation(code), File("Page.xaml", Page(Reference))));
	}

	[Theory]
	[InlineData("model", "", true)]
	[InlineData("Theme.Apply(model)", "", false)]
	[InlineData("model", "protected override void OnBindingContextChanged() => Theme.Apply(BindingContext);", false)]
	public void BindingContextAssignmentOnlyHidesWarningsWhenItCanRunUserCode(string value, string callback, bool warns)
	{
		var code = PageCode.Replace("public Page() => InitializeComponent();", $$"""
			public Page(object model)
			{
				this.BindingContext = {{value}};
				InitializeComponent();
			}

			{{callback}}
			""", StringComparison.Ordinal) + """

			static class Theme
			{
				public static object Apply(object model)
				{
					Application.Current?.Resources.Add("Accent", Microsoft.Maui.Graphics.Colors.Red);
					return model;
				}
			}
			""";
		var result = RunGenerator<XamlGenerator>(Compilation(code, AppCode), [File("Page.xaml", Page(Reference)), AppXaml()]);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		Assert.Equal(warns ? 1 : 0, result.Diagnostics.Count(d => d.Id == WarningId));
	}

	[Fact]
	public void CodeOnlyApplicationDoesNotWarn()
	{
		var code = """

			public sealed class App : Application
			{
				public App() => Resources.Add("Accent", Microsoft.Maui.Graphics.Colors.Red);
			}
			""";
		AssertNoWarning(RunGenerator<XamlGenerator>(Compilation(extraCode: code), File("Page.xaml", Page(Reference))));
	}

	[Theory]
	[InlineData("return Theme.CreateWindow();", "", false)]
	[InlineData("return new Window(new AppShell());", "Theme.Apply();", false)]
	[InlineData("AppShell shell = new(); return new() { Page = shell };", "Theme.Apply();", false)]
	[InlineData("return new Window(new AppShell());", "", true)]
	[InlineData("return new(new AppShell());", "", true)]
	[InlineData("return new Window(new AppShell());", "", false, "=> Theme.Apply();")]
	[InlineData("return new Window(new AppShell());", "", false, "{ base.OnStart(); Theme.Apply(); }")]
	[InlineData("return new Window(new AppShell());", "", true, "=> base.OnStart();")]
	[InlineData("return new Window(new AppShell());", "", true, "{ base.OnStart(); }")]
	public void ApplicationStartupWarnsOnlyWhenResourceScopeIsKnown(string startup, string shellStartup, bool warns, string? onStart = null)
	{
		var app = File("App.xaml", """
			<Application xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" x:Class="Test.App" />
			""");
		var code = $$"""

			public partial class App : Application
			{
				public App() => InitializeComponent();

				protected override Window CreateWindow(IActivationState? activationState)
				{
					{{startup}}
				}

				{{(onStart is null ? "" : $"protected override void OnStart() {onStart}")}}
			}

			sealed partial class AppShell : Shell
			{
				public AppShell()
				{
					{{shellStartup}}
					InitializeComponent();
				}
			}

			static class Theme
			{
				public static Window CreateWindow()
				{
					Apply();
					return new Window(new Page());
				}

				public static void Apply() =>
					Application.Current?.Resources.Add("Accent", Microsoft.Maui.Graphics.Colors.Red);
			}
			""";

		var shell = File("AppShell.xaml", """
			<Shell xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				xmlns:local="clr-namespace:Test" x:Class="Test.AppShell">
				<ShellContent Title="Home" ContentTemplate="{DataTemplate local:Page}" Route="Home" />
			</Shell>
			""");
		var result = RunGenerator<XamlGenerator>(Compilation(extraCode: code), [File("Page.xaml", Page(Reference)), app, shell]);

		Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
		Assert.Equal(warns ? 1 : 0, result.Diagnostics.Count(d => d.Id == WarningId));
	}

	[Fact]
	public void InheritedCreateWindowCanSupplyResources()
	{
		var app = File("App.xaml", """
			<Application xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" x:Class="Test.App" />
			""");
		var code = """

			public partial class App : Application
			{
				public App() => InitializeComponent();
			}

			sealed class ThemeWindowCreator : IWindowCreator
			{
				public Window CreateWindow(Application app, IActivationState? activationState)
				{
					app.Resources.Add("Accent", Microsoft.Maui.Graphics.Colors.Red);
					return new Window(new Page());
				}
			}
			""";

		AssertNoWarning(RunGenerator<XamlGenerator>(Compilation(extraCode: code), [File("Page.xaml", Page(Reference)), app]));
	}

	[Fact]
	public void RuntimeInflatorAndSuppressedWarningDoNotWarn()
	{
		var file = File("Page.xaml", Page(Reference));
		AssertNoWarning(Run(file with { Inflator = "Runtime" }));
		AssertNoWarning(Run(file with { NoWarn = WarningId }));
	}

	static string Page(string content) => $$"""
		<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" xmlns:local="clr-namespace:Test" x:Class="Test.Page">
			{{content}}
		</ContentPage>
		""";

	static string PageResources(string merge) =>
		$"<ContentPage.Resources><ResourceDictionary><ResourceDictionary.MergedDictionaries>{merge}</ResourceDictionary.MergedDictionaries></ResourceDictionary></ContentPage.Resources>{Reference}";

	static string Dictionary(string content) => $$"""
		<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
			{{content}}
		</ResourceDictionary>
		""";

	static AdditionalFile AppXaml(string resources = "") => File("App.xaml", $$"""
		<Application xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" x:Class="Test.App">
			<Application.Resources>{{resources}}</Application.Resources>
		</Application>
		""");

	static AdditionalFile File(string path, string content) =>
		new(ToAdditionalText(path, content), "Xaml", path, path, $"Test.{path.Replace('/', '.')}", null, null);

	static Compilation Compilation(string code = PageCode, string extraCode = "") =>
		CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText("using Microsoft.Maui;\n" + code + extraCode,
			cancellationToken: TestContext.Current.CancellationToken));

	static GeneratorDriverRunResult Run(AdditionalFile file) => RunGenerator<XamlGenerator>(Compilation(extraCode: AppCode), [file, AppXaml()]);

	static bool IsInitializeComponent(GeneratedSourceResult source) => source.HintName == "Views_Page.xaml.xsg.cs";

	static void AssertNoWarning(GeneratorDriverRunResult result)
		=> Assert.DoesNotContain(result.Diagnostics, d => d.Id == WarningId || d.Severity == DiagnosticSeverity.Error);
}
