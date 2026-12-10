using System.Text.Json;

namespace Microsoft.Maui.IntegrationTests;

[Trait("Category", "WindowsTemplates")]
public class WindowsTemplateTest : BaseTemplateTests
{
	public WindowsTemplateTest(IntegrationTestFixture fixture, ITestOutputHelper output) : base(fixture, output) { }

	[Theory]
	[InlineData(false, "MSIX", "neutral")]
	[InlineData(true, "None", "neutral")]
	[InlineData(true, "MSIX", "x64")]
	public void AnyCpuWithoutRidUsesAppHostArchitectureOnlyForPackagedAppHost(bool useAppHost, string packageType, string expectedArchitecture)
	{
		SetTestIdentifier(useAppHost, packageType);
		var targets = Path.Combine(TestEnvironment.GetMauiDirectory(), "src", "Core", "src", "nuget", "buildTransitive", "WinUI.targets");
		var resultFile = Path.Combine(TestDirectory, "architecture.json");
		var arguments = $"\"{targets}\" -nologo -p:Platform=AnyCPU -p:RuntimeIdentifier= " +
			$"-p:DefaultAppHostRuntimeIdentifier=win-x64 -p:UseAppHost={useAppHost} -p:WindowsPackageType={packageType} " +
			$"-getTargetResult:_GetProjectArchitecture -getResultOutputFile:\"{resultFile}\"";
		var output = DotnetInternal.RunForOutput("msbuild", arguments, out var exitCode, output: _output);
		Assert.True(exitCode == 0, $"MSBuild architecture evaluation failed:{Environment.NewLine}{output}");

		using var result = JsonDocument.Parse(File.ReadAllText(resultFile));
		var items = result.RootElement.GetProperty("TargetResults").GetProperty("_GetProjectArchitecture").GetProperty("Items");
		Assert.Equal(expectedArchitecture, Assert.Single(items.EnumerateArray()).GetProperty("Identity").GetString());
	}

	[Theory]
	[InlineData("samples/Controls.Sample/Maui.Controls.Sample.csproj", "None", "true")]
	[InlineData("samples/Controls.Sample.Sandbox/Maui.Controls.Sample.Sandbox.csproj", "MSIX", "")]
	[InlineData("tests/TestCases.HostApp/Controls.TestCases.HostApp.csproj", "None", "true")]
	public void InTreeWindowsAppsUseGuiDefaults(string projectPath, string packageType, string selfContained)
	{
		Assert.SkipUnless(TestEnvironment.IsWindows, "Windows project evaluation requires Windows.");
		SetTestIdentifier(Path.GetFileNameWithoutExtension(projectPath));
		var sourceDirectory = Path.Combine(TestEnvironment.GetMauiDirectory(), "src");
		var projectFile = Path.Combine(sourceDirectory, "Controls", projectPath);
		var windowsTargets = Path.Combine(sourceDirectory, "Core", "src", "nuget", "buildTransitive", "net-windows", "Microsoft.Maui.Core.Windows.Before.targets");
		var resultFile = Path.Combine(TestDirectory, "windows-properties.json");
		// Use the source hook so this evaluation does not depend on staged in-tree build tasks.
		var arguments = $"\"{projectFile}\" -nologo -p:TargetFramework={DotNetCurrent}-windows10.0.19041.0 " +
			$"-p:UseWorkload=false -p:EnableMsixTooling=true -p:BeforeMicrosoftNETSdkTargets=\"{windowsTargets}\" " +
			$"-p:ImportProjectExtensionProps=false -p:ImportProjectExtensionTargets=false " +
			$"-getProperty:OutputType,WindowsPackageType,WindowsAppSDKSelfContained,WindowsAppSdkBootstrapInitialize " +
			$"-getResultOutputFile:\"{resultFile}\"";
		var output = DotnetInternal.RunForOutput("msbuild", arguments, out var exitCode, output: _output);
		Assert.True(exitCode == 0, $"MSBuild Windows property evaluation failed:{Environment.NewLine}{output}");

		using var result = JsonDocument.Parse(File.ReadAllText(resultFile));
		var properties = result.RootElement.GetProperty("Properties");
		Assert.Equal("WinExe", properties.GetProperty("OutputType").GetString());
		Assert.Equal(packageType, properties.GetProperty("WindowsPackageType").GetString(), ignoreCase: true);
		Assert.Equal(selfContained, properties.GetProperty("WindowsAppSDKSelfContained").GetString(), ignoreCase: true);
		Assert.NotEqual("false", properties.GetProperty("WindowsAppSdkBootstrapInitialize").GetString(), StringComparer.OrdinalIgnoreCase);
	}

