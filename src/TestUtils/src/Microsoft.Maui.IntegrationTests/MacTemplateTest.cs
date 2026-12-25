using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Maui.IntegrationTests.Apple;

namespace Microsoft.Maui.IntegrationTests;

[Trait("Category", "macOSTemplates")]
public class MacTemplateTest : BaseTemplateTests
{
	public MacTemplateTest(IntegrationTestFixture fixture, ITestOutputHelper output) : base(fixture, output) { }

	[Theory]
	[InlineData("maui", "ios")]
	[InlineData("maui", "maccatalyst")]
	[InlineData("maui-blazor", "ios")]
	[InlineData("maui-blazor", "maccatalyst")]
	public void BuildWithCustomBundleResource(string id, string framework)
	{
		SetTestIdentifier(id, framework);
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New(id, projectDir, DotNetCurrent, output: _output),
			$"Unable to create template {id}. Check test output for errors.");

		File.WriteAllText(Path.Combine(projectDir, "Resources", "testfile.txt"), "Something here :)");

		FileUtilities.ReplaceInFile(projectFile,
			"</Project>",
			$"""
			  <ItemGroup>
			    <BundleResource Include="Resources\testfile.txt" />
			  </ItemGroup>
			</Project>
			""");

		var extendedBuildProps = BuildProps;
		extendedBuildProps.Add($"TargetFramework={DotNetCurrent}-{framework}");

