using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen.SourceGeneratorDriver;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class GenericResourceTests : SourceGenTestsBase
{
	const string GenericResolved = "global::Microsoft.Maui.Controls.Internals.GenericResourceRegistry.GetApplicationResource(";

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
		public App() => InitializeComponent();

		protected override Window CreateWindow(IActivationState? activationState) => new Window();
	}

	public partial class MainPage : ContentPage
	{
		public MainPage() => InitializeComponent();
	}
}
""";

	static string AppXaml(string resources = "", bool wrapResources = true) =>
$"""
<Application xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			 x:Class="TestApp.App">
	<Application.Resources>
		{(wrapResources ? "<ResourceDictionary>" : "")}
{resources}
		{(wrapResources ? "</ResourceDictionary>" : "")}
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
		=> Generate(CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(code)), genericResourceResolution, files);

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
		Assert.Contains($"(global::Microsoft.Maui.Graphics.Color){GenericResolved}\"Primary\")", page, StringComparison.Ordinal);
		Assert.Contains($"(global::Microsoft.Maui.Controls.Style){GenericResolved}\"Headline\")", page, StringComparison.Ordinal);
		Assert.DoesNotContain("StaticResourceResolver", page, StringComparison.Ordinal);
		Assert.Empty(run.Diagnostics);

		var registration = run.Registration;
		Assert.NotNull(registration);
		Assert.Contains("[assembly: global::Microsoft.Maui.Controls.Xaml.GenericResourcesAttribute(typeof(global::__XamlGeneratedCode__.__Type", registration, StringComparison.Ordinal);
		Assert.Contains("[global::System.Runtime.CompilerServices.ModuleInitializer]", registration, StringComparison.Ordinal);
		Assert.Contains("isApplication: true", registration, StringComparison.Ordinal);
	}

	[Fact]
	public void ApplicationResourceTakesPrecedence()
	{
		var run = Generate(AppCode, AppXaml("""<Color x:Key="Primary">Red</Color>"""));

		var page = run.Source("MainPage.xaml");
		Assert.DoesNotContain($"{GenericResolved}\"Primary\")", page, StringComparison.Ordinal);
		Assert.Contains("StaticResourceResolver.Resolve(\"Primary\"", page, StringComparison.Ordinal);
		Assert.Contains($"{GenericResolved}\"Headline\")", page, StringComparison.Ordinal);

		var shadowed = Assert.Single(run.WithId("MAUIX2031"));
		Assert.Contains("'Primary'", shadowed.GetMessage(), StringComparison.Ordinal);
		Assert.EndsWith("App.xaml", shadowed.Location.GetLineSpan().Path, StringComparison.Ordinal);
	}

	[Fact]
	public void ResourcesOfMergedApplicationDictionariesTakePrecedence()
	{
		const string colors =
"""
<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
					xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
	<Color x:Key="Primary">Red</Color>
</ResourceDictionary>
""";
		var appXaml = AppXaml(
"""
			<ResourceDictionary.MergedDictionaries>
				<ResourceDictionary Source="Resources/Styles/Colors.xaml" />
			</ResourceDictionary.MergedDictionaries>
""");
		var run = Generate(AppCode, null,
			("Themes/Generic.xaml", GenericXaml, null),
			("App.xaml", appXaml, null),
			("Resources/Styles/Colors.xaml", colors, null),
			("MainPage.xaml", MainPageXaml, null));

		var page = run.Source("MainPage.xaml");
		Assert.Contains("StaticResourceResolver.Resolve(\"Primary\"", page, StringComparison.Ordinal);
		Assert.Contains($"{GenericResolved}\"Headline\")", page, StringComparison.Ordinal);
		var shadowed = Assert.Single(run.WithId("MAUIX2031"));
		Assert.EndsWith("Colors.xaml", shadowed.Location.GetLineSpan().Path, StringComparison.Ordinal);
	}

	[Fact]
	public void UnresolvableMergedApplicationDictionaryDisablesBuildTimeResolution()
	{
		var appXaml = AppXaml(
"""
			<ResourceDictionary.MergedDictionaries>
				<ResourceDictionary Source="Colors.xaml;assembly=OtherLibrary" />
			</ResourceDictionary.MergedDictionaries>
""");
		var run = Generate(AppCode, appXaml);

		Assert.DoesNotContain(GenericResolved, run.Source("MainPage.xaml"), StringComparison.Ordinal);
		var disabled = Assert.Single(run.WithId("MAUIX2033"));
		Assert.Contains("Colors.xaml;assembly=OtherLibrary", disabled.GetMessage(), StringComparison.Ordinal);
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
		var disabled = Assert.Single(run.WithId("MAUIX2033"));
		Assert.Contains("TestApp.App, TestApp.App2", disabled.GetMessage(), StringComparison.Ordinal);
		Assert.EndsWith("Generic.xaml", disabled.Location.GetLineSpan().Path, StringComparison.Ordinal);
		Assert.NotNull(run.Registration);
	}

	[Theory]
	[InlineData("""Resources["Primary"] = Microsoft.Maui.Graphics.Colors.Red;""")]
	[InlineData("""var palette = Resources; palette["Primary"] = Microsoft.Maui.Graphics.Colors.Red;""")]
	[InlineData("""AddOverrides(Resources);""")]
	public void ApplicationChangingItsResourcesInCodeDisablesBuildTimeResolution(string setup)
	{
		var code = AppCode.Replace("public App() => InitializeComponent();", $$"""
		public App()
		{
			InitializeComponent();
			{{setup}}
		}

		static void AddOverrides(ResourceDictionary dictionary)
			=> dictionary["Primary"] = Microsoft.Maui.Graphics.Colors.Red;
""", StringComparison.Ordinal);
		var run = Generate(code, AppXaml());

		Assert.DoesNotContain(GenericResolved, run.Source("MainPage.xaml"), StringComparison.Ordinal);
		var disabled = Assert.Single(run.WithId("MAUIX2033"));
		Assert.Contains("'TestApp.App' changes its resources in code", disabled.GetMessage(), StringComparison.Ordinal);
	}

	[Fact]
	public void PageChangingItsResourcesInCodeIsResolvedAtRuntime()
	{
		var code = AppCode.Replace("public MainPage() => InitializeComponent();", """
		public MainPage()
		{
			Resources.Add("Primary", Microsoft.Maui.Graphics.Colors.Red);
			InitializeComponent();
		}
""", StringComparison.Ordinal);
		var run = Generate(code, AppXaml());

		Assert.DoesNotContain(GenericResolved, run.Source("MainPage.xaml"), StringComparison.Ordinal);
		Assert.Empty(run.WithId("MAUIX2033"));
	}

	[Fact]
	public void ReadingResourcesInCodeDoesNotDisableBuildTimeResolution()
	{
		var code = AppCode.Replace("public MainPage() => InitializeComponent();", """
		public MainPage()
		{
			InitializeComponent();
			_ = Resources.TryGetValue("Primary", out _);
		}
""", StringComparison.Ordinal);
		var run = Generate(code, AppXaml());

		Assert.Contains($"{GenericResolved}\"Primary\")", run.Source("MainPage.xaml"), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ApplicationDictionaryWithCodeBehindKeepsRuntimeLookup(bool assignedDirectly)
	{
		const string palette =
"""
<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                    x:Class="TestApp.AppColors" />
""";
		const string code = AppCode + """
namespace TestApp
{
	public partial class AppColors : ResourceDictionary
	{
		public AppColors()
		{
			InitializeComponent();
			Add("Primary", Microsoft.Maui.Graphics.Colors.Red);
		}
	}
}
""";
		const string dictionary = """<local:AppColors xmlns:local="clr-namespace:TestApp" />""";
		var app = assignedDirectly
			? AppXaml(dictionary, wrapResources: false)
			: AppXaml($"<ResourceDictionary.MergedDictionaries>{dictionary}</ResourceDictionary.MergedDictionaries>");
		var run = Generate(code, null,
			("Themes/Generic.xaml", GenericXaml, null), ("App.xaml", app, null),
			("AppColors.xaml", palette, null), ("MainPage.xaml", MainPageXaml, null));

		var generated = run.Source("MainPage.xaml");
		Assert.DoesNotContain(GenericResolved, generated, StringComparison.Ordinal);
		Assert.Contains("StaticResourceResolver.Resolve(\"Primary\"", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void UnknownGenericMergeKeepsRuntimeLookupEvenForKnownKeys()
	{
		var generic = GenericXaml.Replace("</ResourceDictionary>", """
	<ResourceDictionary.MergedDictionaries>
		<ResourceDictionary Source="Known.xaml" />
		<ResourceDictionary Source="Palette.xaml;assembly=ThemeLibrary" />
	</ResourceDictionary.MergedDictionaries>
</ResourceDictionary>
""", StringComparison.Ordinal);
		const string known = """
<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
	<Color x:Key="Accent">Red</Color>
</ResourceDictionary>
""";
		var page = MainPageXaml.Replace("TextColor=\"{StaticResource Primary}\"", "BindingContext=\"{StaticResource Accent}\"", StringComparison.Ordinal);
		var run = Generate(AppCode, null, ("Themes/Generic.xaml", generic, null), ("App.xaml", AppXaml(), null),
			("Themes/Known.xaml", known, null), ("MainPage.xaml", page, null));

		Assert.Contains("StaticResourceResolver.Resolve(\"Accent\"", run.Source("MainPage.xaml"), StringComparison.Ordinal);
		Assert.Contains("Palette.xaml;assembly=ThemeLibrary", Assert.Single(run.WithId("MAUIX2033")).GetMessage(), StringComparison.Ordinal);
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
		var run = Generate(code, null,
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
	public void ApplicationWithoutGenericRegistersAReferencedThemeUsedOnlyByKey()
	{
		var cancellationToken = TestContext.Current.CancellationToken;
		var library = CreateMauiCompilation("ThemeLibrary");
		var theme = Generate(library, null, ("Themes/Generic.xaml", GenericXaml.Replace("Primary", "LibraryAccent", StringComparison.Ordinal), null));
		using var image = new MemoryStream();
		var emit = library.AddSyntaxTrees(theme.Sources.Select(source => CSharpSyntaxTree.ParseText(source.Value,
			path: source.Key, cancellationToken: cancellationToken))).Emit(image, cancellationToken: cancellationToken);
		Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));

		var app = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(AppCode, cancellationToken: cancellationToken))
			.AddReferences(MetadataReference.CreateFromImage(image.ToArray()));
		var run = Generate(app, null, ("App.xaml", AppXaml(), null),
			("MainPage.xaml", MainPageXaml.Replace("Primary", "LibraryAccent", StringComparison.Ordinal), null));

		Assert.Contains("StaticResourceResolver.Resolve(\"LibraryAccent\"", run.Source("MainPage.xaml"), StringComparison.Ordinal);
		Assert.Contains("global::__XamlGeneratedCode__.__GenericResources_5468656D654C696272617279.EnsureRegistered();", run.Registration, StringComparison.Ordinal);
		Assert.Empty(run.WithId("MAUIG2065"));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void GenericFactoryRequiresAConstructorThatSetsRequiredMembers(bool setsRequiredMembers)
	{
		var generic = GenericXaml.Replace("xmlns:x=\"http://schemas.microsoft.com/winfx/2009/xaml\">",
			"xmlns:x=\"http://schemas.microsoft.com/winfx/2009/xaml\" x:Class=\"TestApp.Theme\">", StringComparison.Ordinal);
		var attribute = setsRequiredMembers ? "[System.Diagnostics.CodeAnalysis.SetsRequiredMembers]" : "";
		var code = $$"""
namespace TestApp
{
	public partial class Theme : Microsoft.Maui.Controls.ResourceDictionary
	{
		public required string Name { get; init; }

		{{attribute}}
		public Theme()
		{
			Name = "Theme";
			InitializeComponent();
		}
	}
}
""";
		var run = Generate(code, null, ("Themes/Generic.xaml", generic, null));

		Assert.Equal(setsRequiredMembers, run.Registration is not null);
		if (!setsRequiredMembers)
			Assert.Contains("required members", Assert.Single(run.WithId("MAUIX2033")).GetMessage(), StringComparison.Ordinal);
	}

	[Fact]
	public void OptingOutResolvesAtRuntimeWithoutWarning()
	{
		var code = AppCode + """

namespace TestApp
{
	public class App2 : Microsoft.Maui.Controls.Application
	{
	}
}
""";
		var run = Generate(code, AppXaml(), genericResourceResolution: false);

		Assert.DoesNotContain(GenericResolved, run.Source("MainPage.xaml"), StringComparison.Ordinal);
		Assert.Empty(run.WithId("MAUIX2033"));
		Assert.NotNull(run.Registration);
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

		Assert.Contains($"{GenericResolved}\"Primary\")", run.Source("MainPage.xaml"), StringComparison.Ordinal);
		Assert.NotNull(run.Registration);
		Assert.Empty(run.WithId("MAUIG2065"));
	}
}
