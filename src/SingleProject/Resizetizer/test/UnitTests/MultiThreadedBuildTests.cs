using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using System.Xml.Linq;
using Xunit;

namespace Microsoft.Maui.Resizetizer.Tests
{
	/// <summary>
	/// Builds several projects in one multithreaded MSBuild invocation (-mt -m) so the tasks run in-process,
	/// concurrently, with a working directory that is not the project directory of any of them.
	/// </summary>
	public class MultiThreadedBuildTests : BaseTest
	{
		static readonly string Resources = Path.Combine("obj", "resizetizer", "r");

		public MultiThreadedBuildTests(ITestOutputHelper output)
			: base(output)
		{
		}

		[Fact]
		public void ParallelProjectsWriteOutputsUnderTheirOwnDirectories()
		{
			var root = CreateSolution();

			var output = Build(root);

			AssertOutputs(root);
			var contentsFile = AssertAppleIconOutputs(root);
			// Keep it newer than the inputs but far enough in the past to detect a rewrite.
			File.SetLastWriteTimeUtc(contentsFile, DateTime.UtcNow.AddHours(-12));
			var contentsTimestamp = File.GetLastWriteTimeUtc(contentsFile);
			Assert.DoesNotContain("MSB4286", output, StringComparison.Ordinal);
			Assert.DoesNotContain("MSB4287", output, StringComparison.Ordinal);
			Assert.DoesNotContain("MSB4288", output, StringComparison.Ordinal);

			output = Build(root);

			AssertOutputs(root);
			Assert.Equal(contentsTimestamp, File.GetLastWriteTimeUtc(AssertAppleIconOutputs(root)));
			Assert.Equal(2, CountOccurrences(output, "Skipping target \"ResizetizeImages\""));
		}

		static string AssertAppleIconOutputs(string root)
		{
			var project = Path.Combine(root, "Apple");
			var iconSet = Path.Combine(Resources, "Assets.xcassets", "appicon.appiconset");
			var contents = Path.Combine(iconSet, "Contents.json");
			var contentsFile = Path.Combine(project, contents);
			var resources = File.ReadAllLines(Path.Combine(project, "obj", "icon-outputs.txt"))
				.Select(path => path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar))
				.ToArray();

			// IsMacEnabled preserves the relative path returned for Contents.json.
			Assert.Contains(contents, resources);
			using var json = JsonDocument.Parse(File.ReadAllText(contentsFile));
			var icons = json.RootElement.GetProperty("images").EnumerateArray().ToArray();
			Assert.NotEmpty(icons);
			var resolvedResources = resources.Select(path => Path.GetFullPath(path, project)).ToArray();
			foreach (var icon in icons)
			{
				var path = Path.Combine(project, iconSet, icon.GetProperty("filename").GetString());
				Assert.Contains(path, resolvedResources);
				Assert.True(File.Exists(path), $"Expected an icon at {path}.");
			}

			return contentsFile;
		}

		void AssertOutputs(string root)
		{
			var appA = Path.Combine(root, "AppA");
			var appB = Path.Combine(root, "AppB");

			Assert.True(HasImage(appA, "camera.png"));
			Assert.True(HasImage(appA, "dotnet_bot.png"), "Expected the referenced library image to be resized into the app.");
			Assert.True(HasImage(appB, "wide_image.png"));
			Assert.False(HasImage(appB, "camera.png"));
			Assert.False(Directory.Exists(Path.Combine(root, "obj")), "No outputs should be written relative to the process working directory.");

			Assert.Equal(
				new[] { "a.txt", Path.Combine("Raw", "b.txt") },
				File.ReadAllLines(Path.Combine(appA, "obj", "assets.txt")));
		}

		static bool HasImage(string project, string name)
		{
			var resources = Path.Combine(project, Resources);
			return Directory.Exists(resources) && Directory.EnumerateFiles(resources, name, SearchOption.AllDirectories).Any();
		}

