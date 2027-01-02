using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Xml.Linq;
using Xunit;

namespace Microsoft.Maui.Resizetizer.Tests
{
	public class MauiResizetizerTargetsTests : BaseTest
	{
		public MauiResizetizerTargetsTests(ITestOutputHelper output)
			: base(output)
		{
		}

		[Theory]
		[InlineData("18.5", false, false)]
		[InlineData("18.6", false, true)]
		[InlineData("18.5", true, true)]
		public void ResizetizerChecksMinimumMSBuildVersion(string version, bool disabled, bool succeeds)
		{
			Directory.CreateDirectory(DestinationDirectory);
			var targetFile = Path.Combine(DestinationDirectory, "Resizetizer.targets");
			// MSBuildVersion is reserved. Substitute only its source so the real imported
			// target, version threshold, error, and BeforeTargets wiring are still tested.
			File.WriteAllText(targetFile, File.ReadAllText(GetTargetFile())
				.Replace("$(MSBuildVersion)", "$(TestMSBuildVersion)", StringComparison.Ordinal));
			var projectFile = Path.Combine(DestinationDirectory, "CheckVersion.proj");
			File.WriteAllText(projectFile,
				$"""
				<Project>
				  <PropertyGroup>
				    <IntermediateOutputPath>obj\</IntermediateOutputPath>
				    <TestMSBuildVersion>{version}</TestMSBuildVersion>
				    <DisableResizetizer>{(disabled ? "true" : "false")}</DisableResizetizer>
				  </PropertyGroup>
				  <Import Project="{SecurityElement.Escape(targetFile)}" />
				  <Target Name="ProcessMauiAssets">
				    <Message Importance="high" Text="Reached asset processing." />
				  </Target>
				  <Target Name="Validate" DependsOnTargets="ProcessMauiAssets" />
				</Project>
				""");

			var output = RunDotnetMSBuild(projectFile, expectedExitCode: succeeds ? 0 : 1);
			if (succeeds)
			{
				Assert.Contains("Reached asset processing.", output, StringComparison.Ordinal);
				Assert.DoesNotContain("Microsoft.Maui.Resizetizer requires MSBuild", output, StringComparison.Ordinal);
			}
			else
			{
				Assert.Contains($"Microsoft.Maui.Resizetizer requires MSBuild 18.6 or later, but this build is running MSBuild {version}. Update Visual Studio or the .NET SDK.", output, StringComparison.Ordinal);
				Assert.DoesNotContain("Reached asset processing.", output, StringComparison.Ordinal);
			}
		}

		[Fact]
		public void ProcessMauiSplashScreensSelectsFirstSplashForThemedAppleMetadata()
		{
			var targetFile = GetTargetFile();
			var metadataElements = GetSplashMetadataElements(targetFile);
			var projectFile = Path.Combine(DestinationDirectory, "SelectFirstSplash.proj");
			Directory.CreateDirectory(DestinationDirectory);

			File.WriteAllText(projectFile,
				$$"""
				<Project>
				  <PropertyGroup>
				    <_ResizetizerIsiOSApp>True</_ResizetizerIsiOSApp>
				    <SupportedOSPlatformVersion>14.0</SupportedOSPlatformVersion>
				  </PropertyGroup>
				  <ItemGroup>
				    <MauiSplashScreen Include="splash.png" DarkFile="first-dark.png" />
				    <MauiSplashScreen Include="splash.png" Color="#ffffff" />
				  </ItemGroup>
				  <Target Name="Validate">
				{{metadataElements}}
				    <Message Importance="high" Text="First=$(_MauiFirstSplashScreenIdentity); DarkFile=$(_MauiFirstSplashScreenDarkFile); FirstColor=$(_MauiFirstSplashScreenColor); Themed=$(_MauiHasThemedSplashScreen); Color=$(_MauiLaunchScreenColorName)" />
				    <Error Condition="'$(_MauiFirstSplashScreenIdentity)' != 'splash.png'" Text="Expected the first splash screen identity, got '$(_MauiFirstSplashScreenIdentity)'." />
				    <Error Condition="'$(_MauiFirstSplashScreenDarkFile)' != 'first-dark.png'" Text="Expected dark metadata from the first duplicate splash screen item, got '$(_MauiFirstSplashScreenDarkFile)'." />
				    <Error Condition="'$(_MauiFirstSplashScreenColor)' != ''" Text="Expected color metadata from the second duplicate splash screen item to be ignored, got '$(_MauiFirstSplashScreenColor)'." />
				    <Error Condition="'$(_MauiHasThemedSplashScreen)' != 'true'" Text="Expected the first splash screen dark metadata to enable themed Apple splash screens." />
				    <Error Condition="'$(_MauiLaunchScreenColorName)' != ''" Text="Expected color metadata from later splash screen items to be ignored, got '$(_MauiLaunchScreenColorName)'." />
				    <Error Condition="'$(_MauiShouldUseThemedAppleSplashScreen)' != 'true'" Text="Expected themed Apple splash screen generation to be enabled." />
				  </Target>
				</Project>
				""");

			var output = RunDotnetMSBuild(projectFile);

			Assert.Contains("First=splash.png; DarkFile=first-dark.png; FirstColor=; Themed=true; Color=", output, StringComparison.Ordinal);
		}