	[Theory]
	[InlineData(false, false, "Exe")]
	[InlineData(true, false, "WinExe")]
	[InlineData(false, true, "WinExe")]
	public void CorePackagePreservesConsoleOutputTypeUnlessOptedIntoMaui(bool useMaui, bool useMauiCore, string expected)
	{
		Assert.SkipUnless(TestEnvironment.IsWindows, "Windows project evaluation requires Windows.");
		SetTestIdentifier(useMaui, useMauiCore);
		var projectFile = Path.Combine(TestDirectory, "CoreHost.csproj");
		File.WriteAllText(projectFile, $"""
			<Project Sdk="Microsoft.NET.Sdk">
			  <PropertyGroup>
			    <TargetFramework>{DotNetCurrent}-windows10.0.19041.0</TargetFramework>
			    <OutputType>Exe</OutputType>
			    <WindowsPackageType>None</WindowsPackageType>
			    <UseMaui>{useMaui}</UseMaui>
			    <UseMauiCore>{useMauiCore}</UseMauiCore>
			    <SkipMauiWorkloadManifest>true</SkipMauiWorkloadManifest>
			  </PropertyGroup>
			  <ItemGroup>
			    <PackageReference Include="Microsoft.Maui.Core" Version="{MauiPackageVersion}" />
			  </ItemGroup>
			</Project>
			""");

		Assert.True(DotnetInternal.Build(projectFile, "Debug", target: "Restore", properties: BuildProps, output: _output),
			"Unable to restore the Windows Core host.");

		var resultFile = Path.Combine(TestDirectory, "output-type.txt");
		var arguments = $"\"{projectFile}\" -nologo -getProperty:OutputType -getResultOutputFile:\"{resultFile}\"";
		var output = DotnetInternal.RunForOutput("msbuild", arguments, out var exitCode, output: _output);
		Assert.True(exitCode == 0, $"MSBuild output type evaluation failed:{Environment.NewLine}{output}");
		Assert.Equal(expected, File.ReadAllText(resultFile).Trim());
	}

	[Theory]
	[InlineData("maui", DotNetPrevious, "Debug")]
	[InlineData("maui", DotNetPrevious, "Release")]
	[InlineData("maui", DotNetCurrent, "Debug")]
	[InlineData("maui", DotNetCurrent, "Release")]
	[InlineData("maui-blazor", DotNetPrevious, "Debug")]
	[InlineData("maui-blazor", DotNetPrevious, "Release")]
	[InlineData("maui-blazor", DotNetCurrent, "Debug")]
	[InlineData("maui-blazor", DotNetCurrent, "Release")]
	public void BuildPackaged(string id, string framework, string config)
	{
		SetTestIdentifier(id, framework, config);
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New(id, projectDir, framework, output: _output),
			$"Unable to create template {id}. Check test output for errors.");

		// .NET 9 and later was Unpackaged, so we need to remove the line
		FileUtilities.ReplaceInFile(projectFile,
			"<WindowsPackageType>None</WindowsPackageType>",
			"");

