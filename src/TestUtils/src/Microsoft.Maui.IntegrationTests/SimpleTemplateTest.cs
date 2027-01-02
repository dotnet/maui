using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace Microsoft.Maui.IntegrationTests;

[Trait("Category", "Build")]
public class SimpleTemplateTest : BaseTemplateTests
{
	public SimpleTemplateTest(IntegrationTestFixture fixture, ITestOutputHelper output) : base(fixture, output) { }

	[Theory]
	[InlineData(null, "Platforms/Android/AndroidManifest.xml")]
	[InlineData("CustomManifest.xml", "CustomManifest.xml")]
	public void AndroidDesignTimeBuildFindsManifestBeforeRestore(string? customManifest, string expectedManifest)
	{
		SetTestIdentifier(customManifest);
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");
		var framework = $"{DotNetCurrent}-android";

		Assert.True(DotnetInternal.New("maui", projectDir, DotNetCurrent, "--no-restore", output: _output),
			"Unable to create the MAUI app without restoring.");
		Assert.False(File.Exists(Path.Combine(projectDir, "obj", "project.assets.json")));

		if (customManifest is not null)
		{
			File.Copy(Path.Combine(projectDir, "Platforms", "Android", "AndroidManifest.xml"), Path.Combine(projectDir, customManifest));
			var project = XDocument.Load(projectFile);
			project.Root!.Add(new XElement("PropertyGroup", new XElement("AndroidManifest", customManifest)));
			project.Save(projectFile);
		}

		var resultFile = Path.Combine(projectDir, "manifest-properties.json");
		var arguments = $"\"{projectFile}\" -nologo -p:TargetFramework={framework} -p:DesignTimeBuild=true " +
			$"-getProperty:AndroidManifest,MauiWorkloadTargetFramework -getResultOutputFile:\"{resultFile}\"";
		var output = DotnetInternal.RunForOutput("msbuild", arguments, out var exitCode, output: _output);
		Assert.True(exitCode == 0, $"MSBuild manifest evaluation failed:{Environment.NewLine}{output}");

		using var result = JsonDocument.Parse(File.ReadAllText(resultFile));
		var properties = result.RootElement.GetProperty("Properties");
		Assert.Equal(DotNetCurrent, properties.GetProperty("MauiWorkloadTargetFramework").GetString());
		Assert.Equal(expectedManifest, properties.GetProperty("AndroidManifest").GetString()?.Replace('\\', '/'));
	}

