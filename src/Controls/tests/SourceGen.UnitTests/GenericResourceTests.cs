using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen.SourceGeneratorDriver;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

[CollectionDefinition(nameof(GenericResourceTests), DisableParallelization = true)]
public class GenericResourceTestsCollection;

[Collection(nameof(GenericResourceTests))]
public class GenericResourceTests : SourceGenTestsBase
{
	const string GenericResolved = "global::Microsoft.Maui.Controls.Xaml.Internals.StaticResourceResolver.TryResolveGeneric(";

	const string GenericXaml =
"""
<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
					xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
	<Color x:Key="Primary">#512BD4</Color>
	<x:Double x:Key="HeadlineSize">32</x:Double>
	<Style x:Key="Headline" TargetType="Label">
		<Setter Property="FontSize" Value="{StaticResource HeadlineSize}" />
	</Style>
</ResourceDictionary>
""";

	const string MainPageXaml =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			 x:Class="TestApp.MainPage">
	<Label TextColor="{StaticResource Primary}" Style="{StaticResource Headline}" />
</ContentPage>
""";

	const string AppCode =
"""
using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace TestApp
{
	public partial class App : Application
	{
		public static void Main() { }

		public App() => InitializeComponent();

		protected override Window CreateWindow(IActivationState? activationState) => new Window();
	}

	public partial class MainPage : ContentPage
	{
		public MainPage() => InitializeComponent();
	}
}
""";

	static string AppXaml(string resources = "") =>
$"""
<Application xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			 x:Class="TestApp.App">
	<Application.Resources>
		<ResourceDictionary>
{resources}
		</ResourceDictionary>
	</Application.Resources>
</Application>
""";

	sealed record Run(Dictionary<string, string> Sources, Diagnostic[] Diagnostics)
	{
		public string Source(string fileName) => Sources.Single(kvp => kvp.Key.StartsWith(Path.GetFileNameWithoutExtension(fileName) + ".xaml.xsg", StringComparison.Ordinal)).Value;

		public string? Registration => Sources.TryGetValue("GenericResources.xsg.cs", out var source) ? source : null;

		public Diagnostic[] WithId(string id) => Diagnostics.Where(d => d.Id == id).ToArray();
	}

	static Run Generate(string code, bool? genericResourceResolution = null, params (string RelativePath, string Xaml, bool? Generic)[] files)
		=> Generate(CreateAppCompilation(code), genericResourceResolution, files);

	static Compilation CreateAppCompilation(string code)
		=> CreateMauiCompilation(outputKind: OutputKind.ConsoleApplication)
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));

	internal static void ResetGenericResourceRegistry()
		=> typeof(Internals.GenericResourceRegistry).GetMethod("ResetForTests", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);

	static Run Generate(Compilation compilation, bool? genericResourceResolution, params (string RelativePath, string Xaml, bool? Generic)[] files)
	{
		var additionalFiles = files.Select(f => new AdditionalFile(
			Text: ToAdditionalText(Path.Combine(Environment.CurrentDirectory, f.RelativePath), f.Xaml),
			Kind: "Xaml",
			RelativePath: f.RelativePath,
			TargetPath: null,
			ManifestResourceName: $"{compilation.AssemblyName}.{f.RelativePath.Replace('/', '.')}",
			TargetFramework: null,
			NoWarn: null,
			Generic: f.Generic,
			GenericResourceResolution: genericResourceResolution)).ToArray();

		var result = RunGenerator<XamlGenerator>(compilation, additionalFiles).Results.Single();
		Assert.Null(result.Exception);
		return new Run(
			result.GeneratedSources.ToDictionary(s => s.HintName, s => s.SourceText.ToString()),
			result.Diagnostics.ToArray());
	}

	static Run Generate(string code, string appXaml, bool? genericResourceResolution = null)
		=> Generate(code, genericResourceResolution,
			("Themes/Generic.xaml", GenericXaml, null),
			("App.xaml", appXaml, null),
			("MainPage.xaml", MainPageXaml, null));

	[Fact]
	public void GenericResourcesAreResolvedAtBuildTime()
	{
		var run = Generate(AppCode, AppXaml());

		var page = run.Source("MainPage.xaml");
		Assert.Contains($"{GenericResolved}\"Primary\", [", page, StringComparison.Ordinal);
		Assert.Contains($"{GenericResolved}\"Headline\", [", page, StringComparison.Ordinal);
		Assert.Empty(run.Diagnostics);

		var registration = run.Registration;
		Assert.NotNull(registration);
		Assert.Contains("[assembly: global::Microsoft.Maui.Controls.Xaml.GenericResourcesAttribute(typeof(global::__XamlGeneratedCode__.__Type", registration, StringComparison.Ordinal);
		Assert.Contains("[global::System.Runtime.CompilerServices.ModuleInitializer]", registration, StringComparison.Ordinal);
		Assert.Contains("isApplication: true", registration, StringComparison.Ordinal);
	}

	[Fact]
	public void AppHostWithoutLocalApplicationRegistersApplicationDictionaryWithoutShortcut()
	{
		var compilation = CreateAppCompilation("public static class Program { public static void Main() { } }");
		var run = Generate(compilation, null, ("Themes/Generic.xaml", GenericXaml, null));

		Assert.Contains("isApplication: true", run.Registration, StringComparison.Ordinal);
		Assert.Empty(run.Diagnostics);
	}

	[Fact]
	public void SharedMauiAppRegistersApplicationDictionaryWithoutShortcut()
	{
		const string configuration = """
			namespace TestApp
			{
				using Microsoft.Maui.Controls.Hosting;

