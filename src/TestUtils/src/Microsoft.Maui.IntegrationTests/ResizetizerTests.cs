using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Build.Framework;
using Microsoft.Build.Logging.StructuredLogger;

namespace Microsoft.Maui.IntegrationTests;

[Trait("Category", "Build")]
public class ResizetizerTests : BaseBuildTest
{
	public ResizetizerTests(IntegrationTestFixture fixture, ITestOutputHelper output) : base(fixture, output) { }

	const string BlankSvgContents =
		"""
		<?xml version="1.0" encoding="UTF-8" standalone="no"?>
		<svg width="456" height="456" viewBox="0 0 456 456" version="1.1" xmlns="http://www.w3.org/2000/svg">
			<rect x="0" y="0" width="456" height="456" fill="#512BD4" />
		</svg>
		""";

	[Theory]
	[InlineData("android", true, false)]
	[InlineData("android", false, false)]
	[InlineData("ios", true, false)]
	[InlineData("ios", false, false)]
	[InlineData("android", false, true)]
	[InlineData("ios", false, true)]
	public void PackagedResizetizerRendersSvgFiltersAndText(string platform, bool isAppIcon, bool isSplashScreen)
	{
		SetTestIdentifier(platform, isAppIcon, isSplashScreen);

		var projectFile = Path.Combine(TestDirectory, "SvgFilters.csproj");
		File.WriteAllText(Path.Combine(TestDirectory, "filtered.svg"),
			"""
			<svg width="456" height="456" viewBox="0 0 456 456" xmlns="http://www.w3.org/2000/svg">
				<filter id="blur"><feGaussianBlur stdDeviation="8" /></filter>
				<rect x="32" y="32" width="392" height="392" fill="#512BD4" filter="url(#blur)" />
				<text x="64" y="256" font-family="Arial" font-size="64" fill="black">MAUI</text>
			</svg>
			""");
		// Run the packaged task in MSBuild, not the test host's different SkiaSharp asset selection.
		File.WriteAllText(projectFile,
			$$"""
			<Project Sdk="Microsoft.NET.Sdk">
				<PropertyGroup>
					<TargetFramework>{{DotNetCurrent}}</TargetFramework>
				</PropertyGroup>
				<ItemGroup>
					<PackageReference Include="Microsoft.Maui.Resizetizer" Version="{{MauiPackageVersion}}" />
					<Image Include="filtered.svg" IsAppIcon="{{isAppIcon}}" Condition="'{{isSplashScreen}}' != 'True'" />
					<MauiSplashScreen Include="filtered.svg" Color="#512BD4" Condition="'{{isSplashScreen}}' == 'True'" />
				</ItemGroup>
				<Target Name="RenderSvg">
					<MakeDir Directories="rendered" />
					<ResizetizeImages PlatformType="{{platform}}" IntermediateOutputPath="rendered" Images="@(Image)"
						Condition="'{{isSplashScreen}}' != 'True'" />
					<GenerateSplashAndroidResources MauiSplashScreen="@(MauiSplashScreen)" IntermediateOutputPath="rendered"
						Condition="'{{isSplashScreen}}' == 'True' and '{{platform}}' == 'android'" />
					<GenerateSplashStoryboard MauiSplashScreen="@(MauiSplashScreen)" IntermediateOutputPath="rendered"
						Condition="'{{isSplashScreen}}' == 'True' and '{{platform}}' == 'ios'" />
				</Target>
			</Project>
			""");

		Assert.True(DotnetInternal.Build(projectFile, "Debug", target: "RenderSvg", properties: BuildProps, output: _output),
			"Packaged Resizetizer failed to render SVG filters and text. Check test output for errors.");
		Assert.NotEmpty(Directory.GetFiles(Path.Combine(TestDirectory, "rendered"), "*.png", SearchOption.AllDirectories));
		if (isSplashScreen)
		{
			var outputDirectory = Path.Combine(TestDirectory, "rendered");
			if (platform == "android")
			{
				Assert.True(File.Exists(Path.Combine(outputDirectory, "values", "maui_colors.xml")));
				Assert.True(File.Exists(Path.Combine(outputDirectory, "drawable", "maui_splash_image.xml")));
				Assert.True(File.Exists(Path.Combine(outputDirectory, "drawable-v31", "maui_splash_image.xml")));
			}
			else
			{
				Assert.True(File.Exists(Path.Combine(outputDirectory, "MauiSplash.storyboard")));
			}
		}
	}

