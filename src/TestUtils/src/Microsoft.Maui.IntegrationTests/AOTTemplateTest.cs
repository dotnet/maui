using System.Runtime.InteropServices;

namespace Microsoft.Maui.IntegrationTests;

[Trait("Category", "AOT")]
public class AOTTemplateTest : BaseTemplateTests
{
	public AOTTemplateTest(IntegrationTestFixture fixture, ITestOutputHelper output) : base(fixture, output) { }

	[Fact]
	public void WindowsNativeAotCollectionViewStartsAndRendersTemplatedSources()
	{
		if (!TestEnvironment.IsWindows)
			return;

		SetTestIdentifier();
		const string framework = $"{DotNetCurrent}-windows10.0.19041.0";
		var runtimeIdentifier = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "win-arm64" : "win-x64";
		var projectDir = TestDirectory;
		var projectName = Path.GetFileName(projectDir);
		var projectFile = Path.Combine(projectDir, $"{projectName}.csproj");
		var publishDir = Path.Combine(projectDir, "obj", "smoke-publish");

		Assert.True(DotnetInternal.New("maui", projectDir, DotNetCurrent, output: _output),
			"Unable to create the NativeAOT CollectionView smoke app.");

		FileUtilities.ReplaceInFile(projectFile, "<WindowsPackageType>None</WindowsPackageType>", """
			<WindowsPackageType>None</WindowsPackageType>
			<WindowsAppSDKSelfContained>true</WindowsAppSDKSelfContained>
			""");

		var appFile = Path.Combine(projectDir, "App.xaml.cs");
		var appSource = File.ReadAllText(appFile);
		const string templateWindow = "new Window(new AppShell())";
		Assert.Contains(templateWindow, appSource, StringComparison.Ordinal);
		File.WriteAllText(appFile, appSource.Replace(templateWindow, "new Window(new CollectionViewSmokePage())", StringComparison.Ordinal) + Environment.NewLine + CollectionViewSmokePageSource);

		var properties = PrepareNativeAotBuildPropsWindows(runtimeIdentifier);
		properties.Add($"PublishDir=\"{publishDir}\"");
		properties.Add("UseWindowsCollectionView2Handler=true");
		Assert.True(DotnetInternal.Publish(projectFile, "Release", framework: framework, properties: properties,
			runtimeIdentifier: runtimeIdentifier, output: _output), "NativeAOT CollectionView smoke app failed to publish.");

		var executable = Path.Combine(publishDir, $"{projectName}.exe");
		Assert.True(File.Exists(executable), $"Published executable not found: {executable}");
		var output = ToolRunner.Run(executable, "", out var exitCode, workingDirectory: publishDir, timeoutInSeconds: 60, output: _output);
		var progressFile = Path.Combine(publishDir, "collectionview-smoke.txt");
		var progress = File.Exists(progressFile) ? File.ReadAllText(progressFile) : "(no progress recorded)";
		Assert.True(exitCode == 0 && progress.TrimEnd().EndsWith("PASS", StringComparison.Ordinal),
			$"NativeAOT smoke app did not complete successfully (exit code {exitCode}).{Environment.NewLine}{progress}{Environment.NewLine}{output}");
	}