				public static class MauiProgramExtensions
				{
					public static Microsoft.Maui.Hosting.MauiAppBuilder UseSharedMauiApp(this Microsoft.Maui.Hosting.MauiAppBuilder builder)
						=> builder.UseMauiApp<App>();
				}
			}
			""";
		var compilation = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(AppCode + configuration,
			cancellationToken: TestContext.Current.CancellationToken));
		var run = Generate(compilation, null,
			("Themes/Generic.xaml", GenericXaml, null),
			("App.xaml", AppXaml(), null),
			("MainPage.xaml", MainPageXaml, null));

		Assert.Contains("isApplication: true", run.Registration, StringComparison.Ordinal);
		Assert.DoesNotContain(GenericResolved, run.Source("MainPage.xaml"), StringComparison.Ordinal);
		Assert.Empty(run.Diagnostics);
	}

	[Fact]
	public void ApplicationResourceTakesPrecedence()
	{
		var run = Generate(AppCode, AppXaml("""<Color x:Key="Primary">Red</Color>"""));

		var page = run.Source("MainPage.xaml");
		Assert.DoesNotContain($"{GenericResolved}\"Primary\",", page, StringComparison.Ordinal);
		Assert.Contains("StaticResourceResolver.Resolve(\"Primary\"", page, StringComparison.Ordinal);
		Assert.Contains($"{GenericResolved}\"Headline\",", page, StringComparison.Ordinal);

		var shadowed = Assert.Single(run.WithId("MAUIX2031"));
		Assert.Contains("'Primary'", shadowed.GetMessage(), StringComparison.Ordinal);
		Assert.EndsWith("App.xaml", shadowed.Location.GetLineSpan().Path, StringComparison.Ordinal);
	}

	[Fact]
	public void PageWithMergedResourcesKeepsRuntimeLookup()
	{
		var page = MainPageXaml.Replace("<Label TextColor", """
			<ContentPage.Resources>
			    <ResourceDictionary>
			        <ResourceDictionary.MergedDictionaries>
			            <ResourceDictionary>
			                <Color x:Key="Primary">Red</Color>
			            </ResourceDictionary>
			        </ResourceDictionary.MergedDictionaries>
			    </ResourceDictionary>
			</ContentPage.Resources>
			<Label TextColor
			""", StringComparison.Ordinal);
		var run = Generate(AppCode, null, ("Themes/Generic.xaml", GenericXaml, null), ("App.xaml", AppXaml(), null), ("MainPage.xaml", page, null));

		Assert.DoesNotContain($"{GenericResolved}\"Primary\",", run.Source("MainPage.xaml"), StringComparison.Ordinal);
		Assert.Contains("StaticResourceResolver.Resolve(\"Primary\"", run.Source("MainPage.xaml"), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Resources/Styles/Colors.xaml")]
	[InlineData("Resources/Styles/Colors.xaml#Colors")]
	[InlineData("/Resources/Styles/Colors.xaml;assembly=SourceGeneratorDriver.Generated")]
	public void ResourcesOfMergedApplicationDictionariesTakePrecedence(string source)
	{
		const string colors =
"""
<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
					xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
	<Color x:Key="Primary">Red</Color>
</ResourceDictionary>
""";
		var appXaml = AppXaml(
$"""
			<ResourceDictionary.MergedDictionaries>
				<ResourceDictionary Source="{source}" />
			</ResourceDictionary.MergedDictionaries>
""");
		var run = Generate(AppCode, null,
			("Themes/Generic.xaml", GenericXaml, null),
			("App.xaml", appXaml, null),
			("Resources/Styles/Colors.xaml", colors, null),
			("MainPage.xaml", MainPageXaml, null));

		var page = run.Source("MainPage.xaml");
		Assert.Contains("StaticResourceResolver.Resolve(\"Primary\"", page, StringComparison.Ordinal);
		Assert.Contains($"{GenericResolved}\"Headline\",", page, StringComparison.Ordinal);
		Assert.Empty(run.WithId("MAUIX2033"));
		var shadowed = Assert.Single(run.WithId("MAUIX2031"));
		Assert.EndsWith("Colors.xaml", shadowed.Location.GetLineSpan().Path, StringComparison.Ordinal);
	}

	[Fact]
	public void ExplicitlyMergingGenericDoesNotReportItsDeclarationsAsShadowed()
	{
		var app = AppXaml("""
			<ResourceDictionary.MergedDictionaries>
				<ResourceDictionary Source="Themes/Generic.xaml" />
			</ResourceDictionary.MergedDictionaries>
			""");
		var run = Generate(AppCode, app);

		Assert.NotNull(run.Registration);
		Assert.Empty(run.WithId("MAUIX2031"));
		Assert.Contains("StaticResourceResolver.Resolve(\"Primary\"", run.Source("MainPage.xaml"), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void OverridingAnExplicitlyMergedGenericResourceIsNotAWarning(bool enableShortcut)
	{
		var app = AppXaml("""
			<ResourceDictionary.MergedDictionaries>
				<ResourceDictionary Source="Themes/Generic.xaml" />
			</ResourceDictionary.MergedDictionaries>
			<Color x:Key="Primary">Red</Color>
			""");
		var compilation = CreateAppCompilation(AppCode);
		compilation = compilation.WithOptions(compilation.Options.WithGeneralDiagnosticOption(ReportDiagnostic.Error));
		var run = Generate(compilation, enableShortcut,
			("Themes/Generic.xaml", GenericXaml, null), ("App.xaml", app, null), ("MainPage.xaml", MainPageXaml, null));

		Assert.Equal(DiagnosticSeverity.Info, Assert.Single(run.WithId("MAUIX2031")).Severity);
	}

	[Fact]
	public void UnresolvableMergedApplicationDictionaryDisablesBuildTimeResolution()
	{
		var library = CreateMauiCompilation("OtherLibrary")
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText("""
				namespace OtherLibrary;
				public class AppColors : Microsoft.Maui.Controls.ResourceDictionary;
				""", cancellationToken: TestContext.Current.CancellationToken));
		var appXaml = AppXaml("""
			<ResourceDictionary.MergedDictionaries>
				<lib:AppColors xmlns:lib="clr-namespace:OtherLibrary;assembly=OtherLibrary" />
			</ResourceDictionary.MergedDictionaries>
			""");
		var compilation = CreateAppCompilation(AppCode).AddReferences(library.ToMetadataReference());
		compilation = compilation.WithOptions(compilation.Options.WithGeneralDiagnosticOption(ReportDiagnostic.Error));
		var run = Generate(compilation, null,
			("Themes/Generic.xaml", GenericXaml, null), ("App.xaml", appXaml, null), ("MainPage.xaml", MainPageXaml, null));

		Assert.DoesNotContain(GenericResolved, run.Source("MainPage.xaml"), StringComparison.Ordinal);
		Assert.Contains("StaticResourceResolver.Resolve(\"Primary\"", run.Source("MainPage.xaml"), StringComparison.Ordinal);
		Assert.NotNull(run.Registration);
		var disabled = Assert.Single(run.WithId("MAUIX2034"));
		Assert.Equal(DiagnosticSeverity.Info, disabled.Severity);
		Assert.Contains("AppColors", disabled.GetMessage(), StringComparison.Ordinal);
		Assert.DoesNotContain(run.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
	}

	[Theory]
	[InlineData("<local:AppColors />")]
	[InlineData("<OnPlatform x:TypeArguments=\"ResourceDictionary\"><OnPlatform.Default><local:AppColors /></OnPlatform.Default></OnPlatform>")]
	[InlineData("<ResourceDictionary><ResourceDictionary><Color x:Key=\"Primary\">Red</Color></ResourceDictionary></ResourceDictionary>")]
	public void ApplicationResourceDictionaryWithUnknownKeysUsesRuntimeLookup(string resources)
	{
		const string colorsCode = """
			namespace TestApp
			{
				public class AppColors : ResourceDictionary
				{
					public AppColors() => this["Primary"] = Microsoft.Maui.Graphics.Colors.Red;
				}
			}
			""";
		var appXaml = $"""
			<Application xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:local="clr-namespace:TestApp"
			             x:Class="TestApp.App">
			    <Application.Resources>{resources}</Application.Resources>
			</Application>
			""";
		var run = Generate(AppCode + colorsCode, appXaml);

		Assert.Contains("StaticResourceResolver.Resolve(\"Primary\"", run.Source("MainPage.xaml"), StringComparison.Ordinal);
		Assert.Single(run.WithId("MAUIX2034"));
	}

	[Theory]
	[InlineData(false, "Colors.xaml;assembly=OtherLibrary")]
	[InlineData(true, "TestApp.GenericColors")]
	public void GenericDictionaryThatCanReplaceADeclaredValueUsesRuntimeLookup(bool codeBehind, string reason)
	{
		const string page = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestApp.MainPage" BindingContext="{StaticResource Primary}" />
			""";
		const string colorsCode = """
			namespace TestApp
			{
				public partial class GenericColors : ResourceDictionary
				{
					public GenericColors()
					{
						InitializeComponent();
						this["Primary"] = "replacement";
					}
				}
			}
			""";
		var generic = codeBehind
			? GenericXaml.Replace("<ResourceDictionary ", "<ResourceDictionary x:Class=\"TestApp.GenericColors\" ", StringComparison.Ordinal)
			: GenericXaml.Replace("</ResourceDictionary>", """
				<ResourceDictionary.MergedDictionaries>
					<ResourceDictionary Source="KnownColors.xaml" />
					<ResourceDictionary Source="Colors.xaml;assembly=OtherLibrary" />
				</ResourceDictionary.MergedDictionaries>
				</ResourceDictionary>
				""", StringComparison.Ordinal).Replace("""<Color x:Key="Primary">#512BD4</Color>""", "", StringComparison.Ordinal);
		var run = Generate(codeBehind ? AppCode + colorsCode : AppCode, null,
			("Themes/Generic.xaml", generic, codeBehind ? true : null),
			("Themes/KnownColors.xaml", GenericXaml, null),
			("App.xaml", AppXaml(), null),
			("MainPage.xaml", page, null));

