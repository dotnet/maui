using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;
using Xunit;
using static Microsoft.Maui.Controls.MSBuild.UnitTests.MSBuildXmlExtensions;
using IOPath = System.IO.Path;

namespace Microsoft.Maui.Controls.MSBuild.UnitTests
{
	// Validates source generation and runtime XAML resource integration.
	[Trait("Category", "LongRunning")]
	public class MSBuildTests : IDisposable
	{
		static readonly string[] references = {
			"Microsoft.Maui.Controls.dll",
			"Microsoft.Maui.Controls.Xaml.dll",
			"Microsoft.Maui.dll",
		};

		class Xaml
		{
			const string MicrosoftMauiControlsFormsDefaultNamespace = "http://schemas.microsoft.com/dotnet/2021/maui";
			const string MicrosoftMauiControlsFormsXNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

			public static readonly string MainPage = $@"
				<ContentPage
					xmlns=""{MicrosoftMauiControlsFormsDefaultNamespace}""
					xmlns:x=""{MicrosoftMauiControlsFormsXNamespace}""
					x:Class=""Microsoft.Maui.Controls.Xaml.UnitTests.MainPage"">
					<Label x:Name=""label0""/>
				</ContentPage>";

			public static readonly string CustomView = $@"
				<ContentView
					xmlns=""{MicrosoftMauiControlsFormsDefaultNamespace}""
					xmlns:x=""{MicrosoftMauiControlsFormsXNamespace}""
					x:Class=""Microsoft.Maui.Controls.Xaml.UnitTests.CustomView"">
					<Label x:Name=""label0""/>
				</ContentView>";
		}

		class Css
		{
			public const string Foo = @"
				label {
					color: azure;
					background-color: aliceblue;
				}";
		}

		static string GetTfm()
		{
			// Returns something like `.NET 6.0.1`
			var fd = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription;
			if (Version.TryParse(System.Text.RegularExpressions.Regex.Match(fd, @"\d+\.\d+\.\d+")?.Value, out var version))
				return $"net{version.Major}.{version.Minor}";
			return "net7.0";
		}

		readonly string testDirectory;
		string tempDirectory;
		string intermediateDirectory;
		readonly ITestOutputHelper _output;

		public MSBuildTests(ITestOutputHelper output)
		{
			_output = output;
			testDirectory = IOPath.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
		}

		void SetUp([CallerMemberName] string testName = null)
		{
			// Sanitize test name for use in path
			var sanitizedName = testName
				.Replace('"', '_')
				.Replace('(', '_')
				.Replace(')', '_');

			tempDirectory = IOPath.Combine(testDirectory, "temp", sanitizedName);
			intermediateDirectory = IOPath.Combine(tempDirectory, "obj", "Debug", GetTfm());
			Directory.CreateDirectory(tempDirectory);

			var msbuildDir = AssemblyInfoTests.GetMSBuildTestsPath();
			var props = IOPath.Combine(msbuildDir, "_Directory.Build.props");
			var targets = IOPath.Combine(msbuildDir, "_Directory.Build.targets");

			if (!File.Exists(props))
			{
				//NOTE: VSTS may be running tests in a staging directory, so we can use an environment variable to find the source
				//https://docs.microsoft.com/en-us/vsts/build-release/concepts/definitions/build/variables?view=vsts&tabs=batch#buildsourcesdirectory
				throw new FileNotFoundException($"Unable to find _Directory.Build.props at path: {props}");
			}

			File.Copy(props, IOPath.Combine(tempDirectory, "Directory.Build.props"), true);
			File.Copy(targets, IOPath.Combine(tempDirectory, "Directory.Build.targets"), true);
		}

		public void Dispose()
		{
			// Note: xUnit doesn't provide a way to check if the test failed, so we always clean up
			if (tempDirectory == null)
				return;

			//NOTE: Windows can throw IOException: The process cannot access the file XYZ because it is being used by another process.
			//A simple retry-and-give-up approach should be good enough
			for (int i = 0; i < 3; i++)
			{
				try
				{
					if (Directory.Exists(tempDirectory))
					{
						Directory.Delete(tempDirectory, true);
					}
					break; //Success
				}
				catch (IOException)
				{
					System.Threading.Thread.Sleep(100);
				}
			}
		}

		/// <summary>
		/// Creates a base csproj file for these unit tests
		/// </summary>
		XElement NewProject()
		{
			var project = NewElement("Project");

			var propertyGroup = NewElement("PropertyGroup");
			project.WithAttribute("Sdk", "Microsoft.NET.Sdk");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			//NOTE: we don't want SDK-style projects to auto-add files, tests should be able to control this
			propertyGroup.Add(NewElement("EnableDefaultCompileItems").WithValue("False"));
			propertyGroup.Add(NewElement("EnableDefaultEmbeddedResourceItems").WithValue("False"));
			project.Add(propertyGroup);

			var itemGroup = NewElement("ItemGroup");
			foreach (var assembly in references)
			{
				var reference = NewElement("Reference").WithAttribute("Include", assembly);
				if (assembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
				{
					reference.Add(NewElement("HintPath").WithValue(IOPath.Combine("..", "..", assembly)));
				}
				itemGroup.Add(reference);
			}
			project.Add(itemGroup);

			// The compatibility attribute must not change the selected inflator.
			project.Add(AddFile("AssemblyInfo.cs", "Compile", "#pragma warning disable CS0618\n[assembly: Microsoft.Maui.Controls.Xaml.XamlCompilation (Microsoft.Maui.Controls.Xaml.XamlCompilationOptions.Compile)]"));

			//Add a single CSS file
			project.Add(AddFile("Foo.css", "MauiCss", Css.Foo));

			return project;
		}

		XElement AddFile(string name, string buildAction, string contents)
		{
			var filePath = IOPath.Combine(tempDirectory, name.Replace('\\', IOPath.DirectorySeparatorChar).Replace('/', IOPath.DirectorySeparatorChar));
			Directory.CreateDirectory(IOPath.GetDirectoryName(filePath));
			File.WriteAllText(filePath, contents);
			var itemGroup = NewElement("ItemGroup");
			itemGroup.Add(NewElement(buildAction).WithAttribute("Include", name));
			return itemGroup;
		}

		string Build(string projectFile, string target = "Build", string verbosity = "normal", string additionalArgs = "", bool shouldSucceed = true, string command = "build")
		{
			var builder = new StringBuilder();
			void onData(object s, DataReceivedEventArgs e)
			{
				lock (builder)
					if (e.Data != null)
					{
						builder.AppendLine(e.Data);
						_output.WriteLine(e.Data);
					}
			}
			;

			var ext = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ".exe" : "";
			var dotnet = IOPath.Combine(testDirectory, "..", "..", "..", "..", "..", "..", "..", "bin", "dotnet", $"dotnet{ext}");
			if (!File.Exists(dotnet))
			{
				_output.WriteLine($"Using 'dotnet', did not find: {dotnet}");

				// If we don't have .\bin\dotnet\dotnet, try the system one
				dotnet = "dotnet";
			}
			else
			{
				dotnet = IOPath.GetFullPath(dotnet);

				_output.WriteLine($"Using '{dotnet}'");
			}

			var psi = new ProcessStartInfo
			{
				FileName = dotnet,
				Arguments = $"{command} -v:{verbosity} -nologo \"{projectFile}\" -t:{target} -bl {additionalArgs}",
				CreateNoWindow = true,
				WindowStyle = ProcessWindowStyle.Hidden,
				UseShellExecute = false,
				RedirectStandardError = true,
				RedirectStandardOutput = true,
				WorkingDirectory = tempDirectory,
			};
			using (var p = new Process { StartInfo = psi })
			{
				p.ErrorDataReceived += onData;
				p.OutputDataReceived += onData;

				p.Start();
				p.BeginErrorReadLine();
				p.BeginOutputReadLine();
				p.WaitForExit();

				// Log the binlog location (xUnit doesn't have test attachments like NUnit)
				var binlog = IOPath.Combine(IOPath.GetDirectoryName(projectFile), "msbuild.binlog");
				if (File.Exists(binlog))
				{
					_output.WriteLine($"MSBuild binlog: {binlog}");
				}

				if (shouldSucceed)
					Assert.Equal(0, p.ExitCode);
				else
					Assert.NotEqual(0, p.ExitCode);

				return builder.ToString();
			}
		}

		void AssertExists(string path, bool nonEmpty = false)
		{
			Assert.True(File.Exists(path), $"{path} should exist!");

			if (nonEmpty)
				Assert.True(new FileInfo(path).Length > 0, $"{path} is empty!");
		}

		void AssertDoesNotExist(string path)
		{
			Assert.False(File.Exists(path), $"{path} should *not* exist!");
		}

		void WriteFile(string name, string contents)
		{
			var filePath = IOPath.Combine(tempDirectory, name.Replace('\\', IOPath.DirectorySeparatorChar).Replace('/', IOPath.DirectorySeparatorChar));
			Directory.CreateDirectory(IOPath.GetDirectoryName(filePath));
			File.WriteAllText(filePath, contents);
		}

		void AssertTypeExists(string assemblyPath, string fullTypeName)
		{
			Assert.Contains(fullTypeName, GetTypeNames(assemblyPath));
		}

		void AssertTypeDoesNotExist(string assemblyPath, string fullTypeName)
		{
			Assert.DoesNotContain(fullTypeName, GetTypeNames(assemblyPath));
		}

		static string[] GetTypeNames(string assemblyPath)
		{
			using var stream = File.OpenRead(assemblyPath);
			using var pe = new PEReader(stream);
			var metadata = pe.GetMetadataReader();
			return metadata.TypeDefinitions.Select(handle =>
			{
				var type = metadata.GetTypeDefinition(handle);
				var ns = metadata.GetString(type.Namespace);
				var name = metadata.GetString(type.Name);
				return string.IsNullOrEmpty(ns) ? name : $"{ns}.{name}";
			}).ToArray();
		}

		static string[] GetResourceNames(string assemblyPath)
		{
			using var stream = File.OpenRead(assemblyPath);
			using var pe = new PEReader(stream);
			var metadata = pe.GetMetadataReader();
			return metadata.ManifestResources
				.Select(handle => metadata.GetString(metadata.GetManifestResource(handle).Name))
				.ToArray();
		}

		void AddSingleProjectBeforeTargetsImport(XElement project)
		{
			var beforeTargetsPath = AssemblyInfoTests.GetFilePathFromRoot(IOPath.Combine("src", "Controls", "src", "Build.Tasks", "nuget", "buildTransitive", "netstandard2.0", "Microsoft.Maui.Controls.SingleProject.Before.targets"));
			project.Add(NewElement("Import").WithAttribute("Project", beforeTargetsPath));
		}

		void AddSingleProjectTargetsImport(XElement project)
		{
			var targetsPath = AssemblyInfoTests.GetFilePathFromRoot(IOPath.Combine("src", "Controls", "src", "Build.Tasks", "nuget", "buildTransitive", "netstandard2.0", "Microsoft.Maui.Controls.SingleProject.targets"));
			project.Add(NewElement("Import").WithAttribute("Project", targetsPath));

			// Assign the synthetic TargetPlatformIdentifier from a private test-only property
			// inside a target rather than as a global 'dotnet build' property. Passing a platform
			// TPI globally makes the SDK attempt workload resolution during evaluation for what is a
			// plain net11.0 (non-platform) project, which fails on CI agents without that workload
			// (NETSDK1208 / NETSDK1178) before the SingleProject targets under test ever run. Setting
			// it here — after SDK evaluation but before the SingleProject compile-filtering targets —
			// keeps the tests workload-neutral while still exercising the TPI-dependent logic (the
			// allow-list built by _MauiCollectPlatformSpecificCompileItems determines which files are
			// compiled, so it does not rely on the evaluation-time per-TPI Compile metadata flip).
			var applyTpiTarget = NewElement("Target")
				.WithAttribute("Name", "_ApplyTestTargetPlatformIdentifier")
				.WithAttribute("BeforeTargets", "_MauiNormalizePlatformSpecificFolders;_MauiCollectPlatformSpecificCompileItems;_MauiRemovePlatformCompileItems")
				.WithAttribute("Condition", " '$(_SingleProjectTestTargetPlatformIdentifier)' != '' ");
			var tpiPropertyGroup = NewElement("PropertyGroup");
			tpiPropertyGroup.Add(NewElement("TargetPlatformIdentifier").WithValue("$(_SingleProjectTestTargetPlatformIdentifier)"));
			applyTpiTarget.Add(tpiPropertyGroup);
			project.Add(applyTpiTarget);
		}

		void AddControlsTargetsImport(XElement project)
		{
			var targetsPath = AssemblyInfoTests.GetFilePathFromRoot(IOPath.Combine("src", "Controls", "src", "Build.Tasks", "nuget", "buildTransitive", "netstandard2.0", "Microsoft.Maui.Controls.targets"));
			project.Add(NewElement("Import").WithAttribute("Project", targetsPath));
		}

		void AddCoreBeforeTargetsImport(XElement project)
		{
			var targetsPath = AssemblyInfoTests.GetFilePathFromRoot(IOPath.Combine("src", "Core", "src", "nuget", "buildTransitive", "Microsoft.Maui.Core.Before.targets"));
			project.Add(NewElement("Import").WithAttribute("Project", targetsPath));
		}

		void AddCoreAfterTargetsImport(XElement project)
		{
			var source = AssemblyInfoTests.GetFilePathFromRoot(IOPath.Combine("src", "Core", "src", "nuget", "buildTransitive", "Microsoft.Maui.Core.After.targets"));
			var targetsDirectory = IOPath.Combine(tempDirectory, "core-targets");
			Directory.CreateDirectory(targetsDirectory);
			var targetsPath = IOPath.Combine(targetsDirectory, "Microsoft.Maui.Core.After.targets");
			File.Copy(source, targetsPath);
			File.WriteAllText(IOPath.Combine(targetsDirectory, "Microsoft.Maui.Core.BundledVersions.targets"), "<Project />");
			project.Add(NewElement("Import").WithAttribute("Project", targetsPath));
		}

		void AddMauiReferences(XElement project)
		{
			var itemGroup = NewElement("ItemGroup");
			foreach (var assembly in references)
			{
				var reference = NewElement("Reference").WithAttribute("Include", assembly);
				if (assembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
				{
					reference.Add(NewElement("HintPath").WithValue(IOPath.Combine("..", "..", assembly)));
				}
				itemGroup.Add(reference);
			}

			project.Add(itemGroup);
		}

		[Fact]
		public void BuildAProject()
		{
			SetUp();
			var project = NewProject();
			project.Add(AddFile("MainPage.xaml", "MauiXaml", Xaml.MainPage));
			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);
			Build(projectFile);

			AssertExists(IOPath.Combine(intermediateDirectory, "test.dll"), nonEmpty: true);
			// XAML inflation no longer rewrites IL or produces a compiler stamp.
			AssertDoesNotExist(IOPath.Combine(intermediateDirectory, "XamlC.stamp"));
		}

		[Fact]
		public void PackageConsumerTrimAnalyzerOptInsUseSdkImportOrder()
		{
			SetUp();

			// Keep this project independent of in-tree MAUI imports. NuGet still imports the local
			// test package's buildTransitive targets through the SDK's generated .nuget.g.targets.
			WriteFile("Directory.Build.props", "<Project />");
			WriteFile("Directory.Build.targets", "<Project />");

			var packageDirectory = IOPath.Combine(tempDirectory, "packages");
			Directory.CreateDirectory(packageDirectory);
			CreateTrimAnalyzerPackage(IOPath.Combine(packageDirectory, "Microsoft.Maui.Controls.Build.Tasks.1.0.0.nupkg"));

			VerifyTrimAnalyzerConsumer(
				"default", null, null, "false", "true", expectWarning: false);
			VerifyTrimAnalyzerConsumer(
				"is-trimmable", "IsTrimmable", "true", "true", null, expectWarning: true);
			VerifyTrimAnalyzerConsumer(
				"is-aot-compatible", "IsAotCompatible", "true", "true", null, expectWarning: true);
			VerifyTrimAnalyzerConsumer(
				"enable-trim-analyzer", "EnableTrimAnalyzer", "true", "true", null, expectWarning: true);
			VerifyTrimAnalyzerConsumer(
				"explicit-analyzer-off", null, null, "false", "false", expectWarning: false,
				("EnableTrimAnalyzer", "false"),
				("SuppressTrimAnalysisWarnings", "false"));
			VerifyTrimAnalyzerConsumer(
				"opt-out-of-inferred-analyzer", "IsTrimmable", "true", "false", "true", expectWarning: false,
				("EnableTrimAnalyzer", "false"),
				("SuppressTrimAnalysisWarnings", "true"));
		}

		void VerifyTrimAnalyzerConsumer(
			string name,
			string optInProperty,
			string optInValue,
			string expectedAnalyzer,
			string expectedSuppression,
			bool expectWarning,
			params (string Name, string Value)[] additionalProperties)
		{
			var consumerDirectory = IOPath.Combine(tempDirectory, name);
			Directory.CreateDirectory(consumerDirectory);
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("EnableDefaultItems").WithValue("false"));
			propertyGroup.Add(NewElement("DisableMauiAnalyzers").WithValue("true"));
			propertyGroup.Add(NewElement("RestorePackagesPath").WithValue(IOPath.Combine(consumerDirectory, "package-cache")));
			propertyGroup.Add(NewElement("RestoreAdditionalProjectSources").WithValue(IOPath.Combine(tempDirectory, "packages")));
			if (optInProperty is not null)
				propertyGroup.Add(NewElement(optInProperty).WithValue(optInValue));
			foreach (var property in additionalProperties)
				propertyGroup.Add(NewElement(property.Name).WithValue(property.Value));
			project.Add(propertyGroup);

			var itemGroup = NewElement("ItemGroup");
			itemGroup.Add(NewElement("PackageReference")
				.WithAttribute("Include", "Microsoft.Maui.Controls.Build.Tasks")
				.WithAttribute("Version", "1.0.0"));
			itemGroup.Add(NewElement("Compile").WithAttribute("Include", $"{name}.cs"));
			project.Add(itemGroup);

			var reportTarget = NewElement("Target")
				.WithAttribute("Name", "ReportTrimAnalyzerProperties")
				.WithAttribute("AfterTargets", "Build");
			reportTarget.Add(NewElement("Error")
				.WithAttribute("Condition", "'$(UsingMicrosoftMauiControlsSdk)' != 'true'")
				.WithAttribute("Text", "The Controls build targets were not imported."));
			reportTarget.Add(NewElement("Message")
				.WithAttribute("Importance", "High")
				.WithAttribute("Text", "TRIM_TEST_ENABLE=[$(EnableTrimAnalyzer)]"));
			reportTarget.Add(NewElement("Message")
				.WithAttribute("Importance", "High")
				.WithAttribute("Text", "TRIM_TEST_SUPPRESS=[$(SuppressTrimAnalysisWarnings)]"));
			project.Add(reportTarget);

			File.WriteAllText(IOPath.Combine(consumerDirectory, $"{name}.cs"), @"
using System.Diagnostics.CodeAnalysis;

public static class TrimAnalyzerProbe
{
	[RequiresUnreferencedCode(""Intentional IL2026 trim analyzer probe for package consumers."")]
	static void Unsafe() { }

	public static void Probe() => Unsafe();
}");

			var projectFile = IOPath.Combine(consumerDirectory, $"{name}.csproj");
			project.Save(projectFile);
			var log = Build(projectFile);

			Assert.Contains($"TRIM_TEST_ENABLE=[{expectedAnalyzer}]", log, StringComparison.Ordinal);
			if (expectedSuppression is not null)
				Assert.Contains($"TRIM_TEST_SUPPRESS=[{expectedSuppression}]", log, StringComparison.Ordinal);
			var hasProbeWarning = log.Split('\n').Any(line =>
				line.Contains("warning IL2026:", StringComparison.Ordinal) &&
				line.Contains("Intentional IL2026 trim analyzer probe for package consumers.", StringComparison.Ordinal));
			Assert.Equal(expectWarning, hasProbeWarning);
		}

		[Theory]
		[InlineData(null, true)]
		[InlineData("Microsoft.Maui.Controls.SourceGen.dll", false)]
		[InlineData("Microsoft.Maui.Controls.BindingSourceGen.dll", false)]
		[InlineData("Microsoft.Maui.Core.HybridWebViewSourceGen.dll", false)]
		[InlineData("Microsoft.Maui.Resizetizer.dll", false)]
		[InlineData("Microsoft.Maui.Controls.Build.Tasks.props", false)]
		[InlineData("Microsoft.Maui.Controls.Build.Tasks.targets", false)]
		public void InTreeReadinessRequiresControlsGeneratorAndResizetizer(string missingFile, bool ready)
		{
			SetUp();
			var buildTasksDirectory = IOPath.Combine(tempDirectory, "buildtasks");
			Directory.CreateDirectory(buildTasksDirectory);
			string[] files = [
				"Microsoft.Maui.Core.props",
				"Microsoft.Maui.Controls.Build.Tasks.props",
				"Microsoft.Maui.Resizetizer.props",
				"Microsoft.Maui.Core.targets",
				"Microsoft.Maui.Controls.Build.Tasks.targets",
				"Microsoft.Maui.Core.After.targets",
				"Microsoft.Maui.Resizetizer.targets",
				"Microsoft.Maui.Controls.SourceGen.dll",
				"Microsoft.Maui.Controls.BindingSourceGen.dll",
				"Microsoft.Maui.Core.HybridWebViewSourceGen.dll",
				"Microsoft.Maui.Resizetizer.dll",
			];
			foreach (var file in files.Where(file => file != missingFile))
				File.WriteAllText(IOPath.Combine(buildTasksDirectory, file), file.EndsWith(".dll", StringComparison.Ordinal) ? "" : "<Project />");

			var project = NewProject();
			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);
			var buildTasksPath = buildTasksDirectory.Replace('\\', '/') + "/";
			var log = Build(projectFile, target: "VerifyMauiBuildTasksBuilt",
				additionalArgs: $"-p:_MauiBuildTasksLocation=\"{buildTasksPath}\"", shouldSucceed: ready, command: "msbuild");

			if (!ready)
				Assert.Contains("the required MSBuild tasks are not yet built", log, StringComparison.Ordinal);
		}