	[Theory]
	[InlineData("maui")]
	[InlineData("maui-blazor")]
	[InlineData("maui-blazor-web")]
	public void SingleProjectAppHasMsixCapabilityBeforeRestore(string id)
	{
		SetTestIdentifier(id);
		var name = Path.GetFileName(TestDirectory);
		var projectDirectory = id == "maui-blazor-web" ? Path.Combine(TestDirectory, name) : TestDirectory;
		var projectFile = Path.Combine(projectDirectory, $"{name}.csproj");
		Assert.True(DotnetInternal.New(id, TestDirectory, DotNetCurrent, id == "maui" ? "--no-restore" : null, output: _output),
			$"Unable to create the {id} template without restoring.");
		Assert.False(File.Exists(Path.Combine(projectDirectory, "obj", "project.assets.json")));

		var resultFile = Path.Combine(TestDirectory, "capabilities.json");
		foreach (var frameworkArgs in new[] { "", $"-p:TargetFramework={DotNetCurrent}-windows10.0.19041.0 -p:EnableWindowsTargeting=true " })
		{
			var arguments = $"\"{projectFile}\" -nologo -p:DesignTimeBuild=true -p:SkipMauiWorkloadManifest=true " +
				$"{frameworkArgs}-getItem:ProjectCapability -getResultOutputFile:\"{resultFile}\"";
			var output = DotnetInternal.RunForOutput("msbuild", arguments, out var exitCode, output: _output);
			Assert.True(exitCode == 0, $"MSBuild capability evaluation failed:{Environment.NewLine}{output}");

			using var result = JsonDocument.Parse(File.ReadAllText(resultFile));
			var capabilities = result.RootElement.GetProperty("Items").GetProperty("ProjectCapability").EnumerateArray();
			Assert.Single(capabilities, item => item.GetProperty("Identity").GetString() == "Msix");
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void WorkloadPreservesMsixCapabilityBeforeRestore(bool declaresCapability)
	{
		SetTestIdentifier(declaresCapability);
		var projectFile = Path.Combine(TestDirectory, "ExistingApp.csproj");
		var capability = declaresCapability ? """<ProjectCapability Include="Msix" />""" : "";
		File.WriteAllText(projectFile, $"""
			<Project Sdk="Microsoft.NET.Sdk">
			  <PropertyGroup>
			    <TargetFramework>{DotNetCurrent}-windows10.0.19041.0</TargetFramework>
			    <UseMaui>true</UseMaui>
			    <SingleProject>true</SingleProject>
			  </PropertyGroup>
			  <ItemGroup>
			    <PackageReference Include="Microsoft.Maui.Controls" Version="$(MauiVersion)" />
			    {capability}
			  </ItemGroup>
			</Project>
			""");

		var resultFile = Path.Combine(TestDirectory, "capabilities.json");
		var arguments = $"\"{projectFile}\" -nologo -p:DesignTimeBuild=true -p:EnableWindowsTargeting=true " +
			$"-getProperty:MauiWorkloadTargetFramework,MauiWorkloadVersion -getItem:ProjectCapability,PackageReference -getResultOutputFile:\"{resultFile}\"";
		var output = DotnetInternal.RunForOutput("msbuild", arguments, out var exitCode, output: _output);
		Assert.True(exitCode == 0, $"MSBuild capability evaluation failed:{Environment.NewLine}{output}");

		using var result = JsonDocument.Parse(File.ReadAllText(resultFile));
		var properties = result.RootElement.GetProperty("Properties");
		Assert.Equal(DotNetCurrent, properties.GetProperty("MauiWorkloadTargetFramework").GetString());
		var items = result.RootElement.GetProperty("Items");
		var capabilities = items.GetProperty("ProjectCapability").EnumerateArray();
		Assert.Single(capabilities, item => item.GetProperty("Identity").GetString() == "Msix");
		var controls = Assert.Single(items.GetProperty("PackageReference").EnumerateArray(),
			item => item.GetProperty("Identity").GetString() == "Microsoft.Maui.Controls");
		var workloadVersion = properties.GetProperty("MauiWorkloadVersion").GetString();
		Assert.False(string.IsNullOrEmpty(workloadVersion));
		Assert.Equal(workloadVersion, controls.GetProperty("Version").GetString());
	}

	[Fact]
	public void GeneratedAppPinsMauiPackageVersion()
	{
		SetTestIdentifier();
		const string overrideVersion = "1.2.3";
		var projectDirectory = TestDirectory;
		var projectFile = Path.Combine(projectDirectory, $"{Path.GetFileName(projectDirectory)}.csproj");
		Assert.True(DotnetInternal.New("maui", projectDirectory, DotNetCurrent, "--no-restore", output: _output),
			"Unable to create the MAUI app without restoring.");

		var project = XDocument.Load(projectFile);
		Assert.Empty(project.Descendants("MauiVersion"));
		var controlsReference = Assert.Single(GetMauiPackageReferences(project));
		Assert.Equal("Microsoft.Maui.Controls", (string?)controlsReference.Attribute("Include"));
		Assert.Equal(MauiPackageVersion, (string?)controlsReference.Attribute("Version"));

		var propsFile = Path.Combine(projectDirectory, "Directory.Build.props");
		var props = XDocument.Load(propsFile);
		props.Root!.Add(new XElement("PropertyGroup", new XElement("MauiVersion", overrideVersion)));
		props.Save(propsFile);

		var resultFile = Path.Combine(projectDirectory, "package-references.json");
		var arguments = $"\"{projectFile}\" -nologo -p:SkipMauiWorkloadManifest=true " +
			$"-getProperty:MauiVersion -getItem:PackageReference -getResultOutputFile:\"{resultFile}\"";
		var output = DotnetInternal.RunForOutput("msbuild", arguments, out var exitCode, output: _output);
		Assert.True(exitCode == 0, $"MSBuild package reference evaluation failed:{Environment.NewLine}{output}");

		using var result = JsonDocument.Parse(File.ReadAllText(resultFile));
		Assert.Equal(overrideVersion, result.RootElement.GetProperty("Properties").GetProperty("MauiVersion").GetString());
		var references = result.RootElement.GetProperty("Items").GetProperty("PackageReference").EnumerateArray();
		var controls = Assert.Single(references, item => item.GetProperty("Identity").GetString() == "Microsoft.Maui.Controls");
		Assert.Equal(MauiPackageVersion, controls.GetProperty("Version").GetString());
	}

	[Theory]
	// Parameters: short name, target framework, build config, use pack target, additionalDotNetNewParams, additionalDotNetBuildParams
	[InlineData("maui", DotNetPrevious, "Debug", false, "", "")]
	[InlineData("maui", DotNetPrevious, "Release", false, "", "")]
	[InlineData("maui", DotNetCurrent, "Debug", false, "", "")]
	[InlineData("maui", DotNetCurrent, "Release", false, "", "TrimMode=partial")]
	[InlineData("maui", DotNetCurrent, "Debug", false, "--sample-content", "")]
	[InlineData("maui", DotNetCurrent, "Release", false, "--sample-content", "TrimMode=partial")]
	[InlineData("maui", DotNetCurrent, "Debug", false, "--sample-content", "UseMonoRuntime=false")]
	[InlineData("maui", DotNetCurrent, "Release", false, "--sample-content", "UseMonoRuntime=false EnablePreviewFeatures=true")]
	[InlineData("maui", DotNetCurrent, "Debug", false, "--with-avalonia", "")]
	[InlineData("maui", DotNetCurrent, "Release", false, "--with-avalonia", "TrimMode=partial")]
	[InlineData("maui-blazor", DotNetPrevious, "Debug", false, "", "")]
	[InlineData("maui-blazor", DotNetPrevious, "Release", false, "", "")]
	[InlineData("maui-blazor", DotNetCurrent, "Debug", false, "", "")]
	[InlineData("maui-blazor", DotNetCurrent, "Release", false, "", "TrimMode=partial")]
	[InlineData("maui-blazor", DotNetCurrent, "Debug", false, "--empty", "")]
	[InlineData("maui-blazor", DotNetCurrent, "Release", false, "--empty", "TrimMode=partial")]
	[InlineData("mauilib", DotNetPrevious, "Debug", true, "", "")]
	[InlineData("mauilib", DotNetPrevious, "Release", true, "", "")]
	[InlineData("mauilib", DotNetCurrent, "Debug", true, "", "")]
	[InlineData("mauilib", DotNetCurrent, "Release", true, "", "TrimMode=partial")]
	public void Build(string id, string framework, string config, bool shouldPack, string additionalDotNetNewParams, string additionalDotNetBuildParams)
	{
		SetTestIdentifier(id, framework, config, shouldPack, additionalDotNetNewParams, additionalDotNetBuildParams);
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");
		var usesAvalonia = additionalDotNetNewParams.Contains("--with-avalonia", StringComparison.Ordinal);
		var newParams = usesAvalonia ? $"{additionalDotNetNewParams} --no-restore" : additionalDotNetNewParams;

		Assert.True(DotnetInternal.New(id, projectDir, framework, newParams, output: _output),
			$"Unable to create template {id}. Check test output for errors.");


		if (shouldPack)
			FileUtilities.ReplaceInFile(projectFile,
				"</Project>",
				"<PropertyGroup><Version>1.0.0-preview.1</Version></PropertyGroup></Project>");

		var buildProps = BuildProps;

		if (usesAvalonia)
		{
			buildProps.RemoveAll(p => p.StartsWith("RestoreConfigFile=", StringComparison.Ordinal));
			buildProps.Add($"RestoreConfigFile={CreateAvaloniaNuGetConfig(projectDir)}");
		}

		if (additionalDotNetBuildParams is not "" and not null)
		{
			additionalDotNetBuildParams.Split(" ").ToList().ForEach(p => buildProps.Add(p));
		}

		string target = shouldPack ? "Pack" : "";
		Assert.True(DotnetInternal.Build(projectFile, config, target: target, properties: buildProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");
	}

	[Fact]
	public void SampleTaskListOmitsDescriptionOnlyOnApplePlatforms()
	{
		Assert.True(DotnetInternal.New("maui", TestDirectory, DotNetCurrent, "--sample-content --no-restore", output: _output),
			"Unable to create the MAUI sample-content template. Check test output for errors.");

		XNamespace maui = "http://schemas.microsoft.com/dotnet/2021/maui";
		XNamespace x = "http://schemas.microsoft.com/winfx/2009/xaml";
		// MAUI supplies these namespaces implicitly when loading the generated XAML.
		var nameTable = new NameTable();
		var namespaces = new XmlNamespaceManager(nameTable);
		namespaces.AddNamespace("", maui.NamespaceName);
		namespaces.AddNamespace("x", x.NamespaceName);
		using var pageFile = File.OpenRead(Path.Combine(TestDirectory, "Pages", "MainPage.xaml"));
		using var reader = XmlReader.Create(
			pageFile, new XmlReaderSettings(), new XmlParserContext(nameTable, namespaces, null, XmlSpace.None));
		var page = XDocument.Load(reader);
		var tasks = Assert.Single(page.Descendants(maui + "CollectionView"),
			view => (string?)view.Attribute(x + "Name") == "TasksCollectionView");

		Assert.Null(tasks.Attribute("SemanticProperties.Description"));
		var description = Assert.Single(tasks.Elements(maui + "SemanticProperties.Description"));
		var onPlatform = Assert.Single(description.Elements());
		Assert.Equal(maui + "OnPlatform", onPlatform.Name);
		Assert.Equal("Tasks", (string?)onPlatform.Attribute("Default"));

		// A description turns the native Apple collection into a single VoiceOver element.
		var nullPlatforms = new List<string>();
		foreach (var entry in onPlatform.Elements())
		{
			Assert.Equal(maui + "On", entry.Name);
			if (entry.Attribute("Value") is { } value)
			{
				Assert.Equal("{x:Null}", value.Value);
				Assert.Empty(entry.Elements());
			}
			else
			{
				Assert.Equal(x + "Null", Assert.Single(entry.Elements()).Name);
			}

			var platforms = Assert.IsType<XAttribute>(entry.Attribute("Platform"));
			nullPlatforms.AddRange(platforms.Value.Split(',', StringSplitOptions.TrimEntries));
		}

		Assert.Equal(new[] { "MacCatalyst", "iOS" }, nullPlatforms.Order(StringComparer.Ordinal));
	}

	[Theory]
	[InlineData("true")]
	[InlineData("false")]
	public void PackagedQueryPropertyGeneratorLoadsWithBindingInterceptorsSetting(string bindingInterceptorsSupport)
	{
		SetTestIdentifier(bindingInterceptorsSupport);
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New("mauilib", projectDir, DotNetCurrent, output: _output),
			$"Unable to create template mauilib. Check test output for errors.");
		File.WriteAllText(Path.Combine(projectDir, "QueryPropertyModel.cs"), """
			using Microsoft.Maui.Controls;

			namespace PackagedAnalyzerConsumer;

			[QueryProperty(nameof(Value), "value")]
			public partial class QueryPropertyModel
			{
				public string Value { get; set; } = "";
			}

			public static class BindingConsumer
			{
				public static void Bind(Label target) =>
					target.SetBinding(Label.TextProperty, static (BindingModel model) => model.Text);
			}

			public sealed class BindingModel
			{
				public string Text { get; set; } = "";
			}
			""");

		var buildProps = BuildProps;
		var generatedFilesDirectory = Path.Combine(projectDir, "obj", "generated");
		buildProps.Add($"_MauiBindingInterceptorsSupport={bindingInterceptorsSupport}");
		buildProps.Add("UseSharedCompilation=false");
		buildProps.Add("EmitCompilerGeneratedFiles=true");
		buildProps.Add($"CompilerGeneratedFilesOutputPath={generatedFilesDirectory}");

		Assert.True(DotnetInternal.Build(projectFile, "Debug", framework: $"{DotNetCurrent}-android", properties: buildProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build with _MauiBindingInterceptorsSupport={bindingInterceptorsSupport}.");
		var generatedFiles = Directory.GetFiles(generatedFilesDirectory, "*.g.cs", SearchOption.AllDirectories);
		Assert.Single(generatedFiles, path => path.EndsWith("QueryProperties.g.cs", StringComparison.Ordinal));
		Assert.Equal(
			bool.Parse(bindingInterceptorsSupport),
			generatedFiles.Any(path => Path.GetFileName(path).StartsWith("BindingSourceGen-", StringComparison.Ordinal)));
	}

	[Theory]
	[InlineData("maui")]
	[InlineData("maui-blazor")]
	[InlineData("mauilib")]
	public void NewProjectIncludesGitIgnore(string id)
	{
		SetTestIdentifier(id);
		var projectDir = TestDirectory;

		Assert.True(DotnetInternal.New(id, projectDir, DotNetCurrent, output: _output),
			$"Unable to create template {id}. Check test output for errors.");

		AssertIncludesRootGitIgnore(projectDir);
	}

	[Fact]
	public void SideBySideTemplateHelpIncludesSampleContentOnce()
	{
		var legacyTemplateDir = Path.Combine(TestDirectory, "legacy-template");
		var legacyTemplateConfigDir = Path.Combine(legacyTemplateDir, ".template.config");
		var customHive = Path.Combine(TestDirectory, "template-hive");
		Directory.CreateDirectory(legacyTemplateConfigDir);

		File.WriteAllText(Path.Combine(legacyTemplateConfigDir, "template.json"), """
			{
			  "$schema": "http://json.schemastore.org/template",
			  "author": "Microsoft",
			  "identity": "Microsoft.Maui.MauiApp.CSharp.10.0",
			  "groupIdentity": "Microsoft.Maui.App",
			  "precedence": "10",
			  "name": ".NET MAUI App",
			  "shortName": "maui",
			  "sourceName": "MauiApp.1",
			  "symbols": {
			    "IncludeSampleContent": {
			      "type": "parameter",
			      "datatype": "bool",
			      "defaultValue": "false",
			      "displayName": "_Include sample content",
			      "description": "Configures whether to add sample pages and functionality to demonstrate basic usage patterns."
			    }
			  }
			}
			""");
		File.WriteAllText(Path.Combine(legacyTemplateConfigDir, "dotnetcli.host.json"), """
			{
			  "$schema": "https://json.schemastore.org/dotnetcli.host",
			  "symbolInfo": {
			    "IncludeSampleContent": {
			      "longName": "sample-content",
			      "shortName": "sc"
			    }
			  }
			}
			""");
		File.WriteAllText(Path.Combine(legacyTemplateDir, "MauiApp.1.csproj"), "<Project />");

		var mauiDirectory = TestEnvironment.GetMauiDirectory();
		var templateFileName = $"Microsoft.Maui.Templates.{DotNetCurrent.Split('.')[0]}.{MauiPackageVersion}.nupkg";
		var templatePack = Path.Combine(mauiDirectory, "artifacts", templateFileName);
		if (!File.Exists(templatePack) && !TestEnvironment.IsRunningOnCI)
			templatePack = Path.Combine(mauiDirectory, ".dotnet", "template-packs", templateFileName);
		Assert.True(File.Exists(templatePack), $"Template pack '{templatePack}' does not exist.");

		var installOutput = DotnetInternal.RunForOutput(
			"new",
			$"--debug:custom-hive \"{customHive}\" install \"{legacyTemplateDir}\" \"{templatePack}\"",
			out int installExitCode,
			output: _output);
		_output.WriteLine(installOutput);
		Assert.True(installExitCode == 0, "Unable to install side-by-side template packs.");

		var helpOutput = DotnetInternal.RunForOutput(
			"new",
			$"--debug:custom-hive \"{customHive}\" maui --help",
			out int helpExitCode,
			output: _output);
		_output.WriteLine(helpOutput);
		Assert.True(helpExitCode == 0, "Unable to show side-by-side template help.");
		AssertContains("--ui", helpOutput);
		AssertContains("in the XAML experience.", helpOutput);
		var sampleContentOptionCount = 0;
		using var helpReader = new StringReader(helpOutput);
		while (helpReader.ReadLine() is { } line)
		{
			if (line.Contains("--sample-content", StringComparison.Ordinal))
				sampleContentOptionCount++;
		}
		Assert.Equal(1, sampleContentOptionCount);

		foreach (var (options, expectAvalonia) in new[]
		{
			("--ui csharp --sample-content --no-restore", false),
			("--ui csharp --sample-content --with-avalonia --no-restore", true),
		})
		{
			var projectDir = Path.Combine(TestDirectory, expectAvalonia ? "csharp-sample-avalonia" : "csharp-sample");
			var commandOutput = DotnetInternal.RunForOutput(
				"new",
				$"--debug:custom-hive \"{customHive}\" maui -o \"{projectDir}\" -f {DotNetCurrent} {options}",
				out int exitCode,
				output: _output);
			Assert.True(exitCode == 0, $"Unable to create side-by-side template with '{options}'.");
			AssertContains("Warning: The sample content option was not applied.", commandOutput);
			AssertDoesNotContain("Warning: The Avalonia option was not applied.", commandOutput);
			Assert.False(Directory.Exists(Path.Combine(projectDir, "Pages")));

			var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");
			var projectContent = File.ReadAllText(projectFile);
			Assert.Equal(expectAvalonia, projectContent.Contains("Avalonia.Controls.Maui", StringComparison.Ordinal));
		}
	}

	[Theory]
	[InlineData(DotNetCurrent, "Debug", "", "")]
	[InlineData(DotNetCurrent, "Release", "", "TrimMode=partial")]
	public void BuildMauiCSharpUI(string framework, string config, string additionalDotNetNewParams, string additionalDotNetBuildParams)
	{
		SetTestIdentifier(framework, config, additionalDotNetNewParams, additionalDotNetBuildParams);
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		var dotnetNewParams = $"--ui csharp --no-restore {additionalDotNetNewParams}".TrimEnd();
		Assert.True(DotnetInternal.New("maui", projectDir, framework, dotnetNewParams, output: _output),
			"Unable to create template maui with --ui csharp. Check test output for errors.");

		var mainPageFile = Path.Combine(projectDir, "MainPage.cs");
		var appFile = Path.Combine(projectDir, "App.cs");
		var appXamlFile = Path.Combine(projectDir, "App.xaml");
		var appShellFile = Path.Combine(projectDir, "AppShell.cs");
		Assert.True(File.Exists(appFile));
		Assert.True(File.Exists(appShellFile));
		Assert.True(File.Exists(mainPageFile));
		Assert.True(File.Exists(appXamlFile));
		Assert.True(File.Exists(Path.Combine(projectDir, "Resources", "Images", "dotnet_bot.png")));
		Assert.False(File.Exists(Path.Combine(projectDir, "App.xaml.cs")));
		Assert.False(File.Exists(Path.Combine(projectDir, "AppShell.xaml")));
		Assert.False(File.Exists(Path.Combine(projectDir, "AppShell.xaml.cs")));
		Assert.False(File.Exists(Path.Combine(projectDir, "MainPage.xaml")));
		Assert.False(File.Exists(Path.Combine(projectDir, "MainPage.xaml.cs")));
		Assert.False(File.Exists(Path.Combine(projectDir, "Resources", "Styles", "AppStyles.xaml")));
		Assert.False(Directory.Exists(Path.Combine(projectDir, "Pages")));

		var mainPageContent = File.ReadAllText(mainPageFile);
		var appContent = File.ReadAllText(appFile);
		var appShellContent = File.ReadAllText(appShellFile);
		var appXamlContent = File.ReadAllText(appXamlFile);
		var mauiProgramContent = File.ReadAllText(Path.Combine(projectDir, "MauiProgram.cs"));
		var projectContent = File.ReadAllText(projectFile);
		AssertContains("Margin = new Thickness(0, 20, 0, 0)", mainPageContent);
		AssertContains("SemanticProperties.SetDescription(logo, \"dot net bot riding a rocket\")", mainPageContent);
		AssertContains("SetDynamicResource(VisualElement.StyleProperty, \"Headline\")", mainPageContent);
		AssertContains("SetDynamicResource(VisualElement.StyleProperty, \"SubHeadline\")", mainPageContent);
		AssertDoesNotContain("HorizontalOptions = LayoutOptions.Center", mainPageContent);
		AssertDoesNotContain("FontSize = 18", mainPageContent);
		AssertDoesNotContain("FontAttributes = FontAttributes.Bold", mainPageContent);
		AssertContains("HorizontalOptions = LayoutOptions.Fill", mainPageContent);
		AssertContains("InitializeComponent();", appContent);
		AssertContains($"Title = \"{Path.GetFileName(projectDir)}\";", appShellContent);
		AssertContains("Resources/Styles/Colors.xaml", appXamlContent);
		AssertContains("Resources/Styles/Styles.xaml", appXamlContent);
		AssertDoesNotContain("CommunityToolkit.Maui", projectContent);
		AssertDoesNotContain("CommunityToolkit.Mvvm", projectContent);
		AssertDoesNotContain("Syncfusion.Maui.Toolkit", projectContent);
		AssertDoesNotContain("UseMauiCommunityToolkit", mauiProgramContent);
		AssertDoesNotContain("ConfigureSyncfusionToolkit", mauiProgramContent);

		var buildProps = BuildProps;

		if (additionalDotNetBuildParams is not "" and not null)
		{
			additionalDotNetBuildParams.Split(" ").ToList().ForEach(p => buildProps.Add(p));
		}

		Assert.True(DotnetInternal.Build(projectFile, config, properties: buildProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");
	}

	[Theory]
	[InlineData("maui", DotNetPrevious, "Debug")]
	public void InstallPackagesIntoUnsupportedTfmFails(string id, string framework, string config)
	{
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New(id, projectDir, framework, output: _output),
			$"Unable to create template {id}. Check test output for errors.");

		SetMauiPackageVersion(projectFile, MauiPackageVersion);

		Assert.False(DotnetInternal.Build(projectFile, config, properties: BuildProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(projectFile)} built, but should not have. Check test output/attachments for why.");
	}

	[Theory]
	// with spaces
	[InlineData("maui", "Project Space", "projectspace")]
	[InlineData("maui-blazor", "Project Space", "projectspace")]
	[InlineData("mauilib", "Project Space", "projectspace")]
	[InlineData("maui", "Project@Symbol", "projectsymbol")]
	[InlineData("maui-blazor", "Project@Symbol", "projectsymbol")]
	[InlineData("mauilib", "Project@Symbol", "projectsymbol")]
	public void BuildsWithSpecialCharacters(string id, string projectName, string expectedId)
	{
		var projectDir = Path.Combine(TestDirectory, projectName);
		var projectFile = Path.Combine(projectDir, $"{projectName}.csproj");

		Assert.True(DotnetInternal.New(id, projectDir, DotNetCurrent, output: _output),
			$"Unable to create template {id}. Check test output for errors.");

		// libraries do not have application IDs
		if (id != "mauilib")
		{
			var doc = XDocument.Load(projectFile);

			// Check the app ID got invalid characters removed
			var appId = doc.Root!
				.Elements("PropertyGroup")
				.Elements("ApplicationId")
				.Single()
				.Value;
			Assert.Equal($"com.companyname.{expectedId}", appId);

			// Check the app title matches the project name exactly (it might have been XML-encoded, but loading the document decodes that)
			var appTitle = doc.Root!
				.Elements("PropertyGroup")
				.Elements("ApplicationTitle")
				.Single()
				.Value;
			Assert.Equal(projectName, appTitle);
		}

		Assert.True(DotnetInternal.Build(projectFile, "Debug", properties: BuildProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");
	}

	[Theory]
	[InlineData("maui", DotNetPrevious, "Debug", false)]
	[InlineData("maui", DotNetPrevious, "Release", false)]
	[InlineData("maui-blazor", DotNetPrevious, "Debug", false)]
	[InlineData("maui-blazor", DotNetPrevious, "Release", false)]
	[InlineData("mauilib", DotNetPrevious, "Debug", true)]
	[InlineData("mauilib", DotNetPrevious, "Release", true)]
	public void BuildWithExplicitMauiPackageVersion(string id, string framework, string config, bool shouldPack)
	{
		// Choose a release distinct from the version provisioned by the previous workload.
		const string version = "11.0.0";
		var versions = XDocument.Load(Path.Combine(TestEnvironment.GetMauiDirectory(), "eng", "Versions.props"));
		Assert.NotEqual(version, versions.Descendants("MicrosoftMauiPreviousDotNetReleasedVersion").Single().Value);

		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New(id, projectDir, framework, output: _output),
			$"Unable to create template {id}. Check test output for errors.");

		if (shouldPack)
			FileUtilities.ReplaceInFile(projectFile,
				"</Project>",
				"<PropertyGroup><Version>1.0.0-preview.1</Version></PropertyGroup></Project>");

		var packageIds = SetMauiPackageVersion(projectFile, version);

		string target = shouldPack ? "Pack" : "";
		Assert.True(DotnetInternal.Build(projectFile, config, target: target, properties: BuildProps, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");

		using var assets = JsonDocument.Parse(File.ReadAllText(Path.Combine(projectDir, "obj", "project.assets.json")));
		foreach (var targetFramework in assets.RootElement.GetProperty("targets").EnumerateObject())
		{
			foreach (var packageId in packageIds)
				Assert.True(targetFramework.Value.TryGetProperty($"{packageId}/{version}", out _),
					$"Target {targetFramework.Name} did not resolve {packageId} version {version}.");
		}
	}

	static IEnumerable<XElement> GetMauiPackageReferences(XDocument project) =>
		project.Descendants("PackageReference")
			.Where(p => ((string?)p.Attribute("Include"))?.StartsWith("Microsoft.Maui.", StringComparison.Ordinal) == true ||
				(string?)p.Attribute("Include") == "Microsoft.AspNetCore.Components.WebView.Maui");

	static string[] SetMauiPackageVersion(string projectFile, string version)
	{
		var project = XDocument.Load(projectFile);
		var references = GetMauiPackageReferences(project).ToArray();
		Assert.NotEmpty(references);
		foreach (var reference in references)
			reference.SetAttributeValue("Version", version);
		project.Save(projectFile);
		return references.Select(reference => reference.Attribute("Include")!.Value).ToArray();
	}

#if ENABLE_PREVIOUS_TFM_BUILDS
	[Theory]
	[InlineData("maui", "Debug", false)]
	[InlineData("maui", "Release", false)]
	[InlineData("maui-blazor", "Debug", false)]
	[InlineData("maui-blazor", "Release", false)]
	[InlineData("mauilib", "Debug", true)]
	[InlineData("mauilib", "Release", true)]
	public void PreviousDotNetCanUseLatestMaui(string id, string config, bool shouldPack)
	{
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New(id, projectDir, DotNetPrevious, output: _output),
			$"Unable to create template {id}. Check test output for errors.");

		if (shouldPack)
			FileUtilities.ReplaceInFile(projectFile,
				"</Project>",
				"<PropertyGroup><Version>1.0.0-preview.1</Version></PropertyGroup></Project>");

		SetMauiPackageVersion(projectFile, MauiPackageVersion);
		FileUtilities.ReplaceInFile(projectFile,
			"</Project>",
			"""
			  <PropertyGroup>
				<NoWarn>$(NoWarn);CS0618</NoWarn>
			  </PropertyGroup>
			</Project>
			""");

		string target = shouldPack ? "Pack" : "";
		Assert.True(DotnetInternal.Build(projectFile, config, target: target, properties: BuildProps, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");
	}
#endif

	[Fact]
	public void BuildHandlesBadFilesInImages()
	{
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New("maui", projectDir, DotNetCurrent, output: _output),
			$"Unable to create template maui. Check test output for errors.");

		File.WriteAllText(Path.Combine(projectDir, "Resources", "Images", ".DS_Store"), "Boom!");

		Assert.True(DotnetInternal.Build(projectFile, "Debug", properties: BuildProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");
	}

	/// <summary>
	/// Tests the scenario where a .NET MAUI Library specifically uses UseMauiCore instead of UseMaui.
	/// </summary>
	[Theory]
	[InlineData("mauilib", DotNetPrevious, "Debug")]
	[InlineData("mauilib", DotNetPrevious, "Release")]
	[InlineData("mauilib", DotNetCurrent, "Debug")]
	[InlineData("mauilib", DotNetCurrent, "Release")]
	public void PackCoreLib(string id, string framework, string config)
	{
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New(id, projectDir, framework, output: _output),
			$"Unable to create template {id}. Check test output for errors.");

		var projectSectionsToReplace = new Dictionary<string, string>()
		{
			{ "UseMaui", "UseMauiCore" }, // This is the key part of the test
			{ "SingleProject", "EnablePreviewMsixTooling" },
		};
		if (framework != "net7.0")
		{
			// The project must reference the MAUI Core package explicitly; <UseMauiCore> does not add package references.
			projectSectionsToReplace.Add("Include=\"Microsoft.Maui.Controls\"", "Include=\"Microsoft.Maui.Core\"");
		}

		FileUtilities.ReplaceInFile(projectFile, projectSectionsToReplace);
		Directory.Delete(Path.Combine(projectDir, "Platforms"), recursive: true);

		Assert.True(DotnetInternal.Build(projectFile, config, properties: BuildProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");

		if (framework == DotNetCurrent)
		{
			var resultFile = Path.Combine(projectDir, "core-capabilities.json");
			var arguments = $"\"{projectFile}\" -nologo -p:TargetFramework={framework}-android -p:Configuration={config} " +
				$"-p:SkipMauiWorkloadManifest=true -getItem:ProjectCapability -getResultOutputFile:\"{resultFile}\"";
			var output = DotnetInternal.RunForOutput("msbuild", arguments, out var exitCode, output: _output);
			Assert.True(exitCode == 0, $"MSBuild capability evaluation failed:{Environment.NewLine}{output}");

			using var result = JsonDocument.Parse(File.ReadAllText(resultFile));
			var capabilities = result.RootElement.GetProperty("Items").GetProperty("ProjectCapability").EnumerateArray();
			Assert.Single(capabilities, item => item.GetProperty("Identity").GetString() == "MauiCore");
		}
	}

	/// <summary>
	/// The .NET MAUI NuGet packages provide everything needed to build, so a project with explicit
	/// package references must build without the .NET MAUI workload SDK.
	/// </summary>
	[Theory]
	[InlineData("maui", "Debug")]
	[InlineData("maui", "Release")]
	[InlineData("maui-blazor", "Debug")]
	[InlineData("mauilib", "Debug")]
	public void BuildWithoutMauiWorkloadSdk(string id, string config)
	{
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New(id, projectDir, DotNetCurrent, output: _output),
			$"Unable to create template {id}. Check test output for errors.");

		var buildProps = BuildProps;
		buildProps.Add("SkipMauiWorkloadManifest=true");

		Assert.True(DotnetInternal.Build(projectFile, config, properties: buildProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");
	}

	[Theory]
	[InlineData("maui", DotNetPrevious)]
	[InlineData("maui", DotNetCurrent)]
	[InlineData("maui-blazor", DotNetCurrent)]
	public void UseMauiDoesNotAddImplicitPackageReferences(string id, string framework)
	{
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		var newParams = id == "maui" ? "--no-restore" : null;
		Assert.True(DotnetInternal.New(id, projectDir, framework, newParams, output: _output),
			$"Unable to create template {id}. Check test output for errors.");

		var project = XDocument.Load(projectFile);
		GetMauiPackageReferences(project).Remove();
		project.Save(projectFile);

		Assert.True(DotnetInternal.Build(projectFile, "Debug", target: "Restore", properties: BuildProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to restore. Check test output/attachments for errors.");

		using var assets = JsonDocument.Parse(File.ReadAllText(Path.Combine(projectDir, "obj", "project.assets.json")));
		foreach (var targetFramework in assets.RootElement.GetProperty("project").GetProperty("frameworks").EnumerateObject())
		{
			if (!targetFramework.Value.TryGetProperty("dependencies", out var dependencies))
				continue;
			foreach (var dependency in dependencies.EnumerateObject())
				Assert.False(dependency.Name.StartsWith("Microsoft.Maui.", StringComparison.Ordinal) || dependency.Name == "Microsoft.AspNetCore.Components.WebView.Maui",
					$"Target {targetFramework.Name} has an implicit package reference to {dependency.Name}.");
		}
	}

	[Theory]
	[InlineData("maui", "Debug", "2.0", "2", "")]
	[InlineData("maui", "Release", "2.0", "2", "TrimMode=partial")]
	[InlineData("maui", "Release", "0.3", "3", "TrimMode=partial")]
	[InlineData("maui-blazor", "Debug", "2.0", "2", "")]
	[InlineData("maui-blazor", "Release", "2.0", "2", "TrimMode=partial")]
	[InlineData("maui-blazor", "Release", "0.3", "3", "TrimMode=partial")]
	public void BuildWithDifferentVersionNumber(string id, string config, string display, string version, string additionalDotNetBuildParams)
	{
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New(id, projectDir, output: _output),
			$"Unable to create template {id}. Check test output for errors.");

		FileUtilities.ReplaceInFile(projectFile,
			$"<ApplicationDisplayVersion>1.0</ApplicationDisplayVersion>",
			$"<ApplicationDisplayVersion>{display}</ApplicationDisplayVersion>");
		FileUtilities.ReplaceInFile(projectFile,
			$"<ApplicationVersion>1</ApplicationVersion>",
			$"<ApplicationVersion>{version}</ApplicationVersion>");

		var buildProps = BuildProps;

		if (additionalDotNetBuildParams is not "" and not null)
		{
			additionalDotNetBuildParams.Split(" ").ToList().ForEach(p => buildProps.Add(p));
		}

		Assert.True(DotnetInternal.Build(projectFile, config, properties: buildProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");
	}

	[Theory]
	[InlineData("SentenceStudio.ServiceDefaults")]
	[InlineData("MyApp.ServiceDefaults")]
	[InlineData("Company.Product.ServiceDefaults")]
	public void AspireServiceDefaultsTemplateUsesCorrectProjectName(string projectName)
	{
		var projectDir = Path.Combine(TestDirectory, projectName);
		var expectedProjectFile = Path.Combine(projectDir, $"{projectName}.csproj");

		Assert.True(DotnetInternal.New("maui-aspire-servicedefaults", projectDir, additionalDotNetNewParams: $"-n \"{projectName}\" --skipRestore", output: _output),
			$"Unable to create template maui-aspire-servicedefaults. Check test output for errors.");

		// Verify the project file was created with the correct name (this was the bug)
		Assert.True(File.Exists(expectedProjectFile),
			$"Expected project file '{expectedProjectFile}' was not created. This indicates the template naming issue.");

		// Verify no incorrectly named files exist
		var incorrectFiles = Directory.GetFiles(projectDir, "*.csproj")
			.Where(f => !f.Equals(expectedProjectFile, StringComparison.OrdinalIgnoreCase))
			.ToArray();

		if (incorrectFiles.Any())
			Assert.Fail($"Found incorrectly named project files: {string.Join(", ", incorrectFiles.Select(Path.GetFileName))}. Only '{Path.GetFileName(expectedProjectFile)}' should exist.");

		// Verify the content is correct
		Assert.True(File.Exists(Path.Combine(projectDir, "Extensions.cs")),
			"Expected Extensions.cs file was not created.");

		// Verify the current template was selected and contains the required MAUI properties.
		var project = XDocument.Load(expectedProjectFile);
		var targetFramework = project.Descendants("TargetFramework").Single().Value;
		Assert.Equal(DotNetCurrent, targetFramework);
		Assert.Equal("true", project.Descendants("IsAspireSharedProject").Single().Value);
		Assert.Equal("true", project.Descendants("UseMauiCore").Single().Value);

		var mauiCoreReference = project.Descendants("PackageReference")
			.Single(element => string.Equals((string?)element.Attribute("Include"), "Microsoft.Maui.Core", StringComparison.Ordinal));
		Assert.Empty(project.Descendants("MauiVersion"));
		Assert.Equal(MauiPackageVersion, (string?)mauiCoreReference.Attribute("Version"));

		Assert.True(DotnetInternal.Build(expectedProjectFile, "Debug", target: "Restore", properties: BuildProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(expectedProjectFile)} failed to restore. Check test output/attachments for errors.");

		using var assets = JsonDocument.Parse(File.ReadAllText(Path.Combine(projectDir, "obj", "project.assets.json")));
		var mauiCoreVersion = assets.RootElement
			.GetProperty("project")
			.GetProperty("frameworks")
			.GetProperty(DotNetCurrent)
			.GetProperty("dependencies")
			.GetProperty("Microsoft.Maui.Core")
			.GetProperty("version")
			.GetString();
		Assert.NotNull(mauiCoreVersion);
		Assert.Contains(MauiPackageVersion, mauiCoreVersion, StringComparison.Ordinal);

		// Verify the project actually builds
		Assert.True(DotnetInternal.Build(expectedProjectFile, "Debug", properties: BuildProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(expectedProjectFile)} failed to build. Check test output/attachments for errors.");
	}

	[Fact]
	public void WithAvaloniaAddsHandlersAndDesktopHead()
	{
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New("maui", projectDir, DotNetCurrent, "--with-avalonia --no-restore", output: _output),
			"Unable to create template maui with --with-avalonia. Check test output for errors.");

		var csproj = File.ReadAllText(projectFile);
		// The standard (non-platform) TFM is added as the Avalonia desktop head.
		AssertContains($"<TargetFrameworks>{DotNetCurrent};$(TargetFrameworks)</TargetFrameworks>", csproj);
		// Handlers reference is added for all heads; the Desktop package only targets the desktop head.
		AssertContains("Include=\"Avalonia.Controls.Maui\"", csproj);
		AssertContains("Include=\"Avalonia.Controls.Maui.Desktop\"", csproj);
		AssertContains($"Condition=\"'$(TargetFramework)' == '{DotNetCurrent}'\"", csproj);

		var mauiProgram = File.ReadAllText(Path.Combine(projectDir, "MauiProgram.cs"));
		AssertContains("CreateMauiApp(bool useSingleViewLifetime = false)", mauiProgram);
		// Desktop renders with the Avalonia app lifetime; the platform heads embed Avalonia.
		AssertContains(".UseAvaloniaApp(useSingleViewLifetime)", mauiProgram);
		AssertContains(".UseAvaloniaEmbedding<AvaloniaApp>()", mauiProgram);
	}

	[Fact]
	public void WithoutAvaloniaHasNoAvaloniaContent()
	{
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New("maui", projectDir, DotNetCurrent, "--no-restore", output: _output),
			"Unable to create template maui. Check test output for errors.");

		var csproj = File.ReadAllText(projectFile);
		AssertDoesNotContain("Avalonia.Controls.Maui", csproj);

		var mauiProgram = File.ReadAllText(Path.Combine(projectDir, "MauiProgram.cs"));
		AssertDoesNotContain("UseAvalonia", mauiProgram);
		AssertContains("public static MauiApp CreateMauiApp()", mauiProgram);
	}

	[Fact]
	public void WithAvaloniaIsIgnoredWhenSampleContentIncluded()
	{
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		// --with-avalonia is gated on the blank app: combining it with sample content must not wire Avalonia in.
		var commandOutput = DotnetInternal.RunForOutput(
			"new",
			$"maui -o \"{projectDir}\" -f {DotNetCurrent} --with-avalonia --sample-content --no-restore",
			out var exitCode,
			timeoutInSeconds: 300,
			output: _output);
		Assert.Equal(0, exitCode);
		AssertContains("Warning: The Avalonia option was not applied.", commandOutput);
		AssertContains(
			"Avalonia handlers do not currently support the XAML sample content. The generated project includes sample content without Avalonia.",
			commandOutput);
		AssertDoesNotContain("Warning: The sample content option was not applied.", commandOutput);

		Assert.True(File.Exists(projectFile),
			"Unable to create template maui with --with-avalonia --sample-content. Check test output for errors.");

		var csproj = File.ReadAllText(projectFile);
		AssertDoesNotContain("Avalonia.Controls.Maui", csproj);

		var mauiProgram = File.ReadAllText(Path.Combine(projectDir, "MauiProgram.cs"));
		AssertDoesNotContain("UseAvalonia", mauiProgram);

		var appShell = File.ReadAllText(Path.Combine(projectDir, "AppShell.xaml"));
		AssertContains("xmlns:sf=\"clr-namespace:Syncfusion.Maui.Toolkit.SegmentedControl;assembly=Syncfusion.Maui.Toolkit\"", appShell);
		AssertContains("ContentTemplate=\"{DataTemplate pages:MainPage}\"", appShell);
		AssertDoesNotContain("ContentTemplate=\"{DataTemplate local:MainPage}\"", appShell);

		var appShellCodeBehind = File.ReadAllText(Path.Combine(projectDir, "AppShell.xaml.cs"));
		AssertContains("using CommunityToolkit.Maui.Alerts;", appShellCodeBehind);

		var styles = File.ReadAllText(Path.Combine(projectDir, "Resources", "Styles", "Styles.xaml"));
		AssertContains("Syncfusion.Maui.Toolkit.Shimmer", styles);

		var colors = File.ReadAllText(Path.Combine(projectDir, "Resources", "Styles", "Colors.xaml"));
		AssertContains("x:Key=\"DarkBackground\"", colors);
	}

	[Fact]
	public void WithAvaloniaIsIncludedWithCSharpUI()
	{
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New("maui", projectDir, DotNetCurrent, "--ui csharp --with-avalonia --no-restore", output: _output),
			"Unable to create template maui with --ui csharp --with-avalonia. Check test output for errors.");

		var csproj = File.ReadAllText(projectFile);
		AssertContains("Include=\"Avalonia.Controls.Maui\"", csproj);
		AssertContains("Include=\"Avalonia.Controls.Maui.Desktop\"", csproj);

		var mauiProgram = File.ReadAllText(Path.Combine(projectDir, "MauiProgram.cs"));
		AssertContains(".UseAvaloniaApp(useSingleViewLifetime)", mauiProgram);
		AssertContains(".UseAvaloniaEmbedding<AvaloniaApp>()", mauiProgram);

		Assert.True(File.Exists(Path.Combine(projectDir, "MainPage.cs")));
		Assert.False(File.Exists(Path.Combine(projectDir, "MainPage.xaml")));
	}

	[Theory]
	[InlineData("--ui csharp --sample-content --no-restore", false)]
	[InlineData("--ui csharp --sample-content --with-avalonia --no-restore", true)]
	public void SampleContentIgnoredWithCSharpUIIsReported(string options, bool expectAvalonia)
	{
		SetTestIdentifier(options);
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		var commandOutput = DotnetInternal.RunForOutput(
			"new",
			$"maui -o \"{projectDir}\" -f {DotNetCurrent} {options}",
			out var exitCode,
			timeoutInSeconds: 300,
			output: _output);
		Assert.Equal(0, exitCode);
		AssertContains("Warning: The sample content option was not applied.", commandOutput);
		AssertContains(
			"Sample content is only available with XAML. The generated project uses C# UI without sample content.",
			commandOutput);
		AssertDoesNotContain("Warning: The Avalonia option was not applied.", commandOutput);

		Assert.False(Directory.Exists(Path.Combine(projectDir, "Pages")));
		Assert.True(File.Exists(Path.Combine(projectDir, "MainPage.cs")));

		var csproj = File.ReadAllText(projectFile);
		Assert.Equal(expectAvalonia, csproj.Contains("Avalonia.Controls.Maui", StringComparison.Ordinal));
	}
}