	const string CollectionViewSmokePageSource = """

		sealed class CollectionViewSmokePage : ContentPage
		{
			const string ProgressFile = "collectionview-smoke.txt";
			readonly System.Collections.Generic.HashSet<string> _rendered = new();

			public CollectionViewSmokePage()
			{
				if (System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported)
					throw new InvalidOperationException("The smoke app must run as NativeAOT.");

				File.WriteAllText(ProgressFile, "Opening an empty CollectionView" + Environment.NewLine);
				var empty = new CollectionView();
				empty.Loaded += (_, _) => Dispatcher.Dispatch(ShowTemplatedCollections);
				Content = empty;
			}

			void ShowTemplatedCollections()
			{
				File.AppendAllText(ProgressFile, "Empty CollectionView loaded" + Environment.NewLine);
				var layout = new Grid();
				AddCollection(0, "list", new[] { "List item" });
				AddCollection(1, "observable", new System.Collections.ObjectModel.ObservableCollection<string> { "Observable item" });
				AddCollection(2, "enumerable", Enumerate());
				AddCollection(3, "grouped", new[] { new[] { "Grouped item" } }, grouped: true);
				Content = layout;

				void AddCollection(int row, string name, System.Collections.IEnumerable source, bool grouped = false)
				{
					layout.RowDefinitions.Add(new RowDefinition(GridLength.Star));
					layout.Add(new CollectionView
					{
						ItemsSource = source,
						IsGrouped = grouped,
						ItemTemplate = new DataTemplate(() =>
						{
							var label = new Label { Text = name };
							label.Loaded += (_, _) =>
							{
								if (!_rendered.Add(name))
									return;

								File.AppendAllText(ProgressFile, $"Rendered {name}" + Environment.NewLine);
								if (_rendered.Count == 4)
									Dispatcher.Dispatch(Complete);
							};
							return label;
						})
					}, 0, row);
				}
			}

			static System.Collections.Generic.IEnumerable<string> Enumerate()
			{
				yield return "Enumerable item";
			}

			static void Complete()
			{
				File.AppendAllText(ProgressFile, "PASS" + Environment.NewLine);
				Environment.Exit(0);
			}
		}
		""";

	[Theory]
	[InlineData("maui", $"{DotNetCurrent}-android", "android-arm64")]
	[InlineData("maui", $"{DotNetCurrent}-android", "android-x64")]
	[InlineData("maui", $"{DotNetCurrent}-ios", "ios-arm64")]
	[InlineData("maui", $"{DotNetCurrent}-ios", "iossimulator-arm64")]
	[InlineData("maui", $"{DotNetCurrent}-ios", "iossimulator-x64")]
	[InlineData("maui", $"{DotNetCurrent}-maccatalyst", "maccatalyst-arm64")]
	[InlineData("maui", $"{DotNetCurrent}-maccatalyst", "maccatalyst-x64")]
	[InlineData("maui", $"{DotNetCurrent}-windows10.0.19041.0", "win-x64")]
	[InlineData("maui", $"{DotNetCurrent}-windows10.0.19041.0", "win-arm64")]
	public void PublishNativeAOT(string id, string framework, string runtimeIdentifier)
	{
		SetTestIdentifier(id, framework, runtimeIdentifier);
		bool isWindowsFramework = framework.Contains("windows", StringComparison.OrdinalIgnoreCase);
		bool isApplePlatform = framework.Contains("ios", StringComparison.OrdinalIgnoreCase) || framework.Contains("maccatalyst", StringComparison.OrdinalIgnoreCase);
		bool isAndroidPlatform = framework.Contains("android", StringComparison.OrdinalIgnoreCase);

		if (isApplePlatform && !TestEnvironment.IsMacOS)
			if (true) return; // Skip: "Publishing a MAUI iOS/macOS app with NativeAOT is only supported on a host MacOS system."

		if (isWindowsFramework && !TestEnvironment.IsWindows)
			if (true) return; // Skip: "Publishing a MAUI Windows app with NativeAOT is only supported on a host Windows system."

		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New(id, projectDir, DotNetCurrent, output: _output),
			$"Unable to create template {id}. Check test output for errors.");


		var extendedBuildProps = isWindowsFramework
			? PrepareNativeAotBuildPropsWindows(runtimeIdentifier)
			: isAndroidPlatform
				? PrepareNativeAotBuildPropsAndroid(BuildProps)
				: PrepareNativeAotBuildProps();

		// Disable code signing for Apple platforms (no signing certificate available in CI)
		if (isApplePlatform)
		{
			AddNoCodeSigningProps(extendedBuildProps);
		}