		[Theory]
		[InlineData(null, true)]
		[InlineData("false", true)]
		[InlineData("true", false)]
		public void MauiEnableFullReadyToRunControlsPartialR2RAndPgo(string enableFullReadyToRun, bool expectPartialReadyToRun)
		{
			SetUp();

			var targetsDirectory = IOPath.Combine(tempDirectory, "targets");
			var targetsPath = IOPath.Combine(targetsDirectory, "Microsoft.Maui.Controls.targets");
			Directory.CreateDirectory(IOPath.Combine(targetsDirectory, "mibc", "android"));
			File.Copy(
				AssemblyInfoTests.GetFilePathFromRoot(IOPath.Combine("src", "Controls", "src", "Build.Tasks", "nuget", "buildTransitive", "netstandard2.0", "Microsoft.Maui.Controls.targets")),
				targetsPath);
			File.WriteAllText(IOPath.Combine(targetsDirectory, "mibc", "android", "test.mibc"), "");

			var project = NewElement("Project");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetPlatformIdentifier").WithValue("android"));
			propertyGroup.Add(NewElement("UseMonoRuntime").WithValue("false"));
			propertyGroup.Add(NewElement("Configuration").WithValue("Release"));
			propertyGroup.Add(NewElement("PublishReadyToRun").WithValue("true"));
			propertyGroup.Add(NewElement("PublishReadyToRunCrossgen2ExtraArgs").WithValue("existing"));
			if (enableFullReadyToRun is not null)
				propertyGroup.Add(NewElement("MauiEnableFullReadyToRun").WithValue(enableFullReadyToRun));
			project.Add(propertyGroup);
			project.Add(NewElement("Import").WithAttribute("Project", targetsPath));

			var reportTarget = NewElement("Target").WithAttribute("Name", "ReportReadyToRun");
			reportTarget.Add(NewElement("Message").WithAttribute("Importance", "High").WithAttribute("Text", "R2R_ARGS=$(PublishReadyToRunCrossgen2ExtraArgs)"));
			reportTarget.Add(NewElement("Message").WithAttribute("Importance", "High").WithAttribute("Text", "R2R_PGO=@(_ReadyToRunPgoFiles)"));
			project.Add(reportTarget);

			var projectFile = IOPath.Combine(tempDirectory, "test.proj");
			project.Save(projectFile);
			var log = Build(projectFile, target: "ReportReadyToRun", command: "msbuild");

			if (expectPartialReadyToRun)
			{
				Assert.Contains("R2R_ARGS=existing;--partial", log, StringComparison.Ordinal);
				Assert.Contains("test.mibc", log, StringComparison.Ordinal);
			}
			else
			{
				Assert.Contains("R2R_ARGS=existing", log, StringComparison.Ordinal);
				Assert.DoesNotContain("--partial", log, StringComparison.Ordinal);
				Assert.DoesNotContain("test.mibc", log, StringComparison.Ordinal);
			}
		}

		[Theory]
		[InlineData(null, null, null, "SourceGen")]
		[InlineData("SourceGen", null, null, "SourceGen")]
		[InlineData("Runtime", null, null, "Legacy")]
		[InlineData("SourceGen,Runtime", null, null, "Legacy")]
		[InlineData("Runtime", "SourceGen", null, "SourceGen")]
		[InlineData("SourceGen", "Runtime", null, "Legacy")]
		[InlineData("SourceGen", "SourceGen;Runtime", null, "Legacy")]
		[InlineData("SourceGen", "Unrecognized", null, "Legacy")]
		[InlineData("Runtime", null, "SourceGen", "SourceGen")]
		[InlineData("Runtime", "SourceGen", "Legacy", "Legacy")]
		public void MauiXamlHotReloadUsesEffectiveInflators(string inflator, string itemInflator, string explicitHotReload, string expected)
		{
			SetUp();
			var project = NewElement("Project");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("Configuration").WithValue("Debug"));
			if (inflator is not null)
				propertyGroup.Add(NewElement("MauiXamlInflator").WithValue(inflator));
			if (explicitHotReload is not null)
				propertyGroup.Add(NewElement("MauiXamlHotReload").WithValue(explicitHotReload));
			project.Add(propertyGroup);

			AddControlsTargetsImport(project);
			if (itemInflator is not null)
			{
				var items = AddFile("MainPage.xaml", "MauiXaml", Xaml.MainPage);
				items.Add(NewElement("MauiXaml").WithAttribute("Update", "**/*.xaml").WithAttribute("Inflator", itemInflator));
				project.Add(items);
			}

