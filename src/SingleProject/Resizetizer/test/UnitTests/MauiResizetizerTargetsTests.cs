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
		public void DesignTimeBuildDoesNotProcessResourcesOrWriteStamps()
		{
			Directory.CreateDirectory(DestinationDirectory);
			var projectFile = Path.Combine(DestinationDirectory, "DesignTimeResources.proj");
			var intermediateDirectory = Path.Combine(DestinationDirectory, "obj") + Path.DirectorySeparatorChar;
			File.WriteAllText(projectFile,
				$$"""
				<Project>
				  <PropertyGroup>
				    <DesignTimeBuild>true</DesignTimeBuild>
				    <IntermediateOutputPath>{{intermediateDirectory}}</IntermediateOutputPath>
				    <TargetFrameworkIdentifier>.NETCoreApp</TargetFrameworkIdentifier>
				    <TargetPlatformIdentifier>android</TargetPlatformIdentifier>
				    <AndroidApplication>true</AndroidApplication>
				  </PropertyGroup>
				  <Import Project="{{GetTargetFile()}}" />
				  <ItemGroup>
				    <MauiImage Include="missing-image.png" />
				    <MauiFont Include="missing-font.ttf" />
				    <MauiSplashScreen Include="missing-splash.svg" />
				    <MauiAsset Include="missing-asset.txt" />
				  </ItemGroup>
				  <Target Name="Validate" DependsOnTargets="ResizetizeCollectItems;ProcessMauiAssets;ProcessMauiFonts;ProcessMauiSplashScreens;ResizetizeImages">
				    <Error Condition="'@(FileWrites)' != ''" Text="Design-time resource processing must not register writes: @(FileWrites)" />
				  </Target>
				</Project>
				""");

			RunDotnetMSBuild(projectFile);
			Assert.False(Directory.Exists(intermediateDirectory), "Design-time builds must not create resource outputs, input caches or stamps.");
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void WindowsDesignTimeBuildLeavesPackageManifestUntouched(bool existingOutputs)
		{
			Directory.CreateDirectory(DestinationDirectory);
			var projectFile = Path.Combine(DestinationDirectory, "DesignTimeManifest.proj");
			var manifest = Path.Combine(DestinationDirectory, "Source.appxmanifest");
			File.Copy(Path.Combine(AppContext.BaseDirectory, "testdata", "appxmanifest", "empty.appxmanifest"), manifest);

			var intermediateDirectory = Path.Combine(DestinationDirectory, "obj");
			var manifestDirectory = Path.Combine(intermediateDirectory, "resizetizer", "m");
			var generatedManifest = Path.Combine(manifestDirectory, "Package.appxmanifest");
			var stamp = Path.Combine(intermediateDirectory, "mauimanifest.stamp");
			var oldTimestamp = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
			if (existingOutputs)
			{
				Directory.CreateDirectory(manifestDirectory);
				File.Copy(manifest, generatedManifest);
				File.WriteAllText(stamp, "");
				File.SetLastWriteTimeUtc(generatedManifest, oldTimestamp);
				File.SetLastWriteTimeUtc(stamp, oldTimestamp);
			}

			File.WriteAllText(projectFile,
				$$"""
				<Project>
				  <PropertyGroup>
				    <DesignTimeBuild>true</DesignTimeBuild>
				    <IntermediateOutputPath>{{intermediateDirectory}}/</IntermediateOutputPath>
				    <TargetFramework>net11.0-windows10.0.19041.0</TargetFramework>
				    <TargetFrameworkIdentifier>.NETCoreApp</TargetFrameworkIdentifier>
				    <OutputType>WinExe</OutputType>
				    <MicrosoftWindowsAppSDKPackageDir>WindowsAppSdk/</MicrosoftWindowsAppSDKPackageDir>
				    <ApplicationId>com.example.manifest</ApplicationId>
				  </PropertyGroup>
				  <Import Project="{{GetTargetFile()}}" />
				  <PropertyGroup>
				    <_MauiIntermediateManifest>{{manifestDirectory}}/</_MauiIntermediateManifest>
				  </PropertyGroup>
				  <ItemGroup>
				    <AppxManifest Include="Source.appxmanifest" />
				    <MauiIcon Include="appicon.svg" />
				  </ItemGroup>
				  <Target Name="GetAssemblyAttributes" />
				  <Target Name="Validate" DependsOnTargets="GetAssemblyAttributes">
				    <Error Condition="'$(_ResizetizerIsWindowsAppSdk)' != 'True'" Text="Expected Windows App SDK Resizetizer targets to be enabled." />
				  </Target>
				</Project>
				""");

			RunDotnetMSBuild(projectFile);

			if (existingOutputs)
			{
				Assert.Equal(File.ReadAllText(manifest), File.ReadAllText(generatedManifest));
				Assert.Equal(oldTimestamp, File.GetLastWriteTimeUtc(generatedManifest));
				Assert.Equal(oldTimestamp, File.GetLastWriteTimeUtc(stamp));
			}
			else
			{
				Assert.False(File.Exists(generatedManifest));
				Assert.False(File.Exists(stamp));
			}
		}

		[Fact]
		public void DesignTimeBuildDoesNotInvalidateExistingResourceCaches()
		{
			Directory.CreateDirectory(DestinationDirectory);
			var projectFile = Path.Combine(DestinationDirectory, "DesignTimeCaches.proj");
			var fontCache = Path.Combine(DestinationDirectory, "font.outputs");
			var splashCache = Path.Combine(DestinationDirectory, "splash.outputs");
			var iconCache = Path.Combine(DestinationDirectory, "icon.inputs");
			foreach (var file in new[] { fontCache, splashCache, iconCache })
				File.WriteAllText(file, "missing-output");

			File.WriteAllText(projectFile,
				$$"""
				<Project>
				  <Import Project="{{GetTargetFile()}}" />
				  <PropertyGroup>
				    <DesignTimeBuild>true</DesignTimeBuild>
				    <_MauiFontOutputsFile>{{fontCache}}</_MauiFontOutputsFile>
				    <_MauiSplashOutputsFile>{{splashCache}}</_MauiSplashOutputsFile>
				    <_MauiNativeAppleIconInputsFile>{{iconCache}}</_MauiNativeAppleIconInputsFile>
				  </PropertyGroup>
				  <Target Name="Validate" DependsOnTargets="_ReadMauiFontOutputs;_ReadMauiSplashOutputs;_InvalidateRemovedMauiNativeAppleIconCache" />
				</Project>
				""");

			RunDotnetMSBuild(projectFile);
			foreach (var file in new[] { fontCache, splashCache, iconCache })
				Assert.Equal("missing-output", File.ReadAllText(file));
		}

		[Fact]
		public void CheckMauiFontOutputsWarnsOnlyForSharedOutputNames()
		{
			var projectFile = Path.Combine(DestinationDirectory, "CheckFontOutputs.proj");
			Directory.CreateDirectory(DestinationDirectory);

			File.WriteAllText(projectFile,
				$"""
				<Project>
				  <ItemGroup>
				    <MauiFont Include="Fonts/Sample.ttf" />
				    <MauiFont Include="Other/Sample.ttf" />
				    <MauiFont Include="Fonts/Unique.ttf" />
				    <MauiFont Include="./Fonts/Unique.ttf" />
				  </ItemGroup>
				  <Import Project="{GetTargetFile()}" />
				  <Target Name="Validate" DependsOnTargets="_CheckMauiFontOutputs" />
				</Project>
				""");

			var output = RunDotnetMSBuild(projectFile);

			Assert.Contains("warning MAUI1004: Different MauiFont sources map to output 'Sample.ttf'", output, StringComparison.Ordinal);
			Assert.DoesNotContain("map to output 'Unique.ttf'", output, StringComparison.Ordinal);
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

		[Theory]
		[InlineData(true, true, "only 'second.png' will be used.")]
		[InlineData(false, false, "only 'first.png' will be used.")]
		[InlineData(true, false, "No splash screen will be generated for this target.")]
		public void ProcessMauiSplashScreensWarnsWithActualSelection(bool isApple, bool isIos, string expectedWarning)
		{
			var splashElements = GetSplashMetadataElements(GetTargetFile(), includeWarnings: true);
			var projectFile = Path.Combine(DestinationDirectory, "WarnAboutMultipleSplashScreens.proj");
			Directory.CreateDirectory(DestinationDirectory);

			File.WriteAllText(projectFile,
				$$"""
				<Project>
				  <PropertyGroup>
				    <_ResizetizerIsiOSApp>{{isApple}}</_ResizetizerIsiOSApp>
				    <_ResizetizerIsiOSSpecificApp>{{isIos}}</_ResizetizerIsiOSSpecificApp>
				    <_ResizetizerIsAndroidApp>{{!isApple}}</_ResizetizerIsAndroidApp>
				    <_ResizetizerPlatformIsMacCatalyst>{{isApple && !isIos}}</_ResizetizerPlatformIsMacCatalyst>
				  </PropertyGroup>
				  <ItemGroup>
				    <MauiSplashScreen Include="first.png" />
				    <MauiSplashScreen Include="second.png" Link="linked.png" />
				    <_MauiSplashScreenWithHashes Include="@(MauiSplashScreen)" InputsFileHash="test" />
				  </ItemGroup>
				  <Target Name="Validate">
				{{splashElements}}
				  </Target>
				</Project>
				""");

			var output = RunDotnetMSBuild(projectFile);

			Assert.Contains(expectedWarning, output, StringComparison.Ordinal);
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

		[Fact]
		public void ProcessMauiAssetsDoesNotOptimizeRawAssetsOnAppleUnlessRequested()
		{
			var targetFile = GetTargetFile();
			var appleAssetElements = GetAppleAssetElements(targetFile);
			var projectFile = Path.Combine(DestinationDirectory, "AppleRawAssets.proj");
			Directory.CreateDirectory(DestinationDirectory);

			File.WriteAllText(projectFile,
				$$"""
				<Project>
				  <PropertyGroup>
				    <_ResizetizerIsiOSApp>True</_ResizetizerIsiOSApp>
				  </PropertyGroup>
				  <ItemGroup>
				    <_MauiAssetItemWithMetadata Include="raw.png" Link="raw.png" />
				    <_MauiAssetItemWithMetadata Include="optimized.png" Link="optimized.png" Optimize="true" />
				  </ItemGroup>
				  <Target Name="Validate">
				{{appleAssetElements}}
				    <Message Importance="high" Text="Content=@(Content->'%(Identity):%(Link):%(Optimize)', '|')" />
				  </Target>
				</Project>
				""");

			var output = RunDotnetMSBuild(projectFile);

			Assert.Contains("Content=raw.png:raw.png:false|optimized.png:optimized.png:true", output, StringComparison.Ordinal);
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
				? processSplashScreens.Elements().Where(e =>
					e == firstSplashMetadata || e == themedSplashMetadata || e.Name.LocalName == "Warning" ||
					e.Elements().Any(child => child.Name.LocalName is "_MauiSplashScreenWithHashesInFilename" or "_MauiSelectedSplashScreen"))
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

		static string GetAppleAssetElements(string targetFile)
		{
			var doc = XDocument.Load(targetFile);
			var processAssets = Assert.Single(doc.Root.Elements(), e => e.Name.LocalName == "Target" && e.Attribute("Name")?.Value == "ProcessMauiAssets");
			var appleAssets = Assert.Single(processAssets.Elements(), e =>
				e.Name.LocalName == "ItemGroup" &&
				e.Elements().Any(child => child.Name.LocalName == "Content"));

			return StripNamespace(appleAssets).ToString(SaveOptions.DisableFormatting);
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