		[Fact]
		public void ProcessMauiSplashScreensWarnsWhenThemedAppleSplashIsUnsupported()
		{
			var targetFile = GetTargetFile();
			var metadataAndWarnings = GetSplashMetadataElements(targetFile, includeWarnings: true);
			var projectFile = Path.Combine(DestinationDirectory, "UnsupportedThemedSplash.proj");
			Directory.CreateDirectory(DestinationDirectory);

			File.WriteAllText(projectFile,
				$$"""
				<Project>
				  <PropertyGroup>
				    <_ResizetizerIsiOSSpecificApp>True</_ResizetizerIsiOSSpecificApp>
				    <SupportedOSPlatformVersion>13.0</SupportedOSPlatformVersion>
				  </PropertyGroup>
				  <ItemGroup>
				    <MauiSplashScreen Include="first.png" DarkFile="first-dark.png" />
				  </ItemGroup>
				  <Target Name="Validate">
				{{metadataAndWarnings}}
				    <Error Condition="'$(_MauiHasThemedSplashScreen)' != 'true'" Text="Expected themed splash metadata to be detected." />
				    <Error Condition="'$(_MauiShouldUseThemedAppleSplashScreen)' == 'true'" Text="Expected themed Apple splash screen generation to stay disabled." />
				  </Target>
				</Project>
				""");

			var output = RunDotnetMSBuild(projectFile);

			Assert.Contains("Themed MauiSplashScreen assets require iOS or iPadOS 14.0 or later", output, StringComparison.Ordinal);
		}

		[Fact]
		public void ProcessMauiSplashScreensPassesNormalizedSplashItemsToAndroid()
		{
			var targetFile = GetTargetFile();

			var doc = XDocument.Load(targetFile);
			var processSplashScreens = Assert.Single(doc.Root.Elements(), e => e.Name.LocalName == "Target" && e.Attribute("Name")?.Value == "ProcessMauiSplashScreens");
			var generateAndroid = Assert.Single(processSplashScreens.Elements(), e => e.Name.LocalName == "GenerateSplashAndroidResources");

			Assert.Equal("@(_MauiSplashScreenWithHashes)", generateAndroid.Attribute("MauiSplashScreen")?.Value);
		}

		[Fact]
		public void ResizetizeCollectItemsHashesOnlyFirstSplashDarkFile()
		{
			var targetFile = GetTargetFile();
			var darkFileHashElements = GetDarkFileHashElements(targetFile);
			var projectFile = Path.Combine(DestinationDirectory, "FirstDarkFileHash.proj");
			var firstDarkFile = Path.Combine(DestinationDirectory, "first-dark.png");
			var secondDarkFile = Path.Combine(DestinationDirectory, "second-dark.png");
			Directory.CreateDirectory(DestinationDirectory);

			File.WriteAllText(projectFile,
				$$"""
				<Project>
				  <ItemGroup>
				    <_MauiSplashScreenWithHashes Include="first.png" DarkFile="{{firstDarkFile}}" />
				    <_MauiSplashScreenWithHashes Include="second.png" DarkFile="{{secondDarkFile}}" />
				  </ItemGroup>
				  <Target Name="Validate">
				{{darkFileHashElements}}
				    <Message Importance="high" Text="DarkFiles=@(_MauiSplashScreenDarkFile)" />
				    <Error Condition="'@(_MauiSplashScreenDarkFile)' != '{{firstDarkFile}}'" Text="Expected only the first splash screen DarkFile to be hashed, got '@(_MauiSplashScreenDarkFile)'." />
				  </Target>
				</Project>
				""");

			var output = RunDotnetMSBuild(projectFile);

			Assert.Contains($"DarkFiles={firstDarkFile}", output, StringComparison.Ordinal);
		}