		Assert.True(DotnetInternal.Build(projectFile, "Debug", properties: extendedBuildProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");
	}

	[Fact]
	[Trait("Category", Categories.Build)]
	public void DefaultRestoreSupportsMacCatalystReleaseBuildWithoutRestore()
	{
		Assert.SkipUnless(TestEnvironment.IsMacOS, "Running Mac Catalyst templates is only supported on macOS.");

		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");
		var framework = $"{DotNetCurrent}-maccatalyst";
		var buildProps = BuildProps;
		buildProps.Add("EnableCodeSigning=false");
		buildProps.Add("_RequireCodeSigning=false");
		var propertyArgs = string.Join(" ", buildProps.Select(property => $"\"-p:{property}\""));

		Assert.True(DotnetInternal.New("maui", projectDir, DotNetCurrent, "--no-restore", output: _output),
			"Unable to create the MAUI template. Check test output for errors.");

		var restoreLog = Path.Combine(projectDir, "restore.binlog");
		Assert.True(DotnetInternal.Run("restore", $"\"{projectFile}\" {propertyArgs} -bl:\"{restoreLog}\"", output: _output),
			"Default restore failed. Check test output for errors.");

		using var assets = JsonDocument.Parse(File.ReadAllText(Path.Combine(projectDir, "obj", "project.assets.json")));
		var root = assets.RootElement;
		var resolvedFramework = Assert.Single(
			root.GetProperty("project").GetProperty("frameworks").EnumerateObject(),
			entry => entry.Value.TryGetProperty("targetAlias", out var alias) &&
				alias.GetString() == framework).Name;
		var targets = root.GetProperty("targets");
		foreach (var rid in new[] { "maccatalyst-arm64", "maccatalyst-x64" })
		{
			Assert.True(targets.TryGetProperty($"{resolvedFramework}/{rid}", out _),
				$"Default restore did not include {resolvedFramework}/{rid}.");
		}

		var buildLog = Path.Combine(projectDir, "release-build.binlog");
		Assert.True(DotnetInternal.Run("build", $"\"{projectFile}\" -c Release -f {framework} --no-restore {propertyArgs} -bl:\"{buildLog}\"", output: _output),
			"Mac Catalyst Release build failed without restoring again. Check test output for errors.");
	}

	[Theory]
	[Trait("Category", Categories.Build)]
	[InlineData("RuntimeIdentifier", "maccatalyst-x64")]
	[InlineData("RuntimeIdentifiers", "maccatalyst-x64")]
	[InlineData("_MacCatalystRuntimeIdentifier", "maccatalyst-x64")]
	[InlineData("SupportedOSPlatformVersion", "27.0")]
	[InlineData(null, null)]
	public void MacCatalystTemplateDoesNotInjectDualRidsInExcludedEvaluations(string? property, string? value)
	{
		Assert.SkipUnless(TestEnvironment.IsMacOS, "Running Mac Catalyst templates is only supported on macOS.");
		SetTestIdentifier(property ?? "Debug");

		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");
		Assert.True(DotnetInternal.New("maui", projectDir, DotNetCurrent, "--no-restore", output: _output),
			"Unable to create the MAUI template. Check test output for errors.");

		var project = XDocument.Load(projectFile);
		if (property is not null)
			project.Root!.Elements("PropertyGroup").First().Add(new XElement(property, value));

		// Capture the template's value before the SDK targets apply their own RID defaults.
		project.Root!.Add(new XElement("PropertyGroup",
			new XElement("_TestTemplateRuntimeIdentifiers", "$(RuntimeIdentifiers)")));
		project.Save(projectFile);

		var resultFile = Path.Combine(projectDir, "rid-properties.json");
		var restoreArgument = property is null ? "" : " -p:MSBuildIsRestoring=true";
		var propertyArgs = string.Join(" ", BuildProps.Select(p => $"\"-p:{p}\""));
		var output = DotnetInternal.RunForOutput("msbuild",
			$"\"{projectFile}\" -p:TargetFramework={DotNetCurrent}-maccatalyst -p:Configuration=Debug{restoreArgument} " +
			$"{propertyArgs} -getProperty:RuntimeIdentifier,_MacCatalystRuntimeIdentifier,_TestTemplateRuntimeIdentifiers " +
			$"-getResultOutputFile:\"{resultFile}\"",
			out var exitCode, timeoutInSeconds: 60, output: _output);
		Assert.True(exitCode == 0, $"Mac Catalyst property evaluation failed:{Environment.NewLine}{output}");

		using var result = JsonDocument.Parse(File.ReadAllText(resultFile));
		var properties = result.RootElement.GetProperty("Properties");
		Assert.Equal(property == "RuntimeIdentifiers" ? value : "",
			properties.GetProperty("_TestTemplateRuntimeIdentifiers").GetString());
		if (property is "RuntimeIdentifier" or "_MacCatalystRuntimeIdentifier")
			Assert.Equal(value, properties.GetProperty(property).GetString());
	}

	[Theory]
	[Trait("Category", "Blazor")]
	[InlineData("ios", true)]
	[InlineData("maccatalyst", true)]
	[InlineData("maccatalyst", false)]
	public void BuildBlazorWithRawJsonAsset(string platform, bool enableMauiAssetProcessing)
		=> BuildBlazorWithRawJsonAssetCore(platform, enableMauiAssetProcessing, publishContentToBundleRoot: false, enableMauiFontProcessing: true);

	[Fact]
	[Trait("Category", "Blazor")]
	public void BuildBlazorPreservesConfiguredRawJsonContentDuringCleanup()
		=> BuildBlazorWithRawJsonAssetCore("ios", enableMauiAssetProcessing: true, publishContentToBundleRoot: true, enableMauiFontProcessing: true);

	[Fact]
	[Trait("Category", "Blazor")]
	public void BuildBlazorWithRawJsonAssetWithoutFontProcessing()
		=> BuildBlazorWithRawJsonAssetCore("maccatalyst", enableMauiAssetProcessing: true, publishContentToBundleRoot: false, enableMauiFontProcessing: false);

	void BuildBlazorWithRawJsonAssetCore(string platform, bool enableMauiAssetProcessing, bool publishContentToBundleRoot, bool enableMauiFontProcessing)
	{
		Assert.SkipUnless(TestEnvironment.IsMacOS, "Building Apple templates requires macOS.");

		SetTestIdentifier(platform, enableMauiAssetProcessing, publishContentToBundleRoot, enableMauiFontProcessing);
		var projectDir = TestDirectory;
		var projectName = Path.GetFileName(projectDir);
		var projectFile = Path.Combine(projectDir, $"{projectName}.csproj");
		var framework = $"{DotNetCurrent}-{platform}";
		var isMacCatalyst = platform == "maccatalyst";
		var runtimeIdentifier = isMacCatalyst
			? $"maccatalyst-{System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()}"
			: TestEnvironment.IOSSimulatorRuntimeIdentifier;

		Assert.True(DotnetInternal.New("maui-blazor", projectDir, DotNetCurrent, output: _output),
			"Unable to create the Blazor Hybrid template.");

		const string json = """{"test":17078}""";
		File.WriteAllText(Path.Combine(projectDir, "Resources", "Raw", "appsettings.json"), json);
		File.WriteAllText(Path.Combine(projectDir, "wwwroot", "settings.json"), json);

		var buildProps = BuildProps;
		if (!enableMauiAssetProcessing)
			buildProps.Add("EnableMauiAssetProcessing=false");
		if (!enableMauiFontProcessing)
		{
			buildProps.Add("EnableMauiFontProcessing=false");
			buildProps.Add("ResolveResourceItemsRelativeToProject=true");
		}

		if (!enableMauiAssetProcessing || publishContentToBundleRoot)
		{
			var publishFolderType = publishContentToBundleRoot ? " PublishFolderType=\"RootDirectory\"" : "";
			FileUtilities.ReplaceInFile(projectFile, "</Project>",
				$"""
				  <ItemGroup>
				    <Content Update="Resources\Raw\appsettings.json" Link="config/appsettings.json"{publishFolderType} />
				  </ItemGroup>
				  {(publishContentToBundleRoot ? """
				  <Target Name="_AssertConfiguredContentSurvivesMauiCleanup" AfterTargets="_RemoveDuplicateAppleMauiAssetContent">
				    <ItemGroup>
				      <_ConfiguredContent Include="@(Content)" Condition="'%(Content.Link)' == 'config/appsettings.json' and '%(Content.PublishFolderType)' == 'RootDirectory'" />
				    </ItemGroup>
				    <Error Condition="'@(_ConfiguredContent)' == ''" Text="MAUI asset cleanup must preserve explicitly configured Content items." />
				  </Target>
				  """ : "")}
				</Project>
				""");
		}

		Assert.True(DotnetInternal.Build(projectFile, "Debug", framework: framework, properties: buildProps,
			msbuildWarningsAsErrors: true, runtimeIdentifier: runtimeIdentifier, output: _output),
			"Unable to build the Blazor Hybrid app with a raw JSON asset.");

		var bundle = Path.Combine(projectDir, "bin", "Debug", framework, runtimeIdentifier, $"{projectName}.app");
		var resourceDirectory = isMacCatalyst ? Path.Combine(bundle, "Contents", "Resources") : bundle;
		var expectedFiles = new List<string>();
		if (!enableMauiFontProcessing)
			expectedFiles.Add(Path.Combine(resourceDirectory, "Raw", "appsettings.json"));
		else if (enableMauiAssetProcessing)
			expectedFiles.Add(Path.Combine(resourceDirectory, "appsettings.json"));
		else
			expectedFiles.Add(Path.Combine(resourceDirectory, "config", "appsettings.json"));

		// Configured Content is checked at cleanup time; Apple may deduplicate its source during publishing.
		if (enableMauiFontProcessing && !publishContentToBundleRoot)
		{
			Assert.Equal(expectedFiles.Order(StringComparer.Ordinal),
				Directory.EnumerateFiles(bundle, "appsettings.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal));
			Assert.False(Directory.Exists(Path.Combine(resourceDirectory, "Resources")));
		}
		foreach (var expectedFile in expectedFiles)
			Assert.Equal(json, File.ReadAllText(expectedFile));
		if (enableMauiAssetProcessing && enableMauiFontProcessing)
			Assert.Equal(json, File.ReadAllText(Path.Combine(resourceDirectory, "wwwroot", "settings.json")));
	}

	[Theory]
	[Trait("Category", "Blazor")]
	[InlineData("ios")]
	[InlineData("maccatalyst")]
	public void BuildBlazorClassLibraryWithRawJsonContent(string platform)
	{
		Assert.SkipUnless(TestEnvironment.IsMacOS, "Building Apple templates requires macOS.");

		SetTestIdentifier(platform, "class-library");
		var projectDir = TestDirectory;
		var projectName = Path.GetFileName(projectDir);
		var projectFile = Path.Combine(projectDir, $"{projectName}.csproj");
		var framework = $"{DotNetCurrent}-{platform}";
		var runtimeIdentifier = platform == "maccatalyst"
			? $"maccatalyst-{System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()}"
			: TestEnvironment.IOSSimulatorRuntimeIdentifier;

		Assert.True(DotnetInternal.New("maui-blazor", projectDir, DotNetCurrent, output: _output),
			"Unable to create the Blazor Hybrid template.");
		FileUtilities.ReplaceInFile(projectFile, "<OutputType>Exe</OutputType>", "<OutputType>Library</OutputType>");

		const string json = """{"test":17078}""";
		File.WriteAllText(Path.Combine(projectDir, "Resources", "Raw", "appsettings.json"), json);
		FileUtilities.ReplaceInFile(projectFile, "</Project>",
			"""
			  <PropertyGroup>
			    <!-- Resolve the resource from the project without adding Link metadata that would bypass the cleanup. -->
			    <ResolveResourceItemsRelativeToProject>true</ResolveResourceItemsRelativeToProject>
			  </PropertyGroup>
			  <Target Name="_AssertRawJsonContentSurvivesMauiCleanup" AfterTargets="_RemoveDuplicateAppleMauiAssetContent">
			    <ItemGroup>
			      <_RawJsonContent Include="@(Content)" Condition="'%(Content.Filename)' == 'appsettings' and '%(Content.Extension)' == '.json'" />
			    </ItemGroup>
			    <Error Condition="'@(_RawJsonContent)' == ''" Text="A MAUI class library must retain its Razor Content item when no app bundle replacement is created." />
			  </Target>
			</Project>
			""");

		Assert.True(DotnetInternal.Build(projectFile, "Debug", framework: framework, properties: BuildProps,
			msbuildWarningsAsErrors: true, runtimeIdentifier: runtimeIdentifier, output: _output),
			"Unable to build the Blazor Hybrid class library with a raw JSON asset.");

		var expectedFile = Path.Combine(projectDir, "bin", "Debug", framework, runtimeIdentifier, "Resources", "Raw", "appsettings.json");
		Assert.Equal(json, File.ReadAllText(expectedFile));
	}

	//[Theory]
	//[InlineData("maui-blazor", "Debug", DotNetCurrent, true)]
	//[InlineData("maui-blazor", "Release", DotNetCurrent, true)]
	private void CheckEntitlementsForMauiBlazorOnMacCatalyst(string id, string config, string framework, bool sign)
	{
		if (TestEnvironment.IsWindows)
		{
			if (true)
				return; // Skip: "Running MacCatalyst templates is only supported on Mac."
		}

		var arch = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture;

		string projectDir = TestDirectory;
		string projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");
		// Note: Debug app is stored in the maccatalyst-x64 folder, while the Release is in parent directory
		// or in maccatalyst-arm64 thats why we have to check where the test is running 
		string appLocation = config == "Release" ?
			Path.Combine(projectDir, "bin", config, $"{framework}-maccatalyst", $"{Path.GetFileName(projectDir)}.app") :
			Path.Combine(projectDir, "bin", config, $"{framework}-maccatalyst", $"maccatalyst-{arch}", $"{Path.GetFileName(projectDir)}.app");
		string entitlementsPath = Path.Combine(projectDir, "x.xml");

		List<string> buildWithCodeSignProps = new List<string>(BuildProps)
		{
			$"EnableCodeSigning={sign}"
		};

		Assert.True(DotnetInternal.New(id, projectDir, framework, output: _output), $"Unable to create template {id}. Check test output for errors.");
		Assert.True(DotnetInternal.Build(projectFile, config, framework: $"{framework}-maccatalyst", properties: buildWithCodeSignProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");

		List<string> expectedEntitlements =
			new() { "com.apple.security.app-sandbox", "com.apple.security.network.client" };
		List<string> foundEntitlements = Codesign.SearchForExpectedEntitlements(entitlementsPath, appLocation, expectedEntitlements);

		Assert.Equal(expectedEntitlements, foundEntitlements);
	}

	[Theory]
	[InlineData("maui-blazor", "Debug", DotNetCurrent, false)]
	[InlineData("maui-blazor", "Release", DotNetCurrent, false)]
	[InlineData("maui", "Debug", DotNetCurrent, false)]
	[InlineData("maui", "Release", DotNetCurrent, false)]
	[InlineData("maui-multiproject", "Debug", DotNetCurrent, false)]
	[InlineData("maui-multiproject", "Release", DotNetCurrent, false)]
	public void CheckPrivacyManifestForiOS(string id, string config, string framework, bool sign)
	{
		SetTestIdentifier(id, config, framework, sign);
		if (TestEnvironment.IsWindows)
		{
			if (true)
				return; // Skip: "Running iOS templates is only supported on Mac."
		}

		var arch = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture;

		string projectDir = TestDirectory;
		string projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");
		string appFileName = $"{Path.GetFileName(projectDir)}.app";
		string appLocation =
			Path.Combine(projectDir, "bin", config, $"{framework}-ios", $"iossimulator-{arch}", appFileName);

		// Multi-project is in a .iOS subfolder and csproj is *.iOS.csproj
		if (id.EndsWith("multiproject"))
		{
			projectFile =
				Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.iOS", $"{Path.GetFileName(projectDir)}.iOS.csproj");

			appFileName = $"{Path.GetFileName(projectDir)}.iOS.app";

			appLocation =
				Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.iOS", "bin", config, $"{framework}-ios", $"iossimulator-{arch}", appFileName);
		}

		List<string> buildWithCodeSignProps = new List<string>(BuildProps);

		if (!sign && config == "Release")
		{
			// Skipping Release build without code signing."
			buildWithCodeSignProps.Add("EnableCodeSigning=false");
			buildWithCodeSignProps.Add("_RequireCodeSigning=false");
		}
		else if (sign)
		{
			buildWithCodeSignProps.Add("EnableCodeSigning=true");
		}

		Assert.True(DotnetInternal.New(id, projectDir, framework, output: _output), $"Unable to create template {id}. Check test output for errors.");
		Assert.True(DotnetInternal.Build(projectFile, config, framework: $"{framework}-ios", properties: buildWithCodeSignProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");

		string manifestLocation = Path.Combine(appLocation, "PrivacyInfo.xcprivacy");

		Assert.True(File.Exists(manifestLocation), $"Privacy Manifest not found in {manifestLocation}.");
	}
}