		// MSBuild loads the task by path and does not probe runtimes/<rid>/native, so stage
		// the task with its native SkiaSharp libraries next to it, as the NuGet package does.
		string CreateTaskDirectory()
		{
			var tasks = Path.Combine(DestinationDirectory, "tasks");
			Directory.CreateDirectory(tasks);
			foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll"))
				File.Copy(file, Path.Combine(tasks, Path.GetFileName(file)));

			var native = Path.Combine(AppContext.BaseDirectory, "runtimes", RuntimeInformation.RuntimeIdentifier, "native");
			if (!Directory.Exists(native))
				native = Path.Combine(AppContext.BaseDirectory, "runtimes", GetPortableRid(), "native");
			foreach (var file in Directory.EnumerateFiles(native))
				File.Copy(file, Path.Combine(tasks, Path.GetFileName(file)));

			return tasks;
		}

		static string GetPortableRid()
		{
			var arch = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
			if (OperatingSystem.IsMacOS())
				return "osx";
			if (OperatingSystem.IsWindows())
				return "win-" + arch;
			return "linux-" + arch;
		}

		string CreateSolution()
		{
			var root = Path.Combine(DestinationDirectory, "solution");
			Directory.CreateDirectory(root);

			var targetsPath = Path.Combine(root, "Microsoft.Maui.Resizetizer.After.targets");
			var document = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Microsoft.Maui.Resizetizer.After.targets"));
			Assert.Single(document.Descendants(document.Root.Name.Namespace + "_ResizetizerTaskAssemblyName")).Value =
				Path.Combine(CreateTaskDirectory(), "Microsoft.Maui.Resizetizer.dll");
			document.Save(targetsPath);
			var targets = SecurityElement.Escape(targetsPath);

			CreateProject(root, "Lib", targets, "dotnet_bot.svg", platform: null, extraItems: "");
			CreateProject(root, "AppA", targets, "camera.svg", platform: "android", extraItems:
				"""
				    <ProjectReference Include="..\Lib\Lib.proj" />
				    <MauiAsset Include="Raw\a.txt" Link="/Assets/a.txt" />
				    <MauiAsset Include="Raw\b.txt" />
				""");
			CreateProject(root, "AppB", targets, "wide_image.png", platform: "android", extraItems: "");
			CreateAppleIconProject(root, targets);

			Directory.CreateDirectory(Path.Combine(root, "AppA", "Raw"));
			File.WriteAllText(Path.Combine(root, "AppA", "Raw", "a.txt"), "a");
			File.WriteAllText(Path.Combine(root, "AppA", "Raw", "b.txt"), "b");

			File.WriteAllText(Path.Combine(root, "Build.proj"),
				"""
				<Project>
				  <Target Name="Build">
				    <MSBuild Projects="AppA\App.proj;AppB\App.proj;Apple\Apple.proj" Targets="Build" BuildInParallel="true" />
				  </Target>
				</Project>
				""");

			return root;
		}

		static void CreateAppleIconProject(string root, string targets)
		{
			var directory = Path.Combine(root, "Apple");
			Directory.CreateDirectory(directory);
			var icon = Path.Combine(directory, "appicon.svg");
			File.Copy(Path.Combine(AppContext.BaseDirectory, "images", "appicon.svg"), icon);
			File.SetLastWriteTimeUtc(icon, DateTime.UtcNow.AddDays(-1));
			var inputs = Path.Combine(directory, "icon.inputs");
			File.WriteAllText(inputs, "appicon.svg");
			File.SetLastWriteTimeUtc(inputs, File.GetLastWriteTimeUtc(icon));

			// The production target passes an absolute output directory. Call the task directly
			// to exercise its relative-path contract and its own up-to-date path on the second build.
			File.WriteAllText(Path.Combine(directory, "Apple.proj"),
				$"""
				<Project>
				  <PropertyGroup>
				    <IntermediateOutputPath>obj\</IntermediateOutputPath>
				  </PropertyGroup>
				  <Import Project="{targets}" />
				  <ItemGroup>
				    <MauiImage Include="appicon.svg" IsAppIcon="true" />
				  </ItemGroup>
				  <Target Name="Build">
				    <ResizetizeImages PlatformType="ios" Images="@(MauiImage)" IntermediateOutputPath="obj/resizetizer/r" InputsFile="icon.inputs" IsMacEnabled="true">
				      <Output TaskParameter="CopiedResources" ItemName="IconOutput" />
				    </ResizetizeImages>
				    <WriteLinesToFile File="obj\icon-outputs.txt" Lines="@(IconOutput)" Overwrite="true" />
				  </Target>
				</Project>
				""");
		}