		Assert.Contains("StaticResourceResolver.Resolve(\"Primary\"", run.Source("MainPage.xaml"), StringComparison.Ordinal);
		Assert.Contains(reason, Assert.Single(run.WithId(codeBehind ? "MAUIX2034" : "MAUIX2033")).GetMessage(), StringComparison.Ordinal);
		Assert.Equal(codeBehind, run.Registration is not null);
	}

	[Fact]
	public void ExternalTypedMergePreventsStandaloneRegistration()
	{
		var library = CreateMauiCompilation("OtherLibrary")
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText("""
				namespace OtherLibrary;
				public class ThemePart : Microsoft.Maui.Controls.ResourceDictionary;
				""", cancellationToken: TestContext.Current.CancellationToken));
		var app = CreateAppCompilation(AppCode).AddReferences(library.ToMetadataReference());
		var generic = GenericXaml.Replace("<ResourceDictionary ",
			"""<ResourceDictionary xmlns:lib="clr-namespace:OtherLibrary;assembly=OtherLibrary" """, StringComparison.Ordinal)
			.Replace("</ResourceDictionary>", """
				<ResourceDictionary.MergedDictionaries>
					<lib:ThemePart />
				</ResourceDictionary.MergedDictionaries>
				</ResourceDictionary>
				""", StringComparison.Ordinal);
		var run = Generate(app, null, ("Themes/Generic.xaml", generic, null), ("App.xaml", AppXaml(), null));

		Assert.Null(run.Registration);
		Assert.Contains("can't be analyzed for eager StaticResource references", Assert.Single(run.WithId("MAUIX2033")).GetMessage(), StringComparison.Ordinal);
	}

	[Fact]
	public void MultipleApplicationsDisableBuildTimeResolution()
	{
		var code = AppCode + """

namespace TestApp
{
	public class App2 : Microsoft.Maui.Controls.Application
	{
	}
}
""";
		var run = Generate(code, AppXaml());

		var page = run.Source("MainPage.xaml");
		Assert.DoesNotContain(GenericResolved, page, StringComparison.Ordinal);
		Assert.Contains("StaticResourceResolver.Resolve(\"Primary\"", page, StringComparison.Ordinal);
		var disabled = Assert.Single(run.WithId("MAUIX2034"));
		Assert.Contains("TestApp.App, TestApp.App2", disabled.GetMessage(), StringComparison.Ordinal);
		Assert.EndsWith("Generic.xaml", disabled.Location.GetLineSpan().Path, StringComparison.Ordinal);
		Assert.NotNull(run.Registration);
	}

	[Theory]
	[InlineData("""Resources["Primary"] = Microsoft.Maui.Graphics.Colors.Red;""")]
	[InlineData("""var palette = Resources; palette["Primary"] = Microsoft.Maui.Graphics.Colors.Red;""")]
	[InlineData("""SetPrimary(Resources);""")]
	public void ApplicationChangingItsResourcesInCodeDisablesBuildTimeResolution(string mutation)
	{
		var code = AppCode.Replace("public App() => InitializeComponent();", $$"""
		public App()
		{
			InitializeComponent();
			{{mutation}}
		}

		static void SetPrimary(ResourceDictionary palette) => palette["Primary"] = Microsoft.Maui.Graphics.Colors.Red;
""", StringComparison.Ordinal);
		var run = Generate(code, AppXaml());

		Assert.DoesNotContain(GenericResolved, run.Source("MainPage.xaml"), StringComparison.Ordinal);
		var disabled = Assert.Single(run.WithId("MAUIX2034"));
		Assert.Contains("'TestApp.App' changes its resources in code", disabled.GetMessage(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false, false, false)]
	[InlineData(true, false, false)]
	[InlineData(false, true, false)]
	[InlineData(false, false, true)]
	public void LibraryUsedOnlyByResourceKeyIsReferencedByGeneratedCode(bool hasImplicitStyle, bool replaceWithOptedOutLibrary, bool declaresApplication)
	{
		var themeXaml = $$"""
			<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
			    <Color x:Key="GenericResourceTests.LibraryAccent">Red</Color>
			    {{(hasImplicitStyle ? """<Style TargetType="Label" />""" : "")}}
			</ResourceDictionary>
			""";
		var library = CreateMauiCompilation("ThemeLibrary");
		if (declaresApplication)
			library = library.AddSyntaxTrees(CSharpSyntaxTree.ParseText("public class ReusableApp : Microsoft.Maui.Controls.Application;",
				cancellationToken: TestContext.Current.CancellationToken));
		var theme = new AdditionalFile(
			ToAdditionalText(Path.Combine(Environment.CurrentDirectory, "Themes/Generic.xaml"), themeXaml),
			"Xaml", "Themes/Generic.xaml", null, "ThemeLibrary.Themes.Generic.xaml", null, null);
		var generated = RunGenerator<XamlGenerator>(library, theme);
		library = library.AddSyntaxTrees(generated.GeneratedTrees);
		if (declaresApplication)
			Assert.Contains("isApplication: false", generated.Results.Single().GeneratedSources
				.Single(source => source.HintName == "GenericResources.xsg.cs").SourceText.ToString(), StringComparison.Ordinal);
		using var libraryStream = new MemoryStream();
		Emit(library, libraryStream);
		var app = CreateAppCompilation(AppCode).AddReferences(MetadataReference.CreateFromImage(libraryStream.ToArray()));
		const string page = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestApp.MainPage">
				<Label TextColor="{StaticResource GenericResourceTests.LibraryAccent}" />
			</ContentPage>
			""";
		var run = Generate(app, null, ("App.xaml", AppXaml(), null), ("MainPage.xaml", page, null));
		Assert.Empty(run.WithId("MAUIG2065"));

		var missingKey = Generate(app, null, ("App.xaml", AppXaml(), null), ("MainPage.xaml",
			page.Replace("LibraryAccent", "MissingAccent", StringComparison.Ordinal), null));
		if (hasImplicitStyle)
			Assert.Empty(missingKey.WithId("MAUIG2065"));
		else
			Assert.Contains("MissingAccent", Assert.Single(missingKey.WithId("MAUIG2065")).GetMessage(), StringComparison.Ordinal);

		using var appStream = new MemoryStream();
		Emit(app.AddSyntaxTrees(run.Sources.Values.Select(static text => CSharpSyntaxTree.ParseText(text, cancellationToken: TestContext.Current.CancellationToken))), appStream);
		using var replacementStream = new MemoryStream();
		if (replaceWithOptedOutLibrary)
		{
			var replacement = CreateMauiCompilation("ThemeLibrary").AddSyntaxTrees(CSharpSyntaxTree.ParseText(
				"""[assembly: System.Reflection.AssemblyVersion("2.0.0.0")]""",
				cancellationToken: TestContext.Current.CancellationToken));
			var optedOut = RunGenerator<XamlGenerator>(replacement, theme with { Generic = false });
			Emit(replacement.AddSyntaxTrees(optedOut.GeneratedTrees), replacementStream);
		}

		var libraryLoads = 0;
		var loadContext = new AssemblyLoadContext(app.AssemblyName, isCollectible: true);
		loadContext.Resolving += LoadTheme;
		var previousApplication = Application.Current;
		try
		{
			var assembly = loadContext.LoadFromStream(appStream);
			_ = Activator.CreateInstance(assembly.GetType("TestApp.App", throwOnError: true)!);
			Assert.Equal(0, libraryLoads);

			// A dictionary with a complete key list needn't load for implicit style probes.
			if (!hasImplicitStyle)
			{
				var label = new Label();
				GC.KeepAlive(label);
				Assert.Equal(0, libraryLoads);
			}

			var pageType = assembly.GetType("TestApp.MainPage", throwOnError: true)!;
			if (replaceWithOptedOutLibrary)
			{
				var exception = Assert.Throws<TargetInvocationException>(() => Activator.CreateInstance(pageType));
				Assert.NotNull(exception.InnerException);
				Assert.Equal("Microsoft.Maui.Controls.Xaml.XamlParseException", exception.InnerException.GetType().FullName);
				Assert.Contains("GenericResourceTests.LibraryAccent", exception.InnerException.Message, StringComparison.Ordinal);
			}
			else
			{
				var contentPage = Assert.IsAssignableFrom<ContentPage>(Activator.CreateInstance(pageType));
				Assert.Equal(Graphics.Colors.Red, Assert.IsType<Label>(contentPage.Content).TextColor);
			}
			Assert.Equal(1, libraryLoads);
		}
		finally
		{
			ResetGenericResourceRegistry();
			Application.Current = previousApplication;
			loadContext.Resolving -= LoadTheme;
			loadContext.Unload();
		}

		Assembly? LoadTheme(AssemblyLoadContext context, AssemblyName name)
		{
			if (name.Name != "ThemeLibrary")
				return null;
			libraryLoads++;
			return context.LoadFromStream(replaceWithOptedOutLibrary ? replacementStream : libraryStream);
		}

		static void Emit(Compilation compilation, MemoryStream stream)
		{
			var emitted = compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
			Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
			stream.Position = 0;
		}
	}

	[Theory]
	[InlineData("Themes/Generic.xaml")]
	[InlineData(@"Themes\Generic.xaml")]
	public void ClasslessGenericDictionaryCompilesWithEitherPathSeparator(string relativePath)
	{
		var library = CreateMauiCompilation("ThemeLibrary");
		var theme = new AdditionalFile(
			ToAdditionalText(Path.Combine(Environment.CurrentDirectory, "Themes", "Generic.xaml"), GenericXaml),
			"Xaml", relativePath, null, "ThemeLibrary.Themes.Generic.xaml", null, null);
		var generated = RunGenerator<XamlGenerator>(library, theme);

		Assert.Contains(generated.GeneratedTrees, static tree => tree.FilePath.EndsWith("GenericResources.xsg.cs", StringComparison.Ordinal));
		Assert.DoesNotContain(library.AddSyntaxTrees(generated.GeneratedTrees).GetDiagnostics(TestContext.Current.CancellationToken),
			static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	[Fact]
	public void GenericDictionaryWithRequiredMembersDoesNotEmitAnInvalidFactory()
	{
		const string code = """
			namespace TestApp;
			public partial class Theme : Microsoft.Maui.Controls.ResourceDictionary
			{
				public required string Palette { get; init; }
				public Theme() => InitializeComponent();
			}
			""";
		var generic = GenericXaml.Replace("<ResourceDictionary ", "<ResourceDictionary x:Class=\"TestApp.Theme\" ", StringComparison.Ordinal);
		var run = Generate(code, false, ("Themes/Generic.xaml", generic, null));

		Assert.Null(run.Registration);
		Assert.Contains("required members", Assert.Single(run.WithId("MAUIX2033")).GetMessage(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false, true)]
	[InlineData(true, true)]
	[InlineData(true, false)]
	public void MergedDictionaryWithAnEagerLookupPreventsStandaloneRegistration(bool derivedRoot, bool namedEntry)
	{
		var generic = GenericXaml.Replace("</ResourceDictionary>", """
			<ResourceDictionary.MergedDictionaries>
				<ResourceDictionary Source="Nested.xaml" />
			</ResourceDictionary.MergedDictionaries>
			</ResourceDictionary>
			""", StringComparison.Ordinal);
		var nested = """
			<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
				<SolidColorBrush x:Key="Brush" x:Name="AccentBrush" Color="{StaticResource PageAccent}" />
			</ResourceDictionary>
			""";
		if (!namedEntry)
			nested = nested.Replace(" x:Name=\"AccentBrush\"", "", StringComparison.Ordinal);
		var code = AppCode;
		if (derivedRoot)
		{
			nested = nested.Replace("ResourceDictionary", "local:BaseDictionary", StringComparison.Ordinal)
				.Replace("""xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">""",
					"""xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" xmlns:local="clr-namespace:TestApp" x:Class="TestApp.Nested">""",
					StringComparison.Ordinal);
			code += """

				namespace TestApp
				{
					public class BaseDictionary : ResourceDictionary;
					public partial class Nested : BaseDictionary
					{
						public Nested() => InitializeComponent();
					}
				}
				""";
		}
		var run = Generate(code, null, ("Themes/Generic.xaml", generic, null), ("Themes/Nested.xaml", nested, null),
			("App.xaml", AppXaml(), null), ("MainPage.xaml", MainPageXaml, null));

		Assert.Null(run.Registration);
		Assert.Contains("'Themes/Nested.xaml' contains eager StaticResource references", Assert.Single(run.WithId("MAUIX2033")).GetMessage(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Part.xaml", true)]
	[InlineData("part.xaml", false)]
	public void GenericMergeUsesExactResourceIdCasing(string source, bool expectRegistration)
	{
		var generic = GenericXaml.Replace("</ResourceDictionary>", $$"""
			<ResourceDictionary.MergedDictionaries>
				<ResourceDictionary Source="{{source}}" />
			</ResourceDictionary.MergedDictionaries>
			</ResourceDictionary>
			""", StringComparison.Ordinal);
		var run = Generate(AppCode, null, ("Themes/Generic.xaml", generic, null),
			("Themes/Part.xaml", GenericXaml, null), ("App.xaml", AppXaml(), null));

		Assert.Equal(expectRegistration, run.Registration is not null);
	}

	[Fact]
	public void DirectDictionaryMergeChecksSourceForEagerResources()
	{
		var generic = GenericXaml.Replace("</ResourceDictionary>", """
			<ResourceDictionary Source="Nested.xaml" />
			</ResourceDictionary>
			""", StringComparison.Ordinal);
		var nested = GenericXaml.Replace("</ResourceDictionary>", """
			<SolidColorBrush x:Key="Brush" x:Name="AccentBrush" Color="{StaticResource PageAccent}" />
			</ResourceDictionary>
			""", StringComparison.Ordinal);
		var run = Generate(AppCode, null, ("Themes/Generic.xaml", generic, null),
			("Themes/Nested.xaml", nested, null), ("App.xaml", AppXaml(), null));

		Assert.Null(run.Registration);
		Assert.Contains("'Themes/Nested.xaml' contains eager StaticResource references", Assert.Single(run.WithId("MAUIX2033")).GetMessage(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null, false)]
	[InlineData(true, true)]
	public void StandaloneGenericFactoryRequiresExplicitSelectionForCustomInitialization(bool? generic, bool expectRegistration)
	{
		var theme = GenericXaml.Replace("<ResourceDictionary ", """<ResourceDictionary x:Class="TestApp.Theme" """, StringComparison.Ordinal);
		var code = AppCode + """
			namespace TestApp
			{
				public partial class Theme : ResourceDictionary
				{
					public Theme()
					{
						InitializeComponent();
						this["ThemeAccent"] = Application.Current!.Resources["PageAccent"];
					}
				}
			}
			""";
		var run = Generate(code, null, ("Themes/Generic.xaml", theme, generic), ("App.xaml", AppXaml(), null));

		Assert.Equal(expectRegistration, run.Registration is not null);
		if (!expectRegistration)
			Assert.Contains("initialization", Assert.Single(run.WithId("MAUIX2033")).GetMessage(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false, null, false, false)]
	[InlineData(false, true, false, true)]
	[InlineData(true, null, false, true)]
	[InlineData(true, null, true, false)]
	[InlineData(true, null, false, false, "struct")]
	public void ConventionalGenericDoesNotConstructCustomResourcesEagerly(bool lazy, bool? generic, bool named, bool expectRegistration, string kind = "class")
	{
		var code = $$"""
			using Microsoft.Maui.Controls;

			namespace TestApp;

			public {{kind}} Palette
			{
				public Palette() => Accent = Application.Current!.Resources["PageAccent"];
				public object Accent { get; }
			}
			""";
		var name = named ? " x:Name=\"NamedPalette\"" : "";
		var theme = $$"""
			<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			                    xmlns:local="clr-namespace:TestApp">
				<local:Palette x:Key="Palette"{{name}} />
			</ResourceDictionary>
			""";
		var compilation = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));
		var file = new AdditionalFile(ToAdditionalText(Path.Combine(Environment.CurrentDirectory, "Themes", "Generic.xaml"), theme),
			"Xaml", "Themes/Generic.xaml", null, $"{compilation.AssemblyName}.Themes.Generic.xaml", null, null,
			Inflator: "SourceGen", LazyRD: lazy, Generic: generic);
		var result = RunGenerator<XamlGenerator>(compilation, file).Results.Single();

		Assert.Null(result.Exception);
		Assert.DoesNotContain(result.Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Equal(expectRegistration, result.GeneratedSources.Any(source => source.HintName == "GenericResources.xsg.cs"));
		if (!expectRegistration)
			Assert.Contains("'TestApp.Palette' may run custom initialization", Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2033").GetMessage(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null, false)]
	[InlineData(true, true)]
	public void ConventionalGenericChecksCustomInitializationOfTypedMerges(bool? generic, bool expectRegistration)
	{
		const string code = """
			using Microsoft.Maui.Controls;

			namespace TestApp;

			public partial class Nested : ResourceDictionary
			{
				public Nested()
				{
					InitializeComponent();
					this["ThemeAccent"] = Application.Current!.Resources["PageAccent"];
				}
			}
			""";
		var theme = GenericXaml.Replace("<ResourceDictionary ", """<ResourceDictionary xmlns:local="clr-namespace:TestApp" """, StringComparison.Ordinal)
			.Replace("</ResourceDictionary>", """
				<ResourceDictionary.MergedDictionaries><local:Nested /></ResourceDictionary.MergedDictionaries>
				</ResourceDictionary>
				""", StringComparison.Ordinal);
		var nested = GenericXaml.Replace("<ResourceDictionary ", """<ResourceDictionary x:Class="TestApp.Nested" """, StringComparison.Ordinal);

		var run = Generate(code, null, ("Themes/Generic.xaml", theme, generic), ("Themes/Nested.xaml", nested, null));

		Assert.Equal(expectRegistration, run.Registration is not null);
		if (!expectRegistration)
			Assert.Contains("'TestApp.Nested' may run custom initialization", Assert.Single(run.WithId("MAUIX2033")).GetMessage(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void KeyedDictionarySourceIsCheckedWithoutExposingItsKeys(bool eagerLookup)
	{
		var theme = GenericXaml.Replace("</ResourceDictionary>", """
			<ResourceDictionary x:Key="Palette" Source="Nested.xaml" />
			</ResourceDictionary>
			""", StringComparison.Ordinal);
		var nested = GenericXaml.Replace("x:Key=\"Primary\"", "x:Key=\"NestedOnly\"", StringComparison.Ordinal)
			.Replace("</ResourceDictionary>", """<Style TargetType="Label" /></ResourceDictionary>""", StringComparison.Ordinal);
		if (eagerLookup)
			nested = nested.Replace("</ResourceDictionary>", """
				<SolidColorBrush x:Key="Brush" x:Name="AccentBrush" Color="{StaticResource PageAccent}" />
				</ResourceDictionary>
				""", StringComparison.Ordinal);

		var run = Generate(CreateMauiCompilation(), null, ("Themes/Generic.xaml", theme, null), ("Themes/Nested.xaml", nested, null));

		if (eagerLookup)
		{
			Assert.Null(run.Registration);
			Assert.Contains("'Themes/Nested.xaml' contains eager StaticResource references", Assert.Single(run.WithId("MAUIX2033")).GetMessage(), StringComparison.Ordinal);
		}
		else
		{
			Assert.NotNull(run.Registration);
			Assert.Contains("GenericResourceKeys", run.Registration, StringComparison.Ordinal);
			Assert.Contains("Palette", run.Registration, StringComparison.Ordinal);
			Assert.DoesNotContain("NestedOnly", run.Registration, StringComparison.Ordinal);
		}
	}

	[Theory]
	[InlineData(false, false, false, true)]
	[InlineData(false, true, true, false)]
	[InlineData(true, false, false, true)]
	[InlineData(true, true, false, false)]
	[InlineData(true, true, true, true)]
	[InlineData(true, false, true, true, false)]
	[InlineData(true, true, true, false, false)]
	public void DictionaryCollectionEntryChecksEagerDependencies(bool typed, bool eagerLookup, bool lazy, bool expectRegistration, bool keyed = true)
	{
		const string code = """
			using Microsoft.Maui.Controls;

			namespace TestApp;

			public partial class Nested : ResourceDictionary
			{
				public Nested() => InitializeComponent();
			}
			""";
		var entry = !keyed ? "<local:Nested />"
			: typed ? """<local:Nested x:Key="Palette" />""" : """<controls:ResourceDictionary x:Key="Palette" Source="Nested.xaml" />""";
		var theme = $"""
			<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			                    xmlns:local="clr-namespace:TestApp"
			                    xmlns:controls="clr-namespace:Microsoft.Maui.Controls;assembly=Microsoft.Maui.Controls">
				{entry}
			</ResourceDictionary>
			""";
		var nested = GenericXaml.Replace("x:Key=\"Primary\"", "x:Key=\"NestedOnly\"", StringComparison.Ordinal);
		if (typed)
			nested = nested.Replace("<ResourceDictionary ", """<ResourceDictionary x:Class="TestApp.Nested" """, StringComparison.Ordinal);
		if (eagerLookup)
			nested = nested.Replace("</ResourceDictionary>", """
				<SolidColorBrush x:Key="Brush" x:Name="AccentBrush" Color="{StaticResource PageAccent}" />
				</ResourceDictionary>
				""", StringComparison.Ordinal);

		var compilation = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken));
		var run = RunGenerator<XamlGenerator>(compilation, [File("Themes/Generic.xaml", theme, lazy, keyed ? "SourceGen" : "Runtime"),
			File("Themes/Nested.xaml", nested, true)]).Results.Single();

		Assert.Null(run.Exception);
		Assert.Empty(run.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
		var registration = run.GeneratedSources.SingleOrDefault(source => source.HintName == "GenericResources.xsg.cs");
		Assert.Equal(expectRegistration, registration.SourceText is not null);
		if (expectRegistration)
		{
			var source = registration.SourceText!.ToString();
			if (keyed)
			{
				Assert.Contains("GenericResourceKeys", source, StringComparison.Ordinal);
				Assert.Contains("Palette", source, StringComparison.Ordinal);
				Assert.DoesNotContain("NestedOnly", source, StringComparison.Ordinal);
			}
		}
		else
			Assert.Contains("'Themes/Nested.xaml' contains eager StaticResource references", Assert.Single(run.Diagnostics, d => d.Id == "MAUIX2033").GetMessage(), StringComparison.Ordinal);

		AdditionalFile File(string path, string xaml, bool lazyRD, string inflator = "SourceGen")
			=> new(ToAdditionalText(Path.Combine(Environment.CurrentDirectory, path), xaml), "Xaml", path, null,
				$"{compilation.AssemblyName}.{path.Replace('/', '.')}", null, null, Inflator: inflator, LazyRD: lazyRD);
	}

	[Theory]
	[InlineData("net12.0-android", false)]
	[InlineData("net12.0-ios", true)]
	public void PlatformSelectedDictionarySourceIsCheckedForEagerResources(string targetFramework, bool expectRegistration)
	{
		var theme = GenericXaml.Replace("</ResourceDictionary>", """
			<OnPlatform x:TypeArguments="ResourceDictionary">
				<On Platform="Android"><ResourceDictionary Source="Nested.xaml" /></On>
				<On Platform="iOS"><ResourceDictionary /></On>
			</OnPlatform>
			</ResourceDictionary>
			""", StringComparison.Ordinal);
		var nested = GenericXaml.Replace("</ResourceDictionary>", """
			<SolidColorBrush x:Key="Brush" x:Name="AccentBrush" Color="{StaticResource PageAccent}" />
			</ResourceDictionary>
			""", StringComparison.Ordinal);
		var compilation = CreateMauiCompilation();
		var result = RunGenerator<XamlGenerator>(compilation, [File("Themes/Generic.xaml", theme), File("Themes/Nested.xaml", nested)]).Results.Single();

		Assert.Null(result.Exception);
		Assert.Equal(expectRegistration, result.GeneratedSources.Any(source => source.HintName == "GenericResources.xsg.cs"));
		if (!expectRegistration)
			Assert.Contains("'Themes/Nested.xaml' contains eager StaticResource references", Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2033").GetMessage(), StringComparison.Ordinal);

		AdditionalFile File(string path, string xaml)
			=> new(ToAdditionalText(Path.Combine(Environment.CurrentDirectory, path), xaml), "Xaml", path, null,
				$"{compilation.AssemblyName}.{path.Replace('/', '.')}", targetFramework, null);
	}

	[Theory]
	[InlineData(false, false, "SourceGen", """<Style TargetType="Label"><Setter Property="TextColor" Value="{StaticResource PageAccent}" /></Style>""", false)]
	[InlineData(null, false, "SourceGen", """<local:AccentValue x:Key="Accent" Color="{StaticResource PageAccent}" />""", false)]
	[InlineData(null, false, "SourceGen", """<Style Class="accent" TargetType="Label"><Setter Property="TextColor" Value="{StaticResource PageAccent}" /></Style>""", false)]
	[InlineData(null, false, "SourceGen", """<SolidColorBrush x:Key="Accent" x:Name="AccentBrush" Color="{StaticResource PageAccent}" />""", false)]
	[InlineData(null, true, "SourceGen", """<Style Class="accent" TargetType="{x:Static local:Theme.LabelType}"><Setter Property="TextColor" Value="{StaticResource PageAccent}" /></Style>""", false)]
	[InlineData(null, true, "Runtime", """<Style x:Key="Accent" TargetType="Label"><Setter Property="TextColor" Value="{StaticResource PageAccent}" /></Style>""", false)]
	[InlineData(null, true, "SourceGen", """<Style Class="accent" TargetType="Label"><Setter Property="TextColor" Value="{StaticResource PageAccent}" /></Style>""", true)]
	[InlineData(false, false, "SourceGen", """<DataTemplate x:Key="Template"><Label TextColor="{StaticResource PageAccent}" /></DataTemplate>""", true)]
	[InlineData(false, false, "Runtime", """<DataTemplate x:Key="Template"><Label TextColor="{StaticResource PageAccent}" /></DataTemplate>""", true)]
	[InlineData(null, false, "SourceGen", """
		<OnPlatform x:TypeArguments="local:AccentValue" x:Key="PlatformAccent">
			<On Platform="Android"><local:AccentValue Color="{StaticResource PageAccent}" /></On>
			<On Platform="iOS"><local:AccentValue Color="Red" /></On>
		</OnPlatform>
		""", false, "net12.0-android")]
	[InlineData(null, false, "SourceGen", """
		<OnPlatform x:TypeArguments="local:AccentValue" x:Key="PlatformAccent">
			<On Platform="Android"><local:AccentValue Color="{StaticResource PageAccent}" /></On>
			<On Platform="iOS"><local:AccentValue Color="Red" /></On>
		</OnPlatform>
		""", true, "net12.0-ios")]
	public void TypedGenericDictionaryRegistrationAccountsForEagerResources(bool? lazy, bool trimmableStyles, string inflator, string resource, bool expectRegistration, string? targetFramework = null)
	{
		var theme = $$"""
			<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			                    xmlns:local="clr-namespace:TestApp"
			                    x:Class="TestApp.Theme">
			    {{resource}}
			</ResourceDictionary>
			""";
		const string page = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:local="clr-namespace:TestApp"
			             x:Class="TestApp.MainPage">
			    <ContentPage.Resources>
			        <ResourceDictionary>
			            <ResourceDictionary.MergedDictionaries>
			                <ResourceDictionary>
			                    <Color x:Key="PageAccent">Red</Color>
			                </ResourceDictionary>
			                <local:Theme />
			            </ResourceDictionary.MergedDictionaries>
			        </ResourceDictionary>
			    </ContentPage.Resources>
			    <Label />
			</ContentPage>
			""";
		var code = AppCode + """
			namespace TestApp
			{
			    public partial class Theme : ResourceDictionary
			    {
			        public static System.Type LabelType => typeof(Label);
			        public Theme() => InitializeComponent();
			    }

			    public struct AccentValue
			    {
			        public Microsoft.Maui.Graphics.Color Color { get; set; }
			    }
			}
			""";
		var compilation = CreateAppCompilation(code);
		var result = RunGenerator<XamlGenerator>(compilation,
		[
			new AdditionalFile(ToAdditionalText(Path.Combine(Environment.CurrentDirectory, "Themes/Generic.xaml"), theme),
				"Xaml", "Themes/Generic.xaml", null, $"{compilation.AssemblyName}.Themes.Generic.xaml", targetFramework, null,
				Inflator: inflator, LazyRD: lazy, TrimmableStyles: trimmableStyles ? "true" : "false"),
			File("App.xaml", AppXaml()),
			File("MainPage.xaml", page),
		]).Results.Single();

		Assert.Equal(expectRegistration, result.GeneratedSources.Any(source => source.HintName == "GenericResources.xsg.cs"));
		var diagnostic = Assert.Single(result.Diagnostics, d => d.Id == (expectRegistration ? "MAUIX2034" : "MAUIX2033"));
		if (!expectRegistration)
			Assert.Contains("may require an explicit merge", diagnostic.GetMessage(), StringComparison.Ordinal);

		AdditionalFile File(string path, string xaml)
			=> new(ToAdditionalText(Path.Combine(Environment.CurrentDirectory, path), xaml), "Xaml", path, null,
				$"{compilation.AssemblyName}.{path.Replace('/', '.')}", null, null);
	}

	[Theory]
	[InlineData("""Resources.Add("Primary", Microsoft.Maui.Graphics.Colors.Red);""")]
	[InlineData("""Resources?.Add("Primary", Microsoft.Maui.Graphics.Colors.Red);""")]
	public void PageChangingItsResourcesInCodeIsResolvedAtRuntime(string mutation)
	{
		var code = AppCode.Replace("public MainPage() => InitializeComponent();", $$"""
		public MainPage()
		{
			{{mutation}}
			InitializeComponent();
		}
""", StringComparison.Ordinal);
		var run = Generate(code, AppXaml());

		Assert.DoesNotContain(GenericResolved, run.Source("MainPage.xaml"), StringComparison.Ordinal);
		Assert.Empty(run.WithId("MAUIX2033"));
	}

	[Theory]
	[InlineData("Theme.Apply(this);")]
	[InlineData("this.Apply();")]
	public void PagePassedToThemeServiceKeepsLocalResourceLookup(string applyTheme)
	{
		var code = AppCode.Replace("public MainPage() => InitializeComponent();", $$"""
		public MainPage()
		{
			{{applyTheme}}
			InitializeComponent();
		}
""", StringComparison.Ordinal) + """

namespace TestApp
{
	static class Theme
	{
		internal static void Apply(this ContentPage page) => page.Resources["Primary"] = Microsoft.Maui.Graphics.Colors.Red;
	}
}
""";
		var run = Generate(code, AppXaml());
		var page = run.Source("MainPage.xaml");

		Assert.DoesNotContain($"{GenericResolved}\"Primary\",", page, StringComparison.Ordinal);
		Assert.Contains("StaticResourceResolver.Resolve(\"Primary\"", page, StringComparison.Ordinal);
	}

	[Fact]
	public void BindablePropertyConvertsNumericRuntimeOverrideOfGenericResource()
	{
		var page = MainPageXaml.Replace("TextColor=\"{StaticResource Primary}\" Style=\"{StaticResource Headline}\"",
			"FontSize=\"{StaticResource HeadlineSize}\"", StringComparison.Ordinal);
		Assert.Equal(24d, InflateLabelWithOverride(AppCode, GenericXaml, page, "HeadlineSize", 24).FontSize);
	}

	[Fact]
	public void ExtensionPropertyConvertsStringRuntimeOverrideOfGenericResource()
	{
		var code = AppCode + """

			namespace TestApp
			{
				public sealed class ExtensionValue
				{
					public string Text { get; } = "Generic";
					public ExtensionValue() { }
					public ExtensionValue(string text) => Text = text;
				}

				public sealed class ExtensionValueConverter : System.ComponentModel.TypeConverter
				{
					public override object ConvertFrom(System.ComponentModel.ITypeDescriptorContext? context,
						System.Globalization.CultureInfo? culture, object value) => new ExtensionValue((string)value);
				}

				public static class LabelExtensions
				{
					extension(Label label)
					{
						[System.ComponentModel.TypeConverter(typeof(ExtensionValueConverter))]
						public ExtensionValue ConvertedTag
						{
							set => label.Text = value.Text;
						}
					}
				}
			}
			""";
		const string generic = """
			<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			                    xmlns:local="clr-namespace:TestApp">
			    <local:ExtensionValue x:Key="Tag" />
			</ResourceDictionary>
			""";
		const string page = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:local="clr-namespace:TestApp"
			             x:Class="TestApp.MainPage">
			    <Label local:LabelExtensions.ConvertedTag="{StaticResource Tag}" />
			</ContentPage>
			""";
		Assert.Equal("overridden", InflateLabelWithOverride(code, generic, page, "Tag", "overridden").Text);
	}

	static Label InflateLabelWithOverride(string code, string generic, string page, string key, object value)
	{
		var compilation = CreateAppCompilation(code);
		var run = Generate(compilation, null,
			("Themes/Generic.xaml", generic, null), ("App.xaml", AppXaml(), null), ("MainPage.xaml", page, null));
		Assert.Contains($"{GenericResolved}\"{key}\",", run.Source("MainPage.xaml"), StringComparison.Ordinal);

		using var image = new MemoryStream();
		// The override doesn't need the registration; omit it so the process-wide registry doesn't retain this test assembly.
		var emitted = compilation.AddSyntaxTrees(run.Sources.Where(static source => source.Key != "GenericResources.xsg.cs")
			.Select(static source => CSharpSyntaxTree.ParseText(source.Value, cancellationToken: TestContext.Current.CancellationToken)))
			.Emit(image, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
		image.Position = 0;

		var previousApplication = Application.Current;
		var loadContext = new AssemblyLoadContext(compilation.AssemblyName, isCollectible: true);
		try
		{
			var assembly = loadContext.LoadFromStream(image);
			var application = Assert.IsAssignableFrom<Application>(Activator.CreateInstance(assembly.GetType("TestApp.App", throwOnError: true)!));
			application.Resources[key] = value;
			var contentPage = Assert.IsAssignableFrom<ContentPage>(Activator.CreateInstance(assembly.GetType("TestApp.MainPage", throwOnError: true)!));
			return Assert.IsType<Label>(contentPage.Content);
		}
		finally
		{
			Application.Current = previousApplication;
			loadContext.Unload();
		}
	}

	[Fact]
	public void ReadingResourcesInCodeDoesNotDisableBuildTimeResolution()
	{
		var code = AppCode.Replace("public MainPage() => InitializeComponent();", """
		public MainPage()
		{
			InitializeComponent();
			_ = this.ToString();
			_ = this.Resources.TryGetValue("Primary", out _);
		}
""", StringComparison.Ordinal);
		var run = Generate(code, AppXaml());

		Assert.Contains($"{GenericResolved}\"Primary\",", run.Source("MainPage.xaml"), StringComparison.Ordinal);
	}

	[Fact]
	public void LibrariesResolveGenericResourcesAtRuntime()
	{
		const string code =
"""
using Microsoft.Maui.Controls;

namespace TestApp
{
	public partial class MainPage : ContentPage
	{
		public MainPage() => InitializeComponent();
	}
}
""";
		var compilation = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(code,
			cancellationToken: TestContext.Current.CancellationToken));
		var run = Generate(compilation, null,
			("Themes/Generic.xaml", GenericXaml, null),
			("MainPage.xaml", MainPageXaml.Replace("Primary", "DefinedByTheApp", StringComparison.Ordinal), null));

		var page = run.Source("MainPage.xaml");
		Assert.DoesNotContain(GenericResolved, page, StringComparison.Ordinal);
		Assert.Contains("StaticResourceResolver.Resolve(\"DefinedByTheApp\"", page, StringComparison.Ordinal);
		Assert.Contains("StaticResourceResolver.Resolve(\"Headline\"", page, StringComparison.Ordinal);
		Assert.Empty(run.WithId("MAUIG2065"));
		Assert.Contains("isApplication: false", run.Registration, StringComparison.Ordinal);
	}

	[Fact]
	public void OptingOutResolvesAtRuntimeWithoutWarning()
	{
		var run = Generate(AppCode, AppXaml(), genericResourceResolution: false);

		Assert.DoesNotContain(GenericResolved, run.Source("MainPage.xaml"), StringComparison.Ordinal);
		Assert.Empty(run.WithId("MAUIX2033"));
		Assert.NotNull(run.Registration);
	}

	[Theory]
	[InlineData(null)]
	[InlineData(true)]
	public void ExplicitGenericMetadataOverridesTheConventionalFileUnlessAmbiguous(bool? conventionalIsExplicit)
	{
		var conventional = GenericXaml.Replace("x:Key=\"Primary\"", "x:Key=\"ConventionalOnly\"", StringComparison.Ordinal);
		var run = Generate(AppCode, null, ("Themes/Generic.xaml", conventional, conventionalIsExplicit),
			("Themes/Overrides.xaml", GenericXaml, true), ("App.xaml", AppXaml(), null), ("MainPage.xaml", MainPageXaml, null));

		if (conventionalIsExplicit == true)
		{
			Assert.Null(run.Registration);
			Assert.Contains("more than one XAML file has Generic=\"true\"", Assert.Single(run.WithId("MAUIX2033")).GetMessage(), StringComparison.Ordinal);
		}
		else
		{
			Assert.NotNull(run.Registration);
			Assert.Empty(run.WithId("MAUIX2033"));
			Assert.Contains($"{GenericResolved}\"Primary\",", run.Source("MainPage.xaml"), StringComparison.Ordinal);
		}
	}

	[Fact]
	public void ConversionsAreLeftToTheRuntime()
	{
		// Color to Brush is a user-defined conversion: the runtime lookup converts it.
		const string page =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			 x:Class="TestApp.MainPage"
			 Background="{StaticResource Primary}" />
""";
		var run = Generate(AppCode, null,
			("Themes/Generic.xaml", GenericXaml, null),
			("App.xaml", AppXaml(), null),
			("MainPage.xaml", page, null));

		var source = run.Source("MainPage.xaml");
		Assert.DoesNotContain(GenericResolved, source, StringComparison.Ordinal);
		Assert.Contains("StaticResourceResolver.Resolve(\"Primary\"", source, StringComparison.Ordinal);
	}

	[Fact]
	public void ReferencedResourceOwnerKeepsLookupAtRuntime()
	{
		var library = CreateMauiCompilation("PaletteLibrary").AddSyntaxTrees(CSharpSyntaxTree.ParseText("""
			namespace PaletteLibrary;
			public class PaletteView : Microsoft.Maui.Controls.ContentView
			{
				public PaletteView() => Resources["Primary"] = Microsoft.Maui.Graphics.Colors.Red;
			}
			""", cancellationToken: TestContext.Current.CancellationToken));
		var app = CreateAppCompilation(AppCode).AddReferences(library.ToMetadataReference());
		const string page = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:palette="clr-namespace:PaletteLibrary;assembly=PaletteLibrary"
			             x:Class="TestApp.MainPage">
				<palette:PaletteView>
					<Label TextColor="{StaticResource Primary}" />
				</palette:PaletteView>
			</ContentPage>
			""";
		var run = Generate(app, null, ("Themes/Generic.xaml", GenericXaml, null), ("App.xaml", AppXaml(), null), ("MainPage.xaml", page, null));

		Assert.Contains("StaticResourceResolver.Resolve(\"Primary\"", run.Source("MainPage.xaml"), StringComparison.Ordinal);
		Assert.DoesNotContain(GenericResolved, run.Source("MainPage.xaml"), StringComparison.Ordinal);
	}

	[Fact]
	public void ResourceDictionariesResolveGenericResourcesAtRuntime()
	{
		const string styles =
"""
<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
					xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
	<Style x:Key="Title" TargetType="Label">
		<Setter Property="TextColor" Value="{StaticResource Primary}" />
	</Style>
</ResourceDictionary>
""";
		var run = Generate(AppCode, null,
			("Themes/Generic.xaml", GenericXaml, null),
			("App.xaml", AppXaml(), null),
			("Styles.xaml", styles, null),
			("MainPage.xaml", MainPageXaml, null));

		Assert.DoesNotContain(GenericResolved, run.Source("Styles.xaml"), StringComparison.Ordinal);
	}

	[Fact]
	public void SuggestsMovingApplicationResourcesToGeneric()
	{
		const string page =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			 x:Class="TestApp.MainPage">
	<Label TextColor="{StaticResource Secondary}" />
</ContentPage>
""";
		var run = Generate(AppCode, null,
			("Themes/Generic.xaml", GenericXaml, null),
			("App.xaml", AppXaml("""<Color x:Key="Secondary">Red</Color>"""), null),
			("MainPage.xaml", page, null));

		var suggestion = Assert.Single(run.WithId("MAUIX2032"));
		Assert.Equal(DiagnosticSeverity.Info, suggestion.Severity);
		Assert.Contains("'Secondary'", suggestion.GetMessage(), StringComparison.Ordinal);
		Assert.EndsWith("MainPage.xaml", suggestion.Location.GetLineSpan().Path, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void WarnsAboutUndefinedKeys(bool hasGeneric)
	{
		const string page =
"""
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			 x:Class="TestApp.MainPage">
	<Label TextColor="{StaticResource Missing}" />
</ContentPage>
""";
		var files = new List<(string, string, bool?)>
		{
			("App.xaml", AppXaml(), null),
			("MainPage.xaml", page, null)
		};
		if (hasGeneric)
			files.Add(("Themes/Generic.xaml", GenericXaml, null));

		var run = Generate(AppCode, null, files.ToArray());

		Assert.Equal(hasGeneric, run.Registration is not null);
		var missing = Assert.Single(run.WithId("MAUIG2065"));
		Assert.Contains("Missing", missing.GetMessage(), StringComparison.Ordinal);
		Assert.Contains("StaticResourceResolver.Resolve(\"Missing\"", run.Source("MainPage.xaml"), StringComparison.Ordinal);
	}

	[Fact]
	public void GenericMetadataSelectsAnotherFile()
	{
		var run = Generate(AppCode, null,
			("Resources/MyGeneric.xaml", GenericXaml, true),
			("App.xaml", AppXaml(), null),
			("MainPage.xaml", MainPageXaml, null));

		Assert.Contains($"{GenericResolved}\"Primary\",", run.Source("MainPage.xaml"), StringComparison.Ordinal);
		Assert.NotNull(run.Registration);
		Assert.Empty(run.WithId("MAUIG2065"));
	}
}