			var target = NewElement("Target").WithAttribute("Name", "ReportMauiXamlHotReload").WithAttribute("DependsOnTargets", "_MauiXamlComputeInflator");
			target.Add(NewElement("Message").WithAttribute("Importance", "High").WithAttribute("Text", "MauiXamlHotReload=$(MauiXamlHotReload);"));
			project.Add(target);

			var projectFile = IOPath.Combine(tempDirectory, "test.proj");
			project.Save(projectFile);
			var log = Build(projectFile, target: "ReportMauiXamlHotReload", command: "msbuild");

			Assert.Contains($"MauiXamlHotReload={expected};", log, StringComparison.Ordinal);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void GeneratedHotReloadMatchesEffectiveInflators(bool includeRuntimePage)
		{
			SetUp();
			var project = NewProject();
			var page = AddFile("MainPage.xaml", "MauiXaml", Xaml.MainPage);
			page.Elements().Single().SetAttributeValue("Inflator", "SourceGen");
			project.Add(page);
			if (includeRuntimePage)
				project.Add(AddFile("CustomView.xaml", "MauiXaml", Xaml.CustomView));

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);
			Build(projectFile, additionalArgs: "-c Debug -p:MauiXamlInflator=Runtime -p:EmitCompilerGeneratedFiles=True -p:CompilerGeneratedFilesOutputPath=Generated");

			var generated = File.ReadAllText(IOPath.Combine(tempDirectory, "Generated", "Microsoft.Maui.Controls.SourceGen",
				"Microsoft.Maui.Controls.SourceGen.XamlGenerator", "MainPage.xaml.xsg.cs"));
			if (includeRuntimePage)
			{
				Assert.Contains("ResourceProvider2", generated, StringComparison.Ordinal);
				Assert.DoesNotContain("XamlComponentRegistry.Register", generated, StringComparison.Ordinal);
			}
			else
			{
				Assert.DoesNotContain("ResourceProvider2", generated, StringComparison.Ordinal);
				Assert.Contains("XamlComponentRegistry.Register", generated, StringComparison.Ordinal);
			}
		}