		static void CreateProject(string root, string name, string targets, string image, string platform, string extraItems)
		{
			var directory = Path.Combine(root, name);
			var images = Path.Combine(directory, "images");
			Directory.CreateDirectory(images);
			File.Copy(Path.Combine(AppContext.BaseDirectory, "images", image), Path.Combine(images, image));

			var platformProperty = platform is null ? "" : $"<ResizetizerPlatformType>{platform}</ResizetizerPlatformType>";
			var fileName = platform is null ? $"{name}.proj" : "App.proj";

			File.WriteAllText(Path.Combine(directory, fileName),
				$"""
				<Project>
				  <PropertyGroup>
				    {platformProperty}
				    <IntermediateOutputPath>obj\</IntermediateOutputPath>
				    <EnableMauiImageProcessing>true</EnableMauiImageProcessing>
				    <EnableMauiAssetProcessing>true</EnableMauiAssetProcessing>
				  </PropertyGroup>
				  <ItemGroup>
				    <MauiImage Include="images\{image}" />
				{extraItems}
				  </ItemGroup>
				  <Import Project="{targets}" />
				  <Target Name="Build" DependsOnTargets="ResizetizeImages;ProcessMauiAssets">
				    <WriteLinesToFile File="$(IntermediateOutputPath)assets.txt" Lines="@(MauiProcessedAsset->'%(Link)')" Overwrite="true" />
				  </Target>
				</Project>
				""");
		}

		string Build(string root)
		{
			const int timeoutMilliseconds = 300_000;

			var startInfo = new ProcessStartInfo
			{
				FileName = GetDotNetHost(),
				WorkingDirectory = root,
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
			};
			foreach (var argument in new[] { "msbuild", Path.Combine(root, "Build.proj"), "-mt", "-m", "-nologo", "-v:normal", "-nodeReuse:false", "-warnaserror:MSB4286;MSB4287;MSB4288" })
				startInfo.ArgumentList.Add(argument);

			using var process = Process.Start(startInfo);
			Assert.NotNull(process);

			var outputTask = process.StandardOutput.ReadToEndAsync();
			var errorTask = process.StandardError.ReadToEndAsync();

			if (!process.WaitForExit(timeoutMilliseconds))
			{
				process.Kill(entireProcessTree: true);
				process.WaitForExit();
				Assert.Fail($"MSBuild timed out after {timeoutMilliseconds}ms.\n{outputTask.GetAwaiter().GetResult()}{errorTask.GetAwaiter().GetResult()}");
			}

			var output = outputTask.GetAwaiter().GetResult() + errorTask.GetAwaiter().GetResult();
			Output.WriteLine(output);
			Assert.Equal(0, process.ExitCode);

			return output;
		}

		static int CountOccurrences(string text, string value)
		{
			var count = 0;
			for (var index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
				count++;
			return count;
		}

		static string GetDotNetHost()
		{
			var dotnetHost = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");

			return !string.IsNullOrWhiteSpace(dotnetHost) && File.Exists(dotnetHost)
				? dotnetHost
				: "dotnet";
		}
	}
}