		string binLogFilePath = Path.Combine(
			Path.GetDirectoryName(projectFile) ?? "",
			$"publish-{DateTime.UtcNow.ToFileTimeUtc()}.binlog");
		Assert.True(DotnetInternal.Build(projectFile, "Release", framework: framework, properties: extendedBuildProps, runtimeIdentifier: runtimeIdentifier, binlogPath: binLogFilePath, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");

		var actualWarnings = BuildWarningsUtilities.ReadNativeAOTWarningsFromBinLog(binLogFilePath);
		var expectedWarnings = isAndroidPlatform
			? BuildWarningsUtilities.ExpectedNativeAOTWarningsAndroid
			: isWindowsFramework
				? BuildWarningsUtilities.ExpectedNativeAOTWarningsWindows
				: BuildWarningsUtilities.ExpectedNativeAOTWarnings;
		actualWarnings.AssertWarnings(expectedWarnings);
	}

	[Theory]
	[InlineData("maui", $"{DotNetCurrent}-android", "android-arm64")]
	[InlineData("maui", $"{DotNetCurrent}-android", "android-x64")]
	[InlineData("maui", $"{DotNetCurrent}-ios", "ios-arm64")]
	[InlineData("maui", $"{DotNetCurrent}-ios", "iossimulator-arm64")]
	[InlineData("maui", $"{DotNetCurrent}-ios", "iossimulator-x64")]
	[InlineData("maui", $"{DotNetCurrent}-maccatalyst", "maccatalyst-arm64")]
	[InlineData("maui", $"{DotNetCurrent}-maccatalyst", "maccatalyst-x64")]
	[InlineData("maui", $"{DotNetCurrent}-windows10.0.19041.0", "win-x64")]
	[InlineData("maui", $"{DotNetCurrent}-windows10.0.19041.0", "win-arm64")]
	public void PublishNativeAOTRootAllMauiAssemblies(string id, string framework, string runtimeIdentifier)
	{
		// This test follows the following guide: https://devblogs.microsoft.com/dotnet/creating-aot-compatible-libraries/#publishing-a-test-application-for-aot
		bool isWindowsFramework = framework.Contains("windows", StringComparison.OrdinalIgnoreCase);
		bool isApplePlatform = framework.Contains("ios", StringComparison.OrdinalIgnoreCase) || framework.Contains("maccatalyst", StringComparison.OrdinalIgnoreCase);
		bool isAndroidPlatform = framework.Contains("android", StringComparison.OrdinalIgnoreCase);

		if (isApplePlatform && !TestEnvironment.IsMacOS)
			if (true) return; // Skip: "Publishing a MAUI iOS/macOS app with NativeAOT is only supported on a host MacOS system."

		if (isWindowsFramework && !TestEnvironment.IsWindows)
			if (true) return; // Skip: "Publishing a MAUI Windows app with NativeAOT is only supported on a host Windows system."

		var projectDir = TestDirectory;
		var projectFile = Path.Combine(projectDir, $"{Path.GetFileName(projectDir)}.csproj");

		Assert.True(DotnetInternal.New(id, projectDir, DotNetCurrent, output: _output),
			$"Unable to create template {id}. Check test output for errors.");


		var extendedBuildProps = isWindowsFramework
			? PrepareNativeAotBuildPropsWindows(runtimeIdentifier)
			: isAndroidPlatform
				? PrepareNativeAotBuildPropsAndroid(BuildProps)
				: PrepareNativeAotBuildProps();

		// Disable code signing for Apple platforms (no signing certificate available in CI)
		if (isApplePlatform)
		{
			AddNoCodeSigningProps(extendedBuildProps);
		}

		FileUtilities.ReplaceInFile(projectFile,
			"</Project>",
			"""
				<ItemGroup>
					<PackageReference Include="Microsoft.Maui.Controls.Foldable" Version="$(MauiVersion)" />
					<PackageReference Include="Microsoft.Maui.Controls.Maps" Version="$(MauiVersion)" />
					<PackageReference Include="Microsoft.Maui.Graphics.Skia" Version="$(MauiVersion)" />
				</ItemGroup>
				<ItemGroup>
					<TrimmerRootAssembly Include="Microsoft.Maui" />
					<TrimmerRootAssembly Include="Microsoft.Maui.Controls" />
					<TrimmerRootAssembly Include="Microsoft.Maui.Controls.Foldable" />
					<TrimmerRootAssembly Include="Microsoft.Maui.Controls.Maps" />
					<TrimmerRootAssembly Include="Microsoft.Maui.Controls.Xaml" />
					<TrimmerRootAssembly Include="Microsoft.Maui.Essentials" />
					<TrimmerRootAssembly Include="Microsoft.Maui.Graphics" />
					<TrimmerRootAssembly Include="Microsoft.Maui.Graphics.Skia" />
					<TrimmerRootAssembly Include="Microsoft.Maui.Maps" />
				</ItemGroup>
			</Project>
			""");

		string binLogFilePath = Path.Combine(
			Path.GetDirectoryName(projectFile) ?? "",
			$"publish-{DateTime.UtcNow.ToFileTimeUtc()}.binlog");
		Assert.True(DotnetInternal.Build(projectFile, "Release", framework: framework, properties: extendedBuildProps, runtimeIdentifier: runtimeIdentifier, binlogPath: binLogFilePath, output: _output),
			$"Project {Path.GetFileName(projectFile)} failed to build. Check test output/attachments for errors.");

		var actualWarnings = BuildWarningsUtilities.ReadNativeAOTWarningsFromBinLog(binLogFilePath);
		var expectedWarnings = isAndroidPlatform
			? BuildWarningsUtilities.ExpectedNativeAOTWarningsAndroid
			: isWindowsFramework
				? BuildWarningsUtilities.ExpectedNativeAOTWarningsWindows
				: BuildWarningsUtilities.ExpectedNativeAOTWarnings;
		actualWarnings.AssertWarnings(expectedWarnings);
	}

	private List<string> PrepareNativeAotBuildProps()
	{
		var extendedBuildProps = new List<string>(BuildProps)
		{
			"PublishAot=true",
			"PublishAotUsingRuntimePack=true",  // TODO: This parameter will become obsolete https://github.com/dotnet/runtime/issues/87060 in net9
			"_IsPublishing=true", // This makes 'dotnet build -r iossimulator-x64' equivalent to 'dotnet publish -r iossimulator-x64'
			"IlcTreatWarningsAsErrors=false",
			"TrimmerSingleWarn=false"
		};
		return extendedBuildProps;
	}

	private List<string> PrepareNativeAotBuildPropsWindows(string runtimeIdentifier)
	{
		var extendedBuildProps = new List<string>(BuildProps)
		{
			"PublishAot=true",
			"PublishAotUsingRuntimePack=true",
			"_IsPublishing=true",
			"IlcTreatWarningsAsErrors=false",
			"TrimmerSingleWarn=false",

			// Windows-specific properties
			$"RuntimeIdentifierOverride={runtimeIdentifier}",
			"WindowsPackageType=None",
			"SelfContained=true"
		};
		return extendedBuildProps;
	}

	internal static List<string> PrepareNativeAotBuildPropsAndroid(List<string> buildProps)
	{
		var extendedBuildProps = new List<string>(buildProps)
		{
			"PublishAot=true",
			"PublishAotUsingRuntimePack=true",
			"_IsPublishing=true",
			"IlcTreatWarningsAsErrors=false",
			"TrimmerSingleWarn=false"
		};

		var ndkRoot = Environment.GetEnvironmentVariable("ANDROID_NDK_ROOT");
		if (!string.IsNullOrEmpty(ndkRoot))
		{
			// Quote and escape the NDK path to avoid argument splitting when it contains spaces.
			var ndkRootEscaped = ndkRoot.Replace("\"", "\\\"", StringComparison.Ordinal);
			extendedBuildProps.Add($"AndroidNdkDirectory=\"{ndkRootEscaped}\"");
		}

		return extendedBuildProps;
	}

	/// <summary>
	/// Adds properties to disable code signing for Apple platforms.
	/// This is required when building without a signing certificate (e.g., in CI environments).
	/// </summary>
	private static void AddNoCodeSigningProps(List<string> buildProps)
	{
		buildProps.Add("EnableCodeSigning=false");
		buildProps.Add("_RequireCodeSigning=false");
	}

}