		Assert.True(DotnetInternal.Build(projectFile, config, properties: BuildProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");
	}

	[Theory]
	[InlineData("maui", true, true, "None")]
	[InlineData("maui", true, true, "MSIX")]
	[InlineData("maui", true, false, "None")]
	[InlineData("maui", true, false, "MSIX")]
	[InlineData("maui", false, true, "None")]
	[InlineData("maui", false, true, "MSIX")]
	[InlineData("maui", false, false, "None")]
	[InlineData("maui", false, false, "MSIX")]
	public void BuildWindowsAppSDKSelfContained(string id, bool wasdkself, bool netself, string packageType)
	{
		SetTestIdentifier(id, wasdkself, netself, packageType);
		if (TestEnvironment.IsMacOS)
		{
			if (true) return; // Skip: "This test is designed for testing a windows build."
		}

		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New(id, projectDir, DotNetCurrent, output: _output),
			$"Unable to create template {id}. Check test output for errors.");

		FileUtilities.ReplaceInFile(projectFile,
			"<WindowsPackageType>None</WindowsPackageType>",
			$"""
			<WindowsAppSDKSelfContained>{wasdkself}</WindowsAppSDKSelfContained>
			<SelfContained>{netself}</SelfContained>
			<WindowsPackageType>{packageType}</WindowsPackageType>
			""");

		var extendedBuildProps = BuildProps;
		extendedBuildProps.Add($"TargetFramework={DotNetCurrent}-windows10.0.19041.0");

		Assert.True(DotnetInternal.Build(projectFile, "Debug", properties: extendedBuildProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");
	}

	[Theory]
	[InlineData("maui", true, "None")]
	[InlineData("maui", true, "MSIX")]
	[InlineData("maui", false, "None")]
	[InlineData("maui", false, "MSIX")]
	public void BuildWindowsRidGraph(string id, bool useRidGraph, string packageType)
	{
		SetTestIdentifier(id, useRidGraph, packageType);
		if (TestEnvironment.IsMacOS)
		{
			if (true) return; // Skip: "This test is designed for testing a windows build."
		}

		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New(id, projectDir, DotNetCurrent, output: _output),
			$"Unable to create template {id}. Check test output for errors.");

		FileUtilities.ReplaceInFile(projectFile,
			"<WindowsPackageType>None</WindowsPackageType>",
			$"""
			<UseRidGraph>{useRidGraph}</UseRidGraph>
			<WindowsPackageType>{packageType}</WindowsPackageType>
			""");

		var extendedBuildProps = BuildProps;
		extendedBuildProps.Add($"TargetFramework={DotNetCurrent}-windows10.0.19041.0");

		Assert.True(DotnetInternal.Build(projectFile, "Debug", properties: extendedBuildProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");
	}

	[Theory]
	[InlineData("maui", DotNetCurrent, "Release", false)]
	[InlineData("maui", DotNetPrevious, "Release", false)]
	[InlineData("maui-blazor", DotNetCurrent, "Release", false)]
	[InlineData("maui-blazor", DotNetPrevious, "Release", false)]
	public void PublishUnpackaged(string id, string framework, string config, bool usesRidGraph)
	{
		SetTestIdentifier(id, framework, config, usesRidGraph);
		if (!TestEnvironment.IsWindows)
		{
			if (true) return; // Skip: "Running Windows templates is only supported on Windows."
		}

		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New(id, projectDir, framework, output: _output),
			$"Unable to create template {id}. Check test output for errors.");

		// .NET 9 is Unpackaged by default, so we don't have to do anything
		FileUtilities.ShouldContainInFile(projectFile,
			"<WindowsPackageType>None</WindowsPackageType>");

		Assert.True(DotnetInternal.Publish(projectFile, config, framework: $"{framework}-windows10.0.19041.0", properties: BuildProps, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");

		var publishRoot = Path.Combine(projectDir, $"bin/{config}/{framework}-windows10.0.19041.0");
		if (framework == DotNetPrevious)
		{
			var rid = usesRidGraph ? "win10-x64" : "win-x64";
			publishRoot = Path.Combine(publishRoot, rid);
		}
		var assetsRoot = Path.Combine(publishRoot, "publish");

		if (id == "maui")
		{
			AssetExists("dotnet_bot.scale-100.png");
		}

		AssetExists("appiconLogo.scale-100.png");
		AssetExists("OpenSans-Regular.ttf");
		AssetExists("splashSplashScreen.scale-100.png");
		AssetExists("AboutAssets.txt");

		void AssetExists(string filename)
		{
			var fullpath = Path.Combine(assetsRoot!, filename);
			Assert.True(File.Exists(fullpath),
				$"Unable to find expected asset: {fullpath}");
		}
	}

	[Theory]
	[InlineData("maui", DotNetCurrent, "Release")]
	[InlineData("maui", DotNetPrevious, "Release")]
	[InlineData("maui-blazor", DotNetCurrent, "Release")]
	[InlineData("maui-blazor", DotNetPrevious, "Release")]
	public void PublishPackaged(string id, string framework, string config)
	{
		SetTestIdentifier(id, framework, config);
		if (!TestEnvironment.IsWindows)
		{
			if (true) return; // Skip: "Running Windows templates is only supported on Windows."
		}

		var projectDir = TestDirectory;
		var name = Path.GetFileName(projectDir);
		var projectFile = Path.Combine(projectDir, $"{name}.csproj");

		Assert.True(DotnetInternal.New(id, projectDir, framework, output: _output),
			$"Unable to create template {id}. Check test output for errors.");

		// .NET 9 and later was Unpackaged, so we need to remove the line
		FileUtilities.ReplaceInFile(projectFile,
			"<WindowsPackageType>None</WindowsPackageType>",
			"");

		Assert.True(DotnetInternal.Publish(projectFile, config, framework: $"{framework}-windows10.0.19041.0", properties: BuildProps, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");

		// MSIX packaging uses the project-root AppPackages directory for both target frameworks.
		var assetsRoot = Path.Combine(projectDir, "AppPackages", $"{name}_1.0.0.1_Test");

		var msixFiles = Directory.GetFiles(assetsRoot, "*.msix");
		Assert.Single(msixFiles);
		using var package = System.IO.Compression.ZipFile.OpenRead(msixFiles[0]);
		var manifest = package.GetEntry("AppxManifest.xml");
		Assert.NotNull(manifest);
		using var manifestStream = manifest.Open();
		var document = System.Xml.Linq.XDocument.Load(manifestStream);
		var manifestNamespace = document.Root!.Name.Namespace;
		var expectedArchitecture = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture switch
		{
			System.Runtime.InteropServices.Architecture.X86 => "x86",
			System.Runtime.InteropServices.Architecture.X64 => "x64",
			System.Runtime.InteropServices.Architecture.Arm64 => "arm64",
			_ => throw new PlatformNotSupportedException("Unsupported Windows process architecture.")
		};
		Assert.Equal(expectedArchitecture, (string?)document.Root.Element(manifestNamespace + "Identity")?.Attribute("ProcessorArchitecture"));
	}

	[Fact]
	public void BuildWithIdentityClient()
	{
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New("maui", projectDir, DotNetCurrent, output: _output),
			$"Unable to create template maui. Check test output for errors.");

		// .NET 9 and later was Unpackaged, so we need to remove the line
		FileUtilities.ReplaceInFile(projectFile,
			"</Project>",
			"""
			<ItemGroup Condition="$(TargetFramework.Contains('-windows'))">
			  <PackageReference Include="Microsoft.Identity.Client" Version="4.79.1" />
			  <PackageReference Include="Microsoft.Identity.Client.Desktop.WinUI3" Version="4.79.1"/>
			</ItemGroup>
			</Project>
			""");

		Assert.True(DotnetInternal.Build(projectFile, "Debug", properties: BuildProps, msbuildWarningsAsErrors: true, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");
	}
}
