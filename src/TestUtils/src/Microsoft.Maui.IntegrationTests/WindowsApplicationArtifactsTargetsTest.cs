using System.Security;

namespace Microsoft.Maui.IntegrationTests;

[Trait("Category", "Build")]
public class WindowsApplicationArtifactsTargetsTest : BaseBuildTest
{
	public WindowsApplicationArtifactsTargetsTest(IntegrationTestFixture fixture, ITestOutputHelper output)
		: base(fixture, output)
	{
	}

	static string TargetsFile => Path.Combine(
		TestEnvironment.GetMauiDirectory(),
		"src",
		"Core",
		"src",
		"nuget",
		"buildTransitive",
		"WinUI.ApplicationArtifacts.targets");

	static string CoreTargetsDirectory => Path.GetDirectoryName(TargetsFile)!;

	const string ArtifactFormat =
		"%(FullPath)|%(PackageFormat)|%(IsDirectory)|%(Signed)|%(EntryPoint)|%(RuntimeIdentifier)|%(PlatformName)|%(ApplicationId)|%(ApplicationTitle)|%(ApplicationName)|%(ApplicationDisplayVersion)|%(ApplicationVersion)|%(Extended)";

	[Fact]
	public void PackagedBuildReportsOnlyFinalPackages()
	{
		SetTestIdentifier(nameof(PackagedBuildReportsOnlyFinalPackages));
		var packageDir = Directory.CreateDirectory(Path.Combine(TestDirectory, "Dependencies", "AppPackages")).FullName;
		var packageTestDir = Directory.CreateDirectory(Path.Combine(packageDir, "ArtifactApp_2.3.4.5_x64_Test")).FullName;
		var targetDir = Directory.CreateDirectory(Path.Combine(TestDirectory, "bin", "Debug", "net11.0-windows")).FullName;
		var uploadDir = Directory.CreateDirectory(Path.Combine(targetDir, "Upload")).FullName;
		var intermediateDir = Directory.CreateDirectory(Path.Combine(TestDirectory, "obj", "Debug")).FullName;

		var primary = CreateFile(packageTestDir, "ArtifactApp_2.3.4.5_x64.msix");
		var bundle = CreateFile(packageTestDir, "ArtifactApp_2.3.4.5_x64.msixbundle");
		var uploadPackage = CreateFile(uploadDir, "ArtifactApp_2.3.4.5_x64.msix");
		var storeUpload = CreateFile(packageDir, "ArtifactApp_2.3.4.5_x64.msixupload");
		var appInstaller = CreateFile(packageDir, "ArtifactApp.appinstaller");
		var reportedPackage = CreateFile(packageTestDir, "ArtifactApp_2.3.4.5_arm64.msix");
		var symbols = CreateFile(packageTestDir, "ArtifactApp_2.3.4.5_x64.appxsym");
		var certificate = CreateFile(packageTestDir, "ArtifactApp.cer");
		var installScript = CreateFile(packageTestDir, "Install.ps1");
		var dependency = CreateFile(Path.Combine(packageTestDir, "Dependencies", "x64"), "Framework.msix");
		var support = CreateFile(packageDir, "install.json");
		var intermediate = CreateFile(intermediateDir, "intermediate.msix");

		var manifest = Path.Combine(targetDir, "AppxManifest.xml");
		File.WriteAllText(manifest, """
			<?xml version="1.0" encoding="utf-8"?>
			<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10">
			  <Identity Name="11111111-2222-3333-4444-555555555555" Publisher="CN=Test" Version="2.3.4.5" />
			  <Properties>
			    <DisplayName>ms-resource:PackageDisplayName</DisplayName>
			  </Properties>
			  <Applications>
			    <Application Id="App" Executable="ArtifactApp.exe" EntryPoint="ArtifactApp.App" />
			  </Applications>
			</Package>
			""");

		var artifactsFile = Path.Combine(TestDirectory, "application-artifacts.txt");
		var projectFile = Path.Combine(TestDirectory, "Packaged.proj");

		File.WriteAllText(projectFile, $"""
			<Project>
			  <PropertyGroup>
			    <TargetFramework>net11.0-windows10.0.19041.0</TargetFramework>
			    <OutputType>WinExe</OutputType>
			    <BuildingProject>false</BuildingProject>
			    <MicrosoftWindowsAppSDKPackageDir>{Escape(packageDir)}</MicrosoftWindowsAppSDKPackageDir>
			    <WindowsPackageType>MSIX</WindowsPackageType>
			    <GenerateAppxPackageOnBuild>true</GenerateAppxPackageOnBuild>
			    <TargetDir>{Escape(WithDirectorySeparator(targetDir))}</TargetDir>
			    <OutDir>{Escape(WithDirectorySeparator(targetDir))}</OutDir>
			    <IntermediateOutputPath>{Escape(WithDirectorySeparator(intermediateDir))}</IntermediateOutputPath>
			    <AppxPackageDir>{Escape(WithDirectorySeparator(packageDir))}</AppxPackageDir>
			    <AppxPackageTestDir>{Escape(WithDirectorySeparator(packageTestDir))}</AppxPackageTestDir>
			    <AppxUploadPackageDir>{Escape(WithDirectorySeparator(uploadDir))}</AppxUploadPackageDir>
			    <AppxPackageOutput>{Escape(primary)}</AppxPackageOutput>
			    <AppxBundleOutput>{Escape(bundle)}</AppxBundleOutput>
			    <AppxUploadPackageOutput>{Escape(uploadPackage)}</AppxUploadPackageOutput>
			    <AppxStoreContainer>{Escape(storeUpload)}</AppxStoreContainer>
			    <FinalAppxManifestName>{Escape(manifest)}</FinalAppxManifestName>
			    <RuntimeIdentifier>win-x64</RuntimeIdentifier>
			    <AppxPackageSigningEnabled>true</AppxPackageSigningEnabled>
			    <AssemblyName>ArtifactApp</AssemblyName>
			    <ApplicationTitle>Project Title</ApplicationTitle>
			    <ApplicationName>Project Name</ApplicationName>
			    <GetApplicationArtifactsDependsOn>ExtendCollectedArtifacts</GetApplicationArtifactsDependsOn>
			  </PropertyGroup>
			  <Target Name="Build" DependsOnTargets="GenerateMsixPackage" />
			  <Target Name="_ComputeAppxPackageOutput" />
			  <Target Name="GenerateMsixPackage">
			    <PropertyGroup>
			      <BuildingProject>true</BuildingProject>
			    </PropertyGroup>
			    <ItemGroup>
			      <FinalAppxPackageItem Include="{Escape(primary)}" />
			      <AppInstallerFilePath Include="{Escape(appInstaller)}" />
			      <InstallerFileWrites Include="{Escape(primary)};{Escape(certificate)};{Escape(dependency)};{Escape(appInstaller)};{Escape(support)}" />
			      <PackagingFileWrites Include="{Escape(primary)};{Escape(bundle)};{Escape(storeUpload)};{Escape(reportedPackage)};{Escape(symbols)};{Escape(installScript)};{Escape(dependency)};{Escape(intermediate)};{Escape(uploadPackage)}" />
			      <AllBuiltSideloadPackages Include="{Escape(primary)};{Escape(bundle)}" />
			    </ItemGroup>
			  </Target>
			  <Import Project="{Escape(TargetsFile)}" />
			  <Target Name="ExtendCollectedArtifacts">
			    <ItemGroup>
			      <ApplicationArtifact Update="@(ApplicationArtifact)" Extended="true" />
			    </ItemGroup>
			  </Target>
			  <Target Name="WriteApplicationArtifacts" DependsOnTargets="GetApplicationArtifacts">
			    <WriteLinesToFile File="{Escape(artifactsFile)}" Lines="@(ApplicationArtifact->'{ArtifactFormat}')" Overwrite="true" />
			  </Target>
			</Project>
			""");

		Assert.True(
			DotnetInternal.Run("msbuild", $"\"{projectFile}\" -t:WriteApplicationArtifacts -v:minimal", output: _output),
			"Unable to execute the packaged Windows ApplicationArtifact fixture.");

		var artifacts = File.ReadAllLines(artifactsFile).Select(ArtifactRecord.Parse).ToArray();

		Assert.Equal(5, artifacts.Length);
		AssertFormat(primary, "msix");
		AssertFormat(reportedPackage, "msix");
		AssertFormat(bundle, "msixbundle");
		AssertFormat(storeUpload, "msixupload");
		AssertFormat(appInstaller, "appinstaller");

		Assert.All(artifacts, artifact =>
		{
			Assert.Equal("false", artifact.IsDirectory, ignoreCase: true);
			Assert.Equal(artifact.PackageFormat == "appinstaller" ? "false" : "true", artifact.Signed, ignoreCase: true);
			Assert.Equal("ArtifactApp.exe", artifact.EntryPoint);
			Assert.Equal("win-x64", artifact.RuntimeIdentifier);
			Assert.Equal("Windows", artifact.PlatformName);
			Assert.Equal("11111111-2222-3333-4444-555555555555", artifact.ApplicationId);
			Assert.Equal("ms-resource:PackageDisplayName", artifact.ApplicationTitle);
			Assert.Equal("ms-resource:PackageDisplayName", artifact.ApplicationName);
			Assert.Equal("2.3.4", artifact.ApplicationDisplayVersion);
			Assert.Equal("5", artifact.ApplicationVersion);
			Assert.Equal("true", artifact.Extended);
		});

		void AssertFormat(string path, string format)
		{
			var artifact = Assert.Single(artifacts, candidate => SamePath(candidate.Path, path));
			Assert.Equal(format, artifact.PackageFormat);
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void PackagedPublishReportsFinalArtifacts(bool queryFirst, bool skippedProducer)
	{
		SetTestIdentifier(queryFirst, skippedProducer);
		var package = Path.Combine(TestDirectory, "Published.msix");
		var previousPackage = skippedProducer ? CreateFile(TestDirectory, "Previous.msix") : string.Empty;
		var artifactsFile = Path.Combine(TestDirectory, "application-artifacts.txt");
		var projectFile = Path.Combine(TestDirectory, "PublishPackage.proj");

		File.WriteAllText(projectFile, $"""
			<Project>
			  <PropertyGroup>
			    <TargetFramework>net11.0-windows10.0.19041.0</TargetFramework>
			    <OutputType>WinExe</OutputType>
			    <BuildingProject>true</BuildingProject>
			    <MicrosoftWindowsAppSDKPackageDir>{Escape(TestDirectory)}</MicrosoftWindowsAppSDKPackageDir>
			    <WindowsPackageType>MSIX</WindowsPackageType>
			    <GenerateAppxPackageOnBuild>false</GenerateAppxPackageOnBuild>
			    <AppxPackageOutput>{Escape(previousPackage)}</AppxPackageOutput>
			    <AssemblyName>ArtifactApp</AssemblyName>
			    <GetApplicationArtifactsDependsOn>ExtendCollectedArtifacts</GetApplicationArtifactsDependsOn>
			  </PropertyGroup>
			  <Target Name="Build" DependsOnTargets="{(skippedProducer ? "GenerateMsixPackage" : string.Empty)}" />
			  <Target Name="_ComputeAppxPackageOutput" />
			  <Target Name="GenerateMsixPackage" Condition="'$(GenerateAppxPackageOnBuild)' == 'true' or '$(PublishAppxPackage)' == 'true'">
			    <PropertyGroup>
			      <AppxPackageOutput>{Escape(package)}</AppxPackageOutput>
			    </PropertyGroup>
			    <WriteLinesToFile File="{Escape(package)}" Lines="package" Overwrite="true" />
			    <ItemGroup>
			      <PackagingFileWrites Include="{Escape(package)}" />
			    </ItemGroup>
			  </Target>
			  <Import Project="{Escape(TargetsFile)}" />
			  <Target Name="ExtendCollectedArtifacts">
			    <ItemGroup>
			      <ApplicationArtifact Update="@(ApplicationArtifact)" Extended="true" />
			    </ItemGroup>
			  </Target>
			  <Target Name="AssertBuildHasNoPackage" AfterTargets="GetApplicationArtifacts">
			    <Error Condition="'@(ApplicationArtifact)' != '' or Exists('{Escape(package)}')" Text="The build-only query must not generate a package." />
			  </Target>
			  <Target Name="EnablePublishPackaging">
			    <PropertyGroup>
			      <PublishAppxPackage>true</PublishAppxPackage>
			    </PropertyGroup>
			  </Target>
			  <Target Name="Publish" DependsOnTargets="EnablePublishPackaging" />
			  <Target Name="WritePublishedApplicationArtifacts" AfterTargets="Publish">
			    <WriteLinesToFile File="{Escape(artifactsFile)}" Lines="@(ApplicationArtifact->'{ArtifactFormat}')" Overwrite="true" />
			  </Target>
			</Project>
			""");

		var targets = queryFirst ? "GetApplicationArtifacts;Publish" : "Publish";
		Assert.True(
			DotnetInternal.Run("msbuild", $"\"{projectFile}\" -t:{targets} -v:minimal", output: _output),
			"Unable to collect packaged publish artifacts.");
		Assert.True(File.Exists(artifactsFile), "The publish consumer did not receive any packaged artifacts.");
		var artifact = ArtifactRecord.Parse(Assert.Single(File.ReadAllLines(artifactsFile)));
		Assert.True(SamePath(package, artifact.Path));
		Assert.Equal("msix", artifact.PackageFormat);
		Assert.Equal("true", artifact.Extended);
	}

	[Theory]
	[InlineData("net11.0", "WinExe", true, true, false, true, false)]
	[InlineData("net11.0-windows10.0.19041.0", "Library", true, true, false, true, false)]
	[InlineData("net11.0-windows10.0.19041.0", "WinExe", false, true, false, true, false)]
	[InlineData("net11.0-windows10.0.19041.0", "WinExe", true, false, false, true, false)]
	[InlineData("net11.0-windows10.0.19041.0", "WinExe", true, true, true, true, false)]
	[InlineData("net11.0-windows10.0.19041.0", "WinExe", true, true, false, false, false)]
	[InlineData("net11.0-windows10.0.19041.0", "WinExe", true, true, false, true, true)]
	public void TargetsOnlyCollectArtifactsForRealWindowsAppSdkApplications(
		string targetFramework,
		string outputType,
		bool hasWindowsAppSdk,
		bool enabled,
		bool designTimeBuild,
		bool buildingProject,
		bool expectsArtifact)
	{
		SetTestIdentifier(targetFramework, outputType, hasWindowsAppSdk, enabled, designTimeBuild, buildingProject);
		var targetDir = Path.Combine(TestDirectory, "bin");
		_ = CreateFile(targetDir, "ArtifactApp.exe");
		var artifactsFile = Path.Combine(TestDirectory, "application-artifacts.txt");
		var projectFile = Path.Combine(TestDirectory, "Inert.proj");

		File.WriteAllText(projectFile, $"""
			<Project>
			  <PropertyGroup>
			    <TargetFramework>{targetFramework}</TargetFramework>
			    <OutputType>{outputType}</OutputType>
			    <BuildingProject>{buildingProject}</BuildingProject>
			    <DesignTimeBuild>{designTimeBuild}</DesignTimeBuild>
			    <EnableWindowsApplicationArtifacts>{enabled}</EnableWindowsApplicationArtifacts>
			    <MicrosoftWindowsAppSDKPackageDir>{(hasWindowsAppSdk ? Escape(TestDirectory) : string.Empty)}</MicrosoftWindowsAppSDKPackageDir>
			    <WindowsPackageType>None</WindowsPackageType>
			    <TargetDir>{Escape(WithDirectorySeparator(targetDir))}</TargetDir>
			    <TargetName>ArtifactApp</TargetName>
			  </PropertyGroup>
			  <Target Name="Build" />
			  <Import Project="{Escape(TargetsFile)}" />
			  <Target Name="WriteApplicationArtifacts" DependsOnTargets="GetApplicationArtifacts">
			    <WriteLinesToFile File="{Escape(artifactsFile)}" Lines="@(ApplicationArtifact)" Overwrite="true" />
			  </Target>
			</Project>
			""");

		Assert.True(
			DotnetInternal.Run("msbuild", $"\"{projectFile}\" -t:WriteApplicationArtifacts -v:minimal", output: _output),
			"Unable to execute the Windows ApplicationArtifact activation fixture.");
		var paths = File.Exists(artifactsFile) ? File.ReadAllLines(artifactsFile) : [];
		if (expectsArtifact)
			Assert.True(SamePath(targetDir, Assert.Single(paths)));
		else
			Assert.Empty(paths);
	}

	[Fact]
	public void DisabledFeaturePreservesExistingArtifactProducerFromDirectoryBuildTargets()
	{
		SetTestIdentifier(nameof(DisabledFeaturePreservesExistingArtifactProducerFromDirectoryBuildTargets));
		var existingArtifact = CreateFile(TestDirectory, "Existing.zip");
		var artifactsFile = Path.Combine(TestDirectory, "existing-application-artifacts.txt");
		var directoryBuildTargets = Path.Combine(TestDirectory, "Directory.Build.targets");
		var projectFile = Path.Combine(TestDirectory, "Disabled.csproj");
		var coreTargetsDirectory = Directory.CreateDirectory(Path.Combine(TestDirectory, "CoreTargets")).FullName;

		foreach (var fileName in new[]
		{
			"Microsoft.Maui.Core.targets",
			"Microsoft.Maui.Core.Before.targets",
			"Microsoft.Maui.Core.After.targets",
			"WinUI.targets",
			"WinUI.ApplicationArtifacts.targets",
		})
		{
			File.Copy(
				Path.Combine(CoreTargetsDirectory, fileName),
				Path.Combine(coreTargetsDirectory, fileName));
		}

		File.WriteAllText(Path.Combine(coreTargetsDirectory, "Microsoft.Maui.Core.BundledVersions.targets"), "<Project />");

		File.WriteAllText(directoryBuildTargets, $"""
			<Project>
			  <Target Name="GetApplicationArtifacts" Returns="@(ApplicationArtifact)">
			    <ItemGroup>
			      <ApplicationArtifact Include="{Escape(existingArtifact)}" PackageFormat="zip" />
			    </ItemGroup>
			  </Target>
			</Project>
			""");

		File.WriteAllText(projectFile, $"""
			<Project Sdk="Microsoft.NET.Sdk">
			  <PropertyGroup>
			    <TargetFramework>net11.0-windows10.0.19041.0</TargetFramework>
			    <TargetPlatformIdentifier>windows</TargetPlatformIdentifier>
			    <OutputType>WinExe</OutputType>
			    <MicrosoftWindowsAppSDKPackageDir>{Escape(TestDirectory)}</MicrosoftWindowsAppSDKPackageDir>
			    <EnableWindowsApplicationArtifacts>false</EnableWindowsApplicationArtifacts>
			  </PropertyGroup>
			  <Import Project="{Escape(Path.Combine(coreTargetsDirectory, "Microsoft.Maui.Core.targets"))}" />
			  <Target Name="WriteApplicationArtifacts" DependsOnTargets="GetApplicationArtifacts">
			    <WriteLinesToFile File="{Escape(artifactsFile)}"
			                      Lines="@(ApplicationArtifact->'%(FullPath)|%(PackageFormat)')"
			                      Overwrite="true" />
			  </Target>
			</Project>
			""");

		Assert.True(
			DotnetInternal.Run("msbuild", $"\"{projectFile}\" -t:WriteApplicationArtifacts -v:minimal", output: _output),
			"Unable to execute the disabled Windows ApplicationArtifact fixture.");
		Assert.Equal(
			$"{existingArtifact}|zip",
			Assert.Single(File.ReadAllLines(artifactsFile)));
	}

	[Fact]
	public void SparsePackageReportsTheFinalMsix()
	{
		SetTestIdentifier(nameof(SparsePackageReportsTheFinalMsix));
		var targetDir = Directory.CreateDirectory(Path.Combine(TestDirectory, "bin")).FullName;
		var sparsePackage = CreateFile(targetDir, "SparseApp.msix");
		var artifactsFile = Path.Combine(TestDirectory, "application-artifacts.txt");
		var projectFile = Path.Combine(TestDirectory, "Sparse.proj");

		File.WriteAllText(projectFile, $"""
			<Project>
			  <PropertyGroup>
			    <TargetFramework>net11.0-windows10.0.19041.0</TargetFramework>
			    <OutputType>WinExe</OutputType>
			    <BuildingProject>false</BuildingProject>
			    <MicrosoftWindowsAppSDKPackageDir>{Escape(TestDirectory)}</MicrosoftWindowsAppSDKPackageDir>
			    <WindowsPackageType>Sparse</WindowsPackageType>
			    <TargetDir>{Escape(WithDirectorySeparator(targetDir))}</TargetDir>
			    <AppxPackageOutput>{Escape(sparsePackage)}</AppxPackageOutput>
			    <AssemblyName>SparseApp</AssemblyName>
			  </PropertyGroup>
			  <Target Name="Build">
			    <PropertyGroup>
			      <BuildingProject>true</BuildingProject>
			    </PropertyGroup>
			  </Target>
			  <Target Name="_ComputeAppxPackageOutput" />
			  <Target Name="GenerateMsixPackage" />
			  <Import Project="{Escape(TargetsFile)}" />
			  <Target Name="WriteApplicationArtifacts" DependsOnTargets="GetApplicationArtifacts">
			    <WriteLinesToFile File="{Escape(artifactsFile)}" Lines="@(ApplicationArtifact->'{ArtifactFormat}')" Overwrite="true" />
			  </Target>
			</Project>
			""");

		Assert.True(
			DotnetInternal.Run("msbuild", $"\"{projectFile}\" -t:WriteApplicationArtifacts -v:minimal", output: _output),
			"Unable to execute the sparse Windows ApplicationArtifact fixture.");

		var artifact = ArtifactRecord.Parse(Assert.Single(File.ReadAllLines(artifactsFile)));
		Assert.True(SamePath(sparsePackage, artifact.Path));
		Assert.Equal("msix", artifact.PackageFormat);
		Assert.Equal("false", artifact.IsDirectory, ignoreCase: true);
		Assert.Equal("false", artifact.Signed, ignoreCase: true);
		Assert.Equal("Windows", artifact.PlatformName);
	}

	[Theory]
	[InlineData(true, false)]
	[InlineData(false, false)]
	[InlineData(true, true)]
	public void PackagedBuildUsesCachedManifestMetadataAndFallsBackWhenTokensApply(bool inMemoryLoaded, bool hasAdditionalTokens)
	{
		SetTestIdentifier(inMemoryLoaded, hasAdditionalTokens);
		var packageDir = Directory.CreateDirectory(Path.Combine(TestDirectory, "AppPackages")).FullName;
		var intermediateDir = Directory.CreateDirectory(Path.Combine(TestDirectory, "obj")).FullName;
		var intermediateManifestDir = Directory.CreateDirectory(Path.Combine(intermediateDir, "resizetizer", "m")).FullName;
		var primary = CreateFile(packageDir, "CachedApp_3.4.5.6_x64.msix");
		var generatedManifest = CreateFile(intermediateManifestDir, "Package.appxmanifest");
		var metadataFile = Path.Combine(intermediateDir, "mauimanifest.metadata");
		if (!inMemoryLoaded)
		{
			File.WriteAllLines(metadataFile,
			[
				"Identity=com.example.cached",
				"Version=3.4.5.6",
				"Publisher=CN=Cached",
				"DisplayName=Cached Title",
				"Executable=$targetnametoken$.exe",
			]);
		}

		var finalManifest = Path.Combine(TestDirectory, "bin", "AppxManifest.xml");
		if (hasAdditionalTokens)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(finalManifest)!);
			File.WriteAllText(finalManifest, """
				<?xml version="1.0" encoding="utf-8"?>
				<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10">
				  <Identity Name="com.example.tokenized" Publisher="CN=Test" Version="7.8.9.10" />
				  <Properties>
				    <DisplayName>Tokenized Title</DisplayName>
				  </Properties>
				  <Applications>
				    <Application Id="App" Executable="TokenizedApp.exe" EntryPoint="CachedApp.App" />
				  </Applications>
				</Package>
				""");
		}

		var artifactsFile = Path.Combine(TestDirectory, "application-artifacts.txt");
		var projectFile = Path.Combine(TestDirectory, "CachedManifest.proj");

		File.WriteAllText(projectFile, $"""
			<Project>
			  <PropertyGroup>
			    <TargetFramework>net11.0-windows10.0.19041.0</TargetFramework>
			    <OutputType>WinExe</OutputType>
			    <BuildingProject>true</BuildingProject>
			    <MicrosoftWindowsAppSDKPackageDir>{Escape(packageDir)}</MicrosoftWindowsAppSDKPackageDir>
			    <WindowsPackageType>MSIX</WindowsPackageType>
			    <GenerateAppxPackageOnBuild>true</GenerateAppxPackageOnBuild>
			    <AppxPackageOutput>{Escape(primary)}</AppxPackageOutput>
			    <FinalAppxManifestName>{Escape(finalManifest)}</FinalAppxManifestName>
			    <TargetName>CachedApp</TargetName>
			    <AssemblyName>CachedApp</AssemblyName>
			    <_MauiIntermediateManifest>{Escape(WithDirectorySeparator(intermediateManifestDir))}</_MauiIntermediateManifest>
			    <_MauiManifestMetadataFile>{Escape(metadataFile)}</_MauiManifestMetadataFile>
			    <_MauiAppxManifestMetadataLoadedFrom>{(inMemoryLoaded ? Escape(generatedManifest) : string.Empty)}</_MauiAppxManifestMetadataLoadedFrom>
			    <_MauiAppxManifestIdentityValue>{(inMemoryLoaded ? "com.example.cached" : string.Empty)}</_MauiAppxManifestIdentityValue>
			    <_MauiAppxManifestVersionValue>{(inMemoryLoaded ? "3.4.5.6" : string.Empty)}</_MauiAppxManifestVersionValue>
			    <_MauiAppxManifestDisplayNameValue>{(inMemoryLoaded ? "Cached Title" : string.Empty)}</_MauiAppxManifestDisplayNameValue>
			    <_MauiAppxManifestExecutableValue>{(inMemoryLoaded ? "$targetnametoken$.exe" : string.Empty)}</_MauiAppxManifestExecutableValue>
			  </PropertyGroup>
			  <ItemGroup>
			    <AppxManifest Include="{Escape(generatedManifest)}" />
			    <AdditionalAppxManifestToken Include="CustomToken" Value="Tokenized" Condition="'{hasAdditionalTokens}' == 'true'" />
			  </ItemGroup>
			  <Target Name="Build" />
			  <Target Name="_ComputeAppxPackageOutput" />
			  <Import Project="{Escape(TargetsFile)}" />
			  <Target Name="WriteApplicationArtifacts" DependsOnTargets="GetApplicationArtifacts">
			    <WriteLinesToFile File="{Escape(artifactsFile)}" Lines="@(ApplicationArtifact->'{ArtifactFormat}')" Overwrite="true" />
			  </Target>
			</Project>
			""");

		Assert.True(
			DotnetInternal.Run("msbuild", $"\"{projectFile}\" -t:WriteApplicationArtifacts -v:minimal", output: _output),
			"Unable to execute the cached manifest metadata fixture.");

		var artifact = ArtifactRecord.Parse(Assert.Single(File.ReadAllLines(artifactsFile)));
		Assert.True(SamePath(primary, artifact.Path));
		Assert.Equal(hasAdditionalTokens ? "TokenizedApp.exe" : "CachedApp.exe", artifact.EntryPoint);
		Assert.Equal(hasAdditionalTokens ? "com.example.tokenized" : "com.example.cached", artifact.ApplicationId);
		Assert.Equal(hasAdditionalTokens ? "Tokenized Title" : "Cached Title", artifact.ApplicationTitle);
		Assert.Equal(hasAdditionalTokens ? "Tokenized Title" : "Cached Title", artifact.ApplicationName);
		Assert.Equal(hasAdditionalTokens ? "7.8.9" : "3.4.5", artifact.ApplicationDisplayVersion);
		Assert.Equal(hasAdditionalTokens ? "10" : "6", artifact.ApplicationVersion);
	}