		static string GetSplashMetadataElements(string targetFile, bool includeWarnings = false)
		{
			var doc = XDocument.Load(targetFile);
			var processSplashScreens = Assert.Single(doc.Root.Elements(), e => e.Name.LocalName == "Target" && e.Attribute("Name")?.Value == "ProcessMauiSplashScreens");
			var propertyGroups = processSplashScreens
				.Elements()
				.Where(e => e.Name.LocalName == "PropertyGroup")
				.ToArray();

			var firstSplashMetadata = Assert.Single(propertyGroups, e => e.Elements().Any(child => child.Name.LocalName == "_MauiHasSplashScreens"));
			var themedSplashMetadata = Assert.Single(propertyGroups, e => e.Elements().Any(child => child.Name.LocalName == "_MauiHasThemedSplashScreen"));

			var elements = includeWarnings
				? new[] { firstSplashMetadata, themedSplashMetadata }.Concat(processSplashScreens.Elements().Where(e => e.Name.LocalName == "Warning"))
				: new[] { firstSplashMetadata, themedSplashMetadata };

			return string.Join(Environment.NewLine, elements.Select(e => StripNamespace(e).ToString(SaveOptions.DisableFormatting)));
		}

		static string GetDarkFileHashElements(string targetFile)
		{
			var doc = XDocument.Load(targetFile);
			var collectItems = Assert.Single(doc.Root.Elements(), e => e.Name.LocalName == "Target" && e.Attribute("Name")?.Value == "ResizetizeCollectItems");
			var darkFileUpdate = Assert.Single(collectItems.Elements(), e =>
				e.Name.LocalName == "ItemGroup" &&
				e.Elements().Any(child => child.Name.LocalName == "_MauiSplashScreenWithHashes" && child.Attribute("DarkFile") is not null));
			var firstDarkFileMetadata = Assert.Single(collectItems.Elements(), e =>
				e.Name.LocalName == "PropertyGroup" &&
				e.Elements().Any(child => child.Name.LocalName == "_MauiFirstSplashScreenDarkFileForHash"));
			var darkFileHashItem = Assert.Single(collectItems.Elements(), e =>
				e.Name.LocalName == "ItemGroup" &&
				e.Elements().Any(child => child.Name.LocalName == "_MauiSplashScreenDarkFile"));

			return string.Join(Environment.NewLine, new[] { darkFileUpdate, firstDarkFileMetadata, darkFileHashItem }.Select(e => StripNamespace(e).ToString(SaveOptions.DisableFormatting)));
		}

		static XElement StripNamespace(XElement element) =>
			new(
				element.Name.LocalName,
				element.Attributes().Where(a => !a.IsNamespaceDeclaration).Select(a => new XAttribute(a.Name.LocalName, a.Value)),
				element.Nodes().Select(n => n is XElement child ? StripNamespace(child) : n));

		string RunDotnetMSBuild(string projectFile, int expectedExitCode = 0)
		{
			const int timeoutMilliseconds = 60_000;
			var startInfo = new ProcessStartInfo
			{
				FileName = GetDotNetHost(),
				WorkingDirectory = DestinationDirectory,
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
			};
			startInfo.ArgumentList.Add("msbuild");
			startInfo.ArgumentList.Add(projectFile);
			startInfo.ArgumentList.Add("-t:Validate");
			startInfo.ArgumentList.Add("-nologo");
			startInfo.ArgumentList.Add("-v:minimal");

			using var process = Process.Start(startInfo);
			Assert.NotNull(process);

			var outputTask = process.StandardOutput.ReadToEndAsync();
			var errorTask = process.StandardError.ReadToEndAsync();
			if (!process.WaitForExit(timeoutMilliseconds))
			{
				process.Kill(entireProcessTree: true);
				process.WaitForExit();
				var timedOutOutput = outputTask.GetAwaiter().GetResult();
				var timedOutError = errorTask.GetAwaiter().GetResult();
				Assert.Fail($"MSBuild timed out after {timeoutMilliseconds}ms.\n{timedOutOutput}{timedOutError}");
			}

			var output = outputTask.GetAwaiter().GetResult();
			var error = errorTask.GetAwaiter().GetResult();

			Output.WriteLine(output);
			Output.WriteLine(error);

			Assert.Equal(expectedExitCode, process.ExitCode);

			return output + error;
		}