		[Theory]
		[InlineData(true, null, "false")]
		[InlineData(false, null, "true")]
		[InlineData(true, "true", "true")]
		public void MauiAspireFeatureSwitchMatchesOptimization(bool optimize, string explicitValue, string expected)
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("TrimMode").WithValue("partial"));
			propertyGroup.Add(NewElement("Optimize").WithValue(optimize.ToString().ToLowerInvariant()));
			if (explicitValue is not null)
			{
				propertyGroup.Add(NewElement("_EnableMauiAspire").WithValue(explicitValue));
				propertyGroup.Add(NewElement("MauiDisableAspireValidation").WithValue("true"));
			}
			project.Add(propertyGroup);

			AddCoreBeforeTargetsImport(project);

			var target = NewElement("Target")
				.WithAttribute("Name", "ReportMauiAspireFeatureSwitch");
			target.Add(NewElement("Message")
				.WithAttribute("Text", "MauiAspireFeatureSwitch=$(_EnableMauiAspire);@(RuntimeHostConfigurationOption->'%(Identity)=%(Value),Trim=%(Trim)')")
				.WithAttribute("Importance", "high"));
			project.Add(target);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			var log = Build(projectFile, target: "ReportMauiAspireFeatureSwitch");

			Assert.Contains($"MauiAspireFeatureSwitch={expected};", log, StringComparison.Ordinal);
			Assert.Contains($"Microsoft.Maui.RuntimeFeature.EnableMauiAspire={expected},Trim=true", log, StringComparison.Ordinal);
		}

		[Theory]
		[InlineData(false, false, false, null, null, null, "true", null)]
		[InlineData(false, true, false, null, null, null, "false", null)]
		[InlineData(false, true, false, "true", null, null, "true", null)]
		[InlineData(false, false, false, "false", null, null, "false", null)]
		[InlineData(false, true, false, null, "true", null, "true", null)]
		[InlineData(false, false, false, null, "false", null, "false", null)]
		[InlineData(false, true, true, null, "true", null, "true", null)]
		[InlineData(true, false, false, null, null, null, "true", "true")]
		[InlineData(true, true, false, null, null, null, "false", "false")]
		[InlineData(true, true, false, "true", "false", null, "true", "true")]
		[InlineData(true, false, false, "false", "true", "true", "false", "true")]
		[InlineData(true, true, true, "true", null, null, "true", "true")]
		public void MauiDiagnosticsFeatureSwitch(bool controls, bool optimize, bool lateProperties, string explicitValue, string generalValue, string xamlValue, string expected, string expectedXaml)
		{
			SetUp();
			var project = NewElement("Project");
			var properties = NewElement("PropertyGroup");
			properties.Add(NewElement("Optimize").WithValue(optimize.ToString().ToLowerInvariant()));
			project.Add(properties);

			AddCoreBeforeTargetsImport(project);
			if (lateProperties)
			{
				properties = NewElement("PropertyGroup");
				project.Add(properties);
			}
			if (explicitValue is not null)
				properties.Add(NewElement("EnableMauiDiagnostics").WithValue(explicitValue));
			if (generalValue is not null)
				properties.Add(NewElement("EnableDiagnostics").WithValue(generalValue));
			if (xamlValue is not null)
				properties.Add(NewElement("EnableMauiXamlDiagnostics").WithValue(xamlValue));
			AddCoreAfterTargetsImport(project);
			if (controls)
				AddControlsTargetsImport(project);

			var target = NewElement("Target").WithAttribute("Name", "ReportMauiDiagnostics");
			target.WithAttribute("DependsOnTargets", controls ? "_MauiConfigureDiagnostics;_MauiPrepareForILLink" : "_MauiConfigureDiagnostics");
			target.Add(NewElement("Message")
				.WithAttribute("Text", "MauiDiagnostics=$(EnableMauiDiagnostics);XamlDiagnostics=$(EnableMauiXamlDiagnostics);@(RuntimeHostConfigurationOption->'%(Identity)=%(Value),Trim=%(Trim)')")
				.WithAttribute("Importance", "high"));
			project.Add(target);

			var projectFile = IOPath.Combine(tempDirectory, "test.proj");
			project.Save(projectFile);
			var log = Build(projectFile, target: "ReportMauiDiagnostics", verbosity: "minimal", command: "msbuild");

			Assert.Contains($"MauiDiagnostics={expected};XamlDiagnostics={expectedXaml};", log, StringComparison.Ordinal);
			const string switchName = "Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics=";
			Assert.Equal(1, log.Split(switchName, StringSplitOptions.None).Length - 1);
			Assert.Contains($"{switchName}{expected},Trim=true", log, StringComparison.Ordinal);
		}

		[Theory]
		[InlineData("true")]
		[InlineData("false")]
		public void ExplicitMauiAspireFeatureSwitchWarnsInOptimizedBuild(string explicitValue)
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("Optimize").WithValue("true"));
			propertyGroup.Add(NewElement("_EnableMauiAspire").WithValue(explicitValue));
			project.Add(propertyGroup);

			AddCoreBeforeTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			var log = Build(projectFile, target: "_MauiValidateAspireConfiguration");

			Assert.Contains("warning MA002", log, StringComparison.Ordinal);
		}

		[Theory]
		[InlineData("Debug")]
		[InlineData("Release")]
		public void HotReloadSupportForXSG(string configuration)
		{
			SetUp();
			var project = NewProject();
			project.Add(AddFile("MainPage.xaml", "MauiXaml", Xaml.MainPage));
			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);
			// Pin XIHR off: this test covers the legacy ResourceProvider2 hot-reload fallback
			// (InitializeComponentRuntime), which XAML Incremental Hot Reload intentionally supersedes
			// when enabled (on by default in Debug). See dotnet/maui#36682.
			Build(projectFile, additionalArgs: $"-c {configuration} -p:MauiXamlInflator=SourceGen -p:EnableMauiIncrementalHotReload=false -p:EmitCompilerGeneratedFiles=True -p:CompilerGeneratedFilesOutputPath=Generated");

			var generatorDirectory = IOPath.Combine(tempDirectory, "Generated", "Microsoft.Maui.Controls.SourceGen", "Microsoft.Maui.Controls.SourceGen.XamlGenerator");
			AssertExists(IOPath.Combine(generatorDirectory, "MainPage.xaml.sg.cs"), nonEmpty: true);
			AssertExists(IOPath.Combine(generatorDirectory, "MainPage.xaml.xsg.cs"), nonEmpty: true);

			var sg = File.ReadAllText(IOPath.Combine(generatorDirectory, "MainPage.xaml.sg.cs"));
			var xsg = File.ReadAllText(IOPath.Combine(generatorDirectory, "MainPage.xaml.xsg.cs"));
			if (configuration == "Debug")
			{
				Assert.Contains("InitializeComponentRuntime", sg, StringComparison.Ordinal);
				Assert.Contains("InitializeComponentRuntime", xsg, StringComparison.Ordinal);
			}
			else
			{
				Assert.DoesNotContain("InitializeComponentRuntime", sg, StringComparison.Ordinal);
				Assert.DoesNotContain("InitializeComponentRuntime", xsg, StringComparison.Ordinal);
			}

		}

		[Theory]
		[InlineData("Resources/Defaults.xaml", "true", true)]
		[InlineData("Themes/Generic.xaml", "false", false)]
		public void GenericResourceMetadataControlsRegistration(string path, string metadata, bool registers)
		{
			SetUp($"{nameof(GenericResourceMetadataControlsRegistration)}_{metadata}");
			var project = NewProject();
			var dictionary = AddFile(path, "MauiXaml", """
				<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml">
					<x:String x:Key="Accent">Red</x:String>
				</ResourceDictionary>
				""");
			dictionary.Elements().Single().WithAttribute("Generic", metadata);
			project.Add(dictionary);
			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			Build(projectFile, additionalArgs: "-p:MauiXamlGenericResourceResolution=false -p:EmitCompilerGeneratedFiles=True -p:CompilerGeneratedFilesOutputPath=Generated");

			var generated = IOPath.Combine(tempDirectory, "Generated");
			Assert.Equal(registers, Directory.EnumerateFiles(generated, "GenericResources.xsg.cs", SearchOption.AllDirectories).Any());
		}

		// Tests the default build behavior with SourceGen inflator
		[Theory]
		[InlineData("Debug")]
		[InlineData("Release")]
		[InlineData("ReleaseProd")]
		public void SourceGenDoesNotEmbedXaml(string configuration)
		{
			SetUp();
			var project = NewProject();
			project.Add(AddFile("MainPage.xaml", "MauiXaml", Xaml.MainPage));
			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);
			intermediateDirectory = IOPath.Combine(tempDirectory, "obj", configuration, GetTfm());
			Build(projectFile, additionalArgs: $"-c {configuration}");

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);
			// With SourceGen as default inflator, XAML files are not embedded as resources
			Assert.DoesNotContain("test.MainPage.xaml", GetResourceNames(testDll));
		}

		[Fact]
		public void LinkedFile()
		{
			SetUp();
			var folder = IOPath.Combine(tempDirectory, "A", "B");
			Directory.CreateDirectory(folder);
			File.WriteAllText(IOPath.Combine(folder, "MainPage.xaml"), Xaml.MainPage);

			var project = NewProject();
			var itemGroup = NewElement("ItemGroup");
			var embeddedResource = NewElement("MauiXaml").WithAttribute("Include", @"A\B\MainPage.xaml");
			embeddedResource.Add(NewElement("Link").WithValue(@"Pages\MainPage.xaml"));
			itemGroup.Add(embeddedResource);
			project.Add(itemGroup);
			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);
			Build(projectFile);

			AssertExists(IOPath.Combine(intermediateDirectory, "test.dll"), nonEmpty: true);
			// XAML inflation no longer rewrites IL or produces a compiler stamp.
			AssertDoesNotExist(IOPath.Combine(intermediateDirectory, "XamlC.stamp"));
		}

		//https://github.com/dotnet/project-system/blob/master/docs/design-time-builds.md
		//https://daveaglick.com/posts/running-a-design-time-build-with-msbuild-apis
		[Fact]
		public void DesignTimeBuild()
		{
			SetUp();
			var project = NewProject();
			project.Add(AddFile(@"Pages\MainPage.xaml", "MauiXaml", Xaml.MainPage));
			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);
			var assembly = IOPath.Combine(intermediateDirectory, "test.dll");
			Build(projectFile, "Compile", additionalArgs: "-p:DesignTimeBuild=True -p:BuildingInsideVisualStudio=True -p:SkipCompilerExecution=True -p:ProvideCommandLineArgs=True");

			//The assembly should not be compiled
			//AssertDoesNotExist(assembly);
			//Build again, a full build
			Build(projectFile);
			AssertExists(assembly, nonEmpty: true);
		}

		[Fact]
		public void RandomXml()
		{
			SetUp();
			var project = NewProject();
			project.Add(AddFile("MainPage.xaml", "MauiXaml", "<xml></xml>"));
			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);
			Build(projectFile);

			AssertExists(IOPath.Combine(intermediateDirectory, "test.dll"), nonEmpty: true);
			// XAML inflation no longer rewrites IL or produces a compiler stamp.
			AssertDoesNotExist(IOPath.Combine(intermediateDirectory, "XamlC.stamp"));
		}

		// [Fact]
		// public void InvalidXml()
		// {
		// 	SetUp();
		// 	var project = NewProject();
		// 	project.Add(AddFile("MainPage.xaml", "MauiXaml", "notxmlatall"));
		// 	var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
		// 	project.Save(projectFile);
		// 	Assert.Throws<XunitException>(() => Build(projectFile));
		// }

		[Fact]
		public void RandomEmbeddedResource()
		{
			SetUp();
			var project = NewProject();
			project.Add(AddFile("MainPage.xaml", "MauiXaml", Xaml.MainPage));
			project.Add(AddFile("MainPage.txt", "EmbeddedResource", "notxmlatall"));
			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);
			Build(projectFile);

			AssertExists(IOPath.Combine(intermediateDirectory, "test.dll"), nonEmpty: true);
			AssertDoesNotExist(IOPath.Combine(intermediateDirectory, "MainPage.txt.g.cs"));
			// XAML inflation no longer rewrites IL or produces a compiler stamp.
			AssertDoesNotExist(IOPath.Combine(intermediateDirectory, "XamlC.stamp"));
		}

		[Fact]
		public void NoXamlFiles()
		{
			SetUp();
			var project = NewProject();
			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);
			var log = Build(projectFile, verbosity: "diagnostic");
			Assert.False(log.Contains("Building target \"XamlC\"", StringComparison.Ordinal), "The removed XamlC target must not run.");
		}

		[Fact]
		public void RuntimeInflatorKeepsXamlResources()
		{
			SetUp();
			var project = NewProject();
			project.Add(AddFile("MainPage.xaml", "MauiXaml", Xaml.MainPage));
			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);
			Build(projectFile, additionalArgs: "-p:MauiXamlInflator=Runtime -p:WarningsNotAsErrors=MAUI1001");

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);
			Assert.Contains("test.MainPage.xaml", GetResourceNames(testDll));
			AssertDoesNotExist(IOPath.Combine(intermediateDirectory, "XamlC.stamp"));
		}

		[Theory]
		[InlineData(false, "XamlC")]
		[InlineData(false, "xAmLc")]
		[InlineData(false, "Runtime;XamlC")]
		[InlineData(false, "SourceGen,xamlc")]
		[InlineData(true, "XamlC")]
		[InlineData(true, "xAmLc")]
		[InlineData(true, "Runtime;XamlC")]
		[InlineData(true, "SourceGen,xamlc")]
		public void RemovedInflatorIsRejected(bool perFile, string inflator)
		{
			SetUp();
			var project = NewInflatorProject(perFile, inflator);
			var projectFile = IOPath.Combine(tempDirectory, "test.proj");
			project.Save(projectFile);

			var log = Build(projectFile, "_MauiXamlComputeInflator", shouldSucceed: false, command: "msbuild");

			Assert.Contains("MAUI1004", log, StringComparison.Ordinal);
			Assert.Contains("removed in .NET 12", log, StringComparison.Ordinal);
		}

		[Theory]
		[InlineData(false, "Runtime", 1, 0)]
		[InlineData(false, "SourceGen", 0, 1)]
		[InlineData(false, "Runtime;SourceGen", 1, 1)]
		[InlineData(true, "Runtime", 1, 0)]
		[InlineData(true, "SourceGen", 0, 1)]
		[InlineData(true, "Runtime;SourceGen", 1, 1)]
		public void SupportedInflatorsAreSelected(bool perFile, string inflator, int runtimeCount, int sourceGenCount)
		{
			SetUp();
			var project = NewInflatorProject(perFile, inflator);
			var target = NewElement("Target").WithAttribute("Name", "ReportInflators")
				.WithAttribute("DependsOnTargets", "_MauiXamlComputeInflator");
			target.Add(NewElement("Message").WithAttribute("Importance", "high")
				.WithAttribute("Text", "Runtime items: @(_MauiXaml_RT->Count()); SourceGen items: @(_MauiXaml_SG->Count())"));
			project.Add(target);
			var projectFile = IOPath.Combine(tempDirectory, "test.proj");
			project.Save(projectFile);

			var log = Build(projectFile, "ReportInflators", command: "msbuild");

			Assert.Contains($"Runtime items: {runtimeCount}; SourceGen items: {sourceGenCount}", log, StringComparison.Ordinal);
		}

		XElement NewInflatorProject(bool perFile, string inflator)
		{
			var project = NewElement("Project");
			var propertyGroup = NewElement("PropertyGroup");
			if (!perFile)
				propertyGroup.Add(NewElement("MauiXamlInflator").WithValue(inflator));
			project.Add(propertyGroup);
			var files = AddFile("MainPage.xaml", "MauiXaml", Xaml.MainPage);
			if (perFile)
				files.Elements().Single().SetAttributeValue("Inflator", inflator);
			project.Add(files);
			AddControlsTargetsImport(project);
			return project;
		}

		/// <summary>
		/// Tests that the SingleProject Before targets respect custom CodesignEntitlements properties
		/// </summary>
		[Fact]
		public void SingleProject_CodesignEntitlementsRespected()
		{
			SetUp();
			// Create a minimal project for property evaluation testing only
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");

			// Add PropertyGroup with test properties
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));

			// Test scenario 1: Custom CodesignEntitlements should be preserved
			propertyGroup.Add(NewElement("CodesignEntitlements").WithValue("Custom\\Entitlements.plist"));
			propertyGroup.Add(NewElement("iOSProjectFolder").WithValue("Platforms\\iOS\\"));
			propertyGroup.Add(NewElement("MacCatalystProjectFolder").WithValue("Platforms\\MacCatalyst\\"));
			project.Add(propertyGroup);

			// Add import for the SingleProject Before targets we're testing
			var targetsPath = AssemblyInfoTests.GetFilePathFromRoot(IOPath.Combine("src", "Controls", "src", "Build.Tasks", "nuget", "buildTransitive", "netstandard2.0", "Microsoft.Maui.Controls.SingleProject.Before.targets"));
			var import = NewElement("Import")
				.WithAttribute("Project", targetsPath);
			project.Add(import);

			// Create the entitlements files
			project.Add(AddFile("Platforms\\iOS\\Entitlements.plist", "None", "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<plist version=\"1.0\"><dict></dict></plist>"));
			project.Add(AddFile("Custom\\Entitlements.plist", "None", "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<plist version=\"1.0\"><dict></dict></plist>"));

			// Add a target to output the CodesignEntitlements property value for verification
			var target = NewElement("Target").WithAttribute("Name", "TestCodesignEntitlements");
			target.Add(NewElement("Message")
				.WithAttribute("Text", "CodesignEntitlements = $(CodesignEntitlements)")
				.WithAttribute("Importance", "high"));
			project.Add(target);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			// Build the test target to see property evaluation
			var log = Build(projectFile, target: "TestCodesignEntitlements", verbosity: "normal");

			// Verify the custom CodesignEntitlements property is preserved
			Assert.True(log.Contains("CodesignEntitlements = Custom/Entitlements.plist", StringComparison.Ordinal) ||
						  log.Contains("CodesignEntitlements = Custom\\Entitlements.plist", StringComparison.Ordinal),
				"Custom CodesignEntitlements property should be preserved and not overridden by default Entitlements.plist");
		}

		/// <summary>
		/// Regression test for https://github.com/dotnet/maui/issues/36951.
		///
		/// MauiXaml had no ExcludeFromCurrentConfiguration gating like Compile does, so every
		/// platform's *.xaml under Platforms/&lt;Platform&gt; stayed in MauiXaml (and therefore in
		/// the XAML SourceGen's AdditionalFiles) for every inner build/TFM. Files reusing the same
		/// x:Class across platform folders (a standard per-platform pattern) produced duplicate
		/// InitializeComponent/attribute definitions (CS0579/CS0111).
		///
		/// After the fix, only the active platform's MauiXaml items (plus shared ones outside any
		/// Platforms/ sub-folder) should survive _MauiRemovePlatformCompileItems.
		/// </summary>
		[Theory]
		[InlineData("android", "Android")]
		[InlineData("ios", "iOS")]
		[InlineData("maccatalyst", "MacCatalyst")]
		public void SingleProject_RemovePlatformCompileItems_RetainsActivePlatformMauiXaml(
			string targetPlatformIdentifier, string activePlatformFolder)
		{
			var allFolders = new[] { "Android", "iOS", "MacCatalyst" };
			var log = BuildMauiXamlFilterProject(targetPlatformIdentifier, allFolders);
			var itemsLine = GetNormalizedMauiXamlItemsLine(log);

			Assert.Contains("SharedPage.xaml", itemsLine, StringComparison.OrdinalIgnoreCase);
			Assert.Contains($"Platforms/{activePlatformFolder}/TestPage.xaml", itemsLine, StringComparison.OrdinalIgnoreCase);

			foreach (var folder in allFolders.Where(f => !string.Equals(f, activePlatformFolder, StringComparison.OrdinalIgnoreCase)))
				Assert.DoesNotContain($"Platforms/{folder}/TestPage.xaml", itemsLine, StringComparison.OrdinalIgnoreCase);
		}

		/// <summary>
		/// Builds a minimal project that exercises _MauiRemovePlatformCompileItems and returns
		/// the MSBuild log. Placeholder XAML files are written under Platforms/&lt;folder&gt;/ so
		/// the glob in the filter target resolves them. TargetPlatformIdentifier is injected via a
		/// BeforeTargets target rather than a PropertyGroup so MSBuild does not attempt workload
		/// resolution at evaluation time (which fails with NETSDK1147 on clean CI agents).
		/// </summary>
		string BuildMauiXamlFilterProject(string targetPlatformIdentifier, string[] platformFolders)
		{
			SetUp();

			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");

			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			propertyGroup.Add(NewElement("EnableDefaultCompileItems").WithValue("false"));
			propertyGroup.Add(NewElement("EnableDefaultEmbeddedResourceItems").WithValue("false"));
			project.Add(propertyGroup);

			// Set TargetPlatformIdentifier inside a target, not in PropertyGroup.
			// Setting it during evaluation triggers SDK workload resolution and fails with
			// NETSDK1147 on clean CI agents. The filter target reads the property at execution
			// time, so injecting it via BeforeTargets is equivalent.
			var setPlatformTarget = NewElement("Target")
				.WithAttribute("Name", "_TestSetPlatformIdentifier")
				.WithAttribute("BeforeTargets", "_MauiRemovePlatformCompileItems");
			var innerPg = NewElement("PropertyGroup");
			innerPg.Add(NewElement("TargetPlatformIdentifier").WithValue(targetPlatformIdentifier));
			setPlatformTarget.Add(innerPg);
			project.Add(setPlatformTarget);

			var beforeTargetsPath = AssemblyInfoTests.GetFilePathFromRoot(IOPath.Combine(
				"src", "Controls", "src", "Build.Tasks", "nuget", "buildTransitive", "netstandard2.0",
				"Microsoft.Maui.Controls.SingleProject.Before.targets"));
			project.Add(NewElement("Import").WithAttribute("Project", beforeTargetsPath));

			// Write placeholder files so the glob in _MauiXamlToRemove resolves them.
			// File content is irrelevant — the filter only cares about paths.
			var xamlItems = NewElement("ItemGroup");
			foreach (var folder in platformFolders)
			{
				var relativePath = IOPath.Combine("Platforms", folder, "TestPage.xaml");
				WriteFile(relativePath, "<x/>");
				xamlItems.Add(NewElement("MauiXaml").WithAttribute("Include", relativePath));
			}
			WriteFile("SharedPage.xaml", "<x/>");
			xamlItems.Add(NewElement("MauiXaml").WithAttribute("Include", "SharedPage.xaml"));
			project.Add(xamlItems);

			var targetsPath = AssemblyInfoTests.GetFilePathFromRoot(IOPath.Combine(
				"src", "Controls", "src", "Build.Tasks", "nuget", "buildTransitive", "netstandard2.0",
				"Microsoft.Maui.Controls.SingleProject.targets"));
			project.Add(NewElement("Import").WithAttribute("Project", targetsPath));

			// Emit surviving MauiXaml item identities to the log for assertions.
			var dumpTarget = NewElement("Target")
				.WithAttribute("Name", "_TestDumpMauiXamlItems")
				.WithAttribute("AfterTargets", "_MauiRemovePlatformCompileItems");
			dumpTarget.Add(NewElement("Message")
				.WithAttribute("Importance", "high")
				.WithAttribute("Text", "MAUIXAML_ITEMS: @(MauiXaml->'%(Identity)', '|')"));
			project.Add(dumpTarget);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			// Run the filter target directly. BeforeTargets will inject TargetPlatformIdentifier
			// first, and AfterTargets will fire the dump after — no full compilation needed.
			return Build(projectFile, target: "_MauiRemovePlatformCompileItems");
		}

		/// <summary>
		/// Tests that the SingleProject Before targets use default Entitlements.plist when no custom CodesignEntitlements is set
		/// </summary>
		[Fact]
		public void SingleProject_DefaultEntitlementsUsedWhenNoCustomSet()
		{
			SetUp();
			// Create a minimal project for property evaluation testing only
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");

			// Add PropertyGroup with test properties - NO CodesignEntitlements set
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			propertyGroup.Add(NewElement("iOSProjectFolder").WithValue("Platforms\\iOS\\"));
			propertyGroup.Add(NewElement("MacCatalystProjectFolder").WithValue("Platforms\\MacCatalyst\\"));
			// Simulate the iOS platform for testing purposes
			propertyGroup.Add(NewElement("_TestiOSCondition").WithValue("true"));
			project.Add(propertyGroup);

			// Add import for the SingleProject Before targets we're testing
			var targetsPath = AssemblyInfoTests.GetFilePathFromRoot(IOPath.Combine("src", "Controls", "src", "Build.Tasks", "nuget", "buildTransitive", "netstandard2.0", "Microsoft.Maui.Controls.SingleProject.Before.targets"));
			var import = NewElement("Import")
				.WithAttribute("Project", targetsPath);
			project.Add(import);

			// Create the default entitlements file
			project.Add(AddFile("Platforms\\iOS\\Entitlements.plist", "None", "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<plist version=\"1.0\"><dict></dict></plist>"));

			// Add a PropertyGroup that simulates the iOS condition for testing
			var testConditionGroup = NewElement("PropertyGroup").WithAttribute("Condition", " '$(SingleProject)' == 'true' and '$(TFMTestiOSCondition)' == 'true' ");
			testConditionGroup.Add(NewElement("CodesignEntitlements")
				.WithAttribute("Condition", " '$(CodesignEntitlements)' == '' and Exists('$(iOSProjectFolder)Entitlements.plist') ")
				.WithValue("$(iOSProjectFolder)Entitlements.plist"));
			project.Add(testConditionGroup);

			// Add a target to output the CodesignEntitlements property value for verification
			var target = NewElement("Target").WithAttribute("Name", "TestCodesignEntitlements");
			target.Add(NewElement("Message")
				.WithAttribute("Text", "CodesignEntitlements = $(CodesignEntitlements)")
				.WithAttribute("Importance", "high"));
			project.Add(target);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			// Build the test target to see property evaluation - enable the test condition
			var log = Build(projectFile, target: "TestCodesignEntitlements", verbosity: "normal", additionalArgs: "-p:TFMTestiOSCondition=true");

			// Verify the default CodesignEntitlements property is used
			Assert.True(log.Contains("CodesignEntitlements = Platforms/iOS/Entitlements.plist", StringComparison.Ordinal) ||
						  log.Contains("CodesignEntitlements = Platforms\\iOS\\Entitlements.plist", StringComparison.Ordinal),
				"Default Entitlements.plist should be used when no custom CodesignEntitlements is set");
		}

		// These tests exercise the data-driven MauiPlatformSpecificFolder compile
		// selection contract: recognized TargetPlatformIdentifier(s) matching, shared
		// folders, backward-compatible singular metadata, condition-gated folders, and
		// the neutral-TFM backend activation added for external backends (Part of
		// #35021 / Part of #36650). They build a minimal SingleProject csproj that
		// imports the real SingleProject Before/After targets so the actual shipping
		// logic is under test rather than a copy.

		[Theory]
		[InlineData("ios", "ios;maccatalyst", true)]
		[InlineData("maccatalyst", "ios;maccatalyst", true)]
		[InlineData("android", "ios;maccatalyst", false)]
		[InlineData("ios", "ios; maccatalyst", true)]
		[InlineData("maccatalyst", "ios; maccatalyst", true)]
		[InlineData("android", "ios; maccatalyst", false)]
		// Tab and mixed whitespace in the list — see Regex.Replace(\s+, '') in
		// _MauiCollectPlatformSpecificCompileItems. ASCII-space-only stripping
		// (.Replace(' ', '')) would silently miss these and break shared folders.
		[InlineData("ios", "ios;\tmaccatalyst", true)]
		[InlineData("maccatalyst", "ios;\tmaccatalyst", true)]
		[InlineData("ios", "ios; \t maccatalyst", true)]
		[InlineData("maccatalyst", "ios; \t maccatalyst", true)]
		public void SingleProject_SharedPlatformFolderMappingsAreRespected(string targetPlatformIdentifier, string targetPlatformIdentifiers, bool shouldIncludeAppleSharedFile)
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			var customMappings = NewElement("ItemGroup");
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", "Platforms\\Apple\\")
				.WithAttribute("TargetPlatformIdentifiers", targetPlatformIdentifiers));
			project.Add(customMappings);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ""ok"";
}");

			WriteFile("Platforms\\Apple\\AppleSharedMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class AppleSharedMarker
{
	public static string Value => ""Apple"";
}");

			AddSingleProjectTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			Build(projectFile, additionalArgs: $"-p:_SingleProjectTestTargetPlatformIdentifier={targetPlatformIdentifier}");

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);

			if (shouldIncludeAppleSharedFile)
				AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.AppleSharedMarker");
			else
				AssertTypeDoesNotExist(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.AppleSharedMarker");
		}

		// Regression test: a user-supplied folder declared without a trailing slash
		// must NOT match sibling folders sharing a common prefix. Without
		// EnsureTrailingSlash() in _MauiCollectPlatformSpecificCompileItems, the
		// glob "Platforms\Apple**/*.cs" would silently include AppleX/AppleLegacy.
		[Theory]
		[InlineData("Platforms\\Apple", "ios")]
		[InlineData("Platforms\\Apple\\", "ios")]
		[InlineData("Platforms\\Apple", "maccatalyst")]
		[InlineData("Platforms\\Apple\\", "maccatalyst")]
		public void SingleProject_PlatformFolderWithoutTrailingSlashDoesNotMatchSiblingFolders(string includePath, string targetPlatformIdentifier)
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			var customMappings = NewElement("ItemGroup");
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", includePath)
				.WithAttribute("TargetPlatformIdentifiers", "ios;maccatalyst"));
			project.Add(customMappings);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ""ok"";
}");

			WriteFile("Platforms\\Apple\\AppleSharedMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class AppleSharedMarker
{
	public static string Value => ""Apple"";
}");

			// Sibling folder with a common prefix — must NOT be picked up by the
			// "Apple" mapping regardless of trailing-slash authoring.
			WriteFile("Platforms\\AppleX\\AppleXMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class AppleXMarker
{
	public static string Value => ""AppleX"";
}");

			AddSingleProjectTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			Build(projectFile, additionalArgs: $"-p:_SingleProjectTestTargetPlatformIdentifier={targetPlatformIdentifier}");

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);
			AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.AppleSharedMarker");
			AssertTypeDoesNotExist(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.AppleXMarker");
		}

		// Non-platform builds (TargetPlatformIdentifier empty, e.g. design-time
		// or netstandard TFM) must keep removing platform folders that declare a
		// non-empty TargetPlatformIdentifiers. An unconditioned shared folder with
		// empty TargetPlatformIdentifiers and no authored ActivationValue must still
		// participate — locks in the legacy "empty TPI + empty ActivationValue =
		// always include" branch of _MauiCollectPlatformSpecificCompileItems.
		// (Genuine item-Condition gating — where the mapping carries its own Condition —
		// is covered separately by
		// SingleProject_ConditionGatedFolderParticipatesOnlyWhenConditionIsTrue.)
		[Fact]
		public void SingleProject_NonPlatformBuildExcludesPlatformSpecificFoldersButKeepsSharedFolder()
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			var customMappings = NewElement("ItemGroup");
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", "Platforms\\Apple\\")
				.WithAttribute("TargetPlatformIdentifiers", "ios;maccatalyst"));
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", "Platforms\\Shared\\"));
			project.Add(customMappings);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ""ok"";
}");

			WriteFile("Platforms\\Apple\\AppleSharedMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class AppleSharedMarker
{
	public static string Value => ""Apple"";
}");

			WriteFile("Platforms\\Shared\\SharedMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class SharedMarker
{
	public static string Value => ""Shared"";
}");

			AddSingleProjectTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			// No -p:_SingleProjectTestTargetPlatformIdentifier — simulates the
			// non-platform TFM / design-time evaluation scenario.
			Build(projectFile);

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);
			AssertTypeDoesNotExist(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.AppleSharedMarker");
			AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.SharedMarker");
		}

		// A bare ActivationValue that expands to empty during project evaluation is
		// indistinguishable from a legacy shared-folder mapping by the time the
		// normalization target runs. Preserve that compatibility behavior on neutral
		// and recognized TFMs; conditional backends must also declare an
		// ActivationProperty or BackendIdentity so malformed metadata fails closed.
		[Theory]
		[InlineData("")]
		[InlineData("ios")]
		public void SingleProject_BareUnresolvedActivationValueUsesLegacySharedFolderBehavior(string targetPlatformIdentifier)
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			var customMappings = NewElement("ItemGroup");
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", "Platforms\\BareUnresolved\\")
				.WithAttribute("ActivationValue", "$(SomeUnsetProperty)"));
			project.Add(customMappings);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ""ok"";
}");

			WriteFile("Platforms\\BareUnresolved\\BareUnresolvedMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class BareUnresolvedMarker
{
	public static string Value => ""BareUnresolved"";
}");

			AddSingleProjectTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			var args = string.IsNullOrEmpty(targetPlatformIdentifier)
				? ""
				: $"-p:_SingleProjectTestTargetPlatformIdentifier={targetPlatformIdentifier}";
			Build(projectFile, additionalArgs: args);

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);
			AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.BareUnresolvedMarker");
		}

		// Authored activation metadata that normalizes to empty is invalid backend
		// configuration, not a legacy shared folder. Fail closed on neutral and
		// recognized TFMs so backend-only sources cannot leak into every inner build.
		[Theory]
		[InlineData("")]
		[InlineData("ios")]
		public void SingleProject_WhitespaceActivationValueIsExcluded(string targetPlatformIdentifier)
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			var customMappings = NewElement("ItemGroup");
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", "Platforms\\Whitespace\\")
				.WithAttribute("ActivationValue", "   "));
			project.Add(customMappings);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ""ok"";
}");

			WriteFile("Platforms\\Whitespace\\WhitespaceMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class WhitespaceMarker
{
	public static string Value => ""Whitespace"";
}");

			AddSingleProjectTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			var args = string.IsNullOrEmpty(targetPlatformIdentifier)
				? ""
				: $"-p:_SingleProjectTestTargetPlatformIdentifier={targetPlatformIdentifier}";
			Build(projectFile, additionalArgs: args);

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);
			AssertTypeDoesNotExist(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.WhitespaceMarker");
		}

		// An authored activation property whose value expands to empty is malformed
		// backend metadata, not a legacy shared-folder mapping. Fail closed on both
		// neutral and recognized TFMs instead of leaking its sources into every build.
		[Theory]
		[InlineData("")]
		[InlineData("ios")]
		public void SingleProject_UnresolvedActivationValueWithBackendMetadataIsExcluded(string targetPlatformIdentifier)
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			var customMappings = NewElement("ItemGroup");
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", "Platforms\\Unresolved\\")
				.WithAttribute("ActivationProperty", "MyBackendSwitch")
				.WithAttribute("ActivationValue", "$(SomeUnsetProperty)"));
			project.Add(customMappings);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ""ok"";
}");

			WriteFile("Platforms\\Unresolved\\UnresolvedMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class UnresolvedMarker
{
	public static string Value => ""Unresolved"";
}");

			AddSingleProjectTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			var args = string.IsNullOrEmpty(targetPlatformIdentifier)
				? ""
				: $"-p:_SingleProjectTestTargetPlatformIdentifier={targetPlatformIdentifier}";
			Build(projectFile, additionalArgs: args);

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);
			AssertTypeDoesNotExist(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.UnresolvedMarker");
		}

		// Genuine item-Condition gating: a MauiPlatformSpecificFolder mapping may
		// carry its own MSBuild item Condition that decides participation at
		// evaluation time. When the Condition is true the item materializes and —
		// declaring neither TargetPlatformIdentifiers nor an ActivationValue — is
		// kept via the "always include" branch of
		// _MauiCollectPlatformSpecificCompileItems, so its Platforms/<Folder>/**/*.cs
		// compile even on a non-platform build. When the Condition is false the item
		// never exists and _MauiRemovePlatformCompileItems strips the folder like any
		// other Platforms/** content. Exercises both branches through the actual
		// shipping SingleProject targets.
		[Theory]
		[InlineData("true", "", true)]
		[InlineData("false", "", false)]
		[InlineData("true", "android", true)]
		[InlineData("false", "android", false)]
		public void SingleProject_ConditionGatedFolderParticipatesOnlyWhenConditionIsTrue(
			string conditionValue,
			string targetPlatformIdentifier,
			bool shouldIncludeConditionalFile)
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			var customMappings = NewElement("ItemGroup");
			// An unconditioned shared folder guarantees @(MauiPlatformSpecificFolder)
			// is non-empty in both branches, so the false case still flows through the
			// collect/remove pipeline rather than short-circuiting on an empty list.
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", "Platforms\\Shared\\"));
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", "Platforms\\Conditional\\")
				.WithAttribute("Condition", " '$(IncludeConditionalBackend)' == 'true' "));
			project.Add(customMappings);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ""ok"";
}");

			WriteFile("Platforms\\Shared\\SharedMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class SharedMarker
{
	public static string Value => ""Shared"";
}");

			WriteFile("Platforms\\Conditional\\ConditionalMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class ConditionalMarker
{
	public static string Value => ""Conditional"";
}");

			AddSingleProjectTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			// Exercise both neutral and recognized-platform builds. The property toggles
			// the mapping's item Condition to true/false, while the unconditioned shared
			// folder must remain included in every case.
			var additionalArgs = $"-p:IncludeConditionalBackend={conditionValue}";
			if (!string.IsNullOrEmpty(targetPlatformIdentifier))
				additionalArgs += $" -p:_SingleProjectTestTargetPlatformIdentifier={targetPlatformIdentifier}";
			Build(projectFile, additionalArgs: additionalArgs);

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);
			// The unconditioned shared folder is always kept regardless of the gate.
			AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.SharedMarker");

			if (shouldIncludeConditionalFile)
				AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.ConditionalMarker");
			else
				AssertTypeDoesNotExist(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.ConditionalMarker");
		}

		// Design-time metadata contract for _MauiUnflipKeptCompileItemMetadata.
		// The blanket <Compile Update> marks every Platforms/** file
		// ExcludeFromCurrentConfiguration=true, and the per-TPI flips only cover the
		// built-in $(<TPI>ProjectFolder) paths. A kept shared folder (empty TPI +
		// empty ActivationValue, so it survives the blanket removal) therefore relies
		// on _MauiUnflipKeptCompileItemMetadata to flip its Compile item back to
		// ExcludeFromCurrentConfiguration=false so Visual Studio does not grey it out.
		// This asserts the actual metadata value on the kept item via a diagnostic
		// Message target that runs after the shipping unflip target on a non-platform
		// (design-time-style) build.
		[Fact]
		public void SingleProject_UnflipKeptCompileItemMetadata_SetsExcludeFromCurrentConfigurationFalseForKeptSharedFolder()
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			var customMappings = NewElement("ItemGroup");
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", "Platforms\\Shared\\"));
			project.Add(customMappings);

			var unrelatedCompileMetadata = NewElement("ItemGroup");
			var unrelatedCompile = NewElement("Compile").WithAttribute("Update", "Entry.cs");
			unrelatedCompile.Add(NewElement("ExcludeFromCurrentConfiguration").WithValue("true"));
			unrelatedCompileMetadata.Add(unrelatedCompile);
			project.Add(unrelatedCompileMetadata);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ""ok"";
}");

			WriteFile("Platforms\\Shared\\SharedMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class SharedMarker
{
	public static string Value => ""Shared"";
}");

			AddSingleProjectTargetsImport(project);

			// Diagnostic target: after the shipping unflip target runs, emit the
			// ExcludeFromCurrentConfiguration metadata for each surviving Compile item
			// (one Message per item via cross-item batching) so the test can assert the
			// kept shared file was flipped back to false.
			var dumpTarget = NewElement("Target")
				.WithAttribute("Name", "_TestDumpExcludeFromCurrentConfiguration")
				.WithAttribute("AfterTargets", "_MauiUnflipKeptCompileItemMetadata");
			dumpTarget.Add(NewElement("Message")
				.WithAttribute("Importance", "high")
				.WithAttribute("Condition", " '%(Compile.Identity)' != '' ")
				.WithAttribute("Text", "COMPILE_META: %(Compile.Identity)|ExcludeFromCurrentConfiguration=%(Compile.ExcludeFromCurrentConfiguration)"));
			project.Add(dumpTarget);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			// Non-platform build (no _SingleProjectTestTargetPlatformIdentifier) mirrors
			// the design-time evaluation where the IDE would otherwise grey out the file.
			var log = Build(projectFile);

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);
			AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.SharedMarker");

			// The kept shared file must carry ExcludeFromCurrentConfiguration=false; the
			// pipe format keeps the identity (which may use either path separator) and
			// the metadata on the same emitted line.
			Assert.True(
				log.Contains("SharedMarker.cs|ExcludeFromCurrentConfiguration=false", StringComparison.OrdinalIgnoreCase),
				"_MauiUnflipKeptCompileItemMetadata should flip ExcludeFromCurrentConfiguration back to false " +
				"on the kept shared folder's Compile item. Build log:\n" + log);
			Assert.True(
				log.Contains("Entry.cs|ExcludeFromCurrentConfiguration=true", StringComparison.OrdinalIgnoreCase),
				"_MauiUnflipKeptCompileItemMetadata must preserve unrelated Compile metadata. Build log:\n" + log);
		}

		[Fact]
		public void SingleProject_UnflipKeptCompileItemMetadata_PreservesAlreadyActiveCompileItemOrder()
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			propertyGroup.Add(NewElement("EnableDefaultCompileItems").WithValue("false"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			var compileItems = NewElement("ItemGroup");
			compileItems.Add(NewElement("Compile").WithAttribute("Include", "Before.cs"));
			var activePlatformCompile = NewElement("Compile").WithAttribute("Include", "Platforms\\Windows\\WindowsMarker.cs");
			activePlatformCompile.Add(NewElement("ExcludeFromCurrentConfiguration").WithValue("false"));
			compileItems.Add(activePlatformCompile);
			compileItems.Add(NewElement("Compile").WithAttribute("Include", "After.cs"));
			project.Add(compileItems);

			WriteFile("Before.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Before
{
	public static string Value => ""Before"";
}");

			WriteFile("Platforms\\Windows\\WindowsMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class WindowsMarker
{
	public static string Value => ""Windows"";
}");

			WriteFile("After.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class After
{
	public static string Value => ""After"";
}");

			AddSingleProjectTargetsImport(project);

			// The synthetic TPI is assigned during target execution, after the
			// evaluation-time built-in folder metadata flips have already run.
			// Model the resulting active-platform metadata before the shipping
			// unflip target so this test covers its ordering behavior.
			var markActivePlatformItemTarget = NewElement("Target")
				.WithAttribute("Name", "_TestMarkActivePlatformCompile")
				.WithAttribute("AfterTargets", "_MauiRemovePlatformCompileItems")
				.WithAttribute("BeforeTargets", "_MauiUnflipKeptCompileItemMetadata");
			var markActivePlatformItemGroup = NewElement("ItemGroup");
			var markActivePlatformCompile = NewElement("Compile")
				.WithAttribute("Update", "Platforms\\Windows\\WindowsMarker.cs");
			markActivePlatformCompile.Add(NewElement("ExcludeFromCurrentConfiguration").WithValue("false"));
			markActivePlatformItemGroup.Add(markActivePlatformCompile);
			markActivePlatformItemTarget.Add(markActivePlatformItemGroup);
			project.Add(markActivePlatformItemTarget);

			var dumpTarget = NewElement("Target")
				.WithAttribute("Name", "_TestDumpCompileOrder")
				.WithAttribute("AfterTargets", "_MauiUnflipKeptCompileItemMetadata");
			dumpTarget.Add(NewElement("Message")
				.WithAttribute("Importance", "high")
				.WithAttribute("Text", "COMPILE_ORDER: @(Compile->'%(Filename)', '|')"));
			project.Add(dumpTarget);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			var log = Build(projectFile, additionalArgs: "-p:_SingleProjectTestTargetPlatformIdentifier=windows");

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);
			AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.Before");
			AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.WindowsMarker");
			AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.After");
			Assert.Contains(
				"COMPILE_ORDER: Before|WindowsMarker|After",
				log,
				StringComparison.OrdinalIgnoreCase);
		}

		[Fact]
		public void SingleProject_RemovePlatformCompileItems_RemovesOnlyCompileItemsMarkedExcluded()
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			propertyGroup.Add(NewElement("EnableDefaultCompileItems").WithValue("false"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			var compileItems = NewElement("ItemGroup");
			compileItems.Add(NewElement("Compile").WithAttribute("Include", "Platforms\\ExternalFalse\\ExplicitFalseMarker.cs"));
			compileItems.Add(NewElement("Compile").WithAttribute("Include", "Platforms\\ExternalTrue\\ExcludedMarker.cs"));
			project.Add(compileItems);

			WriteFile("Platforms\\ExternalFalse\\ExplicitFalseMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class ExplicitFalseMarker
{
	public static string Value => ""False"";
}");

			WriteFile("Platforms\\ExternalTrue\\ExcludedMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class ExcludedMarker
{
	public static string Value => ""True"";
}");

			AddSingleProjectTargetsImport(project);

			// Model a downstream SDK target that explicitly keeps one physical Platforms/**
			// Compile item without registering a folder allow-list.
			var downstreamCompileTarget = NewElement("Target")
				.WithAttribute("Name", "_TestMarkCompileIncluded")
				.WithAttribute("BeforeTargets", "_MauiRemovePlatformCompileItems");
			var downstreamCompileMetadata = NewElement("ItemGroup");
			downstreamCompileMetadata.Add(NewElement("Compile")
				.WithAttribute("Remove", "Platforms\\ExternalFalse\\ExplicitFalseMarker.cs"));
			var explicitlyIncludedCompile = NewElement("Compile")
				.WithAttribute("Include", "Platforms\\ExternalFalse\\ExplicitFalseMarker.cs");
			explicitlyIncludedCompile.Add(NewElement("ExcludeFromCurrentConfiguration").WithValue("false"));
			explicitlyIncludedCompile.Add(NewElement("TestMetadata").WithValue("preserved"));
			downstreamCompileMetadata.Add(explicitlyIncludedCompile);
			downstreamCompileTarget.Add(downstreamCompileMetadata);
			project.Add(downstreamCompileTarget);

			var dumpTarget = NewElement("Target")
				.WithAttribute("Name", "_TestDumpCompileItems")
				.WithAttribute("AfterTargets", "_MauiRemovePlatformCompileItems");
			var dumpItems = NewElement("ItemGroup");
			dumpItems.Add(NewElement("_TestKeptCompile")
				.WithAttribute("Include", "@(Compile)")
				.WithAttribute("Condition", " '%(Compile.Filename)' == 'ExplicitFalseMarker' "));
			dumpTarget.Add(dumpItems);
			dumpTarget.Add(NewElement("Message")
				.WithAttribute("Importance", "high")
				.WithAttribute("Text", "COMPILE_ITEMS: @(Compile->'%(Filename)', '|')"));
			dumpTarget.Add(NewElement("Message")
				.WithAttribute("Importance", "high")
				.WithAttribute("Condition", " '%(Compile.Filename)' == 'ExplicitFalseMarker' ")
				.WithAttribute("Text", "KEEP_META: %(Compile.ExcludeFromCurrentConfiguration)|%(Compile.TestMetadata)"));
			dumpTarget.Add(NewElement("Message")
				.WithAttribute("Importance", "high")
				.WithAttribute("Text", "KEEP_COUNT: @(_TestKeptCompile->Count())"));
			project.Add(dumpTarget);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			var log = Build(projectFile);

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);
			AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.ExplicitFalseMarker");
			AssertTypeDoesNotExist(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.ExcludedMarker");
			Assert.Contains("COMPILE_ITEMS: ExplicitFalseMarker", log, StringComparison.OrdinalIgnoreCase);
			Assert.Contains("KEEP_META: false|preserved", log, StringComparison.OrdinalIgnoreCase);
			Assert.Contains("KEEP_COUNT: 1", log, StringComparison.OrdinalIgnoreCase);
		}

		[Fact]
		public void SingleProject_RemovePlatformCompileItems_MatchesAbsoluteCompilePath()
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			propertyGroup.Add(NewElement("EnableDefaultCompileItems").WithValue("false"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ""Entry"";
}");

			WriteFile("Platforms\\Absolute\\AbsoluteMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class AbsoluteMarker
{
	public static string Value => ""Absolute"";
}");

			var compileItems = NewElement("ItemGroup");
			compileItems.Add(NewElement("Compile").WithAttribute("Include", "Entry.cs"));
			var absolutePlatformCompile = NewElement("Compile")
				.WithAttribute("Include", IOPath.Combine(tempDirectory, "Platforms", "Absolute", "AbsoluteMarker.cs"));
			absolutePlatformCompile.Add(NewElement("ExcludeFromCurrentConfiguration").WithValue("true"));
			compileItems.Add(absolutePlatformCompile);
			project.Add(compileItems);

			AddSingleProjectTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			Build(projectFile);

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);
			AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.Entry");
			AssertTypeDoesNotExist(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.AbsoluteMarker");
		}

		// Backward compatibility: a folder that declares only the legacy singular
		// TargetPlatformIdentifier metadata must continue to match exactly that TPI.
		[Theory]
		[InlineData("ios", true)]
		[InlineData("maccatalyst", false)]
		[InlineData("android", false)]
		public void SingleProject_SingularPlatformFolderMetadataRemainsBackwardCompatible(string targetPlatformIdentifier, bool shouldIncludeLegacyFile)
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			var customMappings = NewElement("ItemGroup");
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", "Platforms\\LegacyiOS\\")
				.WithAttribute("TargetPlatformIdentifier", "ios"));
			project.Add(customMappings);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ""ok"";
}");

			WriteFile("Platforms\\LegacyiOS\\LegacyIosMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class LegacyIosMarker
{
	public static string Value => ""LegacyiOS"";
}");

			AddSingleProjectTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			Build(projectFile, additionalArgs: $"-p:_SingleProjectTestTargetPlatformIdentifier={targetPlatformIdentifier}");

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);

			if (shouldIncludeLegacyFile)
				AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.LegacyIosMarker");
			else
				AssertTypeDoesNotExist(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.LegacyIosMarker");
		}

		[Fact]
		public void SingleProject_BuiltInPlatformFoldersCanBeExtended()
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			// Real users author this as a Target rather than an inline ItemGroup.
			// In a normal SDK-style csproj, the user's project body is evaluated
			// before NuGet imports the SingleProject SDK targets, so an inline
			// <MauiPlatformSpecificFolder Update="$(iOSProjectFolder)" .../> would
			// silently no-op: $(iOSProjectFolder) is empty at evaluation time and
			// the built-in items don't exist yet. Hooking _MauiNormalizePlatformSpecificFolders
			// guarantees the Update runs after the SDK has populated both the
			// built-in items and $(iOSProjectFolder).
			var extendTarget = NewElement("Target")
				.WithAttribute("Name", "MauiExtendIosToMacCatalyst")
				.WithAttribute("BeforeTargets", "_MauiNormalizePlatformSpecificFolders");
			var extendItemGroup = NewElement("ItemGroup");
			var update = NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Update", "$(iOSProjectFolder)");
			update.Add(NewElement("TargetPlatformIdentifiers").WithValue("ios;maccatalyst"));
			extendItemGroup.Add(update);
			extendTarget.Add(extendItemGroup);
			project.Add(extendTarget);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ExtendedIosMarker.Value;
}");

			WriteFile("Platforms\\iOS\\ExtendedIosMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class ExtendedIosMarker
{
	public static string Value => ""SharedWithCatalyst"";
}");

			AddSingleProjectTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			Build(projectFile, additionalArgs: "-p:_SingleProjectTestTargetPlatformIdentifier=maccatalyst");

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);
			AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.ExtendedIosMarker");
		}

		// Non-platform builds (TargetPlatformIdentifier empty, e.g. design-time
		// or netstandard TFM) must keep removing platform folders that declare a
		// non-empty TargetPlatformIdentifiers. Condition-gated folders with empty
		// TargetPlatformIdentifiers must still participate when their condition
		// evaluates to true — locks in the "empty TPI = always include" branch.
		[Fact]
		public void SingleProject_NonPlatformBuildExcludesPlatformSpecificFoldersButKeepsConditionGated()
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			var customMappings = NewElement("ItemGroup");
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", "Platforms\\Apple\\")
				.WithAttribute("TargetPlatformIdentifiers", "ios;maccatalyst"));
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", "Platforms\\Shared\\"));
			project.Add(customMappings);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ""ok"";
}");

			WriteFile("Platforms\\Apple\\AppleSharedMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class AppleSharedMarker
{
	public static string Value => ""Apple"";
}");

			WriteFile("Platforms\\Shared\\SharedMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class SharedMarker
{
	public static string Value => ""Shared"";
}");

			AddSingleProjectTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			// No -p:TargetPlatformIdentifier — simulates the non-platform TFM /
			// design-time evaluation scenario.
			Build(projectFile);

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);
			AssertTypeDoesNotExist(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.AppleSharedMarker");
			AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.SharedMarker");
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SingleProject_ConditionGatedPlatformFoldersCanParticipateWithoutATargetPlatformIdentifier(bool useLinuxFolder)
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			var customMappings = NewElement("ItemGroup");
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", "Platforms\\Linux\\")
				.WithAttribute("Condition", " '$(UseLinuxFolder)' == 'true' "));
			project.Add(customMappings);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ""ok"";
}");

			WriteFile("Platforms\\Linux\\LinuxMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class LinuxMarker
{
	public static string Value => ""Linux"";
}");

			AddSingleProjectTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			Build(projectFile, additionalArgs: $"-p:UseLinuxFolder={useLinuxFolder.ToString().ToLowerInvariant()}");

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);

			if (useLinuxFolder)
				AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.LinuxMarker");
			else
				AssertTypeDoesNotExist(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.LinuxMarker");
		}

		[Theory]
		[InlineData("macos", "", true)]
		[InlineData("", "macos", true)]
		[InlineData("android", "macos", false)]
		[InlineData("", "cocoa", false)]
		public void SingleProject_BackendIdentitySupportsRecognizedAndNeutralActivation(
			string targetPlatformIdentifier,
			string activeBackend,
			bool shouldIncludeMacosFile)
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			var customMappings = NewElement("ItemGroup");
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", "Platforms\\MacOS\\")
				.WithAttribute("TargetPlatformIdentifiers", "macos")
				.WithAttribute("BackendIdentity", "macos"));
			project.Add(customMappings);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ""ok"";
}");

			WriteFile("Platforms\\MacOS\\MacosMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class MacosMarker
{
	public static string Value => ""MacOS"";
}");

			AddSingleProjectTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			var additionalArgs = "";
			if (!string.IsNullOrEmpty(targetPlatformIdentifier))
				additionalArgs += $" -p:_SingleProjectTestTargetPlatformIdentifier={targetPlatformIdentifier}";
			if (!string.IsNullOrEmpty(activeBackend))
				additionalArgs += $" -p:MauiActiveBackend={activeBackend}";
			Build(projectFile, additionalArgs: additionalArgs);

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);

			if (shouldIncludeMacosFile)
				AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.MacosMarker");
			else
				AssertTypeDoesNotExist(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.MacosMarker");
		}

		[Theory]
		[InlineData("android", "Android", true)]
		[InlineData("tizen", "Tizen", false)]
		public void SingleProject_NeutralTfmOnlyActivatesRegisteredBuiltInBackends(
			string activeBackend, string platformFolder, bool shouldIncludeBackendFile)
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ""ok"";
}");

			WriteFile($"Platforms\\{platformFolder}\\BackendMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class BackendMarker
{
	public static string Value => ""Backend"";
}");

			AddSingleProjectTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			Build(projectFile, additionalArgs: $"-p:MauiActiveBackend={activeBackend}");

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);
			if (shouldIncludeBackendFile)
				AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.BackendMarker");
			else
				AssertTypeDoesNotExist(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.BackendMarker");
		}

		// Neutral-TFM activation for out-of-tree backends. On a plain
		// net11.0 inner build no TargetPlatformIdentifier is recognized; a backend
		// declares a stable BackendIdentity and is activated via the well-known
		// MauiActiveBackend selector. Only the activated backend's Platforms/<Backend>
		// files compile; a recognized built-in folder (iOS) stays excluded because
		// its TPI does not match the (empty) neutral TPI.
		[Theory]
		[InlineData("gtk", "Gtk")]
		[InlineData("tizen", "Tizen")]
		public void SingleProject_NeutralTfmActivatesBackendByIdentity(string backendIdentity, string platformFolder)
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			var customMappings = NewElement("ItemGroup");
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", $"Platforms\\{platformFolder}\\")
				.WithAttribute("BackendIdentity", backendIdentity));
			project.Add(customMappings);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ""ok"";
}");

			WriteFile($"Platforms\\{platformFolder}\\BackendMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class BackendMarker
{
	public static string Value => ""Backend"";
}");

			// A built-in recognized folder (iOS) that must NOT come in on a neutral
			// build — proves activation is exclusive to the selected backend.
			WriteFile("Platforms\\iOS\\IosMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class IosMarker
{
	public static string Value => ""iOS"";
}");

			AddSingleProjectTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			// Neutral TFM (no _SingleProjectTestTargetPlatformIdentifier) + backend selector.
			Build(projectFile, additionalArgs: $"-p:MauiActiveBackend={backendIdentity}");

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);
			AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.BackendMarker");
			AssertTypeDoesNotExist(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.IosMarker");
		}

		// The neutral backend selector must not add backend files to a recognized
		// platform inner build. Android remains the only active platform here even
		// when MauiActiveBackend names GTK.
		[Fact]
		public void SingleProject_RecognizedTfmIgnoresNeutralBackendSelector()
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			var customMappings = NewElement("ItemGroup");
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", "Platforms\\Gtk\\")
				.WithAttribute("BackendIdentity", "gtk"));
			project.Add(customMappings);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ""ok"";
}");

			WriteFile("Platforms\\Android\\AndroidMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class AndroidMarker
{
	public static string Value => ""Android"";
}");

			WriteFile("Platforms\\Gtk\\GtkMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class GtkMarker
{
	public static string Value => ""Gtk"";
}");

			AddSingleProjectTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			Build(projectFile, additionalArgs: "-p:_SingleProjectTestTargetPlatformIdentifier=android -p:MauiActiveBackend=gtk");

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);
			AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.AndroidMarker");
			AssertTypeDoesNotExist(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.GtkMarker");
		}

		// A backend that is registered but not selected must be excluded: either
		// MauiActiveBackend names a different backend, or it is unset entirely.
		[Theory]
		[InlineData("cocoa")]
		[InlineData("")]
		public void SingleProject_NonMatchingBackendIsExcludedOnNeutralTfm(string activeBackend)
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			var customMappings = NewElement("ItemGroup");
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", "Platforms\\Gtk\\")
				.WithAttribute("BackendIdentity", "gtk"));
			project.Add(customMappings);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ""ok"";
}");

			WriteFile("Platforms\\Gtk\\GtkMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class GtkMarker
{
	public static string Value => ""Gtk"";
}");

			AddSingleProjectTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			var args = string.IsNullOrEmpty(activeBackend) ? "" : $"-p:MauiActiveBackend={activeBackend}";
			Build(projectFile, additionalArgs: args);

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);
			AssertTypeDoesNotExist(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.GtkMarker");
		}

		// A backend may name a custom activation property instead of the default
		// MauiActiveBackend selector. The folder compiles only when the named
		// property equals the declared ActivationValue.
		[Theory]
		[InlineData("on", true)]
		[InlineData("off", false)]
		[InlineData("", false)]
		public void SingleProject_CustomActivationPropertyAndValueActivateBackend(string switchValue, bool shouldIncludeFooFile)
		{
			SetUp();
			var project = NewElement("Project").WithAttribute("Sdk", "Microsoft.NET.Sdk");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetFramework").WithValue(GetTfm()));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			project.Add(propertyGroup);
			AddMauiReferences(project);
			AddSingleProjectBeforeTargetsImport(project);

			var customMappings = NewElement("ItemGroup");
			customMappings.Add(NewElement("MauiPlatformSpecificFolder")
				.WithAttribute("Include", "Platforms\\Foo\\")
				.WithAttribute("BackendIdentity", "foo")
				.WithAttribute("ActivationProperty", "MyBackendSwitch")
				.WithAttribute("ActivationValue", "on"));
			project.Add(customMappings);

			WriteFile("Entry.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class Entry
{
	public static string Value => ""ok"";
}");

			WriteFile("Platforms\\Foo\\FooMarker.cs", @"
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public static class FooMarker
{
	public static string Value => ""Foo"";
}");

			AddSingleProjectTargetsImport(project);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			var args = string.IsNullOrEmpty(switchValue) ? "" : $"-p:MyBackendSwitch={switchValue}";
			Build(projectFile, additionalArgs: args);

			var testDll = IOPath.Combine(intermediateDirectory, "test.dll");
			AssertExists(testDll, nonEmpty: true);

			if (shouldIncludeFooFile)
				AssertTypeExists(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.FooMarker");
			else
				AssertTypeDoesNotExist(testDll, "Microsoft.Maui.Controls.Xaml.UnitTests.FooMarker");
		}

		[Fact]
		public void HotReloadDiagnostics_PartialTrim_PreservesReflectionContractOnlyWhenEnabled()
		{
			SetUp();

			const string appSource = """
				using System;
				using System.Collections.Generic;
				using System.Linq;
				using System.Reflection;
				using Microsoft.Maui.Controls.Xaml;

				static class Program
				{
					static readonly Dictionary<string, string[]> Properties = new()
					{
						["HotReloadRequestedEventArgs"] = ["UpdatedTypes", "HandledTypes", "Timestamp"],
						["HotReloadAppliedEventArgs"] = ["UpdatedTypes", "InstanceCount", "FromVersion", "ToVersion", "Duration", "Timestamp"],
						["HotReloadErrorEventArgs"] = ["UpdatedType", "Instance", "Exception", "Version", "Timestamp"],
						["HotReloadSkippedEventArgs"] = ["UpdatedTypes", "HandledTypes", "Timestamp"],
					};
					static readonly HashSet<string> Observed = new();
					static Type? _diagnosticsType;

					static int Main(string[] args)
					{
						bool enabled = bool.Parse(args[0]);
						string[] eventNames = ["UpdateRequested", "UpdateApplied", "UpdateFailed", "UpdateSkipped"];

						if (!enabled)
						{
							XamlIncrementalHotReloadHandler.UpdateApplication(Array.Empty<Type>());
							var controls = AppDomain.CurrentDomain.GetAssemblies()
								.FirstOrDefault(assembly => assembly.GetName().Name == "Microsoft.Maui.Controls");
							_diagnosticsType = controls?.GetType("Microsoft.Maui.Controls.Xaml.Diagnostics.HotReloadDiagnostics");
							if (_diagnosticsType is not null &&
								Array.Exists(eventNames, name => _diagnosticsType.GetEvent(name, BindingFlags.Public | BindingFlags.Static) is not null))
							{
								throw new InvalidOperationException("XIHR diagnostics events were preserved while the feature was disabled.");
							}
							return 0;
						}

						var controlsAssembly = Assembly.Load("Microsoft.Maui.Controls");
						_diagnosticsType = controlsAssembly.GetType("Microsoft.Maui.Controls.Xaml.Diagnostics.HotReloadDiagnostics");
						if (_diagnosticsType is null)
							throw new InvalidOperationException("HotReloadDiagnostics was removed.");

						foreach (string eventName in eventNames)
						{
							var eventInfo = _diagnosticsType.GetEvent(eventName, BindingFlags.Public | BindingFlags.Static)
								?? throw new InvalidOperationException($"Event {eventName} was removed.");
							var handlerType = eventInfo.EventHandlerType
								?? throw new InvalidOperationException($"Event {eventName} has no handler type.");
							var argsType = handlerType.GetGenericArguments()[0];
							var observer = typeof(Program).GetMethod(nameof(Observe), BindingFlags.NonPublic | BindingFlags.Static)!
								.MakeGenericMethod(argsType);
							eventInfo.AddEventHandler(null, Delegate.CreateDelegate(handlerType, observer));
						}

						XamlIncrementalHotReloadHandler.UpdateApplication(Array.Empty<Type>());
						Invoke("OnUpdateApplied", [Array.Empty<Type>(), 2, 1, 2, TimeSpan.FromMilliseconds(5), null]);
						Invoke("OnUpdateFailed", [typeof(string), new object(), new InvalidOperationException("fixture"), 2]);

						if (!Observed.SetEquals(Properties.Keys))
							throw new InvalidOperationException($"Expected all four event args to be read; observed: {string.Join(", ", Observed)}.");

						return 0;
					}

					static void Observe<TArgs>(object? sender, TArgs args) where TArgs : EventArgs
					{
						foreach (string propertyName in Properties[typeof(TArgs).Name])
						{
							var property = typeof(TArgs).GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)
								?? throw new InvalidOperationException($"Property {propertyName} was removed from {typeof(TArgs).Name}.");
							_ = property.GetValue(args);
						}

						Observed.Add(typeof(TArgs).Name);
					}

					static void Invoke(string methodName, object?[] arguments)
					{
						var method = _diagnosticsType!.GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Static)
							?? throw new InvalidOperationException($"Method {methodName} was removed.");
						method.Invoke(null, arguments);
					}
				}
				""";

			foreach (bool enabled in new[] { true, false })
			{
				string variant = enabled ? "enabled" : "disabled";
				string projectDirectory = IOPath.Combine(tempDirectory, variant);
				Directory.CreateDirectory(projectDirectory);

				string previousTempDirectory = tempDirectory;
				XElement project;
				try
				{
					tempDirectory = projectDirectory;
					project = NewProject();
					project.Add(AddFile("Program.cs", "Compile", appSource));
				}
				finally
				{
					tempDirectory = previousTempDirectory;
				}

				foreach (var hintPath in project.Descendants().Where(element => element.Name.LocalName == "HintPath"))
					hintPath.Value = IOPath.Combine("..", "..", "..", IOPath.GetFileName(hintPath.Value));

				var fixtureProperties = NewElement("PropertyGroup");
				fixtureProperties.Add(NewElement("OutputType").WithValue("Exe"));
				fixtureProperties.Add(NewElement("AssemblyName").WithValue("HotReloadDiagnosticsTrimmingFixture"));
				project.Add(fixtureProperties);

				string projectFile = IOPath.Combine(projectDirectory, "HotReloadDiagnosticsTrimmingFixture.csproj");
				project.Save(projectFile);
				string publishDirectory = IOPath.Combine(projectDirectory, "publish");
				string enabledProperty = enabled ? "true" : "false";
				Build(
					projectFile,
					target: "Publish",
					verbosity: "minimal",
					command: "publish",
					additionalArgs: $"-c Debug -p:PublishTrimmed=true -p:TrimMode=partial -p:EnableMauiIncrementalHotReload={enabledProperty} -p:PublishDir=\"{publishDirectory}\"");

				string publishedAssembly = IOPath.Combine(publishDirectory, "HotReloadDiagnosticsTrimmingFixture.dll");
				AssertExists(publishedAssembly, nonEmpty: true);

				var dotnetExtension = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ".exe" : "";
				var dotnet = IOPath.GetFullPath(IOPath.Combine(testDirectory, "..", "..", "..", "..", "..", "..", "..", "bin", "dotnet", $"dotnet{dotnetExtension}"));
				if (!File.Exists(dotnet))
					dotnet = "dotnet";

				var startInfo = new ProcessStartInfo
				{
					FileName = dotnet,
					Arguments = $"\"{publishedAssembly}\" {enabledProperty}",
					UseShellExecute = false,
					RedirectStandardOutput = true,
					RedirectStandardError = true,
				};
				using var process = Process.Start(startInfo);
				Assert.NotNull(process);
				string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
				process.WaitForExit();
				Assert.True(process.ExitCode == 0, $"Trimmed {variant} fixture failed:{Environment.NewLine}{output}");
			}
		}

		[Theory]
		[InlineData(null, null, "SourceGen")]
		[InlineData("SourceGen", null, "SourceGen")]
		[InlineData("XamlC", null, "Legacy")]
		[InlineData("Runtime", null, "Legacy")]
		[InlineData("SourceGen,XamlC", null, "Legacy")]
		[InlineData("SourceGen,Runtime", null, "Legacy")]
		[InlineData("XamlC", "SourceGen", "SourceGen")]
		public void MauiXamlHotReloadDefaultsToLegacyForNonSourceGenInflators(string inflator, string explicitHotReload, string expected)
		{
			SetUp();
			var project = NewElement("Project");
			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("Configuration").WithValue("Debug"));
			if (inflator is not null)
				propertyGroup.Add(NewElement("MauiXamlInflator").WithValue(inflator));
			if (explicitHotReload is not null)
				propertyGroup.Add(NewElement("MauiXamlHotReload").WithValue(explicitHotReload));
			project.Add(propertyGroup);

			AddControlsTargetsImport(project);

			var target = NewElement("Target").WithAttribute("Name", "ReportMauiXamlHotReload");
			target.Add(NewElement("Message").WithAttribute("Importance", "High").WithAttribute("Text", "MauiXamlHotReload=$(MauiXamlHotReload);"));
			project.Add(target);

			var projectFile = IOPath.Combine(tempDirectory, "test.proj");
			project.Save(projectFile);
			var log = Build(projectFile, target: "ReportMauiXamlHotReload", command: "msbuild");

			Assert.Contains($"MauiXamlHotReload={expected};", log, StringComparison.Ordinal);
		}

		[Theory]
		[InlineData("Runtime", null, true, false, true)]
		[InlineData("Runtime", null, false, false, true)]
		[InlineData("Runtime", null, true, true, true)]
		[InlineData("Runtime", "SourceGen", true, false, false)]
		[InlineData("SourceGen", null, true, false, false)]
		public void HotReloadSupportForSourceGenItemOverride(string projectInflator, string explicitHotReload, bool enableDiagnostics, bool enablePerFileIncremental, bool useLegacy)
		{
			SetUp();
			var project = NewProject();
			project.Add(AddFile("MainPage.xaml", "MauiXaml", Xaml.MainPage));
			var itemGroup = NewElement("ItemGroup");
			var page = NewElement("MauiXaml").WithAttribute("Update", "MainPage.xaml").WithAttribute("Inflator", "SourceGen");
			if (enablePerFileIncremental)
				page.WithAttribute("EnableIncrementalHotReload", "true");
			itemGroup.Add(page);
			project.Add(itemGroup);
			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			var hotReloadOverride = explicitHotReload is null ? "" : $" -p:MauiXamlHotReload={explicitHotReload}";
			Build(projectFile, additionalArgs: $"-c Debug -p:MauiXamlInflator={projectInflator} -p:EnableMauiXamlDiagnostics={enableDiagnostics} -p:WarningsNotAsErrors=MAUI1001 -p:EmitCompilerGeneratedFiles=True -p:CompilerGeneratedFilesOutputPath=Generated{hotReloadOverride}");

			var generatorDirectory = IOPath.Combine(tempDirectory, "Generated", "Microsoft.Maui.Controls.SourceGen", "Microsoft.Maui.Controls.SourceGen.XamlGenerator");
			var generated = File.ReadAllText(IOPath.Combine(generatorDirectory, "MainPage.xaml.xsg.cs"));
			if (useLegacy)
			{
				Assert.Contains("ResourceProvider2", generated, StringComparison.Ordinal);
				Assert.DoesNotContain("XamlComponentRegistry.Register", generated, StringComparison.Ordinal);
				if (!enableDiagnostics)
					Assert.DoesNotContain("VisualDiagnostics.RegisterSourceInfo", generated, StringComparison.Ordinal);
			}
			else
			{
				Assert.DoesNotContain("ResourceProvider2", generated, StringComparison.Ordinal);
				Assert.Contains("XamlComponentRegistry.Register", generated, StringComparison.Ordinal);
			}
		}

		/// <summary>
		/// Regression test for https://github.com/dotnet/maui/issues/33555.
		///
		/// XAML under Platforms/Windows used to always be treated as WinUI markup: it became a
		/// WinUI Page (failing with WMC0001) and was stripped from MauiXaml, so a .NET MAUI
		/// ResourceDictionary placed there could not build. Only XAML declaring the WinUI
		/// presentation namespace (and App.xaml) is WinUI; other XAML must stay MauiXaml on Windows.
		/// </summary>
		[Theory]
		[InlineData("windows", true)]
		[InlineData("maccatalyst", false)]
		[InlineData("android", false)]
		public void SingleProject_WindowsFolderMauiXamlIsNotTreatedAsWinUI(string targetPlatformIdentifier, bool expectWindowsMauiXaml)
		{
			var log = BuildWindowsFolderXamlProject(targetPlatformIdentifier);
			var itemsLine = GetNormalizedMauiXamlItemsLine(log);
			var pagesLine = GetNormalizedLogLine(log, "PAGE_ITEMS:");

			Assert.Contains("SharedPage.xaml", itemsLine, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain("Platforms/Windows/App.xaml", itemsLine, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain("Platforms/Windows/WinUIDictionary.xaml", itemsLine, StringComparison.OrdinalIgnoreCase);
			Assert.Equal(expectWindowsMauiXaml, itemsLine.Contains("Platforms/Windows/MauiDictionary.xaml", StringComparison.OrdinalIgnoreCase));

			// WinUI XAML compiler inputs: only actual WinUI markup, and only on Windows.
			var expectedPages = targetPlatformIdentifier == "windows" ? " Platforms/Windows/WinUIDictionary.xaml" : "";
			Assert.Equal($"PAGE_ITEMS:{expectedPages}", pagesLine.Trim());
		}

		/// <summary>
		/// Evaluates the default MAUI XAML globs with Platforms/Windows content and runs
		/// _MauiRemovePlatformCompileItems. The project doesn't use an SDK so that
		/// TargetPlatformIdentifier can be set at evaluation time (the Windows Page/ApplicationDefinition
		/// globs are evaluation-time items) without triggering workload resolution.
		/// </summary>
		string BuildWindowsFolderXamlProject(string targetPlatformIdentifier)
		{
			SetUp();

			WriteFile("SharedPage.xaml", "<x/>");
			WriteFile("Platforms/Windows/App.xaml", "<maui:Application xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:maui=\"using:Microsoft.Maui\" />");
			WriteFile("Platforms/Windows/WinUIDictionary.xaml", "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" />");
			WriteFile("Platforms/Windows/MauiDictionary.xaml", "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/dotnet/2021/maui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2009/xaml\" x:Class=\"Foo.MauiDictionary\" />");

			var project = NewElement("Project");

			var propertyGroup = NewElement("PropertyGroup");
			propertyGroup.Add(NewElement("TargetPlatformIdentifier").WithValue(targetPlatformIdentifier));
			propertyGroup.Add(NewElement("SingleProject").WithValue("true"));
			propertyGroup.Add(NewElement("EnableDefaultItems").WithValue("true"));
			propertyGroup.Add(NewElement("EnableDefaultMauiItems").WithValue("true"));
			propertyGroup.Add(NewElement("EnableDefaultEmbeddedResourceItems").WithValue("true"));
			propertyGroup.Add(NewElement("EnableDefaultXamlItems").WithValue("true"));
			project.Add(propertyGroup);

			foreach (var file in new[] { "Microsoft.Maui.Controls.SingleProject.Before.targets", "Microsoft.Maui.Controls.Globs.props", "Microsoft.Maui.Controls.SingleProject.targets" })
			{
				project.Add(NewElement("Import").WithAttribute("Project", AssemblyInfoTests.GetFilePathFromRoot(IOPath.Combine(
					"src", "Controls", "src", "Build.Tasks", "nuget", "buildTransitive", "netstandard2.0", file))));
			}

			var dumpTarget = NewElement("Target")
				.WithAttribute("Name", "_TestDumpItems")
				.WithAttribute("DependsOnTargets", "_MauiRemovePlatformCompileItems");
			dumpTarget.Add(NewElement("Message")
				.WithAttribute("Importance", "high")
				.WithAttribute("Text", "MAUIXAML_ITEMS: @(MauiXaml->'%(Identity)', '|')"));
			dumpTarget.Add(NewElement("Message")
				.WithAttribute("Importance", "high")
				.WithAttribute("Text", "PAGE_ITEMS: @(Page->'%(Identity)', '|')"));
			project.Add(dumpTarget);

			var projectFile = IOPath.Combine(tempDirectory, "test.csproj");
			project.Save(projectFile);

			return Build(projectFile, target: "_TestDumpItems", command: "msbuild");
		}

		static string GetNormalizedMauiXamlItemsLine(string log) => GetNormalizedLogLine(log, "MAUIXAML_ITEMS:");

		static string GetNormalizedLogLine(string log, string marker)
		{
			var line = log.Split('\n').FirstOrDefault(l => l.Contains(marker, StringComparison.OrdinalIgnoreCase)) ?? "";
			var index = line.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
			return (index < 0 ? line : line.Substring(index)).Replace('\\', '/').TrimEnd('\r');
		}
	}
}