	[Fact]
	public void BundleBuildExcludesIntermediateMainPackageAndStaleStoreContainer()
	{
		SetTestIdentifier(nameof(BundleBuildExcludesIntermediateMainPackageAndStaleStoreContainer));
		var packageDir = Directory.CreateDirectory(Path.Combine(TestDirectory, "AppPackages")).FullName;
		var packageTestDir = Directory.CreateDirectory(Path.Combine(packageDir, "BundleApp_1.0.0.1_Test")).FullName;
		var targetDir = Directory.CreateDirectory(Path.Combine(TestDirectory, "bin", "Debug", "net11.0-windows")).FullName;

		var intermediateMainPackage = CreateFile(targetDir, "BundleApp_1.0.0.1_x64_Debug.msix");
		var staleStoreContainer = CreateFile(packageDir, "BundleApp_1.0.0.1_x64_Debug.msixupload");
		var bundlePath = Path.Combine(packageTestDir, "BundleApp_1.0.0.1_x64_Debug.msixbundle");
		var layoutDll = CreateFile(targetDir, "BundleApp.dll");
		var artifactsFile = Path.Combine(TestDirectory, "application-artifacts.txt");
		var projectFile = Path.Combine(TestDirectory, "BundleBuild.proj");

		File.WriteAllText(projectFile, $"""
			<Project>
			  <PropertyGroup>
			    <TargetFramework>net11.0-windows10.0.19041.0</TargetFramework>
			    <OutputType>WinExe</OutputType>
			    <BuildingProject>true</BuildingProject>
			    <MicrosoftWindowsAppSDKPackageDir>{Escape(packageDir)}</MicrosoftWindowsAppSDKPackageDir>
			    <WindowsPackageType>MSIX</WindowsPackageType>
			    <GenerateAppxPackageOnBuild>true</GenerateAppxPackageOnBuild>
			    <ProduceAppxBundle>true</ProduceAppxBundle>
			    <BuildAppxUploadPackageForUap>false</BuildAppxUploadPackageForUap>
			    <AppxMainPackageOutput>{Escape(intermediateMainPackage)}</AppxMainPackageOutput>
			    <AppxBundleOutput>{Escape(bundlePath)}</AppxBundleOutput>
			    <AppxStoreContainer>{Escape(staleStoreContainer)}</AppxStoreContainer>
			    <AppxManifestIdentityName>com.example.bundleapp</AppxManifestIdentityName>
			    <AppxManifestIdentityVersion>1.0.0.1</AppxManifestIdentityVersion>
			    <TargetName>BundleApp</TargetName>
			    <AssemblyName>BundleApp</AssemblyName>
			  </PropertyGroup>
			  <Target Name="GenerateMsixPackage" />
			  <Target Name="_GenerateAppxPackage">
			    <WriteLinesToFile File="{Escape(bundlePath)}" Lines="bundle" Overwrite="true" />
			    <ItemGroup>
			      <InstallerFileWrites Include="{Escape(intermediateMainPackage)};{Escape(bundlePath)};{Escape(layoutDll)}" />
			      <PackagingFileWrites Include="{Escape(bundlePath)};{Escape(layoutDll)}" />
			    </ItemGroup>
			  </Target>
			  <Target Name="Build" DependsOnTargets="GenerateMsixPackage;_GenerateAppxPackage" />
			  <Target Name="_ComputeAppxPackageOutput" />
			  <Import Project="{Escape(TargetsFile)}" />
			  <Target Name="WriteApplicationArtifacts" DependsOnTargets="GetApplicationArtifacts">
			    <WriteLinesToFile File="{Escape(artifactsFile)}" Lines="@(ApplicationArtifact->'{ArtifactFormat}')" Overwrite="true" />
			  </Target>
			</Project>
			""");

		Assert.True(
			DotnetInternal.Run("msbuild", $"\"{projectFile}\" -t:WriteApplicationArtifacts -v:minimal", output: _output),
			"Unable to execute the Windows bundle artifact fixture.");

		var artifact = ArtifactRecord.Parse(Assert.Single(File.ReadAllLines(artifactsFile)));
		Assert.True(SamePath(bundlePath, artifact.Path));
		Assert.Equal("msixbundle", artifact.PackageFormat);
		Assert.Equal("BundleApp.exe", artifact.EntryPoint);
		Assert.Equal("com.example.bundleapp", artifact.ApplicationId);
		Assert.Equal("1.0.0", artifact.ApplicationDisplayVersion);
		Assert.Equal("1", artifact.ApplicationVersion);
	}