		[Fact]
		public void WindowsAppxManifestAttributesPersistAcrossIncrementalBuilds()
		{
			Directory.CreateDirectory(DestinationDirectory);
			var sourceManifest = Path.Combine(DestinationDirectory, "Source.appxmanifest");
			File.Copy(Path.Combine(AppContext.BaseDirectory, "testdata", "appxmanifest", "empty.appxmanifest"), sourceManifest);

			var attributesFile = Path.Combine(DestinationDirectory, "assembly-attributes.txt");
			var metadataFile = Path.Combine(DestinationDirectory, "obj", "mauimanifest.metadata");
			var projectFile = Path.Combine(DestinationDirectory, "AppxAttributes.proj");

			File.WriteAllText(projectFile,
				$"""
				<Project>
				  <PropertyGroup>
				    <TargetFramework>net11.0-windows10.0.19041.0</TargetFramework>
				    <TargetFrameworkIdentifier>.NETCoreApp</TargetFrameworkIdentifier>
				    <OutputType>WinExe</OutputType>
				    <MicrosoftWindowsAppSDKPackageDir>{SecurityElement.Escape(DestinationDirectory)}</MicrosoftWindowsAppSDKPackageDir>
				    <IntermediateOutputPath>obj{Path.DirectorySeparatorChar}</IntermediateOutputPath>
				    <ApplicationId>com.example.resizetizercached</ApplicationId>
				    <ApplicationTitle>Cached = Manifest;Title</ApplicationTitle>
				    <ApplicationDisplayVersion>2.4.6</ApplicationDisplayVersion>
				    <ApplicationVersion>8</ApplicationVersion>
				    <EnableMauiAssetProcessing>false</EnableMauiAssetProcessing>
				    <EnableMauiSplashScreenProcessing>false</EnableMauiSplashScreenProcessing>
				    <EnableMauiFontProcessing>false</EnableMauiFontProcessing>
				    <EnableMauiImageProcessing>false</EnableMauiImageProcessing>
				  </PropertyGroup>
				  <ItemGroup>
				    <AppxManifest Include="{SecurityElement.Escape(sourceManifest)}" />
				  </ItemGroup>
				  <Import Project="{SecurityElement.Escape(GetTargetFile())}" />
				  <Target Name="GetAssemblyAttributes" />
				  <Target Name="Validate" DependsOnTargets="GetAssemblyAttributes">
				    <WriteLinesToFile File="{SecurityElement.Escape(attributesFile)}"
				                      Lines="@(AssemblyAttribute->'%(_Parameter1)|%(_Parameter2)')"
				                      Overwrite="true" />
				  </Target>
				</Project>
				""");

			var expectedAttributes = new[]
			{
				"Microsoft.Maui.ApplicationModel.AppInfo.PackageName|com.example.resizetizercached",
				"Microsoft.Maui.ApplicationModel.AppInfo.PublisherName|.NET Foundation",
				"Microsoft.Maui.ApplicationModel.AppInfo.Name|Cached = Manifest;Title",
				"Microsoft.Maui.ApplicationModel.AppInfo.Version|2.4.6.8",
			};

			// First run: generates the manifest and writes mauimanifest.metadata.
			_ = RunDotnetMSBuild(projectFile);
			Assert.True(File.Exists(metadataFile), $"Expected metadata file at {metadataFile}.");
			Assert.Equal(expectedAttributes, File.ReadAllLines(attributesFile));

			// Second run: MauiGeneratePackageAppxManifest skips as up-to-date and reloads mauimanifest.metadata.
			var firstMetadataTimestamp = File.GetLastWriteTimeUtc(metadataFile);
			File.Delete(attributesFile);
			_ = RunDotnetMSBuild(projectFile);
			Assert.Equal(firstMetadataTimestamp, File.GetLastWriteTimeUtc(metadataFile));
			Assert.Equal(expectedAttributes, File.ReadAllLines(attributesFile));
		}

		static string GetDotNetHost()
		{
			var dotnetHost = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");

			return !string.IsNullOrWhiteSpace(dotnetHost) && File.Exists(dotnetHost)
				? dotnetHost
				: "dotnet";
		}

		static string GetTargetFile()
		{
			var targetFile = Path.Combine(AppContext.BaseDirectory, "Microsoft.Maui.Resizetizer.After.targets");
			Assert.True(File.Exists(targetFile), $"Expected target file to be copied to test output: {targetFile}");

			return targetFile;
		}
	}
}