	[Theory]
	[InlineData("ios")]
	[InlineData("maccatalyst")]
	public void BuildsAppleIconComposerMauiIconIncrementally(string platform)
	{
		SetTestIdentifier(platform);

		if (!TestEnvironment.IsMacOS || !SupportsAppleIconComposer(platform))
			return;

		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");
		var framework = $"{DotNetCurrent}-{platform}";
		const string config = "Debug";

		Assert.True(DotnetInternal.New("maui", projectDir, DotNetCurrent, output: _output),
			"Unable to create template maui. Check test output for errors.");

		var originalProject = File.ReadAllText(projectFile);

		// Establish the unchanged template baseline before switching to a native icon.
		Assert.True(DotnetInternal.Build(projectFile, config, framework: framework, properties: BuildProps, output: _output),
			$"The ordinary MauiIcon baseline failed for {framework}.");
		AssertAppleAssets(projectDir, framework, config, expectedIconName: "appicon");

		var bundleDir = Path.Combine(projectDir, "Native Icon Resources", "Distinctive.icon");
		var assetsDir = Path.Combine(bundleDir, "Assets");
		var frontAsset = Path.Combine(assetsDir, "front.png");
		Directory.CreateDirectory(assetsDir);
		File.Copy(
			Path.Combine(TestEnvironment.GetMauiDirectory(), "src", "Templates", "src", "templates", "maui-multiproject", "MauiApp.1.Mac", "Assets.xcassets", "AppIcon.appiconset", "Icon1024.png"),
			Path.Combine(assetsDir, "back.png"));
		File.Copy(
			Path.Combine(TestEnvironment.GetMauiDirectory(), "src", "Templates", "src", "templates", "maui-multiproject", "MauiApp.1.Mac", "Assets.xcassets", "AppIcon.appiconset", "Icon512.png"),
			frontAsset);
		WriteIconJson(bundleDir, "back.png", "front.png");

		FileUtilities.ReplaceInFile(projectFile,
			"</Project>",
			"""
			<ItemGroup>
				<MauiIcon Remove="Resources\AppIcon\appicon.svg" />
				<MauiIcon Include="Native Icon Resources\Distinctive.icon" />
			</ItemGroup>
			</Project>
			""");
		var nativeProject = File.ReadAllText(projectFile);

		Assert.True(DotnetInternal.Build(projectFile, config, framework: framework, properties: BuildProps, output: _output),
			$"The native MauiIcon build failed for {framework}.");
		AssertAppleAssets(projectDir, framework, config, expectedIconName: "Distinctive", requireComposerRenditions: true);
		var nativeAssetsHash = GetAppleAssetsHash(projectDir, framework, config);
		Assert.DoesNotContain(
			Directory.GetFiles(Path.Combine(projectDir, "obj", config, framework), "*Distinctive*", SearchOption.AllDirectories),
			path => path.Contains($"{Path.DirectorySeparatorChar}resizetizer{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));

		// No-op incremental build.
		Assert.True(DotnetInternal.Build(projectFile, config, framework: framework, properties: BuildProps, output: _output),
			$"The native MauiIcon no-op build failed for {framework}.");
		Assert.Equal(nativeAssetsHash, GetAppleAssetsHash(projectDir, framework, config));

		// Content update, followed by a deletion/rename that changes the recursively collected item list.
		var originalFrontWriteTime = File.GetLastWriteTimeUtc(frontAsset);
		File.Copy(
			Path.Combine(TestEnvironment.GetMauiDirectory(), "src", "Templates", "src", "templates", "maui-multiproject", "MauiApp.1.Mac", "Assets.xcassets", "AppIcon.appiconset", "Icon256.png"),
			frontAsset,
			overwrite: true);
		File.SetLastWriteTimeUtc(frontAsset, originalFrontWriteTime.AddMinutes(-1));
		Assert.True(DotnetInternal.Build(projectFile, config, framework: framework, properties: BuildProps, output: _output),
			$"The native MauiIcon content-update build failed for {framework}.");
		Assert.NotEqual(nativeAssetsHash, GetAppleAssetsHash(projectDir, framework, config));

		File.Delete(Path.Combine(assetsDir, "back.png"));
		File.Move(Path.Combine(assetsDir, "front.png"), Path.Combine(assetsDir, "renamed.png"));
		WriteIconJson(bundleDir, "renamed.png");
		Assert.True(DotnetInternal.Build(projectFile, config, framework: framework, properties: BuildProps, output: _output),
			$"The native MauiIcon delete/rename build failed for {framework}.");
		AssertAppleAssets(projectDir, framework, config, expectedIconName: "Distinctive", requireComposerRenditions: true);

		// Switching back without Clean must invalidate native ACTool caches, restore the
		// existing Resizetizer path, and restore the legacy manifest selection.
		File.WriteAllText(projectFile, originalProject);
		Assert.True(DotnetInternal.Build(projectFile, config, framework: framework, properties: BuildProps, output: _output),
			$"Switching back to the ordinary MauiIcon failed for {framework}.");
		AssertAppleAssets(projectDir, framework, config, expectedIconName: "appicon", unexpectedIconName: "Distinctive");

		File.WriteAllText(projectFile, nativeProject);
		Assert.True(DotnetInternal.Build(projectFile, config, target: "Clean", framework: framework, properties: BuildProps, output: _output),
			$"Clean failed for {framework}.");
		Assert.True(DotnetInternal.Build(projectFile, config, framework: framework, properties: BuildProps, output: _output),
			$"The native MauiIcon clean rebuild failed for {framework}.");
		AssertAppleAssets(projectDir, framework, config, expectedIconName: "Distinctive", requireComposerRenditions: true);
	}

	[Theory]
	// windows unpackaged/exe
	[InlineData("maui", "classlib", true)] // base TFM
	[InlineData("maui", "mauilib", true)] // platform TFMs
	[InlineData("maui-blazor", "classlib", true)] // base TFM
	[InlineData("maui-blazor", "mauilib", true)] // platform TFMs
												 // windows packaged/msix
	[InlineData("maui", "classlib", false)] // base TFM
	[InlineData("maui", "mauilib", false)] // platform TFMs
	[InlineData("maui-blazor", "classlib", false)] // base TFM
	[InlineData("maui-blazor", "mauilib", false)] // platform TFMs
	public void CollectsAssets(string id, string libid, bool unpackaged)
	{
		SetTestIdentifier(id, libid, unpackaged);
		// TODO: fix the tests as they have been disabled too long!
		if (!TestEnvironment.IsWindows)
			if (true)
				return; // Skip: "Running Windows templates is only supported on Windows."

		// new app
		var appDir = Path.Combine(TestDirectory, "theapp");
		var appFile = Path.Combine(appDir, $"{Path.GetFileName(appDir)}.csproj");
		Assert.True(DotnetInternal.New(id, appDir, DotNetCurrent, output: _output),
			$"Unable to create template {id}. Check test output for errors.");

		// new lib
		var libDir = Path.Combine(TestDirectory, "thelib");
		var libFile = Path.Combine(libDir, $"{Path.GetFileName(libDir)}.csproj");
		CreateLibrary(libid, libDir, libFile);

		// add a project reference
		FileUtilities.ReplaceInFile(appFile,
			"</Project>",
			"""
			<ItemGroup>
				<ProjectReference Include="..\thelib\thelib.csproj" />
			</ItemGroup>
			</Project>
			""");

		SetWindowsPackageType(appFile, unpackaged);

		// add the svg file
		File.WriteAllText(Path.Combine(libDir, "the_image.svg"), BlankSvgContents);

		// add the <MauiImage>
		FileUtilities.ReplaceInFile(libFile,
			"</Project>",
			"""
			<PropertyGroup>
				<UseMaui>true</UseMaui>
				<SingleProject>true</SingleProject>
			</PropertyGroup>
			<ItemGroup>
				<MauiImage Include="the_image.svg" />
			</ItemGroup>
			</Project>
			""");

		// build and assert Android
		var androidFramework = $"{DotNetCurrent}-android";
		Assert.True(DotnetInternal.Build(appFile, "Debug", framework: androidFramework, properties: BuildProps, output: _output),
			$"Project {Path.GetFileName(appFile)} failed to build for Android. Check test output/attachments for errors.");
		Assert.True(File.Exists(Path.Combine(appDir, "obj", "Debug", androidFramework, "resizetizer", "r", "drawable-mdpi", "the_image.webp")),
			"Android was missing the image file.");

		// build and assert iOS
		var iosFramework = $"{DotNetCurrent}-ios";
		var iosRuntimeIdentifier = TestEnvironment.IOSSimulatorRuntimeIdentifier;
		Assert.True(DotnetInternal.Build(appFile, "Debug", framework: iosFramework, properties: BuildProps, runtimeIdentifier: iosRuntimeIdentifier, output: _output),
			$"Project {Path.GetFileName(appFile)} failed to build for iOS. Check test output/attachments for errors.");
		Assert.True(File.Exists(Path.Combine(appDir, "obj", "Debug", iosFramework, iosRuntimeIdentifier, "resizetizer", "r", "the_image.png")),
			"iOS was missing the image file.");

		// build and assert Mac Catalyst
		var macCatalystFramework = $"{DotNetCurrent}-maccatalyst";
		var macCatalystRuntimeIdentifier = TestEnvironment.IsArm64 ? "maccatalyst-arm64" : "maccatalyst-x64";
		Assert.True(DotnetInternal.Build(appFile, "Debug", framework: macCatalystFramework, properties: BuildProps, runtimeIdentifier: macCatalystRuntimeIdentifier, output: _output),
			$"Project {Path.GetFileName(appFile)} failed to build for Mac Catalyst. Check test output/attachments for errors.");
		Assert.True(File.Exists(Path.Combine(appDir, "obj", "Debug", macCatalystFramework, macCatalystRuntimeIdentifier, "resizetizer", "r", "the_image.png")),
			"Mac Catalyst was missing the image file.");

		if (TestEnvironment.IsWindows)
		{
			var windowsFramework = $"{DotNetCurrent}-windows10.0.19041.0";
			Assert.True(DotnetInternal.Build(appFile, "Debug", framework: windowsFramework, properties: GetWindowsBuildProps(), output: _output),
				$"Project {Path.GetFileName(appFile)} failed to build for Windows. Check test output/attachments for errors.");
			Assert.True(File.Exists(Path.Combine(appDir, "obj", "x64", "Debug", windowsFramework, "resizetizer", "r", "the_image.scale-100.png")),
				"Windows was missing the image file.");
		}
	}

	// Regression test for https://github.com/dotnet/maui/issues/23268: custom font assets were not
	// copied into the Android assets folder on the *first* (clean) Release build — they only showed
	// up after a second build. The fix makes _CollectMauiFontItems always run and map font paths
	// predictively from @(MauiFont) instead of relying on a filesystem glob that was empty during
	// first-build output inference. Release is required: the bug only reproduced in Release.
	[Theory]
	[InlineData("Release")]
	public void FontsAreCopiedToAndroidAssetsOnFirstBuild(string config)
	{
		SetTestIdentifier(config);

		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		// The default maui template registers <MauiFont Include="Resources\Fonts\*" />, which includes
		// OpenSans-Regular.ttf, so building it exercises the font pipeline without extra assets.
		Assert.True(DotnetInternal.New("maui", projectDir, DotNetCurrent, output: _output),
			"Unable to create template maui. Check test output for errors.");

		var framework = $"{DotNetCurrent}-android";
		var androidObjDir = Path.Combine(projectDir, "obj", config, framework);
		const string fontFileName = "OpenSans-Regular.ttf";

		// First (clean) build for Android only.
		var firstBinlog = Path.Combine(projectDir, "first.binlog");
		Assert.True(DotnetInternal.Build(projectFile, config, framework: framework, properties: BuildProps, binlogPath: firstBinlog, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build (first build). Check test output/attachments for errors.");

		Assert.True(FontExistsInAndroidAssets(androidObjDir, fontFileName),
			$"Font '{fontFileName}' was not copied into the Android assets folder under '{androidObjDir}' on the first build (regression #23268).");

		// Second (incremental) build.
		var secondBinlog = Path.Combine(projectDir, "second.binlog");
		Assert.True(DotnetInternal.Build(projectFile, config, framework: framework, properties: BuildProps, binlogPath: secondBinlog, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build (incremental build). Check test output/attachments for errors.");

		// ProcessMauiFonts is incremental and should be skipped (up-to-date) on the second build,
		// while the always-run _CollectMauiFontItems must still execute and re-register the items.
		Assert.True(WasTargetSkipped(secondBinlog, "ProcessMauiFonts"),
			"ProcessMauiFonts should have been skipped (up-to-date) on the incremental build.");
		Assert.True(WasTargetExecuted(secondBinlog, "_CollectMauiFontItems"),
			"_CollectMauiFontItems should run on every build, even when ProcessMauiFonts is skipped.");
		Assert.True(FontExistsInAndroidAssets(androidObjDir, fontFileName),
			$"Font '{fontFileName}' is missing from the Android assets folder after an incremental build.");
	}

	// Regression test for https://github.com/dotnet/maui/issues/33092 (consolidated from #35962):
	// after a successful build, deleting the generated font/splash intermediate outputs must
	// re-trigger ProcessMauiFonts / ProcessMauiSplashScreens on the next build. This is guaranteed by
	// tracking the generated files in mauifont.outputs / mauisplash.outputs manifests that feed the
	// targets' Outputs (see _ReadMauiFontOutputs / _ReadMauiSplashOutputs), replacing the old stamp
	// files whose timestamps could stay newer than the deleted outputs. It first deletes only the
	// Apple MauiInfo.plist to verify that its separate manifest entry re-triggers font processing.
	// A final no-op build asserts both targets are skipped when nothing changed.
	[Fact]
	public void BuildRegeneratesFontsAndSplashWhenIntermediateOutputsAreMissing()
	{
		SetTestIdentifier("MissingResizetizerOutputs");

		// Builds every TFM of the default maui template (Android + iOS + MacCatalyst), which only
		// fully builds on macOS, so this is gated accordingly. The Android first-build path is
		// additionally covered on Windows by FontsAreCopiedToAndroidAssetsOnFirstBuild.
		if (!TestEnvironment.IsMacOS)
			return; // Skip: building the Apple TFMs (iOS/MacCatalyst) is only supported on macOS.

		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");
		const string config = "Debug";

		Assert.True(DotnetInternal.New("maui", projectDir, DotNetCurrent, output: _output),
			$"Unable to create template maui. Check test output for errors.");

		Assert.True(DotnetInternal.Build(projectFile, config, properties: BuildProps, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");

		var intermediateOutputRoots = GetResizetizerOutputRoots(projectDir, config);
		AssertBuiltTargetPlatforms(intermediateOutputRoots);
		AssertIntermediateOutputsExist(intermediateOutputRoots);

		var appleOutputRoots = intermediateOutputRoots
			.Where(IsAppleTargetFramework)
			.ToArray();
		Assert.NotEmpty(appleOutputRoots);

		foreach (var appleOutputRoot in appleOutputRoots)
		{
			var plistPath = Path.Combine(appleOutputRoot, "resizetizer", "f", "MauiInfo.plist");
			Assert.True(File.Exists(plistPath), $"Missing generated font plist '{plistPath}'.");
			File.Delete(plistPath);
		}

		var plistRecoveryBinlogPath = Path.Combine(projectDir, "plist-recovery.binlog");
		Assert.True(DotnetInternal.Build(projectFile, config, properties: BuildProps, binlogPath: plistRecoveryBinlogPath, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to rebuild missing font plists. Check test output/attachments for errors.");

		AssertTargetExecuted(plistRecoveryBinlogPath, "ProcessMauiFonts", appleOutputRoots.Length);

		foreach (var appleOutputRoot in appleOutputRoots)
		{
			var plistPath = Path.Combine(appleOutputRoot, "resizetizer", "f", "MauiInfo.plist");
			Assert.True(File.Exists(plistPath), $"Missing regenerated font plist '{plistPath}'.");
		}

		foreach (var intermediateOutputRoot in intermediateOutputRoots)
		{
			DeleteDirectory(Path.Combine(intermediateOutputRoot, "resizetizer", "f"));
			DeleteDirectory(Path.Combine(intermediateOutputRoot, "resizetizer", "sp"));
		}

		Assert.True(DotnetInternal.Build(projectFile, config, properties: BuildProps, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to rebuild. Check test output/attachments for errors.");

		AssertIntermediateOutputsExist(intermediateOutputRoots);

		var noOpBinlogPath = Path.Combine(projectDir, "no-op.binlog");
		Assert.True(DotnetInternal.Build(projectFile, config, properties: BuildProps, binlogPath: noOpBinlogPath, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to no-op rebuild. Check test output/attachments for errors.");

		AssertTargetSkipped(noOpBinlogPath, "ProcessMauiFonts", intermediateOutputRoots.Count);
		AssertTargetSkipped(noOpBinlogPath, "ProcessMauiSplashScreens", intermediateOutputRoots.Count);
		AssertIntermediateOutputsExist(intermediateOutputRoots);
	}

	static bool FontExistsInAndroidAssets(string androidObjDir, string fontFileName)
	{
		// A registered AndroidAsset is staged by .NET for Android into $(IntermediateOutputPath)assets/,
		// i.e. obj/{config}/{tfm}/assets/ — a deterministic path (no RID segment for a default build).
		// The intermediate resizetizer copy under resizetizer/f/ is NOT proof of registration; only the
		// staged copy under assets/ is. Confirmed empirically with a Release net*-android build.
		return File.Exists(Path.Combine(androidObjDir, "assets", fontFileName));
	}

	static bool WasTargetSkipped(string binlogPath, string targetName)
	{
		var (started, upToDateSkips) = GetTargetStatus(binlogPath, targetName);
		// Each project instance that reaches the target emits exactly one TargetStarted, followed by
		// either an OutputsUpToDate skip (up-to-date) or real task execution (no OutputsUpToDate skip).
		// PreviouslyBuiltSuccessfully skips from extra request edges add no TargetStarted, so the
		// target is "skipped" only when it ran at least once and *every* started instance was
		// up-to-date. Requiring started == upToDateSkips (rather than upToDateSkips > 0) avoids a false
		// positive if some instance actually executed while another was up-to-date.
		return started > 0 && started == upToDateSkips;
	}

	static bool WasTargetExecuted(string binlogPath, string targetName)
	{
		var (started, upToDateSkips) = GetTargetStatus(binlogPath, targetName);
		// Executions = started instances that did NOT end in an OutputsUpToDate skip. An always-run
		// target (no Inputs/Outputs) requested via several edges still only adds
		// PreviouslyBuiltSuccessfully skips (no OutputsUpToDate), so it correctly counts as executed.
		return started - upToDateSkips > 0;
	}

	// Returns the number of TargetStarted events and the number of *up-to-date* skips
	// (TargetSkipReason.OutputsUpToDate) for the target. Counting only OutputsUpToDate — rather than
	// every TargetSkipped — is essential: when a target is requested through multiple edges (its own
	// AfterTargets plus other targets' DependsOnTargets, e.g. ProcessMauiFonts pulled in by
	// _CollectMauiFontItems and _ComputeAndroidResourcePaths), MSBuild emits a single OutputsUpToDate
	// skip plus one PreviouslyBuiltSuccessfully skip per extra edge. A naive "any skip" or
	// "started == skipped" check therefore misclassifies real multi-target builds.
	static (int started, int upToDateSkips) GetTargetStatus(string binlogPath, string targetName)
	{
		int started = 0;
		int upToDateSkips = 0;
		if (File.Exists(binlogPath))
		{
			foreach (var record in new BinLogReader().ReadRecords(binlogPath))
			{
				switch (record.Args)
				{
					case TargetStartedEventArgs s when string.Equals(s.TargetName, targetName, StringComparison.Ordinal):
						started++;
						break;
					case TargetSkippedEventArgs sk when string.Equals(sk.TargetName, targetName, StringComparison.Ordinal)
						&& sk.SkipReason == TargetSkipReason.OutputsUpToDate:
						upToDateSkips++;
						break;
				}
			}
		}
		return (started, upToDateSkips);
	}

	static IReadOnlyList<string> GetResizetizerOutputRoots(string projectDir, string config)
	{
		var intermediateOutputPath = Path.Combine(projectDir, "obj", config);
		var outputRoots = Directory
			.GetFiles(intermediateOutputPath, "mauifont.outputs", SearchOption.AllDirectories)
			.Select(Path.GetDirectoryName)
			.Where(root => root is not null && File.Exists(Path.Combine(root, "mauisplash.outputs")))
			.Cast<string>()
			.OrderBy(root => root, StringComparer.OrdinalIgnoreCase)
			.ToArray();

		Assert.NotEmpty(outputRoots);
		return outputRoots;
	}

	static void AssertBuiltTargetPlatforms(IReadOnlyList<string> intermediateOutputRoots)
	{
		// This is only reached from BuildRegeneratesFontsAndSplashWhenIntermediateOutputsAreMissing,
		// which is gated to macOS (it builds the Apple TFMs), so only the Apple + Android roots are
		// asserted here. Windows is covered separately by FontsAreCopiedToAndroidAssetsOnFirstBuild's
		// sibling Windows lanes and CollectsAssets, and is never built by this macOS-only test.
		Assert.Contains(intermediateOutputRoots, root => ContainsTargetFramework(root, $"{DotNetCurrent}-android"));
		Assert.Contains(intermediateOutputRoots, root => ContainsTargetFramework(root, $"{DotNetCurrent}-ios"));
		Assert.Contains(intermediateOutputRoots, root => ContainsTargetFramework(root, $"{DotNetCurrent}-maccatalyst"));
	}

	static bool ContainsTargetFramework(string path, string targetFramework) =>
		path.Contains(targetFramework, StringComparison.OrdinalIgnoreCase);

	static bool IsAppleTargetFramework(string path) =>
		ContainsTargetFramework(path, $"{DotNetCurrent}-ios") ||
		ContainsTargetFramework(path, $"{DotNetCurrent}-maccatalyst");

	static void AssertIntermediateOutputsExist(IReadOnlyList<string> intermediateOutputRoots)
	{
		foreach (var intermediateOutputRoot in intermediateOutputRoots)
		{
			var fontsDir = Path.Combine(intermediateOutputRoot, "resizetizer", "f");
			Assert.True(File.Exists(Path.Combine(fontsDir, "OpenSans-Regular.ttf")),
				$"Missing OpenSans-Regular.ttf in {fontsDir}.");
			Assert.True(File.Exists(Path.Combine(fontsDir, "OpenSans-Semibold.ttf")),
				$"Missing OpenSans-Semibold.ttf in {fontsDir}.");

			if (!ContainsTargetFramework(intermediateOutputRoot, $"{DotNetCurrent}-maccatalyst"))
			{
				var splashDir = Path.Combine(intermediateOutputRoot, "resizetizer", "sp");
				// Assert a deterministic generated splash marker per platform instead of scanning the
				// whole directory (confirmed with Release builds):
				//  - Android: resizetizer/sp/drawable/maui_splash_image.xml
				//  - iOS:     resizetizer/sp/MauiSplash.storyboard
				var splashMarker = ContainsTargetFramework(intermediateOutputRoot, $"{DotNetCurrent}-android")
					? Path.Combine(splashDir, "drawable", "maui_splash_image.xml")
					: Path.Combine(splashDir, "MauiSplash.storyboard");
				Assert.True(File.Exists(splashMarker),
					$"Missing generated splash marker '{splashMarker}'.");
			}
		}
	}

	static void DeleteDirectory(string path)
	{
		if (Directory.Exists(path))
			Directory.Delete(path, recursive: true);
	}

	static void AssertTargetSkipped(string binlogPath, string targetName, int minimumSkipCount)
	{
		Assert.True(File.Exists(binlogPath), $"Binlog not found: {binlogPath}");

		// Count only up-to-date (OutputsUpToDate) skips — one per platform/project instance on a no-op
		// build — via TargetSkippedEventArgs.SkipReason, instead of matching localized log text or
		// counting the PreviouslyBuiltSuccessfully skips emitted for extra request edges.
		var (_, upToDateSkips) = GetTargetStatus(binlogPath, targetName);

		Assert.True(upToDateSkips >= minimumSkipCount,
			$"Expected target '{targetName}' to be skipped as up-to-date at least {minimumSkipCount} times, but found {upToDateSkips}. See binlog: {binlogPath}");
	}

	static void AssertTargetExecuted(string binlogPath, string targetName, int minimumExecutionCount)
	{
		Assert.True(File.Exists(binlogPath), $"Binlog not found: {binlogPath}");

		var (started, upToDateSkips) = GetTargetStatus(binlogPath, targetName);
		var executions = started - upToDateSkips;

		Assert.True(executions >= minimumExecutionCount,
			$"Expected target '{targetName}' to execute at least {minimumExecutionCount} times, but found {executions}. See binlog: {binlogPath}");
	}

	[Fact]
	public void ChangingExternalBackendPlatformTypeInvalidatesImages()
	{
		SetTestIdentifier("external-backend-platform-invalidation");
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, "ExternalBackend.csproj");
		var imageFile = Path.Combine(projectDir, "image.svg");

		File.WriteAllText(imageFile, BlankSvgContents);
		File.WriteAllText(projectFile,
			$$"""
			<Project Sdk="Microsoft.NET.Sdk">
			  <PropertyGroup>
			    <TargetFramework>{{DotNetCurrent}}</TargetFramework>
			    <ResizetizerPlatformType>generic</ResizetizerPlatformType>
			  </PropertyGroup>
			  <ItemGroup>
			    <PackageReference Include="Microsoft.Maui.Resizetizer" Version="{{MauiPackageVersion}}" />
			    <MauiImage Include="image.svg" />
			  </ItemGroup>
			</Project>
			""");

		Assert.True(DotnetInternal.Build(projectFile, "Debug", target: "ResizetizeImages", properties: BuildProps, output: _output),
			"External backend project failed to process generic images. Check test output for errors.");

		var intermediateDir = Path.Combine(projectDir, "obj", "Debug", DotNetCurrent);
		var outputsFile = Path.Combine(intermediateDir, "mauiimage.outputs");
		var stampFile = Path.Combine(intermediateDir, "mauiimage.stamp");
		Assert.True(File.Exists(outputsFile), $"Resizetizer output list does not exist: {outputsFile}");
		Assert.True(File.Exists(stampFile), $"Resizetizer stamp does not exist: {stampFile}");

		var genericImages = File.ReadAllLines(outputsFile);
		Assert.Equal(2, genericImages.Length);
		Assert.Contains(genericImages, path => path.EndsWith("image.png", StringComparison.OrdinalIgnoreCase));
		Assert.Contains(genericImages, path => path.EndsWith("image@2x.png", StringComparison.OrdinalIgnoreCase));

		File.WriteAllText(
			projectFile,
			File.ReadAllText(projectFile).Replace(
				"<ResizetizerPlatformType>generic</ResizetizerPlatformType>",
				"<ResizetizerPlatformType>android</ResizetizerPlatformType>",
				StringComparison.Ordinal));
		File.SetLastWriteTimeUtc(stampFile, DateTime.UtcNow.AddHours(1));
		var invalidationSentinel = File.GetLastWriteTimeUtc(stampFile);

		Assert.True(DotnetInternal.Build(projectFile, "Debug", target: "ResizetizeImages", properties: BuildProps, output: _output),
			"External backend project failed after changing its platform type to android.");
		Assert.True(File.GetLastWriteTimeUtc(stampFile) < invalidationSentinel,
			"ResizetizeImages should rerun when only ResizetizerPlatformType changes.");

		var androidImages = File.ReadAllLines(outputsFile);
		Assert.Equal(5, androidImages.Length);
		Assert.All(androidImages, path =>
		{
			Assert.StartsWith("drawable-", Path.GetFileName(Path.GetDirectoryName(path)), StringComparison.OrdinalIgnoreCase);
			Assert.True(File.Exists(path), $"Processed Android image does not exist: {path}");
		});
		Assert.All(genericImages, path => Assert.False(File.Exists(path), $"Stale generic image still exists: {path}"));

		File.SetLastWriteTimeUtc(stampFile, DateTime.UtcNow.AddMinutes(1));
		var noOpSentinel = File.GetLastWriteTimeUtc(stampFile);
		Assert.True(DotnetInternal.Build(projectFile, "Debug", target: "ResizetizeImages", properties: BuildProps, output: _output),
			"External backend project failed on an unchanged rebuild.");
		Assert.Equal(noOpSentinel, File.GetLastWriteTimeUtc(stampFile));
	}

	[Fact]
	public void CustomBackendProcessesImagesWithoutBuiltInOutputInjection()
	{
		SetTestIdentifier("custom-backend");
		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, "CustomBackend.csproj");
		var imageFile = Path.Combine(projectDir, "image.svg");

		File.WriteAllText(imageFile, BlankSvgContents);
		File.WriteAllText(projectFile,
			$$"""
			<Project Sdk="Microsoft.NET.Sdk">
			  <PropertyGroup>
			    <TargetFramework>{{DotNetCurrent}}</TargetFramework>
			    <ResizetizerPlatformType>custom-backend</ResizetizerPlatformType>
			    <ResizetizerAfterImageProcessingTargets>VerifyCustomBackendImages</ResizetizerAfterImageProcessingTargets>
			  </PropertyGroup>
			  <ItemGroup>
			    <PackageReference Include="Microsoft.Maui.Resizetizer" Version="{{MauiPackageVersion}}" />
			    <MauiImage Include="image.svg" />
			  </ItemGroup>
			  <Target Name="VerifyCustomBackendImages">
			    <Error Condition="'@(MauiImage)' != '' And '@(MauiProcessedImage)' == ''" Text="Custom backends must receive processed images." />
			    <Error Condition="'@(ContentWithTargetPath)' != ''" Text="Custom backends must not receive built-in output injection." />
			    <WriteLinesToFile File="$(_MauiIntermediateImages)custom-backend.items" Lines="@(MauiProcessedImage)" Overwrite="true" />
			  </Target>
			  <Target Name="VerifyCustomBackendResources" DependsOnTargets="ResizetizeImages" />
			</Project>
			""");

		Assert.True(DotnetInternal.Build(projectFile, "Debug", target: "VerifyCustomBackendResources", properties: BuildProps, output: _output),
			$"Custom backend project failed to process images. Check test output for errors.");

		var outputsFile = Path.Combine(projectDir, "obj", "Debug", DotNetCurrent, "resizetizer", "r", "custom-backend.items");
		Assert.True(File.Exists(outputsFile), $"Custom backend output list was not created: {outputsFile}");
		var processedImages = File.ReadAllLines(outputsFile);
		Assert.Equal(2, processedImages.Length);
		Assert.All(processedImages, path => Assert.True(File.Exists(path), $"Processed image does not exist: {path}"));

		// A genuine no-op rebuild must skip ResizetizeImages and restore only the
		// persisted Resizetizer output list, not backend-written files from the folder.
		var resizetizerStampFile = Path.Combine(projectDir, "obj", "Debug", DotNetCurrent, "mauiimage.stamp");
		Assert.True(File.Exists(resizetizerStampFile), $"Resizetizer stamp does not exist: {resizetizerStampFile}");
		var originalStampWriteTime = File.GetLastWriteTimeUtc(resizetizerStampFile);
		File.SetLastWriteTimeUtc(resizetizerStampFile, DateTime.UtcNow.AddMinutes(1));
		var noOpStampWriteTime = File.GetLastWriteTimeUtc(resizetizerStampFile);
		File.Delete(outputsFile);
		Assert.True(DotnetInternal.Build(projectFile, "Debug", target: "VerifyCustomBackendResources", properties: BuildProps, output: _output),
			"Custom backend project failed on incremental rebuild. Check test output for errors.");
		Assert.Equal(noOpStampWriteTime, File.GetLastWriteTimeUtc(resizetizerStampFile));
		File.SetLastWriteTimeUtc(resizetizerStampFile, originalStampWriteTime);

		var processedImagesIncremental = File.ReadAllLines(outputsFile);
		Assert.Equal(2, processedImagesIncremental.Length);
		Assert.DoesNotContain(processedImagesIncremental, path => path.EndsWith(".items", StringComparison.OrdinalIgnoreCase));

		// A partial cache restore can lose only the persisted output list while leaving
		// the stamp and generated images. The missing list must invalidate the target,
		// rerun image processing, and restore the processed-image contract.
		var resizetizerOutputsFile = Path.Combine(projectDir, "obj", "Debug", DotNetCurrent, "mauiimage.outputs");
		Assert.True(File.Exists(resizetizerOutputsFile), $"Resizetizer output list does not exist: {resizetizerOutputsFile}");
		File.SetLastWriteTimeUtc(resizetizerStampFile, DateTime.UtcNow.AddHours(1));
		var invalidationSentinel = File.GetLastWriteTimeUtc(resizetizerStampFile);
		File.Delete(resizetizerOutputsFile);
		File.Delete(outputsFile);

		Assert.True(DotnetInternal.Build(projectFile, "Debug", target: "VerifyCustomBackendResources", properties: BuildProps, output: _output),
			"Custom backend project failed after deleting only the persisted image output list.");
		Assert.True(File.GetLastWriteTimeUtc(resizetizerStampFile) < invalidationSentinel,
			"ResizetizeImages should rerun when the persisted output list is missing.");
		Assert.True(File.Exists(resizetizerOutputsFile), "Resizetizer output list was not restored.");
		Assert.Equal(2, File.ReadAllLines(outputsFile).Length);

		// Removing the final image must not restore the previous output list. The old
		// generated files are deleted and no processed images flow to the backend.
		File.WriteAllText(
			projectFile,
			File.ReadAllText(projectFile).Replace(
				"""    <MauiImage Include="image.svg" />""",
				string.Empty,
				StringComparison.Ordinal));

		Assert.True(DotnetInternal.Build(projectFile, "Debug", target: "VerifyCustomBackendResources", properties: BuildProps, output: _output),
			"Custom backend project failed after removing its final image. Check test output for errors.");

		Assert.Empty(File.ReadAllLines(outputsFile));
		Assert.All(processedImages, path => Assert.False(File.Exists(path), $"Stale processed image still exists: {path}"));
	}

	[Fact]
	public void CustomBackendLateImportCollectsReferencedResourcesWithoutBuiltInOutputInjection()
	{
		SetTestIdentifier("custom-backend-late-import");
		var projectDir = TestDirectory;

		// A referenced library provides the MauiImage/MauiFont/MauiAsset items. These are only
		// surfaced to the app through the ResizetizeCollectItems prerequisite, so the custom
		// backend gets nothing unless the collection/input-output wiring runs.
		var libDir = Path.Combine(projectDir, "ResLib");
		Directory.CreateDirectory(libDir);
		File.WriteAllText(Path.Combine(libDir, "lib_image.svg"), BlankSvgContents);
		File.WriteAllText(Path.Combine(libDir, "lib_font.ttf"), "not-a-real-font");
		File.WriteAllText(Path.Combine(libDir, "lib_asset.txt"), "asset-contents");
		// The app and referenced library intentionally contribute the same font filename.
		// The physical copy output and MauiProcessedFont contract must contain it only once.
		File.WriteAllText(Path.Combine(projectDir, "lib_font.ttf"), "not-a-real-font");
		File.WriteAllText(Path.Combine(libDir, "ResLib.csproj"),
			$$"""
			<Project Sdk="Microsoft.NET.Sdk">
			  <PropertyGroup>
			    <TargetFramework>{{DotNetCurrent}}</TargetFramework>
			  </PropertyGroup>
			  <ItemGroup>
			    <PackageReference Include="Microsoft.Maui.Resizetizer" Version="{{MauiPackageVersion}}" />
			    <MauiImage Include="lib_image.svg" />
			    <MauiFont Include="lib_font.ttf" />
			    <MauiAsset Include="lib_asset.txt" LogicalName="lib_asset.txt" />
			  </ItemGroup>
			</Project>
			""");

		// The backend opts in by setting ResizetizerPlatformType from a targets file that is
		// imported *after* the Resizetizer targets. At that point the evaluation-time
		// dependency properties were already skipped, so processing relies on the
		// execution-time _PrepareExternalMaui* fallback targets to run the prerequisites.
		File.WriteAllText(Path.Combine(projectDir, "custom-backend.targets"),
			"""
			<Project>
			  <PropertyGroup>
			    <ResizetizerPlatformType>custom-backend</ResizetizerPlatformType>
			    <ResizetizerAfterImageProcessingTargets>VerifyCustomBackendImages</ResizetizerAfterImageProcessingTargets>
			    <ResizetizerAfterFontProcessingTargets>VerifyCustomBackendFonts</ResizetizerAfterFontProcessingTargets>
			    <ResizetizerAfterAssetProcessingTargets>VerifyCustomBackendAssets</ResizetizerAfterAssetProcessingTargets>
			  </PropertyGroup>
			  <Target Name="VerifyCustomBackendImages">
			    <Error Condition="'@(MauiProcessedImage)' == ''" Text="Custom backends must receive processed images collected from references." />
			    <Error Condition="'@(ContentWithTargetPath)' != ''" Text="Custom backends must not receive built-in output injection." />
			    <WriteLinesToFile File="$(_MauiIntermediateImages)late-import.images" Lines="@(MauiProcessedImage)" Overwrite="true" />
			  </Target>
			  <Target Name="VerifyCustomBackendFonts">
			    <Error Condition="'$(ExpectNoProcessedFonts)' != 'true' And '@(MauiProcessedFont)' == ''" Text="Custom backends must receive processed fonts collected from references." />
			    <Error Condition="'$(ExpectNoProcessedFonts)' == 'true' And '@(MauiProcessedFont)' != ''" Text="Removed fonts must not remain in the processed font contract." />
			    <Error Condition="'$(ExpectFontPlist)' == 'true' And '@(PartialAppManifest)' == ''" Text="iOS font processing must expose the generated partial app manifest." />
			    <WriteLinesToFile File="$(_MauiIntermediateImages)late-import.fonts" Lines="@(MauiProcessedFont)" Overwrite="true" />
			  </Target>
			  <Target Name="VerifyCustomBackendAssets">
			    <Error Condition="'@(MauiProcessedAsset)' == ''" Text="Custom backends must receive processed assets collected from references." />
			    <WriteLinesToFile File="$(_MauiIntermediateImages)late-import.assets" Lines="@(MauiProcessedAsset)" Overwrite="true" />
			  </Target>
			  <Target Name="VerifyCustomBackendResources" DependsOnTargets="ResizetizeImages;ProcessMauiFonts;ProcessMauiAssets" />
			</Project>
			""");

		// Use explicit SDK imports so the backend targets can be imported *after* the
		// Resizetizer targets (a plain trailing <Import> still evaluates before the SDK's
		// implicit package imports, which would opt in at evaluation time instead).
		var projectFile = Path.Combine(projectDir, "CustomBackend.csproj");
		File.WriteAllText(projectFile,
			$$"""
			<Project>
			  <Import Project="Sdk.props" Sdk="Microsoft.NET.Sdk" />
			  <PropertyGroup>
			    <TargetFramework>{{DotNetCurrent}}</TargetFramework>
			    <EnableDefaultItems>false</EnableDefaultItems>
			  </PropertyGroup>
			  <ItemGroup>
			    <PackageReference Include="Microsoft.Maui.Resizetizer" Version="{{MauiPackageVersion}}" />
			    <ProjectReference Include="ResLib\ResLib.csproj" />
			    <MauiFont Include="lib_font.ttf" />
			  </ItemGroup>
			  <Import Project="Sdk.targets" Sdk="Microsoft.NET.Sdk" />
			  <!-- Late import: this runs after the Resizetizer targets from the package. -->
			  <Import Project="custom-backend.targets" />
			</Project>
			""");

		Assert.True(DotnetInternal.Build(projectFile, "Debug", target: "VerifyCustomBackendResources", properties: BuildProps, output: _output),
			$"Custom backend project failed to process late-imported resources. Check test output for errors.");

		var intermediateDir = Path.Combine(projectDir, "obj", "Debug", DotNetCurrent, "resizetizer", "r");

		var imagesFile = Path.Combine(intermediateDir, "late-import.images");
		Assert.True(File.Exists(imagesFile), $"Custom backend image output list was not created: {imagesFile}");
		var processedImages = File.ReadAllLines(imagesFile);
		Assert.NotEmpty(processedImages);
		Assert.All(processedImages, path => Assert.True(File.Exists(path), $"Processed image does not exist: {path}"));

		var fontsFile = Path.Combine(intermediateDir, "late-import.fonts");
		Assert.True(File.Exists(fontsFile),
			"Custom backend font output list was not created; referenced fonts were not collected.");
		var processedFont = Assert.Single(File.ReadAllLines(fontsFile));
		var processedFontPath = Path.IsPathRooted(processedFont)
			? processedFont
			: Path.Combine(projectDir, processedFont);
		Assert.True(File.Exists(processedFontPath), $"Processed font does not exist: {processedFont}");

		var fontOutputsFile = Path.Combine(projectDir, "obj", "Debug", DotNetCurrent, "mauifont.outputs");
		Assert.True(File.Exists(fontOutputsFile), $"Font output manifest does not exist: {fontOutputsFile}");
		File.SetLastWriteTimeUtc(fontOutputsFile, DateTime.UtcNow.AddHours(1));
		var noOpFontOutputsWriteTime = File.GetLastWriteTimeUtc(fontOutputsFile);
		File.Delete(fontsFile);
		// Enter through the always-run collection target as platform packaging does, while
		// still executing the external backend hook after the incremental processing target.
		Assert.True(DotnetInternal.Build(projectFile, "Debug", target: "_CollectMauiFontItems", properties: BuildProps, output: _output),
			"Custom backend project failed on a no-op font rebuild. Check test output for errors.");
		Assert.Equal(noOpFontOutputsWriteTime, File.GetLastWriteTimeUtc(fontOutputsFile));
		Assert.True(File.Exists(fontsFile), "Custom backend font output list was not recreated on the no-op rebuild.");
		Assert.Single(File.ReadAllLines(fontsFile));

		// A partial cache restore can retain the future-dated manifest while losing a copied font.
		// The guard must invalidate the manifest, rerun ProcessMauiFonts, and restore both the
		// physical copy and the processed-font contract exposed to the backend.
		File.Delete(processedFontPath);
		File.Delete(fontsFile);
		Assert.True(DotnetInternal.Build(projectFile, "Debug", target: "VerifyCustomBackendResources", properties: BuildProps, output: _output),
			"Custom backend project failed after deleting only a copied processed font.");
		Assert.True(File.GetLastWriteTimeUtc(fontOutputsFile) < noOpFontOutputsWriteTime,
			"ProcessMauiFonts should rerun when an expected copied font is missing.");
		Assert.True(File.Exists(processedFontPath), $"Missing processed font was not restored: {processedFontPath}");
		Assert.Equal(processedFont, Assert.Single(File.ReadAllLines(fontsFile)));

		// iOS font processing also records MauiInfo.plist in the output manifest.
		// A partial cache restore that loses only this side artifact must invalidate the
		// retained manifest and restore both the file and PartialAppManifest contract.
		var iosFontBuildProps = BuildProps;
		iosFontBuildProps.Add("_ResizetizerIsiOSApp=true");
		iosFontBuildProps.Add("ExpectFontPlist=true");
		File.Delete(fontOutputsFile);
		Assert.True(DotnetInternal.Build(projectFile, "Debug", target: "VerifyCustomBackendResources", properties: iosFontBuildProps, output: _output),
			"Custom backend project failed to bootstrap simulated iOS font registration.");
		var fontPlistFile = Path.Combine(Path.GetDirectoryName(processedFontPath)!, "MauiInfo.plist");
		Assert.True(File.Exists(fontPlistFile), $"iOS font partial manifest was not created: {fontPlistFile}");

		File.SetLastWriteTimeUtc(fontOutputsFile, DateTime.UtcNow.AddHours(1));
		var plistRecoverySentinel = File.GetLastWriteTimeUtc(fontOutputsFile);
		File.Delete(fontPlistFile);
		Assert.True(DotnetInternal.Build(projectFile, "Debug", target: "VerifyCustomBackendResources", properties: iosFontBuildProps, output: _output),
			"Custom backend project failed after deleting only the iOS font partial manifest.");
		Assert.True(File.GetLastWriteTimeUtc(fontOutputsFile) < plistRecoverySentinel,
			"ProcessMauiFonts should rerun when the iOS font partial manifest is missing.");
		Assert.True(File.Exists(fontPlistFile), $"Missing iOS font partial manifest was not restored: {fontPlistFile}");

		File.WriteAllText(
			projectFile,
			File.ReadAllText(projectFile).Replace(
				"""    <MauiFont Include="lib_font.ttf" />""",
				string.Empty,
				StringComparison.Ordinal));
		var libProjectFile = Path.Combine(libDir, "ResLib.csproj");
		File.WriteAllText(
			libProjectFile,
			File.ReadAllText(libProjectFile).Replace(
				"""    <MauiFont Include="lib_font.ttf" />""",
				string.Empty,
				StringComparison.Ordinal));

		var noFontBuildProps = BuildProps;
		noFontBuildProps.Add("ExpectNoProcessedFonts=true");
		Assert.True(DotnetInternal.Build(projectFile, "Debug", target: "VerifyCustomBackendResources", properties: noFontBuildProps, output: _output),
			"Custom backend project failed after removing its final font. Check test output for errors.");
		Assert.Empty(File.ReadAllLines(fontsFile));

		Assert.True(File.Exists(Path.Combine(intermediateDir, "late-import.assets")),
			"Custom backend asset output list was not created; referenced assets were not collected.");
	}

	[Fact]
	public void CustomBackendEarlyOptInCollectsReferencedAssets()
	{
		SetTestIdentifier("custom-backend-early-optin");
		var projectDir = TestDirectory;

		// A referenced library provides MauiAsset items.  The items are surfaced to the app
		// project only when ResizetizeCollectItems runs before ProcessMauiAssets.  For early
		// opt-in backends (ResizetizerPlatformType set at evaluation time) the execution-time
		// _PrepareExternalMauiAssets fallback is skipped because _ResizetizerIsCompatibleApp
		// is already True; instead ProcessMauiAssetsDependsOnTargets must include
		// ResizetizeCollectItems so that ProcessMauiAssets picks up the referenced items.
		var libDir = Path.Combine(projectDir, "ResLib");
		Directory.CreateDirectory(libDir);
		File.WriteAllText(Path.Combine(libDir, "lib_asset.txt"), "asset-contents");
		File.WriteAllText(Path.Combine(libDir, "ResLib.csproj"),
			$$"""
			<Project Sdk="Microsoft.NET.Sdk">
			  <PropertyGroup>
			    <TargetFramework>{{DotNetCurrent}}</TargetFramework>
			  </PropertyGroup>
			  <ItemGroup>
			    <PackageReference Include="Microsoft.Maui.Resizetizer" Version="{{MauiPackageVersion}}" />
			    <MauiAsset Include="lib_asset.txt" LogicalName="lib_asset.txt" />
			  </ItemGroup>
			</Project>
			""");

		// Early opt-in: ResizetizerPlatformType is set directly in the project body so
		// _ResizetizerIsCompatibleApp becomes True at evaluation time.
		var projectFile = Path.Combine(projectDir, "CustomBackend.csproj");
		File.WriteAllText(projectFile,
			$$"""
			<Project Sdk="Microsoft.NET.Sdk">
			  <PropertyGroup>
			    <TargetFramework>{{DotNetCurrent}}</TargetFramework>
			    <EnableDefaultItems>false</EnableDefaultItems>
			    <ResizetizerPlatformType>custom-backend</ResizetizerPlatformType>
			    <ResizetizerAfterAssetProcessingTargets>VerifyCustomBackendAssets</ResizetizerAfterAssetProcessingTargets>
			  </PropertyGroup>
			  <ItemGroup>
			    <PackageReference Include="Microsoft.Maui.Resizetizer" Version="{{MauiPackageVersion}}" />
			    <ProjectReference Include="ResLib\ResLib.csproj" />
			  </ItemGroup>
			  <Target Name="VerifyCustomBackendAssets">
			    <Error Condition="'@(MauiProcessedAsset)' == ''" Text="Early-opt-in backends must receive processed assets collected from project references." />
			    <WriteLinesToFile File="$(_MauiIntermediateImages)early-optin.assets" Lines="@(MauiProcessedAsset)" Overwrite="true" />
			  </Target>
			  <Target Name="VerifyCustomBackendResources" DependsOnTargets="ProcessMauiAssets" />
			</Project>
			""");

		Assert.True(DotnetInternal.Build(projectFile, "Debug", target: "VerifyCustomBackendResources", properties: BuildProps, output: _output),
			"Early opt-in custom backend project failed to collect referenced assets. Check test output for errors.");

		var assetsFile = Path.Combine(projectDir, "obj", "Debug", DotNetCurrent, "resizetizer", "r", "early-optin.assets");
		Assert.True(File.Exists(assetsFile), $"Early opt-in asset output list was not created: {assetsFile}");
		var processedAssets = File.ReadAllLines(assetsFile);
		Assert.NotEmpty(processedAssets);
	}

	void CreateLibrary(string libid, string libDir, string libFile)
	{
		// The SDK's classlib template can lag behind DotNetCurrent (the .NET 12 preview SDK only
		// offers net11.0), so create it with the template default and retarget it.
		var isClassLib = libid == "classlib";
		Assert.True(DotnetInternal.New(libid, libDir, isClassLib ? "" : DotNetCurrent, output: _output),
			$"Unable to create template {libid}. Check test output for errors.");
		if (isClassLib)
		{
			File.WriteAllText(libFile, Regex.Replace(File.ReadAllText(libFile),
				"<TargetFramework>[^<]*</TargetFramework>", $"<TargetFramework>{DotNetCurrent}</TargetFramework>"));
			// <UseMaui> does not add package references, so a plain class library must reference MAUI explicitly.
			FileUtilities.ReplaceInFile(libFile,
				"</Project>",
				$"""
				<ItemGroup>
					<PackageReference Include="Microsoft.Maui.Controls" Version="{MauiPackageVersion}" />
				</ItemGroup>
				</Project>
				""");
		}
	}

	static bool SupportsAppleIconComposer(string platform)
	{
		if (!DotNetCurrent.StartsWith("net12.", StringComparison.OrdinalIgnoreCase))
			return false;

		var packsDirectory = Path.Combine(TestEnvironment.GetMauiDirectory(), ".dotnet", "packs");
		if (!Directory.Exists(packsDirectory))
			return false;

		var sdkPackPrefix = platform.Equals("maccatalyst", StringComparison.OrdinalIgnoreCase)
			? "Microsoft.MacCatalyst.Sdk"
			: "Microsoft.iOS.Sdk";
		var sdkPack = $"{sdkPackPrefix}.{DotNetCurrent}_*";

		return Directory.GetDirectories(packsDirectory, sdkPack)
			.SelectMany(pack => Directory.GetDirectories(pack))
			.Select(path => Path.GetFileName(path).Split('-', 2)[0])
			.Any(version => Version.TryParse(version, out var parsed) && parsed >= new Version(26, 5, 11720));
	}

	static void WriteIconJson(string bundleDirectory, params string[] imageNames)
	{
		var layers = string.Join(
			",",
			imageNames.Select((imageName, index) => $$"""{"image-name":"{{imageName}}","name":"layer{{index}}"}"""));
		File.WriteAllText(
			Path.Combine(bundleDirectory, "icon.json"),
			$$"""{"groups":[{"layers":[{{layers}}]}]}""");
	}

	static void AssertAppleAssets(
		string projectDirectory,
		string framework,
		string configuration,
		string expectedIconName,
		bool requireComposerRenditions = false,
		string? unexpectedIconName = null)
	{
		var binDirectory = Path.Combine(projectDirectory, "bin", configuration, framework);
		var appDirectory = Directory.GetDirectories(binDirectory, "*.app", SearchOption.AllDirectories).First();
		var assetsCar = Directory.GetFiles(appDirectory, "Assets.car", SearchOption.AllDirectories).Single();
		var infoPlist = framework.EndsWith("-maccatalyst", StringComparison.OrdinalIgnoreCase)
			? Path.Combine(appDirectory, "Contents", "Info.plist")
			: Path.Combine(appDirectory, "Info.plist");
		Assert.True(File.Exists(infoPlist), $"Missing app manifest '{infoPlist}'.");

		var assetInfo = RunTool("xcrun", "assetutil", "--info", assetsCar);
		Assert.Contains(expectedIconName, assetInfo, StringComparison.OrdinalIgnoreCase);
		if (unexpectedIconName is not null)
			Assert.DoesNotContain(unexpectedIconName, assetInfo, StringComparison.OrdinalIgnoreCase);
		if (requireComposerRenditions)
		{
			Assert.Contains("IconGroup", assetInfo, StringComparison.Ordinal);
			Assert.Contains("IconImageStack", assetInfo, StringComparison.Ordinal);
		}

		var plist = RunTool("plutil", "-p", infoPlist);
		Assert.Contains(expectedIconName, plist, StringComparison.OrdinalIgnoreCase);
		if (requireComposerRenditions)
			Assert.DoesNotContain("XSAppIconAssets", plist, StringComparison.Ordinal);
	}

	static string GetAppleAssetsHash(string projectDirectory, string framework, string configuration)
	{
		var binDirectory = Path.Combine(projectDirectory, "bin", configuration, framework);
		var appDirectory = Directory.GetDirectories(binDirectory, "*.app", SearchOption.AllDirectories).First();
		var assetsCar = Directory.GetFiles(appDirectory, "Assets.car", SearchOption.AllDirectories).Single();
		return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assetsCar)));
	}

	static string RunTool(string fileName, params string[] arguments)
	{
		const int timeoutMilliseconds = 60_000;
		var startInfo = new ProcessStartInfo(fileName)
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
		};
		foreach (var argument in arguments)
			startInfo.ArgumentList.Add(argument);

		using var process = Process.Start(startInfo)!;
		var standardOutputTask = process.StandardOutput.ReadToEndAsync();
		var standardErrorTask = process.StandardError.ReadToEndAsync();
		if (!process.WaitForExit(timeoutMilliseconds))
		{
			process.Kill(entireProcessTree: true);
			process.WaitForExit();
			var timedOutOutput = standardOutputTask.GetAwaiter().GetResult();
			var timedOutError = standardErrorTask.GetAwaiter().GetResult();
			Assert.Fail($"{fileName} timed out after {timeoutMilliseconds}ms.{Environment.NewLine}{timedOutOutput}{timedOutError}");
		}

		var standardOutput = standardOutputTask.GetAwaiter().GetResult();
		var standardError = standardErrorTask.GetAwaiter().GetResult();
		Assert.True(process.ExitCode == 0, $"{fileName} failed with exit code {process.ExitCode}:{Environment.NewLine}{standardError}");
		return standardOutput;
	}

	[Theory]
	[InlineData("maui", "mauilib", true)]
	[InlineData("maui", "mauilib", false)]
	public void AdditionalPropertiesExcludesImage(string id, string libid, bool unpackaged)
	{
		SetTestIdentifier(id, libid, unpackaged);
		// TODO: fix the tests as they have been disabled too long!
		if (!TestEnvironment.IsWindows)
			if (true)
				return; // Skip: "Running Windows templates is only supported on Windows."

		// new app
		var appDir = Path.Combine(TestDirectory, "theapp");
		var appFile = Path.Combine(appDir, $"{Path.GetFileName(appDir)}.csproj");
		Assert.True(DotnetInternal.New(id, appDir, DotNetCurrent, output: _output),
			$"Unable to create template {id}. Check test output for errors.");

		// new lib
		var libDir = Path.Combine(TestDirectory, "thelib");
		var libFile = Path.Combine(libDir, $"{Path.GetFileName(libDir)}.csproj");
		CreateLibrary(libid, libDir, libFile);

		// add a project reference with AdditionalProperties to exclude library images
		FileUtilities.ReplaceInFile(appFile,
			"</Project>",
			"""
			<ItemGroup>
				<ProjectReference Include="..\thelib\thelib.csproj" AdditionalProperties="ExcludeLibraryImage=true" />
			</ItemGroup>
			</Project>
			""");

		SetWindowsPackageType(appFile, unpackaged);

		// add the svg file to the library
		File.WriteAllText(Path.Combine(libDir, "the_image.svg"), BlankSvgContents);

		// add the <MauiImage> that is conditionally excluded based on AdditionalProperties
		FileUtilities.ReplaceInFile(libFile,
			"</Project>",
			"""
			<PropertyGroup>
				<UseMaui>true</UseMaui>
				<SingleProject>true</SingleProject>
			</PropertyGroup>
			<ItemGroup>
				<MauiImage Include="the_image.svg" />
				<MauiImage Remove="the_image.svg" Condition="'$(ExcludeLibraryImage)' == 'true'" />
			</ItemGroup>
			</Project>
			""");

		// build and assert Android - the image should NOT be collected because AdditionalProperties excluded it
		var androidFramework = $"{DotNetCurrent}-android";
		Assert.True(DotnetInternal.Build(appFile, "Debug", framework: androidFramework, properties: BuildProps, output: _output),
			$"Project {Path.GetFileName(appFile)} failed to build for Android. Check test output/attachments for errors.");
		Assert.False(File.Exists(Path.Combine(appDir, "obj", "Debug", androidFramework, "resizetizer", "r", "drawable-mdpi", "the_image.webp")),
			"Android should NOT have the image file (AdditionalProperties should have excluded it).");

		if (TestEnvironment.IsWindows)
		{
			var windowsFramework = $"{DotNetCurrent}-windows10.0.19041.0";
			Assert.True(DotnetInternal.Build(appFile, "Debug", framework: windowsFramework, properties: GetWindowsBuildProps(), output: _output),
				$"Project {Path.GetFileName(appFile)} failed to build for Windows. Check test output/attachments for errors.");
			Assert.False(File.Exists(Path.Combine(appDir, "obj", "x64", "Debug", windowsFramework, "resizetizer", "r", "the_image.scale-100.png")),
				"Windows should NOT have the image file (AdditionalProperties should have excluded it).");
		}
	}

	[Theory]
	[InlineData("maui", "mauilib", true)]
	[InlineData("maui", "mauilib", false)]
	public void AdditionalPropertiesSelectsImageInLibrary(string id, string libid, bool unpackaged)
	{
		SetTestIdentifier(id, libid, unpackaged);
		// TODO: fix the tests as they have been disabled too long!
		if (!TestEnvironment.IsWindows)
			if (true)
				return; // Skip: "Running Windows templates is only supported on Windows."

		// new app
		var appDir = Path.Combine(TestDirectory, "theapp");
		var appFile = Path.Combine(appDir, $"{Path.GetFileName(appDir)}.csproj");
		Assert.True(DotnetInternal.New(id, appDir, DotNetCurrent, output: _output),
			$"Unable to create template {id}. Check test output for errors.");

		// new lib
		var libDir = Path.Combine(TestDirectory, "thelib");
		var libFile = Path.Combine(libDir, $"{Path.GetFileName(libDir)}.csproj");
		CreateLibrary(libid, libDir, libFile);

		// add a project reference with AdditionalProperties to select the alternate image
		FileUtilities.ReplaceInFile(appFile,
			"</Project>",
			"""
			<ItemGroup>
				<ProjectReference Include="..\thelib\thelib.csproj" AdditionalProperties="UseAlternateImage=true" />
			</ItemGroup>
			</Project>
			""");

		SetWindowsPackageType(appFile, unpackaged);

		// add two svg files to the library — the property selects which one is included
		File.WriteAllText(Path.Combine(libDir, "default_image.svg"), BlankSvgContents);
		File.WriteAllText(Path.Combine(libDir, "alternate_image.svg"), BlankSvgContents);

		// add <MauiImage> that conditionally includes one file or the other based on the property
		FileUtilities.ReplaceInFile(libFile,
			"</Project>",
			"""
			<PropertyGroup>
				<UseMaui>true</UseMaui>
				<SingleProject>true</SingleProject>
			</PropertyGroup>
			<ItemGroup>
				<MauiImage Condition="'$(UseAlternateImage)' != 'true'" Include="default_image.svg" />
				<MauiImage Condition="'$(UseAlternateImage)' == 'true'" Include="alternate_image.svg" />
			</ItemGroup>
			</Project>
			""");

		// build and assert Android
		var androidFramework = $"{DotNetCurrent}-android";
		Assert.True(DotnetInternal.Build(appFile, "Debug", framework: androidFramework, properties: BuildProps, output: _output),
			$"Project {Path.GetFileName(appFile)} failed to build for Android. Check test output/attachments for errors.");
		Assert.True(File.Exists(Path.Combine(appDir, "obj", "Debug", androidFramework, "resizetizer", "r", "drawable-mdpi", "alternate_image.webp")),
			"Android was missing alternate_image — AdditionalProperties was not propagated.");
		Assert.False(File.Exists(Path.Combine(appDir, "obj", "Debug", androidFramework, "resizetizer", "r", "drawable-mdpi", "default_image.webp")),
			"Android should NOT have default_image — AdditionalProperties should have selected the alternate.");

		if (TestEnvironment.IsWindows)
		{
			var windowsFramework = $"{DotNetCurrent}-windows10.0.19041.0";
			Assert.True(DotnetInternal.Build(appFile, "Debug", framework: windowsFramework, properties: GetWindowsBuildProps(), output: _output),
				$"Project {Path.GetFileName(appFile)} failed to build for Windows. Check test output/attachments for errors.");
			Assert.True(File.Exists(Path.Combine(appDir, "obj", "x64", "Debug", windowsFramework, "resizetizer", "r", "alternate_image.scale-100.png")),
				"Windows was missing alternate_image — AdditionalProperties was not propagated.");
			Assert.False(File.Exists(Path.Combine(appDir, "obj", "x64", "Debug", windowsFramework, "resizetizer", "r", "default_image.scale-100.png")),
				"Windows should NOT have default_image — AdditionalProperties should have selected the alternate.");
		}
	}

	static void SetWindowsPackageType(string projectFile, bool unpackaged)
	{
		FileUtilities.ReplaceInFile(
			projectFile,
			"<WindowsPackageType>None</WindowsPackageType>",
			$"<WindowsPackageType>{(unpackaged ? "None" : "MSIX")}</WindowsPackageType>");
	}

	List<string> GetWindowsBuildProps()
	{
		var properties = BuildProps;
		// Constrain restore without producing RID-specific app output that mismatches project-reference PRI output.
		properties.Add("RuntimeIdentifiers=win-x64");
		properties.Add("Platform=x64");
		properties.Add("UseMonoRuntime=false");
		return properties;
	}
}