	[Theory]
	[InlineData(false, false, false)]
	[InlineData(true, false, false)]
	[InlineData(true, true, false)]
	[InlineData(true, true, true)]
	public void UnpackagedPublishReportsItsOutputDirectoryAndExtensionMetadata(bool buildFirst, bool sharedBuildPath, bool seedStaleArtifact)
	{
		SetTestIdentifier(buildFirst, sharedBuildPath, seedStaleArtifact);
		var targetDir = Directory.CreateDirectory(Path.Combine(TestDirectory, "bin")).FullName;
		var publishDir = Path.Combine(targetDir, "publish");
		var externalArtifactPath = sharedBuildPath ? targetDir : CreateFile(TestDirectory, "ExternalArtifact.zip");
		var externalArtifactFormat = sharedBuildPath ? "external-directory" : "zip";
		_ = CreateFile(targetDir, "UnpackagedApp.exe");
		var buildArtifactsFile = Path.Combine(TestDirectory, "build-application-artifacts.txt");
		var publishArtifactsFile = Path.Combine(TestDirectory, "publish-application-artifacts.txt");
		var projectFile = Path.Combine(TestDirectory, "Unpackaged.proj");

		File.WriteAllText(projectFile, $"""
			<Project>
			  <PropertyGroup>
			    <TargetFramework>net11.0-windows10.0.19041.0</TargetFramework>
			    <OutputType>WinExe</OutputType>
			    <BuildingProject>true</BuildingProject>
			    <MicrosoftWindowsAppSDKPackageDir>{Escape(TestDirectory)}</MicrosoftWindowsAppSDKPackageDir>
			    <WindowsPackageType>None</WindowsPackageType>
			    <TargetDir>{Escape(WithDirectorySeparator(targetDir))}</TargetDir>
			    <PublishDir>{Escape(WithDirectorySeparator(publishDir))}</PublishDir>
			    <TargetName>UnpackagedApp</TargetName>
			    <AssemblyName>UnpackagedApp</AssemblyName>
			    <RuntimeIdentifier>win-arm64</RuntimeIdentifier>
			    <ApplicationId>com.example.unpackaged</ApplicationId>
			    <ApplicationTitle>Unpackaged App</ApplicationTitle>
			    <ApplicationDisplayVersion>1.2.3</ApplicationDisplayVersion>
			    <ApplicationVersion>4</ApplicationVersion>
			    <GetApplicationArtifactsDependsOn>ExtendCollectedArtifacts</GetApplicationArtifactsDependsOn>
			  </PropertyGroup>
			  <ItemGroup>
			    <ApplicationArtifact Include="{Escape(externalArtifactPath)}" PackageFormat="{externalArtifactFormat}"
			                         ApplicationTitle="External Artifact" Extended="external-producer" />
			    <ApplicationArtifact Include="{Escape(targetDir)}" PackageFormat="stale"
			                         Condition="'{seedStaleArtifact}' == 'true'">
			      <_MauiWindowsApplicationArtifact>true</_MauiWindowsApplicationArtifact>
			    </ApplicationArtifact>
			  </ItemGroup>
			  <Target Name="Build" />
			  <Target Name="PreparePublishOutput">
			    <MakeDir Directories="$(PublishDir)" />
			    <Copy SourceFiles="$(TargetDir)UnpackagedApp.exe" DestinationFolder="$(PublishDir)" />
			  </Target>
			  <Import Project="{Escape(TargetsFile)}" />
			  <Target Name="ExtendCollectedArtifacts">
			    <ItemGroup>
			      <ApplicationArtifact Update="@(ApplicationArtifact)" Condition="'%(ApplicationArtifact.PackageFormat)' == 'directory'" ApplicationTitle="Extended Title">
			        <Extended>%(ApplicationArtifact.FullPath)</Extended>
			      </ApplicationArtifact>
			    </ItemGroup>
			  </Target>
			  <Target Name="Publish" DependsOnTargets="PreparePublishOutput" />
			  <Target Name="WriteBuildApplicationArtifacts" DependsOnTargets="GetApplicationArtifacts">
			    <WriteLinesToFile File="{Escape(buildArtifactsFile)}" Lines="@(ApplicationArtifact->'{ArtifactFormat}')" Overwrite="true" />
			  </Target>
			  <Target Name="WritePublishedApplicationArtifacts" AfterTargets="Publish">
			    <WriteLinesToFile File="{Escape(publishArtifactsFile)}" Lines="@(ApplicationArtifact->'{ArtifactFormat}')" Overwrite="true" />
			  </Target>
			</Project>
			""");

		var targets = buildFirst ? "WriteBuildApplicationArtifacts;Publish" : "Publish";
		Assert.True(
			DotnetInternal.Run("msbuild", $"\"{projectFile}\" -t:{targets} -v:minimal", output: _output),
			"Unable to collect unpackaged publish artifacts.");
		if (buildFirst)
			AssertDirectoryArtifact(buildArtifactsFile, targetDir, targetDir);
		AssertDirectoryArtifact(publishArtifactsFile, publishDir, buildFirst ? targetDir : publishDir);

		void AssertDirectoryArtifact(string artifactsFile, string expectedDirectory, string extensionDirectory)
		{
			var artifacts = File.ReadAllLines(artifactsFile).Select(ArtifactRecord.Parse).ToArray();
			var externalArtifact = Assert.Single(artifacts, candidate => candidate.PackageFormat == externalArtifactFormat);
			Assert.True(SamePath(externalArtifactPath, externalArtifact.Path));
			Assert.Equal("External Artifact", externalArtifact.ApplicationTitle);
			Assert.Equal("external-producer", externalArtifact.Extended);

			var artifact = Assert.Single(artifacts, candidate => candidate != externalArtifact);
			Assert.True(SamePath(expectedDirectory, artifact.Path), $"Expected '{expectedDirectory}' but got '{artifact.Path}'.");
			Assert.Equal("directory", artifact.PackageFormat);
			Assert.Equal("true", artifact.IsDirectory, ignoreCase: true);
			Assert.Equal("false", artifact.Signed, ignoreCase: true);
			Assert.Equal("UnpackagedApp.exe", artifact.EntryPoint);
			Assert.Equal("win-arm64", artifact.RuntimeIdentifier);
			Assert.Equal("Windows", artifact.PlatformName);
			Assert.Equal("com.example.unpackaged", artifact.ApplicationId);
			Assert.Equal("Extended Title", artifact.ApplicationTitle);
			Assert.True(SamePath(extensionDirectory, artifact.Extended));
			Assert.Equal("1.2.3", artifact.ApplicationDisplayVersion);
			Assert.Equal("4", artifact.ApplicationVersion);
		}
	}

	static bool SamePath(string left, string right) =>
		string.Equals(
			Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
			Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)),
			StringComparison.OrdinalIgnoreCase);

	static string CreateFile(string directory, string fileName)
	{
		Directory.CreateDirectory(directory);
		var path = Path.Combine(directory, fileName);
		File.WriteAllText(path, fileName);
		return path;
	}

	static string WithDirectorySeparator(string path) =>
		path.EndsWith(Path.DirectorySeparatorChar, StringComparison.Ordinal) ? path : path + Path.DirectorySeparatorChar;

	static string Escape(string value) => SecurityElement.Escape(value) ?? string.Empty;

	sealed record ArtifactRecord(
		string Path,
		string PackageFormat,
		string IsDirectory,
		string Signed,
		string EntryPoint,
		string RuntimeIdentifier,
		string PlatformName,
		string ApplicationId,
		string ApplicationTitle,
		string ApplicationName,
		string ApplicationDisplayVersion,
		string ApplicationVersion,
		string Extended)
	{
		public static ArtifactRecord Parse(string line)
		{
			var fields = line.Split('|');
			Assert.Equal(13, fields.Length);
			return new(fields[0], fields[1], fields[2], fields[3], fields[4], fields[5], fields[6],
				fields[7], fields[8], fields[9], fields[10], fields[11], fields[12]);
		}
	}
}
